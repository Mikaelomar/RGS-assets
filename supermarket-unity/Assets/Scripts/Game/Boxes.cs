// Physical boxes (port of game/Boxes.ts): product cartons, produce crates, cold boxes, flat-pack furniture,
// trash bags, litter and pallets. Unlike the web version's simple physics these are real rigid bodies:
// they fall, tumble, stack and can be pushed. Labels come from the exported box atlas.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Supermarket
{
    public class BoxRT
    {
        public BoxState s;
        public ProductDef def;
        public Vector3 size; // w (x), h (y), d (z) in meters
        public string style;
        public GameObject go;
        public Rigidbody rb;
        public Collider col;
        public StockView view;
        public bool held;
        public Renderer[] renderers;

        public string Kind => s.kind ?? "box";
        public bool IsProductBox => Kind == "box" && def != null;
        /// <summary>Bottom center in web space.</summary>
        public Vector3 WebPos => WS.FromU(go.transform.position);
        /// <summary>World AABB in web space (like the web version's box: a square footprint around the center).</summary>
        public Bounds WebBounds
        {
            get
            {
                var c = WS.FromU(go.transform.TransformPoint(new Vector3(0, size.y / 2, 0)));
                float r = Mathf.Max(size.x, size.z) / 2;
                return new Bounds(c, new Vector3(r * 2, size.y, r * 2));
            }
        }
    }

    public class BoxSystem : MonoBehaviour
    {
        public const int HELD_LAYER = 31;
        public readonly Dictionary<int, BoxRT> items = new Dictionary<int, BoxRT>();
        GameRoot g;
        StockSystem stock;
        static readonly Dictionary<string, Mesh> meshes = new Dictionary<string, Mesh>();
        Material matCard, matCrate, matCold, matPlain;
        int atlasCols = 16, atlasTile = 128, atlasSize = 2048;

        public static BoxSystem Create(GameRoot g)
        {
            var go = new GameObject("Boxes");
            go.transform.SetParent(g.transform, false);
            var b = go.AddComponent<BoxSystem>();
            b.g = g;
            b.stock = g.stock;
            b.matCard = Mats.Lit("box_card", Color.white, "box_atlas", null, 0.12f);
            b.matCrate = Mats.Lit("box_crate", Color.white, "box_atlas", null, 0.2f);
            b.matCold = Mats.Lit("box_cold", Color.white, "box_atlas", null, 0.35f);
            b.matPlain = Mats.Lit("box_plain", Color.white, null, null, 0.4f);
            var a = Data.atlas;
            if (a != null)
            {
                b.atlasCols = a["cols"].I(16);
                b.atlasTile = a["tile"].I(128);
                b.atlasSize = a["size"].I(2048);
            }
            return b;
        }

        // ------------------------------------------------------------------ shapes
        public static bool IsLooseProduce(ProductDef p) => p.category == "produce" && p.shape != "potatoBag" && p.shape != "berries";

        public static Vector3 BoxSizeFor(ProductDef p)
        {
            if (p.category == "produce") return new Vector3(0.5f, 0.26f, 0.36f);
            float vol = p.w * p.h * p.d * p.perBox;
            if (vol < 0.006f) return new Vector3(0.34f, 0.2f, 0.26f);
            if (vol < 0.016f) return new Vector3(0.42f, 0.26f, 0.32f);
            if (vol < 0.035f) return new Vector3(0.5f, 0.32f, 0.38f);
            return new Vector3(0.6f, 0.4f, 0.44f);
        }

        public static string BoxStyleFor(ProductDef p)
        {
            if (p.category == "produce" && IsLooseProduce(p)) return "crate";
            if (p.category == "frozen" || p.category == "meat" || p.category == "fish") return "cold";
            return "cardboard";
        }

        public static void Dims(BoxState s, out Vector3 size, out string style)
        {
            switch (s.kind ?? "box")
            {
                case "trash": size = new Vector3(0.55f, 0.75f, 0.55f); style = "trash"; return;
                case "litter": size = new Vector3(0.14f, 0.08f, 0.14f); style = "litter"; return;
                case "furniture": size = new Vector3(1.1f, 0.32f, 0.8f); style = "furniture"; return;
                case "pallet": size = new Vector3(1.2f, 0.15f, 1.0f); style = "pallet"; return;
            }
            if (!Data.productMap.TryGetValue(s.pid ?? "", out var p)) { size = new Vector3(0.42f, 0.26f, 0.32f); style = "cardboard"; return; }
            size = BoxSizeFor(p);
            style = BoxStyleFor(p);
        }

        /// <summary>Atlas rect (u0, v0, u1, v1) of a box label tile, like Atlas.rect(tile, 2) in the web version.</summary>
        Vector4 TileRect(int tile)
        {
            int x = (tile % atlasCols) * atlasTile, y = (tile / atlasCols) * atlasTile;
            float S = atlasSize;
            const float pad = 2;
            return new Vector4((x + pad) / S, 1 - (y + atlasTile - pad) / S, (x + atlasTile - pad) / S, 1 - (y + pad) / S);
        }

        int TileFor(BoxState s)
        {
            if ((s.kind ?? "box") != "box" || Data.atlas == null) return -1;
            var art = Data.atlas["art"][s.pid ?? ""];
            return art.Has("boxTile") ? art["boxTile"].I() : -1;
        }

        static Vector2 Map(Vector4 r, float u, float v) => new Vector2(r.x + u * (r.z - r.x), r.y + v * (r.w - r.y));

        /// <summary>A box with per-face UV rectangles inside a tile (faces: +z, -z, +x, -x, +y, -y).</summary>
        static void TexBox(MeshBuild b, float w, float h, float d, Color c, float x, float y, float z, Vector4 tile, Vector4[] faces)
        {
            float hw = w / 2, hh = h / 2, hd = d / 2;
            var o = new Vector3(x, y, z);
            Vector3 P(float a, float bb, float e) => o + new Vector3(a, bb, e);
            void F(int i, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 n)
            {
                var f = faces[i];
                Vector4 r = new Vector4(tile.x + f.x * (tile.z - tile.x), tile.y + f.y * (tile.w - tile.y), tile.x + f.z * (tile.z - tile.x), tile.y + f.w * (tile.w - tile.y));
                b.Quad(p0, p1, p2, p3, n, Map(r, 0, 0), Map(r, 1, 0), Map(r, 1, 1), Map(r, 0, 1), c);
            }
            F(0, P(-hw, -hh, hd), P(hw, -hh, hd), P(hw, hh, hd), P(-hw, hh, hd), Vector3.forward);
            F(1, P(hw, -hh, -hd), P(-hw, -hh, -hd), P(-hw, hh, -hd), P(hw, hh, -hd), Vector3.back);
            F(2, P(hw, -hh, hd), P(hw, -hh, -hd), P(hw, hh, -hd), P(hw, hh, hd), Vector3.right);
            F(3, P(-hw, -hh, -hd), P(-hw, -hh, hd), P(-hw, hh, hd), P(-hw, hh, -hd), Vector3.left);
            F(4, P(-hw, hh, hd), P(hw, hh, hd), P(hw, hh, -hd), P(-hw, hh, -hd), Vector3.up);
            F(5, P(-hw, -hh, -hd), P(hw, -hh, -hd), P(hw, -hh, hd), P(-hw, -hh, hd), Vector3.down);
        }

        /// <summary>Ellipsoid (for trash bags and paper litter).</summary>
        static void Blob(MeshBuild b, float r, Color c, float x, float y, float z, float sx, float sy, float sz, int ws = 10, int hs = 8)
        {
            var o = new Vector3(x, y, z);
            Vector3 P(int i, int j)
            {
                float th = Mathf.PI * j / hs, ph = 2 * Mathf.PI * i / ws;
                return new Vector3(Mathf.Sin(th) * Mathf.Cos(ph) * r * sx, Mathf.Cos(th) * r * sy, Mathf.Sin(th) * Mathf.Sin(ph) * r * sz);
            }
            for (int j = 0; j < hs; j++)
                for (int i = 0; i < ws; i++)
                {
                    Vector3 a = P(i, j), bb = P(i + 1, j), cc = P(i + 1, j + 1), d = P(i, j + 1);
                    var n = (a + bb + cc + d).normalized;
                    b.Quad(o + a, o + d, o + cc, o + bb, n, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, c);
                }
        }

        Mesh MeshFor(string style, Vector3 size, int tile)
        {
            string key = $"{style}|{size.x:F2}x{size.y:F2}x{size.z:F2}|{tile}";
            if (meshes.TryGetValue(key, out var m) && m != null) return m;
            var b = new MeshBuild();
            float w = size.x, h = size.y, d = size.z;
            var t = tile >= 0 ? TileRect(tile) : new Vector4(0, 0, 0.001f, 0.001f);
            var full = new Vector4(0, 0, 1, 1);
            var corner = new Vector4(0.02f, 0.96f, 0.05f, 0.99f);
            if (style == "crate")
            {
                const float wall = 0.025f;
                var white = Color.white;
                TexBox(b, w, 0.025f, d, white, 0, 0.0125f, 0, t, new[] { corner, corner, corner, corner, corner, corner });
                TexBox(b, w, h, wall, white, 0, h / 2, d / 2 - wall / 2, t, new[] { full, corner, corner, corner, corner, corner });
                TexBox(b, w, h, wall, white, 0, h / 2, -d / 2 + wall / 2, t, new[] { corner, full, corner, corner, corner, corner });
                TexBox(b, wall, h, d - wall * 2, white, w / 2 - wall / 2, h / 2, 0, t, new[] { corner, corner, corner, corner, corner, corner });
                TexBox(b, wall, h, d - wall * 2, white, -w / 2 + wall / 2, h / 2, 0, t, new[] { corner, corner, corner, corner, corner, corner });
                // hand holes
                var hole = Data.HexLinear("#3b2a18");
                b.Box(0.035f, 0.035f, 0.12f, hole, w / 2 + 0.001f, h * 0.75f, 0);
                b.Box(0.035f, 0.035f, 0.12f, hole, -w / 2 - 0.001f, h * 0.75f, 0);
            }
            else if (style == "trash")
            {
                var bag = Data.HexLinear("#1f2a24");
                Blob(b, 0.32f, bag, 0, 0.3f, 0, 1, 0.95f, 1);
                b.Box(0.1f, 0.16f, 0.1f, bag, 0, 0.66f, 0);
                b.Box(0.2f, 0.03f, 0.03f, bag, 0, 0.74f, 0);
            }
            else if (style == "pallet")
            {
                var top = Data.HexLinear("#c9a06a");
                for (int i = 0; i < 5; i++) b.BoxB(w, 0.025f, 0.14f, top, 0, h - 0.025f, -d / 2 + 0.07f + i * ((d - 0.14f) / 4));
                var blk = Data.HexLinear("#a77d48");
                foreach (var sx in new[] { -w / 2 + 0.05f, 0, w / 2 - 0.05f }) b.BoxB(0.1f, h - 0.045f, d, blk, sx, 0.02f, 0);
                var bot = Data.HexLinear("#b48b56");
                for (int i = 0; i < 3; i++) b.BoxB(w, 0.02f, 0.1f, bot, 0, 0, -d / 2 + 0.05f + i * ((d - 0.1f) / 2));
            }
            else if (style == "litter")
            {
                Blob(b, 0.05f, Data.HexLinear("#f2f2ee"), 0, 0.04f, 0, 1.3f, 0.7f, 1, 6, 4);
                Blob(b, 0.035f, Data.HexLinear("#e8e3d8"), 0.04f, 0.03f, 0.02f, 1, 1, 1, 5, 4);
            }
            else
            {
                bool label = tile >= 0;
                var cardboard = Data.HexLinear(style == "cold" ? "#dfe9f2" : "#c49a64");
                if (label) TexBox(b, w, h, d, Color.white, 0, h / 2, 0, t, new[] { full, full, full, full, corner, corner });
                else b.Box(w, h, d, cardboard, 0, h / 2, 0);
                if (style == "cardboard" || style == "furniture")
                {
                    // packing tape over the top and down the front
                    var tape = Data.HexLinear("#e3d1a8");
                    b.Box(w * 0.08f, 0.004f, d + 0.002f, tape, 0, h + 0.001f, 0);
                    b.Box(w * 0.08f, h * 0.35f, 0.004f, tape, 0, h - h * 0.175f, d / 2 + 0.002f);
                    b.Box(w * 0.08f, h * 0.35f, 0.004f, tape, 0, h - h * 0.175f, -d / 2 - 0.002f);
                }
            }
            m = b.ToMesh("box_" + key);
            meshes[key] = m;
            return m;
        }

        Material MatFor(string style, int tile)
        {
            if (style == "trash" || style == "litter" || style == "pallet") return matPlain;
            if (tile < 0) return matPlain;
            return style == "crate" ? matCrate : style == "cold" ? matCold : matCard;
        }

        static float MassFor(string style, BoxState s, ProductDef p)
        {
            switch (style)
            {
                case "trash": return 4;
                case "litter": return 0.1f;
                case "furniture": return 18;
                case "pallet": return 22;
                case "crate": return 3 + s.count * 0.25f;
                default: return 1.5f + s.count * Mathf.Clamp((p != null ? p.w * p.h * p.d : 0.001f) * 900, 0.05f, 1.2f);
            }
        }

        // ------------------------------------------------------------------ add / remove
        public BoxRT Add(BoxState s, Vector3? velWeb = null)
        {
            Dims(s, out var size, out var style);
            Data.productMap.TryGetValue(s.pid ?? "", out var def);
            if ((s.kind ?? "box") != "box") def = null;
            var rt = new BoxRT { s = s, def = def, size = size, style = style };
            var go = new GameObject("box_" + s.uid);
            go.transform.SetParent(transform, false);
            rt.go = go;
            int tile = TileFor(s);
            var vis = new GameObject("mesh");
            vis.transform.SetParent(go.transform, false);
            vis.AddComponent<MeshFilter>().sharedMesh = MeshFor(style, size, tile);
            var mr = vis.AddComponent<MeshRenderer>();
            mr.sharedMaterial = MatFor(style, tile);
            mr.shadowCastingMode = style == "litter" ? ShadowCastingMode.Off : ShadowCastingMode.On;
            if (style == "furniture" && Data.furnMap.TryGetValue(s.furn ?? "", out var fdef)) AddFurnitureLabel(go.transform, size, fdef);
            if (style == "trash" || style == "litter")
            {
                var sc = go.AddComponent<SphereCollider>();
                sc.radius = style == "trash" ? 0.3f : 0.05f;
                sc.center = new Vector3(0, style == "trash" ? 0.31f : 0.04f, 0);
                rt.col = sc;
            }
            else
            {
                var bc = go.AddComponent<BoxCollider>();
                bc.size = size;
                bc.center = new Vector3(0, size.y / 2, 0);
                rt.col = bc;
            }
            Phys.SetFriction(rt.col, 0.55f, 0.7f, 0.04f);
            rt.rb = go.AddComponent<Rigidbody>();
            rt.rb.mass = MassFor(style, s, def);
            Phys.SetDamping(rt.rb, 0.05f, 0.4f);
            rt.rb.interpolation = RigidbodyInterpolation.Interpolate;
            rt.rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            if (style == "crate" && def != null) rt.view = stock.CreateView(go.transform, Matrix4x4.Translate(new Vector3(0, 0.025f, 0)));
            go.transform.position = WS.U(s.x, Mathf.Max(s.y, 0), s.z);
            go.transform.rotation = WS.Yaw(s.ry);
            rt.renderers = go.GetComponentsInChildren<Renderer>();
            items[s.uid] = rt;
            RefreshContents(rt);
            if (s.OnRack) rt.rb.isKinematic = true;
            else if (velWeb.HasValue) Launch(rt, velWeb.Value);
            else if (s.y > Data.layout.FLOOR_Y + 0.05f) rt.rb.WakeUp(); // saved on a stack or mid-air: let it settle
            else rt.rb.Sleep();
            return rt;
        }

        void AddFurnitureLabel(Transform parent, Vector3 size, FurnDef def)
        {
            var font = Mats.GetFont("LilitaOne");
            if (font == null) return;
            for (int side = -1; side <= 1; side += 2)
            {
                var go = new GameObject("label");
                go.transform.SetParent(parent, false);
                var tm = go.AddComponent<TextMesh>();
                tm.font = font;
                tm.text = def.name.ToUpperInvariant() + "\n<size=40><color=#d32f2f>ASSEMBLE ME</color></size>";
                tm.richText = true;
                tm.fontSize = 64;
                tm.characterSize = 0.012f;
                tm.anchor = TextAnchor.MiddleCenter;
                tm.alignment = TextAlignment.Center;
                tm.color = UiKit.Hex("#212121");
                go.GetComponent<MeshRenderer>().sharedMaterial = Mats.Text(font);
                // on the long sides, facing out (TextMesh reads along its -Z axis)
                go.transform.localPosition = new Vector3(0, size.y / 2, side * (size.z / 2 + 0.003f));
                go.transform.localRotation = Quaternion.Euler(0, side < 0 ? 0 : 180, 0);
            }
        }

        public void Remove(int uid)
        {
            if (!items.TryGetValue(uid, out var rt)) return;
            if (rt.view != null) stock.RemoveView(rt.view);
            Destroy(rt.go);
            items.Remove(uid);
        }

        /// <summary>Crate contents and box mass after the count changed.</summary>
        public void RefreshContents(BoxRT rt)
        {
            if (rt.rb != null) rt.rb.mass = MassFor(rt.style, rt.s, rt.def);
            if (rt.view == null || rt.def == null) return;
            var lay = StockLayout.Compute(rt.size.x - 0.06f, rt.size.z - 0.06f, rt.size.y, "pile", rt.def, 24, "crate");
            int shown = Mathf.RoundToInt(rt.s.count / (float)Mathf.Max(1, rt.def.perBox) * lay.capacity);
            stock.Set(rt.view, rt.def.id, rt.s.count > 0 ? Mathf.Max(1, shown) : 0, lay);
        }

        /// <summary>Swaps the product of an empty box (when taking items back from a shelf).</summary>
        public BoxRT Retarget(BoxRT rt, string pid)
        {
            bool held = rt.held;
            var parent = rt.go.transform.parent;
            var lp = rt.go.transform.localPosition;
            var lr = rt.go.transform.localRotation;
            var s = rt.s;
            Remove(s.uid);
            s.pid = pid;
            var n = Add(s);
            if (held)
            {
                Hold(n, parent);
                n.go.transform.localPosition = lp;
                n.go.transform.localRotation = lr;
            }
            return n;
        }

        // ------------------------------------------------------------------ holding / dropping
        static void SetLayer(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform c in go.transform) SetLayer(c.gameObject, layer);
        }

        /// <summary>Attaches the box to the player's view (drawn by the overlay camera so it never sinks into walls).</summary>
        /// <summary>An employee carries the box (seen by the world camera, casts shadows).</summary>
        public void HoldNpc(BoxRT rt, Transform holder)
        {
            Hold(rt, holder);
            SetLayer(rt.go, 0);
            foreach (var r in rt.renderers) if (r != null) r.shadowCastingMode = ShadowCastingMode.On;
        }

        public void Hold(BoxRT rt, Transform holder)
        {
            rt.held = true;
            rt.s.rackF = 0;
            rt.s.rackSpot = 0;
            rt.rb.isKinematic = true;
            rt.rb.interpolation = RigidbodyInterpolation.None;
            rt.col.enabled = false;
            rt.go.transform.SetParent(holder, false);
            rt.go.transform.localPosition = Vector3.zero;
            rt.go.transform.localRotation = Quaternion.identity;
            SetLayer(rt.go, HELD_LAYER);
            foreach (var r in rt.renderers) if (r != null) r.shadowCastingMode = ShadowCastingMode.Off;
            WakeAround(rt);
        }

        void Unhold(BoxRT rt)
        {
            rt.held = false;
            rt.go.transform.SetParent(transform, true);
            SetLayer(rt.go, 0);
            foreach (var r in rt.renderers) if (r != null && rt.style != "litter") r.shadowCastingMode = ShadowCastingMode.On;
            rt.col.enabled = true;
            rt.rb.interpolation = RigidbodyInterpolation.Interpolate;
        }

        /// <summary>Drops the box at a web-space position with a web-space velocity.</summary>
        public void Release(BoxRT rt, Vector3 posWeb, Vector3 velWeb, float ry)
        {
            Unhold(rt);
            rt.go.transform.SetPositionAndRotation(WS.U(posWeb), WS.Yaw(ry));
            rt.rb.isKinematic = false;
            Launch(rt, velWeb);
        }

        void Launch(BoxRT rt, Vector3 velWeb)
        {
            rt.rb.isKinematic = false;
            Phys.SetVelocity(rt.rb, WS.U(velWeb));
            rt.rb.angularVelocity = new Vector3(0, Random.Range(-1f, 1f), 0);
            rt.rb.WakeUp();
        }

        /// <summary>Puts the box exactly at a spot (racks): it stays there without physics.</summary>
        public void PlaceAt(BoxRT rt, Vector3 posWeb, float ry, bool kinematic)
        {
            if (rt.held) Unhold(rt);
            rt.rb.isKinematic = kinematic;
            rt.go.transform.SetPositionAndRotation(WS.U(posWeb), WS.Yaw(ry));
            if (!kinematic) rt.rb.WakeUp();
        }

        /// <summary>Boxes resting on or touching the given one start falling when it is taken away.</summary>
        void WakeAround(BoxRT rt)
        {
            var p = rt.go.transform.position;
            foreach (var o in items.Values)
            {
                if (o == rt || o.held || o.rb.isKinematic) continue;
                if ((o.go.transform.position - p).sqrMagnitude < 2.5f) o.rb.WakeUp();
            }
        }

        // ------------------------------------------------------------------ queries
        /// <summary>Copies the live transforms into the saved states (before saving).</summary>
        public void SyncStates()
        {
            foreach (var rt in items.Values)
            {
                if (rt.held) continue;
                var w = rt.WebPos;
                rt.s.x = w.x;
                rt.s.y = Mathf.Max(0, w.y);
                rt.s.z = w.z;
                rt.s.ry = WS.WebYaw(rt.go.transform.eulerAngles.y);
            }
        }

        public List<BoxRT> ByPid(string pid)
        {
            var o = new List<BoxRT>();
            foreach (var b in items.Values) if (b.def != null && b.def.id == pid && b.Kind == "box") o.Add(b);
            return o;
        }

        public int CountInBoxes(string pid)
        {
            int n = 0;
            foreach (var b in items.Values) if (b.def != null && b.def.id == pid && b.Kind == "box") n += b.s.count;
            return n;
        }

        /// <summary>Boxes that fell out of the world come back to the delivery spot.</summary>
        void FixedUpdate()
        {
            foreach (var rt in items.Values)
            {
                if (rt.held || rt.rb.isKinematic) continue;
                if (rt.go.transform.position.y < -3)
                {
                    var d = Data.layout.deliverySpot;
                    rt.go.transform.position = WS.U(d.x, 1.2f, d.y);
                    Phys.SetVelocity(rt.rb, Vector3.zero);
                }
            }
        }
    }
}
