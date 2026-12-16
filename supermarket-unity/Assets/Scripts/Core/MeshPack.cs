// Loads the binary mesh packs written by tools/export-unity.mjs (format 'SMSH' v1).
// Meshes are already in Unity's left-handed space (z mirrored, winding flipped).
using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

namespace Supermarket
{
    public class MeshPack
    {
        readonly Dictionary<string, Mesh> meshes = new Dictionary<string, Mesh>();
        public IEnumerable<string> Names => meshes.Keys;

        public Mesh Get(string name) => meshes.TryGetValue(name, out var m) ? m : null;

        public static MeshPack Load(string resource)
        {
            var pack = new MeshPack();
            var ta = Resources.Load<TextAsset>(resource);
            if (ta == null)
            {
                Debug.LogError("Supermarket: missing mesh pack " + resource);
                return pack;
            }
            byte[] b = ta.bytes;
            if (b.Length < 12 || b[0] != 'S' || b[1] != 'M' || b[2] != 'S' || b[3] != 'H')
            {
                Debug.LogError("Supermarket: bad mesh pack " + resource);
                return pack;
            }
            int o = 4;
            uint version = BitConverter.ToUInt32(b, o); o += 4;
            int count = (int)BitConverter.ToUInt32(b, o); o += 4;
            if (version != 1) Debug.LogWarning("Supermarket: mesh pack version " + version);
            for (int m = 0; m < count; m++)
            {
                int nameLen = BitConverter.ToUInt16(b, o); o += 2;
                string name = Encoding.UTF8.GetString(b, o, nameLen); o += nameLen;
                int vc = (int)BitConverter.ToUInt32(b, o); o += 4;
                int ic = (int)BitConverter.ToUInt32(b, o); o += 4;
                var pos = new Vector3[vc];
                var nrm = new Vector3[vc];
                var uv = new Vector2[vc];
                var col = new Color32[vc];
                for (int i = 0; i < vc; i++) { pos[i] = new Vector3(F(b, o), F(b, o + 4), F(b, o + 8)); o += 12; }
                for (int i = 0; i < vc; i++) { nrm[i] = new Vector3(F(b, o), F(b, o + 4), F(b, o + 8)); o += 12; }
                for (int i = 0; i < vc; i++) { uv[i] = new Vector2(F(b, o), F(b, o + 4)); o += 8; }
                for (int i = 0; i < vc; i++) { col[i] = new Color32(b[o], b[o + 1], b[o + 2], b[o + 3]); o += 4; }
                var idx = new int[ic];
                for (int i = 0; i < ic; i++) { idx[i] = (int)BitConverter.ToUInt32(b, o); o += 4; }
                var mesh = new Mesh { name = name };
                if (vc > 65535) mesh.indexFormat = IndexFormat.UInt32;
                mesh.vertices = pos;
                mesh.normals = nrm;
                mesh.uv = uv;
                mesh.colors32 = col;
                mesh.triangles = idx;
                mesh.RecalculateBounds();
                pack.meshes[name] = mesh;
            }
            return pack;
        }

        static float F(byte[] b, int o) => BitConverter.ToSingle(b, o);
    }
}
