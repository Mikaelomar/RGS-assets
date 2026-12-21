// Street, sidewalks, neighbor buildings, parking lot, trees, lamps, the billboard and traffic.
// The static city comes from the web version (WebExport/city.bytes + city_info.json, already in Unity space);
// meshes that share a material are merged to keep draw calls low.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Supermarket
{
    public class City : MonoBehaviour
    {
        class Car { public Transform t; public float speed; public float lane; public int dir; public float x; public bool heard; }
        readonly List<Car> cars = new List<Car>();
        /// <summary>Things on the road the cars must not hit (web x/z), e.g. the delivery truck.</summary>
        public readonly List<Vector2> blockers = new List<Vector2>();

        public static City Create(Transform parent, DayNight dn)
        {
            var go = new GameObject("City");
            go.transform.SetParent(parent, false);
            var c = go.AddComponent<City>();
            c.Build(dn);
            return c;
        }

        class Group { public Material mat; public bool cast, receive, nightOnly; public readonly List<CombineInstance> parts = new List<CombineInstance>(); }

        void Build(DayNight dn)
        {
            var pack = MeshPack.Load("WebExport/city");
            var ta = Resources.Load<TextAsset>("WebExport/city_info");
            if (ta == null) { Debug.LogError("Supermarket: WebExport/city_info.json missing"); return; }
            var json = JNode.Parse(ta.text);
            var groups = new Dictionary<string, Group>();
            var glowRegistered = new HashSet<Material>();
            foreach (var e in json["meshes"].Items)
            {
                var mesh = pack.Get(e["name"].S());
                if (mesh == null) continue;
                string map = e["map"].S(), nrm = e["normalMap"].S(), emap = e["emissiveMap"].S();
                string color = e["color"].S("#ffffff"), emissive = e["emissive"].S();
                float rough = e["roughness"].F(1), metal = e["metalness"].F();
                bool additive = e["additive"].B(), nightOnly = e["nightOnly"].B();
                bool hasGlow = e.Has("nightGlow");
                float glowMax = e["nightGlow"].F();
                string key = additive ? "pool_" + map
                    : $"city|{map}|{nrm}|{emap}|{color}|{emissive}|{rough:0.00}|{metal:0.00}|{(hasGlow ? glowMax : -1):0.00}";
                Material mat;
                if (additive) mat = Mats.Additive("city_" + key, "City/" + map);
                else
                {
                    mat = Mats.Cached(key);
                    if (mat == null)
                    {
                        mat = Mats.Lit(key, Data.Hex(color), map != null ? "City/" + map : null, nrm != null ? "City/" + nrm : null, 1 - rough, metal, emap != null ? "City/" + emap : null);
                        bool glowOnly = hasGlow && emap == null; // lamp and shop window glows (not dimmed, glow color = vertex color)
                        if (glowOnly) mat.SetFloat("_EmissionVC", 1);
                        else dn.RegisterOutdoor(mat);
                    }
                    if (hasGlow && glowRegistered.Add(mat)) dn.RegisterNightGlow(mat, Data.HexLinear(emissive ?? "#ffffff"), glowMax);
                }
                bool cast = e["cast"].B(), receive = e["receive"].B();
                string gk = key + (cast ? "|c" : "") + (receive ? "|r" : "") + (nightOnly ? "|n" : "");
                if (!groups.TryGetValue(gk, out var g)) groups[gk] = g = new Group { mat = mat, cast = cast, receive = receive, nightOnly = nightOnly };
                g.parts.Add(new CombineInstance { mesh = mesh, transform = Matrix4x4.identity });
            }
            int n = 0;
            foreach (var g in groups.Values)
            {
                var go = new GameObject("city_" + n++);
                go.transform.SetParent(transform, false);
                Mesh m;
                if (g.parts.Count == 1) m = g.parts[0].mesh;
                else
                {
                    int verts = 0;
                    foreach (var p in g.parts) verts += p.mesh.vertexCount;
                    m = new Mesh { name = go.name };
                    if (verts > 65535) m.indexFormat = IndexFormat.UInt32;
                    m.CombineMeshes(g.parts.ToArray(), true, false);
                }
                // Additive glow materials have no normal map slot: asking for it logs an error.
                if (g.mat.HasProperty("_BumpMap") && g.mat.GetTexture("_BumpMap") != null && m.tangents.Length == 0) m.RecalculateTangents();
                go.AddComponent<MeshFilter>().sharedMesh = m;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = g.mat;
                r.shadowCastingMode = g.cast ? ShadowCastingMode.On : ShadowCastingMode.Off;
                r.receiveShadows = g.receive;
                if (g.nightOnly) dn.RegisterNightOnly(go);
            }

            BuildGround();
            BuildTraffic(pack, json);
        }

        /// <summary>Walkable ground: sidewalks and lots at y = 0, the road 15 cm lower.</summary>
        void BuildGround()
        {
            var S = Data.street;
            var col = new GameObject("GroundColliders");
            col.transform.SetParent(transform, false);
            void Box(float x0, float z0, float x1, float z1, float top)
            {
                var bc = col.AddComponent<BoxCollider>();
                bc.center = WS.U((x0 + x1) / 2, top - 1, (z0 + z1) / 2);
                bc.size = new Vector3(x1 - x0, 2, z1 - z0);
            }
            Box(-260, -260, 360, S.roadZ0, 0);
            Box(-260, S.roadZ0, 360, S.roadZ1, S.roadY);
            Box(-260, S.roadZ1, 360, 260, 0);
        }

        void BuildTraffic(MeshPack pack, JNode json)
        {
            var names = json["cars"].Strings();
            if (names.Length == 0) return;
            var rng = new Rng(2024);
            var S = Data.street;
            for (int i = 0; i < 7; i++)
            {
                var mesh = pack.Get(names[i % names.Length]);
                if (mesh == null) continue;
                var go = new GameObject("car_" + i);
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = Mats.Car;
                r.shadowCastingMode = ShadowCastingMode.On;
                int dir = i % 2 == 1 ? 1 : -1;
                var c = new Car { t = go.transform, dir = dir, lane = dir < 0 ? S.laneNear : S.laneFar, x = -150 + rng.Range(0, 400), speed = rng.Range(8, 13) };
                go.transform.rotation = WS.Yaw(dir > 0 ? Mathf.PI / 2 : -Mathf.PI / 2);
                go.transform.position = WS.U(c.x, S.roadY, c.lane);
                cars.Add(c);
            }
        }

        void Update()
        {
            float dt = Time.deltaTime;
            float roadY = Data.street.roadY;
            foreach (var c in cars)
            {
                float speed = c.speed;
                foreach (var b in blockers)
                {
                    if (Mathf.Abs(b.y - c.lane) > 2.5f) continue;
                    float ahead = (b.x - c.x) * c.dir;
                    if (ahead > 0 && ahead < 14) speed = Mathf.Min(speed, Mathf.Max(0, (ahead - 7) * 1.5f));
                }
                foreach (var o in cars)
                {
                    if (o == c || o.lane != c.lane) continue;
                    float ahead = (o.x - c.x) * c.dir;
                    if (ahead > 0 && ahead < 9) speed = Mathf.Min(speed, Mathf.Max(0, (ahead - 6) * 2));
                }
                c.x += speed * c.dir * dt;
                if (c.dir > 0 && c.x > 260) c.x = -160;
                if (c.dir < 0 && c.x < -160) c.x = 260;
                c.t.position = WS.U(c.x, roadY, c.lane);
                // the sound of a car driving past peaks 1.6 s after it starts: start it that far before the car is
                // level with the player (quietly through the store's walls)
                var ear = GameAudio.Listener;
                float toEar = (ear.x - c.x) * c.dir;
                if (!c.heard && toEar > 0 && toEar < speed * 1.6f && speed > 3)
                {
                    c.heard = true;
                    GameAudio.Play("car", new Vector3(ear.x, 0, c.lane), 0.6f * GameAudio.OutdoorGain, 45);
                }
                else if (toEar < -20 || toEar > 60) c.heard = false;
            }
        }
    }
}
