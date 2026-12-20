// Plays the Rocketbox body clips (RbAnimPack) on an imported Rocketbox character without Unity's Animator:
// a full-body layer with cross-fades, an optional arms overlay (carrying a basket while walking), walk speed
// matched to the movement speed, a head look-at, and distance / visibility based update throttling.
// The model's transforms are written in LateUpdate.
using UnityEngine;

namespace Supermarket.Characters
{
    /// <summary>Which arm(s) an arms overlay drives.</summary>
    public enum ArmSide { Both, Left, Right }

    [DefaultExecutionOrder(100)]
    public class HumanAnimator : MonoBehaviour
    {
        sealed class Layer
        {
            public RbClip clip;
            public string state;
            public float time, rate = 1;
            public bool frozen;
            public void CopyFrom(Layer o) { clip = o.clip; state = o.state; time = o.time; rate = o.rate; frozen = o.frozen; }
        }

        public RbAnimPack pack;
        /// <summary>"f" or "m": the clip set for the skeleton.</summary>
        public string gender = "f";
        /// <summary>Current movement speed in m/s (set by the agent every frame).</summary>
        public float moveSpeed;
        /// <summary>Idle state used when standing still after walking or after a one-shot.</summary>
        public string idleState = "idle";
        public RbMirror mirror = RbMirror.X;
        public float mirrorScore;

        Transform[] bones;
        // per-bone frame change between the FBX file and Unity's import (null when they match):
        // unityLocal = corrParentInv * raw * corr
        Quaternion[] corr, corrParentInv;
        Transform rootBone, head, neck;
        Vector3 rootBindRaw;
        float unitScale = 0.01f;
        bool ready;
        static bool[] armMaskL, armMaskR;

        readonly Layer cur = new Layer(), prev = new Layer();
        float fade = 1, fadeDur = 0.25f;
        string nextState;
        float oneShotEnd = -1;

        RbClip armsClip;
        float armsTime, armsWeight, armsTarget;
        bool armsFrozen;
        ArmSide armSide = ArmSide.Both;

        Vector3? lookTarget;
        float lookWeight;

        Renderer[] renderers;
        int frameSkip, frameCounter;
        static int instanceCounter;

        public string State => cur.state;
        /// <summary>Natural walking speed of this skeleton's walk clip (m/s).</summary>
        public float WalkSpeed { get { var c = Find("walk"); return c != null && c.speed > 0.1f ? c.speed : 1.1f; } }
        public float StateTime => cur.time;
        public bool Ready => ready;

        /// <summary>Binds the animator to a spawned Rocketbox model (any child of this object).</summary>
        public bool Init(Transform model, string genderPrefix)
        {
            pack = RbAnimPack.Instance;
            gender = genderPrefix == "m" ? "m" : "f";
            if (pack == null) return false;
            var all = model.GetComponentsInChildren<Transform>(true);
            var byName = new System.Collections.Generic.Dictionary<string, Transform>();
            foreach (var t in all)
            {
                var key = t.name.Replace('_', ' ');
                if (!byName.ContainsKey(key)) byName[key] = t;
            }
            int nb = pack.bones.Length;
            bones = new Transform[nb];
            var unityBind = new Quaternion[nb];
            int found = 0;
            for (int i = 0; i < nb; i++)
            {
                if (byName.TryGetValue(pack.bones[i], out var t))
                {
                    bones[i] = t;
                    unityBind[i] = t.localRotation;
                    found++;
                }
            }
            rootBone = bones[0];
            if (rootBone == null || found < nb / 2)
            {
                Debug.LogWarning("Supermarket: character " + model.name + " has no Rocketbox skeleton (" + found + "/" + nb + " bones).");
                return false;
            }
            if (!pack.skeletons.TryGetValue(gender, out var sk)) foreach (var s in pack.skeletons.Values) { sk = s; break; }
            // how the importer converted the right-handed FBX space: from the joint positions (they do not depend
            // on the bones' local frames), else from the local rotations
            var parent = new int[nb];
            var unityPos = new Vector3[nb];
            for (int i = 0; i < nb; i++)
            {
                parent[i] = -1;
                unityPos[i] = bones[i] != null ? model.InverseTransformPoint(bones[i].position) : new Vector3(float.NaN, 0, 0);
                if (bones[i] == null) continue;
                for (int j = 0; j < nb; j++) if (j != i && bones[j] != null && bones[j] == bones[i].parent) { parent[i] = j; break; }
            }
            var byPos = RbSpace.DetectByPositions(unityPos, parent, sk.pos, sk.rot, out float posError);
            mirror = posError < 0.05f ? byPos : RbSpace.Detect(unityBind, sk.rot, out _);
            mirrorScore = RbSpace.Score(unityBind, sk.rot, mirror);
            corr = corrParentInv = null;
            if (mirrorScore < 0.9995f)
            {
                int changed = RbSpace.FrameCorrection(unityBind, sk.rot, parent, mirror, out corr, out corrParentInv);
                Debug.Log($"Supermarket: {model.name}: {changed} bones have other local frames than the animation files (match {mirrorScore:0.0000}, {mirror}, joint error {posError:0.000}); poses are converted.");
            }
            if (posError > 0.05f) Debug.LogWarning($"Supermarket: {model.name} does not match the Rocketbox skeleton (joint error {posError:0.000}).");
            rootBindRaw = sk.pos[0];
            float rawLen = rootBindRaw.magnitude;
            float unityLen = rootBone.localPosition.magnitude;
            unitScale = rawLen > 1e-3f && unityLen > 1e-5f ? unityLen / rawLen : 0.01f;
            pack.boneIndex.TryGetValue("Bip01 Head", out int hi);
            pack.boneIndex.TryGetValue("Bip01 Neck", out int ni);
            head = bones[hi];
            neck = bones[ni];
            if (armMaskL == null || armMaskL.Length != nb)
            {
                armMaskL = new bool[nb];
                armMaskR = new bool[nb];
                for (int i = 0; i < nb; i++)
                {
                    var n = pack.bones[i];
                    bool arm = n.Contains("Clavicle") || n.Contains("UpperArm") || n.Contains("Forearm") || n.Contains(" Hand") || n.Contains("Finger");
                    armMaskL[i] = arm && n.StartsWith("Bip01 L ");
                    armMaskR[i] = arm && n.StartsWith("Bip01 R ");
                }
            }
            renderers = model.GetComponentsInChildren<Renderer>(true);
            frameCounter = instanceCounter++ % 3;
            ready = true;
            Play(idleState, 0);
            cur.time = Random.value * (cur.clip != null ? cur.clip.Length : 1);
            return true;
        }

        RbClip Find(string state)
        {
            if (pack == null || string.IsNullOrEmpty(state)) return null;
            return pack.Clip(gender + "_" + state) ?? pack.Clip((gender == "f" ? "m_" : "f_") + state);
        }

        static bool IsLocomotion(string state) => state == "walk" || state == "stroll";

        /// <summary>Cross-fades the full body to a state ("idle", "walk", "take", "work", ...).
        /// One-shot clips return to <paramref name="then"/> (or the idle state) after <paramref name="maxTime"/> seconds.</summary>
        public void Play(string state, float fadeTime = 0.25f, string then = null, float startTime = 0, float maxTime = -1)
        {
            var clip = Find(state);
            if (clip == null) return;
            if (fadeTime > 0 && cur.clip != null)
            {
                prev.CopyFrom(cur);
                fade = 0;
                fadeDur = fadeTime;
            }
            else fade = 1;
            cur.clip = clip;
            cur.state = state;
            cur.time = startTime;
            cur.rate = 1;
            cur.frozen = false;
            nextState = then;
            oneShotEnd = !clip.loop ? (maxTime > 0 ? Mathf.Min(maxTime, clip.Length) : clip.Length) : (maxTime > 0 ? maxTime : -1);
        }

        /// <summary>Plays a state unless it is already playing.</summary>
        public void Ensure(string state, float fadeTime = 0.25f)
        {
            if (cur.state != state) Play(state, fadeTime);
        }

        /// <summary>Walks while moving and stands in the idle state otherwise (call every frame with the speed).</summary>
        public void Locomote(float speed)
        {
            moveSpeed = speed;
            bool moving = speed > 0.12f;
            if (moving)
            {
                if (!IsLocomotion(cur.state)) Play(speed < 0.95f ? "stroll" : "walk", 0.22f);
                else if (cur.state == "stroll" && speed > 1.02f) SwitchGait("walk");
                else if (cur.state == "walk" && speed < 0.86f) SwitchGait("stroll");
            }
            else if (IsLocomotion(cur.state) && speed < 0.06f) Play(idleState, 0.3f);
        }

        /// <summary>Where a locomotion clip starts in the step cycle of the walk clip (measured from the foot positions:
        /// the male slow walk starts almost half a cycle later than the male walk).</summary>
        static float GaitOffset(RbClip c) => c != null && c.name == "m_stroll" ? 0.46f : 0f;

        /// <summary>Walk &lt;-&gt; stroll keeping the step phase so the feet do not cross during the blend.</summary>
        void SwitchGait(string state)
        {
            var clip = Find(state);
            if (clip == null || clip == cur.clip) return;
            float len = cur.clip.Length;
            float phase = (len > 0 ? Mathf.Repeat(cur.time, len) / len : 0) + GaitOffset(cur.clip) - GaitOffset(clip);
            Play(state, 0.35f);
            cur.time = Mathf.Repeat(phase, 1f) * clip.Length;
        }

        /// <summary>Arms overlay (e.g. "bag" to carry a basket) on one or both arms; null fades it out.
        /// holdAt >= 0 freezes the overlay at that time of the clip (a fixed grip, e.g. on a cart handle).</summary>
        public void SetArms(string state, ArmSide side = ArmSide.Both, float holdAt = -1)
        {
            if (string.IsNullOrEmpty(state)) { armsTarget = 0; return; }
            var clip = Find(state);
            if (clip == null) { armsTarget = 0; return; }
            if (clip != armsClip) { armsClip = clip; armsTime = Random.value * clip.Length; }
            armsFrozen = holdAt >= 0;
            if (armsFrozen) armsTime = Mathf.Min(holdAt, clip.Length);
            armSide = side;
            armsTarget = 1;
        }

        /// <summary>The model's bone with the Rocketbox name (e.g. "Bip01 L Hand"), or null.</summary>
        public Transform Bone(string name)
        {
            if (pack == null || bones == null || !pack.boneIndex.TryGetValue(name, out int i)) return null;
            return bones[i];
        }

        /// <summary>Turns the head towards a world point (null to look ahead).</summary>
        public void LookAt(Vector3? worldTarget) => lookTarget = worldTarget;

        bool Visible()
        {
            if (renderers == null) return true;
            foreach (var r in renderers) if (r != null && r.isVisible) return true;
            return false;
        }

        void Advance(Layer l, float dt)
        {
            if (l.clip == null || l.frozen) return;
            float rate = l.rate;
            // the clip's own speed is for a body of scale 1: taller people take longer steps
            if (IsLocomotion(l.state) && l.clip.speed > 0.05f) rate = Mathf.Clamp(moveSpeed / (l.clip.speed * Mathf.Max(0.5f, transform.localScale.y)), 0.55f, 1.8f);
            l.time += dt * rate;
        }

        void Update()
        {
            if (!ready || cur.clip == null) return;
            float dt = Time.deltaTime;
            Advance(cur, dt);
            if (fade < 1)
            {
                Advance(prev, dt);
                fade = Mathf.Min(1, fade + dt / Mathf.Max(0.01f, fadeDur));
            }
            // a trimmed loop jumps at its end: fade from the last pose into the start again
            if (cur.clip.loop && cur.clip.trimmed && cur.time >= cur.clip.Length)
            {
                prev.CopyFrom(cur);
                prev.time = cur.clip.Length - 0.001f;
                prev.frozen = true;
                fade = 0;
                fadeDur = 0.5f;
                cur.time -= cur.clip.Length;
            }
            if (oneShotEnd > 0 && cur.time >= oneShotEnd - 0.25f)
            {
                string next = string.IsNullOrEmpty(nextState) ? idleState : nextState;
                oneShotEnd = -1;
                Play(next, 0.3f);
            }
            armsWeight = Mathf.MoveTowards(armsWeight, armsTarget, dt * 3.5f);
            if (armsClip != null && !armsFrozen) armsTime += dt;
            lookWeight = Mathf.MoveTowards(lookWeight, lookTarget.HasValue ? 1 : 0, dt * 2.5f);
        }

        void LateUpdate()
        {
            if (!ready || cur.clip == null) return;
            // throttle far away characters, skip invisible ones
            var cam = Camera.main;
            if (cam != null)
            {
                float d2 = (cam.transform.position - transform.position).sqrMagnitude;
                frameSkip = d2 > 30 * 30 ? 3 : d2 > 14 * 14 ? 2 : 1;
            }
            frameCounter++;
            if (frameSkip > 1 && frameCounter % frameSkip != 0) return;
            if (!Visible()) return;
            Evaluate();
        }

        void Evaluate()
        {
            var c = cur.clip;
            c.Frame(cur.time, out int i0, out int i1, out float a);
            bool blending = fade < 1 && prev.clip != null;
            int j0 = 0, j1 = 0;
            float b = 0, w = 0;
            if (blending)
            {
                prev.clip.Frame(prev.time, out j0, out j1, out b);
                w = fade * fade * (3 - 2 * fade);
            }
            bool arms = armsWeight > 0.001f && armsClip != null;
            int k0 = 0, k1 = 0;
            float ka = 0;
            if (arms) armsClip.Frame(armsTime, out k0, out k1, out ka);
            float aw = armsWeight * armsWeight * (3 - 2 * armsWeight);
            for (int i = 0; i < bones.Length; i++)
            {
                var t = bones[i];
                if (t == null) continue;
                var q = c.Rot(i, i0, i1, a);
                if (blending) q = Quaternion.Slerp(prev.clip.Rot(i, j0, j1, b), q, w);
                if (arms && (armSide == ArmSide.Both ? armMaskL[i] || armMaskR[i] : armSide == ArmSide.Left ? armMaskL[i] : armMaskR[i]))
                    q = Quaternion.Slerp(q, armsClip.Rot(i, k0, k1, ka), aw);
                var lq = RbSpace.Rot(q, mirror);
                t.localRotation = corr == null ? lq : corrParentInv[i] * lq * corr[i];
            }
            var r = c.Root(i0, i1, a);
            if (blending) r = Vector3.Lerp(prev.clip.Root(j0, j1, b), r, w);
            rootBone.localPosition = RbSpace.Pos(r, mirror) * unitScale;
            if (lookWeight > 0.001f && head != null) ApplyLook();
        }

        Vector3 lastLook;

        void ApplyLook()
        {
            if (lookTarget.HasValue) lastLook = lookTarget.Value;
            var dir = lastLook - head.position;
            var ld = transform.InverseTransformDirection(dir);
            float yaw = Mathf.Atan2(ld.x, ld.z) * Mathf.Rad2Deg;
            float pitch = -Mathf.Atan2(ld.y, new Vector2(ld.x, ld.z).magnitude) * Mathf.Rad2Deg;
            // behind the character: do not twist the neck around
            float k = Mathf.InverseLerp(150, 100, Mathf.Abs(yaw));
            yaw = Mathf.Clamp(yaw, -65, 65);
            pitch = Mathf.Clamp(pitch, -25, 30);
            float w = lookWeight * lookWeight * (3 - 2 * lookWeight) * k;
            if (w <= 0.001f) return;
            var add = transform.rotation * Quaternion.Euler(pitch, yaw, 0) * Quaternion.Inverse(transform.rotation);
            if (neck != null) neck.rotation = Quaternion.Slerp(Quaternion.identity, add, 0.4f * w) * neck.rotation;
            head.rotation = Quaternion.Slerp(Quaternion.identity, add, 0.6f * w) * head.rotation;
        }
    }
}
