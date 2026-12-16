// Web <-> Unity coordinates.
// The game logic keeps the web version's coordinates (right-handed: store front at z = 0, store at z < 0),
// so numbers can be ported 1:1. Unity is left-handed: position (x, y, z)web -> (x, y, -z)unity, yaw ry -> -ry.
// Rotation math is identical in both engines (same rotation matrices), so web-space matrices can be built with
// Unity's Matrix4x4/Quaternion and converted with S * M * S (S = mirror z).
using UnityEngine;

namespace Supermarket
{
    public static class WS
    {
        public static Vector3 U(float x, float y, float z) => new Vector3(x, y, -z);
        public static Vector3 U(Vector3 web) => new Vector3(web.x, web.y, -web.z);
        public static Vector3 FromU(Vector3 u) => new Vector3(u.x, u.y, -u.z);
        /// <summary>Unity rotation for a web yaw (radians).</summary>
        public static Quaternion Yaw(float ryRad) => Quaternion.Euler(0f, -ryRad * Mathf.Rad2Deg, 0f);
        /// <summary>Web yaw (radians) from a Unity Y rotation in degrees.</summary>
        public static float WebYaw(float unityYDeg) => -unityYDeg * Mathf.Deg2Rad;

        static readonly Matrix4x4 S = Matrix4x4.Scale(new Vector3(1, 1, -1));
        /// <summary>Converts a web-space transform matrix to Unity space.</summary>
        public static Matrix4x4 ToUnity(Matrix4x4 web) => S * web * S;
        /// <summary>Converts a web-space rotation to Unity space (mirror z: axis (x, y, -z), angle negated).</summary>
        public static Quaternion ToUnity(Quaternion web) => new Quaternion(-web.x, -web.y, web.z, web.w);

        // three.js rotation orders, built from the same per-axis rotations
        public static Quaternion Rx(float a) => Quaternion.AngleAxis(a * Mathf.Rad2Deg, Vector3.right);
        public static Quaternion Ry(float a) => Quaternion.AngleAxis(a * Mathf.Rad2Deg, Vector3.up);
        public static Quaternion Rz(float a) => Quaternion.AngleAxis(a * Mathf.Rad2Deg, Vector3.forward);
        /// <summary>three.js Euler order 'XYZ' (the default).</summary>
        public static Quaternion EulerXYZ(float x, float y, float z) => Rx(x) * Ry(y) * Rz(z);
        /// <summary>three.js Euler order 'YXZ'.</summary>
        public static Quaternion EulerYXZ(float x, float y, float z) => Ry(y) * Rx(x) * Rz(z);

        /// <summary>Web-space world matrix of a furniture item (position on the floor, yaw).</summary>
        public static Matrix4x4 FurnitureMatrix(float x, float z, float ry) => Matrix4x4.TRS(new Vector3(x, 0, z), Ry(ry), Vector3.one);

        /// <summary>Web-space point in a furniture item's local frame (like furniture.local() in the web game).</summary>
        public static Vector3 Local(float fx, float fz, float fry, float lx, float ly, float lz) =>
            FurnitureMatrix(fx, fz, fry).MultiplyPoint3x4(new Vector3(lx, ly, lz));
    }

    /// <summary>Seeded random numbers, same sequence as the web game's Rng (mulberry32).</summary>
    public class Rng
    {
        uint s;
        public Rng(double seed) { s = (uint)(long)seed; }
        public double Next()
        {
            unchecked
            {
                s += 0x6d2b79f5;
                uint t = s;
                t = (t ^ (t >> 15)) * (t | 1u);
                t ^= t + (t ^ (t >> 7)) * (t | 61u);
                return (t ^ (t >> 14)) / 4294967296.0;
            }
        }
        public float Range(float a, float b) => a + (b - a) * (float)Next();
        public int Int(int a, int b) => Mathf.FloorToInt(Range(a, b + 1));
        public T Pick<T>(T[] arr) => arr[Mathf.Min(arr.Length - 1, (int)(Next() * arr.Length))];
        public bool Chance(float p) => Next() < p;
    }
}
