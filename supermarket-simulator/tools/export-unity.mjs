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
  return { data: JSON.stringify(data, null, 1), productsBin, productsLowBin, furnitureBin, productAtlasPng, boxAtlasPng, furnMissing, counts: { products: products.PRODUCTS.length, furniture: furniture.FURNITURE.length } };
});

fs.writeFileSync(path.join(OUT, 'data.json'), result.data);
fs.writeFileSync(path.join(OUT, 'products.bytes'), Buffer.from(result.productsBin, 'base64'));
fs.writeFileSync(path.join(OUT, 'products_low.bytes'), Buffer.from(result.productsLowBin, 'base64'));
fs.writeFileSync(path.join(OUT, 'furniture.bytes'), Buffer.from(result.furnitureBin, 'base64'));
fs.writeFileSync(path.join(OUT, 'product_atlas.png'), Buffer.from(result.productAtlasPng, 'base64'));
if (result.boxAtlasPng) fs.writeFileSync(path.join(OUT, 'box_atlas.png'), Buffer.from(result.boxAtlasPng, 'base64'));
for (const f of fs.readdirSync(OUT)) console.log(f.padEnd(22), (fs.statSync(path.join(OUT, f)).size / 1024).toFixed(0), 'KB');
console.log('counts', JSON.stringify(result.counts), result.furnMissing.length ? 'furniture without model: ' + result.furnMissing.join(', ') : '');
console.log(errs.length ? errs.join('\n') : 'no page errors');
await browser.close();
