// Injected into the web game page after icon_studio.js (IC): puts the Unity game's realistic Rocketbox characters
// (FBX + mobile textures from supermarket-unity/Assets/Resources/Characters, posed with the RBAN mocap pack) into
// the icon studio scene next to the game's own cart, products and shop awning.
(() => {
  const SA = (window.SA = { people: [] });

  SA.init = async (base) => {
    const THREE = IC.THREE;
    const { FBXLoader } = await import('/node_modules/three/examples/jsm/loaders/FBXLoader.js');
    const { parseRBAN, samplePose } = await import(base + 'web/animplay.js');
    SA.samplePose = samplePose;
    SA.loader = new FBXLoader();
    SA.tex = new THREE.TextureLoader();
    SA.base = base;
    SA.FM = await import('/src/gfx/FurnitureModels.ts');
    SA.PM = await import('/src/gfx/ProductMeshes.ts');
    SA.PRODUCT_MAP = (await import('/src/data/products.ts')).PRODUCT_MAP;
    SA.goods = new THREE.Group();
    IC.scene.add(SA.goods);
    SA.furnGroup = new THREE.Group();
    IC.scene.add(SA.furnGroup);
    SA.lib = await (await fetch(base + 'chars/characters.json')).json();
    SA.pack = parseRBAN(await (await fetch(base + 'chars/anims.bytes')).arrayBuffer());
    // the web game's cartoon employee is not used
    if (IC.human) IC.human.root.visible = false;
    return Object.keys(SA.pack.clips);
  };

  const texCache = {};
  const tex = (url, srgb) => {
    if (!texCache[url]) {
      const t = SA.tex.load(url);
      t.colorSpace = srgb ? IC.THREE.SRGBColorSpace : IC.THREE.NoColorSpace;
      t.anisotropy = 8;
      texCache[url] = t;
    }
    return texCache[url];
  };

  /** Loads an avatar; returns its index in SA.people. o: { id, x, z, ry, scale } */
  SA.add = async (id, o = {}) => {
    const THREE = IC.THREE;
    const def = SA.lib.avatars.find((a) => a.id === id);
    if (!def) throw new Error('no avatar ' + id);
    const obj = await new Promise((res, rej) => SA.loader.load(SA.base + `chars/${id}/${id}.fbx`, res, undefined, rej));
    const dir = SA.base + `chars/${id}/`;
    const make = (m) => {
      const md = def.mats.find((d) => d.name === m.name) || def.mats.find((d) => m.name && m.name.endsWith(d.part));
      if (!md || md.hide) return new THREE.MeshBasicMaterial({ visible: false });
      if (md.alpha) {
        return new THREE.MeshStandardMaterial({
          map: tex(dir + md.part + '_c.png', true), alphaTest: md.part === 'glasses' ? 0.2 : 0.35,
          side: THREE.DoubleSide, roughness: md.part === 'glasses' ? 0.2 : 0.7, metalness: 0,
        });
      }
      const mat = new THREE.MeshStandardMaterial({
        map: tex(dir + md.part + '_c.jpg', true), roughness: md.part === 'head' ? 0.5 : 0.66, metalness: 0,
      });
      if (md.normal) { mat.normalMap = tex(dir + md.part + '_n.jpg', false); mat.normalScale = new THREE.Vector2(1, -1); }
      return mat;
    };
    obj.traverse((n) => {
      if (n.isLight || n.isCamera) n.visible = false;
      if (!n.isMesh) return;
      n.material = Array.isArray(n.material) ? n.material.map(make) : make(n.material);
      n.frustumCulled = false;
    });
    const s = o.scale ?? 0.01;
    obj.scale.setScalar(s);
    obj.position.set(o.x ?? 0, 0, o.z ?? 0);
    obj.rotation.y = o.ry ?? 0;
    const bones = {};
    obj.traverse((n) => { bones[n.name] = n; });
    const bind = {};
    const bindQ = {};
    for (const [n, b] of Object.entries(bones)) if (b.isBone) { bind[n] = b.position.clone(); bindQ[n] = b.quaternion.clone(); }
    // which way the head and the eyes look in their own space (the bind pose faces +Z)
    const ry0 = obj.rotation.y;
    obj.rotation.y = 0;
    obj.updateMatrixWorld(true);
    const faceDir = {};
    const faceUp = {};
    for (const n of ['Bip01_Head', 'Bip01_LEye', 'Bip01_REye']) {
      const b = bones[n];
      if (!b) continue;
      const q = new THREE.Quaternion();
      b.getWorldQuaternion(q);
      q.invert();
      faceDir[n] = new THREE.Vector3(0, 0, 1).applyQuaternion(q);
      faceUp[n] = new THREE.Vector3(0, 1, 0).applyQuaternion(q);
    }
    obj.rotation.y = ry0;
    obj.updateMatrixWorld(true);
    const p = { id, def, obj, bones, bind, bindQ, faceDir, faceUp, gender: def.gender };
    SA.people.push(p);
    IC.scene.add(obj);
    return SA.people.length - 1;
  };

  /** Poses person i with clip (e.g. 'wave', 'idle', 'talk') at time t (s); extra: { 'Bip01 Head': [x,y,z] degrees } */
  SA.pose = (i, clip, t, extra = {}) => {
    const THREE = IC.THREE;
    const p = SA.people[i];
    const c = SA.pack.clips[`${p.gender}_${clip}`] || SA.pack.clips[clip];
    if (!c) throw new Error('no clip ' + clip);
    const nb = SA.pack.bones.length;
    const { rots, root } = SA.samplePose(c, t, nb);
    SA.pack.bones.forEach((name, b) => {
      const bone = p.bones[name.replace(/ /g, '_')];
      if (!bone || !rots[b]) return;
      bone.quaternion.set(rots[b][0], rots[b][1], rots[b][2], rots[b][3]);
      if (b === 0) bone.position.set(root[0], root[1], root[2]);
    });
    for (const [name, deg] of Object.entries(extra)) {
      const bone = p.bones[name.replace(/ /g, '_')];
      if (!bone) continue;
      const q = new THREE.Quaternion().setFromEuler(new THREE.Euler(...deg.map((d) => (d * Math.PI) / 180)));
      bone.quaternion.multiply(q);
    }
    p.obj.updateMatrixWorld(true);
  };

  const wq = (b) => { const q = new IC.THREE.Quaternion(); b.getWorldQuaternion(q); return q; };
  const setWorldQuat = (b, q) => {
    const pq = wq(b.parent);
    b.quaternion.copy(pq.invert().multiply(q));
    b.updateMatrixWorld(true);
  };
  /** Turns the head part of the way (k) and the eyes all the way toward a world point. */
  SA.lookAt = (i, target, k = 0.7) => {
    const THREE = IC.THREE;
    const p = SA.people[i];
    p.obj.updateMatrixWorld(true);
    for (const n of ['Bip01_LEye', 'Bip01_REye']) if (p.bones[n]) p.bones[n].quaternion.copy(p.bindQ[n]);
    p.obj.updateMatrixWorld(true);
    const tgt = new THREE.Vector3(...target);
    const turn = (name, amount) => {
      const b = p.bones[name];
      if (!b || !p.faceDir[name]) return;
      const q = wq(b);
      const cur = p.faceDir[name].clone().applyQuaternion(q);
      const pos = new THREE.Vector3();
      b.getWorldPosition(pos);
      const want = tgt.clone().sub(pos).normalize();
      const d = new THREE.Quaternion().setFromUnitVectors(cur, want);
      const part = new THREE.Quaternion().slerp(d, amount);
      setWorldQuat(b, part.multiply(q));
    };
    turn('Bip01_Head', k);
    turn('Bip01_LEye', 1);
    turn('Bip01_REye', 1);
  };

  /** A friendly smile on person i: k ~ 0..2; jaw opens the mouth a little (degrees). */
  SA.smile = (i, k = 1, jaw = 0, axis = 'z') => {
    const THREE = IC.THREE;
    const p = SA.people[i];
    p.obj.updateMatrixWorld(true);
    const head = p.bones['Bip01_Head'];
    const face = ['LMouthCorner', 'RMouthCorner', 'LCheek', 'RCheek', 'LUpperlip', 'RUpperlip', 'MUpperLip', 'MBottomLip',
      'LMouthBottom', 'RMouthBottom', 'LEyeBlinkBottom', 'REyeBlinkBottom'];
    for (const f of face) { const b = p.bones['Bip01_' + f]; if (b && p.bind['Bip01_' + f]) b.position.copy(p.bind['Bip01_' + f]); }
    if (p.bones['Bip01_MJaw']) p.bones['Bip01_MJaw'].quaternion.copy(p.bindQ['Bip01_MJaw']);
    if (jaw && p.bones['Bip01_MJaw']) {
      const e = { x: 0, y: 0, z: 0 };
      e[axis.replace('-', '')] = ((axis.startsWith('-') ? -1 : 1) * jaw * Math.PI) / 180;
      p.bones['Bip01_MJaw'].quaternion.multiply(new THREE.Quaternion().setFromEuler(new THREE.Euler(e.x, e.y, e.z)));
    }
    p.obj.updateMatrixWorld(true);
    // face space: the bind-pose world axes carried along with the head
    const hq = wq(head);
    const hb = p.faceDir['Bip01_Head'];
    const hu = p.faceUp['Bip01_Head'];
    const fwd = hb.clone().applyQuaternion(hq);
    const up = hu.clone().applyQuaternion(hq);
    const left = new THREE.Vector3().crossVectors(up, fwd).normalize();
    const nudge = (name, side, u, out, fw) => {
      const b = p.bones['Bip01_' + name];
      if (!b) return;
      const w = new THREE.Vector3();
      b.getWorldPosition(w);
      w.addScaledVector(up, u * k).addScaledVector(left, side * out * k).addScaledVector(fwd, fw * k);
      b.parent.updateMatrixWorld(true);
      b.position.copy(w.applyMatrix4(new THREE.Matrix4().copy(b.parent.matrixWorld).invert()));
      b.updateMatrixWorld(true);
    };
    nudge('LMouthCorner', 1, 0.0042, 0.0032, -0.0012);
    nudge('RMouthCorner', -1, 0.0042, 0.0032, -0.0012);
    nudge('LUpperlip', 1, 0.0014, 0.0012, 0);
    nudge('RUpperlip', -1, 0.0014, 0.0012, 0);
    nudge('MUpperLip', 0, 0.0008, 0, 0);
    nudge('LMouthBottom', 1, 0.0012, 0.0016, 0);
    nudge('RMouthBottom', -1, 0.0012, 0.0016, 0);
    nudge('LCheek', 1, 0.0024, 0.0008, 0.0008);
    nudge('RCheek', -1, 0.0024, 0.0008, 0.0008);
    nudge('LEyeBlinkBottom', 1, 0.0011, 0, 0);
    nudge('REyeBlinkBottom', -1, 0.0011, 0, 0);
  };

  /** Shop furniture from the game's own models: fn = a FurnitureModels function name, e.g. 'checkoutCounter'. */
  const furnMats = () => {
    const THREE = IC.THREE;
    if (!SA.fmat) {
      SA.fmat = {
        solid: new THREE.MeshStandardMaterial({ vertexColors: true, roughness: 0.6, metalness: 0 }),
        metal: new THREE.MeshStandardMaterial({ vertexColors: true, roughness: 0.32, metalness: 0.55 }),
        glass: new THREE.MeshStandardMaterial({ color: 0xdff0ff, transparent: true, opacity: 0.16, roughness: 0.03, metalness: 0.1, depthWrite: false }),
        glow: new THREE.MeshBasicMaterial({ vertexColors: true, toneMapped: false }),
      };
    }
    return SA.fmat;
  };
  SA.furn = (fn, x, z, ry = 0, args = []) => {
    const THREE = IC.THREE;
    furnMats();
    const geo = SA.FM[fn](...args);
    const g = new THREE.Group();
    for (const part of ['solid', 'metal', 'glass', 'glow']) if (geo[part]) g.add(new THREE.Mesh(geo[part], SA.fmat[part]));
    g.position.set(x, 0, z);
    g.rotation.y = ry;
    SA.furnGroup.add(g);
    return SA.furnGroup.children.length - 1;
  };

  /** The game's checkout counter, dressed for a portrait: no card terminal or lane pole in front of the cashier,
   *  the register screen turned toward the viewer. Customer side is +Z. */
  SA.iconCounter = (x, z, ry = 0) => {
    const THREE = IC.THREE;
    const f = new SA.FM.FB();
    f.s.boxB(2.6, 0.82, 0.8, '#d9dee3', 0, 0, 0);
    f.s.boxB(2.62, 0.08, 0.82, '#d12c2c', 0, 0.74, 0);
    f.s.boxB(2.62, 0.05, 0.84, '#e9edf0', 0, 0.82, 0);
    f.s.boxB(1.45, 0.02, 0.5, '#1d1f21', -0.55, 0.87, 0.05);
    f.m.box(1.45, 0.06, 0.03, '#b8c0c7', -0.55, 0.9, 0.32);
    f.m.box(1.45, 0.06, 0.03, '#b8c0c7', -0.55, 0.9, -0.22);
    f.s.boxB(0.38, 0.03, 0.4, '#3b4248', 0.4, 0.87, 0.05);
    f.g.box(0.28, 0.01, 0.28, '#ffffff', 0.4, 0.905, 0.05);
    f.e.box(0.2, 0.004, 0.02, '#ff3030', 0.4, 0.91, 0.05);
    f.s.boxB(0.6, 0.02, 0.7, '#9aa4ad', 0.95, 0.87, 0.0);
    f.m.box(0.04, 0.35, 0.04, '#55606a', 0.95, 1.05, -0.28);
    f.s.box(0.46, 0.32, 0.05, '#20262b', 0.95, 1.36, -0.28);
    f.e.box(0.41, 0.27, 0.005, '#3b8fd9', 0.95, 1.36, -0.25);
    f.e.box(0.37, 0.05, 0.006, '#9fe0ff', 0.95, 1.43, -0.247);
    f.e.box(0.16, 0.035, 0.006, '#ffd54f', 1.04, 1.30, -0.247);
    f.s.boxB(0.4, 0.04, 0.18, '#30363c', 0.95, 0.87, -0.15);
    const geo = f.build();
    const g = new THREE.Group();
    furnMats();
    for (const part of ['solid', 'metal', 'glass', 'glow']) if (geo[part]) g.add(new THREE.Mesh(geo[part], SA.fmat[part]));
    g.position.set(x, 0, z);
    g.rotation.y = ry;
    SA.furnGroup.add(g);
  };

  /** A product in world space (metres). */
  SA.put = (pid, x, y, z, rx = 0, ry = 0, rz = 0, sc = 1) => {
    const THREE = IC.THREE;
    if (!SA.PRODUCT_MAP.get(pid)) throw new Error('no product ' + pid);
    if (!SA.pmat) SA.pmat = SA.PM.productMaterial();
    const m = new THREE.Mesh(SA.PM.productGeometry(pid), SA.pmat);
    m.position.set(x, y, z);
    m.rotation.set(rx, ry, rz);
    m.scale.setScalar(sc);
    SA.goods.add(m);
  };
  SA.clearGoods = () => { while (SA.goods.children.length) SA.goods.remove(SA.goods.children[0]); };

  /** A background photo (data URL or URL), drawn behind everything. */
  SA.setPlate = (url) => new Promise((res, rej) => {
    SA.tex.load(url, (t) => { t.colorSpace = IC.THREE.SRGBColorSpace; SA.plate = t; res(true); }, undefined, rej);
  });

  /** Extra lights for the hero shot: { key:[x,y,z,intensity,color], rim:[...], fill:[...] } */
  SA.lights = (o) => {
    const THREE = IC.THREE;
    if (!SA.extraLights) { SA.extraLights = new THREE.Group(); IC.scene.add(SA.extraLights); }
    while (SA.extraLights.children.length) SA.extraLights.remove(SA.extraLights.children[0]);
    for (const l of o) {
      const d = new THREE.DirectionalLight(l[4] ?? 0xffffff, l[3]);
      d.position.set(l[0], l[1], l[2]);
      SA.extraLights.add(d);
    }
  };
  SA.scaleBaseLights = (k) => { IC.scene.children.forEach((n) => { if (n.isLight) { n.userData.base = n.userData.base ?? n.intensity; n.intensity = n.userData.base * k; } }); };

  /** The moment in a clip when a hand is highest (the top of the wave). */
  SA.bestWave = (i, clip = 'wave') => {
    const p = SA.people[i];
    const c = SA.pack.clips[`${p.gender}_${clip}`];
    let best = { t: 0, y: -1 };
    for (let t = 0; t < c.duration; t += 0.05) {
      SA.pose(i, clip, t);
      for (const h of ['Bip01_R_Hand', 'Bip01_L_Hand']) {
        const v = new IC.THREE.Vector3();
        p.bones[h].getWorldPosition(v);
        if (v.y > best.y) best = { t: +t.toFixed(2), y: v.y, hand: h };
      }
    }
    return best;
  };

  SA.place = (i, o) => {
    const p = SA.people[i];
    if (o.x !== undefined) p.obj.position.x = o.x;
    if (o.z !== undefined) p.obj.position.z = o.z;
    if (o.y !== undefined) p.obj.position.y = o.y;
    if (o.ry !== undefined) p.obj.rotation.y = o.ry;
    if (o.visible !== undefined) p.obj.visible = o.visible;
    p.obj.updateMatrixWorld(true);
  };

  /** Head world position of person i (to aim the camera). */
  SA.head = (i) => {
    const p = SA.people[i];
    const h = p.bones['Bip01_Head'];
    const v = new IC.THREE.Vector3();
    h.getWorldPosition(v);
    return [v.x, v.y, v.z];
  };

  /** o: { cam, look, fov, w, h, cart:[x,z,ry] | null, bg: 'full'|'none', awning } -> PNG data URL */
  SA.render = (o) => {
    const THREE = IC.THREE;
    if (IC.human) IC.human.root.visible = false;
    IC.cart.visible = !!o.cart;
    IC.goods.visible = o.cartGoods !== false;
    if (o.cart) { IC.cart.position.set(o.cart[0], 0, o.cart[1]); IC.cart.rotation.y = o.cart[2]; }
    const W = o.w ?? 2048, Hh = o.h ?? 2048;
    if (IC.canvas.width !== W || IC.canvas.height !== Hh) {
      IC.canvas.width = W; IC.canvas.height = Hh; IC.renderer.setSize(W, Hh, false);
    }
    const cam = IC.camera;
    cam.fov = o.fov ?? 26; cam.aspect = W / Hh; cam.updateProjectionMatrix();
    cam.position.set(...o.cam); cam.lookAt(...o.look);
    if (o.bg === 'none') IC.scene.background = null;
    else if (o.bg === 'plate') IC.scene.background = SA.plate;
    else {
      const t = new THREE.CanvasTexture(IC.bgCanvas(W, Hh, o.awning !== false));
      t.colorSpace = THREE.SRGBColorSpace;
      IC.scene.background = t;
    }
    IC.renderer.setClearColor(0x000000, 0);
    IC.renderer.render(IC.scene, cam);
    return IC.canvas.toDataURL('image/png');
  };
})();
