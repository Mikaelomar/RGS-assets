// door signs must read correctly (not mirrored) from the corridor
import { chromium } from '/opt/node-tools/node_modules/playwright/index.mjs';
const browser = await chromium.launch({ args: ['--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist'] });
const page = await browser.newPage({ viewport: { width: 900, height: 420 } });
const errors = [];
page.on('pageerror', (e) => errors.push(e.message));
const g = (fn, arg) => page.evaluate(fn, arg);
await page.goto('http://localhost:5173/?fixedres&season=none', { waitUntil: 'load' });
await page.waitForFunction(() => window.game && document.querySelector('.title-screen'), null, { timeout: 90000 });
await page.click('text=NEW GAME'); await page.waitForTimeout(300); await page.click('input[type=checkbox]'); await page.click('text=OPEN MY SHOP'); await page.waitForTimeout(2000);
await g(() => { const G = window.game; G.ui.closeAll(); G.state.level = 9; G.state.rooms.push('storage', 'office', 'corridor', 'breakroom'); G.rebuildStore(); });
const shots = [['trash', -6.2, -29.5, -Math.PI / 2], ['corridor_north', -5.6, -20, Math.PI], ['corridor_south', -5.6, -14, 0]];
for (const [name, x, z, yaw] of shots) {
  await g(([x, z, yaw]) => { const G = window.game; G.ui.closeAll(); G.player.pos.set(x, 0, z); G.player.yaw = yaw; G.player.pitch = 0.12; }, [x, z, yaw]);
  await page.waitForTimeout(1200);
  await page.screenshot({ path: `tests/out/sign_${name}.png` });
}
console.log(errors.length ? errors.join('\n') : 'no errors');
await browser.close();
