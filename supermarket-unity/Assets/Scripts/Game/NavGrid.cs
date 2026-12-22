// Grid navigation (0.5 m cells) with A* and path smoothing, a port of game/Nav.ts.
// Works in WEB coordinates (x, z). Blockers come from the scene's colliders (walls, furniture, closed doors
// that are locked); unlocked door blockers stay passable. Rebuilt lazily after MarkDirty().
using System.Collections.Generic;
using UnityEngine;

namespace Supermarket
{
    public class NavGrid
    {
        public const float CELL = 0.5f;
        public const float X0 = -60, Z0 = -52, X1 = 135, Z1 = 19.5f;
        public static readonly int W = Mathf.CeilToInt((X1 - X0) / CELL), H = Mathf.CeilToInt((Z1 - Z0) / CELL);

        /// <summary>0 = blocked, 1 = public walkable, 2 = staff-only walkable</summary>
        public readonly byte[] grid = new byte[W * H];
        readonly Store store;
        bool dirty = true;
        readonly int[] came = new int[W * H];
        readonly float[] g = new float[W * H];
        readonly float[] f = new float[W * H];
        readonly uint[] stamp = new uint[W * H];
        readonly uint[] closed = new uint[W * H];
        uint cur = 1;
        readonly List<int> heap = new List<int>(1024);
        public int version;

        public NavGrid(Store store) { this.store = store; }

        public void MarkDirty() => dirty = true;

        public int Idx(float x, float z)
        {
            int cx = Mathf.FloorToInt((x - X0) / CELL), cz = Mathf.FloorToInt((z - Z0) / CELL);
            if (cx < 0 || cz < 0 || cx >= W || cz >= H) return -1;
            return cz * W + cx;
        }

        public Vector2 CellCenter(int i) => new Vector2(X0 + (i % W + 0.5f) * CELL, Z0 + (i / W + 0.5f) * CELL);

        public void Ensure()
        {
            if (!dirty) return;
            dirty = false;
            Rebuild();
            version++;
        }

        void Rebuild()
        {
            var street = Data.street;
            for (int cz = 0; cz < H; cz++)
            {
                for (int cx = 0; cx < W; cx++)
                {
                    float x = X0 + (cx + 0.5f) * CELL, z = Z0 + (cz + 0.5f) * CELL;
                    byte v = 1;
                    if (store != null)
                    {
                        var a = store.AreaAt(x, z);
                        if (a != "outside" && a != "sales")
                        {
                            var room = Data.layout.Room(a);
                            v = room != null && room.isPublic ? (byte)1 : (byte)2;
                        }
                    }
                    // keep people off the road except at the zebra crossing
                    if (z > street.roadZ0 && z < street.roadZ1 && !(x > 20 && x < 24)) v = 0;
                    if (z > 19.5f) v = 0;
                    grid[cz * W + cx] = v;
                }
            }
            const float r = 0.28f;
            Physics.SyncTransforms(); // colliders added or moved this frame report their new bounds
            foreach (var c in Object.FindObjectsByType<Collider>(FindObjectsSortMode.None))
            {
                if (!c.enabled || c.isTrigger || !c.gameObject.activeInHierarchy) continue;
                if (c is CharacterController) continue;
                if (c.attachedRigidbody != null) continue; // boxes and other loose objects are not walls
                if (store != null && store.IsDoorBlocker(c, out bool locked) && !locked) continue;
                var b = c.bounds;
                if (b.min.y > 1.6f || b.max.y < 0.3f) continue;
                // Unity bounds -> web rect (z is mirrored)
                float wx0 = b.min.x, wx1 = b.max.x, wz0 = -b.max.z, wz1 = -b.min.z;
                Stamp(wx0, wz0, wx1, wz1, r);
            }
        }

        void Stamp(float x0, float z0, float x1, float z1, float r)
        {
            int cx0 = Mathf.FloorToInt((x0 - r - X0) / CELL), cx1 = Mathf.FloorToInt((x1 + r - X0) / CELL);
            int cz0 = Mathf.FloorToInt((z0 - r - Z0) / CELL), cz1 = Mathf.FloorToInt((z1 + r - Z0) / CELL);
            for (int cz = Mathf.Max(0, cz0); cz <= Mathf.Min(H - 1, cz1); cz++)
                for (int cx = Mathf.Max(0, cx0); cx <= Mathf.Min(W - 1, cx1); cx++)
                {
                    float x = X0 + (cx + 0.5f) * CELL, z = Z0 + (cz + 0.5f) * CELL;
                    if (x > x0 - r && x < x1 + r && z > z0 - r && z < z1 + r) grid[cz * W + cx] = 0;
                }
        }

        bool Passable(int i, bool staff)
        {
            byte v = grid[i];
            return v == 1 || (staff && v == 2);
        }

        public bool Walkable(float x, float z, bool staff = false)
        {
            Ensure();
            int i = Idx(x, z);
            return i >= 0 && Passable(i, staff);
        }

        /// <summary>Nearest walkable cell centre to (x, z), or null.</summary>
        public Vector2? NearestWalkable(float x, float z, bool staff = false, float maxR = 6)
        {
            Ensure();
            int i0 = Idx(x, z);
            if (i0 >= 0 && Passable(i0, staff)) return new Vector2(x, z);
            int cx0 = Mathf.FloorToInt((x - X0) / CELL), cz0 = Mathf.FloorToInt((z - Z0) / CELL);
            int R = Mathf.CeilToInt(maxR / CELL);
            int best = -1, bd = int.MaxValue;
            for (int dz = -R; dz <= R; dz++)
                for (int dx = -R; dx <= R; dx++)
                {
                    int cx = cx0 + dx, cz = cz0 + dz;
                    if (cx < 0 || cz < 0 || cx >= W || cz >= H) continue;
                    if (!Passable(cz * W + cx, staff)) continue;
                    int d = dx * dx + dz * dz;
                    if (d < bd) { bd = d; best = cz * W + cx; }
                }
            return best >= 0 ? CellCenter(best) : (Vector2?)null;
        }

        static readonly int[] DX = { 1, -1, 0, 0, 1, 1, -1, -1 };
        static readonly int[] DZ = { 0, 0, 1, -1, 1, -1, 1, -1 };

        /// <summary>A* path from a to b: smoothed waypoints (web x/z) excluding the start, or null.</summary>
        public List<Vector2> Find(float ax, float az, float bx, float bz, bool staff = false, int maxIter = 40000)
        {
            Ensure();
            // somebody squeezed off the grid (against a shelf, in a door jamb) steps back onto it on their own side of
            // the wall first; a goal inside furniture becomes the nearest free spot on the same side
            bool startOff = !Walkable(ax, az, staff), goalOff = !Walkable(bx, bz, staff);
            var sa = startOff ? NearestOnThisSide(ax, az, staff, 3) : new Vector2(ax, az);
            var sb = goalOff ? NearestOnThisSide(bx, bz, staff, 4) : new Vector2(bx, bz);
            if (sa == null || sb == null) return null;
            int start = Idx(sa.Value.x, sa.Value.y);
            int goal = Idx(sb.Value.x, sb.Value.y);
            if (start < 0 || goal < 0) return null;
            if (start == goal)
            {
                var one = new List<Vector2> { goalOff ? sb.Value : new Vector2(bx, bz) };
                if (startOff) one.Insert(0, sa.Value);
                return one;
            }
            cur++;
            if (cur > 4000000000u)
            {
                cur = 1;
                System.Array.Clear(stamp, 0, stamp.Length);
                System.Array.Clear(closed, 0, closed.Length);
            }
            int gx = goal % W, gz = goal / W;
            heap.Clear();
            stamp[start] = cur;
            g[start] = 0;
            f[start] = H_(start, gx, gz);
            came[start] = -1;
            Push(start);
            int iter = 0;
            bool found = false;
            while (heap.Count > 0 && iter++ < maxIter)
            {
                int i = Pop();
                if (closed[i] == cur) continue;
                closed[i] = cur;
                if (i == goal) { found = true; break; }
                int cx = i % W, cz = i / W;
                for (int k = 0; k < 8; k++)
                {
                    int nx = cx + DX[k], nz = cz + DZ[k];
                    if (nx < 0 || nz < 0 || nx >= W || nz >= H) continue;
                    int ni = nz * W + nx;
                    if (!Passable(ni, staff) || closed[ni] == cur) continue;
                    if (k >= 4 && (!Passable(cz * W + nx, staff) || !Passable(nz * W + cx, staff))) continue;
                    float ng = g[i] + (k >= 4 ? 1.4142f : 1f);
                    if (stamp[ni] != cur || ng < g[ni])
                    {
                        stamp[ni] = cur;
                        g[ni] = ng;
                        f[ni] = ng + H_(ni, gx, gz);
                        came[ni] = i;
                        Push(ni);
                    }
                }
            }
            if (!found) return null;
            var cells = new List<int>();
            for (int i = goal; i != -1; i = came[i]) cells.Add(i);
            cells.Reverse();
            // string pulling
            var pts = new List<Vector2>();
            int anchor = 0;
            for (int k = 2; k < cells.Count; k++)
            {
                if (!LineWalkable(cells[anchor], cells[k], staff))
                {
                    pts.Add(CellCenter(cells[k - 1]));
                    anchor = k - 1;
                }
            }
            pts.Add(goalOff ? sb.Value : new Vector2(bx, bz));
            if (startOff) pts.Insert(0, sa.Value);
            return pts;
        }

        readonly List<long> near = new List<long>(512);
        static readonly RaycastHit[] rayHits = new RaycastHit[16];

        /// <summary>The nearest walkable cell centre to (x, z) that is reachable in a straight line without passing
        /// through a wall, a counter or a locked door (the plain nearest one can be behind a thin wall); null when
        /// there is no walkable cell nearby.</summary>
        Vector2? NearestOnThisSide(float x, float z, bool staff, float maxR)
        {
            int cx0 = Mathf.FloorToInt((x - X0) / CELL), cz0 = Mathf.FloorToInt((z - Z0) / CELL);
            int R = Mathf.CeilToInt(maxR / CELL);
            near.Clear();
            for (int dz = -R; dz <= R; dz++)
                for (int dx = -R; dx <= R; dx++)
                {
                    int cx = cx0 + dx, cz = cz0 + dz;
                    if (cx < 0 || cz < 0 || cx >= W || cz >= H) continue;
                    int i = cz * W + cx;
                    if (Passable(i, staff)) near.Add(((long)(dx * dx + dz * dz) << 32) | (uint)i);
                }
            if (near.Count == 0) return null;
            near.Sort();
            for (int k = 0; k < near.Count && k < 24; k++)
            {
                var c = CellCenter((int)(near[k] & 0xffffffff));
                if (!SolidBetween(x, z, c.x, c.y)) return c;
            }
            return CellCenter((int)(near[0] & 0xffffffff));
        }

        /// <summary>True when a wall, a piece of furniture or a locked door is in the way at hip height.</summary>
        bool SolidBetween(float ax, float az, float bx, float bz)
        {
            var from = WS.U(ax, 0.8f, az);
            var d = WS.U(bx, 0.8f, bz) - from;
            float len = d.magnitude;
            if (len < 1e-3f) return false;
            int n = Physics.RaycastNonAlloc(from, d / len, rayHits, len, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = rayHits[i].collider;
                if (c == null || c is CharacterController || c.attachedRigidbody != null) continue;
                if (store != null && store.IsDoorBlocker(c, out bool locked) && !locked) continue;
                return true;
            }
            return false;
        }

        static float H_(int i, int gx, int gz)
        {
            int dx = Mathf.Abs(i % W - gx), dz = Mathf.Abs(i / W - gz);
            return dx + dz + (1.4142f - 2f) * Mathf.Min(dx, dz);
        }

        void Push(int i)
        {
            heap.Add(i);
            int k = heap.Count - 1;
            while (k > 0)
            {
                int p = (k - 1) >> 1;
                if (f[heap[p]] <= f[heap[k]]) break;
                (heap[p], heap[k]) = (heap[k], heap[p]);
                k = p;
            }
        }

        int Pop()
        {
            int top = heap[0];
            int last = heap[heap.Count - 1];
            heap.RemoveAt(heap.Count - 1);
            if (heap.Count > 0)
            {
                heap[0] = last;
                int k = 0;
                for (;;)
                {
                    int l = k * 2 + 1, r = l + 1, m = k;
                    if (l < heap.Count && f[heap[l]] < f[heap[m]]) m = l;
                    if (r < heap.Count && f[heap[r]] < f[heap[m]]) m = r;
                    if (m == k) break;
                    (heap[m], heap[k]) = (heap[k], heap[m]);
                    k = m;
                }
            }
            return top;
        }

        bool LineWalkable(int a, int b, bool staff)
        {
            int x0 = a % W, z0 = a / W;
            int x1 = b % W, z1 = b / W;
            int dx = Mathf.Abs(x1 - x0), dz = Mathf.Abs(z1 - z0);
            int sx = x0 < x1 ? 1 : -1, sz = z0 < z1 ? 1 : -1;
            int err = dx - dz;
            for (;;)
            {
                if (!Passable(z0 * W + x0, staff)) return false;
                if (x0 == x1 && z0 == z1) return true;
                int e2 = 2 * err;
                if (e2 > -dz && e2 < dx)
                {
                    // diagonal step: both neighbours must be open
                    if (!Passable(z0 * W + x0 + sx, staff) || !Passable((z0 + sz) * W + x0, staff)) return false;
                }
                if (e2 > -dz) { err -= dz; x0 += sx; }
                if (e2 < dx) { err += dx; z0 += sz; }
            }
        }
    }
}
