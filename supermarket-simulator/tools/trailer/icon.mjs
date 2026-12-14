// Renders the app icon (and the Android adaptive-icon layers) with tools/trailer/icon_studio.js.
//   node tools/trailer/icon.mjs [--out=dir] [--try]   (--try: a few camera variants for picking)
const { chromium } = await import('playwright').catch(() => import('/opt/node-tools/node_modules/playwright/index.mjs'));
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
const HERE = path.dirname(fileURLToPath(import.meta.url));
const args = Object.fromEntries(process.argv.slice(2).map((a) => { const [k, v] = a.replace(/^--/, '').split('='); return [k, v ?? true]; }));
const OUT = args.out ?? path.join(HERE, 'out', 'icon');
fs.mkdirSync(OUT, { recursive: true });
const browser = await chromium.launch({ args: ['--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist'] });
const page = await browser.newPage({ viewport: { width: 1024, height: 1024 } });
const errs = [];
page.on('pageerror', (e) => errs.push(e.message));
await page.goto('http://127.0.0.1:5174/?fixedres&season=none', { waitUntil: 'load' });
await page.waitForFunction(() => window.game && document.querySelector('.title-screen'), null, { timeout: 120000 });
await page.addScriptTag({ path: path.join(HERE, 'icon_studio.js') });
await page.evaluate(() => IC.init());
// the shopping, piled high (cart coordinates: basket floor y 0.52, inside x -0.25..0.25, z -0.4..0.4)
await page.evaluate(() => {
  const P = IC.put;
  P('watermelon', 0.02, 0.62, 0.1, 0, 0.4, 0, 1.1);
  P('cereal', -0.12, 0.72, -0.22, -0.12, 0.3, 0.08);
  P('milk', 0.13, 0.7, -0.24, 0, -0.4, -0.06);
  P('bigsoda', -0.16, 0.78, 0.18, 0.15, 0.2, 0.22);
  P('chips', 0.12, 0.86, 0.05, -0.3, 0.6, -0.2);
  P('pineapple', 0.03, 0.9, -0.08, 0.12, 0.3, 0.18, 1.25);
  P('baguette', -0.15, 0.95, 0.02, 0.5, 0.1, 0.55, 1.2);
  P('banana', 0.06, 1.0, 0.18, 0.25, -0.5, 0.15, 1.45);
  P('apple', -0.02, 0.98, 0.3, 0, 0, 0, 1.5);
  P('orange', 0.16, 0.95, 0.32, 0, 0, 0, 1.5);
  P('cola', 0.2, 0.9, -0.1, -0.2, 0.3, -0.3);
});
const variants = args.try ? [
  { id: 'a', cam: [0.55, 1.32, 2.75], look: [0.12, 1.2, 0.2], fov: 30, cart: [0.42, 0.62, -0.55], humanRy: 0.15, t: 0.25 },
  { id: 'b', cam: [0.2, 1.2, 2.5], look: [0.15, 1.22, 0.2], fov: 32, cart: [0.36, 0.7, -0.35], humanRy: 0.05, t: 0.4 },
  { id: 'c', cam: [0.85, 1.45, 2.4], look: [0.2, 1.15, 0.2], fov: 32, cart: [0.4, 0.62, -0.8], humanRy: 0.35, t: 0.1 },
] : [JSON.parse(fs.readFileSync(path.join(HERE, 'icon_pose.json'), 'utf8'))];
for (const v of variants) {
  if (v.seed !== undefined) await page.evaluate(([s, f]) => IC.setHuman(s, f), [v.seed, !!v.female]);
  for (const bg of args.try ? ['full'] : ['full', 'none', 'only']) {
    const url = await page.evaluate(([v, bg]) => IC.render({ ...v, bg }), [v, bg]);
    fs.writeFileSync(path.join(OUT, `icon_${v.id}_${bg}.png`), Buffer.from(url.split(',')[1], 'base64'));
  }
  console.log('rendered', v.id);
}
console.log(errs.length ? errs.join('\n') : 'no page errors');
await browser.close();
