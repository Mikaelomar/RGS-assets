// Exports the web game's data, procedural 3D models and label textures for the Unity version.
//   npx vite --config tools/trailer/vite.trailer.config.mjs &     (dev server on :5174)
//   node tools/export-unity.mjs [--out=../supermarket-unity/Assets/Resources/WebExport]
//
// Data stays in the web game's coordinates (x right, y up, the store front at z = 0 and the store at -z).
// Meshes are converted to Unity's left-handed space (z negated, triangle winding flipped), so a model placed at
// web position (x, y, z) with yaw ry is shown in Unity at (x, y, -z) with yaw -ry.
const { chromium } = await import('playwright').catch(() => import('/opt/node-tools/node_modules/playwright/index.mjs'));
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
const HERE = path.dirname(fileURLToPath(import.meta.url));
const args = Object.fromEntries(process.argv.slice(2).map((a) => { const [k, v] = a.replace(/^--/, '').split('='); return [k, v ?? true]; }));
const OUT = path.resolve(args.out ?? path.join(HERE, '../../supermarket-unity/Assets/Resources/WebExport'));
fs.mkdirSync(OUT, { recursive: true });

const browser = await chromium.launch({ args: ['--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist'] });
const page = await browser.newPage({ viewport: { width: 640, height: 360 } });
const errs = [];
page.on('pageerror', (e) => errs.push(e.message));
await page.goto(`http://127.0.0.1:${args.port ?? 5174}/?fixedres&season=none`, { waitUntil: 'load' });
await page.waitForFunction(() => window.game && document.querySelector('.title-screen'), null, { timeout: 120000 });

const result = await page.evaluate(async () => {
  const products = await import('/src/data/products.ts');
  const furniture = await import('/src/data/furniture.ts');
  const layout = await import('/src/game/layout.ts');
  const levels = await import('/src/data/levels.ts');
  const staff = await import('/src/data/staff.ts');
  const config = await import('/src/data/config.ts');
  const newgame = await import('/src/game/newgame.ts');
  const city = await import('/src/world/City.ts');
  const PMesh = await import('/src/gfx/ProductMeshes.ts');
  const Art = await import('/src/gfx/ProductArt.ts');

  // ---------------------------------------------------------------- binary meshes
  // format v1 (little endian): 'SMSH', u32 version, u32 count, then per mesh:
  //   u16 nameLen, name utf8, u32 vertexCount, u32 indexCount, f32 pos[3n], f32 nrm[3n], f32 uv[2n], u8 rgba[4n], u32 idx[m]
  const enc = new TextEncoder();
  const chunks = [];
  let total = 0;
  const push = (buf) => { chunks.push(buf); total += buf.byteLength; };
  const meshes = [];
  const addMesh = (name, g) => {
    if (!g) return;
    const pos = g.getAttribute('position');
    if (!pos || !pos.count) return;
    meshes.push({ name, g });
  };
  const serialize = (list) => {
    chunks.length = 0;
    total = 0;
    const head = new DataView(new ArrayBuffer(12));
    head.setUint8(0, 83); head.setUint8(1, 77); head.setUint8(2, 83); head.setUint8(3, 72); // SMSH
    head.setUint32(4, 1, true);
    head.setUint32(8, list.length, true);
    push(head.buffer);
    for (const { name, g } of list) {
      const pos = g.getAttribute('position');
      const nrm = g.getAttribute('normal');
      const uv = g.getAttribute('uv');
      const col = g.getAttribute('color');
      const n = pos.count;
      let idx = g.index ? Array.from(g.index.array) : Array.from({ length: n }, (_, i) => i);
      // flip winding for the z mirror
      for (let i = 0; i + 2 < idx.length; i += 3) { const t = idx[i + 1]; idx[i + 1] = idx[i + 2]; idx[i + 2] = t; }
      const nameBytes = enc.encode(name);
      const h = new DataView(new ArrayBuffer(2 + nameBytes.length + 8));
      h.setUint16(0, nameBytes.length, true);
      new Uint8Array(h.buffer, 2, nameBytes.length).set(nameBytes);
      h.setUint32(2 + nameBytes.length, n, true);
      h.setUint32(6 + nameBytes.length, idx.length, true);
      push(h.buffer);
      const P = new Float32Array(n * 3), N = new Float32Array(n * 3), U = new Float32Array(n * 2), C = new Uint8Array(n * 4), I = new Uint32Array(idx);
      for (let i = 0; i < n; i++) {
        P[i * 3] = pos.getX(i); P[i * 3 + 1] = pos.getY(i); P[i * 3 + 2] = -pos.getZ(i);
        if (nrm) { N[i * 3] = nrm.getX(i); N[i * 3 + 1] = nrm.getY(i); N[i * 3 + 2] = -nrm.getZ(i); } else N[i * 3 + 1] = 1;
        if (uv) { U[i * 2] = uv.getX(i); U[i * 2 + 1] = uv.getY(i); }
        if (col) {
          C[i * 4] = Math.round(Math.min(1, Math.max(0, col.getX(i))) * 255);
          C[i * 4 + 1] = Math.round(Math.min(1, Math.max(0, col.getY(i))) * 255);
          C[i * 4 + 2] = Math.round(Math.min(1, Math.max(0, col.getZ(i))) * 255);
          C[i * 4 + 3] = col.itemSize > 3 ? Math.round(col.getW(i) * 255) : 255;
        } else C.fill(255, i * 4, i * 4 + 4);
      }
      push(P.buffer); push(N.buffer); push(U.buffer); push(C.buffer); push(I.buffer);
    }
    const out = new Uint8Array(total);
    let o = 0;
    for (const c of chunks) { out.set(new Uint8Array(c), o); o += c.byteLength; }
    let s = '';
    for (let i = 0; i < out.length; i += 0x8000) s += String.fromCharCode.apply(null, out.subarray(i, i + 0x8000));
    return btoa(s);
  };

  // products: detailed + cheap far-away version
  for (const p of products.PRODUCTS) addMesh(p.id, PMesh.productGeometry(p.id));
  const productsBin = serialize(meshes.splice(0));
  for (const p of products.PRODUCTS) addMesh(p.id, PMesh.productGeometryLow(p.id));
  const productsLowBin = serialize(meshes.splice(0));
  // furniture: one mesh per material part
  const furnMissing = [];
  for (const f of furniture.FURNITURE) {
    let geo = null;
    try { geo = f.build(); } catch (e) { furnMissing.push(f.id + ': ' + e.message); continue; }
    for (const part of ['solid', 'metal', 'glass', 'glow']) addMesh(`${f.id}/${part}`, geo[part]);
  }
  const furnitureBin = serialize(meshes.splice(0));

  // city: street, sidewalks, neighbor buildings, trees, lamps and the billboard, baked to world space.
  // One mesh per three.js mesh with its material settings; textures are exported once each (city_N.png).
  const texPng = (t) => {
    const img = t.image;
    if (img && img.toDataURL) return img.toDataURL('image/png').split(',')[1];
    const c = document.createElement('canvas');
    c.width = img.width;
    c.height = img.height;
    c.getContext('2d').drawImage(img, 0, 0);
    return c.toDataURL('image/png').split(',')[1];
  };
  const stub = { registerOutdoor() {}, registerNightGlow(m, k) { m.userData.nightGlow = k; }, registerNightOnly(o) { o.userData.nightOnly = true; } };
  const C = new city.City(stub);
  C.group.updateMatrixWorld(true);
  const carParts = new Set();
  for (const car of C.cars) car.mesh.traverse((o) => carParts.add(o));
  const cityTex = {};
  const texIds = new Map();
  // suffix _n marks normal maps for the Unity texture importer
  const texName = (t, suffix = '') => {
    if (!t) return null;
    let n = texIds.get(t);
    if (!n) { n = 'city_' + texIds.size + suffix; texIds.set(t, n); cityTex[n] = texPng(t); }
    return n;
  };
  const cityMeshes = [];
  C.group.traverse((o) => {
    if (!o.isMesh || carParts.has(o)) return;
    const g = o.geometry.clone();
    g.applyMatrix4(o.matrixWorld);
    const m = o.material;
    const name = 'city/' + cityMeshes.length;
    addMesh(name, g);
    cityMeshes.push({
      name, map: texName(m.map), normalMap: texName(m.normalMap, '_n'), emissiveMap: texName(m.emissiveMap, '_e'),
      color: '#' + m.color.getHexString(), emissive: m.emissive ? '#' + m.emissive.getHexString() : null,
      roughness: m.roughness ?? 1, metalness: m.metalness ?? 0, vertexColors: !!m.vertexColors,
      additive: m.blending === 2, transparent: !!m.transparent, opacity: m.opacity,
      nightGlow: m.userData.nightGlow ?? null, nightOnly: !!o.userData.nightOnly,
      cast: !!o.castShadow, receive: !!o.receiveShadow,
    });
  });
  // traffic: one car model per paint color, at the origin facing +z (web)
  const GB = await import('/src/gfx/GeoBuilder.ts');
  const carColors = ['#c62828', '#1565c0', '#f5f5f5', '#212121', '#9e9e9e', '#2e7d32', '#f9a825', '#6a1b9a'];
  for (const col of carColors) {
    const b = new GB.GeoBuilder();
    C.carGeometry(b, 0, 0, col, 0);
    addMesh('car/' + col.slice(1), b.build());
  }
  const cityBin = serialize(meshes.splice(0));
  const cityJson = JSON.stringify({ meshes: cityMeshes, cars: carColors.map((c) => 'car/' + c.slice(1)) }, null, 1);

  // ---------------------------------------------------------------- textures
  const png = (canvas) => canvas.toDataURL('image/png').split(',')[1];
  const productAtlasPng = png(Art.productAtlas.canvas);
  const boxAtlasPng = Art.boxAtlas ? png(Art.boxAtlas.canvas) : null;
  const art = {};
  for (const p of products.PRODUCTS) { const a = Art.artFor(p.id); art[p.id] = { tile: a.tile, boxTile: a.boxTile }; }

  // ---------------------------------------------------------------- data (web coordinates)
  const strip = (o) => JSON.parse(JSON.stringify(o)); // drops functions (model builders)
  const data = {
    version: 1,
    note: 'Web coordinates: Unity position = (x, y, -z), Unity yaw = -ry.',
    products: strip(products.PRODUCTS),
    categories: strip(products.CATEGORIES),
    furniture: strip(furniture.FURNITURE),
    checkoutSpots: strip(furniture.CHECKOUT_SPOTS),
    layout: strip({
      PLOT: layout.PLOT, COLS: layout.COLS, ROWS: layout.ROWS, SALES_H: layout.SALES_H, BLD_H: layout.BLD_H, ROOM_H: layout.ROOM_H,
      WALL_T: layout.WALL_T, FLOOR_Y: layout.FLOOR_Y, START_PLOTS: layout.START_PLOTS, ENTRANCE_COLS: layout.ENTRANCE_COLS,
      EXPANSIONS: layout.EXPANSIONS, TIERS: layout.TIERS, ROOMS: layout.ROOMS, DOORS: layout.DOORS, BOH_WALLS: layout.BOH_WALLS,
      ROOM_PROPS: layout.ROOM_PROPS, ALWAYS_PROPS: layout.ALWAYS_PROPS, KIOSK_POS: layout.KIOSK_POS, DELIVERY_SPOT: layout.DELIVERY_SPOT,
      TRUCK_STOP: layout.TRUCK_STOP, SIDEWALK_SPAWN_Z: layout.SIDEWALK_SPAWN_Z,
    }),
    street: strip(city.STREET),
    levels: {
      max: levels.MAX_LEVEL,
      xpToNext: Array.from({ length: levels.MAX_LEVEL + 1 }, (_, l) => (l ? levels.xpToNext(l) : 0)),
      reward: Array.from({ length: levels.MAX_LEVEL + 1 }, (_, l) => (l ? levels.levelReward(l) : 0)),
      titles: strip(levels.TITLES),
      upgrades: strip(levels.UPGRADES),
    },
    roles: strip(staff.ROLES),
    names: { male: staff.FIRST_NAMES_M, female: staff.FIRST_NAMES_F, last: staff.LAST_NAMES },
    reviews: strip(staff.CUSTOMER_REVIEWS),
    config: strip(config.CONFIG),
    ads: strip(config.ADS),
    startState: strip(newgame.createNewGame('SuperMart')),
    atlas: { size: Art.productAtlas.size, tile: Art.productAtlas.tile, cols: Art.productAtlas.cols, art },
  };
  return {
    data: JSON.stringify(data, null, 1), productsBin, productsLowBin, furnitureBin, cityBin, cityJson, cityTex, productAtlasPng, boxAtlasPng, furnMissing,
    counts: { products: products.PRODUCTS.length, furniture: furniture.FURNITURE.length, city: cityMeshes.length, cityTextures: Object.keys(cityTex).length },
  };
});

// surface textures of the building and the street (same generators and settings as Building.ts / City.ts)
const textures = await page.evaluate(async () => {
  const T = await import('/src/gfx/Textures.ts');
  const out = {};
  const png = (tex) => {
    if (!tex) return null;
    const img = tex.image;
    if (img && img.toDataURL) return img.toDataURL('image/png').split(',')[1];
    const c = document.createElement('canvas');
    c.width = img.width;
    c.height = img.height;
    c.getContext('2d').drawImage(img, 0, 0);
    return c.toDataURL('image/png').split(',')[1];
  };
  const put = (name, t) => {
    if (t && t.isTexture) { out[name] = png(t); return; }
    out[name] = png(t.map);
    if (t.normalMap) out[name + '_n'] = png(t.normalMap);
    if (t.emissiveMap) out[name + '_e'] = png(t.emissiveMap);
  };
  put('floor_sales', T.floorTiles({ base: '#e3ded4', alt: '#d8d3c8', grout: '#a59f94', tiles: 4, seed: 3 }));
  put('floor_vinyl', T.floorTiles({ base: '#d9dee2', alt: '#d2d8dc', grout: '#b8c0c6', tiles: 4, seed: 8 }));
  put('floor_small', T.floorTiles({ base: '#f6f7f8', alt: '#eef0f2', grout: '#c4c9cd', tiles: 8, seed: 5 }));
  put('brick', T.brick({ color: '#a45843' }));
  put('plaster', T.plaster('#ffffff', 256, 0.04));
  put('roof', T.concrete({ color: '#74777a', size: 256 }));
  put('concrete', T.concrete({ color: '#a5a29c', lines: true }));
  put('wood', T.woodPlanks({ color: '#b98a5a' }));
  put('ceiling', T.ceilingTiles());
  return out;
});
const TEXDIR = path.join(OUT, 'Textures');
fs.mkdirSync(TEXDIR, { recursive: true });
for (const [name, b64] of Object.entries(textures)) if (b64) fs.writeFileSync(path.join(TEXDIR, name + '.png'), Buffer.from(b64, 'base64'));
console.log('textures:', Object.keys(textures).filter((k) => textures[k]).join(' '));

fs.writeFileSync(path.join(OUT, 'data.json'), result.data);
fs.writeFileSync(path.join(OUT, 'products.bytes'), Buffer.from(result.productsBin, 'base64'));
fs.writeFileSync(path.join(OUT, 'products_low.bytes'), Buffer.from(result.productsLowBin, 'base64'));
fs.writeFileSync(path.join(OUT, 'furniture.bytes'), Buffer.from(result.furnitureBin, 'base64'));
fs.writeFileSync(path.join(OUT, 'city.bytes'), Buffer.from(result.cityBin, 'base64'));
fs.writeFileSync(path.join(OUT, 'city_info.json'), result.cityJson); // not city.json: Resources.Load ignores extensions
const CITYDIR = path.join(OUT, 'City');
fs.mkdirSync(CITYDIR, { recursive: true });
for (const [name, b64] of Object.entries(result.cityTex)) if (b64) fs.writeFileSync(path.join(CITYDIR, name + '.png'), Buffer.from(b64, 'base64'));
fs.writeFileSync(path.join(OUT, 'product_atlas.png'), Buffer.from(result.productAtlasPng, 'base64'));
if (result.boxAtlasPng) fs.writeFileSync(path.join(OUT, 'box_atlas.png'), Buffer.from(result.boxAtlasPng, 'base64'));
for (const f of fs.readdirSync(OUT)) console.log(f.padEnd(22), (fs.statSync(path.join(OUT, f)).size / 1024).toFixed(0), 'KB');
console.log('counts', JSON.stringify(result.counts), result.furnMissing.length ? 'furniture without model: ' + result.furnMissing.join(', ') : '');
console.log(errs.length ? errs.join('\n') : 'no page errors');
await browser.close();
