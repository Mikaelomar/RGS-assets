// Body animation clips for the Rocketbox characters (Resources/Characters/anims.bytes).
// The clips were sampled from Microsoft Rocketbox animation FBX files by tools/rocketbox (three.js FBXLoader),
// so the values are in the FBX's right-handed space (centimetres). HumanAnimator converts them to Unity space.
//
// Format "RBAN" v1, little endian:
//   'RBAN' u32 version | u16 boneCount, boneCount x (u8 len, ascii name)
//   u8 skeletonCount, per skeleton: (u8 len, name) then per bone f32 pos[3], f32 quat[4]   (bind pose)
//   u16 clipCount, per clip: (u8 len, name) u8 flags(1 loop, 2 trimmed) f32 fps u16 frames f32 speed(m/s) f32 duration
//       u8 constant[boneCount], i16 quat[4] for every constant bone,
//       frames x (f32 root[3], i16 quat[4] for every animated bone)
using System.Collections.Generic;
using UnityEngine;

namespace Supermarket.Characters
{
    public sealed class RbClip
    {
        public string name;
        public bool loop, trimmed;
        public float fps, speed, duration;
        public int frames;
        public bool[] isConst;
        public Quaternion[] constQ;
        public int[] slot;      // bone -> index among animated bones, or -1
        public int animCount;
        public Vector3[] root;  // per frame, raw FBX space (cm)
        public short[] rot;     // frames * animCount * 4

        /// <summary>Playback length in seconds (a looping clip does not repeat its first frame at the end).</summary>
        public float Length => loop ? frames / fps : Mathf.Max(1, frames - 1) / fps;

        public void Frame(float t, out int i0, out int i1, out float a)
        {
            float f = t * fps;
            if (loop)
            {
                f %= frames;
                if (f < 0) f += frames;
                i0 = (int)f;
                if (i0 >= frames) i0 = frames - 1;
                i1 = i0 + 1 >= frames ? 0 : i0 + 1;
            }
            else
            {
                f = Mathf.Clamp(f, 0, frames - 1);
                i0 = (int)f;
                i1 = Mathf.Min(frames - 1, i0 + 1);
            }
            a = f - i0;
        }

        /// <summary>Bone rotation (raw space) between two frames.</summary>
        public Quaternion Rot(int bone, int i0, int i1, float a)
        {
            if (isConst[bone]) return constQ[bone];
            int k = slot[bone];
            int p = (i0 * animCount + k) * 4, q = (i1 * animCount + k) * 4;
            const float s = 1f / 32767f;
            float x0 = rot[p] * s, y0 = rot[p + 1] * s, z0 = rot[p + 2] * s, w0 = rot[p + 3] * s;
            float x1 = rot[q] * s, y1 = rot[q + 1] * s, z1 = rot[q + 2] * s, w1 = rot[q + 3] * s;
            if (x0 * x1 + y0 * y1 + z0 * z1 + w0 * w1 < 0) { x1 = -x1; y1 = -y1; z1 = -z1; w1 = -w1; }
            float x = x0 + (x1 - x0) * a, y = y0 + (y1 - y0) * a, z = z0 + (z1 - z0) * a, w = w0 + (w1 - w0) * a;
            float l = Mathf.Sqrt(x * x + y * y + z * z + w * w);
            if (l < 1e-6f) return Quaternion.identity;
            l = 1f / l;
            return new Quaternion(x * l, y * l, z * l, w * l);
        }

        public Vector3 Root(int i0, int i1, float a) => Vector3.LerpUnclamped(root[i0], root[i1], a);
    }

    public sealed class RbSkeleton
    {
        public string name;
        public Vector3[] pos;
        public Quaternion[] rot;
    }

    public sealed class RbAnimPack
    {
        public string[] bones;
        public readonly Dictionary<string, int> boneIndex = new Dictionary<string, int>();
        public readonly Dictionary<string, RbSkeleton> skeletons = new Dictionary<string, RbSkeleton>();
        public readonly Dictionary<string, RbClip> clips = new Dictionary<string, RbClip>();

        static RbAnimPack instance;
        static bool tried;

        /// <summary>The pack in Resources/Characters/anims.bytes (null if missing).</summary>
        public static RbAnimPack Instance
        {
            get
            {
                if (instance != null || tried) return instance;
                tried = true;
                var ta = Resources.Load<TextAsset>("Characters/anims");
                if (ta == null)
                {
                    Debug.LogError("Supermarket: Resources/Characters/anims.bytes is missing.");
                    return null;
                }
                instance = Parse(ta.bytes);
                return instance;
            }
        }

        public RbClip Clip(string name) => name != null && clips.TryGetValue(name, out var c) ? c : null;

        public static RbAnimPack Parse(byte[] data)
        {
            var r = new Reader(data);
            if (r.U8() != 'R' || r.U8() != 'B' || r.U8() != 'A' || r.U8() != 'N') throw new System.FormatException("not an RBAN pack");
            uint version = r.U32();
            if (version != 1) throw new System.FormatException("unsupported RBAN version " + version);
            var pack = new RbAnimPack();
            int nb = r.U16();
            pack.bones = new string[nb];
            for (int i = 0; i < nb; i++)
            {
                pack.bones[i] = r.Str();
                pack.boneIndex[pack.bones[i]] = i;
            }
            int ns = r.U8();
            for (int s = 0; s < ns; s++)
            {
                var sk = new RbSkeleton { name = r.Str(), pos = new Vector3[nb], rot = new Quaternion[nb] };
                for (int b = 0; b < nb; b++)
                {
                    sk.pos[b] = new Vector3(r.F32(), r.F32(), r.F32());
                    sk.rot[b] = new Quaternion(r.F32(), r.F32(), r.F32(), r.F32());
                }
                pack.skeletons[sk.name] = sk;
            }
            int nc = r.U16();
            for (int c = 0; c < nc; c++)
            {
                var clip = new RbClip { name = r.Str() };
                int flags = r.U8();
                clip.loop = (flags & 1) != 0;
                clip.trimmed = (flags & 2) != 0;
                clip.fps = r.F32();
                clip.frames = r.U16();
                clip.speed = r.F32();
                clip.duration = r.F32();
                clip.isConst = new bool[nb];
                clip.constQ = new Quaternion[nb];
                clip.slot = new int[nb];
                for (int b = 0; b < nb; b++) clip.isConst[b] = r.U8() == 1;
                const float s = 1f / 32767f;
                int k = 0;
                for (int b = 0; b < nb; b++)
                {
                    if (clip.isConst[b])
                    {
                        clip.constQ[b] = Normalize(new Quaternion(r.I16() * s, r.I16() * s, r.I16() * s, r.I16() * s));
                        clip.slot[b] = -1;
                    }
                    else clip.slot[b] = k++;
                }
                clip.animCount = k;
                clip.root = new Vector3[clip.frames];
                clip.rot = new short[clip.frames * k * 4];
                for (int f = 0; f < clip.frames; f++)
                {
                    clip.root[f] = new Vector3(r.F32(), r.F32(), r.F32());
                    int o = f * k * 4;
                    for (int j = 0; j < k * 4; j++) clip.rot[o + j] = r.I16();
                }
                pack.clips[clip.name] = clip;
            }
            return pack;
        }

        static Quaternion Normalize(Quaternion q)
        {
            float l = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
            return l < 1e-6f ? Quaternion.identity : new Quaternion(q.x / l, q.y / l, q.z / l, q.w / l);
        }

        sealed class Reader
        {
            readonly byte[] d;
            int o;
            public Reader(byte[] data) { d = data; }
            public int U8() => d[o++];
            public int U16() { int v = d[o] | (d[o + 1] << 8); o += 2; return v; }
            public short I16() { short v = (short)(d[o] | (d[o + 1] << 8)); o += 2; return v; }
            public uint U32() { uint v = (uint)(d[o] | (d[o + 1] << 8) | (d[o + 2] << 16) | (d[o + 3] << 24)); o += 4; return v; }
            public float F32() { float v = System.BitConverter.ToSingle(d, o); o += 4; return v; }
            public string Str()
            {
                int n = U8();
                var s = System.Text.Encoding.ASCII.GetString(d, o, n);
                o += n;
                return s;
            }
        }
    }

    /// <summary>How the Unity FBX importer mirrored the right-handed FBX space (detected from the bind pose).</summary>
    public enum RbMirror { X, Z, None }

    public static class RbSpace
    {
        public static Quaternion Rot(Quaternion q, RbMirror m)
        {
            switch (m)
            {
                case RbMirror.X: return new Quaternion(q.x, -q.y, -q.z, q.w);
                case RbMirror.Z: return new Quaternion(-q.x, -q.y, q.z, q.w);
                default: return q;
            }
        }

        public static Vector3 Pos(Vector3 p, RbMirror m)
        {
            switch (m)
            {
                case RbMirror.X: return new Vector3(-p.x, p.y, p.z);
                case RbMirror.Z: return new Vector3(p.x, p.y, -p.z);
                default: return p;
            }
        }

        /// <summary>Inverse of a unit quaternion.</summary>
        public static Quaternion Conj(Quaternion q) => new Quaternion(-q.x, -q.y, -q.z, q.w);

        static bool Missing(Quaternion q) => q.x == 0 && q.y == 0 && q.z == 0 && q.w == 0;

        /// <summary>Mean |dot| between the imported local rotations and the converted raw bind rotations (1 = identical).</summary>
        public static float Score(Quaternion[] unityLocal, Quaternion[] rawBind, RbMirror m)
        {
            float sum = 0;
            int n = 0;
            for (int i = 0; i < unityLocal.Length && i < rawBind.Length; i++)
            {
                if (Missing(unityLocal[i])) continue; // bone not in the model
                sum += Mathf.Abs(Quaternion.Dot(unityLocal[i], Rot(rawBind[i], m)));
                n++;
            }
            return n > 0 ? sum / n : 0;
        }

        /// <summary>Picks the mirror whose converted bind pose best matches the imported skeleton's local rotations.</summary>
        public static RbMirror Detect(Quaternion[] unityLocal, Quaternion[] rawBind, out float score)
        {
            var best = RbMirror.X;
            score = -1;
            foreach (RbMirror m in new[] { RbMirror.X, RbMirror.Z, RbMirror.None })
            {
                float s = Score(unityLocal, rawBind, m);
                if (s > score + 1e-4f) { score = s; best = m; }
            }
            return best;
        }

        /// <summary>Picks the mirror from the joint positions of the bind pose, which do not depend on how the
        /// importer oriented each bone's local frame. <paramref name="unityPos"/>: joints in the model's space
        /// (x = NaN for bones the model lacks); <paramref name="parent"/>: parent among the pack bones or -1.
        /// <paramref name="error"/> is the mean joint distance relative to the skeleton size (0 = identical).</summary>
        public static RbMirror DetectByPositions(Vector3[] unityPos, int[] parent, Vector3[] rawPos, Quaternion[] rawRot, out float error)
        {
            int nb = rawPos.Length;
            var wp = new Vector3[nb];
            var wr = new Quaternion[nb];
            var done = new bool[nb];
            for (int i = 0; i < nb; i++) RawWorld(i, parent, rawPos, rawRot, wp, wr, done, 0);
            var best = RbMirror.X;
            error = float.MaxValue;
            if (float.IsNaN(unityPos[0].x)) return best;
            float su = 0, sr = 0;
            for (int i = 1; i < nb; i++)
            {
                if (float.IsNaN(unityPos[i].x)) continue;
                su += (unityPos[i] - unityPos[0]).magnitude;
                sr += (wp[i] - wp[0]).magnitude;
            }
            if (su < 1e-6f || sr < 1e-6f) return best;
            float scale = su / sr;
            foreach (RbMirror m in new[] { RbMirror.X, RbMirror.Z, RbMirror.None })
            {
                float e = 0;
                for (int i = 1; i < nb; i++)
                {
                    if (float.IsNaN(unityPos[i].x)) continue;
                    e += ((unityPos[i] - unityPos[0]) - Pos(wp[i] - wp[0], m) * scale).magnitude;
                }
                e /= su;
                if (e < error - 1e-5f) { error = e; best = m; }
            }
            return best;
        }

        static void RawWorld(int i, int[] parent, Vector3[] lp, Quaternion[] lr, Vector3[] wp, Quaternion[] wr, bool[] done, int depth)
        {
            if (done[i]) return;
            done[i] = true;
            int p = parent[i];
            if (p < 0 || p == i || depth > 64)
            {
                wp[i] = lp[i];
                wr[i] = lr[i];
                return;
            }
            RawWorld(p, parent, lp, lr, wp, wr, done, depth + 1);
            wp[i] = wp[p] + wr[p] * lp[i];
            wr[i] = wr[p] * lr[i];
        }

        /// <summary>The importer may give bones other local frames than the FBX file has (pre-rotations, axis
        /// conversion). The bind pose is the same pose in both, so every bone's frame change follows from it:
        /// unityBind = C(parent)^-1 * raw * C(bone), so C(bone) = raw^-1 * C(parent) * unityBind, and a pose is
        /// converted with unity = parentInv * raw * corr. Returns how many bones differ by more than 2 degrees.</summary>
        public static int FrameCorrection(Quaternion[] unityBind, Quaternion[] rawBind, int[] parent, RbMirror m, out Quaternion[] corr, out Quaternion[] parentInv)
        {
            int nb = rawBind.Length;
            corr = new Quaternion[nb];
            parentInv = new Quaternion[nb];
            var done = new bool[nb];
            for (int i = 0; i < nb; i++) Correct(i, unityBind, rawBind, parent, m, corr, parentInv, done, 0);
            int changed = 0;
            for (int i = 0; i < nb; i++)
                if (!Missing(unityBind[i]) && Mathf.Abs(corr[i].w) < 0.99985f) changed++; // cos(1 degree)
            return changed;
        }

        static Quaternion Correct(int i, Quaternion[] unityBind, Quaternion[] rawBind, int[] parent, RbMirror m, Quaternion[] corr, Quaternion[] parentInv, bool[] done, int depth)
        {
            if (done[i]) return corr[i];
            done[i] = true;
            corr[i] = Quaternion.identity;
            parentInv[i] = Quaternion.identity;
            if (Missing(unityBind[i]) || depth > 64) return corr[i];
            var cp = parent[i] >= 0 && parent[i] != i ? Correct(parent[i], unityBind, rawBind, parent, m, corr, parentInv, done, depth + 1) : Quaternion.identity;
            var raw = Rot(rawBind[i], m);
            var c = Conj(raw) * cp * unityBind[i];
            float l = Mathf.Sqrt(c.x * c.x + c.y * c.y + c.z * c.z + c.w * c.w);
            corr[i] = l > 1e-6f ? new Quaternion(c.x / l, c.y / l, c.z / l, c.w / l) : Quaternion.identity;
            parentInv[i] = Conj(cp);
            return corr[i];
        }
    }
}
