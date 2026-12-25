# Store art with the game's real characters

Renders the Unity game's Rocketbox characters (FBX, textures and mocap poses from `Assets/Resources/Characters`)
together with the web game's checkout counter, products and shop awning, for store pictures and promo art.

```bash
cd supermarket-simulator && npx vite --config tools/trailer/vite.trailer.config.mjs &   # frozen dev server, 127.0.0.1:5174
node ../supermarket-unity/Tools/StoreArt/scene.mjs scene.json out/
```

`scene.json` lists the people (avatar id, place, clip and time — `"t": "peak"` is the top of a wave —, where they look,
smile and jaw), furniture (`iconCounter` or any `FurnitureModels` function), products, an optional background photo
and the renders (camera, field of view, size; `camHead` aims at a person's head).

The current Google Play icon and feature graphic are made from the owner's key art
(`supermarket-simulator/store/graphics/key-art.png`), see `supermarket-simulator/store/graphics/README.md`.
