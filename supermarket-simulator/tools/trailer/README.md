# Trailer and store screenshots

Everything in the video ads and store screenshots is captured from the real game, one frame at a time
(deterministic: fixed 1/30 s steps, virtual timers, seeded randomness), so the result is smooth even on a slow machine.
The music and sound effects are synthesized by `soundtrack.py` (no samples).

```bash
cd supermarket-simulator
npm i -D playwright && npx playwright install chromium   # once (any Playwright with Chromium works)
pip install numpy scipy                                  # for the soundtrack; ffmpeg must be installed

# 1) a dev server without hot reload (editing src while capturing would otherwise reload the page)
npx vite --config tools/trailer/vite.trailer.config.mjs &          # http://127.0.0.1:5174

# 2) quick look: 3 frames per shot at low resolution
node tools/trailer/trailer.mjs --preview

# 3) full capture, 1920x1080 @ 30 fps (about 1 h with software rendering)
node tools/trailer/trailer.mjs --fresh
#    re-render single shots later:  --shots=enter --offset=0   (offset = first frame number of that shot)

# 4) soundtrack + the three videos -> tools/trailer/out/video/
python3 tools/trailer/encode.py

# 5) store screenshots (Android 1920x1080, iPhone 6.9", iPad 13") and the feature graphic -> tools/trailer/out/store-graphics/
node tools/trailer/storeshots.mjs
```

- `trailer_page.js`: injected into the game page: virtual clock, store builders (corner shop, supermarket, mega hypermarket), camera helpers, captions.
- `trailer_shots.js`: the shot list (camera paths, what happens in each shot, captions, sound cues).
- `vertical_overlay.html`: the frame for the 9:16 version (`node tools/trailer/render_overlay.mjs` renders it to `vertical_overlay.png`).
- Output folders are not committed (`out/`).
