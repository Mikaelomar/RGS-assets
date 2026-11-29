// cashier employee: must stand behind the register (cashier side, local z < 0) and face the counter
import { chromium } from '/opt/node-tools/node_modules/playwright/index.mjs';
const browser = await chromium.launch({ args: ['--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist'] });
const page = await browser.newPage({ viewport: { width: 900, height: 420 } });
const errors = [];
page.on('pageerror', (e) => errors.push(e.message));
const g = (fn, arg) => page.evaluate(fn, arg);
await page.goto('http://localhost:5173/?fixedres&season=none', { waitUntil: 'load' });
await page.waitForFunction(() => window.game && document.querySelector('.title-screen'), null, { timeout: 90000 });
await page.click('text=NEW GAME'); await page.waitForTimeout(300); await page.click('input[type=checkbox]'); await page.click('text=OPEN MY SHOP'); await page.waitForTimeout(2000);
console.log('build check (back to the window):', await g(() => { const G = window.game; G.ui.closeAll(); G.spawnCarry({ kind: 'furniture', furn: 'checkout' }); G.player.pos.set(3.6, 0, -3.4); G.player.yaw = 0; G.player.pitch = -0.6; G.build.startAssemble(G.carry, new G.player.pos.constructor(3.6, 0, -0.8)); G.build.pos.set(3.6, 0, -0.8); G.build.ry = 0; const r = G.build.validate(); G.build.ry = Math.PI; const r2 = G.build.validate(); G.build.cancel(); G.destroyCarry?.(); return (r ?? 'ok') + ' | turned around: ' + (r2 ?? 'ok'); }));
await g(() => {
  const G = window.game; G.ui.closeAll(); G.state.money = 20000; G.state.level = 12;
  G.furniture.byDef('checkout')[0].s.broken = true; // the only free register is the walled-in one
  // a second counter placed like a player would (rotated the other way), plus the starter one
  // a counter whose cashier side faces the front window (no room behind the register)
  const fs = G.newFurnitureState('checkout', 3.6, -1.0, Math.PI); fs.laneNo = 2; G.addFurniture(fs);
  for (let i = 0; i < 2; i++) { const c = G.staff.makeCandidate('cashier'); c.shiftStart = 6; c.shiftEnd = 23; G.state.candidates.push(c); G.staff.hire(c); }
  G.timeScale = 6; G.sim.openStore();
});
for (let i = 0; i < 40; i++) { await page.waitForTimeout(1000); if (await g(() => window.game.staff.list.filter((e) => e.atStation).length >= 2)) break; }
await g(() => { window.game.timeScale = 1; });
const report = await g(() => {
  const G = window.game;
  return G.staff.list.filter((e) => e.s.role === 'cashier').map((e) => {
    const f = e.station; if (!f || !e.agent) return `${e.s.name}: no station (${e.status})`;
    const inv = f.matrix.clone().invert();
    const lp = e.agent.pos.clone().applyMatrix4(inv);
    const fy = e.agent.faceYaw; const fwd = { x: Math.sin(fy), z: Math.cos(fy) };
    const toCounter = { x: f.s.x - e.agent.pos.x, z: f.s.z - e.agent.pos.z };
    const facing = fwd.x * toCounter.x + fwd.z * toCounter.z;
    return `${e.s.name}: counter ry=${f.s.ry.toFixed(2)} local=(${lp.x.toFixed(2)}, ${lp.z.toFixed(2)}) side=${lp.z < 0 ? 'CASHIER' : 'CUSTOMER'} facing counter=${facing > 0 ? 'yes' : 'NO'} atStation=${e.atStation}`;
  }).join('\n');
});
console.log(report);
console.log('toasts:', await g(() => [...document.querySelectorAll('.toast')].map((t) => t.textContent).join(' | ')));
// building validation: try to place a checkout with its back against the front glass

await g(() => { const G = window.game; const f = G.furniture.byDef('checkout')[0]; const p = G.furniture.local(f, 0.2, 0, 3.2); G.player.pos.set(p.x, 0, p.z); G.player.yaw = Math.atan2(-(f.s.x - p.x), -(f.s.z - p.z)); G.player.pitch = -0.2; });
await page.waitForTimeout(1200);
await page.screenshot({ path: 'tests/out/cashier_1.png' });
await g(() => { const G = window.game; const f = G.furniture.byDef('checkout')[1]; const p = G.furniture.local(f, 0.2, 0, 3.2); G.player.pos.set(p.x, 0, p.z); G.player.yaw = Math.atan2(-(f.s.x - p.x), -(f.s.z - p.z)); G.player.pitch = -0.2; });
await page.waitForTimeout(1200);
await page.screenshot({ path: 'tests/out/cashier_2.png' });
console.log(errors.length ? errors.join('\n') : 'no errors');
await browser.close();
