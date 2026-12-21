// Sky, sun, ambient light, the store's steady key light and the day/night cycle (port of world/Daylight.ts).
// Outdoor materials are dimmed at night, window and lamp glows switch on, light pools appear.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Supermarket
{
    public class DayNight : MonoBehaviour
    {
        public Light sun, key;
        Material sky;
        /// <summary>0 = night .. 1 = full day</summary>
        public float daylight = 1;
        public float rain, snow;
        public bool powerOn = true;
        float time;
        Vector3 sunDirWeb = new Vector3(0.3f, 0.8f, 0.4f);

        class Outdoor { public Material m; public Color baseLinear; }
        class Glow { public Material m; public Color emissive; public float max; }
        readonly List<Outdoor> outdoor = new List<Outdoor>();
        readonly List<Glow> glows = new List<Glow>();
        readonly List<GameObject> nightOnly = new List<GameObject>();

        public static DayNight Create(Transform parent)
        {
            var go = new GameObject("DayNight");
            go.transform.SetParent(parent, false);
            var dn = go.AddComponent<DayNight>();
            dn.Init();
            return dn;
        }

        void Init()
        {
            var sunGo = new GameObject("Sun");
            sunGo.transform.SetParent(transform, false);
            sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.None;
            sun.color = new Color(1f, 0.95f, 0.87f);

            var keyGo = new GameObject("StoreLight");
            keyGo.transform.SetParent(transform, false);
            key = keyGo.AddComponent<Light>();
            key.type = LightType.Directional;
            key.shadows = LightShadows.Soft;
            key.shadowStrength = 0.75f;
            key.shadowBias = 0.03f;
            key.shadowNormalBias = 0.3f;
            key.color = new Color(1f, 0.98f, 0.94f);
            key.intensity = 0.85f;
            // light from (0.38, 1, 0.26) in web space, towards the scene
            key.transform.rotation = Quaternion.LookRotation(-WS.U(new Vector3(0.38f, 1f, 0.26f)).normalized, Vector3.forward);

            sky = Mats.Sky();
            RenderSettings.skybox = sky;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.sun = sun;
            // the shadow distance comes with the graphics quality (GraphicsQuality)
        }

        public void RegisterOutdoor(Material m)
        {
            if (m == null || outdoor.Exists(o => o.m == m)) return;
            outdoor.Add(new Outdoor { m = m, baseLinear = m.GetColor("_Color").linear });
        }

        public void RegisterNightGlow(Material m, Color emissiveLinear, float max)
        {
            if (m == null) return;
            glows.Add(new Glow { m = m, emissive = emissiveLinear, max = max });
        }

        public void RegisterNightOnly(GameObject go) { if (go != null) nightOnly.Add(go); }

        static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3 - 2 * t); }
        static Color L(string hex) => Data.HexLinear(hex);

        /// <summary>minutes: minutes since midnight; focus: the player (Unity position).</summary>
        public void Tick(float minutes, Vector3 focus, float dt)
        {
            time += dt;
            float hours = minutes / 60f;
            // sun path: rises 05:30, sets 21:00 (Nordic summer feel)
            float t = (hours - 5.5f) / (21f - 5.5f);
            float elev = Mathf.Sin(Mathf.Clamp(t, -0.25f, 1.25f) * Mathf.PI) * 0.95f;
            float az = Mathf.Lerp(-1.9f, 1.9f, t);
            sunDirWeb = new Vector3(Mathf.Sin(az) * Mathf.Cos(elev * 1.2f), Mathf.Sin(elev * 1.1f), Mathf.Cos(az) * 0.6f + 0.35f).normalized;
            float day = Smooth(-0.12f, 0.25f, elev);
            float dusk = Mathf.Clamp01(1 - Mathf.Abs(elev - 0.05f) / 0.28f) * Smooth(-0.2f, 0f, elev);
            daylight = day;

            Color top = Color.Lerp(L("#0a1330"), L("#2f7fd6"), day);
            Color hor = Color.Lerp(L("#1a2a48"), L("#b9dcf3"), day);
            hor = Color.Lerp(hor, L("#f39a5b"), dusk * 0.75f);
            top = Color.Lerp(top, L("#5a4f8e"), dusk * 0.35f);
            float rainDark = rain * 0.45f;
            top = Color.Lerp(top, L("#6b7680"), rainDark);
            hor = Color.Lerp(hor, L("#8a949c"), rainDark);
            float snowSky = snow * 0.5f * day;
            top = Color.Lerp(top, L("#a9b4be"), snowSky);
            hor = Color.Lerp(hor, L("#dfe6ec"), snowSky);
            Color sunCol = Color.Lerp(L("#fff3d6"), L("#ff9a4a"), dusk);

            Vector3 sunDir = WS.U(sunDirWeb).normalized;
            if (sky != null)
            {
                sky.SetVector("_Top", top);
                sky.SetVector("_Horizon", hor);
                sky.SetVector("_Bottom", L("#3b4a56"));
                sky.SetVector("_SunDir", sunDir);
                sky.SetVector("_SunColor", day > 0.02f ? sunCol : Color.black);
                sky.SetFloat("_Stars", 1 - Smooth(-0.15f, 0.05f, elev));
                sky.SetFloat("_Cloud", Mathf.Min(1, 0.55f + rain * 0.45f + snow * 0.4f));
                sky.SetFloat("_SkyTime", time);
            }

            RenderSettings.fogColor = (hor * 0.92f).gamma;
            RenderSettings.fogStartDistance = Mathf.Lerp(30, 70, day) * (1 - rain * 0.4f) * (1 - snow * 0.35f);
            RenderSettings.fogEndDistance = Mathf.Lerp(170, 330, day) * (1 - rain * 0.35f) * (1 - snow * 0.3f);

            // hemisphere + ambient light (three.js HemisphereLight / AmbientLight)
            float hemi = Mathf.Lerp(0.45f, 0.8f, day) * (1 - rain * 0.25f);
            float amb = powerOn ? 0.18f : 0.05f;
            Color skyC = Color.Lerp(L("#2b3b66"), L("#d6ebff"), day) * hemi + Color.white * amb;
            Color ground = Color.Lerp(L("#2a2622"), L("#8f8272"), day) * hemi + Color.white * amb;
            const float ambientScale = 0.62f; // Unity's built-in lighting has no 1/pi factor
            RenderSettings.ambientSkyColor = (skyC * ambientScale).gamma;
            RenderSettings.ambientEquatorColor = ((skyC + ground) * 0.5f * ambientScale).gamma;
            RenderSettings.ambientGroundColor = (ground * ambientScale).gamma;

            sun.color = sunCol.gamma;
            sun.intensity = Mathf.Max(0, day * 0.95f * (1 - rain * 0.6f) * (1 - snow * 0.45f)) * 0.55f;
            sun.transform.rotation = Quaternion.LookRotation(-sunDir, Vector3.up);
            sun.enabled = sun.intensity > 0.001f;

            // store key light: steady artificial light (dim during a power outage)
            float keyTarget = powerOn ? 0.8f : 0.08f;
            key.intensity = Mathf.Lerp(key.intensity, keyTarget, 1 - Mathf.Exp(-dt * 6));

            float od = Mathf.Lerp(0.2f, 1f, day) * (1 - rain * 0.2f);
            foreach (var o in outdoor)
            {
                var c = o.baseLinear * od;
                c.a = o.baseLinear.a; // keep the opacity of transparent overlays (snow)
                o.m.SetColor("_Color", c.gamma);
            }
            float night = 1 - day;
            float glowK = Smooth(0.35f, 0.8f, night);
            foreach (var g in glows) Mats.SetEmission(g.m, g.emissive * (g.max * glowK));
            bool showNight = night > 0.5f;
            foreach (var go in nightOnly) if (go.activeSelf != showNight) go.SetActive(showNight);
        }
    }
}
