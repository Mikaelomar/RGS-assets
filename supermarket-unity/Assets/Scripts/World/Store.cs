// The store building, generated from the game state like the web version's Building.ts:
// sales floor per plot, back-of-house rooms, ceilings and roofs, walls with door openings and painted bands,
// the glass storefront with the entrance, columns, doors (sliding, hinged, roll-up) and the store sign, the
// fence around the lot the store can still grow into, and the signs: door labels, locked rooms (tap to unlock)
// and the next expansion (tap to expand).
// All geometry is described in WEB coordinates and converted by MeshBuild / WS.
using System.Collections.Generic;
using UnityEngine;

namespace Supermarket
{
    public class Store : MonoBehaviour
    {
        class FaceStyle { public string mat; public string wall, band, @base; }

        class DoorPanel { public Transform t; public string mode; public int dir; public Vector3 baseWeb; public float travel; public bool alongX; }

        class DoorRT
        {
            public DoorDef def;
            public Transform root;
            public readonly List<DoorPanel> panels = new List<DoorPanel>();
            public float open;
            public bool locked;
            public BoxCollider blocker;
            public Vector3 centerWeb;
            /// <summary>Customers may open it too (the entrances and the customer restroom).</summary>
            public bool forPublic;
        }

        readonly HashSet<string> plots = new HashSet<string>();
        readonly HashSet<string> rooms = new HashSet<string>();
        readonly List<DoorRT> doors = new List<DoorRT>();
        Transform geo, colliders;
        LayoutDef L;

        /// <summary>Everybody (web x/z) who opens every door: the player, the staff, the pallet jack and the forklift.
        /// The game fills this every frame.</summary>
        public readonly List<Vector2> doorAgents = new List<Vector2>();
        /// <summary>Customers (web x/z): they open only the doors meant for them (the entrances, the customer restroom).</summary>
        public readonly List<Vector2> publicDoorAgents = new List<Vector2>();

        /// <summary>A sign the player can tap (box in web space): the next expansion on a wall of the sales floor
        /// ("expansion", index) or the door of a locked room ("room", room id).</summary>
        public class WallSign { public Bounds box; public string kind; public int index; public string room; }
        public readonly List<WallSign> signs = new List<WallSign>();
        /// <summary>Where the OPEN / CLOSED sign hangs (web space).</summary>
        public Vector3 openSignWeb;
        GameObject openSignOn, openSignOff;
        bool? signShown;

        public bool IsPlot(int c, int r) => plots.Contains(c + "," + r);
        public bool HasRoom(string id) => rooms.Contains(id);

        GameObject billboardAd;
        string billboardKey;

        /// <summary>The street billboard across the road shows the store's own ad while a billboard campaign
        /// runs (otherwise the cola ad of the city model shows).</summary>
        public void SetBillboard(string storeName, string hours)
        {
            string key = storeName != null ? storeName + "|" + hours : null;
            if (key == billboardKey) return;
            billboardKey = key;
            if (billboardAd != null) Destroy(billboardAd);
            billboardAd = null;
            if (storeName == null) return;
            var root = new GameObject("BillboardAd");
            root.transform.SetParent(transform, false);
            billboardAd = root;
            // the web billboard panel is 6 x 3 m at (17, 6.1, 19.3) and faces the store (-z)
            var t = new GameObject("ad").transform;
            t.SetParent(root.transform, false);
            t.localPosition = WS.U(17, 6.1f, 19.25f);
            t.localRotation = Quaternion.LookRotation(-WS.U(Vector3.back), Vector3.up);
            var mb = new MeshBuild();
            mb.Box(6.04f, 3.04f, 0.03f, Data.HexLinear("#ff8f00"), 0, 0, 0);
            mb.Box(5.86f, 2.86f, 0.04f, Data.HexLinear("#d84a25"), 0, 0, 0);
            for (int i = 0; i < 6; i++) mb.Box(0.32f, 2.86f, 0.05f, Data.HexLinear("#e0623a"), -2.6f + i * 1.05f, 0, 0);
            mb.Box(2.9f, 0.56f, 0.012f, Data.HexLinear("#ffd23f"), 0, -0.82f, 0.031f);
            mb.Spawn(t, "plate", Mats.Paint, false, true);
            var font = Mats.GetFont("LilitaOne");
            var body = Mats.GetFont("Nunito-ExtraBold") ?? font;
            SignText(t, storeName.ToUpperInvariant(), font, "#ffffff", 0.78f, 5.3f, new Vector3(0, 0.72f, -0.035f));
            SignText(t, "Fresh deals every day!", body, "#ffffff", 0.34f, 5.2f, new Vector3(0, -0.02f, -0.035f));
            SignText(t, "OPEN " + hours, font, "#7a1e12", 0.32f, 2.6f, new Vector3(0, -0.82f, -0.045f));
        }

        /// <summary>The ceiling lights go dim during a power outage.</summary>
        public void SetPower(bool on) => Mats.Glow.SetColor("_Color", on ? Color.white : new Color(0.2f, 0.2f, 0.2f));

        public static Vector4 PlotRect(int c, int r, float plot) => new Vector4(c * plot, -(r + 1) * plot, (c + 1) * plot, -r * plot);

        /// <summary>Which area a web-space point belongs to: "sales", a room id or "outside".</summary>
        public string AreaAt(float x, float z)
        {
            if (x >= 0 && x <= L.COLS * L.PLOT && z <= 0 && z >= -L.ROWS * L.PLOT)
            {
                int c = Mathf.FloorToInt(x / L.PLOT), r = Mathf.FloorToInt(-z / L.PLOT);
                return IsPlot(Mathf.Min(c, L.COLS - 1), Mathf.Min(r, L.ROWS - 1)) ? "sales" : "outside";
            }
            foreach (var room in L.rooms)
                if (x >= room.x0 && x <= room.x1 && z >= room.z0 && z <= room.z1) return room.id;
            return "outside";
        }

        public bool IsIndoors(float x, float z) => AreaAt(x, z) != "outside";

        /// <summary>True for the walls, pillars and glass fronts of the building (they hide what is behind them).</summary>
        public bool IsWall(Collider c) => c != null && colliders != null && c.transform.IsChildOf(colliders);

        /// <summary>True when the collider is the blocker of a door (passable for people unless the door is locked).</summary>
        public bool IsDoorBlocker(Collider c, out bool locked)
        {
            foreach (var d in doors)
                if (d.blocker != null && d.blocker == c) { locked = d.locked; return true; }
            locked = false;
            return false;
        }

        public Vector4 SalesBounds()
        {
            float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
            foreach (var k in plots)
            {
                var p = k.Split(',');
                var r = PlotRect(int.Parse(p[0]), int.Parse(p[1]), L.PLOT);
                x0 = Mathf.Min(x0, r.x); z0 = Mathf.Min(z0, r.y); x1 = Mathf.Max(x1, r.z); z1 = Mathf.Max(z1, r.w);
            }
            return new Vector4(x0, z0, x1, z1);
        }

        FaceStyle StyleAt(float px, float pz)
        {
            string a = AreaAt(px, pz);
            if (a == "sales") return new FaceStyle { mat = "paint", wall = "#e9e4d8", band = "#d23b2c", @base = "#4f5a62" };
            if (a != "outside")
            {
                var room = L.Room(a);
                return new FaceStyle { mat = "paint", wall = room.wall, band = room.band, @base = "#59646c" };
            }
            return new FaceStyle { mat = px < 0 ? "brick" : "plaster" };
        }

        // ------------------------------------------------------------------ build
        MeshBuild paint, brick, plaster, roof, ceiling, frame, glass, glow;
        Dictionary<string, MeshBuild> floors;

        public void Rebuild(GameState state)
        {
            L = Data.layout;
            plots.Clear();
            rooms.Clear();
            foreach (var p in state.plots) plots.Add(p);
            foreach (var r in state.rooms) rooms.Add(r);
            if (rooms.Contains("office")) rooms.Add("corridor");
            // deactivate first: Destroy happens at the end of the frame, and the walkable grid (rebuilt from the
            // active colliders) or the player must not bump into the old walls until then
            if (geo != null) { geo.gameObject.SetActive(false); Destroy(geo.gameObject); }
            if (colliders != null) { colliders.gameObject.SetActive(false); Destroy(colliders.gameObject); }
            doors.Clear();
            signs.Clear();
            geo = new GameObject("Geometry").transform;
            geo.SetParent(transform, false);
            colliders = new GameObject("Colliders").transform;
            colliders.SetParent(transform, false);

            paint = new MeshBuild(2, 2); brick = new MeshBuild(4, 4); plaster = new MeshBuild(3, 3); roof = new MeshBuild(6, 6);
            ceiling = new MeshBuild(1.2f, 1.2f);
            floors = new Dictionary<string, MeshBuild>
            {
                ["sales"] = new MeshBuild(2.4f, 2.4f), ["concrete"] = new MeshBuild(4, 4), ["vinyl"] = new MeshBuild(2.4f, 2.4f),
                ["wood"] = new MeshBuild(3, 3), ["smalltile"] = new MeshBuild(1.2f, 1.2f),
            };
            frame = new MeshBuild(); glass = new MeshBuild(); glow = new MeshBuild();
            Color panelLight = Data.HexLinear("#fffdf4");

            // floors, ceilings, roofs, lights
            foreach (var k in plots)
            {
                var p = k.Split(',');
                var r = PlotRect(int.Parse(p[0]), int.Parse(p[1]), L.PLOT);
                floors["sales"].Floor(r.x, r.y, r.z, r.w, L.FLOOR_Y);
                FloorCollider(r.x, r.y, r.z, r.w);
                ceiling.Ceiling(r.x, r.y, r.z, r.w, L.SALES_H);
                roof.Floor(r.x, r.y, r.z, r.w, L.BLD_H - 0.45f);
                for (int i = 0; i < 3; i++) glow.Box(6.2f, 0.04f, 0.22f, panelLight, (r.x + r.z) / 2, L.SALES_H - 0.03f, r.y + 1.33f + i * 2.67f);
            }
            foreach (var room in L.rooms)
            {
                if (!floors.TryGetValue(room.floor, out var fb)) fb = floors["concrete"];
                fb.Floor(room.x0, room.z0, room.x1, room.z1, L.FLOOR_Y);
                FloorCollider(room.x0, room.z0, room.x1, room.z1);
                ceiling.Ceiling(room.x0, room.z0, room.x1, room.z1, room.height);
                if (rooms.Contains(room.id))
                {
                    int nx = Mathf.Max(1, Mathf.RoundToInt((room.x1 - room.x0) / 4));
                    int nz = Mathf.Max(1, Mathf.RoundToInt((room.z1 - room.z0) / 4));
                    for (int i = 0; i < nx; i++)
                        for (int j = 0; j < nz; j++)
                            glow.Box(1.2f, 0.03f, 0.3f, panelLight, room.x0 + (room.x1 - room.x0) / nx * (i + 0.5f), room.height - 0.02f, room.z0 + (room.z1 - room.z0) / nz * (j + 0.5f));
                }
            }
            roof.Floor(-16, -32, 0, 0, L.BLD_H - 0.45f);

            // walls
            var xs = new SortedSet<float> { -16, -8, -7, -4, 0 };
            var zs = new SortedSet<float> { 0, -12, -18, -22, -26, -27, -32 };
            for (int c = 0; c <= L.COLS; c++) xs.Add(c * L.PLOT);
            for (int r = 0; r <= L.ROWS; r++) zs.Add(-r * L.PLOT);
            var breakX = new List<float>(xs);
            var breakZ = new List<float>(zs);
            var activeDoors = L.doors.FindAll(DoorExists);

            foreach (var w in L.bohWalls) Wall(w.a, w.b, w.h, activeDoors, w.a.y == w.b.y ? breakX : breakZ);
            foreach (var k in plots)
            {
                var p = k.Split(',');
                int c = int.Parse(p[0]), r = int.Parse(p[1]);
                var rc = PlotRect(c, r, L.PLOT);
                float x0 = rc.x, z0 = rc.y, x1 = rc.z, z1 = rc.w;
                if (r == 0) Storefront(x0, x1, activeDoors);
                else if (!IsPlot(c, r - 1)) Wall(new Vector2(x0, z1), new Vector2(x1, z1), L.BLD_H, activeDoors, breakX);
                if (r == L.ROWS - 1 || !IsPlot(c, r + 1)) Wall(new Vector2(x0, z0), new Vector2(x1, z0), L.BLD_H, activeDoors, breakX);
                if (c > 0 && !IsPlot(c - 1, r)) Wall(new Vector2(x0, z0), new Vector2(x0, z1), L.BLD_H, activeDoors, breakZ);
                if (c == L.COLS - 1 || !IsPlot(c + 1, r)) Wall(new Vector2(x1, z0), new Vector2(x1, z1), L.BLD_H, activeDoors, breakZ);
            }

            // interior columns where four plots meet
            for (int c = 1; c < L.COLS; c++)
                for (int r = 1; r < L.ROWS; r++)
                    if (IsPlot(c - 1, r - 1) && IsPlot(c, r - 1) && IsPlot(c - 1, r) && IsPlot(c, r))
                    {
                        float x = c * L.PLOT, z = -r * L.PLOT;
                        ColumnBox(x - 0.25f, z - 0.25f, x + 0.25f, z + 0.25f, L.SALES_H);
                        AddCollider(x - 0.25f, z - 0.25f, x + 0.25f, z + 0.25f, 0, L.SALES_H);
                    }

            // the fence around the empty lot
            var fence = new MeshBuild();
            BuildFences(fence);

            // meshes
            foreach (var kv in floors) kv.Value.Spawn(geo, "floor_" + kv.Key, Mats.ForFloor(kv.Key), false, true);
            ceiling.Spawn(geo, "ceiling", Mats.Ceiling, false, true);
            roof.Spawn(geo, "roof", Mats.Roof, true, true);
            paint.Spawn(geo, "walls_paint", Mats.Paint);
            brick.Spawn(geo, "walls_brick", Mats.Brick);
            plaster.Spawn(geo, "walls_plaster", Mats.Plaster);
            frame.Spawn(geo, "frames", Mats.Frame);
            glass.Spawn(geo, "glass", Mats.WindowGlass, false, false);
            glow.Spawn(geo, "lights", Mats.Glow, false, false);
            fence.Spawn(geo, "fence", Mats.Fence);

            foreach (var d in L.doors) MakeDoor(d);
            BuildSign(state);
            BuildOpenSign(state);
            ExpansionSigns(state);
            if (Season.Current() == "christmas") BuildXmasDecor();
        }

        /// <summary>Christmas: string lights along the storefront and wreaths on the entrance doors (web buildXmasDecor).</summary>
        void BuildXmasDecor()
        {
            var bulbs = new MeshBuild();
            var wire = new MeshBuild();
            string[] cols = { "#ff3b30", "#ffcc00", "#34c759", "#0a84ff", "#ff9f0a", "#bf5af2" };
            var bulbCols = new Color[cols.Length];
            for (int i = 0; i < cols.Length; i++) bulbCols[i] = Data.HexLinear(cols[i]);
            var wireCol = Data.HexLinear("#1b3d23");
            int k = 0;
            float z = L.WALL_T / 2 + 0.07f;
            void Garland(float x0, float x1, float yTop, float sag, float span)
            {
                int n = Mathf.Max(1, Mathf.RoundToInt((x1 - x0) / span));
                float seg = (x1 - x0) / n;
                Vector2? prev = null;
                for (int i = 0; i < n; i++)
                    for (int j = 0; j <= 6; j++)
                    {
                        float t = j / 6f;
                        float x = x0 + seg * (i + t);
                        float y = yTop - sag * (1 - (2 * t - 1) * (2 * t - 1));
                        if (prev.HasValue)
                        {
                            var a = prev.Value;
                            var d = new Vector3(x - a.x, y - a.y, 0);
                            if (d.sqrMagnitude > 1e-6f) wire.Cyl(0.006f, d.magnitude, wireCol, new Vector3((x + a.x) / 2, (y + a.y) / 2, z), d, 4);
                        }
                        prev = new Vector2(x, y);
                        if (j < 6) bulbs.Sphere(0.062f, bulbCols[k++ % bulbCols.Length], x, y - 0.06f, z + 0.02f, 6, 4);
                    }
            }
            for (int c = 0; c < L.COLS; c++)
            {
                if (!IsPlot(c, 0)) continue;
                Garland(c * L.PLOT + 0.05f, (c + 1) * L.PLOT - 0.05f, L.BLD_H - 0.08f, 0.22f, 2);
                Garland(c * L.PLOT + 0.35f, (c + 1) * L.PLOT - 0.35f, 3.98f, 0.18f, 1.6f);
            }
            var wreath = new MeshBuild();
            var green = Data.HexLinear("#1f6b34");
            foreach (var d in L.doors)
            {
                if (d.kind != "auto" || d.plot == null || !IsPlot(d.plot[0], d.plot[1])) continue;
                wreath.Torus(0.3f, 0.075f, green, d.x, 3.0f, 0.17f, 8, 18);
                for (int i = 0; i < 8; i++)
                {
                    float a = i / 8f * Mathf.PI * 2;
                    wreath.Sphere(0.035f, Data.HexLinear(i % 2 == 1 ? "#d32f2f" : "#ffd54f"), d.x + Mathf.Cos(a) * 0.3f, 3.0f + Mathf.Sin(a) * 0.3f, 0.24f, 6, 4);
                }
                wreath.Box(0.2f, 0.12f, 0.05f, Data.HexLinear("#c62828"), d.x, 2.72f, 0.24f);
            }
            bulbs.Spawn(geo, "xmas_bulbs", Mats.Unlit("xmas_bulbs", Color.white), false, false);
            wire.Spawn(geo, "xmas_wire", Mats.Paint, false, false);
            wreath.Spawn(geo, "xmas_wreaths", Mats.Paint, true, true);
        }

        bool DoorExists(DoorDef d)
        {
            if (d.kind == "auto" && d.plot != null) return IsPlot(d.plot[0], d.plot[1]);
            return true;
        }

        /// <summary>The store floor is 2 cm above the ground: boxes and people stand on the tiles, not in them.</summary>
        void FloorCollider(float x0, float z0, float x1, float z1)
        {
            var go = new GameObject("floor");
            go.transform.SetParent(geo, false);
            var bc = go.AddComponent<BoxCollider>();
            bc.center = WS.U((x0 + x1) / 2, L.FLOOR_Y - 0.25f, (z0 + z1) / 2);
            bc.size = new Vector3(Mathf.Abs(x1 - x0), 0.5f, Mathf.Abs(z1 - z0));
        }

        void AddCollider(float x0, float z0, float x1, float z1, float y0, float y1)
        {
            var go = new GameObject("wall");
            go.transform.SetParent(colliders, false);
            var bc = go.AddComponent<BoxCollider>();
            bc.center = WS.U((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2);
            bc.size = new Vector3(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0), Mathf.Abs(z1 - z0));
        }

        /// <summary>Painted interior face with baseboard + accent band, or textured exterior face.</summary>
        void Face(FaceStyle style, float ax, float az, float bx, float bz, float y0, float y1, Vector3 n)
        {
            if (y1 - y0 < 0.001f) return;
            float u0 = n.x != 0 ? (n.x > 0 ? -az : az) : (n.z > 0 ? ax : -ax);
            if (style.mat == "paint")
            {
                var bands = new (float, float, string)[]
                {
                    (0f, 0.12f, style.@base ?? "#59646c"), (0.12f, 2.25f, style.wall ?? "#f0f0f0"),
                    (2.25f, 2.6f, style.band ?? "#d23b2c"), (2.6f, 99f, style.wall ?? "#f0f0f0"),
                };
                foreach (var (b0, b1, col) in bands)
                {
                    float s0 = Mathf.Max(y0, b0), s1 = Mathf.Min(y1, b1);
                    if (s1 > s0) paint.Wall(ax, az, bx, bz, s0, s1, n, Data.HexLinear(col), u0);
                }
            }
            else if (style.mat == "plaster")
            {
                float H = L.BLD_H;
                var bands = new (float, float, string)[] { (0f, 0.5f, "#7d8083"), (0.5f, H - 1.25f, "#dedad2"), (H - 1.25f, H - 0.25f, "#d23b2c"), (H - 0.25f, 99f, "#f4f4f4") };
                foreach (var (b0, b1, col) in bands)
                {
                    float s0 = Mathf.Max(y0, b0), s1 = Mathf.Min(y1, b1);
                    if (s1 > s0) plaster.Wall(ax, az, bx, bz, s0, s1, n, Data.HexLinear(col), u0);
                }
            }
            else brick.Wall(ax, az, bx, bz, y0, y1, n, Color.white, u0);
        }

        struct Opening { public float o0, o1, top; public DoorDef def; }

        /// <summary>A straight axis aligned wall with door openings, split at area boundaries for the right styling.</summary>
        void Wall(Vector2 a, Vector2 b, float h, List<DoorDef> doorDefs, List<float> breaks)
        {
            bool alongX = Mathf.Approximately(a.y, b.y);
            float fix = alongX ? a.y : a.x;
            float s0 = Mathf.Min(alongX ? a.x : a.y, alongX ? b.x : b.y);
            float s1 = Mathf.Max(alongX ? a.x : a.y, alongX ? b.x : b.y);
            float t = L.WALL_T / 2;
            var openings = new List<Opening>();
            foreach (var d in doorDefs)
            {
                bool on = alongX ? d.axis == "x" && Mathf.Abs(d.z - fix) < 0.01f : d.axis == "z" && Mathf.Abs(d.x - fix) < 0.01f;
                if (!on) continue;
                float c = alongX ? d.x : d.z;
                var op = new Opening { o0 = c - d.w / 2, o1 = c + d.w / 2, top = d.h, def = d };
                if (op.o1 > s0 && op.o0 < s1) openings.Add(op);
            }
            var cuts = new SortedSet<float> { s0, s1 };
            foreach (var bp in breaks) if (bp > s0 && bp < s1) cuts.Add(bp);
            foreach (var o in openings) { cuts.Add(Mathf.Max(s0, o.o0)); cuts.Add(Mathf.Min(s1, o.o1)); }
            var pts = new List<float>(cuts);
            Color top = Data.HexLinear("#d8d8d8"), soffit = Data.HexLinear("#cfcfcf");
            for (int i = 0; i < pts.Count - 1; i++)
            {
                float p0 = pts[i], p1 = pts[i + 1];
                if (p1 - p0 < 0.001f) continue;
                float mid = (p0 + p1) / 2;
                int oi = openings.FindIndex(o => mid > o.o0 && mid < o.o1);
                float yb = oi >= 0 ? openings[oi].top : 0;
                if (yb >= h) continue;
                var sampleA = alongX ? StyleAt(mid, fix + 0.5f) : StyleAt(fix + 0.5f, mid);
                var sampleB = alongX ? StyleAt(mid, fix - 0.5f) : StyleAt(fix - 0.5f, mid);
                if (alongX)
                {
                    Face(sampleA, p0, fix + t, p1, fix + t, yb, h, Vector3.forward);
                    Face(sampleB, p1, fix - t, p0, fix - t, yb, h, Vector3.back);
                    paint.Floor(p0, fix - t, p1, fix + t, h, top);
                    if (oi >= 0) paint.Quad(new Vector3(p0, yb, fix - t), new Vector3(p1, yb, fix - t), new Vector3(p1, yb, fix + t), new Vector3(p0, yb, fix + t), Vector3.down, Vector2.zero, Vector2.right, Vector2.one, Vector2.up, soffit);
                    AddCollider(p0, fix - t, p1, fix + t, yb, h);
                }
                else
                {
                    Face(sampleA, fix + t, p1, fix + t, p0, yb, h, Vector3.right);
                    Face(sampleB, fix - t, p0, fix - t, p1, yb, h, Vector3.left);
                    paint.Floor(fix - t, p0, fix + t, p1, h, top);
                    if (oi >= 0) paint.Quad(new Vector3(fix - t, yb, p1), new Vector3(fix + t, yb, p1), new Vector3(fix + t, yb, p0), new Vector3(fix - t, yb, p0), Vector3.down, Vector2.zero, Vector2.right, Vector2.one, Vector2.up, soffit);
                    AddCollider(fix - t, p0, fix + t, p1, yb, h);
                }
            }
            // jambs at openings and door frames
            Color jamb = Data.HexLinear("#cfd4d8"), fc = Data.HexLinear("#5b6670");
            foreach (var o in openings)
            {
                foreach (float e in new[] { o.o0, o.o1 })
                {
                    if (e <= s0 + 0.001f || e >= s1 - 0.001f) continue;
                    float ax = alongX ? e : fix - t, az = alongX ? fix - t : e;
                    float bx = alongX ? e : fix + t, bz = alongX ? fix + t : e;
                    Vector3 n = alongX ? new Vector3(e == o.o0 ? 1 : -1, 0, 0) : new Vector3(0, 0, e == o.o0 ? 1 : -1);
                    paint.Wall(ax, az, bx, bz, 0, o.top, n, jamb);
                }
                if (o.def.kind != "opening")
                {
                    float c = (o.o0 + o.o1) / 2, w = o.o1 - o.o0;
                    if (alongX)
                    {
                        frame.Box(w + 0.16f, 0.08f, L.WALL_T + 0.04f, fc, c, o.top + 0.04f, fix);
                        frame.Box(0.08f, o.top, L.WALL_T + 0.04f, fc, o.o0 - 0.04f, o.top / 2, fix);
                        frame.Box(0.08f, o.top, L.WALL_T + 0.04f, fc, o.o1 + 0.04f, o.top / 2, fix);
                    }
                    else
                    {
                        frame.Box(L.WALL_T + 0.04f, 0.08f, w + 0.16f, fc, fix, o.top + 0.04f, c);
                        frame.Box(L.WALL_T + 0.04f, o.top, 0.08f, fc, fix, o.top / 2, o.o0 - 0.04f);
                        frame.Box(L.WALL_T + 0.04f, o.top, 0.08f, fc, fix, o.top / 2, o.o1 + 0.04f);
                    }
                }
            }
        }

        void ColumnBox(float x0, float z0, float x1, float z1, float h)
        {
            Color col = Data.HexLinear("#e8e4dc"), red = Data.HexLinear("#d23b2c");
            paint.Wall(x0, z1, x1, z1, 0, h, Vector3.forward, col, x0);
            paint.Wall(x1, z0, x0, z0, 0, h, Vector3.back, col, -x1);
            paint.Wall(x1, z1, x1, z0, 0, h, Vector3.right, col, -z1);
            paint.Wall(x0, z0, x0, z1, 0, h, Vector3.left, col, z0);
            const float e = 0.002f;
            paint.Wall(x0 - e, z1 + e, x1 + e, z1 + e, 1.6f, 1.9f, Vector3.forward, red, x0);
            paint.Wall(x1 + e, z0 - e, x0 - e, z0 - e, 1.6f, 1.9f, Vector3.back, red, -x1);
            paint.Wall(x1 + e, z1 + e, x1 + e, z0 - e, 1.6f, 1.9f, Vector3.right, red, -z1);
            paint.Wall(x0 - e, z0 - e, x0 - e, z1 + e, 1.6f, 1.9f, Vector3.left, red, z0);
        }

        /// <summary>Glass storefront along z = 0 from x0 to x1 (one plot), with the entrance when this plot has one.</summary>
        void Storefront(float x0, float x1, List<DoorDef> doorDefs)
        {
            float t = L.WALL_T / 2;
            var door = doorDefs.Find(d => d.kind == "auto" && d.x > x0 && d.x < x1);
            var inside = new FaceStyle { mat = "paint", wall = "#e9e4d8", band = "#d23b2c", @base = "#4f5a62" };
            var outside = new FaceStyle { mat = "plaster" };
            const float glassTop = 3.3f, kick = 0.45f;
            foreach (float px in new[] { x0, x1 })
            {
                float pa = px == x0 ? px : px - 0.3f, pb = px == x0 ? px + 0.3f : px;
                Face(outside, pa, t, pb, t, 0, glassTop, Vector3.forward);
                Face(inside, pb, -t, pa, -t, 0, glassTop, Vector3.back);
                AddCollider(pa, -t, pb, t, 0, L.BLD_H);
            }
            Face(outside, x0, t, x1, t, glassTop, L.BLD_H, Vector3.forward);
            Face(inside, x1, -t, x0, -t, glassTop, L.SALES_H + 0.05f, Vector3.back);
            paint.Floor(x0, -t, x1, t, L.BLD_H, Data.HexLinear("#d8d8d8"));
            paint.Quad(new Vector3(x0, glassTop, -t), new Vector3(x1, glassTop, -t), new Vector3(x1, glassTop, t), new Vector3(x0, glassTop, t), Vector3.down,
                Vector2.zero, Vector2.right, Vector2.one, Vector2.up, Data.HexLinear("#9aa3aa"));
            var spans = new List<Vector2>();
            if (door != null)
            {
                spans.Add(new Vector2(x0 + 0.3f, door.x - door.w / 2 - 0.1f));
                spans.Add(new Vector2(door.x + door.w / 2 + 0.1f, x1 - 0.3f));
            }
            else spans.Add(new Vector2(x0 + 0.3f, x1 - 0.3f));
            Color mullion = Data.HexLinear("#4a545c");
            foreach (var s in spans)
            {
                float g0 = s.x, g1 = s.y;
                if (g1 - g0 < 0.05f) continue;
                frame.Box(g1 - g0, kick, L.WALL_T, mullion, (g0 + g1) / 2, kick / 2, 0);
                glass.Plane(g1 - g0, glassTop - kick, Color.white, (g0 + g1) / 2, (kick + glassTop) / 2, 0);
                int n = Mathf.Max(1, Mathf.RoundToInt((g1 - g0) / 2));
                for (int i = 0; i <= n; i++) frame.Box(0.08f, glassTop - kick, 0.12f, mullion, g0 + (g1 - g0) / n * i, (kick + glassTop) / 2, 0);
                frame.Box(g1 - g0, 0.08f, 0.14f, mullion, (g0 + g1) / 2, glassTop - 0.04f, 0);
                AddCollider(g0, -t, g1, t, 0, glassTop);
            }
            if (door != null)
            {
                float dx0 = door.x - door.w / 2 - 0.1f, dx1 = door.x + door.w / 2 + 0.1f;
                Color df = Data.HexLinear("#3d464d");
                glass.Plane(dx1 - dx0, glassTop - door.h, Color.white, door.x, (door.h + glassTop) / 2, 0);
                frame.Box(dx1 - dx0 + 0.1f, 0.1f, 0.2f, df, door.x, door.h + 0.05f, 0);
                frame.Box(0.1f, door.h, 0.2f, df, dx0, door.h / 2, 0);
                frame.Box(0.1f, door.h, 0.2f, df, dx1, door.h / 2, 0);
                frame.Box(door.w + 1.2f, 0.012f, 1.6f, Data.HexLinear("#30353a"), door.x, L.FLOOR_Y + 0.006f, -1.0f);
                frame.Box(door.w + 2.4f, 0.14f, 1.8f, Data.HexLinear("#d23b2c"), door.x, 3.55f, 0.9f);
            }
        }

        // ------------------------------------------------------------------ doors
        void MakeDoor(DoorDef d)
        {
            if (!DoorExists(d)) return;
            bool alongX = d.axis == "x";
            var rt = new DoorRT { def = d, centerWeb = new Vector3(d.x, 1, d.z) };
            var room = d.room != null ? L.Room(d.room) : null;
            rt.locked = room != null && !rooms.Contains(room.id);
            if (d.id == "d_cwc" && !IsPlot(0, 2)) rt.locked = true;
            rt.forPublic = room == null || room.isPublic;
            rt.root = new GameObject("door_" + d.id).transform;
            rt.root.SetParent(geo, false);
            Color dark = Data.HexLinear("#3d464d");

            if (d.kind == "auto")
            {
                foreach (int side in new[] { -1, 1 })
                {
                    float pw = d.w / 2;
                    var f = new MeshBuild();
                    var gl = new MeshBuild();
                    f.Box(pw, 0.06f, 0.06f, dark, 0, 0.03f, 0);
                    f.Box(pw, 0.06f, 0.06f, dark, 0, d.h - 0.03f, 0);
                    f.Box(0.06f, d.h, 0.06f, dark, side * (pw / 2 - 0.03f), d.h / 2, 0);
                    f.Box(0.06f, d.h, 0.06f, dark, -side * (pw / 2 - 0.03f), d.h / 2, 0);
                    f.Box(0.2f, 0.15f, 0.02f, Color.white, 0, 1.3f, 0.04f);
                    gl.Plane(pw - 0.1f, d.h - 0.1f, Color.white, 0, d.h / 2, 0);
                    var panel = new GameObject("panel").transform;
                    panel.SetParent(rt.root, false);
                    f.Spawn(panel, "frame", Mats.Frame);
                    gl.Spawn(panel, "glass", Mats.WindowGlass, false, false);
                    var baseWeb = alongX ? new Vector3(d.x + side * pw / 2, 0, d.z) : new Vector3(d.x, 0, d.z + side * pw / 2);
                    if (!alongX) panel.localRotation = WS.Yaw(Mathf.PI / 2);
                    panel.localPosition = WS.U(baseWeb);
                    rt.panels.Add(new DoorPanel { t = panel, mode = "slide", dir = side, baseWeb = baseWeb, travel = pw * 0.95f, alongX = alongX });
                }
                var sensor = new MeshBuild();
                if (alongX) sensor.Box(d.w + 0.3f, 0.25f, 0.35f, dark, d.x, d.h + 0.15f, d.z);
                else sensor.Box(0.35f, 0.25f, d.w + 0.3f, dark, d.x, d.h + 0.15f, d.z);
                sensor.Spawn(rt.root, "sensor", Mats.Frame);
            }
            else if (d.kind == "rollup")
            {
                var f = new MeshBuild();
                const int n = 14;
                for (int i = 0; i < n; i++)
                {
                    Color c = Data.HexLinear(i % 2 == 1 ? "#aeb6bd" : "#bcc4ca");
                    if (alongX) f.Box(d.w, d.h / n - 0.01f, 0.05f, c, 0, d.h / n * (i + 0.5f), 0);
                    else f.Box(0.05f, d.h / n - 0.01f, d.w, c, 0, d.h / n * (i + 0.5f), 0);
                }
                var panel = new GameObject("rollup").transform;
                panel.SetParent(rt.root, false);
                f.Spawn(panel, "slats", Mats.Frame);
                var baseWeb = new Vector3(d.x, 0, d.z);
                panel.localPosition = WS.U(baseWeb);
                rt.panels.Add(new DoorPanel { t = panel, mode = "roll", dir = 1, baseWeb = baseWeb, travel = d.h - 0.2f, alongX = alongX });
                var hood = new MeshBuild();
                if (alongX) hood.Box(d.w + 0.3f, 0.45f, 0.5f, Data.HexLinear("#7b858d"), d.x, d.h + 0.2f, d.z + 0.1f);
                else hood.Box(0.5f, 0.45f, d.w + 0.3f, Data.HexLinear("#7b858d"), d.x + 0.1f, d.h + 0.2f, d.z);
                hood.Spawn(rt.root, "hood", Mats.Frame);
            }
            else if (d.kind == "opening")
            {
                if (rt.locked)
                {
                    var f = new MeshBuild();
                    if (alongX) f.Box(d.w, d.h, 0.12f, Data.HexLinear("#cfd4d8"), d.x, d.h / 2, d.z);
                    else f.Box(0.12f, d.h, d.w, Data.HexLinear("#cfd4d8"), d.x, d.h / 2, d.z);
                    f.Spawn(rt.root, "boarded", Mats.Paint);
                }
            }
            else
            {
                // hinged single / double door
                int[] leaves = d.kind == "double" ? new[] { -1, 1 } : new[] { 1 };
                float lw = d.w / leaves.Length;
                foreach (int side in leaves)
                {
                    var f = new MeshBuild();
                    Color leafCol = Data.HexLinear(rt.locked ? "#9aa3aa" : "#e3e7ea");
                    // leaf built from its hinge (x = 0) outwards
                    f.Box(lw - 0.04f, d.h - 0.04f, 0.05f, leafCol, side * -(lw / 2), d.h / 2, 0);
                    f.Box(0.03f, 0.18f, 0.06f, Data.HexLinear("#5b6670"), side * -(lw - 0.12f), 1.0f, 0.05f);
                    var leaf = new GameObject("leaf").transform;
                    leaf.SetParent(rt.root, false);
                    f.Spawn(leaf, "leaf", Mats.Frame);
                    var hinge = alongX ? new Vector3(d.x + side * d.w / 2, 0, d.z) : new Vector3(d.x, 0, d.z + side * d.w / 2);
                    // a leaf along z: local -x (towards the opening) must point to -z, i.e. yaw -90 degrees
                    if (!alongX) leaf.localRotation = WS.Yaw(-Mathf.PI / 2);
                    leaf.localPosition = WS.U(hinge);
                    rt.panels.Add(new DoorPanel { t = leaf, mode = "hinge", dir = side, baseWeb = hinge, travel = 1.45f, alongX = alongX });
                }
            }
            if (d.kind != "auto") DoorSign(rt, d, room, alongX);

            // blocker while closed (or always when locked)
            if (d.kind != "opening" || rt.locked)
            {
                var bgo = new GameObject("blocker");
                bgo.transform.SetParent(colliders, false);
                rt.blocker = bgo.AddComponent<BoxCollider>();
                rt.blocker.center = WS.U(d.x, d.h / 2, d.z);
                rt.blocker.size = alongX ? new Vector3(d.w, d.h, 0.2f) : new Vector3(0.2f, d.h, d.w);
            }
            doors.Add(rt);
        }

        /// <summary>The name above a door (on the side people come from), or for a locked room a bigger red sign
        /// with the level and the price on the side the player can reach; tapping that one unlocks the room.</summary>
        void DoorSign(DoorRT rt, DoorDef d, RoomDef room, bool alongX)
        {
            if (string.IsNullOrEmpty(d.label) && room == null) return;
            string label = !string.IsNullOrEmpty(d.label) ? d.label : room.name.ToUpperInvariant();
            float off = L.WALL_T / 2 + 0.06f;
            string pa = alongX ? AreaAt(d.x, d.z + 0.6f) : AreaAt(d.x + 0.6f, d.z);
            int side;
            if (rt.locked)
            {
                bool reachable = pa == "sales" || (pa != "outside" && rooms.Contains(pa)) || (pa == "outside" && d.kind == "rollup");
                side = reachable ? 1 : -1;
            }
            else
            {
                side = pa == d.room ? -1 : 1;
                if (d.label == "EXIT") side = -side;
            }
            var pos = alongX ? new Vector3(d.x, 0, d.z + side * off) : new Vector3(d.x + side * off, 0, d.z);
            var facing = alongX ? new Vector3(0, 0, side) : new Vector3(side, 0, 0);
            if (rt.locked)
            {
                string sub = room == null ? null
                    : d.id == "d_cwc" && !IsPlot(0, 2) ? "Needs store expansion"
                    : $"LOCKED · Level {room.level} · {Util.Money(room.cost, 0)}";
                const float sw = 1.6f, sh = 0.6f;
                pos.y = 1.45f;
                SignPlate(rt.root, pos, facing, sw, sh, "#7a1f1f", "#ffe082", label, "#ffe082", sub);
                if (room != null)
                {
                    var size = alongX ? new Vector3(sw, sh + 0.8f, 0.5f) : new Vector3(0.5f, sh + 0.8f, sw);
                    signs.Add(new WallSign { box = new Bounds(pos, size), kind = "room", room = room.id });
                }
            }
            else
            {
                pos.y = Mathf.Min(d.h + 0.3f, 3.2f);
                SignPlate(rt.root, pos, facing, 1.1f, 0.23f, "#263238", null, label, "#ffffff");
            }
        }

        /// <summary>A flat sign at `posWeb` whose printed face looks along `facingWeb`: a coloured plate (with an
        /// optional border) and one or two centred lines of text that shrink to fit.</summary>
        Transform SignPlate(Transform parent, Vector3 posWeb, Vector3 facingWeb, float w, float h, string bg, string border, string title, string fg, string sub = null)
        {
            var t = new GameObject("sign").transform;
            t.SetParent(parent, false);
            t.localPosition = WS.U(posWeb);
            // TextMesh text is read from its -Z side: point +Z away from the viewer
            Vector3 toViewer = WS.U(facingWeb.normalized);
            t.localRotation = Quaternion.LookRotation(-toViewer, Vector3.up);
            var mb = new MeshBuild();
            const float depth = 0.03f;
            float bw = border != null ? Mathf.Min(0.05f, h * 0.07f) : 0f;
            if (border != null) mb.Box(w, h, depth, Data.HexLinear(border), 0, 0, 0);
            mb.Box(w - 2 * bw, h - 2 * bw, depth + 0.01f, Data.HexLinear(bg), 0, 0, 0);
            mb.Spawn(t, "plate", Mats.Paint, false, true);
            float front = (depth + 0.01f) / 2 + 0.004f, inner = w - 2 * bw - Mathf.Min(0.12f, h * 0.3f);
            var font = Mats.GetFont("LilitaOne");
            var body = Mats.GetFont("Nunito-ExtraBold") ?? font;
            if (string.IsNullOrEmpty(sub)) SignText(t, title, font, fg, h * 0.55f, inner, new Vector3(0, 0, -front));
            else
            {
                SignText(t, title, font, fg, h * 0.36f, inner, new Vector3(0, h * 0.13f, -front));
                SignText(t, sub, body, fg, h * 0.16f, inner, new Vector3(0, -h * 0.25f, -front));
            }
            return t;
        }

        /// <summary>One line of 3D text, `em` high (shrunk to `maxW` if it is wider), centred at localPos.</summary>
        static void SignText(Transform parent, string text, Font font, string colorHex, float em, float maxW, Vector3 localPos)
        {
            if (font == null || string.IsNullOrEmpty(text)) return;
            const int size = 64;
            // a TextMesh line is fontSize x characterSize / 10 units high
            float cs = em / (size * 0.1f);
            font.RequestCharactersInTexture(text, size, FontStyle.Normal);
            float px = 0;
            foreach (char ch in text)
                if (font.GetCharacterInfo(ch, out var ci, size, FontStyle.Normal)) px += ci.advance;
            float width = px * cs * 0.1f;
            if (width > maxW && width > 0) cs *= maxW / width;
            var go = new GameObject("text");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var tm = go.AddComponent<TextMesh>();
            tm.font = font;
            tm.fontSize = size;
            tm.characterSize = cs;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = Data.HexLinear(colorHex); // vertex colours are not converted in Linear colour space
            tm.text = text;
            go.GetComponent<MeshRenderer>().sharedMaterial = Mats.Text(font);
        }

        // ------------------------------------------------------------------ the empty lot
        /// <summary>A construction fence along the outer edges of the plots the store does not own yet.</summary>
        void BuildFences(MeshBuild fence)
        {
            var segs = new List<Vector4>();
            float P = L.PLOT;
            for (int c = 0; c < L.COLS; c++)
            {
                if (!IsPlot(c, 0)) segs.Add(new Vector4(c * P, 0, (c + 1) * P, 0));
                if (!IsPlot(c, L.ROWS - 1)) segs.Add(new Vector4(c * P, -L.ROWS * P, (c + 1) * P, -L.ROWS * P));
            }
            for (int r = 0; r < L.ROWS; r++)
                if (!IsPlot(L.COLS - 1, r)) segs.Add(new Vector4(L.COLS * P, -(r + 1) * P, L.COLS * P, -r * P));
            Color post = Data.HexLinear("#8d969e"), sheet = Data.HexLinear("#b0bcc4");
            foreach (var sg in segs)
            {
                float ax = sg.x, az = sg.y, bx = sg.z, bz = sg.w;
                bool alongX = az == bz;
                float len = alongX ? bx - ax : bz - az;
                int n = Mathf.Max(1, Mathf.RoundToInt(len / 2.6f));
                for (int i = 0; i <= n; i++)
                {
                    float px = alongX ? ax + len / n * i : ax, pz = alongX ? az : az + len / n * i;
                    fence.Cyl(0.04f, 2.0f, post, new Vector3(px, 1.0f, pz), Vector3.up, 6);
                }
                if (alongX)
                {
                    fence.Box(len, 0.04f, 0.04f, post, (ax + bx) / 2, 1.98f, az);
                    fence.Box(len, 1.8f, 0.01f, sheet, (ax + bx) / 2, 1.0f, az);
                    AddCollider(ax, az - 0.1f, bx, az + 0.1f, 0, 2);
                }
                else
                {
                    fence.Box(0.04f, 0.04f, len, post, ax, 1.98f, (az + bz) / 2);
                    fence.Box(0.01f, 1.8f, len, sheet, ax, 1.0f, (az + bz) / 2);
                    AddCollider(ax - 0.1f, az, ax + 0.1f, bz, 0, 2);
                }
            }
        }

        /// <summary>The next expansion: a sign on the inside wall next to its first plot (tap to expand, or
        /// "under construction" while the builders work) and a banner on the street fence.</summary>
        void ExpansionSigns(GameState state)
        {
            if (plots.Count == 0) return;
            int next = -1;
            for (int i = 0; i < L.expansions.Count && next < 0; i++)
                foreach (var p in L.expansions[i].plots)
                    if (!IsPlot(p.x, p.y)) { next = i; break; }
            if (next < 0) return;
            var e = L.expansions[next];
            int ec = e.plots[0].x, er = e.plots[0].y;
            // an owned plot next to it: (column, row, the shared wall runs along z, side)
            var neigh = new[] { (ec - 1, er, true, 1), (ec + 1, er, true, -1), (ec, er - 1, false, -1), (ec, er + 1, false, 1) };
            foreach (var (nc, nr, alongZ, dir) in neigh)
            {
                if (nc < 0 || nr < 0 || nc >= L.COLS || nr >= L.ROWS || !IsPlot(nc, nr)) continue;
                var rc = PlotRect(ec, er, L.PLOT); // x0, z0, x1, z1
                float x, z;
                Vector3 facing;
                if (alongZ)
                {
                    x = dir > 0 ? rc.x - L.WALL_T / 2 - 0.02f : rc.z + L.WALL_T / 2 + 0.02f;
                    z = (rc.y + rc.w) / 2;
                    facing = new Vector3(dir > 0 ? -1 : 1, 0, 0);
                }
                else
                {
                    z = dir < 0 ? rc.w + L.WALL_T / 2 + 0.02f : rc.y - L.WALL_T / 2 - 0.02f;
                    x = (rc.x + rc.z) / 2;
                    facing = new Vector3(0, 0, dir < 0 ? 1 : -1);
                }
                var pos = new Vector3(x, 2.0f, z);
                if (Expansion.BuildingIndex(state) == next)
                    SignPlate(geo, pos, facing, 3.2f, 1.2f, "#f9a825", "#212121", "UNDER CONSTRUCTION", "#212121", "Builders are working on your new floor space");
                else
                    SignPlate(geo, pos, facing, 3.2f, 1.2f, "#1c3d5a", "#ffd23f", "EXPANSION AREA", "#ffd23f", $"Level {e.level} · {Util.Money(e.cost, 0)}  -  tap to expand");
                var size = alongZ ? new Vector3(0.3f, 1.2f, 3.2f) : new Vector3(3.2f, 1.2f, 0.3f);
                signs.Add(new WallSign { box = new Bounds(pos, size), kind = "expansion", index = next });
                break;
            }
            // a banner on the street fence
            foreach (var p in e.plots)
            {
                if (p.y != 0) continue;
                var rc = PlotRect(p.x, 0, L.PLOT);
                SignPlate(geo, new Vector3((rc.x + rc.z) / 2, 1.2f, 0.12f), Vector3.forward, 5f, 1.25f, "#ffffff", "#d23b2c", "FUTURE EXPANSION", "#d23b2c", "Coming soon: a bigger store!");
                break;
            }
        }

        // ------------------------------------------------------------------ sign
        void BuildSign(GameState state)
        {
            var font = Mats.GetFont("LilitaOne");
            foreach (int c in L.entranceCols)
            {
                if (!IsPlot(c, 0)) continue;
                float cx = c * L.PLOT + L.PLOT / 2;
                var sign = new MeshBuild();
                sign.Box(6.4f, 1.25f, 0.18f, Data.HexLinear("#d23b2c"), cx, L.BLD_H - 0.75f, L.WALL_T / 2 + 0.12f);
                sign.Box(6.2f, 0.06f, 0.02f, Color.white, cx, L.BLD_H - 0.17f, L.WALL_T / 2 + 0.215f);
                sign.Box(6.2f, 0.06f, 0.02f, Color.white, cx, L.BLD_H - 1.33f, L.WALL_T / 2 + 0.215f);
                sign.Spawn(geo, "sign", Mats.Sign);
                var go = new GameObject("sign_text");
                go.transform.SetParent(geo, false);
                var tm = go.AddComponent<TextMesh>();
                tm.text = (state.storeName ?? "SUPERMART").ToUpperInvariant();
                tm.font = font;
                tm.fontSize = 96;
                tm.characterSize = 0.075f;
                tm.anchor = TextAnchor.MiddleCenter;
                tm.color = Color.white;
                go.GetComponent<MeshRenderer>().sharedMaterial = Mats.Text(font);
                go.transform.localPosition = WS.U(cx, L.BLD_H - 0.76f, L.WALL_T / 2 + 0.23f);
                // text faces the street (web +z = Unity -z): TextMesh reads along its -Z axis already
                go.transform.localRotation = Quaternion.identity;
            }
        }

        /// <summary>The OPEN / CLOSED sign hanging inside the glass next to the first entrance (tap it to open or close).</summary>
        void BuildOpenSign(GameState state)
        {
            openSignOn = openSignOff = null;
            if (L.doors.Count == 0) return;
            var door = L.doors[0];
            openSignWeb = new Vector3(door.x + 2.2f, 1.95f, -0.22f);
            // readable from both sides: two plates back to back
            GameObject Make(string text, string bg)
            {
                var root = new GameObject("open_sign_" + text.ToLowerInvariant());
                root.transform.SetParent(geo, false);
                SignPlate(root.transform, openSignWeb, Vector3.forward, 0.9f, 0.45f, bg, "#ffffff", text, "#ffffff");
                SignPlate(root.transform, openSignWeb, Vector3.back, 0.9f, 0.45f, bg, "#ffffff", text, "#ffffff");
                return root;
            }
            openSignOn = Make("OPEN", "#1b8e3b");
            openSignOff = Make("CLOSED", "#c62828");
            signShown = null;
            var strings = new MeshBuild();
            strings.Box(0.01f, 0.6f, 0.01f, Data.HexLinear("#222222"), openSignWeb.x - 0.35f, 2.48f, openSignWeb.z);
            strings.Box(0.01f, 0.6f, 0.01f, Data.HexLinear("#222222"), openSignWeb.x + 0.35f, 2.48f, openSignWeb.z);
            strings.Spawn(geo, "open_sign_strings", Mats.Paint, false, true);
            signs.Add(new WallSign { box = new Bounds(openSignWeb, new Vector3(1.0f, 0.7f, 0.6f)), kind = "open" });
            SetOpenSign(state.open);
        }

        /// <summary>Shows OPEN or CLOSED on the entrance sign.</summary>
        public void SetOpenSign(bool open)
        {
            if (signShown == open) return;
            signShown = open;
            if (openSignOn != null) openSignOn.SetActive(open);
            if (openSignOff != null) openSignOff.SetActive(!open);
        }

        // ------------------------------------------------------------------ update
        void Update()
        {
            float dt = Time.deltaTime;
            foreach (var d in doors)
            {
                if (d.panels.Count == 0) continue;
                bool near = false;
                if (!d.locked)
                {
                    // open in time for whoever walks or drives up to it (web Building.update)
                    float r = d.def.kind == "rollup" ? 3.6f : d.def.kind == "auto" ? 2.6f : 1.7f;
                    var c = new Vector2(d.centerWeb.x, d.centerWeb.z);
                    near = AnyNear(doorAgents, c, r) || (d.forPublic && AnyNear(publicDoorAgents, c, r));
                }
                float target = near ? 1 : 0;
                float speed = d.def.kind == "rollup" ? 0.9f : d.def.kind == "auto" ? 2.2f : 3.2f;
                d.open = Mathf.MoveTowards(d.open, target, dt * speed);
                float k = Mathf.SmoothStep(0, 1, d.open);
                foreach (var p in d.panels)
                {
                    if (p.mode == "slide")
                    {
                        var off = p.alongX ? new Vector3(p.dir * p.travel * k, 0, 0) : new Vector3(0, 0, p.dir * p.travel * k);
                        p.t.localPosition = WS.U(p.baseWeb + off);
                    }
                    else if (p.mode == "roll")
                    {
                        // the slats roll up into the hood instead of rising through the roof
                        p.t.localPosition = WS.U(p.baseWeb + new Vector3(0, p.travel * k, 0));
                        p.t.localScale = new Vector3(1, 1 - 0.85f * k, 1);
                    }
                    else if (p.mode == "hinge")
                    {
                        float baseYaw = p.alongX ? 0 : -Mathf.PI / 2;
                        p.t.localRotation = WS.Yaw(baseYaw + p.dir * p.travel * k);
                    }
                }
                if (d.blocker != null) d.blocker.enabled = d.locked || d.open < 0.6f;
            }
        }

        static bool AnyNear(List<Vector2> agents, Vector2 c, float r)
        {
            foreach (var a in agents)
                if ((a - c).sqrMagnitude < r * r) return true;
            return false;
        }
    }
}
