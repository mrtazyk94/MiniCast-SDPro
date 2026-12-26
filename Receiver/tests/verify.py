"""Offline sanity checks. No device, browser, network or programming interface."""
import argparse
import hashlib
from pathlib import Path
import re
import struct
import zlib
import zipfile

ROOT = Path(__file__).resolve().parent.parent
STOCK = "058e2ebcb9a35bc6a8c4e18a5441a26a88fae74d0e7684053a3bdea496cf529b"
def check(ok, detail):
    if not ok:
        raise ValueError(detail)
def esp_check(raw, metadata=0x1010):
    check(0x1020 < len(raw) <= 504*1024, "unexpected OTA size")
    for start in (0, 4096):
        check(raw[start] == 0xE9 and raw[start+2:start+4] == b"\x02\x40", "expected ESP8266 DIO 4M 40MHz header")
    stored_len, stored_crc = struct.unpack_from("<II", raw, metadata)
    check(stored_len == len(raw), "wrong embedded image size")
    data = bytearray(raw)
    data[metadata:metadata+8] = bytes(8)
    for start, end in ((0,4096), (4096,len(raw))):
        offset = start+8
        xor = 0xef
        check(1 <= data[start+1] <= 16, "unexpected number of segments")
        for _ in range(data[start+1]):
            size = struct.unpack_from("<I",data,offset+4)[0]
            offset += 8
            check(offset + size < end, "invalid ESP segment length")
            for v in data[offset:offset+size]:
                xor ^= v
            offset += size
        check(data[offset | 15] == xor, "segment checksum error")
    crc = 0xffffffff
    for b in data:
        crc ^= b << 24
        for _ in range(8):
            crc = ((crc << 1) ^ (0x04c11db7 if crc & 0x80000000 else 0)) & 0xffffffff
    check(crc == stored_crc, "eboot CRC mismatch")
    print(f"OK  ESP8266  {len(raw)} bytes  CRC {crc:08x}  SHA-256 {hashlib.sha256(raw).hexdigest()}")
def check_page(raw):
    page = (ROOT/"web/index.html").read_bytes()
    for match in re.finditer(b"\x1f\x8b\x08", raw):
        try:
            d = zlib.decompressobj(31)
            decoded = d.decompress(raw[match.start():], len(page)+1)
            if d.eof and decoded == page:
                print("OK  Embedded HTML is byte-for-byte identical")
                return
        except zlib.error:
            continue
    raise ValueError("embedded page missing or stale")
def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--stock", type=Path)
    parser.add_argument("--image", type=Path, required=True)
    opt = parser.parse_args()
    candidate = opt.image.read_bytes()
    esp_check(candidate)
    check(len(candidate)<=0x85000, "firmware overlaps settings page")
    check_page(candidate)
    src = (ROOT/"src/main.cpp").read_text("utf-8")
    digest = "".join(re.findall(r"0x([0-9a-f]{2})", src.split("STOCK_SHA[] = {",1)[1].split("};",1)[0]))
    check(digest == STOCK, "unexpected recovery hash")
    check(bytes.fromhex(STOCK) in candidate, "missing factory image digest")
    if opt.stock:
        stock = opt.stock.read_bytes()
        check(len(stock)==488304 and hashlib.sha256(stock).hexdigest()==STOCK, "wrong factory file")
        # The supplier stores size and CRC in the last 8 bytes of sector 0.
        esp_check(stock, 0x0ff8)
        check(b"SD Pro V1.0.6" in stock,"no SD Pro marker")
        check(sum((len(b)+4095)//4096 for b in (candidate,stock)) <= 255, "insufficient OTA space")
        print("OK  Vendor file and staging capacity for 4M3M")
    check(b'"version":"0.4.0","pcLayouts":true,"boards":true' in candidate, "missing board protocol")
    check(b"MiniCast-%06lX" in candidate and not re.search(rb"MiniCast-[A-F0-9]{6}",candidate), "not a portable build")
    apk=ROOT.parent/"downloads/MiniCast-Mirror-0.9.apk"
    if not apk.is_file():
        print("No optional Android app beside Receiver")
        return
    with zipfile.ZipFile(apk) as z:
        check(z.testzip() is None and {"classes.dex","AndroidManifest.xml","resources.arsc"} <= set(z.namelist()), "APK structure")
        print("OK  APK structure")
    print("Offline checks only. The physical device model is not verified.")
if __name__ == "__main__":
    main()
