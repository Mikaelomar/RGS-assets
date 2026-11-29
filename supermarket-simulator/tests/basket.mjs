// customers' baskets and carts show the products they picked
import { chromium } from '/opt/node-tools/node_modules/playwright/index.mjs';
const browser = await chromium.launch({ args: ['--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist'] });
const page = await browser.newPage({ viewport: { width: 900, height: 450 } });
const logs = [];
page.on('pageerror', (e) => logs.push(`[pageerror] ${e.message}`));
page.on('console', (m) => { if (m.type() === 'error') logs.push(`[console] ${m.text()}`); });
const g = (fn, arg) => page.evaluate(fn, arg);
await page.goto('http://localhost:5173/?fixedres&season=none', { waitUntil: 'load' });
await page.waitForFunction(() => window.game && document.querySelector('.title-screen'), null, { timeout: 90000 });
await page.click('text=NEW GAME'); await page.waitForTimeout(300); await page.click('input[type=checkbox]'); await page.click('text=OPEN MY SHOP'); await page.waitForTimeout(2000);
await g(() => {
  const G = window.game; G.ui.closeAll(); G.timeScale = 1;
  const mk = (kind, x, z, ry, pids) => { const c = G.customers.spawn(true); c.setState('counter'); c.agent.stop(); c.agent.pos.set(x, 0, z); c.agent.faceYaw = ry; c.agent.human.setProp(kind, '#1e88e5'); c.basket = pids.map((pid) => ({ pid, exp: 0, price: 1 })); c.agent.human.setPropItems(pids); return c; };
  mk('basket', 10.2, -5.0, Math.PI * 0.85, ['cereal', 'apple', 'milk', 'chips', 'banana']);
  mk('cart', 12.3, -5.4, Math.PI * 1.15, ['cereal', 'cola', 'cola', 'pasta', 'apple', 'orange', 'chips', 'milk', 'bread', 'water', 'eggs']);
  G.player.pos.set(11.2, 0, -2.2); G.player.yaw = 0.05; G.player.pitch = -0.42;
});
await page.waitForTimeout(1500);
await page.screenshot({ path: 'tests/out/basket_1.png' });
// a real shopper picks items: the basket fills while shopping
await g(() => { const G = window.game; G.timeScale = 6; for (const ref of G.shelves.refs.values()) { if (ref.f.def.cat === 'fixed') continue; const pid = ref.slot.def.kind === 'produce' ? 'apple' : ref.slot.def.kind === 'shelf' ? 'cereal' : null; if (pid) G.shelves.place(ref, pid, 30, 0); } G.sim.openStore(); });
let seen = 0;
for (let i = 0; i < 40 && !seen; i++) { await page.waitForTimeout(800); seen = await g(() => window.game.customers.list.filter((c) => c.agent.human.propItems && c.basket.length).length); }
console.log('shoppers with visible items in basket/cart:', seen);
console.log(logs.join('\n') || 'no errors');
await browser.close();
