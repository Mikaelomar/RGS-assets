// Google Play feature graphic (1024 x 500): the icon's waving employee and cart on the right, the logo on the left.
//   node tools/trailer/feature.mjs [--out=file.png]
const { chromium } = await import('playwright').catch(() => import('/opt/node-tools/node_modules/playwright/index.mjs'));
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
const HERE = path.dirname(fileURLToPath(import.meta.url));
const args = Object.fromEntries(process.argv.slice(2).map((a) => { const [k, v] = a.replace(/^--/, '').split('='); return [k, v ?? true]; }));
const OUTDIR = path.join(HERE, 'out', 'feature');
fs.mkdirSync(OUTDIR, { recursive: true });
const OUT = args.out ?? path.join(OUTDIR, 'feature-graphic.png');
const browser = await chromium.launch({ args: ['--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist', '--allow-file-access-from-files'] });
const page = await browser.newPage({ viewport: { width: 1024, height: 1024 } });
await page.goto('http://127.0.0.1:5174/?fixedres&season=none', { waitUntil: 'load' });
await page.waitForFunction(() => window.game && document.querySelector('.title-screen'), null, { timeout: 120000 });
await page.addScriptTag({ path: path.join(HERE, 'icon_studio.js') });
await page.evaluate(() => IC.init());
await page.evaluate(() => {
  const P = IC.put;
  P('watermelon', 0.02, 0.62, 0.1, 0, 0.4, 0, 1.1); P('cereal', -0.12, 0.72, -0.22, -0.12, 0.3, 0.08); P('milk', 0.13, 0.7, -0.24, 0, -0.4, -0.06);
  P('bigsoda', -0.16, 0.78, 0.18, 0.15, 0.2, 0.22); P('chips', 0.12, 0.86, 0.05, -0.3, 0.6, -0.2); P('pineapple', 0.03, 0.9, -0.08, 0.12, 0.3, 0.18, 1.25);
  P('baguette', -0.15, 0.95, 0.02, 0.5, 0.1, 0.55, 1.2); P('banana', 0.06, 1.0, 0.18, 0.25, -0.5, 0.15, 1.45); P('apple', -0.02, 0.98, 0.3, 0, 0, 0, 1.5);
  P('orange', 0.16, 0.95, 0.32, 0, 0, 0, 1.5); P('cola', 0.2, 0.9, -0.1, -0.2, 0.3, -0.3);
});
const pose = JSON.parse(fs.readFileSync(path.join(HERE, 'icon_pose.json'), 'utf8'));
await page.evaluate(([s, f]) => IC.setHuman(s, f), [pose.seed, !!pose.female]);
const v = { ...pose, w: 2048, h: 1000, fov: args.fov ? +args.fov : 38, cam: [0.62, 1.42, 3.15], look: [-0.74, 1.2, 0.2], bg: 'full' };
const url = await page.evaluate((v) => IC.render(v), v);
const scene = path.join(OUTDIR, 'feature_scene.png');
fs.writeFileSync(scene, Buffer.from(url.split(',')[1], 'base64'));
// logo on the left, in the game's own fonts
const nm = path.resolve(HERE, '../../node_modules/@fontsource');
const html = `<!doctype html><html><head><meta charset="utf-8"><style>
@font-face { font-family: 'Lilita One'; src: url('file://${nm}/lilita-one/files/lilita-one-latin-400-normal.woff2') format('woff2'); }
@font-face { font-family: 'Nunito'; font-weight: 800; src: url('file://${nm}/nunito/files/nunito-latin-800-normal.woff2') format('woff2'); }
html, body { margin: 0; width: 1024px; height: 500px; overflow: hidden; }
body { background: url('file://${scene}') center / 1024px 500px no-repeat; }
.logo { position: absolute; left: 44px; top: 128px; color: #fff; }
.l1 { font-family: 'Lilita One'; font-size: 86px; line-height: 0.95; letter-spacing: 1px; text-shadow: 0 6px 0 #b71c1c, 0 11px 0 rgba(0,0,0,0.25), 0 0 24px rgba(120,40,0,0.35); }
.l2 { font-family: 'Lilita One'; font-size: 38px; letter-spacing: 8px; color: #ffffff; margin-top: 12px; padding: 4px 16px 6px; display: inline-block; border-radius: 10px;
  background: linear-gradient(180deg, #ff5a4e 0%, #e53935 60%, #c62828 100%); box-shadow: 0 5px 0 #8e1b1b, 0 10px 22px rgba(0,0,0,0.25); }
.tag { font-family: 'Nunito'; font-weight: 800; font-size: 25px; margin-top: 22px; color: #4a2200; }
</style></head><body><div class="logo"><div class="l1">SUPERMARKET</div><div class="l2">LIFE SIMULATOR</div><div class="tag">From corner shop to mega hypermarket</div></div></body></html>`;
const hp = path.join(OUTDIR, 'feature.html');
fs.writeFileSync(hp, html);
const p2 = await browser.newPage({ viewport: { width: 1024, height: 500 } });
await p2.goto('file://' + hp);
await p2.evaluate(() => document.fonts.ready);
await p2.waitForTimeout(300);
await p2.screenshot({ path: OUT });
console.log('feature graphic', OUT);
await browser.close();
