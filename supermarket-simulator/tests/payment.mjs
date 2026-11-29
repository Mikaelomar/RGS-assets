// Payment flows with real touches: card CHARGE, cash "Count for me", manual card entry setting.
import { chromium } from '/opt/node-tools/node_modules/playwright/index.mjs';
const browser = await chromium.launch({ args: ['--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist'] });
const results = [];
for (const [w, hgt, tag] of [[412, 892, 'portrait'], [730, 304, 'short']]) {
  const ctx = await browser.newContext({ viewport: { width: w, height: hgt }, hasTouch: true, isMobile: true, deviceScaleFactor: 1 });
  const page = await ctx.newPage();
  const errors = [];
  page.on('pageerror', (e) => errors.push(e.message));
  const cdp = await ctx.newCDPSession(page);
  const tapAt = async (x, y) => { await cdp.send('Input.dispatchTouchEvent', { type: 'touchStart', touchPoints: [{ x, y, id: 1 }] }); await page.waitForTimeout(60); await cdp.send('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [] }); };
  const tapSel = async (sel) => { const b = await page.locator(sel).first().boundingBox(); if (!b) throw new Error('missing ' + sel); await tapAt(b.x + b.width / 2, b.y + b.height / 2); };
  const g = (fn, arg) => page.evaluate(fn, arg);
  const ok = (name, cond) => results.push(`${cond ? 'PASS' : 'FAIL'} ${tag}: ${name}`);
  await page.goto('http://localhost:5173/?fixedres&season=none', { waitUntil: 'load' });
  await page.waitForFunction(() => window.game && document.querySelector('.title-screen'), null, { timeout: 90000 });
  await page.tap('text=NEW GAME'); await page.waitForTimeout(300); await page.tap('input[type=checkbox]'); await page.tap('text=OPEN MY SHOP'); await page.waitForTimeout(2000);
  await g(() => window.game.ui.closeAll());
  // serve one customer at the register, pay = card | cash; returns once the belt is scanned
  const serve = async (pay, basket, cashGiven) => {
    await g(([pay, basket]) => {
      const G = window.game; // store stays closed: no other shoppers join the queue
      const f0 = [...G.furniture.items.values()].find((f) => f.def.id === 'checkout');
      const cu = G.customers.spawn(true); cu.returnPid = null; cu.coupon = 0; cu.pay = pay; cu.list = []; cu.basket = basket.map(([pid, price]) => ({ pid, exp: 0, price }));
      const q = G.furniture.local(f0, -0.7, 0, 0.85); cu.agent.pos.set(q.x, 0, q.z); G.customers.goToCheckout(cu);
      G.timeScale = 6; if (!G.checkout.active) G.checkout.enter(f0);
    }, [pay, basket]);
    for (let i = 0; i < 40; i++) { await page.waitForTimeout(600); if (await g(() => [...window.game.checkout.counters.values()].find((c) => !c.self)?.phase === 'scan')) break; }
    await g(() => { window.game.timeScale = 1; });
    await g((given) => { const G = window.game; const c = [...G.checkout.counters.values()].find((c) => !c.self); for (const it of c.items) if (!it.scanned) G.checkout.scan(c, it); if (given) window.__cashGiven = given; }, cashGiven ?? 0);
    await page.waitForTimeout(900);
    if (cashGiven) await g((given) => { const G = window.game; const c = [...G.checkout.counters.values()].find((c) => !c.self); if (c.phase === 'pay') { G.checkout.closeDrawer(); c.cashGiven = given; G.checkout.openDrawer(); } }, cashGiven);
  };
  // ---- card: CHARGE
  const served0 = await g(() => window.game.state.today.served);
  await serve('card', [['cereal', 2.49], ['apple', 0.59], ['apple', 0.51]]);
  ok('card terminal shows the amount due', (await g(() => document.querySelector('.pospad .disp span')?.textContent)) === '$3.59');
  await page.screenshot({ path: `tests/out/pay_${tag}_card.png` });
  await tapSel('.pospad .charge');
  await page.waitForTimeout(500);
  const status = await g(() => document.querySelector('.pospad .pos-status')?.textContent ?? '(closed)');
  await page.waitForTimeout(1800);
  ok(`card CHARGE completes the sale (status seen: ${status})`, (await g(() => window.game.state.today.served)) === served0 + 1);
  // ---- cash: Count for me (total 3.59, customer gave 5.00 -> change 1.41)
  await page.waitForTimeout(800);
  await serve('cash', [['cereal', 2.49], ['apple', 0.59], ['apple', 0.51]], 5);
  ok('drawer shows the change due', /1\.41/.test(await g(() => document.querySelector('.drawer .info .due')?.textContent ?? '')));
  await tapSel('.drawer .autocount');
  await page.waitForTimeout(400);
  const counted = await g(() => [...document.querySelectorAll('.drawer .given span')].map((s) => s.textContent.replace(' ✕', '')).join(' '));
  const giveTxt = await g(() => document.querySelector('.drawer .give')?.textContent);
  await page.screenshot({ path: `tests/out/pay_${tag}_cash.png` });
  ok(`Count for me gives exact change (${counted}; button "${giveTxt}")`, giveTxt === 'GIVE $1.41 ✓');
  const money0 = await g(() => window.game.state.money);
  await tapSel('.drawer .give');
  await page.waitForTimeout(800);
  ok('cash sale completed without overpaying', (await g(() => window.game.state.today.served)) === served0 + 2 && (await g(() => window.game.state.today.expenses.cashErrors ?? 0)) === 0);
  void money0;
  // ---- manual card mode (setting)
  await g(() => { window.game.manualCard = true; });
  await page.waitForTimeout(500);
  await serve('card', [['cereal', 2.49]]);
  ok('manual mode shows the keypad with the amount to type', (await g(() => !!document.querySelector('.pospad .keys') && /TYPE \$2\.49/.test(document.querySelector('.pospad .disp small')?.textContent ?? ''))));
  for (const d of '249') await tapSel(`.pospad .keys button:text-is("${d}")`);
  await tapSel('.pospad .keys button.ok');
  await page.waitForTimeout(800);
  ok('manual keypad still works', (await g(() => window.game.state.today.served)) === served0 + 3);
  if (errors.length) results.push(`  page errors (${tag}): ${[...new Set(errors)].join(' | ')}`);
  await ctx.close();
}
console.log(results.join('\n'));
await browser.close();
