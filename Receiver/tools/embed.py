"""Embed the HTML in program flash, without mounting the factory filesystem."""
from pathlib import Path
import gzip

Import("env")
root = Path(env.subst("$PROJECT_DIR"))
target = Path(env.subst("$BUILD_DIR")) / "generated"
target.mkdir(parents=True, exist_ok=True)
data = gzip.compress((root / "web/index.html").read_bytes(), compresslevel=9, mtime=0)
lines = [", ".join(map(str, data[i:i+24])) for i in range(0, len(data), 24)]
header = "#pragma once\nstatic const uint8_t PAGE[] PROGMEM = {\n" + ",\n".join(lines) + "\n};\n"
dest = target / "Page.h"
if not dest.exists() or header != dest.read_text():
    dest.write_text(header)
env.Append(CPPPATH=[str(target)])
