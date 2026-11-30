// Injected into the game page: deterministic shot direction for the trailer capture.
// Virtual clock (setTimeout + CSS animations follow video time), store builders, camera paths, captions.
(() => {
  const G = window.game;
  const TR = (window.TR = { t: 0, cam: null, shot: null, aspect: '16x9', mods: {}, shots: {}, log: [] });
  const Vec3 = G.engine.camera.position.constructor;
  const FPS = 30;
  const DT = 1 / FPS;
  const clamp01 = (x) => Math.max(0, Math.min(1, x));
  const ease = (x) => { x = clamp01(x); return x * x * (3 - 2 * x); };
  const easeOut = (x) => 1 - Math.pow(1 - clamp01(x), 3);
  const lerp = (a, b, t) => a + (b - a) * t;
  TR.ease = ease;

  // ------------------------------------------------------------------ virtual clock
  const vt = { now: 0, q: [], id: 1 };
  const origClear = window.clearTimeout.bind(window);
  window.setTimeout = (fn, ms, ...args) => {
    const id = 1e7 + vt.id++;
    vt.q.push({ id, t: vt.now + Math.max(0, +ms || 0), fn, args });
    return id;
  };
  window.clearTimeout = (id) => {
    const i = vt.q.findIndex((e) => e.id === id);
    if (i >= 0) vt.q.splice(i, 1);
    else origClear(id);
  };
  TR.advance = (ms) => {
    const end = vt.now + ms;
    for (let guard = 0; guard < 2000; guard++) {
      let k = -1;
      for (let i = 0; i < vt.q.length; i++) if (vt.q[i].t <= end && (k < 0 || vt.q[i].t < vt.q[k].t)) k = i;
      if (k < 0) break;
      const e = vt.q.splice(k, 1)[0];
      vt.now = Math.max(vt.now, e.t);
      try { if (typeof e.fn === 'function') e.fn(...e.args); } catch (err) { TR.log.push('timer: ' + err.message); }
    }
    vt.now = end;
  };
  TR.flushTimers = () => TR.advance(60000);
  // CSS animations and transitions advance with video time
  TR.animStep = (ms) => {
    for (const a of document.getAnimations()) {
      if (!a.__tr) {
        a.__tr = true;
        a.pause();
        a.currentTime = 0;
        continue;
      }
      let end = Infinity;
      try { end = a.effect.getComputedTiming().endTime; } catch { /* */ }
      const ct = (a.currentTime ?? 0) + ms;
      if (isFinite(end) && ct >= end) { try { a.finish(); } catch { /* */ } }
      else a.currentTime = ct;
    }
  };

  // ------------------------------------------------------------------ overlay (captions, flash, end card)
  const css = document.createElement('style');
  css.textContent = `
  #tr-ov { position: fixed; inset: 0; pointer-events: none; z-index: 2147483000; font-family: 'Lilita One', 'Nunito', sans-serif; }
  #tr-ov .vig { position: absolute; inset: 0; background: radial-gradient(ellipse at center, rgba(0,0,0,0) 55%, rgba(0,0,0,0.38) 100%); opacity: 0; }
  #tr-ov .flash { position: absolute; inset: 0; background: #fff; opacity: 0; }
  #tr-ov .fade { position: absolute; inset: 0; background: #000; opacity: 0; }
  #tr-ov .cap { position: absolute; left: 0; right: 0; display: flex; flex-direction: column; align-items: center; gap: 0.18em; opacity: 0; }
  #tr-ov .cap .kick { font-size: var(--kick); color: #fff; letter-spacing: 0.04em; text-shadow: 0 0.06em 0 rgba(0,0,0,0.45), 0 0 0.5em rgba(0,0,0,0.55); }
  #tr-ov .cap .big { font-size: var(--big); color: #fff; line-height: 1; padding: 0.12em 0.42em 0.16em; border-radius: 0.22em;
     background: linear-gradient(180deg, #ff5a4e 0%, #e53935 55%, #c62828 100%); box-shadow: 0 0.09em 0 #8e1b1b, 0 0.2em 0.6em rgba(0,0,0,0.45);
     text-shadow: 0 0.05em 0 rgba(0,0,0,0.35); transform: rotate(-2deg); white-space: nowrap; }
  #tr-ov .cap .big.gold { background: linear-gradient(180deg, #ffd54f 0%, #ffb300 60%, #f57f17 100%); color: #3e2100; box-shadow: 0 0.09em 0 #a65d00, 0 0.2em 0.6em rgba(0,0,0,0.45); text-shadow: none; }
  #tr-ov .cap .big.green { background: linear-gradient(180deg, #66bb6a 0%, #43a047 60%, #2e7d32 100%); box-shadow: 0 0.09em 0 #1b5e20, 0 0.2em 0.6em rgba(0,0,0,0.45); }
  #tr-ov .cap .big.blue { background: linear-gradient(180deg, #42a5f5 0%, #1e88e5 60%, #1565c0 100%); box-shadow: 0 0.09em 0 #0d47a1, 0 0.2em 0.6em rgba(0,0,0,0.45); }
  #tr-ov .cap .sub { font-family: 'Nunito', sans-serif; font-weight: 800; font-size: var(--sub); color: #fff; background: rgba(15,20,30,0.62); padding: 0.28em 0.8em; border-radius: 99px; margin-top: 0.35em; white-space: nowrap; }
  #tr-ov .tier { position: absolute; left: 0; right: 0; display: flex; justify-content: center; opacity: 0; }
  #tr-ov .tier span { font-size: var(--big); color: #fff; text-shadow: 0 0.07em 0 rgba(0,0,0,0.5), 0 0 0.6em rgba(0,0,0,0.6); letter-spacing: 0.03em; white-space: nowrap; }
  #tr-ov .tier small { display: block; font-family: 'Nunito', sans-serif; font-weight: 800; font-size: 0.32em; text-align: center; letter-spacing: 0.12em; opacity: 0.95; }
  #tr-ov .end { position: absolute; inset: 0; display: flex; flex-direction: column; align-items: center; justify-content: center; gap: 0.5em; opacity: 0;
     background: radial-gradient(ellipse at center, rgba(10,14,24,0.35) 0%, rgba(10,14,24,0.78) 100%); }
  #tr-ov .end .logo { text-align: center; line-height: 0.92; color: #fff; }
  #tr-ov .end .logo .l1 { font-size: var(--logo); letter-spacing: 0.02em; text-shadow: 0 0.06em 0 #b71c1c, 0 0.12em 0 rgba(0,0,0,0.35), 0 0 0.4em rgba(0,0,0,0.5); }
  #tr-ov .end .logo .l2 { font-size: calc(var(--logo) * 0.42); letter-spacing: 0.18em; color: #ffca28; text-shadow: 0 0.08em 0 rgba(0,0,0,0.5); }
  #tr-ov .end .tag { font-family: 'Nunito', sans-serif; font-weight: 800; color: #fff; font-size: var(--sub); opacity: 0.95; text-shadow: 0 2px 6px rgba(0,0,0,0.6); }
  #tr-ov .end .cta { margin-top: 0.4em; font-size: var(--cta); color: #fff; background: linear-gradient(180deg, #66bb6a 0%, #43a047 60%, #2e7d32 100%); padding: 0.22em 0.9em 0.26em; border-radius: 0.4em; box-shadow: 0 0.1em 0 #1b5e20, 0 0.25em 0.7em rgba(0,0,0,0.5); }
  #tr-ov .end .plat { font-family: 'Nunito', sans-serif; font-weight: 800; color: #fff; font-size: calc(var(--sub) * 0.95); letter-spacing: 0.08em; opacity: 0.9; margin-top: 0.3em; }
  #tr-ov .tapfx { position: absolute; width: 46px; height: 46px; margin: -23px 0 0 -23px; border-radius: 50%; border: 4px solid rgba(255,255,255,0.95); box-shadow: 0 0 0 3px rgba(0,0,0,0.25); opacity: 0; }
  `;
  document.head.appendChild(css);
  const ov = document.createElement('div');
  ov.id = 'tr-ov';
  ov.innerHTML = `<div class="vig"></div><div class="cap"></div><div class="tier"></div><div class="tapfx"></div><div class="end"></div><div class="flash"></div><div class="fade"></div>`;
  document.body.appendChild(ov);
  const el = (c) => ov.querySelector('.' + c);

  TR.setSizes = () => {
    const portrait = TR.aspect === '9x16';
    const w = innerWidth;
    const s = portrait ? w / 432 : w / 960;
    ov.style.setProperty('--kick', `${(portrait ? 30 : 34) * s}px`);
    ov.style.setProperty('--big', `${(portrait ? 44 : 62) * s}px`);
    ov.style.setProperty('--sub', `${(portrait ? 19 : 22) * s}px`);
    ov.style.setProperty('--logo', `${(portrait ? 58 : 92) * s}px`);
    ov.style.setProperty('--cta', `${(portrait ? 34 : 40) * s}px`);
  };

  // caption: {kick, big, sub, color, pos: 'top'|'bottom'|'mid', from, to}
  TR.caption = (c) => {
    TR.cap = c;
    const e = el('cap');
    if (!c) { e.style.opacity = 0; return; }
    e.innerHTML = `${c.kick ? `<div class="kick">${c.kick}</div>` : ''}${c.big ? `<div class="big ${c.color ?? ''}">${c.big}</div>` : ''}${c.sub ? `<div class="sub">${c.sub}</div>` : ''}`;
    const portrait = TR.aspect === '9x16';
    e.style.top = e.style.bottom = '';
    if (c.pos === 'bottom') e.style.bottom = portrait ? '13%' : '9%';
    else if (c.pos === 'mid') e.style.top = portrait ? '40%' : '36%';
    else e.style.top = portrait ? (c.topP ?? '14%') : (c.topP ?? '12%');
  };
  const capUpdate = (t) => {
    const c = TR.cap;
    const e = el('cap');
    if (!c) { e.style.opacity = 0; return; }
    const from = c.from ?? 0.15, to = c.to ?? (TR.shot.dur - 0.05);
    const k = (t - from) / 0.32;
    if (t < from || t > to) { e.style.opacity = 0; return; }
    const out = clamp01((to - t) / 0.22);
    const pop = k < 1 ? (k < 0.7 ? lerp(0.55, 1.08, easeOut(k / 0.7)) : lerp(1.08, 1, (k - 0.7) / 0.3)) : 1;
    e.style.opacity = Math.min(clamp01(k * 2.5), out);
    e.style.transform = `translateY(${(1 - out) * -14}px) scale(${pop})`;
  };
  TR.tier = (txt, sub) => {
    const e = el('tier');
    if (!txt) { e.style.opacity = 0; e.innerHTML = ''; return; }
    e.innerHTML = `<span>${txt}${sub ? `<small>${sub}</small>` : ''}</span>`;
    e.style.bottom = TR.aspect === '9x16' ? '16%' : '10%';
  };
  TR.tierAnim = (t, from, to) => {
    const e = el('tier');
    if (t < from || t > to) { e.style.opacity = 0; return; }
    const k = clamp01((t - from) / 0.25), out = clamp01((to - t) / 0.18);
    e.style.opacity = Math.min(k, out);
    e.style.transform = `scale(${lerp(1.25, 1, easeOut(k))})`;
  };
  TR.vignette = (a) => { el('vig').style.opacity = a; };
  TR.flash = (a) => { el('flash').style.opacity = a; };
  TR.fade = (a) => { el('fade').style.opacity = a; };
  TR.tapFx = (x, y, a, s = 1) => {
    const e = el('tapfx');
    e.style.left = x + 'px';
    e.style.top = y + 'px';
    e.style.opacity = a;
    e.style.transform = `scale(${s})`;
  };

  // ------------------------------------------------------------------ camera
  G.onFrameHook = () => { if (TR.cam) TR.cam(TR.t); };
  TR.fovFor = (f16) => (TR.aspect === '9x16' ? Math.min(98, f16 * 1.42) : f16);
  TR.setCam = (p, l, fov) => {
    const cam = G.engine.camera;
    cam.position.set(p[0], p[1], p[2]);
    cam.lookAt(l[0], l[1], l[2]);
    if (fov && Math.abs(cam.fov - fov) > 0.01) { cam.fov = fov; cam.updateProjectionMatrix(); }
    G.player.pos.set(p[0], 0, p[2]);
  };
  TR.path = (keys, t) => {
    // keys: [{t, p:[x,y,z], l:[x,y,z]}] eased between keys
    if (t <= keys[0].t) return keys[0];
    for (let i = 0; i < keys.length - 1; i++) {
      const a = keys[i], b = keys[i + 1];
      if (t <= b.t) {
        const k = (b.ease ?? ease)((t - a.t) / (b.t - a.t));
        return { p: a.p.map((v, j) => lerp(v, b.p[j], k)), l: a.l.map((v, j) => lerp(v, b.l[j], k)) };
      }
    }
    return keys[keys.length - 1];
  };
  TR.cinematic = (on) => {
    G.player.locked = on;
    G.ui.hud.setVisible(!on);
    TR.vignette(on ? 1 : 0);
  };
  /** First-person: put the player at p, looking at target l. */
  TR.lookFrom = (p, l) => {
    const dx = l[0] - p[0], dy = l[1] - (p[1] ?? 0) - 1.62, dz = l[2] - p[2];
    G.player.pos.set(p[0], p[1] ?? 0, p[2]);
    G.player.yaw = Math.atan2(-dx, -dz);
    G.player.pitch = Math.atan2(dy, Math.hypot(dx, dz));
  };

  // ------------------------------------------------------------------ stores
  TR.init = async () => {
    TR.mods.furn = await import('/src/data/furniture.ts');
    TR.mods.products = await import('/src/data/products.ts');
    TR.mods.newgame = await import('/src/game/newgame.ts');
    TR.mods.layout = await import('/src/game/layout.ts');
    TR.mods.season = await import('/src/game/Season.ts');
    G.stop();
    document.querySelector('.title-screen')?.remove();
    document.getElementById('boot-screen')?.remove();
    G.ads.canShowInterstitial = () => false;
    G.ads.maybeInterstitial = () => {};
    G.events.update = () => {};
    G.missions.bump = () => {};
    G.dialogs.levelUp = () => {};
    G.save = () => {};
    G.input.isTouch = true;
    // render at the full device resolution (the profile caps it at 2x)
    G.engine.profile.pixelRatio = window.devicePixelRatio;
    G.engine.setRenderScale(1);
    TR.setSizes();
    return true;
  };

  TR.setXmas = (on) => {
    TR.mods.season.setSeasonalEnabled(on);
  };

  let uid = 5000;
  const addF = (s, id, x, z, ry = 0) => {
    const def = TR.mods.furn.FURN_MAP.get(id);
    if (!def) throw new Error('no furniture ' + id);
    const f = { uid: uid++, id, x, z, ry, cond: 100, broken: false };
    if (def.slots) f.slots = def.slots.map(() => ({ pid: null, count: 0, batches: [] }));
    if (def.coolTarget !== undefined) f.temp = def.coolTarget;
    s.furniture.push(f);
    return f;
  };

  const stockAll = (s, maxLevel, xmas) => {
    const { PRODUCTS } = TR.mods.products;
    const { FURN_MAP } = TR.mods.furn;
    let k = 0;
    for (const f of s.furniture) {
      const def = FURN_MAP.get(f.id);
      if (!def.slots) continue;
      def.slots.forEach((sd, i) => {
        const list = PRODUCTS.filter((p) => p.display.includes(sd.kind) && p.level <= maxLevel && (xmas ? true : !p.season));
        if (!list.length) return;
        // seasonal goods first at Christmas so they are visible
        const seasonal = xmas ? list.filter((p) => p.season) : [];
        const p = seasonal.length && k % 3 === 0 ? seasonal[k % seasonal.length] : list[(k * 7 + i) % list.length];
        k++;
        f.slots[i] = { pid: p.id, count: 60, batches: [{ n: 60, exp: 0 }] };
      });
    }
  };

  const baseState = (name, level) => {
    const s = TR.mods.newgame.createNewGame(name);
    Object.assign(s, { level, xp: 0, tutorialDone: true, tutorial: 99, open: true, phase: 'open', minutes: 11 * 60, reputation: 4.7, weather: 'sunny', money: 48250.6, energy: 100 });
    s.licenses = TR.mods.products.CATEGORIES.map((c) => c.id);
    s.seasonsSeen = ['christmas-2025', 'christmas-2026', 'christmas-2027'];
    s.boxes = [];
    s.nextUid = 20000;
    return s;
  };
  const addPlots = (s, nExp) => {
    const { EXPANSIONS } = TR.mods.layout;
    for (let i = 0; i < nExp; i++) for (const [c, r] of EXPANSIONS[i].plots) s.plots.push(`${c},${r}`);
  };
  const STAFF_NAMES = [['Aino Laine', true], ['Omar Khan', false], ['Lucia Rossi', true], ['Ben Carter', false], ['Mei Chen', true], ['Jonas Berg', false], ['Sara Ali', true]];
  const hire = (s, roles) => {
    s.employees = roles.map((role, i) => ({ uid: 9001 + i, name: STAFF_NAMES[i % STAFF_NAMES.length][0], role, skill: 3, wage: 14, shiftStart: 6, shiftEnd: 24, energy: 100, morale: 92, look: 11 + i * 17, female: STAFF_NAMES[i % STAFF_NAMES.length][1], daysWorked: 60 }));
  };

  /** Furnish the sales floor of a cols x rows store (8 m plots, front wall at z = 0). */
  const furnish = (s, cols, rows, o) => {
    const X1 = cols * 8, Z1 = -rows * 8;
    const drop = new Set(['checkout', 'fruit_rack', 'shelf_small', 'mopbucket', 'kiosk', 'basket_stand', 'trash_bin']);
    s.furniture = s.furniture.filter((f) => !drop.has(f.id));
    o.lanes.forEach((x, i) => { addF(s, 'checkout', x, -2.6, -Math.PI / 2).laneNo = i + 1; });
    for (const d of o.doors) {
      addF(s, 'basket_stand', d - 2.4, -0.75, 0);
      addF(s, 'plant_decor', d + 2.2, -0.7, 0);
    }
    for (const [x, z, ry] of o.corrals ?? []) addF(s, 'cart_corral', x, z, ry);
    if (o.kiosk) addF(s, 'kiosk', o.kiosk[0], o.kiosk[1], -Math.PI / 2);
    for (const [id, x, z, ry] of o.extra ?? []) addF(s, id, x, z, ry ?? 0);
    // gondola rows with cross aisles
    for (const z of o.rows) {
      let x = o.rowStart ?? 3.4;
      const xEnd = X1 - (o.rowEndGap ?? 3.2);
      while (x + 2.0 <= xEnd) {
        for (let k = 0; k < 4 && x + 2.0 <= xEnd; k++) {
          addF(s, 'gondola', x + 1.0, z, 0);
          x += 2.04;
        }
        x += 3.0;
      }
    }
    // back wall: fridges and freezers
    if (o.backWall) {
      const seq = ['fridge_2', 'fridge_2', 'dairy_open', 'freezer_glass', 'freezer_glass', 'fridge_2', 'dairy_open'];
      let x = 1.6, i = 0;
      while (true) {
        const id = seq[i++ % seq.length];
        const w = TR.mods.furn.FURN_MAP.get(id).size[0];
        if (x + w > X1 - 1.4) break;
        addF(s, id, x + w / 2, Z1 + 0.43, 0);
        x += w + 0.04;
      }
    }
    // right wall: wall shelves
    if (o.rightWall) for (let z = o.rightWall[0]; z - 1.0 >= Z1 + 1.6; z -= 2.04) addF(s, 'shelf_wall', X1 - 0.3, z - 1.0, -Math.PI / 2);
    // left wall: service counters
    for (const [id, z] of o.leftWall ?? []) addF(s, id, id === 'bakery_oven' ? 0.55 : id === 'bread_rack' ? 0.35 : 0.7, z, Math.PI / 2);
  };

  TR.makeStore = (kind, opts = {}) => {
    const xmas = !!opts.xmas;
    let s;
    if (kind === 'corner') {
      s = baseState('SUPERMART', 2);
      s.money = 612.4;
      s.day = 3;
      stockAll(s, 2, xmas);
    } else if (kind === 'medium') {
      s = baseState('SUPERMART', 14);
      s.money = 7310.25;
      s.day = 26;
      addPlots(s, 3);
      s.rooms = ['storage', 'office', 'corridor', 'lockers'];
      furnish(s, 4, 2, {
        lanes: [5.5, 8.0, 16.2, 18.7], doors: [12], corrals: [[21.6, -1.0, Math.PI / 2]], kiosk: [24.6, -2.2],
        rows: [-10.7], rowStart: 3.0, backWall: true, rightWall: [-4.2],
        extra: [['produce_table', 16.6, -6.4], ['produce_table', 19.8, -6.4], ['bread_rack', 4.2, -6.4], ['bread_rack', 6.3, -6.4], ['promo_stand', 25.5, -6.2]],
      });
      hire(s, ['cashier', 'stocker']);
      stockAll(s, 14, xmas);
    } else {
      // mega hypermarket: all 32 plots
      s = baseState('SUPERMART', 118);
      s.money = 286420.75;
      s.day = 214;
      addPlots(s, 12);
      s.rooms = ['storage', 'storage2', 'office', 'corridor', 'breakroom', 'lockers', 'staffwc', 'electrical', 'custwc', 'trashroom'];
      s.upgrades = ['palletjack', 'forklift', 'cameras'];
      const extra = [
        ['produce_table', 16.6, -6.5], ['produce_table', 19.7, -6.5], ['produce_table', 22.8, -6.5],
        ['bread_rack', 4.0, -6.4], ['bread_rack', 6.1, -6.4], ['promo_stand', 27.2, -6.2], ['promo_stand', 30.0, -6.2],
        ['produce_table', 48.6, -6.5], ['produce_table', 51.7, -6.5], ['produce_table', 54.8, -6.5],
        ['promo_stand', 36.6, -6.2], ['promo_stand', 39.4, -6.2], ['freezer_chest', 58.6, -6.4], ['freezer_chest', 60.5, -6.4],
      ];
      if (xmas) extra.push(['xmas_tree', 29.6, -3.4]);
      furnish(s, 8, 4, {
        lanes: [3.0, 5.5, 8.0, 16.0, 18.5, 21.0, 23.5, 34.0, 36.5, 39.0, 49.0, 51.5, 54.0],
        doors: [12, 44], corrals: [[26.2, -1.0, Math.PI / 2], [56.6, -1.0, Math.PI / 2]], kiosk: [31.5, -1.4],
        rows: [-10.6, -14.8, -19.2, -23.0, -27.2], rowStart: 3.4, backWall: true, rightWall: [-8.6],
        leftWall: [['meat_counter', -9.6], ['meat_counter', -12.1], ['fish_counter', -14.6], ['fish_counter', -17.1], ['bakery_oven', -19.4], ['bread_rack', -21.0], ['bread_rack', -26.0], ['bread_rack', -27.7], ['bread_rack', -29.4]],
        extra,
      });
      hire(s, ['cashier', 'cashier', 'cashier', 'cashier', 'stocker', 'stocker', 'cleaner']);
      stockAll(s, 200, xmas);
    }
    if (xmas) s.weather = 'snow';
    return s;
  };

  TR.load = (s, cinematic = true) => {
    TR.setXmas(s.weather === 'snow');
    G.demo = false;
    G.load(s);
    G.checkSeason();
    G.mode = 'walk';
    G.ui.closeAll();
    TR.cinematic(cinematic);
    G.timeScale = 1;
    // pre-assign cashiers to their registers so they start behind them
    return { furn: G.furniture.items.size, emp: G.staff.list.length };
  };

  // ------------------------------------------------------------------ simulation helpers
  TR.simRun = (sec, dt = 1 / 15) => {
    const n = Math.round(sec / dt);
    for (let i = 0; i < n; i++) {
      G.time += dt;
      G.sim.update(dt);
      G.boxes.update(dt);
      G.customers.update(dt);
      G.staff.update(dt);
      G.checkout.update(dt);
      G.orders.update(dt);
      G.cleaning.update(dt);
      const agents = [{ x: G.player.pos.x, z: G.player.pos.z, staff: true }];
      for (const c of G.customers.list) agents.push({ x: c.pos.x, z: c.pos.z, staff: false });
      for (const a of G.staff.agents()) agents.push({ x: a.pos.x, z: a.pos.z, staff: true });
      G.building.update(dt, agents);
      G.city.update(dt, [...G.orders.blockers(), { x: G.player.pos.x, z: G.player.pos.z }]);
      TR.advance(dt * 1000);
    }
  };
  const tidy = (c) => {
    c.shoplifter = false;
    c.wantsWC = false;
    c.needsHelp = false;
    c.returnPid = null;
    c.coupon = 0;
    return c;
  };
  TR.tidy = tidy;
  const refsNear = (x0, z0, x1, z1) => [...G.shelves.refs.values()].filter((r) => r.stock.pid && r.stock.count > 0 && r.slot.access.x >= x0 && r.slot.access.x <= x1 && r.slot.access.z >= z0 && r.slot.access.z <= z1);
  TR.refsNear = refsNear;
  /** A shopper already inside, with a cart/basket holding some items, heading for a shelf in an area. */
  TR.shopper = (x, z, area, opts = {}) => {
    const c = tidy(G.customers.spawn(true));
    c.agent.pos.set(x, 0, z);
    const cart = opts.cart ?? c.list.length >= 6;
    c.agent.human.setProp(cart ? 'cart' : 'basket', opts.color ?? ['#d32f2f', '#1e88e5', '#43a047'][Math.floor(Math.random() * 3)]);
    const stocked = G.shelves.stockedProducts();
    const nPre = opts.items ?? (cart ? 5 + Math.floor(Math.random() * 6) : 2 + Math.floor(Math.random() * 3));
    for (let i = 0; i < nPre; i++) {
      const pid = stocked[Math.floor(Math.random() * stocked.length)];
      c.basket.push({ pid, exp: 0, price: G.shelves.priceOf(pid), from: undefined });
    }
    c.agent.human.setPropItems(c.basket.map((b) => b.pid));
    const refs = area ? refsNear(...area) : [];
    if (refs.length) {
      const ref = refs[Math.floor(Math.random() * refs.length)];
      const item = { pid: ref.stock.pid, qty: 1, done: false, tried: 0 };
      c.list = [item, ...c.list.filter((it) => it.pid !== item.pid).slice(0, opts.more ?? 2)];
      c.current = { item, ref };
      c.agent.goTo(ref.slot.access.x, ref.slot.access.z, G.nav);
      c.setState('shop');
    } else {
      c.setState('shop');
      G.customers.nextItem(c);
    }
    return c;
  };
  /** A customer at the checkout queue with a full basket. */
  TR.checkoutCustomer = (x, z, n = 8, pay = 'card', cart = true) => {
    const c = tidy(G.customers.spawn(true));
    c.agent.pos.set(x, 0, z);
    c.agent.human.setProp(cart ? 'cart' : 'basket', '#d32f2f');
    c.pay = pay;
    c.list = [];
    const stocked = G.shelves.stockedProducts();
    for (let i = 0; i < n; i++) {
      const pid = stocked[(i * 5 + Math.floor(Math.random() * stocked.length)) % stocked.length];
      c.basket.push({ pid, exp: 0, price: G.shelves.priceOf(pid), from: undefined });
    }
    c.agent.human.setPropItems(c.basket.map((b) => b.pid));
    G.customers.goToCheckout(c);
    return c;
  };
  TR.walker = (x, z, toX) => {
    const c = tidy(G.customers.spawn(false));
    c.agent.pos.set(x, 0, z);
    c.exitX = toX;
    c.agent.goTo(toX, z, G.nav);
    return c;
  };
  TR.clearPeople = () => {
    for (const c of [...G.customers.list]) c.dispose();
    G.customers.list = [];
  };

  // ------------------------------------------------------------------ frame
  TR.setShot = (name) => {
    if (TR.shot && TR.shot !== TR.shots[name]) TR.lastShot = TR.shot.name;
    delete G.customers.entrances; // undo a per-shot override (back to the real door choice)
    TR.shot = TR.shots[name];
    TR.t = 0;
    TR.cam = null;
    TR.caption(null);
    TR.tier(null);
    TR.flash(0);
    TR.fade(0);
    TR.tapFx(0, 0, 0);
    el('end').style.opacity = 0;
  };
  TR.frame = (t, render) => {
    TR.t = t;
    TR.shot.frame?.(t);
    TR.advance(DT * 1000);
    const real = G.engine.render;
    if (!render) G.engine.render = () => {};
    try { G.frame(DT); } finally { G.engine.render = real; }
    TR.shot.after?.(t);
    TR.animStep(DT * 1000);
    capUpdate(t);
  };
  TR.endCard = (k) => {
    const e = el('end');
    if (!e.innerHTML) e.innerHTML = `<div class="logo"><div class="l1">SUPERMARKET</div><div class="l2">LIFE SIMULATOR</div></div><div class="tag">From corner shop to mega hypermarket</div><div class="cta">PLAY FREE</div>`;
    e.style.opacity = k;
  };
  TR.endParts = (t) => {
    const e = el('end');
    const parts = [...e.children];
    parts.forEach((p, i) => {
      const k = clamp01((t - i * 0.18) / 0.35);
      p.style.opacity = k;
      p.style.transform = `translateY(${(1 - easeOut(k)) * 18}px) scale(${i === 2 ? 1 + 0.035 * Math.sin(Math.max(0, t - 1.2) * 5.5) : 1})`;
    });
  };
  TR.el = el;
})();
