// Checkout lane lights show their lane number, follow a moved counter, and a cashier never takes the register the player works at.
import { chromium } from '/opt/node-tools/node_modules/playwright/index.mjs';
const url = process.argv[2] ?? 'http://localhost:5173/?fixedres&season=none';
const browser = await chromium.launch({ args: ['--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist'] });
const page = await browser.newPage({ viewport: { width: 1000, height: 500 } });
const errors = [];
page.on('pageerror', (e) => errors.push(e.message));
const g = (fn, arg) => page.evaluate(fn, arg);
const ok = (name, cond, extra = '') => console.log(cond ? 'PASS' : 'FAIL', name, extra);
await page.goto(url, { waitUntil: 'load' });
await page.waitForFunction(() => window.game && document.querySelector('.title-screen'), null, { timeout: 60000 });
await page.click('text=NEW GAME'); await page.waitForTimeout(300); await page.click('input[type=checkbox]'); await page.click('text=OPEN MY SHOP');
await page.waitForTimeout(1500);
await g(() => { const G = window.game; G.state.tutorialDone = true; G.state.money = 50000; G.sim.addXP(400); G.ui.closeAll(); });
await page.waitForTimeout(800);
await g(() => window.game.ui.closeAll());

const until = async (fn, ms = 8000) => { const t0 = Date.now(); let v; while (Date.now() - t0 < ms) { v = await fn(); if (v) return v; await page.waitForTimeout(250); } return v; };
const signs = () => g(() => [...window.game.checkout.laneSigns.entries()].map(([uid, sg]) => ({ uid, n: sg.userData.n, visible: sg.visible, x: +sg.matrix.elements[12].toFixed(2), z: +sg.matrix.elements[14].toFixed(2) })));
await until(async () => (await signs()).length === 1);
let s = await signs();
ok('starter register has a lane light', s.length === 1 && s[0].n === 1, JSON.stringify(s));

// a second and a third register get lanes 2 and 3; selling lane 2 frees its number for the next one
const uids = await g(() => {
  const G = window.game;
  const a = G.addFurniture(G.newFurnitureState('checkout', 5.5, -2.6, -Math.PI / 2));
  const b = G.addFurniture(G.newFurnitureState('checkout', 3.0, -2.6, -Math.PI / 2));
  return [a.s.uid, b.s.uid, a.s.laneNo, b.s.laneNo];
});
await until(async () => (await signs()).length === 3);
s = await signs();
ok('new registers are lanes 2 and 3', uids[2] === 2 && uids[3] === 3 && s.length === 3, JSON.stringify(s));
await g((uid) => window.game.removeFurniture(uid), uids[0]);
await until(async () => (await signs()).length === 2);
s = await signs();
ok('removed register loses its light', s.length === 2 && !s.some((x) => x.uid === uids[0]), JSON.stringify(s));
const lane = await g(() => { const G = window.game; return G.addFurniture(G.newFurnitureState('checkout', 5.5, -2.6, -Math.PI / 2)).s.laneNo; });
ok('freed lane number is reused', lane === 2, `got ${lane}`);

// moving a register moves its light (build mode moves the furniture state + matrix)
const before = (await signs()).find((x) => x.n === 3);
await g((uid) => { const G = window.game; const f = G.furniture.items.get(uid); f.s.x = 1.6; G.furniture.place(f); }, uids[1]);
await until(async () => Math.abs(((await signs()).find((x) => x.n === 3)?.x ?? 0) - 1.6) < 0.01);
const after = (await signs()).find((x) => x.n === 3);
ok('lane light follows a moved register', before && after && Math.abs(after.x - before.x) > 1, `${before?.x} -> ${after?.x}`);

// the player works lane 1; a cashier coming on shift takes another register
const res = await g(async () => {
  const G = window.game;
  const lane1 = [...G.furniture.items.values()].find((f) => f.def.id === 'checkout' && f.s.laneNo === 1);
  G.checkout.enter(lane1);
  const c = G.staff.makeCandidate('cashier'); c.shiftStart = 0; c.shiftEnd = 24; G.state.candidates.push(c); G.staff.hire(c);
  return lane1.s.uid;
});
await page.waitForTimeout(6000);
const st = await g((lane1) => {
  const G = window.game;
  const e = G.staff.list[0];
  const counters = [...G.checkout.counters.values()];
  return { station: e.station?.s.uid ?? null, lane1Cashier: G.checkout.counters.get(lane1).cashier, staffed: counters.filter((c) => c.cashier !== null).length, mode: G.mode };
}, res);
ok('cashier does not take the register the player is at', st.station !== res && st.lane1Cashier === null && st.mode === 'checkout', JSON.stringify(st));
await page.screenshot({ path: 'tests/out/lanes.png' });
console.log(errors.length ? 'ERRORS:\n' + [...new Set(errors)].join('\n') : 'no errors');
await browser.close();
