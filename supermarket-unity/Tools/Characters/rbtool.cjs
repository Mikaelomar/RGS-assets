// Runs the three.js parts of the character pipeline in headless Chromium (Playwright):
//   node rbtool.cjs inspect <work> <list.txt>     -> TSV: file, height cm, mesh, triangles, materials
//   node rbtool.cjs anims <work> <spec.json> <out> -> writes the RBAN animation pack (anims.bytes)
// <work>/dl/ holds the files fetched from the Rocketbox repository (fetch_rocketbox.py).
// three.js comes from supermarket-simulator/node_modules (run npm install there first).
const http = require('http');
const fs = require('fs');
const path = require('path');
const { chromium } = require('playwright');

const [cmd, work, arg1, arg2] = process.argv.slice(2);
if (!cmd || !work) {
  console.error('usage: node rbtool.cjs inspect <work> <list.txt> | anims <work> <spec.json> <out>');
  process.exit(2);
}
const ROOT = path.resolve(__dirname, '..', '..', '..');
const mounts = [
  ['/three/', path.join(ROOT, 'supermarket-simulator', 'node_modules', 'three')],
  ['/dl/', path.join(path.resolve(work), 'dl')],
  ['/', path.join(__dirname, 'web')],
];
const types = { '.html': 'text/html', '.js': 'text/javascript', '.json': 'application/json' };
const server = http.createServer((req, res) => {
  const url = decodeURIComponent(req.url.split('?')[0]);
  for (const [prefix, dir] of mounts) {
    if (!url.startsWith(prefix)) continue;
    const file = path.join(dir, url.slice(prefix.length));
    if (!file.startsWith(dir)) break;
    fs.readFile(file, (err, data) => {
      if (err) { res.writeHead(404); res.end(); return; }
      res.writeHead(200, { 'Content-Type': types[path.extname(file)] || 'application/octet-stream' });
      res.end(data);
    });
    return;
  }
  res.writeHead(404); res.end();
});

server.listen(0, '127.0.0.1', async () => {
  const base = `http://127.0.0.1:${server.address().port}/`;
  const browser = await chromium.launch();
  try {
    const page = await browser.newPage();
    page.on('pageerror', (e) => console.error('[page]', e.message));
    if (cmd === 'inspect') {
      await page.goto(base + 'inspect.html');
      await page.waitForFunction(() => window.ready === true);
      const files = fs.readFileSync(arg1, 'utf8').trim().split('\n');
      for (const f of files) {
        const r = await page.evaluate((u) => window.inspectAvatar(u), 'dl/' + f);
        const m = r.meshes.map((x) => `${x.name}:${x.tris}:${x.mats.join('+')}`).join(' | ');
        console.log([path.basename(f), r.height, m].join('\t'));
      }
    } else if (cmd === 'anims') {
      await page.goto(base + 'animexport.html');
      await page.waitForFunction(() => window.ready === true);
      const spec = JSON.parse(fs.readFileSync(arg1, 'utf8'));
      const r = await page.evaluate((s) => window.exportPack(s), spec);
      fs.writeFileSync(arg2, Buffer.from(r.b64, 'base64'));
      console.log(r.log.join('\n'));
      console.log('wrote', arg2, fs.statSync(arg2).size, 'bytes');
    } else {
      console.error('unknown command', cmd);
      process.exitCode = 2;
    }
  } finally {
    await browser.close();
    server.close();
  }
});
