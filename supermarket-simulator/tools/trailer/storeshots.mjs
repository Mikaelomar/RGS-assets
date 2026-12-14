// Store screenshots (Android phone, iPhone 6.9", iPad 13") and the Google Play feature graphic,
// made from the same deterministic shot setups as the trailer.
// Playwright from the project (npm i -D playwright) or from the preinstalled tools folder
const { chromium } = await import('playwright').catch(() => import('/opt/node-tools/node_modules/playwright/index.mjs'));
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
const SP = path.dirname(fileURLToPath(import.meta.url));
const STORE = process.env.STORE_OUT ?? path.join(SP, 'out', 'store-graphics');
const args = Object.fromEntries(process.argv.slice(2).map((a) => { const [k, v] = a.replace(/^--/, '').split('='); return [k, v ?? true]; }));
const DEVICES = {
  android: { dir: 'screenshots', w: 960, h: 540, dpr: 2 },       // 1920 x 1080
  iphone: { dir: 'screenshots-ios', w: 956, h: 440, dpr: 3 },    // 2868 x 1320 (6.9")
  ipad: { dir: 'screenshots-ipad', w: 1376, h: 1032, dpr: 2 },   // 2752 x 2064 (13")
};
const SHOTS = [
  { id: '01_store', shot: 'enter', t: 0.5, cap: { kick: 'RUN YOUR OWN', big: 'SUPERMARKET', pos: 'bottom' } },
  { id: '02_shelves', shot: 'stock', t: 2.6, cap: { kick: 'KEEP THE', big: 'SHELVES FULL', color: 'green', pos: 'top', topP: '17%' } },
  { id: '03_checkout', shot: 'checkout', t: 3.75, cap: { kick: 'SCAN ITEMS &', big: 'GET PAID', color: 'gold', pos: 'top', topP: '22%' } },
  { id: '04_cash', shot: 'cash', t: 3.55, cap: { kick: 'COUNT THE', big: 'CHANGE', color: 'green', pos: 'top', topP: '22%' },
    // short iPhone screen: one line, so it stays above the cash drawer
    capByDevice: { iphone: { big: 'COUNT THE CHANGE', color: 'green', pos: 'top', topP: '17%' } } },
  { id: '05_products', shot: 'aisle', t: 2.2, cap: { kick: 'SELL', big: '130+ PRODUCTS', color: 'blue', pos: 'bottom' } },
  { id: '06_deliveries', shot: 'truck', t: 3.3, cap: { kick: 'UNLOAD', big: 'DELIVERIES', pos: 'top' } },
  { id: '07_staff', shot: 'staff', t: 2.0, cap: { kick: 'HIRE', big: 'YOUR TEAM', color: 'blue', pos: 'top' } },
  { id: '08_grow', shot: 'grow', t: 5.2, cap: { kick: 'FROM CORNER SHOP TO', big: 'MEGA HYPERMARKET', color: 'gold', pos: 'top' } },
  { id: '09_christmas', shot: 'xmas', t: 2.4, cap: { kick: 'SEASONAL', big: 'EVENTS', color: 'green', pos: 'bottom' } },
];
const which = (args.devices ?? 'android,iphone,ipad,feature').split(',');
const only = args.only ? args.only.split(',') : null;
const browser = await chromium.launch({ args: ['--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist'] });
const errs = [];

async function openGame(w, h, dpr, aspect) {
  const ctx = await browser.newContext({ viewport: { width: w, height: h }, deviceScaleFactor: dpr, hasTouch: true });
  const page = await ctx.newPage();
  page.on('pageerror', (e) => errs.push('[pageerror] ' + e.message));
  await page.goto('http://127.0.0.1:5174/?fixedres', { waitUntil: 'load' });
  await page.waitForFunction(() => window.game && document.querySelector('.title-screen'), null, { timeout: 120000 });
  await page.waitForTimeout(400);
  await page.addScriptTag({ path: SP + '/trailer_page.js' });
  await page.addScriptTag({ path: SP + '/trailer_shots.js' });
  await page.evaluate((a) => { TR.aspect = a; return TR.init(); }, aspect);
  // store screenshots: no 'customers are waiting' reminder card in the corner
  await page.evaluate(() => { window.game.checkout.waitingCustomers = () => 0; });
  return { ctx, page };
}

async function stepTo(page, name, tEnd) {
  await page.evaluate((n) => { TR.setShot(n); TR.shot.name = n; }, name);
  await page.evaluate(() => TR.shot.setup());
  const n = Math.round(tEnd * 30);
  let stage = -1;
  for (let i = 0; i <= n; i++) {
    const t = i / 30;
    if (name === 'grow') {
      const k = Math.min(2, Math.floor(t / 2 + 1e-6));
      if (k !== stage) { stage = k; await page.evaluate((k) => TR.shots.grow.stage(k), k); }
    }
    await page.evaluate(([t, r]) => TR.frame(t, r), [t, i === n]);
  }
}

async function caption(page, cap, tierOn) {
  await page.evaluate(([cap, tierOn]) => {
    TR.caption(cap);
    const e = TR.el('cap');
    e.style.opacity = 1;
    e.style.transform = 'none';
    TR.tapFx(0, 0, 0);
    if (!tierOn) TR.tier(null);
    TR.flash(0);
  }, [cap, tierOn]);
}

for (const dev of which.filter((d) => DEVICES[d])) {
  const D = DEVICES[dev];
  fs.mkdirSync(`${STORE}/${D.dir}`, { recursive: true });
  fs.mkdirSync(`${STORE}/${D.dir}/clean`, { recursive: true });
  const { ctx, page } = await openGame(D.w, D.h, D.dpr, '16x9');
  for (const s of SHOTS) {
    if (only && !only.includes(s.id)) continue;
    const t0 = Date.now();
    await stepTo(page, s.shot, s.t);
    // clean version (no marketing caption) and captioned version
    await caption(page, null, false);
    await page.screenshot({ path: `${STORE}/${D.dir}/clean/${s.id}.png` });
    await caption(page, s.capByDevice?.[dev] ?? s.cap, false);
    await page.screenshot({ path: `${STORE}/${D.dir}/${s.id}.png` });
    console.log(dev, s.id, ((Date.now() - t0) / 1000).toFixed(1) + 's');
  }
  await ctx.close();
}

if (which.includes('feature')) {
  // Google Play feature graphic 1024 x 500: hypermarket at golden hour + logo (3D supersampled 2x)
  const { ctx, page } = await openGame(1024, 500, 1, '16x9');
  await page.evaluate(() => { const G = window.game; G.engine.profile.pixelRatio = 2; G.engine.setRenderScale(1); });
  await page.evaluate(async () => {
    TR.setShot('enter');
    TR.shot.name = 'enter';
    await TR.megaDay({ seed: 31, minutes: 19.4 * 60, shoppers: 22 });
    const G = window.game;
    for (let k = 0; k < 6; k++) TR.walker(-10 + k * 9, 1.6 + (k % 3) * 1.1, k % 2 ? -40 : 100);
    TR.simRun(2.5);
    G.state.minutes = 19.4 * 60;
    TR.cam = () => TR.setCam([29, 3.0, 15.5], [36.5, 2.6, -2], 52);
    TR.caption(null);
    TR.vignette(0.6);
  });
  await page.evaluate(() => TR.frame(0, true));
  await page.evaluate(() => {
    const d = document.createElement('div');
    d.style.cssText = 'position:fixed;left:0;top:0;bottom:0;width:58%;z-index:2147483600;display:flex;flex-direction:column;justify-content:center;padding-left:56px;background:linear-gradient(90deg,rgba(8,14,26,.78) 0%,rgba(8,14,26,.55) 60%,rgba(8,14,26,0) 100%);font-family:"Lilita One";color:#fff';
    d.innerHTML = '<div style="font-size:84px;line-height:.92;text-shadow:0 6px 0 #b71c1c,0 10px 0 rgba(0,0,0,.35)">SUPERMARKET</div><div style="font-size:37px;letter-spacing:9px;color:#ffca28;margin-top:10px;text-shadow:0 4px 0 rgba(0,0,0,.45)">LIFE SIMULATOR</div><div style="font-family:Nunito;font-weight:800;font-size:23px;margin-top:16px;text-shadow:0 2px 8px rgba(0,0,0,.7)">From corner shop to mega hypermarket</div>';
    document.body.appendChild(d);
  });
  await page.waitForTimeout(200);
  await page.screenshot({ path: `${STORE}/feature-graphic.png` });
  console.log('feature graphic done');
  await ctx.close();
}
console.log(errs.length ? [...new Set(errs)].join('\n') : 'no page errors');
await browser.close();
