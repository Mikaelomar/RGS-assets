// The store building, generated from the game state like the web version's Building.ts:
// sales floor per plot, back-of-house rooms, ceilings and roofs, walls with door openings and painted bands,
// the glass storefront with the entrance, columns, doors (sliding, hinged, roll-up) and the store sign.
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
        }

        readonly HashSet<string> plots = new HashSet<string>();
        readonly HashSet<string> rooms = new HashSet<string>();
        readonly List<DoorRT> doors = new List<DoorRT>();
        Transform geo, colliders;
        LayoutDef L;

        /// <summary>Agents (web x/z) that open automatic doors; the game fills this every frame.</summary>
        public readonly List<Vector2> doorAgents = new List<Vector2>();

        public bool IsPlot(int c, int r) => plots.Contains(c + "," + r);
        public bool HasRoom(string id) => rooms.Contains(id);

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
            if (geo != null) Destroy(geo.gameObject);
            if (colliders != null) Destroy(colliders.gameObject);
            doors.Clear();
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

            foreach (var d in L.doors) MakeDoor(d);
            BuildSign(state);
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
                if (!string.IsNullOrEmpty(d.label)) DoorLabel(rt.root, d, alongX);
            }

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

        void DoorLabel(Transform parent, DoorDef d, bool alongX)
        {
            var font = Mats.GetFont("Nunito-ExtraBold");
            foreach (int s in new[] { 1, -1 })
            {
                var go = new GameObject("label");
                go.transform.SetParent(parent, false);
                var tm = go.AddComponent<TextMesh>();
                tm.text = d.label;
                tm.font = font;
                tm.fontSize = 48;
                tm.characterSize = 0.012f;
                tm.anchor = TextAnchor.MiddleCenter;
                tm.color = new Color(0.15f, 0.18f, 0.2f).linear; // vertex colors are not converted in Linear color space
                go.GetComponent<MeshRenderer>().sharedMaterial = Mats.Text(font);
                // label above the door, readable from both sides
                float off = L.WALL_T / 2 + 0.02f;
                Vector3 p = alongX ? new Vector3(d.x, d.h + 0.32f, d.z + s * off) : new Vector3(d.x + s * off, d.h + 0.32f, d.z);
                go.transform.localPosition = WS.U(p);
                // TextMesh text reads from its -Z side: point its +Z away from the viewer on this side
                Vector3 towardViewer = WS.U(alongX ? new Vector3(0, 0, s) : new Vector3(s, 0, 0));
                go.transform.localRotation = Quaternion.LookRotation(-towardViewer, Vector3.up);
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
                    float r = d.def.kind == "auto" ? 2.6f : 1.6f;
                    foreach (var a in doorAgents)
                        if ((a - new Vector2(d.centerWeb.x, d.centerWeb.z)).sqrMagnitude < r * r) { near = true; break; }
                }
                float target = near ? 1 : 0;
                float speed = d.def.kind == "rollup" ? 0.8f : 2.2f;
                d.open = Mathf.MoveTowards(d.open, target, dt * speed);
                float k = Mathf.SmoothStep(0, 1, d.open);
                foreach (var p in d.panels)
                {
                    if (p.mode == "slide")
                    {
                        var off = p.alongX ? new Vector3(p.dir * p.travel * k, 0, 0) : new Vector3(0, 0, p.dir * p.travel * k);
                        p.t.localPosition = WS.U(p.baseWeb + off);
                    }
                    else if (p.mode == "roll") p.t.localPosition = WS.U(p.baseWeb + new Vector3(0, p.travel * k, 0));
                    else if (p.mode == "hinge")
                    {
                        float baseYaw = p.alongX ? 0 : -Mathf.PI / 2;
                        p.t.localRotation = WS.Yaw(baseYaw + p.dir * p.travel * k);
                    }
                }
                if (d.blocker != null) d.blocker.enabled = d.locked || d.open < 0.6f;
            }
        }
    }
}
