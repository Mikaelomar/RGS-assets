// Renders store-art scenes with the Unity game's realistic characters (see README.md).
//   node scene.mjs <scene.json> <outDir>
// Needs the web game's frozen dev server on 127.0.0.1:5174 (supermarket-simulator: npx vite --config tools/trailer/vite.trailer.config.mjs).
const { chromium } = await import('playwright').catch(() => import('/opt/node-tools/node_modules/playwright/index.mjs'));
import http from 'node:http';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
const HERE = path.dirname(fileURLToPath(import.meta.url));
const UNITY = path.resolve(HERE, '../..');
const WEB = path.resolve(UNITY, '../supermarket-simulator');
const [sceneFile, outDir] = process.argv.slice(2);
const S = JSON.parse(fs.readFileSync(sceneFile, 'utf8'));
fs.mkdirSync(outDir, { recursive: true });

// characters, mocap pack and the pose sampler, served to the page
const mounts = [['/chars/', path.join(UNITY, 'Assets/Resources/Characters')], ['/web/', path.join(UNITY, 'Tools/Characters/web')]];
const types = { '.js': 'text/javascript', '.json': 'application/json', '.png': 'image/png', '.jpg': 'image/jpeg' };
const server = http.createServer((req, res) => {
  const url = decodeURIComponent(req.url.split('?')[0]);
  for (const [prefix, dir] of mounts) {
    if (!url.startsWith(prefix)) continue;
    const file = path.join(dir, path.normalize(url.slice(prefix.length)).replace(/^(\.\.[/\\])+/, ''));
    return fs.readFile(file, (err, data) => {
      res.writeHead(err ? 404 : 200, { 'Content-Type': types[path.extname(file)] || 'application/octet-stream', 'Access-Control-Allow-Origin': '*' });
      res.end(err ? undefined : data);
    });
  }
  res.writeHead(404); res.end();
});
await new Promise((r) => server.listen(0, '127.0.0.1', r));
const base = `http://127.0.0.1:${server.address().port}/`;

const browser = await chromium.launch({ args: ['--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist'] });
const page = await browser.newPage({ viewport: { width: 1024, height: 1024 } });
page.on('pageerror', (e) => console.error('[pageerror]', e.message));
await page.goto('http://127.0.0.1:5174/?fixedres&season=none', { waitUntil: 'load' });
await page.waitForFunction(() => window.game && document.querySelector('.title-screen'), null, { timeout: 120000 });
await page.addScriptTag({ path: path.join(WEB, 'tools/trailer/icon_studio.js') });
await page.evaluate(() => IC.init());
await page.addScriptTag({ path: path.join(HERE, 'art_studio.js') });
await page.evaluate((b) => SA.init(b), base);

for (const p of S.people ?? []) await page.evaluate((p) => SA.add(p.id, p), p);
for (const f of S.furn ?? []) await page.evaluate((f) => (f.fn === 'iconCounter' ? SA.iconCounter(f.x, f.z, f.ry ?? 0) : SA.furn(f.fn, f.x, f.z, f.ry ?? 0, f.args ?? [])), f);
await page.evaluate((g) => { for (const a of g) SA.put(...a); }, S.goods ?? []);
if (S.cartGoods) await page.evaluate((g) => { for (const a of g) IC.put(...a); }, S.cartGoods);
if (S.lights) await page.evaluate((l) => SA.lights(l), S.lights);
if (S.baseLights !== undefined) await page.evaluate((k) => SA.scaleBaseLights(k), S.baseLights);

// "t": "peak" = the top of the wave for that person
for (const [i, p] of (S.people ?? []).entries()) {
  if (p.t === 'peak') {
    const b = await page.evaluate(([i, c]) => SA.bestWave(i, c), [i, p.clip ?? 'wave']);
    p.t = +(b.t + (p.peakShift ?? 0)).toFixed(2);
    console.log('peak', p.id, JSON.stringify(b));
  }
}

const poseAll = async (people) => {
  await page.evaluate((people) => {
    people.forEach((p, i) => {
      SA.place(i, { x: p.x ?? 0, z: p.z ?? 0, ry: p.ry ?? 0, visible: p.visible !== false });
      SA.pose(i, p.clip ?? 'idle', p.t ?? 1, p.extra ?? {});
      if (p.look) SA.lookAt(i, p.look, p.lookK ?? 0.7);
      if (p.smile) SA.smile(i, p.smile, p.jaw ?? 0, p.jawAxis ?? 'z');
    });
  }, people);
};

for (const r of S.renders) {
  const people = (S.people ?? []).map((p, i) => ({ ...p, ...((r.people ?? [])[i] ?? {}) }));
  await poseAll(people);
  const plate = r.plate ?? S.plate;
  if (plate) {
    const url = 'data:image/png;base64,' + fs.readFileSync(path.resolve(path.dirname(sceneFile), plate)).toString('base64');
    await page.evaluate((u) => SA.setPlate(u), url);
  }
  await page.waitForTimeout(r.wait ?? 600); // textures
  // camHead: cam and look are offsets from that person's head
  if (r.camHead !== undefined) {
    const h = await page.evaluate((i) => SA.head(i), r.camHead);
    r.cam = r.cam.map((v, k) => v + h[k]);
    r.look = r.look.map((v, k) => v + h[k]);
  }
  const png = await page.evaluate((r) => SA.render(r), { bg: plate ? 'plate' : 'full', ...r });
  fs.writeFileSync(path.join(outDir, r.name + '.png'), Buffer.from(png.split(',')[1], 'base64'));
  console.log('rendered', r.name);
}
await browser.close();
server.close();
