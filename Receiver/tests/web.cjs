// Exercise the actual web encoder without browser capture or network access.
const {readFileSync} = require('node:fs');
const assert = require('node:assert/strict');
const html = readFileSync(__dirname + '/../web/index.html','utf8');
const js = html.split('<script>')[1].split('</script>')[0];
new Function(js);
const ids = Array.from(html.matchAll(/\bid="([^"]+)"/g), m => m[1]);
assert.equal(new Set(ids).size,ids.length);
for(const [,id] of js.matchAll(/\$\('([^']+)'\)/g)) assert.ok(ids.includes(id),id);
const fn = js.slice(js.indexOf('function rgb565('),js.indexOf('function pack('));
const encode = new Function(fn+'; return rgb565;')();
const src = new Uint8Array(4 * 240 * 240);
for(let i=0;i<src.length;i++)src[i]=((i*13)^(i>>>7))&255;
const wire = encode(src);
assert.equal(wire.length,115200);
for(let i=0;i<240*240;i++) {
  const expect=((src[4*i]>>3)<<11)|((src[4*i+1]>>2)<<5)|(src[4*i+2]>>3);
  assert.equal((wire[2*i]<<8)+wire[2*i+1],expect);
}
console.log('OK  DOM IDs, script syntax and all 57600 big-endian RGB565 pixels');
