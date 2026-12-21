// Geometry builder that takes WEB coordinates (like the web game's Planar / GeoBuilder) and produces a Unity mesh.
// Quads are oriented automatically so their front face points along the given normal.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Supermarket
{
    public class MeshBuild
    {
        readonly List<Vector3> pos = new List<Vector3>();
        readonly List<Vector3> nor = new List<Vector3>();
        readonly List<Vector2> uv = new List<Vector2>();
        readonly List<Color32> col = new List<Color32>();
        readonly List<int> idx = new List<int>();
        public float uScale, vScale;

        public MeshBuild(float uScale = 1f, float vScale = 1f) { this.uScale = uScale; this.vScale = vScale; }
        public bool Empty => idx.Count == 0;

        /// <summary>One quad in web space. n = outward normal (web). Corner order is fixed up if needed.</summary>
        public void Quad(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 n, Vector2 t0, Vector2 t1, Vector2 t2, Vector2 t3, Color c)
        {
            if (Vector3.Dot(Vector3.Cross(p1 - p0, p2 - p0), n) < 0)
            {
                (p1, p3) = (p3, p1);
                (t1, t3) = (t3, t1);
            }
            int b = pos.Count;
            Color32 c32 = c;
            Vector3 nu = new Vector3(n.x, n.y, -n.z);
            pos.Add(WS.U(p0)); pos.Add(WS.U(p1)); pos.Add(WS.U(p2)); pos.Add(WS.U(p3));
            nor.Add(nu); nor.Add(nu); nor.Add(nu); nor.Add(nu);
            uv.Add(t0); uv.Add(t1); uv.Add(t2); uv.Add(t3);
            col.Add(c32); col.Add(c32); col.Add(c32); col.Add(c32);
            // three.js front = counter-clockwise; Unity front = clockwise after the z mirror -> reverse
            idx.Add(b); idx.Add(b + 2); idx.Add(b + 1);
            idx.Add(b); idx.Add(b + 3); idx.Add(b + 2);
        }

        /// <summary>Horizontal rectangle at height y, UV from world x/z (Planar.floor).</summary>
        public void Floor(float x0, float z0, float x1, float z1, float y, Color c)
        {
            Quad(new Vector3(x0, y, z1), new Vector3(x1, y, z1), new Vector3(x1, y, z0), new Vector3(x0, y, z0), Vector3.up,
                new Vector2(x0 / uScale, -z1 / vScale), new Vector2(x1 / uScale, -z1 / vScale), new Vector2(x1 / uScale, -z0 / vScale), new Vector2(x0 / uScale, -z0 / vScale), c);
        }

        public void Floor(float x0, float z0, float x1, float z1, float y) => Floor(x0, z0, x1, z1, y, Color.white);

        /// <summary>Ceiling (faces down) with UVs every 1.2 m.</summary>
        public void Ceiling(float x0, float z0, float x1, float z1, float y)
        {
            Quad(new Vector3(x0, y, z0), new Vector3(x1, y, z0), new Vector3(x1, y, z1), new Vector3(x0, y, z1), Vector3.down,
                new Vector2(x0 / 1.2f, z0 / 1.2f), new Vector2(x1 / 1.2f, z0 / 1.2f), new Vector2(x1 / 1.2f, z1 / 1.2f), new Vector2(x0 / 1.2f, z1 / 1.2f), Color.white);
        }

        /// <summary>Vertical rectangle from (ax,az) to (bx,bz), y0..y1, facing n (Planar.wall).</summary>
        public void Wall(float ax, float az, float bx, float bz, float y0, float y1, Vector3 n, Color c, float u0 = 0)
        {
            float len = Mathf.Sqrt((bx - ax) * (bx - ax) + (bz - az) * (bz - az));
            Quad(new Vector3(ax, y0, az), new Vector3(bx, y0, bz), new Vector3(bx, y1, bz), new Vector3(ax, y1, az), n,
                new Vector2(u0 / uScale, y0 / vScale), new Vector2((u0 + len) / uScale, y0 / vScale), new Vector2((u0 + len) / uScale, y1 / vScale), new Vector2(u0 / uScale, y1 / vScale), c);
        }

        /// <summary>Axis aligned box given by corners, all faces except the bottom (Planar.box).</summary>
        public void PBox(float x0, float y0, float z0, float x1, float y1, float z1, Color c)
        {
            Wall(x0, z1, x1, z1, y0, y1, Vector3.forward, c, x0);
            Wall(x1, z0, x0, z0, y0, y1, Vector3.back, c, -x1);
            Wall(x1, z1, x1, z0, y0, y1, Vector3.right, c, -z1);
            Wall(x0, z0, x0, z1, y0, y1, Vector3.left, c, z0);
            Floor(x0, z0, x1, z1, y1, c);
        }

        /// <summary>Centered box w x h x d at (x, y, z), rotated by ry around Y (GeoBuilder.box).</summary>
        public void Box(float w, float h, float d, Color c, float x, float y, float z, float ry = 0f) =>
            BoxQ(w, h, d, c, new Vector3(x, y, z), WS.Ry(ry));

        /// <summary>Centered box with any rotation (a web-space quaternion, e.g. WS.Rx(a) for GeoBuilder's rx).</summary>
        public void BoxQ(float w, float h, float d, Color c, Vector3 center, Quaternion q)
        {
            float hw = w / 2, hh = h / 2, hd = d / 2;
            Vector3 o = center;
            Vector3 P(float a, float b, float e) => o + q * new Vector3(a, b, e);
            Vector3 N(Vector3 v) => q * v;
            Vector2 a0 = new Vector2(0, 0), a1 = new Vector2(1, 0), a2 = new Vector2(1, 1), a3 = new Vector2(0, 1);
            Quad(P(-hw, -hh, hd), P(hw, -hh, hd), P(hw, hh, hd), P(-hw, hh, hd), N(Vector3.forward), a0, a1, a2, a3, c);
            Quad(P(hw, -hh, -hd), P(-hw, -hh, -hd), P(-hw, hh, -hd), P(hw, hh, -hd), N(Vector3.back), a0, a1, a2, a3, c);
            Quad(P(hw, -hh, hd), P(hw, -hh, -hd), P(hw, hh, -hd), P(hw, hh, hd), N(Vector3.right), a0, a1, a2, a3, c);
            Quad(P(-hw, -hh, -hd), P(-hw, -hh, hd), P(-hw, hh, hd), P(-hw, hh, -hd), N(Vector3.left), a0, a1, a2, a3, c);
            Quad(P(-hw, hh, hd), P(hw, hh, hd), P(hw, hh, -hd), P(-hw, hh, -hd), N(Vector3.up), a0, a1, a2, a3, c);
            Quad(P(-hw, -hh, -hd), P(hw, -hh, -hd), P(hw, -hh, hd), P(-hw, -hh, hd), N(Vector3.down), a0, a1, a2, a3, c);
        }

        /// <summary>Box standing on y (GeoBuilder.boxB).</summary>
        public void BoxB(float w, float h, float d, Color c, float x, float y, float z, float ry = 0f) => Box(w, h, d, c, x, y + h / 2, z, ry);

        /// <summary>Vertical plane w x h facing +z (web), centered at (x, y, z), optionally rotated (GeoBuilder.plane).</summary>
        public void Plane(float w, float h, Color c, float x, float y, float z, float ry = 0f)
        {
            float hw = w / 2, hh = h / 2;
            Quaternion q = WS.Ry(ry);
            Vector3 o = new Vector3(x, y, z);
            Quad(o + q * new Vector3(-hw, -hh, 0), o + q * new Vector3(hw, -hh, 0), o + q * new Vector3(hw, hh, 0), o + q * new Vector3(-hw, hh, 0), q * Vector3.forward,
                new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1), c);
        }

        /// <summary>Cylinder around a web-space axis through `center`, both ends capped.</summary>
        public void Cyl(float r, float len, Color c, Vector3 center, Vector3 axis, int seg = 12)
        {
            axis.Normalize();
            Vector3 u = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            Vector3 v = Vector3.Cross(axis, u);
            Vector3 a = center - axis * (len / 2), b = center + axis * (len / 2);
            var z = Vector2.zero;
            for (int i = 0; i < seg; i++)
            {
                float t0 = 2 * Mathf.PI * i / seg, t1 = 2 * Mathf.PI * (i + 1) / seg;
                Vector3 d0 = u * Mathf.Cos(t0) + v * Mathf.Sin(t0), d1 = u * Mathf.Cos(t1) + v * Mathf.Sin(t1);
                Quad(a + d0 * r, a + d1 * r, b + d1 * r, b + d0 * r, (d0 + d1).normalized, z, z, z, z, c);
                Quad(b, b + d0 * r, b + d1 * r, b + d1 * r, axis, z, z, z, z, c);
                Quad(a, a + d1 * r, a + d0 * r, a + d0 * r, -axis, z, z, z, z, c);
            }
        }

        /// <summary>A quad with its own normal per corner (smooth spheres and tori).</summary>
        void QuadSmooth(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 n0, Vector3 n1, Vector3 n2, Vector3 n3, Color c)
        {
            Vector3 n = n0 + n1 + n2 + n3;
            // the summed triangle normals also work for the degenerate quads at a sphere's poles
            if (Vector3.Dot(Vector3.Cross(p1 - p0, p2 - p0) + Vector3.Cross(p2 - p0, p3 - p0), n) < 0)
            {
                (p1, p3) = (p3, p1);
                (n1, n3) = (n3, n1);
            }
            int b = pos.Count;
            Color32 c32 = c;
            pos.Add(WS.U(p0)); pos.Add(WS.U(p1)); pos.Add(WS.U(p2)); pos.Add(WS.U(p3));
            nor.Add(new Vector3(n0.x, n0.y, -n0.z)); nor.Add(new Vector3(n1.x, n1.y, -n1.z));
            nor.Add(new Vector3(n2.x, n2.y, -n2.z)); nor.Add(new Vector3(n3.x, n3.y, -n3.z));
            var z = Vector2.zero;
            uv.Add(z); uv.Add(z); uv.Add(z); uv.Add(z);
            col.Add(c32); col.Add(c32); col.Add(c32); col.Add(c32);
            idx.Add(b); idx.Add(b + 2); idx.Add(b + 1);
            idx.Add(b); idx.Add(b + 3); idx.Add(b + 2);
        }

        /// <summary>UV sphere of radius r at (x, y, z), optionally squashed vertically by sy (GeoBuilder.sphere).</summary>
        public void Sphere(float r, Color c, float x, float y, float z, int ws = 8, int hs = 6, float sy = 1f)
        {
            var o = new Vector3(x, y, z);
            Vector3 Dir(int i, int j)
            {
                float th = Mathf.PI * i / hs, ph = 2 * Mathf.PI * j / ws;
                return new Vector3(Mathf.Sin(th) * Mathf.Cos(ph), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(ph));
            }
            Vector3 P(Vector3 d) => o + new Vector3(d.x * r, d.y * r * sy, d.z * r);
            Vector3 N(Vector3 d) => new Vector3(d.x, d.y / Mathf.Max(0.05f, sy), d.z).normalized;
            for (int i = 0; i < hs; i++)
                for (int j = 0; j < ws; j++)
                {
                    Vector3 d0 = Dir(i, j), d1 = Dir(i, j + 1), d2 = Dir(i + 1, j + 1), d3 = Dir(i + 1, j);
                    QuadSmooth(P(d0), P(d1), P(d2), P(d3), N(d0), N(d1), N(d2), N(d3), c);
                }
        }

        /// <summary>Torus in the XY plane (facing +z in web space) around (x, y, z) (GeoBuilder.torus).</summary>
        public void Torus(float radius, float tube, Color c, float x, float y, float z, int rs = 8, int ts = 18) =>
            TorusQ(radius, tube, c, new Vector3(x, y, z), Quaternion.identity, rs, ts);

        /// <summary>Torus turned by a web-space rotation (in the XY plane before turning).</summary>
        public void TorusQ(float radius, float tube, Color c, Vector3 center, Quaternion q, int rs = 8, int ts = 18)
        {
            var o = center;
            Vector3 N(int i, int j)
            {
                float u = 2 * Mathf.PI * i / ts, v = 2 * Mathf.PI * j / rs;
                return q * new Vector3(Mathf.Cos(v) * Mathf.Cos(u), Mathf.Cos(v) * Mathf.Sin(u), Mathf.Sin(v));
            }
            Vector3 P(int i, int j)
            {
                float u = 2 * Mathf.PI * i / ts, v = 2 * Mathf.PI * j / rs;
                float k = radius + tube * Mathf.Cos(v);
                return o + q * new Vector3(k * Mathf.Cos(u), k * Mathf.Sin(u), tube * Mathf.Sin(v));
            }
            for (int i = 0; i < ts; i++)
                for (int j = 0; j < rs; j++)
                    QuadSmooth(P(i, j), P(i + 1, j), P(i + 1, j + 1), P(i, j + 1), N(i, j), N(i + 1, j), N(i + 1, j + 1), N(i, j + 1), c);
        }

        public Mesh ToMesh(string name)
        {
            var m = new Mesh { name = name };
            if (pos.Count > 65535) m.indexFormat = IndexFormat.UInt32;
            m.SetVertices(pos);
            m.SetNormals(nor);
            m.SetUVs(0, uv);
            m.SetColors(col);
            m.SetTriangles(idx, 0);
            m.RecalculateBounds();
            m.RecalculateTangents(); // for the normal-mapped floors and bricks
            return m;
        }

        /// <summary>Adds the built mesh as a child object with the given material. Returns null when empty.</summary>
        public GameObject Spawn(Transform parent, string name, Material mat, bool castShadows = true, bool receiveShadows = true)
        {
            if (Empty) return null;
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = ToMesh(name);
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            r.receiveShadows = receiveShadows;
            return go;
        }
    }
}
