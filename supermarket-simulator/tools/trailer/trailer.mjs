// Deterministic trailer capture: steps the game one video frame at a time and screenshots each frame.
// Playwright from the project (npm i -D playwright) or from the preinstalled tools folder
const { chromium } = await import('playwright').catch(() => import('/opt/node-tools/node_modules/playwright/index.mjs'));
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
const SP = path.dirname(fileURLToPath(import.meta.url)); // this folder: page scripts
const OUTDIR = process.env.TRAILER_OUT ?? path.join(SP, 'out');
const args = Object.fromEntries(process.argv.slice(2).map((a) => { const [k, v] = a.replace(/^--/, '').split('='); return [k, v ?? true]; }));
const ASPECT = args.aspect ?? '16x9';
const PREVIEW = !!args.preview;
const ORDER = (args.shots ?? 'enter,aisle,checkout,stock,order,truck,staff,grow,xmas,end').split(',');
const [VW, VH, DPR] = ASPECT === '9x16' ? [432, 768, 2.5] : [960, 540, 2];
const scale = PREVIEW ? (args.dpr ? +args.dpr : 1) : DPR;
const OUT = args.out ?? `${OUTDIR}/frames_${ASPECT}${PREVIEW ? '_preview' : ''}`;
const OFFSET = +(args.offset ?? 0); // resume: first frame number of the first shot given
const NORENDER = !!args.norender; // only run the shots to collect the sound-effect cues
if (args.fresh) fs.rmSync(OUT, { recursive: true, force: true }); // only with --fresh: re-renders keep the other frames
fs.mkdirSync(OUT, { recursive: true });
const browser = await chromium.launch({ args: ['--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist'] });
const ctx = await browser.newContext({ viewport: { width: VW, height: VH }, deviceScaleFactor: scale, hasTouch: true });
const page = await ctx.newPage();
const errs = [];
page.on('pageerror', (e) => errs.push('[pageerror] ' + e.message + '\n' + (e.stack ?? '').split('\n').slice(0, 4).join('\n')));
page.on('console', (m) => { if (m.type() === 'error') errs.push('[console] ' + m.text()); });
await page.goto('http://127.0.0.1:5174/?fixedres', { waitUntil: 'load' });
await page.waitForFunction(() => window.game && document.querySelector('.title-screen'), null, { timeout: 120000 });
await page.waitForTimeout(500);
await page.addScriptTag({ path: SP + '/trailer_page.js' });
await page.addScriptTag({ path: SP + '/trailer_shots.js' });
await page.evaluate((a) => { TR.aspect = a; return TR.init(); }, ASPECT);
let frameNo = OFFSET;
const timeline = [];
const t0 = Date.now();
for (const name of ORDER) {
  await page.evaluate((n) => { TR.setShot(n); TR.shot.name = n; }, name);
  const ts = Date.now();
  await page.evaluate(() => TR.shot.setup());
  const dur = await page.evaluate(() => TR.shot.dur);
  const n = Math.round(dur * 30);
  timeline.push({ name, start: frameNo / 30, dur });
  const picks = PREVIEW ? new Set([0, Math.floor(n * 0.5), n - 1, ...(args.every ? Array.from({ length: n }, (_, i) => i).filter((i) => i % +args.every === 0) : [])]) : null;
  let stage = -1;
  for (let i = 0; i < n; i++) {
    const t = i / 30;
    if (name === 'grow') {
      const k = Math.min(2, Math.floor(t / 2 + 1e-6));
      if (k !== stage) { stage = k; await page.evaluate((k) => TR.shots.grow.stage(k), k); }
    }
    const render = !NORENDER && (!picks || picks.has(i));
    await page.evaluate(([t, r]) => TR.frame(t, r), [t, render]);
    if (render) {
      const file = PREVIEW ? `${OUT}/${String(timeline.length).padStart(2, '0')}_${name}_${String(i).padStart(3, '0')}.jpg` : `${OUT}/f_${String(frameNo).padStart(5, '0')}.jpg`;
      await page.screenshot({ path: file, type: 'jpeg', quality: 93 });
    }
    frameNo++;
    if (!PREVIEW && frameNo % 60 === 0) console.log(`frame ${frameNo} (${name}) ${((Date.now() - t0) / 1000).toFixed(0)}s`);
  }
  console.log(`shot ${name}: setup+frames ${((Date.now() - ts) / 1000).toFixed(1)}s`);
}
const sfx = await page.evaluate(() => TR.SFX);
const log = await page.evaluate(() => TR.log);
fs.writeFileSync(args.tlout ?? `${OUT}/timeline${OFFSET ? '_' + OFFSET : ''}${NORENDER ? '_cues' : ''}.json`, JSON.stringify({ aspect: ASPECT, fps: 30, frames: frameNo, timeline, sfx }, null, 1));
console.log('frames', frameNo, 'time', ((Date.now() - t0) / 1000).toFixed(0) + 's');
console.log(log.length ? 'TR log:\n' + log.join('\n') : 'TR log empty');
console.log(errs.length ? [...new Set(errs)].slice(0, 25).join('\n') : 'no page errors');
await browser.close();
