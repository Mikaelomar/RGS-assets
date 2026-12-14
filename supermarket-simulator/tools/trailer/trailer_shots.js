// Shot list for the trailer. Each shot: dur (s), setup() (async, may simulate ahead), frame(t) before the game frame, after(t).
(() => {
  const G = window.game;
  const TR = window.TR;
  const S = TR.shots;
  const P = () => TR.aspect === '9x16';
  const rnd = (a, b) => a + Math.random() * (b - a);
  const fur = (id, x, z) => [...G.furniture.items.values()].find((f) => f.def.id === id && Math.abs(f.s.x - x) < 0.05 && Math.abs(f.s.z - z) < 0.05);
  const counterOf = (f) => G.checkout.counters.get(f.s.uid);
  const screenOf = (v) => {
    const p = v.clone().project(G.engine.camera);
    return [(p.x + 1) / 2 * innerWidth, (1 - p.y) / 2 * innerHeight];
  };
  TR.SFX = []; // {t (shot-relative), kind} collected for the soundtrack
  const sfx = (kind, t, gain = 1) => TR.SFX.push({ shot: TR.shot.name, t, kind, gain });

  /** Busy mega store, daytime. Shoppers everywhere, cashiers at work. */
  TR.megaDay = async (opts = {}) => {
    Math.random = mulberry(opts.seed ?? 7);
    const s = TR.makeStore('mega', { xmas: !!opts.xmas });
    s.minutes = opts.minutes ?? 11.5 * 60;
    if (opts.closeHour) s.closeHour = opts.closeHour;
    TR.load(s, opts.cinematic ?? true);
    // staff come in and take their places
    TR.simRun(opts.staffWarm ?? 22);
    G.state.minutes = s.minutes;
    // shoppers all over the floor
    const aisleZ = [-8.6, -12.7, -17.0, -21.1, -25.1, -29.4];
    const n = opts.shoppers ?? 26;
    for (let i = 0; i < n; i++) {
      const z = aisleZ[i % aisleZ.length] + rnd(-0.4, 0.4);
      const x = rnd(4, 60);
      const nw = G.nav.nearestWalkable(x, z, false, 3);
      if (!nw) continue;
      TR.shopper(nw[0], nw[1], [x - 7, z - 2.5, x + 7, z + 2.5], { cart: Math.random() < 0.6 });
    }
    // queues at the staffed registers
    for (const [x, k] of [[3.0, 2], [5.5, 2], [8.0, 2], [16.0, 1]]) for (let j = 0; j < k; j++) TR.checkoutCustomer(x - 0.8, -6.5 - j * 1.2, 6 + j * 3, Math.random() < 0.6 ? 'card' : 'cash', Math.random() < 0.6);
    TR.simRun(opts.warm ?? 6);
    G.state.minutes = s.minutes;
  };
  // deterministic randomness per shot
  function mulberry(a) {
    return function () {
      a |= 0; a = (a + 0x6d2b79f5) | 0;
      let t = Math.imul(a ^ (a >>> 15), 1 | a);
      t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
      return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
    };
  }
  TR.mulberry = mulberry;

  // ---------------------------------------------------------------- S1: walk into the store
  S.enter = {
    name: 'enter', dur: 4.0,
    async setup() {
      await TR.megaDay({ seed: 11 });
      // nobody walks through the door we film: during this shot shoppers come and go by the other entrance
      const d2 = TR.mods.layout.DOORS.find((d) => d.id === 'd_entr2');
      G.customers.entrances = () => [d2];
      Math.random = mulberry(21);
      for (const c of [...G.customers.list]) {
        const nearDoor = c.pos.x > 6 && c.pos.x < 18 && c.pos.z > -9 && c.pos.z < 7;
        if (nearDoor || ['leave', 'exit', 'approach', 'enter', 'steal'].includes(c.state)) c.dispose();
      }
      G.customers.list = G.customers.list.filter((c) => !c.removed);
      TR.walker(2, 2.4, 40);
      TR.walker(26, 3.9, -20);
      TR.walker(18, 1.6, -20);
      TR.simRun(0.6);
      G.state.minutes = 11.5 * 60;
      const f = TR.fovFor(62);
      const keys = [
        { t: 0, p: [12.7, 1.8, 9.2], l: [12.2, 1.9, 0] },
        { t: 2.3, p: [12.35, 1.72, 1.8], l: [12.6, 1.55, -6] },
        { t: 4.0, p: [12.9, 1.72, -4.6], l: [21, 1.25, -12.5] },
      ];
      TR.cam = (t) => { const k = TR.path(keys, t); TR.setCam(k.p, k.l, f); };
      TR.caption({ kick: 'RUN YOUR OWN', big: 'SUPERMARKET', pos: 'bottom', from: 0.2, to: 3.85 });
    },
    frame() {
      // keep a little personal space around the lens
      const cam = G.engine.camera.position;
      for (const c of G.customers.list) if (Math.hypot(c.pos.x - cam.x, c.pos.z - cam.z) < 1.7) c.dispose();
      G.customers.list = G.customers.list.filter((c) => !c.removed);
    },
  };

  // ---------------------------------------------------------------- S2: aisle dolly with shoppers
  S.aisle = {
    name: 'aisle', dur: 4.0,
    async setup() {
      await TR.megaDay({ seed: 5 });
      Math.random = mulberry(33);
      // shoppers in this aisle (between rows -10.6 and -14.8, x 14..23)
      const area = [14.2, -14.0, 22.4, -11.4];
      for (const c of [...G.customers.list]) if (c.pos.x > 12 && c.pos.x < 18 && c.pos.z > -14.2 && c.pos.z < -11.2) c.dispose();
      G.customers.list = G.customers.list.filter((c) => !c.removed);
      for (const [x, cart] of [[18.4, true], [20.2, false], [21.8, true], [23.5, false]]) TR.shopper(x, -12.7 + rnd(-0.3, 0.3), area, { cart, items: cart ? 8 : 3 });
      TR.simRun(2.2);
      G.state.minutes = 11.5 * 60;
      const f = TR.fovFor(58);
      const keys = [
        { t: 0, p: [14.4, 1.62, -12.95], l: [22, 1.25, -12.4] },
        { t: 4.0, p: [18.0, 1.58, -12.6], l: [25, 1.15, -13.3] },
      ];
      TR.cam = (t) => { const k = TR.path(keys, t); TR.setCam(k.p, k.l, f); };
      TR.caption({ kick: 'SELL', big: '130+ PRODUCTS', color: 'blue', sub: 'Fresh food, frozen, bakery, drinks…', pos: 'bottom', from: 0.2, to: 3.85 });
    },
  };

  // ---------------------------------------------------------------- S3: first-person stocking
  S.stock = {
    name: 'stock', dur: 4.0,
    async setup() {
      await TR.megaDay({ seed: 3, cinematic: false });
      // an eye-level gondola slot on the aisle side of row -19.2 (aisle at z -17)
      const refs = [...G.shelves.refs.values()].filter((r) => r.f.def.id === 'gondola' && Math.abs(r.f.s.z + 19.2) < 0.01 && r.f.s.x > 24 && r.f.s.x < 30 && r.slot.access.z > -19 && r.slot.center.y > 0.95 && r.slot.center.y < 1.3);
      refs.sort((a, b) => a.slot.center.x - b.slot.center.x);
      const PM = (await import('/src/data/products.ts')).PRODUCT_MAP;
      let ref = null, pid = null;
      for (const r of refs) {
        const cand = ['cereal', 'chips', 'cornflakes', 'pasta', 'beans', 'soup', 'noodles', 'cola'].find((id) => PM.get(id) && G.shelves.capacity(r, id) >= 12);
        if (cand) { ref = r; pid = cand; break; }
      }
      if (!ref) { ref = refs[0]; pid = ref.stock.pid; }
      // empty the slot and assign our product
      ref.stock.pid = pid; ref.stock.count = 0; ref.stock.batches = [];
      G.shelves.syncRef(ref);
      // clear people out of this aisle
      for (const c of [...G.customers.list]) if (Math.abs(c.pos.z + 17) < 1.4 && c.pos.x > 21 && c.pos.x < 34) c.dispose();
      G.customers.list = G.customers.list.filter((c) => !c.removed);
      const p = PM.get(pid);
      const n = (G.boxes.items.size || 0) + 1;
      const rt = G.addBoxState({ uid: 99100 + n, pid, count: Math.max(p.perBox, 24), exp: 0, x: ref.slot.access.x, y: 0.02, z: ref.slot.access.z + 0.5, ry: 0, kind: 'box' });
      G.pickUp(rt, true);
      const c = ref.slot.center;
      const ax = ref.slot.access.x, az = ref.slot.access.z + 0.62;
      TR.ref = ref;
      TR.stockFn = (t) => {
        const sway = Math.sin(t * 1.3) * 0.02;
        TR.lookFrom([ax + 0.3 - t * 0.06, 0, az], [c.x + sway, c.y + 0.02, c.z]);
      };
      TR.stockFn(0);
      TR.nextPut = 0.55;
      G.player.locked = false;
      G.ui.hud.setVisible(true);
      TR.vignette(0);
      TR.caption({ kick: 'KEEP THE', big: 'SHELVES FULL', color: 'green', pos: 'top', topP: P() ? '20%' : '17%', from: 0.2, to: 3.85 });
    },
    frame(t) {
      TR.stockFn(t);
      // shoppers stay out of the shot (they would walk through the player)
      for (const cu of G.customers.list) {
        const dx = cu.pos.x - G.player.pos.x, dz = cu.pos.z - G.player.pos.z;
        if (Math.hypot(dx, dz) < 2.6 && Math.abs(dz) < 1.6) cu.dispose();
      }
      G.customers.list = G.customers.list.filter((c) => !c.removed);
      if (t >= TR.nextPut && t < 3.7) {
        TR.nextPut += 0.21;
        const before = TR.ref.stock.count;
        G.actions.actSlot(TR.ref, 'tap');
        if (TR.ref.stock.count > before) sfx('pop', t, 0.8);
        TR.tapPulse = t;
      }
    },
    after(t) {
      // a finger tapping the hand button
      const btn = document.querySelector('.btn-round.main');
      if (btn && t < 3.75) {
        const b = btn.getBoundingClientRect();
        const k = Math.max(0, 1 - (t - (TR.tapPulse ?? -9)) / 0.18);
        TR.tapFx(b.x + b.width / 2, b.y + b.height / 2, k * 0.9, 0.75 + (1 - k) * 0.6);
      } else TR.tapFx(0, 0, 0);
    },
  };

  // ---------------------------------------------------------------- S4: player at the checkout
  S.checkout = {
    name: 'checkout', dur: 6.0,
    async setup() {
      await TR.megaDay({ seed: 9, cinematic: false });
      const f = fur('checkout', 18.5, -2.6);
      const c = counterOf(f);
      if (c.cashier !== null) G.checkout.releaseCashier(c.cashier);
      // nobody else at this register
      for (const cu0 of [...c.queue, ...(c.serving ? [c.serving] : [])]) cu0.dispose();
      c.queue = []; c.serving = null; c.phase = 'idle';
      G.checkout.clearBelt(c);
      G.customers.list = G.customers.list.filter((x) => !x.removed);
      G.player.pos.set(19.4, 0, -1.7);
      G.checkout.enter(f);
      G.ui.hud.setVisible(true);
      TR.vignette(0);
      Math.random = mulberry(77);
      const q = G.furniture.local(f, -1.4, 0, 0.85);
      const pay = TR.payCash ? 'cash' : 'card';
      const cu = TR.checkoutCustomer(q.x, q.z, 9, pay, true);
      cu.pay = pay;
      // pick tasty-looking products for the belt
      const pids = ['milk', 'apple', 'cereal', 'cola', 'bread', 'cheese', 'banana', 'eggs', 'chips'];
      const PM = (await import('/src/data/products.ts')).PRODUCT_MAP;
      cu.basket = pids.filter((p) => PM.get(p)).map((pid) => ({ pid, exp: 0, price: G.shelves.priceOf(pid), from: undefined }));
      while (cu.basket.length < 8) cu.basket.push({ pid: 'apple', exp: 0, price: G.shelves.priceOf('apple'), from: undefined });
      cu.agent.human.setPropItems(cu.basket.map((b) => b.pid));
      TR.cu = cu;
      for (let i = 0; i < 300 && !(c.phase === 'scan' && c.serving === cu); i++) TR.simRun(0.1);
      const q2 = G.furniture.local(f, -3.2, 0, 0.85);
      TR.checkoutCustomer(q2.x, q2.z, 6, 'card', false);
      TR.simRun(0.5);
      TR.counter = c;
      TR.nextScan = 0.45;
      TR.charged = false;
      TR.payAt = undefined;
      TR.counted = TR.gave = false;
      TR.caption({ kick: 'SCAN ITEMS &', big: 'GET PAID', color: 'gold', pos: 'top', topP: P() ? '30%' : '22%', from: 0.2, to: 5.85 });
    },
    frame(t) {
      const c = TR.counter;
      if (c.phase === 'scan' && t >= TR.nextScan) {
        const it = c.items.find((i) => !i.scanned);
        if (it) {
          const [x, y] = screenOf(it.mesh.position.clone().setY(it.mesh.position.y + 0.04));
          TR.tapAt = [x, y, t];
          G.checkout.scan(c, it);
          sfx('beep', t, 1);
        }
        TR.nextScan = t + 0.24;
      }
      if (c.phase === 'pay' && !TR.charged && t >= Math.max(TR.payAt ?? 9, 0)) {
        const btn = document.querySelector('.pospad .charge');
        if (btn) {
          const b = btn.getBoundingClientRect();
          TR.tapAt = [b.x + b.width / 2, b.y + b.height / 2, t];
          G.checkout.chargeCard();
          TR.charged = t;
          sfx('key', t, 0.8);
          sfx('approved', t + 0.85, 1);
          sfx('chaching', t + 1.3, 0.9);
        }
      }
      // cash: the register counts the change, then the player hands it over
      if (c.phase === 'pay' && c.serving?.pay === 'cash' && TR.payAt !== undefined && t >= TR.payAt) {
        const press = (sel) => {
          const b = document.querySelector(sel);
          if (!b) return false;
          const r = b.getBoundingClientRect();
          TR.tapAt = [r.x + r.width / 2, r.y + r.height / 2, t];
          b.click();
          return true;
        };
        if (!TR.counted && press('.drawer .autocount')) { TR.counted = t; sfx('click', t, 0.7); sfx('coins', t + 0.05, 0.8); }
        else if (TR.counted && !TR.gave && t >= TR.counted + 1.1 && press('.drawer .give')) { TR.gave = t; sfx('chaching', t + 0.1, 0.9); }
      }
      if (c.phase === 'pay' && TR.payAt === undefined) { TR.payAt = t + 0.55; sfx('drawer', t, 0.6); }
    },
    after(t) {
      const tp = TR.tapAt;
      if (tp && t - tp[2] < 0.22) {
        const k = 1 - (t - tp[2]) / 0.22;
        TR.tapFx(tp[0], tp[1], k * 0.95, 0.6 + (1 - k) * 0.7);
      } else TR.tapFx(0, 0, 0);
    },
  };

  // ---------------------------------------------------------------- cash payment: the drawer counts the change
  S.cash = {
    name: 'cash', dur: 6.0,
    async setup() {
      TR.payCash = true;
      try { await S.checkout.setup(); } finally { TR.payCash = false; }
      TR.caption({ kick: 'COUNT THE', big: 'CHANGE', color: 'green', pos: 'top', topP: P() ? '30%' : '22%', from: 0.2, to: 5.85 });
    },
    frame: (t) => S.checkout.frame(t),
    after: (t) => S.checkout.after(t),
  };

  // ---------------------------------------------------------------- S5: ordering on the phone app
  S.order = {
    name: 'order', dur: 4.0,
    async setup() {
      await TR.megaDay({ seed: 4, cinematic: false, shoppers: 10 });
      for (const c of [...G.customers.list]) if (Math.hypot(c.pos.x - 16.8, c.pos.z + 8.6) < 3.5) c.dispose();
      G.customers.list = G.customers.list.filter((c) => !c.removed);
      TR.lookFrom([16.8, 0, -8.6], [22, 1.2, -10.6]);
      G.ui.hud.setVisible(true);
      TR.vignette(0);
      TR.frame(0, false);
      G.app.open('market');
      TR.flushTimers();
      TR.orderSteps = [];
      TR.caption({ kick: 'ORDER', big: 'FRESH STOCK', color: 'blue', pos: 'bottom', from: 0.2, to: 3.85 });
    },
    frame(t) {
      const scroller = document.querySelector('.window .scroll');
      if (scroller) scroller.scrollTop = Math.max(0, TR.ease(Math.min(1, t / 1.1)) * 150);
      const steps = TR.orderSteps;
      const tapEl = (sel, i, at) => {
        if (t < at || steps.includes(sel + i)) return;
        const els = [...document.querySelectorAll('.window button')].filter((e) => { const r = e.getBoundingClientRect(); return e.textContent.trim() === 'ADD' && r.width > 0 && r.top > 90 && r.bottom < innerHeight - 30; });
        const e = els[i];
        if (!e) return;
        steps.push(sel + i);
        const r = e.getBoundingClientRect();
        TR.tapAt = [r.x + r.width / 2, r.y + r.height / 2, t];
        e.click();
        sfx('click', t, 0.7);
      };
      tapEl('add', 0, 1.2);
      tapEl('add', 1, 1.55);
      tapEl('add', 3, 1.9);
      if (t >= 2.55 && !steps.includes('order')) {
        const b = [...document.querySelectorAll('.window button')].find((e) => e.textContent.trim() === 'BUY' && e.getBoundingClientRect().width > 0);
        if (b) {
          steps.push('order');
          const r = b.getBoundingClientRect();
          TR.tapAt = [r.x + r.width / 2, r.y + r.height / 2, t];
          b.click();
          sfx('chaching', t + 0.05, 0.9);
        }
      }
      // back to the store: the order confirmation shows over the game
      if (t >= 3.15 && !steps.includes('close')) {
        steps.push('close');
        const x = document.querySelector('.overlay .wclose');
        if (x) { const r = x.getBoundingClientRect(); TR.tapAt = [r.x + r.width / 2, r.y + r.height / 2, t]; }
        G.app.close();
        sfx('click', t, 0.6);
      }
    },
    after: (t) => S.checkout.after(t),
  };

  // ---------------------------------------------------------------- S6: delivery truck
  S.truck = {
    name: 'truck', dur: 4.0,
    async setup() {
      await TR.megaDay({ seed: 6, shoppers: 14 });
      G.state.money = 286420.75;
      const PM = (await import('/src/data/products.ts')).PRODUCT_MAP;
      const lines = ['cola', 'cereal', 'milk', 'chips', 'pasta'].filter((p) => PM.get(p)).map((pid, i) => ({ pid, qty: i < 3 ? 2 : 1 }));
      lines.push({ pid: 'water', qty: 1 });
      G.orders.place(lines, true);
      TR.flushTimers();
      document.querySelectorAll('.toast').forEach((e) => e.remove());
      // the truck is just around the corner
      for (const c of [...G.customers.list]) if (c.pos.x > -8 && c.pos.x < 14 && c.pos.z > -0.5 && c.pos.z < 6) c.dispose();
      G.customers.list = G.customers.list.filter((c) => !c.removed);
      for (const o of G.state.orders) G.orders.timers.set(o.uid, 0);
      G.orders.update(1 / 60);
      const tr = G.orders.trucks[0];
      tr.x = -6.7 + 14;
      G.timeScale = 1.8;
      const f = TR.fovFor(56);
      const keys = [
        { t: 0, p: [4.6, 1.7, 1.6], l: [-5.0, 1.6, 6.4] },
        { t: 4.0, p: [3.4, 1.65, 1.9], l: [-5.5, 1.2, 4.6] },
      ];
      TR.cam = (t) => { const k = TR.path(keys, t); TR.setCam(k.p, k.l, f); };
      TR.caption({ kick: 'UNLOAD', big: 'DELIVERIES', pos: 'top', from: 0.25, to: 3.85 });
      sfx('truck', 0, 1);
    },
    frame(t) {
      const cam = G.engine.camera.position;
      for (const c of G.customers.list) if (Math.hypot(c.pos.x - cam.x, c.pos.z - cam.z) < 3.2) c.dispose();
      G.customers.list = G.customers.list.filter((c) => !c.removed);
      const tr = G.orders.trucks[0];
      if (tr && tr.phase === 'unload' && !TR.unloadMark) { TR.unloadMark = true; sfx('brake', t, 0.8); }
      const n = G.boxes.items.size;
      if (TR.lastBoxes !== undefined && n > TR.lastBoxes) sfx('thud', t, 0.8);
      TR.lastBoxes = n;
    },
  };

  // ---------------------------------------------------------------- S7: staff at work
  S.staff = {
    name: 'staff', dur: 4.0,
    async setup() {
      await TR.megaDay({ seed: 8, warm: 9 });
      const f = TR.fovFor(60);
      const keys = [
        { t: 0, p: [0.9, 1.85, -0.65], l: [8.6, 1.05, -4.6] },
        { t: 4.0, p: [2.6, 1.8, -0.7], l: [10.2, 1.0, -4.9] },
      ];
      TR.cam = (t) => { const k = TR.path(keys, t); TR.setCam(k.p, k.l, f); };
      TR.caption({ kick: 'HIRE', big: 'YOUR TEAM', color: 'blue', sub: 'Cashiers · stockers · cleaners', pos: 'top', from: 0.2, to: 3.85 });
    },
    frame(t) {
      for (const c of G.checkout.counters.values()) {
        if (c.phase === 'scan' && c.cashier !== null && c.timer > 0.8) { /* employee scans on their own */ }
      }
      void t;
    },
  };

  // ---------------------------------------------------------------- S8: growth montage
  S.grow = {
    name: 'grow', dur: 6.0,
    async setup() {
      TR.growStage = -1;
      TR.caption({ big: 'GROW YOUR STORE', color: 'gold', pos: 'top', from: 0.1, to: 5.9 });
    },
    async stage(i) {
      const kind = ['corner', 'medium', 'mega'][i];
      Math.random = mulberry(50 + i);
      const s = TR.makeStore(kind);
      s.minutes = 12 * 60;
      TR.load(s, true);
      TR.simRun(8);
      const w = { corner: 16, medium: 32, mega: 64 }[kind];
      for (let k = 0; k < { corner: 3, medium: 9, mega: 22 }[kind]; k++) {
        const x = rnd(3, w - 3), z = rnd(-5, kind === 'corner' ? -6.5 : kind === 'medium' ? -14 : -29);
        const nw = G.nav.nearestWalkable(x, z, false, 3);
        if (nw) TR.shopper(nw[0], nw[1], null, { cart: kind !== 'corner' && Math.random() < 0.6 });
      }
      for (let k = 0; k < 4; k++) TR.walker(rnd(-30, 80), rnd(1.4, 4.4), Math.random() < 0.5 ? -40 : 100);
      TR.simRun(4);
      G.state.minutes = 12 * 60;
      TR.growKind = kind;
    },
    frame(t) {
      const i = Math.min(2, Math.floor(t / 2));
      if (i !== TR.growStage) {
        TR.growStage = i;
        TR.needStage = i; // done by the runner (async)
      }
      const lt = t - i * 2;
      const f = TR.fovFor(50);
      // same framing every time: the store grows into the empty lots around it
      const cx = 24, base = [cx, 31, 30];
      const push = TR.ease(lt / 2) * 1.0;
      TR.cam = () => TR.setCam([base[0], base[1] - push * 1.4, base[2] - push * 1.8], [cx, 0, -12], f);
      TR.tier(['CORNER SHOP', 'SUPERMARKET', 'MEGA HYPERMARKET'][i], ['LEVEL 1', 'LEVEL 14', 'LEVEL 118'][i]);
      TR.tierAnim(lt, 0.05, 1.95);
      TR.flash(Math.max(0, 1 - lt / 0.2) * (i > 0 ? 0.7 : 0));
      if (lt < 1 / 30 + 1e-6 && i > 0) sfx('whoosh', t, 1);
      if (lt < 1 / 30 + 1e-6) sfx('hit', t, i === 2 ? 1 : 0.7);
    },
  };

  // ---------------------------------------------------------------- S9: Christmas night
  S.xmas = {
    name: 'xmas', dur: 4.0,
    async setup() {
      await TR.megaDay({ seed: 12, xmas: true, minutes: 22.2 * 60, closeHour: 24, shoppers: 18 });
      TR.lastShot = 'xmas';
      Math.random = mulberry(99);
      for (let k = 0; k < 5; k++) TR.walker(rnd(-10, 60), rnd(1.4, 4.4), Math.random() < 0.5 ? -40 : 100);
      TR.simRun(1);
      G.state.minutes = 22.2 * 60;
      G.daylight.snow = 1;
      const f = TR.fovFor(56);
      const keys = [
        { t: 0, p: [23.5, 2.4, 10.2], l: [30.5, 2.1, -1] },
        { t: 4.0, p: [28.5, 2.2, 9.0], l: [33.5, 1.9, -2] },
      ];
      TR.cam = (t) => { const k = TR.path(keys, t); TR.setCam(k.p, k.l, f); };
      TR.caption({ kick: 'SEASONAL', big: 'EVENTS', color: 'green', sub: 'Christmas, snow, day & night', pos: 'bottom', from: 0.2, to: 3.9 });
    },
    frame() { G.state.minutes = 22.2 * 60; G.daylight.snow = 1; },
  };

  // ---------------------------------------------------------------- S10: end card
  S.end = {
    name: 'end', dur: 6.0,
    async setup() {
      // keep the Christmas night scene from the previous shot (set it up when this shot is rendered on its own), rise up and away
      if (TR.lastShot !== 'xmas') await S.xmas.setup();
      TR.caption(null);
      const f = TR.fovFor(56);
      const keys = [
        { t: 0, p: [28.5, 2.2, 9.0], l: [33.5, 1.9, -2] },
        { t: 6.0, p: [31, 9.5, 24], l: [31, 1.5, -8], ease: (x) => 1 - Math.pow(1 - x, 2) },
      ];
      TR.cam = (t) => { const k = TR.path(keys, t); TR.setCam(k.p, k.l, f); };
      sfx('hit', 0, 1);
    },
    frame(t) {
      G.state.minutes = 22.2 * 60;
      G.daylight.snow = 1;
      TR.endCard(Math.min(1, t / 0.45));
      TR.endParts(t);
      TR.fade(Math.max(0, (t - 5.4) / 0.6));
    },
  };
})();
