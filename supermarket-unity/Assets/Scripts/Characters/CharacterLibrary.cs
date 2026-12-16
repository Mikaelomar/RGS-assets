// The realistic characters: Microsoft Rocketbox avatars (MIT License) in Resources/Characters/<id>/
// with textures converted for mobile (<part>_c colour, <part>_n normal, <part>_s specular) and listed in
// Resources/Characters/characters.json. Spawns a character with its materials and a HumanAnimator.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Supermarket.Characters
{
    public sealed class AvatarMat
    {
        public string name, part;
        public bool alpha, normal, spec, hide;
    }

    public sealed class AvatarDef
    {
        public string id, gender;
        public string[] roles;
        public float height;
        public readonly List<AvatarMat> mats = new List<AvatarMat>();
        public bool Has(string role) => System.Array.IndexOf(roles, role) >= 0;
    }

    public static class CharacterLibrary
    {
        public static readonly List<AvatarDef> avatars = new List<AvatarDef>();
        static readonly Dictionary<string, Material[]> matCache = new Dictionary<string, Material[]>();
        static Shader skin, hair;
        static Material hidden;
        static bool loaded;

        public static void Load()
        {
            if (loaded) return;
            loaded = true;
            var ta = Resources.Load<TextAsset>("Characters/characters");
            if (ta == null)
            {
                Debug.LogError("Supermarket: Resources/Characters/characters.json is missing.");
                return;
            }
            var root = JNode.Parse(ta.text);
            foreach (var a in root["avatars"].Items)
            {
                var def = new AvatarDef { id = a["id"].S(), gender = a["gender"].S("f"), roles = a["roles"].Strings(), height = a["height"].F(1.75f) };
                foreach (var m in a["mats"].Items)
                    def.mats.Add(new AvatarMat { name = m["name"].S(), part = m["part"].S(), alpha = m["alpha"].B(), normal = m["normal"].B(), spec = m["spec"].B(), hide = m["hide"].B() });
                avatars.Add(def);
            }
        }

        public static AvatarDef Get(string id)
        {
            Load();
            return avatars.Find(a => a.id == id);
        }

        /// <summary>A random avatar with the role (and gender, if given), avoiding the ids in <paramref name="avoid"/> when possible.</summary>
        public static AvatarDef Pick(string role, System.Random rng, string gender = null, ICollection<string> avoid = null)
        {
            Load();
            var all = avatars.FindAll(a => a.Has(role) && (gender == null || a.gender == gender));
            if (all.Count == 0) return null;
            if (avoid != null && avoid.Count > 0)
            {
                var fresh = all.FindAll(a => !avoid.Contains(a.id));
                if (fresh.Count > 0) all = fresh;
            }
            return all[rng.Next(all.Count)];
        }

        static void InitShaders()
        {
            if (skin != null) return;
            skin = Shader.Find("Supermarket/Character");
            hair = Shader.Find("Supermarket/CharacterHair");
            if (skin == null) { Debug.LogError("Supermarket: shader Supermarket/Character not found."); skin = Shader.Find("Standard"); }
            if (hair == null) { Debug.LogError("Supermarket: shader Supermarket/CharacterHair not found."); hair = Shader.Find("Legacy Shaders/Transparent/Cutout/Diffuse"); }
            hidden = new Material(hair) { name = "character_hidden" };
            hidden.SetFloat("_Cutoff", 2f);
        }

        static Texture2D Tex(string id, string name, bool required)
        {
            var t = Resources.Load<Texture2D>("Characters/" + id + "/" + name);
            if (t == null && required) Debug.LogWarning("Supermarket: character texture " + id + "/" + name + " not found");
            return t;
        }

        /// <summary>Materials in the order of the avatar's sub-meshes (shared by every instance of the avatar).</summary>
        public static Material[] Materials(AvatarDef def)
        {
            if (matCache.TryGetValue(def.id, out var cached)) return cached;
            InitShaders();
            var list = new Material[def.mats.Count];
            for (int i = 0; i < def.mats.Count; i++)
            {
                var m = def.mats[i];
                if (m.hide) { list[i] = hidden; continue; }
                Material mat;
                if (m.alpha)
                {
                    mat = new Material(hair) { name = def.id + "_" + m.part };
                    mat.SetTexture("_MainTex", Tex(def.id, m.part + "_c", true));
                    mat.SetFloat("_Cutoff", m.part == "glasses" ? 0.2f : 0.35f);
                    mat.SetFloat("_Smooth", m.part == "glasses" ? 0.8f : 0.3f);
                }
                else
                {
                    mat = new Material(skin) { name = def.id + "_" + m.part };
                    mat.SetTexture("_MainTex", Tex(def.id, m.part + "_c", true));
                    if (m.normal)
                    {
                        var n = Tex(def.id, m.part + "_n", false);
                        if (n != null) mat.SetTexture("_BumpMap", n);
                    }
                    if (m.spec)
                    {
                        var s = Tex(def.id, m.part + "_s", false);
                        if (s != null) mat.SetTexture("_SpecMap", s);
                    }
                    mat.SetFloat("_Smooth", m.part == "head" ? 0.62f : 0.42f);
                }
                mat.enableInstancing = false;
                list[i] = mat;
            }
            matCache[def.id] = list;
            return list;
        }

        /// <summary>Unity rotation that makes a character face the web yaw (the models face +Z, web geometry faces -Z).</summary>
        public static Quaternion FacingWebYaw(float webYaw) => Quaternion.Euler(0, 180f - webYaw * Mathf.Rad2Deg, 0);

        /// <summary>Instantiates the avatar under <paramref name="parent"/>. Returns the animator on the character's root object.</summary>
        public static HumanAnimator Spawn(AvatarDef def, Transform parent, string name = null)
        {
            var root = new GameObject(name ?? ("Human_" + (def != null ? def.id : "missing")));
            root.transform.SetParent(parent, false);
            var anim = root.AddComponent<HumanAnimator>();
            if (def == null) { Fallback(root.transform); return anim; }
            var prefab = Resources.Load<GameObject>("Characters/" + def.id + "/" + def.id);
            if (prefab == null)
            {
                Debug.LogError("Supermarket: character model Characters/" + def.id + " not found.");
                Fallback(root.transform);
                return anim;
            }
            var model = Object.Instantiate(prefab, root.transform, false);
            model.name = def.id;
            foreach (var a in model.GetComponentsInChildren<Animator>(true)) Object.Destroy(a);
            foreach (var l in model.GetComponentsInChildren<Light>(true)) Object.Destroy(l.gameObject);
            foreach (var c in model.GetComponentsInChildren<Camera>(true)) Object.Destroy(c.gameObject);
            var mats = Materials(def);
            foreach (var smr in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var cur = smr.sharedMaterials;
                var assigned = new Material[cur.Length];
                for (int i = 0; i < cur.Length; i++)
                {
                    Material pick = null;
                    string cn = cur[i] != null ? cur[i].name : "";
                    for (int k = 0; k < def.mats.Count; k++)
                        if (cn.StartsWith(def.mats[k].name, System.StringComparison.OrdinalIgnoreCase)) { pick = mats[k]; break; }
                    if (pick == null && i < mats.Length) pick = mats[i];
                    assigned[i] = pick ?? mats[0];
                }
                smr.sharedMaterials = assigned;
                smr.updateWhenOffscreen = false;
                smr.shadowCastingMode = ShadowCastingMode.On;
                smr.receiveShadows = true;
                smr.skinnedMotionVectors = false;
                smr.lightProbeUsage = LightProbeUsage.Off;
                smr.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
            }
            if (anim.Init(model.transform, def.gender))
            {
                // the FBX faces +Z after a mirror on X (or no mirror); a mirror on Z turns it around
                if (anim.mirror == RbMirror.Z) model.transform.localRotation = Quaternion.Euler(0, 180, 0) * model.transform.localRotation;
            }
            return anim;
        }

        /// <summary>A plain capsule person when the character assets are missing.</summary>
        static void Fallback(Transform root)
        {
            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            Object.Destroy(body.GetComponent<Collider>());
            body.transform.SetParent(root, false);
            body.transform.localPosition = new Vector3(0, 0.9f, 0);
            body.transform.localScale = new Vector3(0.45f, 0.9f, 0.3f);
        }
    }
}
