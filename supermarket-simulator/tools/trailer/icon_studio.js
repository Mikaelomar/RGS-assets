// Injected into the game page: builds the app icon scene from the game's own models
// (a smiling employee waving behind a cart full of groceries, shop awning behind) and renders it
// on its own transparent WebGL canvas so the store icon and the Android adaptive-icon layers match.
(() => {
  const IC = (window.IC = {});
  IC.init = async () => {
    const G = window.game;
    G.stop();
    document.querySelector('.title-screen')?.remove();
    document.getElementById('boot-screen')?.remove();
    const threeUrl = performance.getEntriesByType('resource').map((e) => e.name).find((n) => /\/deps\/three\.js/.test(n));
    const THREE = (IC.THREE = await import(threeUrl));
    const { Human, staffLook } = await import('/src/gfx/Human.ts');
    const { GeoBuilder } = await import('/src/gfx/GeoBuilder.ts');
    const FM = await import('/src/gfx/FurnitureModels.ts');
    const PM = await import('/src/gfx/ProductMeshes.ts');
    const { PRODUCT_MAP } = await import('/src/data/products.ts');

    const scene = (IC.scene = new THREE.Scene());
    // lights: warm key from the front-left, cool rim from behind, soft sky fill
    scene.add(new THREE.HemisphereLight(0xffffff, 0xd8b48a, 1.25));
    const key = new THREE.DirectionalLight(0xfff1dc, 2.4);
    key.position.set(-2.2, 3.6, 4.2);
    scene.add(key);
    const rim = new THREE.DirectionalLight(0xffffff, 1.6);
    rim.position.set(2.6, 2.8, -3.0);
    scene.add(rim);
    const fill = new THREE.DirectionalLight(0xffe0c0, 0.6);
    fill.position.set(3, 1.2, 3);
    scene.add(fill);

    // the employee: red store polo, waving, smiling
    IC.setHuman = (seed, female) => {
      if (IC.human) IC.human.dispose();
      const human = (IC.human = new Human(staffLook(seed, female, '#e53935', 'polo')));
      human.pose = 'wave';
      scene.add(human.root);
      return { hair: human.look.hair, hairStyle: human.look.hairStyle, glasses: !!human.look.glasses, beard: !!human.look.beard, skin: human.look.skin };
    };
    IC.setHuman(IC.seed ?? 7, IC.female ?? true);

    // the cart with the shopping piled high
    const s = new GeoBuilder();
    const mm = new GeoBuilder();
    FM.cartMesh(s, mm, 0, 0);
    const cart = (IC.cart = new THREE.Group());
    const solid = new THREE.MeshStandardMaterial({ vertexColors: true, roughness: 0.55 });
    const metal = new THREE.MeshStandardMaterial({ vertexColors: true, roughness: 0.3, metalness: 0.55 });
    cart.add(new THREE.Mesh(s.build(), solid), new THREE.Mesh(mm.build(), metal));
    scene.add(cart);
    const goods = (IC.goods = new THREE.Group());
    cart.add(goods);
    const pmat = PM.productMaterial();
    IC.put = (pid, x, y, z, rx = 0, ry = 0, rz = 0, sc = 1.35) => {
      if (!PRODUCT_MAP.get(pid)) return;
      const m = new THREE.Mesh(PM.productGeometry(pid), pmat);
      m.position.set(x, y, z);
      m.rotation.set(rx, ry, rz);
      m.scale.setScalar(sc);
      goods.add(m);
    };

    // background: warm gradient, red-white shop awning along the top
    IC.bgCanvas = (w = 2048, h = 2048, awning = true) => {
      const c = document.createElement('canvas');
      c.width = w;
      c.height = h;
      const x = c.getContext('2d');
      const g = x.createRadialGradient(w * 0.5, h * 0.55, w * 0.05, w * 0.5, h * 0.55, w * 0.78);
      g.addColorStop(0, '#fff3b0');
      g.addColorStop(0.45, '#ffc94d');
      g.addColorStop(1, '#ff8a3d');
      x.fillStyle = g;
      x.fillRect(0, 0, w, h);
      if (awning) {
        const n = 7, sw = w / n, top = h * 0.17, sc = sw / 2;
        for (let i = 0; i < n; i++) {
          x.fillStyle = i % 2 ? '#ffffff' : '#e53935';
          x.fillRect(i * sw, 0, sw, top);
          x.beginPath();
          x.arc(i * sw + sw / 2, top, sc, 0, Math.PI);
          x.fill();
        }
        // soft shadow under the scallops
        const sh = x.createLinearGradient(0, top, 0, top + sc * 1.6);
        sh.addColorStop(0, 'rgba(120,40,0,0.22)');
        sh.addColorStop(1, 'rgba(120,40,0,0)');
        x.globalCompositeOperation = 'multiply';
        x.fillStyle = sh;
        x.fillRect(0, top, w, sc * 1.6);
        x.globalCompositeOperation = 'source-over';
      }
      return c;
    };

    const canvas = (IC.canvas = document.createElement('canvas'));
    canvas.width = canvas.height = 2048;
    canvas.style.cssText = 'position:fixed;left:0;top:0;width:1024px;height:1024px;z-index:2147483647';
    document.body.appendChild(canvas);
    const r = (IC.renderer = new THREE.WebGLRenderer({ canvas, alpha: true, antialias: true, preserveDrawingBuffer: true }));
    r.setPixelRatio(1);
    r.setSize(2048, 2048, false);
    r.outputColorSpace = THREE.SRGBColorSpace;
    r.toneMapping = G.engine.renderer.toneMapping;
    r.toneMappingExposure = G.engine.renderer.toneMappingExposure;
    IC.camera = new THREE.PerspectiveCamera(26, 1, 0.05, 60);
    return true;
  };

  /** o: { cam:[x,y,z], look:[x,y,z], fov, cart:[x,z,ry], humanRy, t (wave phase), bg: 'full'|'none'|'only' } */
  IC.render = (o) => {
    const { THREE } = IC;
    const h = IC.human;
    h.root.position.set(0, 0, 0);
    h.root.rotation.y = o.humanRy ?? 0;
    h.root.visible = o.bg !== 'only';
    IC.cart.visible = o.bg !== 'only';
    // one 0.1 s step blends the pose fully (Human.update eases bones with k = dt * 10)
    h.t = (o.t ?? 0.2) - 0.1;
    h.update(0.1);
    // icon style: a slightly bigger head so the face reads at small sizes
    h.bones[5].scale.setScalar(o.headScale ?? 1);
    h.root.updateMatrixWorld(true);
    IC.cart.position.set(o.cart[0], 0, o.cart[1]);
    IC.cart.rotation.y = o.cart[2];
    // output size (square icon by default; wide for the store feature graphic)
    const W = o.w ?? 2048, Hh = o.h ?? 2048;
    if (IC.canvas.width !== W || IC.canvas.height !== Hh) {
      IC.canvas.width = W;
      IC.canvas.height = Hh;
      IC.renderer.setSize(W, Hh, false);
    }
    const cam = IC.camera;
    cam.fov = o.fov ?? 26;
    cam.aspect = W / Hh;
    cam.updateProjectionMatrix();
    cam.position.set(...o.cam);
    cam.lookAt(...o.look);
    if (o.bg === 'none') IC.scene.background = null;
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
