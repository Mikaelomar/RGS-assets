// Rain streaks and falling snow around the camera (port of world/Rain.ts and world/Snow.ts), and the winter look
// of the street in the Christmas season (snow on the sidewalks and the parking lot, snow caps on the trees,
// port of City.setWinter). The particles are moved on the CPU like in the web version: rain is only drawn while
// the player is outdoors, and snowflakes only spawn outdoors, so they stay visible through the shop windows but
// never fall inside the building.
using System;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

namespace Supermarket
{
    public class Weather : MonoBehaviour
    {
        const int RAIN_N = 1400, SNOW_N = 1500;
        const float RAIN_SIZE = 24, SNOW_SIZE = 34, TOP = 14, STREAK = 0.45f;

        ParticleSystem rain, snow;
        readonly ParticleSystem.Particle[] rp = new ParticleSystem.Particle[RAIN_N];
        readonly ParticleSystem.Particle[] sp = new ParticleSystem.Particle[SNOW_N];
        // rain in web space, relative to the camera's x/z (y = the top of the streak)
        readonly Vector3[] rpos = new Vector3[RAIN_N];
        readonly float[] rspeed = new float[RAIN_N];
        // snow in web space (absolute)
        readonly Vector3[] spos = new Vector3[SNOW_N];
        readonly float[] sspeed = new float[SNOW_N], sphase = new float[SNOW_N];
        float t;
        int frame;
        Func<float, float, bool> isOutdoor;
        GameObject winter;

        public static Weather Create(Transform parent, Func<float, float, bool> isOutdoor)
        {
            var go = new GameObject("Weather");
            go.transform.SetParent(parent, false);
            var w = go.AddComponent<Weather>();
            w.isOutdoor = isOutdoor;
            w.Init();
            return w;
        }

        void Init()
        {
            var flake = SoftDot(32);
            rain = MakeSystem("Rain", Mats.Particle("rain", flake), RAIN_N, ParticleSystemRenderMode.Stretch);
            snow = MakeSystem("Snow", Mats.Particle("snow", flake), SNOW_N, ParticleSystemRenderMode.Billboard);
            for (int i = 0; i < RAIN_N; i++)
            {
                ResetRain(i, Random.value * TOP);
                rspeed[i] = 11 + Random.value * 5;
            }
            for (int i = 0; i < SNOW_N; i++)
            {
                sspeed[i] = 0.7f + Random.value * 0.8f;
                sphase[i] = Random.value * Mathf.PI * 2;
                spos[i].y = -100; // spawned on the first update
            }
        }

        /// <summary>A white dot with a soft edge (like the web's flake texture).</summary>
        static Texture2D SoftDot(int n)
        {
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "flake", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = new Vector2(x + 0.5f - n / 2f, y + 0.5f - n / 2f).magnitude / (n / 2f);
                    float a = d < 0.45f ? Mathf.Lerp(1, 0.85f, d / 0.45f) : Mathf.Lerp(0.85f, 0, Mathf.Clamp01((d - 0.45f) / 0.55f));
                    px[y * n + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(Mathf.Clamp01(a) * 255));
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        ParticleSystem MakeSystem(string name, Material mat, int max, ParticleSystemRenderMode mode)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.maxParticles = max;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = 1000;
            main.startSpeed = 0;
            main.gravityModifier = 0;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            var em = ps.emission;
            em.enabled = false;
            var sh = ps.shape;
            sh.enabled = false;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = mode;
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.sortMode = ParticleSystemSortMode.None;
            r.minParticleSize = 0;
            r.maxParticleSize = 1;
            if (mode == ParticleSystemRenderMode.Stretch)
            {
                r.velocityScale = 0;
                r.lengthScale = STREAK / 0.022f;
            }
            ps.Play();
            return ps;
        }

        void ResetRain(int i, float y = TOP)
        {
            rpos[i] = new Vector3((Random.value - 0.5f) * RAIN_SIZE, y, (Random.value - 0.5f) * RAIN_SIZE);
        }

        void SpawnSnow(int i, float cx, float cz, bool anyHeight)
        {
            for (int k = 0; k < 4; k++)
            {
                float x = cx + (Random.value - 0.5f) * SNOW_SIZE;
                float z = cz + (Random.value - 0.5f) * SNOW_SIZE;
                if (!isOutdoor(x, z)) continue;
                spos[i] = new Vector3(x, anyHeight ? Random.value * TOP : TOP - Random.value * 2, z);
                return;
            }
            spos[i].y = -100; // try again next frame
        }

        /// <summary>center: the camera (web space); rainK / snowK: 0..1; indoors: the player is inside the store.</summary>
        public void Tick(float dt, Vector3 center, float rainK, float snowK, bool indoors)
        {
            t += dt;
            frame++;
            TickRain(dt, center, rainK, indoors);
            TickSnow(dt, center, snowK);
        }

        void TickRain(float dt, Vector3 c, float k, bool indoors)
        {
            bool show = k > 0.05f && !indoors;
            if (rain.gameObject.activeSelf != show) rain.gameObject.SetActive(show);
            if (!show) return;
            var col = new Color(0.68f, 0.78f, 0.85f, 0.45f * k);
            for (int i = 0; i < RAIN_N; i++)
            {
                float d = rspeed[i] * dt;
                rpos[i].y -= d;
                if (rpos[i].y - STREAK < 0) ResetRain(i);
                var p = rpos[i];
                ref var q = ref rp[i];
                q.position = WS.U(c.x + p.x, p.y - STREAK / 2, c.z + p.z);
                q.velocity = new Vector3(0.001f, -rspeed[i], 0);
                q.startSize = 0.022f;
                q.startColor = col;
                q.startLifetime = 1000;
                q.remainingLifetime = 1000;
            }
            rain.SetParticles(rp, RAIN_N);
        }

        void TickSnow(float dt, Vector3 c, float k)
        {
            bool show = k > 0.05f;
            if (snow.gameObject.activeSelf != show) snow.gameObject.SetActive(show);
            if (!show) return;
            var col = new Color(1, 1, 1, 0.95f * Mathf.Min(1, k));
            int active = Mathf.FloorToInt(SNOW_N * Mathf.Min(1, k));
            float half = SNOW_SIZE / 2;
            int n = 0;
            for (int i = 0; i < SNOW_N; i++)
            {
                if (i >= active)
                {
                    spos[i].y = -100;
                    continue;
                }
                var p = spos[i];
                if (p.y < -50)
                {
                    SpawnSnow(i, c.x, c.z, true);
                    continue;
                }
                float ph = sphase[i];
                p.x += Mathf.Sin(t * 0.9f + ph) * 0.35f * dt + 0.12f * dt;
                p.z += Mathf.Cos(t * 0.7f + ph * 1.3f) * 0.3f * dt;
                p.y -= sspeed[i] * dt;
                spos[i] = p;
                if (p.y < 0 || Mathf.Abs(p.x - c.x) > half || Mathf.Abs(p.z - c.z) > half) { SpawnSnow(i, c.x, c.z, p.y >= 0); continue; }
                if ((i & 1) == (frame & 1) && !isOutdoor(p.x, p.z)) { SpawnSnow(i, c.x, c.z, false); continue; } // drifted into the building
                ref var q = ref sp[n++];
                q.position = WS.U(p);
                q.velocity = Vector3.zero;
                q.startSize = 0.11f;
                q.startColor = col;
                q.startLifetime = 1000;
                q.remainingLifetime = 1000;
            }
            snow.SetParticles(sp, n);
        }

        // ------------------------------------------------------------------ winter look of the street
        /// <summary>Snow on the sidewalks, the curbs and the parking lot, and snow caps on the trees.</summary>
        public void SetWinter(bool on, DayNight dn)
        {
            if (!on)
            {
                if (winter != null) winter.SetActive(false);
                return;
            }
            if (winter == null) winter = BuildWinter(dn);
            winter.SetActive(true);
        }

        GameObject BuildWinter(DayNight dn)
        {
            var root = new GameObject("Winter");
            root.transform.SetParent(transform, false);
            var tex = SnowTexture(256);
            Material Mk(string key, float opacity)
            {
                var m = Mats.Decal(key, new Color(1, 1, 1, opacity), tex, 0.12f);
                dn.RegisterOutdoor(m);
                return m;
            }
            var S = Data.street;
            void Plane(string name, float x0, float z0, float x1, float z1, float y, Material m)
            {
                var mb = new MeshBuild(5, 5);
                mb.Floor(x0, z0, x1, z1, y);
                mb.Spawn(root.transform, name, m, false, true);
            }
            Material thick = Mk("snow_thick", 0.97f), trampled = Mk("snow_trampled", 0.5f), slush = Mk("snow_slush", 0.75f);
            Plane("far_sidewalk", -70, S.roadZ1 + 0.05f, 140, S.farWalkZ1, 0.025f, thick);
            Plane("store_sidewalk", -70, 0.15f, 140, S.sidewalkZ1, 0.025f, trampled); // people walk here
            Plane("curb_near", -70, S.roadZ0, 140, S.roadZ0 + 0.7f, S.roadY + 0.02f, slush);
            Plane("curb_far", -70, S.roadZ1 - 0.7f, 140, S.roadZ1, S.roadY + 0.02f, slush);
            Plane("parking", 66, -32, 106, -2, 0.02f, trampled);
            // snow caps on the trees (the same spots as the city model's trees)
            var caps = new MeshBuild();
            var capCol = Data.HexLinear("#f4f8fc");
            void Cap(float tx, float tz)
            {
                caps.Sphere(1.32f, capCol, tx, 4.72f, tz, 9, 6, 0.42f);
                caps.Sphere(0.8f, capCol, tx + 0.7f, 3.78f, tz + 0.3f, 8, 5, 0.4f);
            }
            for (int x = -64; x <= 140; x += 12) Cap(x + 3, 18.2f);
            for (int z = -30; z <= -4; z += 8) Cap(105, z);
            Cap(-20, -44); Cap(10, -46); Cap(40, -46); Cap(70, -45); Cap(95, -44);
            var capMat = Mats.Lit("snow_caps", Color.white, smoothness: 0.15f);
            dn.RegisterOutdoor(capMat);
            caps.Spawn(root.transform, "tree_caps", capMat, true, true);
            return root;
        }

        /// <summary>Soft white noise like the web's snow canvas (slightly blue, slightly transparent).</summary>
        static Texture2D SnowTexture(int n)
        {
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "snow", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, anisoLevel = 4 };
            var px = new Color32[n * n];
            for (int i = 0; i < n * n; i++)
            {
                int x = i % n, y = i / n;
                float v0 = 0.5f + 0.25f * Mathf.Sin(x * 0.11f + Mathf.Sin(y * 0.07f) * 2) + 0.25f * Mathf.Sin(y * 0.09f + Mathf.Cos(x * 0.05f) * 3);
                int v = 236 + Mathf.FloorToInt(v0 * 19);
                px[i] = new Color32((byte)Mathf.Clamp(v - 6, 0, 255), (byte)Mathf.Clamp(v - 2, 0, 255), 255, (byte)Mathf.Clamp(Mathf.FloorToInt(205 + v0 * 50), 0, 255));
            }
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return tex;
        }
    }
}
