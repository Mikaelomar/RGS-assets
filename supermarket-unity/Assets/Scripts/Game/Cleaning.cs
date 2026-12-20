// Cleanliness (port of game/Cleaning.ts): a dirt map of the floor in 1 m cells (drawn as a dark, uneven overlay
// that follows the dirt), spills (puddles of water, milk, juice or a leak), litter, the restrooms and smudged
// fridge glass. Customers walking around make the floor dirty (more on rainy days) and now and then spill
// something or drop litter. The player mops with the mop from the mop bucket; cleaners do it on their own.
// The dirt, the spills and the restroom dirt are saved in the web version's format ("dirt", "spills", "wcDirt").
using System.Collections.Generic;
using UnityEngine;

namespace Supermarket
{
    public class Spill
    {
        public int uid;
        public float x, z, size;
        public string kind;
        public GameObject go;
    }

    public class CleaningSystem : MonoBehaviour
    {
        public const int GX0 = -16, GZ0 = -32, GW = 80, GH = 32; // 1 m cells covering the back rooms and the sales floor
        const int PX = 4; // overlay pixels per cell

        GameRoot g;
        public readonly float[] dirt = new float[GW * GH];
        public readonly List<Spill> spills = new List<Spill>();
        float wcCust, wcStaff;

        Texture2D tex;
        Color32[] pixels;
        byte[] noiseA;
        Material dirtMat;
        bool texDirty = true;
        float accT, texT;
        static readonly Dictionary<string, Material> spillMats = new Dictionary<string, Material>();
        static Mesh spillMesh;

        GameState S => g.state;

        public static CleaningSystem Create(GameRoot g)
        {
            var go = new GameObject("Cleaning");
            go.transform.SetParent(g.transform, false);
            var c = go.AddComponent<CleaningSystem>();
            c.g = g;
            c.BuildOverlay();
            c.Load();
            return c;
        }

        // ------------------------------------------------------------------ load / save
        public void Load()
        {
            var raw = S.raw;
            System.Array.Clear(dirt, 0, dirt.Length);
            var d = raw["dirt"];
            if (d.kind == JNode.Kind.Array && d.Count == GW * GH)
            {
                int i = 0;
                foreach (var v in d.Items) dirt[i++] = Mathf.Clamp01(v.F());
            }
            foreach (var sp in spills) if (sp.go != null) Destroy(sp.go);
            spills.Clear();
            foreach (var j in raw["spills"].Items)
            {
                var sp = new Spill { uid = j["uid"].I(), x = j["x"].F(), z = j["z"].F(), size = j["size"].F(0.6f), kind = j["kind"].S("water") };
                if (sp.uid == 0) sp.uid = Uid.Next();
                Uid.Bump(sp.uid);
                spills.Add(sp);
                MakeSpillMesh(sp);
            }
            var wc = raw["wcDirt"];
            wcCust = Mathf.Clamp01(wc["cust"].F());
            wcStaff = Mathf.Clamp01(wc["staff"].F());
            texDirty = true;
        }

        /// <summary>Copies the dirt, the spills and the restroom dirt into the save.</summary>
        public void SyncStates()
        {
            var raw = S.raw;
            var d = JNode.Arr();
            for (int i = 0; i < dirt.Length; i++) d.Add(JNode.Of(Mathf.Round(dirt[i] * 100) / 100));
            raw.Set("dirt", d);
            var sa = JNode.Arr();
            foreach (var sp in spills)
                sa.Add(JNode.Obj().Set("uid", JNode.Of(sp.uid)).Set("x", JNode.Of(Util.R2(sp.x))).Set("z", JNode.Of(Util.R2(sp.z)))
                    .Set("size", JNode.Of(Util.R2(sp.size))).Set("kind", JNode.Of(sp.kind)));
            raw.Set("spills", sa);
            raw.Set("wcDirt", JNode.Obj().Set("cust", JNode.Of(Util.R2(wcCust))).Set("staff", JNode.Of(Util.R2(wcStaff))));
        }

        // ------------------------------------------------------------------ the dirt map
        static int Cell(float x, float z)
        {
            int cx = Mathf.FloorToInt(x - GX0), cz = Mathf.FloorToInt(z - GZ0);
            if (cx < 0 || cz < 0 || cx >= GW || cz >= GH) return -1;
            return cz * GW + cx;
        }

        public float DirtAt(float x, float z)
        {
            int i = Cell(x, z);
            return i < 0 ? 0 : dirt[i];
        }

        public void AddDirt(float x, float z, float v)
        {
            int i = Cell(x, z);
            if (i < 0 || !g.store.IsIndoors(x, z)) return;
            dirt[i] = Mathf.Clamp01(dirt[i] + v);
            texDirty = true;
        }

        /// <summary>Cleans around a point; returns how much dirt was removed.</summary>
        public float MopAt(float x, float z, float amount)
        {
            float cleaned = 0;
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int i = Cell(x + dx * 0.8f, z + dz * 0.8f);
                    if (i < 0) continue;
                    float w = dx == 0 && dz == 0 ? 1 : 0.55f;
                    float before = dirt[i];
                    dirt[i] = Mathf.Max(0, before - amount * 0.9f * w);
                    cleaned += before - dirt[i];
                }
            if (cleaned > 0) texDirty = true;
            return cleaned;
        }

        /// <summary>The dirtiest floor cell (its centre) and how dirty it is.</summary>
        public float DirtiestSpot(out float x, out float z)
        {
            int best = -1;
            float bv = 0;
            for (int i = 0; i < dirt.Length; i++) if (dirt[i] > bv) { bv = dirt[i]; best = i; }
            x = best < 0 ? 0 : GX0 + best % GW + 0.5f;
            z = best < 0 ? 0 : GZ0 + best / GW + 0.5f;
            return bv;
        }

        // ------------------------------------------------------------------ restrooms
        public float Wc(string which) => which == "cust" ? wcCust : wcStaff;

        public void SetWc(string which, float v)
        {
            if (which == "cust") wcCust = Mathf.Clamp01(v);
            else wcStaff = Mathf.Clamp01(v);
        }

        public void AddWcDirt(string which, float v) => SetWc(which, Wc(which) + v);

        // ------------------------------------------------------------------ spills and litter
        public void AddSpill(float x, float z, string kind, float size = -1)
        {
            if (!g.store.IsIndoors(x, z) || spills.Count > 12) return;
            var sp = new Spill { uid = Uid.Next(), x = x, z = z, size = size > 0 ? size : Random.Range(0.45f, 0.8f), kind = kind };
            spills.Add(sp);
            MakeSpillMesh(sp);
            GameAudio.Play("drop", new Vector3(x, 0, z), 0.4f);
        }

        public Spill SpillAt(float x, float z)
        {
            foreach (var sp in spills) if (new Vector2(sp.x - x, sp.z - z).magnitude < sp.size + 0.2f) return sp;
            return null;
        }

        public Spill Find(int uid)
        {
            foreach (var sp in spills) if (sp.uid == uid) return sp;
            return null;
        }

        public void RemoveSpill(int uid)
        {
            var sp = Find(uid);
            if (sp == null) return;
            if (sp.go != null) Destroy(sp.go);
            spills.Remove(sp);
        }

        /// <summary>A crumpled receipt or a wrapper on the sales floor (a "litter" box anyone can pick up).</summary>
        public void AddLitter(float x, float z)
        {
            if (g.store.AreaAt(x, z) != "sales") return;
            int n = 0;
            foreach (var b in g.boxes.items.Values) if (b.Kind == "litter") n++;
            if (n > 10) return;
            g.AddBox(new BoxState { uid = Uid.Next(), pid = "apple", count = 0, exp = 0, x = x, y = Data.layout.FLOOR_Y, z = z, ry = Random.Range(0f, 6.28f), kind = "litter" });
        }

        /// <summary>The floor scrubber (an upgrade) cleans the whole floor for $5.</summary>
        public void RunScrubber()
        {
            if (!g.eco.Pay(5, "cleaning")) return;
            for (int i = 0; i < dirt.Length; i++) dirt[i] *= 0.15f;
            texDirty = true;
            GameAudio.Play("scrubber");
            Toasts.Show("The floor scrubber cleaned the whole floor!", ToastKind.Good, 3, "🧽");
            g.interact.GainXP(5);
        }

        /// <summary>0 (filthy) .. 1 (spotless) for the parts customers see.</summary>
        public float Cleanliness()
        {
            float sum = 0;
            int n = 0;
            foreach (var k in S.plots)
            {
                int comma = k.IndexOf(',');
                if (comma < 0 || !int.TryParse(k.Substring(0, comma), out int pc) || !int.TryParse(k.Substring(comma + 1), out int pr)) continue;
                for (int z = 0; z < 8; z += 2)
                    for (int x = 0; x < 8; x += 2)
                    {
                        int i = Cell(pc * 8 + x + 0.5f, -pr * 8 - z - 0.5f);
                        if (i >= 0) { sum += dirt[i]; n++; }
                    }
            }
            float avg = n > 0 ? sum / n : 0;
            int litter = 0;
            foreach (var b in g.boxes.items.Values)
            {
                if (b.held || b.go == null) continue;
                if (b.Kind == "litter") { litter++; continue; }
                if (b.Kind != "box" || b.s.count > 0) continue;
                var w = b.WebPos;
                if (g.store.AreaAt(w.x, w.z) == "sales") litter++;
            }
            int fullBins = 0;
            foreach (var f in g.furniture.items.Values) if (f.def.interact == "trash" && Interaction.RawF(f.s, "fill") >= 10) fullBins++;
            return Mathf.Clamp01(1 - avg * 1.5f - spills.Count * 0.05f - litter * 0.025f - fullBins * 0.06f - wcCust * 0.12f);
        }

        // ------------------------------------------------------------------ update
        public void Tick(float dt)
        {
            accT += dt;
            if (accT >= 0.5f)
            {
                float k = accT;
                accT = 0;
                float rate = g.eco.ClockRate();
                if (rate > 0)
                {
                    float rain = S.weather == "rain" || S.weather == "snow" ? 2.2f : 1;
                    if (g.customers != null)
                        foreach (var c in g.customers.list)
                        {
                            var a = c.agent;
                            if (c.removed || a == null || a.hidden || !c.shopper) continue;
                            if (a.speed > 0.2f) AddDirt(a.pos.x, a.pos.z, 0.0016f * k * rate * rain * (a.pos.z > -3 ? 1.8f : 1));
                            // now and then something is spilled or dropped
                            bool inside = c.state == CState.Shop || c.state == CState.Reach || c.state == CState.Queue || c.state == CState.ToCheckout;
                            if (inside && Random.value < k * 0.0025f * (g.events != null ? g.events.SpillMul() : 1)) AddSpill(a.pos.x, a.pos.z, Util.Pick(SpillKinds));
                            if (c.state == CState.Shop && Random.value < k * 0.002f) AddLitter(a.pos.x + Random.Range(-0.3f, 0.3f), a.pos.z + Random.Range(-0.3f, 0.3f));
                        }
                    if (g.staff != null)
                        foreach (var a in g.staff.Agents()) if (a.speed > 0.2f && !a.hidden) AddDirt(a.pos.x, a.pos.z, 0.0006f * k * rate);
                    // fridge glass and the customer restroom get dirtier while the store is open
                    if (S.open)
                    {
                        foreach (var f in g.furniture.items.Values)
                            if (f.def.coolTarget.HasValue && f.def.cat == "cold") Interaction.SetRaw(f.s, "dirt", Mathf.Min(1, Interaction.RawF(f.s, "dirt") + 0.00035f * k * rate));
                        if (g.store.HasRoom("custwc")) wcCust = Mathf.Min(1, wcCust + 0.0002f * k * rate);
                    }
                }
            }
            texT -= dt;
            if (texDirty && texT <= 0)
            {
                texDirty = false;
                texT = 0.6f;
                UpdateTexture();
            }
        }

        static readonly string[] SpillKinds = { "water", "milk", "juice" };

        // ------------------------------------------------------------------ drawing
        void BuildOverlay()
        {
            int tw = GW * PX, th = GH * PX;
            tex = new Texture2D(tw, th, TextureFormat.RGBA32, false) { name = "dirt", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            pixels = new Color32[tw * th];
            noiseA = new byte[tw * th];
            // a fixed stain pattern: two octaves of noise give the uneven, patchy look of dirty floors
            for (int py = 0; py < th; py++)
                for (int px = 0; px < tw; px++)
                {
                    float wx = px / (float)PX, wz = py / (float)PX;
                    float n1 = Mathf.PerlinNoise(wx * 0.35f + 11.3f, wz * 0.35f + 7.1f);
                    float n2 = Mathf.PerlinNoise(wx * 1.3f + 3.7f, wz * 1.3f + 19.4f);
                    float a = (0.35f + 0.65f * n1) * (0.7f + 0.5f * n2);
                    noiseA[py * tw + px] = (byte)Mathf.Clamp(a * 200, 0, 255);
                    var col = Color.Lerp(new Color(0.28f, 0.22f, 0.15f), new Color(0.42f, 0.36f, 0.28f), n2);
                    pixels[py * tw + px] = new Color32((byte)(col.r * 255), (byte)(col.g * 255), (byte)(col.b * 255), 0);
                }
            dirtMat = Mats.Decal("floor_dirt", Color.white, tex, 0.05f);
            // one quad over the whole grid (web x right, web z up in the texture)
            float y = Data.layout.FLOOR_Y + 0.003f;
            var m = new Mesh { name = "dirt_overlay" };
            m.vertices = new[] { WS.U(GX0, y, GZ0), WS.U(GX0 + GW, y, GZ0), WS.U(GX0 + GW, y, GZ0 + GH), WS.U(GX0, y, GZ0 + GH) };
            m.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            m.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            m.triangles = new[] { 0, 1, 2, 0, 2, 3 }; // clockwise seen from above
            m.RecalculateBounds();
            var go = new GameObject("dirt_overlay");
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = m;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = dirtMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = true;
        }

        void UpdateTexture()
        {
            int tw = GW * PX, th = GH * PX;
            for (int py = 0; py < th; py++)
            {
                // bilinear between the cell centres
                float cz = (py + 0.5f) / PX - 0.5f;
                int z0 = Mathf.FloorToInt(cz);
                float fz = cz - z0;
                int za = Mathf.Clamp(z0, 0, GH - 1), zb = Mathf.Clamp(z0 + 1, 0, GH - 1);
                int row = py * tw;
                for (int px = 0; px < tw; px++)
                {
                    float cx = (px + 0.5f) / PX - 0.5f;
                    int x0 = Mathf.FloorToInt(cx);
                    float fx = cx - x0;
                    int xa = Mathf.Clamp(x0, 0, GW - 1), xb = Mathf.Clamp(x0 + 1, 0, GW - 1);
                    float d00 = dirt[za * GW + xa], d10 = dirt[za * GW + xb], d01 = dirt[zb * GW + xa], d11 = dirt[zb * GW + xb];
                    byte alpha = 0;
                    if (d00 + d10 + d01 + d11 > 0.01f)
                    {
                        float d = Mathf.Lerp(Mathf.Lerp(d00, d10, fx), Mathf.Lerp(d01, d11, fx), fz);
                        float s = Mathf.Clamp01((d - 0.05f) / 0.95f);
                        s = s * s * (3 - 2 * s);
                        alpha = (byte)Mathf.Clamp(s * noiseA[row + px] * 0.85f * 1.275f, 0, 204);
                    }
                    pixels[row + px].a = alpha;
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false);
        }

        static Material SpillMat(string kind)
        {
            if (spillMats.TryGetValue(kind, out var m) && m != null) return m;
            Color c;
            switch (kind)
            {
                case "milk": c = new Color(250 / 255f, 250 / 255f, 245 / 255f, 0.86f); break;
                case "juice": c = new Color(1f, 150 / 255f, 40 / 255f, 0.78f); break;
                case "leak": c = new Color(120 / 255f, 180 / 255f, 230 / 255f, 0.72f); break;
                default: c = new Color(150 / 255f, 200 / 255f, 235 / 255f, 0.64f); break;
            }
            m = Mats.Decal("spill_" + kind, c, BlobTexture(), 0.9f);
            spillMats[kind] = m;
            return m;
        }

        static Texture2D blob;

        /// <summary>A puddle shape: a wobbly round blob with soft edges.</summary>
        static Texture2D BlobTexture()
        {
            if (blob != null) return blob;
            const int N = 128;
            blob = new Texture2D(N, N, TextureFormat.RGBA32, true) { name = "spill_blob", wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float dx = (x + 0.5f - N / 2f) / (N / 2f), dy = (y + 0.5f - N / 2f) / (N / 2f);
                    float ang = Mathf.Atan2(dy, dx);
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float edge = 0.78f + Mathf.Sin(ang * 3 + 0.7f) * 0.09f + Mathf.Cos(ang * 5 + 1.3f) * 0.06f + Mathf.Sin(ang * 9) * 0.025f;
                    float a = Mathf.Clamp01((edge - r) / 0.08f);
                    px[y * N + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            blob.SetPixels32(px);
            blob.Apply(true);
            return blob;
        }

        void MakeSpillMesh(Spill sp)
        {
            if (spillMesh == null)
            {
                spillMesh = new Mesh { name = "spill" };
                spillMesh.vertices = new[] { new Vector3(-0.5f, 0, -0.5f), new Vector3(0.5f, 0, -0.5f), new Vector3(0.5f, 0, 0.5f), new Vector3(-0.5f, 0, 0.5f) };
                spillMesh.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
                spillMesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
                spillMesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
                spillMesh.RecalculateBounds();
            }
            var go = new GameObject("spill_" + sp.uid);
            go.transform.SetParent(transform, false);
            go.transform.position = WS.U(sp.x, Data.layout.FLOOR_Y + 0.006f, sp.z);
            go.transform.rotation = Quaternion.Euler(0, Random.Range(0f, 360f), 0);
            go.transform.localScale = new Vector3(sp.size * 2, 1, sp.size * 2);
            go.AddComponent<MeshFilter>().sharedMesh = spillMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = SpillMat(sp.kind);
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            sp.go = go;
        }
    }
}
