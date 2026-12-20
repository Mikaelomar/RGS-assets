// Products sitting on shelves and in crates (port of game/Stock.ts).
// computeLayout gives every item's transform in a slot (same numbers as the web version);
// each stocked slot is drawn as one merged mesh: full detail up close (front rows), low detail further away.
using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.Rendering;

namespace Supermarket
{
    public class StockLayout
    {
        public List<Matrix4x4> mats = new List<Matrix4x4>(); // item transforms in the slot frame (web space)
        public int frontCount, capacity, nearCount;

        static readonly HashSet<string> STACKABLE = new HashSet<string> { "box", "can", "butter", "bar", "eggs", "tray", "cheese", "tp", "folded", "jar", "tub", "cup", "blister", "buns" };
        static readonly Dictionary<string, StockLayout> cache = new Dictionary<string, StockLayout>();

        static string Fx(double v) => v.ToString("F3", CultureInfo.InvariantCulture);
        static double JsRound(double v) => Math.Floor(v + 0.5);

        /// <summary>Item placement in a slot of size w x d x h (port of computeLayout in game/Stock.ts).</summary>
        public static StockLayout Compute(float sw, float sdep, float sh, string layout, ProductDef p, int maxCap = 40, string seedKey = "")
        {
            string key = $"{Fx(sw)}|{Fx(sdep)}|{Fx(sh)}|{layout}|{p.id}|{maxCap}|{seedKey}";
            if (cache.TryGetValue(key, out var cached)) return cached;
            double w = p.w, h = p.h, d = p.d;
            double SW = sw, SD = sdep, SH = sh;
            const double gap = 0.006;
            var lay = new StockLayout();
            var mats = lay.mats;
            int frontCount = 0;
            var rng = new Rng(key.Length * 7919 + p.id[0] * 31 + JsRound(sw * 1000.0));
            if (layout == "pile")
            {
                // heap of loose produce, two layers
                int cols = Math.Max(1, (int)Math.Floor(SW / (w * 1.02)));
                int rows = Math.Max(1, (int)Math.Floor(SD / (d * 1.02)));
                for (int layer = 0; layer < 2; layer++)
                {
                    double ox = layer > 0 ? w * 0.5 : 0, oz = layer > 0 ? d * 0.5 : 0;
                    int lc = layer > 0 ? cols - 1 : cols, lr = layer > 0 ? rows - 1 : rows;
                    for (int r = 0; r < Math.Max(1, lr); r++)
                    {
                        for (int c = 0; c < Math.Max(1, lc); c++)
                        {
                            double x = -SW / 2 + w / 2 + c * (SW - w) / Math.Max(1, cols - 1) + ox * (lc > 0 ? 1 : 0) + rng.Range(-0.008f, 0.008f);
                            double z = SD / 2 - d / 2 - r * (SD - d) / Math.Max(1, rows - 1) - oz * (lr > 0 ? 1 : 0) + rng.Range(-0.008f, 0.008f);
                            double y = layer * h * 0.62;
                            float ex = rng.Range(-0.25f, 0.25f), ey = rng.Range(0, Mathf.PI * 2), ez = rng.Range(-0.25f, 0.25f);
                            var q = WS.EulerXYZ(ex, ey, ez);
                            mats.Add(Matrix4x4.TRS(new Vector3(cols == 1 ? 0 : (float)x, (float)y, rows == 1 ? 0 : (float)z), q, Vector3.one));
                            if (mats.Count >= maxCap) break;
                        }
                        if (mats.Count >= maxCap) break;
                    }
                    if (layer == 0) frontCount = mats.Count;
                    if (mats.Count >= maxCap) break;
                }
            }
            else
            {
                float rotY = 0;
                bool lieDown = false;
                if (layout == "flat" && h > Math.Min(w, d) * 1.3) { lieDown = true; (h, d) = (d, h); }
                if (d > SD && w <= SD) { rotY = Mathf.PI / 2; (w, d) = (d, w); }
                int cols = Math.Max(1, (int)Math.Floor((SW + gap) / (w + gap)));
                int rows = Math.Max(1, (int)Math.Floor((SD + gap) / (d + gap)));
                bool stack = STACKABLE.Contains(p.shape ?? "") || layout == "flat";
                int layers = stack ? Math.Max(1, Math.Min(layout == "flat" ? 4 : 3, (int)Math.Floor(SH / (h + 0.002)))) : 1;
                double totalW = cols * w + (cols - 1) * gap;
                var q = WS.EulerYXZ(lieDown ? -Mathf.PI / 2 : 0, rotY, 0);
                for (int r = 0; r < rows; r++)
                {
                    for (int l = 0; l < layers; l++)
                    {
                        for (int c = 0; c < cols; c++)
                        {
                            double x = -totalW / 2 + w / 2 + c * (w + gap);
                            double z = SD / 2 - d / 2 - r * (d + gap);
                            double y = l * (h + 0.002);
                            var pos = new Vector3((float)x, (float)(lieDown ? y + h / 2 : y), (float)(lieDown ? z + d / 2 : z));
                            mats.Add(Matrix4x4.TRS(pos, q, Vector3.one));
                            if (mats.Count >= maxCap) break;
                        }
                        if (mats.Count >= maxCap) break;
                    }
                    if (r == 0) frontCount = mats.Count;
                    if (mats.Count >= maxCap) break;
                }
            }
            int fc = Math.Max(1, frontCount);
            lay.frontCount = fc;
            lay.capacity = mats.Count;
            lay.nearCount = layout == "upright" ? Math.Min(mats.Count, fc * 2) : mats.Count;
            cache[key] = lay;
            return lay;
        }
    }

    /// <summary>One drawn stock slot: products of one type in a slot frame.</summary>
    public class StockView
    {
        public Transform t;
        public MeshFilter mf;
        public MeshRenderer mr;
        public string pid;
        public int count;
        public StockLayout layout;
        public Mesh hi, lo;
        public int lod = -1;
        public bool noLod, hidden;
    }

    public class StockSystem : MonoBehaviour
    {
        MeshPack hiPack, loPack;
        readonly List<StockView> views = new List<StockView>();
        public float nearDist = 13, farDist = 60;
        float lodTimer;

        public static StockSystem Create(Transform parent)
        {
            var go = new GameObject("Stock");
            go.transform.SetParent(parent, false);
            var s = go.AddComponent<StockSystem>();
            s.hiPack = MeshPack.Load("WebExport/products");
            s.loPack = MeshPack.Load("WebExport/products_low");
            return s;
        }

        /// <summary>One product's mesh (low = the light version, for products carried in baskets and carts).</summary>
        public Mesh ItemMesh(string pid, bool low = false)
        {
            if (pid == null) return null;
            var m = low && loPack != null ? loPack.Get(pid) : null;
            return m != null ? m : hiPack != null ? hiPack.Get(pid) : null;
        }

        /// <summary>A new (empty) view under `parent`, at a frame given in the parent's web-space coordinates.</summary>
        public StockView CreateView(Transform parent, Matrix4x4 localWeb, bool noLod = false)
        {
            var go = new GameObject("stock");
            go.transform.SetParent(parent, false);
            var u = WS.ToUnity(localWeb);
            go.transform.localPosition = u.GetColumn(3);
            go.transform.localRotation = u.rotation;
            var v = new StockView { t = go.transform, mf = go.AddComponent<MeshFilter>(), mr = go.AddComponent<MeshRenderer>(), noLod = noLod };
            v.mr.sharedMaterial = Mats.Product;
            v.mr.shadowCastingMode = ShadowCastingMode.Off;
            v.mr.receiveShadows = false;
            v.mr.enabled = false;
            views.Add(v);
            return v;
        }

        public void RemoveView(StockView v)
        {
            Clear(v);
            views.Remove(v);
            if (v.t != null) Destroy(v.t.gameObject);
        }

        void Clear(StockView v)
        {
            if (v.hi != null) Destroy(v.hi);
            if (v.lo != null) Destroy(v.lo);
            v.hi = v.lo = null;
        }

        /// <summary>Shows `count` items of product `pid` laid out with `layout` (null pid or 0 = empty).</summary>
        public void Set(StockView v, string pid, int count, StockLayout layout)
        {
            if (v.pid == pid && v.count == count && v.layout == layout && (v.hi != null || count == 0 || pid == null)) return;
            Clear(v);
            v.pid = pid;
            v.count = count;
            v.layout = layout;
            v.lod = -1;
            if (pid != null && count > 0 && layout != null)
            {
                v.hi = Build(hiPack.Get(pid), layout, Mathf.Min(count, v.noLod ? layout.capacity : layout.nearCount), "stock_" + pid);
                if (!v.noLod) v.lo = Build(loPack.Get(pid), layout, Mathf.Min(count, layout.frontCount), "stock_lo_" + pid);
            }
            ApplyLod(v, Camera.main != null ? Camera.main.transform.position : Vector3.zero);
        }

        public void SetHidden(StockView v, bool hidden)
        {
            v.hidden = hidden;
            v.lod = -1;
            ApplyLod(v, Camera.main != null ? Camera.main.transform.position : Vector3.zero);
        }

        static Mesh Build(Mesh item, StockLayout layout, int n, string name)
        {
            if (item == null || n <= 0) return null;
            var parts = new CombineInstance[n];
            for (int i = 0; i < n; i++) parts[i] = new CombineInstance { mesh = item, transform = WS.ToUnity(layout.mats[i]) };
            var m = new Mesh { name = name };
            if (item.vertexCount * n > 65535) m.indexFormat = IndexFormat.UInt32;
            m.CombineMeshes(parts, true, true);
            return m;
        }

        void ApplyLod(StockView v, Vector3 cam)
        {
            int lod;
            if (v.hidden || v.hi == null) lod = 3;
            else if (v.noLod) lod = 0;
            else
            {
                float d2 = (v.t.position - cam).sqrMagnitude;
                lod = d2 < nearDist * nearDist ? 0 : d2 < farDist * farDist ? 1 : 2;
            }
            if (lod == v.lod) return;
            v.lod = lod;
            Mesh m = lod == 0 ? v.hi : lod == 1 ? (v.lo ?? v.hi) : null;
            v.mf.sharedMesh = m;
            v.mr.enabled = m != null;
        }

        void Update()
        {
            lodTimer -= Time.deltaTime;
            if (lodTimer > 0) return;
            lodTimer = 0.2f;
            var cam = Camera.main;
            if (cam == null) return;
            var p = cam.transform.position;
            foreach (var v in views) ApplyLod(v, p);
        }
    }
}
