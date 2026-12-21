// Placed furniture: models from WebExport/furniture.bytes (parts solid / metal / glass / glow), colliders,
// and the shelf slots whose stock is drawn by StockSystem (port of game/Furniture.ts + the slot side of Shelves.ts).
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Supermarket
{
    public class SlotRT
    {
        public int index;
        public SlotDef def;
        public Matrix4x4 local;   // slot frame in the furniture frame (web space)
        public Matrix4x4 world;   // slot frame in the world (web space)
        public Vector3 centerWeb; // middle of the slot volume
        public Vector3 accessWeb; // where a person stands to reach the slot
        public float face;        // web yaw of a person facing the slot
        public StockView view;
    }

    public class FurnRT
    {
        public FurnState s;
        public FurnDef def;
        public Transform root;
        public Matrix4x4 world; // web space
        public SlotRT[] slots = new SlotRT[0];
        public MeshRenderer glow;
        public BoxCollider collider;
        public bool hidden;
    }

    public class FurnitureSystem : MonoBehaviour
    {
        static readonly string[] Parts = { "solid", "metal", "glass", "glow" };
        static readonly Color GlowOn = Color.white, GlowDim = new Color(0.25f, 0.25f, 0.25f);

        MeshPack pack;
        StockSystem stock;
        public readonly Dictionary<int, FurnRT> items = new Dictionary<int, FurnRT>();
        public bool powerOn = true;
        MaterialPropertyBlock mpb;

        public static FurnitureSystem Create(Transform parent, StockSystem stock)
        {
            var go = new GameObject("Furniture");
            go.transform.SetParent(parent, false);
            var f = go.AddComponent<FurnitureSystem>();
            f.pack = MeshPack.Load("WebExport/furniture");
            f.stock = stock;
            f.mpb = new MaterialPropertyBlock();
            return f;
        }

        static Material PartMat(string part)
        {
            switch (part)
            {
                case "metal": return Mats.FurnMetal;
                case "glass": return Mats.FurnGlass;
                case "glow": return Mats.FurnGlow;
                default: return Mats.FurnSolid;
            }
        }

        public static Matrix4x4 WebMatrix(FurnState s) => Matrix4x4.TRS(new Vector3(s.x, Data.layout.FLOOR_Y, s.z), WS.Ry(s.ry), Vector3.one);

        /// <summary>World footprint (web x0, z0, x1, z1) for a rotation that is a multiple of 90 degrees.</summary>
        public static Vector4 Footprint(FurnDef def, float x, float z, float ry)
        {
            bool q = (Mathf.RoundToInt(ry / (Mathf.PI / 2)) & 1) == 1;
            float hw = (q ? def.sizeD : def.sizeW) / 2, hd = (q ? def.sizeW : def.sizeD) / 2;
            return new Vector4(x - hw, z - hd, x + hw, z + hd);
        }

        public FurnRT Add(FurnState s)
        {
            if (!Data.furnMap.TryGetValue(s.id, out var def))
            {
                Debug.LogWarning("Supermarket: unknown furniture " + s.id);
                return null;
            }
            var rt = new FurnRT { s = s, def = def };
            var go = new GameObject(def.id + "_" + s.uid);
            go.transform.SetParent(transform, false);
            rt.root = go.transform;
            foreach (var part in Parts)
            {
                var mesh = pack.Get(def.id + "/" + part);
                if (mesh == null) continue;
                var pgo = new GameObject(part);
                pgo.transform.SetParent(rt.root, false);
                pgo.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = pgo.AddComponent<MeshRenderer>();
                r.sharedMaterial = PartMat(part);
                bool opaque = part == "solid" || part == "metal";
                r.shadowCastingMode = opaque ? ShadowCastingMode.On : ShadowCastingMode.Off;
                r.receiveShadows = opaque;
                if (part == "glow") rt.glow = r;
            }
            bool tall = def.id == "whiteboard" || def.id == "tv" || def.id == "clock";
            if (!tall && def.id != "pallet")
            {
                rt.collider = go.AddComponent<BoxCollider>();
                const float shrink = 0.03f;
                rt.collider.size = new Vector3(Mathf.Max(0.05f, def.sizeW - shrink * 2), def.sizeH, Mathf.Max(0.05f, def.sizeD - shrink * 2));
                rt.collider.center = new Vector3(0, def.sizeH / 2, 0);
            }
            items[s.uid] = rt;
            Place(rt);
            return rt;
        }

        /// <summary>A see-through copy of a furniture model for the placement preview (no colliders, no shelves).</summary>
        public GameObject BuildGhost(FurnDef def, Material mat)
        {
            var go = new GameObject("ghost_" + def.id);
            go.transform.SetParent(transform, false);
            foreach (var part in Parts)
            {
                var mesh = pack.Get(def.id + "/" + part);
                if (mesh == null) continue;
                var pgo = new GameObject(part);
                pgo.transform.SetParent(go.transform, false);
                pgo.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = pgo.AddComponent<MeshRenderer>();
                r.sharedMaterial = mat;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
            // the footprint on the floor
            var mb = new MeshBuild();
            mb.Floor(-def.sizeW / 2, -def.sizeD / 2, def.sizeW / 2, def.sizeD / 2, 0.012f);
            mb.Spawn(go.transform, "footprint", mat, false, false);
            return go;
        }

        public void Remove(int uid)
        {
            if (!items.TryGetValue(uid, out var rt)) return;
            foreach (var sl in rt.slots) if (sl.view != null) stock.RemoveView(sl.view);
            Destroy(rt.root.gameObject);
            items.Remove(uid);
        }

        /// <summary>(Re)computes the transform and the slot frames after a move.</summary>
        public void Place(FurnRT rt)
        {
            var s = rt.s;
            rt.world = WebMatrix(s);
            rt.root.localPosition = WS.U(s.x, Data.layout.FLOOR_Y, s.z);
            rt.root.localRotation = WS.Yaw(s.ry);
            var defs = rt.def.slots;
            if (rt.slots.Length != defs.Length)
            {
                foreach (var sl in rt.slots) if (sl.view != null) stock.RemoveView(sl.view);
                rt.slots = new SlotRT[defs.Length];
                for (int i = 0; i < defs.Length; i++) rt.slots[i] = new SlotRT { index = i, def = defs[i] };
            }
            for (int i = 0; i < defs.Length; i++) SlotFrame(rt, rt.slots[i]);
            UpdateGlow(rt);
        }

        void SlotFrame(FurnRT rt, SlotRT slot)
        {
            var sd = slot.def;
            slot.local = Matrix4x4.TRS(new Vector3(sd.x, sd.y, sd.z), WS.EulerYXZ(sd.tilt, sd.ry, 0), Vector3.one);
            slot.world = rt.world * slot.local;
            slot.centerWeb = slot.world.MultiplyPoint3x4(new Vector3(0, sd.h / 2, 0));
            int side = Mathf.Cos(sd.ry) >= 0 ? 1 : -1;
            var access = rt.world.MultiplyPoint3x4(new Vector3(sd.x, 0, side * (rt.def.sizeD / 2 + 0.5f)));
            access.y = 0;
            slot.accessWeb = access;
            slot.face = rt.s.ry + (side > 0 ? 0 : Mathf.PI) + Mathf.PI;
            if (slot.view == null) slot.view = stock.CreateView(rt.root, slot.local);
            else
            {
                var u = WS.ToUnity(slot.local);
                slot.view.t.localPosition = u.GetColumn(3);
                slot.view.t.localRotation = u.rotation;
            }
            SyncSlot(rt, slot);
        }

        /// <summary>Redraws a slot's products from the saved stock.</summary>
        public void SyncSlot(FurnRT rt, SlotRT slot)
        {
            var st = rt.s.slots != null && slot.index < rt.s.slots.Count ? rt.s.slots[slot.index] : null;
            if (st == null || st.pid == null || st.count <= 0 || !Data.productMap.TryGetValue(st.pid, out var p))
            {
                stock.Set(slot.view, null, 0, null);
                return;
            }
            var sd = slot.def;
            stock.Set(slot.view, st.pid, st.count, StockLayout.Compute(sd.w, sd.d, sd.h, sd.layout, p, 40));
        }

        public void SetHidden(FurnRT rt, bool hidden)
        {
            rt.hidden = hidden;
            rt.root.gameObject.SetActive(!hidden);
        }

        public void UpdateGlow(FurnRT rt)
        {
            if (rt.glow == null) return;
            bool on = powerOn && !rt.s.broken;
            mpb.Clear();
            mpb.SetColor("_Color", on ? GlowOn : GlowDim);
            rt.glow.SetPropertyBlock(mpb);
        }

        public void SetPower(bool on)
        {
            powerOn = on;
            foreach (var rt in items.Values) UpdateGlow(rt);
        }

        /// <summary>Capacity of a slot for a product (shelves hold up to 40 items).</summary>
        public static int Capacity(SlotDef sd, ProductDef p) => StockLayout.Compute(sd.w, sd.d, sd.h, sd.layout, p, 40).capacity;
    }
}
