// What a person carries: a shopping basket on the left arm, a shopping cart pushed in front, a shopping bag or a
// mop (cleaners), and the products lying in the basket or cart (port of Human.setProp / setPropItems in the web version).
// Lives on the character's root object, so it hides with the character.
using System.Collections.Generic;
using Supermarket.Characters;
using UnityEngine;

namespace Supermarket
{
    public enum PropKind { None, Basket, Cart, Bag, Mop }

    [DefaultExecutionOrder(200)] // LateUpdate after HumanAnimator: the prop follows this frame's pose
    public class CarriedProp : MonoBehaviour
    {
        public PropKind Kind { get; private set; }
        HumanAnimator human;
        Transform hand, propT, itemsT;
        Mesh itemsMesh;
        string itemsKey = "";
        // the cart is pushed in front while walking and left standing where it is while its owner stands still
        Vector3 cartPos;
        Quaternion cartRot;
        bool cartPlaced, onHandle;
        float stillT, mopT;
        /// <summary>A mop is swept from side to side while this is on.</summary>
        public bool mopping;

        static readonly Dictionary<string, Mesh> meshes = new Dictionary<string, Mesh>();
        static Material mat;

        public static CarriedProp Of(HumanAnimator h)
        {
            var c = h.GetComponent<CarriedProp>();
            if (c == null)
            {
                c = h.gameObject.AddComponent<CarriedProp>();
                c.human = h;
            }
            return c;
        }

        static Material Mat => mat != null ? mat : (mat = Mats.Lit("carried_prop", Color.white, null, null, 0.35f));

        /// <summary>Gives the person a prop (None takes it away). Colours are the web version's hex strings.</summary>
        public void Set(PropKind kind, string colorHex = null)
        {
            ClearItems();
            if (propT != null) Destroy(propT.gameObject);
            propT = null;
            Kind = PropKind.None;
            human.SetArms(null);
            if (kind == PropKind.None) return;
            hand = human.Bone("Bip01 L Hand");
            if (hand == null && kind != PropKind.Cart && kind != PropKind.Mop) return; // capsule fallback: nothing to hold it with
            var go = new GameObject(kind.ToString().ToLowerInvariant());
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = MeshFor(kind, colorHex);
            go.AddComponent<MeshRenderer>().sharedMaterial = Mat;
            propT = go.transform;
            Kind = kind;
            cartPlaced = false;
            onHandle = kind == PropKind.Cart;
            stillT = 0;
            mopping = false;
            // a cart is pushed and a mop held with both hands; a basket or a bag hangs from the left hand
            if (kind == PropKind.Cart || kind == PropKind.Mop) human.SetArms("work_table", ArmSide.Both, 0.4f);
            else human.SetArms("bag", ArmSide.Left);
            Follow(0);
        }

        void LateUpdate() => Follow(Time.deltaTime);

        void Follow(float dt)
        {
            if (propT == null) return;
            var root = transform;
            float sc = root.localScale.y;
            if (Kind == PropKind.Cart)
            {
                var want = root.position + root.forward * (0.36f * sc);
                if (!cartPlaced)
                {
                    cartPos = want;
                    cartRot = root.rotation;
                    cartPlaced = true;
                }
                else if (human.moveSpeed > 0.15f)
                {
                    float k = 1 - Mathf.Exp(-dt * 9);
                    cartPos = Vector3.Lerp(cartPos, want, k);
                    cartRot = Quaternion.Slerp(cartRot, root.rotation, k);
                }
                // hands on the handle while pushing; let go after standing still a moment (to reach a shelf, to pay)
                stillT = human.moveSpeed > 0.15f ? 0 : stillT + dt;
                bool grip = stillT < 0.4f;
                if (grip != onHandle)
                {
                    onHandle = grip;
                    human.SetArms(grip ? "work_table" : null, ArmSide.Both, 0.4f);
                }
                propT.SetPositionAndRotation(cartPos, cartRot);
                return;
            }
            if (Kind == PropKind.Mop)
            {
                // the handle in both hands in front of the chest, the head on the floor; swept while mopping
                float sway = 0;
                if (mopping)
                {
                    mopT += dt;
                    sway = Mathf.Sin(mopT * 5.2f) * 0.24f;
                }
                else mopT = 0;
                var grip = root.position + (Vector3.up * 0.98f + root.forward * 0.3f) * sc;
                var head = root.position + (root.forward * 0.82f + root.right * sway) * sc + Vector3.up * 0.02f;
                var dir = (grip - head).normalized;
                propT.SetPositionAndRotation(head, Quaternion.LookRotation(Vector3.Cross(root.right, dir), dir));
                return;
            }
            if (hand == null) return;
            // the grip is a few cm below the wrist; keep the prop a little away from the leg
            propT.SetPositionAndRotation(hand.position + (Vector3.down * 0.07f - root.right * 0.035f) * sc, root.rotation);
        }

        // ------------------------------------------------------------------ products in the basket or cart
        /// <summary>The products lying in the basket or cart (one merged mesh, one draw call).</summary>
        public void SetItems(IList<string> pids)
        {
            string key = Kind + ":" + (pids == null ? "" : string.Join(",", pids));
            if (key == itemsKey) return;
            ClearItems();
            itemsKey = key;
            if (propT == null || (Kind != PropKind.Basket && Kind != PropKind.Cart) || pids == null || pids.Count == 0) return;
            var stock = GameRoot.I != null ? GameRoot.I.stock : null;
            if (stock == null) return;
            bool cart = Kind == PropKind.Cart;
            // inside measurements in the prop's own (Unity) coordinates, see BasketMesh / CartMesh
            int cols = cart ? 3 : 2, rows = 4;
            float innerW = cart ? 0.44f : 0.23f, innerD = cart ? 0.72f : 0.36f;
            float floorY = cart ? 0.534f : -0.348f, hMax = cart ? 0.3f : 0.18f, zMid = cart ? 0.45f : 0f;
            float cellW = innerW / cols, cellD = innerD / rows;
            int perLayer = cols * rows;
            var parts = new List<CombineInstance>();
            for (int i = 0; i < pids.Count && i < perLayer * 2; i++)
            {
                var m = stock.ItemMesh(pids[i], true);
                if (m == null) continue;
                int layer = i / perLayer, k = i % perLayer;
                float cx = (k % cols + 0.5f) * cellW - innerW / 2;
                float cz = zMid + (k / cols + 0.5f) * cellD - innerD / 2;
                var b = m.bounds;
                var sz = b.size;
                float fit = Mathf.Min(1, cellW * 1.15f / Mathf.Max(0.01f, sz.x), cellD * 1.15f / Mathf.Max(0.01f, sz.z), hMax / Mathf.Max(0.01f, sz.y));
                float jitter = Mathf.Sin((i + 1) * 12.9898f) * 0.5f; // a stable small twist per place
                var rot = Quaternion.Euler(0, jitter * 0.6f * Mathf.Rad2Deg, layer > 0 ? 0.12f * jitter * Mathf.Rad2Deg : 0);
                // the bottom centre of the product goes to the cell
                var pos = new Vector3(cx, floorY + layer * 0.06f, cz) - rot * (new Vector3(b.center.x, b.min.y, b.center.z) * fit);
                parts.Add(new CombineInstance { mesh = m, transform = Matrix4x4.TRS(pos, rot, Vector3.one * fit) });
            }
            if (parts.Count == 0) return;
            itemsMesh = new Mesh { name = "basket_items" };
            itemsMesh.CombineMeshes(parts.ToArray(), true, true);
            var go = new GameObject("items");
            go.transform.SetParent(propT, false);
            go.AddComponent<MeshFilter>().sharedMesh = itemsMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = Mats.Product;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            itemsT = go.transform;
        }

        void ClearItems()
        {
            if (itemsT != null) Destroy(itemsT.gameObject);
            if (itemsMesh != null) Destroy(itemsMesh);
            itemsT = null;
            itemsMesh = null;
            itemsKey = "";
        }

        void OnDestroy()
        {
            if (itemsMesh != null) Destroy(itemsMesh);
        }

        // ------------------------------------------------------------------ meshes (shared, per colour)
        static Mesh MeshFor(PropKind kind, string hex)
        {
            string key = kind + (hex ?? "");
            if (meshes.TryGetValue(key, out var m) && m != null) return m;
            switch (kind)
            {
                case PropKind.Cart: m = CartMesh(hex); break;
                case PropKind.Bag: m = BagMesh(hex); break;
                case PropKind.Mop: m = MopMesh(); break;
                default: m = BasketMesh(hex); break;
            }
            meshes[key] = m;
            return m;
        }

        // The meshes are built in web coordinates (MeshBuild flips z), so "forward" for the cart is web −z.

        /// <summary>A plastic shopping basket: the handle bar is at the origin (in the hand), the basket hangs below it.</summary>
        static Mesh BasketMesh(string hex)
        {
            var red = Data.HexLinear(hex ?? "#c62828");
            var grey = Data.HexLinear("#9aa3a8");
            var mb = new MeshBuild();
            mb.BoxB(0.27f, 0.012f, 0.4f, red, 0, -0.36f, 0);
            mb.BoxB(0.012f, 0.21f, 0.4f, red, -0.129f, -0.36f, 0);
            mb.BoxB(0.012f, 0.21f, 0.4f, red, 0.129f, -0.36f, 0);
            mb.BoxB(0.27f, 0.21f, 0.012f, red, 0, -0.36f, -0.194f);
            mb.BoxB(0.27f, 0.21f, 0.012f, red, 0, -0.36f, 0.194f);
            mb.BoxB(0.014f, 0.14f, 0.014f, grey, 0, -0.15f, -0.15f);
            mb.BoxB(0.014f, 0.14f, 0.014f, grey, 0, -0.15f, 0.15f);
            mb.BoxB(0.02f, 0.02f, 0.32f, grey, 0, -0.02f, 0);
            return mb.ToMesh("basket");
        }

        /// <summary>A plastic carrier bag; a white bag gets the store's red stripe, a coloured bag a white one.</summary>
        static Mesh BagMesh(string hex)
        {
            bool white = string.IsNullOrEmpty(hex) || hex.ToLowerInvariant() == "#ffffff";
            var body = Data.HexLinear(white ? "#f2f2ee" : hex);
            var stripe = Data.HexLinear(white ? "#d32f2f" : "#f2f2ee");
            var bb = new MeshBuild();
            bb.BoxB(0.13f, 0.30f, 0.28f, body, 0, -0.44f, 0);
            bb.BoxB(0.134f, 0.05f, 0.284f, stripe, 0, -0.31f, 0);
            bb.BoxB(0.012f, 0.13f, 0.012f, body, 0, -0.14f, -0.07f);
            bb.BoxB(0.012f, 0.13f, 0.012f, body, 0, -0.14f, 0.07f);
            bb.BoxB(0.014f, 0.014f, 0.16f, body, 0, -0.02f, 0);
            return bb.ToMesh("shopping_bag");
        }

        static Mesh mopMesh;

        /// <summary>A floor mop: the head at the origin, the handle along +y (shared mesh).</summary>
        public static Mesh MopMesh()
        {
            if (mopMesh != null) return mopMesh;
            var stick = Data.HexLinear("#c9ced2");
            var grip = Data.HexLinear("#1565c0");
            var head = Data.HexLinear("#e9e4d6");
            var mb = new MeshBuild();
            mb.BoxB(0.42f, 0.035f, 0.11f, head, 0, 0, 0);
            mb.BoxB(0.07f, 0.03f, 0.05f, grip, 0, 0.035f, 0);
            mb.Cyl(0.012f, 1.2f, stick, new Vector3(0, 0.065f + 0.6f, 0), Vector3.up, 8);
            mb.Cyl(0.016f, 0.16f, grip, new Vector3(0, 1.18f, 0), Vector3.up, 8);
            mopMesh = mb.ToMesh("mop");
            return mopMesh;
        }

        /// <summary>A wire shopping cart: the handle at the origin, the basket in front of it (web −z), a tray
        /// below and four castors.</summary>
        static Mesh CartMesh(string hex)
        {
            var wire = Data.HexLinear("#b9c1c7");
            var dark = Data.HexLinear("#2b2f33");
            var handle = Data.HexLinear(hex ?? "#c62828");
            const float w = 0.5f, z0 = 0.06f, z1 = 0.84f, yb = 0.52f, yt = 0.92f, t = 0.014f;
            float zc = -(z0 + z1) / 2, d = z1 - z0, h = yt - yb;
            var mb = new MeshBuild();
            // basket floor and the four top rails
            mb.BoxB(w, t, d, wire, 0, yb, zc);
            mb.Box(t, t, d, wire, -w / 2, yt, zc);
            mb.Box(t, t, d, wire, w / 2, yt, zc);
            mb.Box(w, t, t, wire, 0, yt, -z0);
            mb.Box(w, t, t, wire, 0, yt, -z1);
            // a middle rail all round
            float ym = (yb + yt) / 2;
            mb.Box(t * 0.7f, t * 0.7f, d, wire, -w / 2, ym, zc);
            mb.Box(t * 0.7f, t * 0.7f, d, wire, w / 2, ym, zc);
            mb.Box(w, t * 0.7f, t * 0.7f, wire, 0, ym, -z0);
            mb.Box(w, t * 0.7f, t * 0.7f, wire, 0, ym, -z1);
            // vertical wires on the sides, the back and the front
            for (int i = 0; i <= 8; i++)
            {
                float z = -z0 - d * i / 8f;
                mb.BoxB(t * 0.6f, h, t * 0.6f, wire, -w / 2, yb, z);
                mb.BoxB(t * 0.6f, h, t * 0.6f, wire, w / 2, yb, z);
            }
            for (int i = 1; i < 6; i++)
            {
                float x = -w / 2 + w * i / 6f;
                mb.BoxB(t * 0.6f, h, t * 0.6f, wire, x, yb, -z0);
                mb.BoxB(t * 0.6f, h, t * 0.6f, wire, x, yb, -z1);
            }
            // the handle with its two arms to the basket
            mb.Box(0.56f, 0.034f, 0.034f, handle, 0, 1.0f, 0);
            mb.Box(0.02f, 0.11f, 0.02f, wire, -w / 2 + 0.01f, (1.0f + yt) / 2, -z0 * 0.5f);
            mb.Box(0.02f, 0.11f, 0.02f, wire, w / 2 - 0.01f, (1.0f + yt) / 2, -z0 * 0.5f);
            // chassis: two posts down from the basket, two long rails and the tray
            mb.BoxB(0.025f, yb - 0.09f, 0.025f, wire, -w / 2 + 0.03f, 0.09f, -z0 - 0.04f);
            mb.BoxB(0.025f, yb - 0.09f, 0.025f, wire, w / 2 - 0.03f, 0.09f, -z0 - 0.04f);
            mb.Box(0.025f, 0.025f, z1 - 0.1f, wire, -w / 2 + 0.04f, 0.1f, -(z1 + 0.1f) / 2);
            mb.Box(0.025f, 0.025f, z1 - 0.1f, wire, w / 2 - 0.04f, 0.1f, -(z1 + 0.1f) / 2);
            mb.BoxB(w - 0.08f, 0.012f, 0.6f, wire, 0, 0.16f, -0.46f);
            // castors
            foreach (float zz in new[] { -0.13f, -z1 + 0.05f })
                foreach (float xx in new[] { -w / 2 + 0.04f, w / 2 - 0.04f })
                {
                    mb.Cyl(0.05f, 0.03f, dark, new Vector3(xx, 0.05f, zz), Vector3.right, 10);
                    mb.BoxB(0.02f, 0.05f, 0.02f, wire, xx, 0.05f, zz);
                }
            return mb.ToMesh("shopping_cart");
        }
    }
}
