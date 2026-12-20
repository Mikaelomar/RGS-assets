// Shelf stock logic (port of game/Shelves.ts): placing and taking items, capacity, expiry, prices and
// promotions, and the price tags at the front of every shelf slot.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Supermarket
{
    /// <summary>A shelf slot of a placed piece of furniture.</summary>
    public class SlotRef
    {
        public FurnRT f;
        public SlotRT slot;
        public SlotStock Stock => f.s.slots != null && slot.index < f.s.slots.Count ? f.s.slots[slot.index] : null;
        public string Key => f.s.uid + ":" + slot.index;
        /// <summary>World AABB of the slot volume (web space).</summary>
        public Bounds WebBounds
        {
            get
            {
                var sd = slot.def;
                var b = new Bounds(slot.world.MultiplyPoint3x4(new Vector3(0, sd.h / 2, 0)), Vector3.zero);
                for (int i = 0; i < 8; i++)
                    b.Encapsulate(slot.world.MultiplyPoint3x4(new Vector3((i & 1) == 0 ? -sd.w / 2 : sd.w / 2, (i & 2) == 0 ? 0 : sd.h, (i & 4) == 0 ? -sd.d / 2 : sd.d / 2)));
                return b;
            }
        }
    }

    public class ShelfSystem : MonoBehaviour
    {
        GameRoot g;
        FurnitureSystem furn;
        public int day = 1;
        readonly Dictionary<string, SlotRef> refs = new Dictionary<string, SlotRef>();
        readonly Dictionary<string, TagView> tags = new Dictionary<string, TagView>();
        static Mesh tagMesh;
        Font font;

        class TagView { public GameObject go; public TextMesh text; public MeshRenderer bg; public string shown; }

        public static ShelfSystem Create(GameRoot g)
        {
            var go = new GameObject("Shelves");
            go.transform.SetParent(g.transform, false);
            var s = go.AddComponent<ShelfSystem>();
            s.g = g;
            s.furn = g.furniture;
            s.day = g.state.day;
            s.font = Mats.GetFont("LilitaOne");
            return s;
        }

        GameState S => g.state;

        // ------------------------------------------------------------------ slot registry
        /// <summary>Registers the slots of a furniture piece (after it was added or moved).</summary>
        public void Attach(FurnRT f)
        {
            if (f.s.slots == null) return;
            foreach (var sl in f.slots)
            {
                var r = new SlotRef { f = f, slot = sl };
                refs[r.Key] = r;
                Sync(r);
            }
        }

        public void Detach(FurnRT f)
        {
            foreach (var sl in f.slots)
            {
                string key = f.s.uid + ":" + sl.index;
                refs.Remove(key);
                if (tags.TryGetValue(key, out var t)) { if (t.go != null) Destroy(t.go); tags.Remove(key); }
            }
        }

        public void Clear()
        {
            foreach (var t in tags.Values) if (t.go != null) Destroy(t.go);
            tags.Clear();
            refs.Clear();
        }

        public IEnumerable<SlotRef> All => refs.Values;

        public SlotRef Find(FurnRT f, SlotRT sl) => refs.TryGetValue(f.s.uid + ":" + sl.index, out var r) ? r : null;

        // ------------------------------------------------------------------ prices
        public float PriceOf(string pid)
        {
            if (!Data.productMap.TryGetValue(pid, out var p)) return 0;
            float baseP = S.prices.TryGetValue(pid, out var v) ? v : p.price;
            float promo = S.promos.TryGetValue(pid, out var pr) ? pr : 0;
            return Mathf.Round(baseP * (1 - promo / 100f) * 100) / 100;
        }

        public void SetPrice(string pid, float price)
        {
            if (!Data.productMap.TryGetValue(pid, out var p)) return;
            S.prices[pid] = Mathf.Round(Mathf.Clamp(price, 0.05f, p.price * 5) * 100) / 100;
            RefreshTags(pid);
        }

        public void SetPromo(string pid, int percent)
        {
            if (percent <= 0) S.promos.Remove(pid);
            else S.promos[pid] = percent;
            RefreshTags(pid);
        }

        // ------------------------------------------------------------------ stock
        public int Capacity(SlotRef r, string pid)
        {
            if (!Data.productMap.TryGetValue(pid, out var p)) return 0;
            var sd = r.slot.def;
            return StockLayout.Compute(sd.w, sd.d, sd.h, sd.layout, p, 40).capacity;
        }

        public bool CanPlace(SlotRef r, string pid, out string reason)
        {
            reason = null;
            var p = Data.productMap[pid];
            var st = r.Stock;
            if (st == null) { reason = "This shelf can't hold products"; return false; }
            if (System.Array.IndexOf(p.display, r.slot.def.kind) < 0) { reason = $"{p.name} doesn't belong here"; return false; }
            if (r.f.s.broken && r.f.def.coolTarget.HasValue) { reason = "This cooler is broken"; return false; }
            if (st.pid != null && st.pid != pid && st.count > 0) { reason = $"Slot has {Data.productMap[st.pid].name}"; return false; }
            if (st.pid == pid && st.count >= Capacity(r, pid)) { reason = "Slot is full"; return false; }
            return true;
        }

        /// <summary>Places up to n items with an expiry day. Returns how many were placed.</summary>
        public int Place(SlotRef r, string pid, int n, float exp)
        {
            if (!CanPlace(r, pid, out _)) return 0;
            var st = r.Stock;
            if (st.pid != pid)
            {
                st.pid = pid;
                st.count = 0;
                st.batches.Clear();
            }
            int k = Mathf.Min(n, Capacity(r, pid) - st.count);
            if (k <= 0) return 0;
            st.count += k;
            var last = st.batches.Count > 0 ? st.batches[st.batches.Count - 1] : null;
            if (last != null && Mathf.Approximately(last.exp, exp)) last.n += k;
            else st.batches.Add(new Batch { n = k, exp = exp });
            Sync(r);
            return k;
        }

        /// <summary>Takes up to n items, oldest first. Returns the expiry days of the taken items.</summary>
        public List<float> Take(SlotRef r, int n)
        {
            var o = new List<float>();
            var st = r.Stock;
            while (n > 0 && st.count > 0 && st.batches.Count > 0)
            {
                var b = st.batches[0];
                b.n--;
                st.count--;
                o.Add(b.exp);
                if (b.n <= 0) st.batches.RemoveAt(0);
                n--;
            }
            if (st.batches.Count == 0) st.count = 0;
            Sync(r);
            return o;
        }

        public int ExpiredCount(SlotRef r)
        {
            int n = 0;
            var st = r.Stock;
            if (st == null) return 0;
            foreach (var b in st.batches) if (b.exp > 0 && b.exp < day) n += b.n;
            return n;
        }

        public int RemoveExpired(SlotRef r)
        {
            int n = ExpiredCount(r);
            if (n == 0) return 0;
            var st = r.Stock;
            st.batches.RemoveAll(b => b.exp > 0 && b.exp < day);
            int c = 0;
            foreach (var b in st.batches) c += b.n;
            st.count = c;
            Sync(r);
            return n;
        }

        /// <summary>Everything in the slot goes bad (a cooler was too warm for an hour).</summary>
        public void Spoil(SlotRef r)
        {
            var st = r.Stock;
            if (st == null) return;
            float bad = Mathf.Max(0.5f, day - 1);
            foreach (var b in st.batches) b.exp = Mathf.Min(b.exp > 0 ? b.exp : bad, bad);
            Sync(r);
        }

        /// <summary>Forgets the product of an empty slot (so another product can be placed there).</summary>
        public void ClearAssignment(SlotRef r)
        {
            var st = r.Stock;
            if (st == null || st.count > 0) return;
            st.pid = null;
            Sync(r);
        }

        public int ShelfCount(string pid)
        {
            int n = 0;
            foreach (var r in refs.Values) { var st = r.Stock; if (st != null && st.pid == pid) n += st.count; }
            return n;
        }

        /// <summary>Slots that hold the product right now.</summary>
        public List<SlotRef> SlotsWith(string pid)
        {
            var o = new List<SlotRef>();
            foreach (var r in refs.Values) { var st = r.Stock; if (st != null && st.pid == pid && st.count > 0 && !r.f.hidden) o.Add(r); }
            return o;
        }

        /// <summary>Slots assigned to the product (even empty, reserved ones).</summary>
        public List<SlotRef> AssignedSlots(string pid)
        {
            var o = new List<SlotRef>();
            foreach (var r in refs.Values) { var st = r.Stock; if (st != null && st.pid == pid) o.Add(r); }
            return o;
        }

        public HashSet<string> StockedProducts()
        {
            var o = new HashSet<string>();
            foreach (var r in refs.Values) { var st = r.Stock; if (st != null && st.pid != null && st.count > 0 && !r.f.hidden) o.Add(st.pid); }
            return o;
        }

        public void SetDay(int d)
        {
            day = d;
            foreach (var r in refs.Values) UpdateTag(r);
        }

        /// <summary>Redraws a slot (products and price tag) from its stock.</summary>
        public void Sync(SlotRef r)
        {
            var st = r.Stock;
            if (st != null && st.pid != null && st.count <= 0)
            {
                // keep the product assignment (the tag stays) so the slot is reserved until another product is placed
                st.count = 0;
                st.batches.Clear();
            }
            furn.SyncSlot(r.f, r.slot);
            UpdateTag(r);
        }

        public void RefreshTags(string pid = null)
        {
            foreach (var r in refs.Values)
            {
                var st = r.Stock;
                if (pid == null || (st != null && st.pid == pid)) UpdateTag(r);
            }
        }

        // ------------------------------------------------------------------ price tags
        static Mesh TagMesh()
        {
            if (tagMesh != null) return tagMesh;
            var b = new MeshBuild();
            // card 10 x 5 cm facing +z (web) with a red stripe on top; drawn in the tag's local frame
            b.Plane(0.1f, 0.05f, Color.white, 0, 0, 0);
            b.Plane(0.1f, 0.00625f, Data.HexLinear("#d32f2f"), 0, 0.025f - 0.003125f, 0.0005f);
            tagMesh = b.ToMesh("price_tag");
            return tagMesh;
        }

        void UpdateTag(SlotRef r)
        {
            var st = r.Stock;
            if (st == null || r.f.hidden) return;
            string key = r.Key;
            if (!tags.TryGetValue(key, out var t) || t.go == null)
            {
                t = new TagView();
                var go = new GameObject("price_tag");
                go.transform.SetParent(r.f.root, false);
                var sd = r.slot.def;
                var local = sd.layout == "pile"
                    ? Matrix4x4.Translate(new Vector3(0, sd.h * 0.6f, sd.d / 2 + 0.03f))
                    : Matrix4x4.Translate(new Vector3(-sd.w / 2 + 0.08f, -0.012f, sd.d / 2 + 0.03f));
                var u = WS.ToUnity(r.slot.local * local);
                go.transform.localPosition = u.GetColumn(3);
                go.transform.localRotation = u.rotation;
                go.AddComponent<MeshFilter>().sharedMesh = TagMesh();
                t.bg = go.AddComponent<MeshRenderer>();
                t.bg.shadowCastingMode = ShadowCastingMode.Off;
                var tgo = new GameObject("text");
                tgo.transform.SetParent(go.transform, false);
                tgo.transform.localPosition = new Vector3(0, -0.002f, -0.001f);
                t.text = tgo.AddComponent<TextMesh>();
                t.text.font = font;
                t.text.fontSize = 64;
                t.text.characterSize = 0.0032f;
                t.text.anchor = TextAnchor.MiddleCenter;
                t.text.alignment = TextAlignment.Center;
                t.text.richText = true;
                tgo.GetComponent<MeshRenderer>().sharedMaterial = Mats.Text(font);
                t.go = go;
                tags[key] = t;
            }
            string text, bg;
            Color fg = UiKit.Hex("#111111");
            if (st.pid == null || !Data.productMap.TryGetValue(st.pid, out var p))
            {
                text = "-";
                bg = "#e0e0e0";
            }
            else if (ExpiredCount(r) > 0)
            {
                text = "EXPIRED\n<size=26>Remove items!</size>";
                bg = "#d32f2f";
                fg = Color.white;
            }
            else
            {
                int promo = S.promos.TryGetValue(st.pid, out var pr) ? (int)pr : 0;
                string name = promo > 0 ? $"SALE -{promo}%" : p.name;
                if (name.Length > 18) name = name.Substring(0, 17) + ".";
                text = Util.Money(PriceOf(st.pid)) + "\n<size=24>" + name + "</size>";
                bg = promo > 0 ? "#ffd23f" : "#ffffff";
            }
            string shown = text + bg;
            if (t.shown == shown) return;
            t.shown = shown;
            t.text.text = text;
            t.text.color = fg;
            t.bg.sharedMaterial = Mats.Lit("price_tag_" + bg, UiKit.Hex(bg), null, null, 0.3f);
        }
    }
}
