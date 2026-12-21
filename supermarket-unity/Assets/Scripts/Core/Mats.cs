// Shared materials and textures (created once, reused by every mesh).
// Color convention: _Color is an sRGB color (Unity converts it in Linear color space);
// _EmissionColor and the sky colors are linear values set with SetVector.
using System.Collections.Generic;
using UnityEngine;

namespace Supermarket
{
    public static class Mats
    {
        static Shader lit, glass, unlit, sky, additive, text, decal, particle, ghost;
        static readonly Dictionary<string, Material> cache = new Dictionary<string, Material>();
        static readonly Dictionary<string, Texture2D> textures = new Dictionary<string, Texture2D>();
        static readonly Dictionary<Font, Material> textMats = new Dictionary<Font, Material>();

        static Shader Find(string name, string fallback)
        {
            var s = Shader.Find(name);
            if (s == null)
            {
                Debug.LogError("Supermarket: shader " + name + " not found (Assets/Resources/Shaders).");
                s = Shader.Find(fallback);
            }
            return s;
        }

        static void Init()
        {
            if (lit != null) return;
            lit = Find("Supermarket/Lit", "Standard");
            glass = Find("Supermarket/Glass", "Standard");
            unlit = Find("Supermarket/Unlit", "Unlit/Color");
            sky = Find("Supermarket/Sky", "Skybox/Procedural");
            additive = Find("Supermarket/Additive", "Particles/Standard Unlit");
            text = Find("Supermarket/Text", "GUI/Text Shader");
            decal = Find("Supermarket/Decal", "Legacy Shaders/Transparent/Diffuse");
            ghost = Shader.Find("Supermarket/Ghost");
            if (ghost == null)
            {
                Debug.LogError("Supermarket: shader Supermarket/Ghost not found (Assets/Resources/Shaders).");
                ghost = additive;
            }
            particle = Shader.Find("Supermarket/Particle");
            if (particle == null)
            {
                Debug.LogError("Supermarket: shader Supermarket/Particle not found (Assets/Resources/Shaders).");
                particle = additive;
            }
        }

        /// <summary>Texture from Resources/WebExport/Textures or Resources/WebExport (e.g. "City/city_3_n").</summary>
        public static Texture2D Tex(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (textures.TryGetValue(name, out var t)) return t;
            t = Resources.Load<Texture2D>("WebExport/Textures/" + name);
            if (t == null) t = Resources.Load<Texture2D>("WebExport/" + name);
            if (t != null)
            {
                t.wrapMode = TextureWrapMode.Repeat;
                t.anisoLevel = 4;
            }
            else Debug.LogWarning("Supermarket: texture " + name + " not found");
            textures[name] = t;
            return t;
        }

        public static Material Cached(string key) => cache.TryGetValue(key, out var m) ? m : null;

        /// <summary>Lit material. Vertex colors always multiply the color (white = no change).</summary>
        public static Material Lit(string key, Color color, string tex = null, string normal = null, float smoothness = 0.2f, float metallic = 0f, string emission = null)
        {
            Init();
            if (cache.TryGetValue(key, out var m)) return m;
            m = new Material(lit) { name = key };
            m.SetColor("_Color", color);
            if (tex != null) { var t = Tex(tex); if (t != null) m.SetTexture("_MainTex", t); }
            if (normal != null) { var n = Tex(normal); if (n != null) m.SetTexture("_BumpMap", n); }
            if (emission != null) { var e = Tex(emission); if (e != null) m.SetTexture("_EmissionMap", e); }
            m.SetVector("_EmissionColor", Vector4.zero);
            m.SetFloat("_Glossiness", smoothness);
            m.SetFloat("_Metallic", metallic);
            m.enableInstancing = true;
            cache[key] = m;
            return m;
        }

        /// <summary>Sets the emission of a Lit material (linear color, may be brighter than 1).</summary>
        public static void SetEmission(Material m, Color linear) => m.SetVector("_EmissionColor", new Vector4(linear.r, linear.g, linear.b, 1));

        public static Material Glass(string key, Color color, float smoothness = 0.95f)
        {
            Init();
            if (cache.TryGetValue(key, out var m)) return m;
            m = new Material(glass) { name = key };
            m.SetColor("_Color", color);
            m.SetFloat("_Glossiness", smoothness);
            m.renderQueue = 3000;
            cache[key] = m;
            return m;
        }

        public static Material Unlit(string key, Color color, bool cullFront = false, bool noFog = false, string tex = null)
        {
            Init();
            if (cache.TryGetValue(key, out var m)) return m;
            m = new Material(unlit) { name = key };
            m.SetColor("_Color", color);
            if (tex != null) { var t = Tex(tex); if (t != null) m.SetTexture("_MainTex", t); }
            m.SetFloat("_Cull", cullFront ? 1f : 2f);
            m.SetFloat("_NoFog", noFog ? 1f : 0f);
            m.enableInstancing = true;
            cache[key] = m;
            return m;
        }

        /// <summary>Lit transparent material for things lying flat on the floor (dirt, spills).</summary>
        public static Material Decal(string key, Color color, Texture tex, float smoothness = 0.2f)
        {
            Init();
            if (cache.TryGetValue(key, out var m)) return m;
            m = new Material(decal) { name = key };
            m.SetColor("_Color", color);
            if (tex != null) m.SetTexture("_MainTex", tex);
            m.SetFloat("_Glossiness", smoothness);
            cache[key] = m;
            return m;
        }

        public static Material Additive(string key, string tex)
        {
            Init();
            if (cache.TryGetValue(key, out var m)) return m;
            m = new Material(additive) { name = key };
            var t = Tex(tex);
            if (t != null) { t.wrapMode = TextureWrapMode.Clamp; m.SetTexture("_MainTex", t); }
            m.renderQueue = 3010;
            cache[key] = m;
            return m;
        }

        /// <summary>See-through flat colour for placement previews (color in sRGB, alpha = opacity).</summary>
        public static Material Ghost(string key, Color color)
        {
            Init();
            if (cache.TryGetValue(key, out var m)) return m;
            m = new Material(ghost) { name = key };
            m.SetColor("_Color", color);
            m.renderQueue = 3010;
            cache[key] = m;
            return m;
        }

        /// <summary>Alpha-blended particle material (rain, snow) with its own texture.</summary>
        public static Material Particle(string key, Texture2D tex)
        {
            Init();
            if (cache.TryGetValue(key, out var m)) return m;
            m = new Material(particle) { name = key };
            if (tex != null) m.SetTexture("_MainTex", tex);
            m.renderQueue = 3020;
            cache[key] = m;
            return m;
        }

        public static Material Sky()
        {
            Init();
            if (cache.TryGetValue("sky", out var m)) return m;
            m = new Material(sky) { name = "sky" };
            cache["sky"] = m;
            return m;
        }

        /// <summary>Material for TextMesh text in the 3D world (depth tested, unlike the default font material).</summary>
        public static Material Text(Font font)
        {
            Init();
            if (font == null) return null;
            if (textMats.TryGetValue(font, out var m)) return m;
            m = new Material(text) { name = "text_" + font.name };
            m.mainTexture = font.material != null ? font.material.mainTexture : null;
            textMats[font] = m;
            if (textMats.Count == 1) UnityEngine.Font.textureRebuilt += OnFontTextureRebuilt;
            return m;
        }

        static void OnFontTextureRebuilt(Font f)
        {
            if (f != null && textMats.TryGetValue(f, out var m) && f.material != null) m.mainTexture = f.material.mainTexture;
        }

        static readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();

        /// <summary>Font from Resources/Fonts ("LilitaOne", "Nunito-ExtraBold", "Nunito-Bold", "Nunito-Regular").</summary>
        public static Font GetFont(string name)
        {
            if (fonts.TryGetValue(name, out var f)) return f;
            f = Resources.Load<Font>("Fonts/" + name);
            if (f == null) Debug.LogWarning("Supermarket: font " + name + " not found");
            fonts[name] = f;
            return f;
        }

        // ---------------------------------------------------------------- the game's materials (same look as the web version)
        // roughness r in three.js ~ smoothness 1 - r in Unity
        public static Material Paint => Lit("paint", Color.white, smoothness: 0.08f);
        public static Material Brick => Lit("brick", Color.white, "brick", "brick_n", 0.1f);
        public static Material Plaster => Lit("plaster", Color.white, "plaster", null, 0.15f);
        public static Material Roof => Lit("roof", Color.white, "roof", null, 0f);
        public static Material FloorSales => Lit("floor_sales", Color.white, "floor_sales", "floor_sales_n", 0.68f);
        public static Material Concrete => Lit("concrete", Color.white, "concrete", null, 0.25f);
        public static Material Vinyl => Lit("vinyl", Color.white, "floor_vinyl", "floor_vinyl_n", 0.5f);
        public static Material Wood => Lit("wood", Color.white, "wood", null, 0.4f);
        public static Material SmallTile => Lit("smalltile", Color.white, "floor_small", "floor_small_n", 0.65f);
        public static Material Ceiling => Lit("ceiling", Color.white, "ceiling", null, 0.05f);
        public static Material WindowGlass => Glass("window_glass", new Color(0.81f, 0.9f, 0.95f, 0.18f));
        public static Material Frame => Lit("frame", Color.white, smoothness: 0.6f, metallic: 0.45f);
        public static Material Glow => Unlit("glow", Color.white);
        public static Material Fence => Lit("fence", Color.white, smoothness: 0.4f, metallic: 0.4f);
        public static Material Sign => Lit("sign", Color.white, smoothness: 0.6f);

        public static Material FurnSolid => Lit("furn_solid", Color.white, smoothness: 0.28f);
        public static Material FurnMetal => Lit("furn_metal", Color.white, smoothness: 0.68f, metallic: 0.55f);
        public static Material FurnGlass => Glass("furn_glass", new Color(0.87f, 0.94f, 1f, 0.16f));
        public static Material FurnGlow => Unlit("furn_glow", Color.white);
        public static Material Product => Lit("product", Color.white, "product_atlas", null, 0.45f);
        public static Material Car => Lit("car", Color.white, smoothness: 0.55f, metallic: 0.2f);

        public static Material ForFloor(string kind)
        {
            switch (kind)
            {
                case "sales": return FloorSales;
                case "vinyl": return Vinyl;
                case "wood": return Wood;
                case "smalltile": return SmallTile;
                default: return Concrete;
            }
        }
    }
}
