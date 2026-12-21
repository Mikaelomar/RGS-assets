// Checkouts (port of game/Checkout.ts): the queues at the registers and self-checkouts, the shopping on the belt,
// scanning, card and cash payments with change, coupons, product returns, receipts, the lane number lights and
// counting the register cash at the safe. The player works a register in first person (RegisterUi draws the
// screen, the card terminal and the cash drawer); cashier staff come with the staff system.
// Positions are in WEB space unless a name says otherwise.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Supermarket
{
    public enum CoPhase { Idle, Walk, Scan, Pay, Return }

    public class BeltItem
    {
        public GameObject go;
        public string pid;
        public float price;
        public bool scanned;
        /// <summary>Scan flight 0..1 (0 = lying on the belt).</summary>
        public float anim;
        /// <summary>Being put on the belt: below 0 waiting, 0..1 dropping, 1 on the belt.</summary>
        public float appear = 1;
        public Vector3 from, to; // web space, the bottom of the product
        public float lift;       // distance from the mesh origin down to its bottom (scaled)
        public bool Ready => appear >= 1 && !scanned;
    }

    public class ReceiptLine { public string name; public double price; }

    public class Receipt
    {
        public string store;
        public int day, lane;
        public readonly List<ReceiptLine> lines = new List<ReceiptLine>();
        public double total, cash;
        public bool card;
        public float age;
    }

    public class Counter
    {
        public FurnRT f;
        public readonly List<Customer> queue = new List<Customer>();
        public Customer serving;
        public readonly List<BeltItem> items = new List<BeltItem>();
        public CoPhase phase = CoPhase.Idle;
        public float timer;
        /// <summary>Uid of the cashier employee working here, -1 = none (the staff system assigns them).</summary>
        public int cashier = -1;
        public bool helpNeeded, self;
        public double scannedTotal, cashGiven;
        public int wrongTries;
        public readonly List<ReceiptLine> lines = new List<ReceiptLine>();
        public GameObject sign;
        public int signNo;
        /// <summary>The paying customer's gesture (unloading, tapping the card) runs until this reaches 0.</summary>
        public float poseT;

        public int Left
        {
            get
            {
                int n = 0;
                foreach (var i in items) if (!i.scanned) n++;
                return n;
            }
        }
    }

    public class CheckoutSystem
    {
        /// <summary>Bills and coins in the cash drawer.</summary>
        public static readonly double[] Denoms = { 100, 50, 20, 10, 5, 1, 0.25, 0.1, 0.05, 0.01 };
        static readonly string[] BagColors = { "#d32f2f", "#ffffff", "#1e88e5" };

        readonly GameRoot g;
        readonly Transform root;
        public readonly Dictionary<int, Counter> counters = new Dictionary<int, Counter>();
        /// <summary>The register the player is working (null while walking around).</summary>
        public Counter active;
        public bool PlayerAtRegister => active != null;
        public FurnRT ActiveCounter => active != null ? active.f : null;
        /// <summary>The player left the register after serving this many customers (a natural break for an ad).</summary>
        public event System.Action<int> RegisterLeft;
        int servedHere;
        float signT;

        // card terminal: 0 = type the amount and press OK, 1 = waiting for the card, 2 = approved
        public int posState;
        float chargeT;
        Customer chargeFor;
        /// <summary>The amount typed on the card terminal so far ("16.09"; empty = nothing yet).</summary>
        public string cardEntry = "";
        /// <summary>Seconds left of the "not quite" message after a wrong amount.</summary>
        public float cardWrongT;
        /// <summary>Bills and coins counted out as change so far (cents each).</summary>
        public readonly List<int> given = new List<int>();
        /// <summary>The bills and coins on the change panel, biggest first (no $100: the change is always less).</summary>
        public static readonly int[] ChangePieces = { 5000, 2000, 1000, 500, 100, 25, 10, 5, 1 };
        /// <summary>The last receipt printed at the player's register (drawn for a few seconds).</summary>
        public Receipt receipt;

        readonly List<Counter> tmp = new List<Counter>();
        readonly List<int> gone = new List<int>();
        readonly System.Random rng = new System.Random();
        static Mesh signMesh;
        static Font signFont;

        public CheckoutSystem(GameRoot root)
        {
            g = root;
            var go = new GameObject("Checkout");
            go.transform.SetParent(root.transform, false);
            this.root = go.transform;
        }

        GameState S => g.state;
        float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        bool Chance(float p) => rng.NextDouble() < p;
        static int Cents(double v) => (int)System.Math.Round(v * 100);

        Counter Get(FurnRT f)
        {
            if (!counters.TryGetValue(f.s.uid, out var c))
            {
                c = new Counter { f = f, self = f.def.interact == "selfcheckout" };
                counters[f.s.uid] = c;
            }
            c.f = f; // a moved counter is a new FurnRT
            return c;
        }

        public Counter CounterOf(FurnRT f) => f != null && counters.TryGetValue(f.s.uid, out var c) ? c : null;

        /// <summary>Follows the furniture: new registers get a counter, removed ones send their customers elsewhere.</summary>
        public void Sync()
        {
            foreach (var f in g.furniture.items.Values)
                if (f.def.interact == "checkout" || f.def.interact == "selfcheckout") Get(f);
            gone.Clear();
            foreach (var kv in counters) if (!g.furniture.items.ContainsKey(kv.Key)) gone.Add(kv.Key);
            if (gone.Count == 0) return;
            // remove the counters first: re-routing their customers calls PickCounter() -> Sync() again
            var waiting = new List<Customer>();
            foreach (int uid in gone)
            {
                var c = counters[uid];
                waiting.AddRange(c.queue);
                if (c.serving != null) waiting.Add(c.serving);
                ClearBelt(c);
                if (c.sign != null) Object.Destroy(c.sign);
                counters.Remove(uid);
                if (active == c) Leave();
            }
            foreach (var cu in waiting)
            {
                if (cu.removed) continue;
                cu.counter = null;
                g.customers.GoToCheckout(cu);
            }
        }

        /// <summary>Forgets every counter (another game was loaded).</summary>
        public void ClearAll()
        {
            if (active != null) Leave();
            foreach (var c in counters.Values)
            {
                ClearBelt(c);
                if (c.sign != null) Object.Destroy(c.sign);
            }
            counters.Clear();
            staffBlocked.Clear();
            receipt = null;
        }

        Vector3 Local(Counter c, float x, float y, float z) => c.f.world.MultiplyPoint3x4(new Vector3(x, y, z));
        static Vector3 Center(Counter c) => Interaction.FurnBounds(c.f).center;

        // ------------------------------------------------------------------ queues
        public int QueueLength(FurnRT f)
        {
            var c = CounterOf(f);
            return c != null ? c.queue.Count + (c.serving != null ? 1 : 0) : 0;
        }

        public bool SelfNeedsHelp(FurnRT f)
        {
            var c = CounterOf(f);
            return c != null && c.helpNeeded;
        }

        public bool HasWaiting(FurnRT f)
        {
            var c = CounterOf(f);
            return c != null && (c.queue.Count > 0 || c.serving != null);
        }

        public bool IsStaffed(Counter c)
        {
            if (c.f.s.broken) return false;
            if (c.self) return true;
            if (active == c) return true;
            var e = c.cashier >= 0 && g.staff != null ? g.staff.Get(c.cashier) : null;
            return e != null && e.OnDuty && e.atStation;
        }

        // ------------------------------------------------------------------ cashier employees
        /// <summary>The register a cashier coming on shift works at (null = none free).</summary>
        public FurnRT FreeCounterFor(int uid)
        {
            Sync();
            // the register the player works is taken: a cashier coming on shift picks another one
            foreach (var c in counters.Values) if (!c.self && c.cashier == uid && active != c && !c.f.s.broken && !c.f.hidden) return c.f;
            foreach (var c in counters.Values) if (c.cashier == uid && active == c) c.cashier = -1;
            foreach (var c in counters.Values)
                if (!c.self && c.cashier < 0 && !c.f.s.broken && !c.f.hidden && active != c && !staffBlocked.Contains(c.f.s.uid))
                {
                    c.cashier = uid;
                    return c.f;
                }
            return null;
        }

        public void ReleaseCashier(int uid)
        {
            foreach (var c in counters.Values) if (c.cashier == uid) c.cashier = -1;
        }

        readonly HashSet<int> staffBlocked = new HashSet<int>();

        /// <summary>A cashier could not get behind this register: tell the player once, use other registers.</summary>
        /// <summary>A register was moved (build mode): cashiers may try it again.</summary>
        public void Moved(FurnRT f)
        {
            if (f != null) staffBlocked.Remove(f.s.uid);
            Sync();
        }

        public void BlockForStaff(FurnRT f)
        {
            if (f == null || !staffBlocked.Add(f.s.uid)) return;
            foreach (var c in counters.Values) if (c.f == f) c.cashier = -1;
            Toasts.Show("A cashier can't get behind a register. Move it so there is room behind it.", ToastKind.Bad, 5, "🧾");
        }

        /// <summary>Where a cashier stands: the first free point behind the register (web space), or null.</summary>
        public Vector3? CashierSpotFor(FurnRT f)
        {
            var nav = g.people != null ? g.people.nav : null;
            float[,] tries = { { 0.85f, -0.85f }, { 0.85f, -0.75f }, { 0.6f, -0.85f }, { 1.05f, -0.8f }, { 0.85f, -1.0f }, { 0.35f, -0.85f } };
            for (int i = 0; i < tries.GetLength(0); i++)
            {
                var p = f.world.MultiplyPoint3x4(new Vector3(tries[i, 0], 0, tries[i, 1]));
                p.y = 0;
                if ((nav == null || nav.Walkable(p.x, p.z, true)) && g.store.IsIndoors(p.x, p.z)) return p;
            }
            return null;
        }

        /// <summary>A cashier employee scans and takes the payment (faster with more skill).</summary>
        void UpdateStaffed(Counter c, Customer cu, float dt)
        {
            var e = g.staff.Get(c.cashier);
            c.timer += dt * (e != null ? e.SpeedMul : 1);
            if (c.phase == CoPhase.Scan)
            {
                BeltItem next = null;
                foreach (var i in c.items) if (i.Ready) { next = i; break; }
                if (next != null && c.timer > 0.85f)
                {
                    c.timer = 0;
                    Scan(c, next);
                }
                else if (c.Left == 0 && c.items.Count > 0 && c.timer > 0.4f)
                {
                    c.phase = CoPhase.Pay;
                    ApplyCoupon(c);
                    c.timer = 0;
                }
            }
            else if (c.phase == CoPhase.Pay && c.timer > 2.2f) Complete(c, true, Chance(0.5f), true);
            // employees follow store policy: faulty and unopened goods are both refunded (good service)
            else if (c.phase == CoPhase.Return && c.timer > 2.8f) ProcessReturn(c, true, true);
        }

        /// <summary>Customers waiting at registers nobody works.</summary>
        public int WaitingCustomers()
        {
            int n = 0;
            foreach (var c in counters.Values) if (!c.self && !IsStaffed(c)) n += c.queue.Count + (c.serving != null ? 1 : 0);
            return n;
        }

        /// <summary>The checkout a customer joins: short queues first, staffed registers before empty ones.</summary>
        public FurnRT PickCounter(Customer cu)
        {
            Sync();
            Counter best = null;
            float bestScore = float.MaxValue;
            foreach (var c in counters.Values)
            {
                if (c.f.s.broken || c.f.hidden) continue;
                if (c.self && cu.basket.Count > 15) continue;
                if (c.self && cu.returnPid != null) continue; // returns need a cashier
                int len = c.queue.Count + (c.serving != null ? 1 : 0);
                float score = len;
                if (c.self) score = len * 1.6f + 0.8f + (c.helpNeeded ? 3 : 0);
                else if (!IsStaffed(c)) score += 2.5f;
                score += new Vector2(c.f.s.x - cu.Pos.x, c.f.s.z - cu.Pos.z).magnitude * 0.04f;
                if (score < bestScore) { bestScore = score; best = c; }
            }
            return best != null ? best.f : null;
        }

        public void Join(FurnRT f, Customer cu)
        {
            var c = Get(f);
            if (!c.queue.Contains(cu)) c.queue.Add(cu);
            LayoutQueue(c);
        }

        public void LeaveQueue(Customer cu)
        {
            foreach (var c in counters.Values)
            {
                int i = c.queue.IndexOf(cu);
                if (i >= 0)
                {
                    c.queue.RemoveAt(i);
                    LayoutQueue(c);
                }
                if (c.serving == cu)
                {
                    c.serving = null;
                    ClearBelt(c);
                    c.phase = CoPhase.Idle;
                    if (active == c) ResetPayment();
                }
            }
        }

        Vector3 Spot(Counter c, int k)
        {
            if (c.self) return Local(c, 0, 0, 0.75f + k * 0.85f);
            var q = Data.checkoutQueue0;
            return Local(c, q.x - k * 0.85f, 0, q.y);
        }

        Vector3 PaySpot(Counter c)
        {
            if (c.self) return Local(c, 0, 0, 0.62f);
            var p = Data.checkoutPay;
            return Local(c, p.x, 0, p.y);
        }

        void LayoutQueue(Counter c)
        {
            for (int i = 0; i < c.queue.Count; i++)
            {
                var cu = c.queue[i];
                var p = Spot(c, i + (c.self ? 1 : 0));
                cu.queueIdx = i;
                var d = cu.agent.Destination;
                if (!d.HasValue || (d.Value - new Vector2(p.x, p.z)).magnitude > 0.2f)
                {
                    if (!cu.agent.GoTo(p.x, p.z, g.people.nav)) cu.agent.WalkTo(p.x, p.z);
                }
            }
        }

        /// <summary>The yaw a queueing customer faces: towards the person in front (or the till).</summary>
        public float QueueFace(Customer cu)
        {
            var c = CounterOf(cu.counter);
            if (c == null) return cu.agent.yaw;
            int k = c.queue.IndexOf(cu);
            if (k < 0) return cu.agent.yaw;
            int sh = c.self ? 1 : 0;
            var from = Spot(c, k + sh);
            var to = k == 0 ? PaySpot(c) : Spot(c, k - 1 + sh);
            return Mathf.Atan2(to.x - from.x, to.z - from.z);
        }

        // ------------------------------------------------------------------ simulation
        public void Tick(float dt)
        {
            if (dt <= 0) return;
            signT -= dt;
            if (signT <= 0)
            {
                signT = 0.25f;
                Sync();
                UpdateSigns();
            }
            tmp.Clear();
            tmp.AddRange(counters.Values);
            foreach (var c in tmp) if (counters.ContainsKey(c.f.s.uid)) UpdateCounter(c, dt);
            AnimateBelt(dt);
            if (active != null) UpdatePlayerMode(dt);
            if (receipt != null)
            {
                receipt.age += dt;
                if (receipt.age > 3.3f) receipt = null;
            }
        }

        static void Pose(Customer cu, string state, float fade = 0.35f)
        {
            var h = cu.agent.human;
            if (h.State != state) h.Play(state, fade);
        }

        void UpdateCounter(Counter c, float dt)
        {
            // next customer
            if (c.serving == null && c.queue.Count > 0)
            {
                var first = c.queue[0];
                var s0 = Spot(c, c.self ? 1 : 0);
                if (first.agent.arrived || new Vector2(first.Pos.x - s0.x, first.Pos.z - s0.z).magnitude < 0.7f)
                {
                    c.queue.RemoveAt(0);
                    c.serving = first;
                    c.phase = CoPhase.Walk;
                    c.timer = 0;
                    c.lines.Clear();
                    c.scannedTotal = 0;
                    c.wrongTries = 0;
                    c.cashGiven = 0;
                    var p = PaySpot(c);
                    if (!first.agent.GoTo(p.x, p.z, g.people.nav)) first.agent.WalkTo(p.x, p.z);
                    first.SetState(CState.Counter);
                    LayoutQueue(c);
                    if (active == c) ResetPayment();
                }
            }
            var cu = c.serving;
            if (cu == null) return;
            cu.waitT += dt * (IsStaffed(c) ? 0.3f : 1);
            if (cu.waitT > cu.patience * 1.2f && c.phase != CoPhase.Pay)
            {
                cu.notes.Add("wait");
                cu.mood -= 25;
                cu.Think("😠", 3);
                c.serving = null;
                ClearBelt(c);
                c.phase = CoPhase.Idle;
                if (active == c) ResetPayment();
                g.customers.Abandon(cu);
                S.today.walkouts++;
                return;
            }
            if (c.phase == CoPhase.Walk)
            {
                if (cu.agent.arrived)
                {
                    cu.agent.faceYaw = c.f.s.ry + Mathf.PI;
                    if (cu.returnPid != null)
                    {
                        StartReturn(c, cu);
                        return;
                    }
                    PlaceBelt(c, cu);
                    c.phase = CoPhase.Scan;
                    c.timer = 0;
                    // unloading the basket onto the belt
                    Pose(cu, "work_table");
                    c.poseT = Mathf.Min(2.4f, 0.9f + c.items.Count * 0.12f);
                }
                return;
            }
            PoseServing(c, cu, dt);
            if (c.self) UpdateSelf(c, cu, dt);
            else if (active != c && c.cashier >= 0 && IsStaffed(c)) UpdateStaffed(c, cu, dt);
        }

        void PoseServing(Counter c, Customer cu, float dt)
        {
            c.poseT -= dt;
            if (!cu.agent.arrived) return;
            if (c.self)
            {
                Pose(cu, c.helpNeeded ? "wait" : "work_table");
                return;
            }
            if (c.phase == CoPhase.Return)
            {
                Pose(cu, "talk");
                return;
            }
            if (c.poseT > 0) return;
            Pose(cu, active == c ? "listen" : "wait", 0.5f);
        }

        void UpdateSelf(Counter c, Customer cu, float dt)
        {
            c.timer += dt;
            if (c.helpNeeded)
            {
                // a cashier on duty comes over after a while; otherwise the player has to help
                if (c.timer > 18 && g.staff != null && g.staff.AnyOnDuty("cashier"))
                {
                    c.helpNeeded = false;
                    c.timer = 0;
                    cu.Think("🙂");
                }
                return;
            }
            if (c.phase == CoPhase.Scan)
            {
                BeltItem next = null;
                foreach (var i in c.items) if (i.Ready) { next = i; break; }
                if (next != null && c.timer > 1.6f)
                {
                    c.timer = 0;
                    int scanned = c.items.Count - c.Left;
                    if (cu.needsHelp && scanned == c.items.Count / 2)
                    {
                        cu.needsHelp = false;
                        c.helpNeeded = true;
                        cu.Think("🙋");
                        GameAudio.Play("warn", Center(c), 0.6f);
                        Toasts.Show("A customer needs help at the self-checkout", ToastKind.Info, 3, "🙋");
                        return;
                    }
                    Scan(c, next);
                }
                else if (c.Left == 0 && c.timer > 0.5f)
                {
                    c.phase = CoPhase.Pay;
                    ApplyCoupon(c);
                    c.timer = 0;
                }
            }
            else if (c.phase == CoPhase.Pay && c.timer > 2.5f) Complete(c, true, false, true);
        }

        /// <summary>The player helps the customer stuck at a self-checkout.</summary>
        public void HelpSelf(FurnRT f)
        {
            var c = CounterOf(f);
            if (c == null || !c.helpNeeded) return;
            c.helpNeeded = false;
            c.timer = 0;
            var center = Center(c);
            GameAudio.Play("approved", center);
            g.interact.GainXP(3, center);
            if (c.serving != null) c.serving.Think("🙂");
        }

        // ------------------------------------------------------------------ the belt
        Vector3 BeltPos(Counter c, int i, int n)
        {
            if (c.self) return Local(c, -0.15f + (i % 3) * 0.12f, 1.06f, 0.18f - (i / 3) * 0.1f);
            const float len = 1.25f;
            float per = Mathf.Clamp(len / Mathf.Max(1, Mathf.CeilToInt(n / 2f)), 0.09f, 0.18f);
            int col = i / 2, row = i % 2;
            return Local(c, -1.2f + col * per, 0.885f, row == 1 ? -0.08f : 0.15f);
        }

        BeltItem MakeItem(Counter c, string pid, float price, Vector3 at, float yawJitter)
        {
            var mesh = g.stock.ItemMesh(pid);
            var go = new GameObject("belt_" + pid);
            go.transform.SetParent(root, false);
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = Mats.Product;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            float scale = 1;
            if (Data.productMap.TryGetValue(pid, out var p))
            {
                float big = Mathf.Max(0.05f, Mathf.Max(p.w, Mathf.Max(p.h, p.d)));
                scale = Mathf.Min(1, 0.12f / big + 0.55f);
            }
            go.transform.localScale = Vector3.one * scale;
            go.transform.rotation = WS.Yaw(c.f.s.ry + yawJitter + Mathf.PI / 2);
            var it = new BeltItem { go = go, pid = pid, price = price, from = at, to = at, lift = mesh != null ? -mesh.bounds.min.y * scale : 0 };
            Put(it, at);
            return it;
        }

        static void Put(BeltItem it, Vector3 bottomWeb) => it.go.transform.position = WS.U(bottomWeb + new Vector3(0, it.lift, 0));

        void PlaceBelt(Counter c, Customer cu)
        {
            ClearBelt(c);
            int n = Mathf.Min(cu.basket.Count, 30);
            for (int i = 0; i < cu.basket.Count; i++)
            {
                var b = cu.basket[i];
                var at = BeltPos(c, Mathf.Min(i, n - 1), n);
                var it = MakeItem(c, b.pid, b.price, at, R(-0.3f, 0.3f));
                // the products go from the basket onto the belt one after the other
                it.appear = -Mathf.Min(i, 18) * 0.09f;
                it.go.SetActive(false);
                c.items.Add(it);
            }
            if (cu.prop != null) cu.prop.SetItems(null);
        }

        void ClearBelt(Counter c)
        {
            foreach (var it in c.items) if (it.go != null) Object.Destroy(it.go);
            c.items.Clear();
        }

        void Scan(Counter c, BeltItem it)
        {
            it.scanned = true;
            it.anim = 0.001f;
            it.from = WS.FromU(it.go.transform.position) - new Vector3(0, it.lift, 0);
            int k = c.items.Count - c.Left;
            it.to = c.self
                ? Local(c, 0.62f, 0.8f + (k % 3) * 0.03f, -0.1f + (k % 4) * 0.06f)
                : Local(c, 0.85f + (k % 3) * 0.12f, 0.9f + (k / 9) * 0.05f, -0.2f + ((k / 3) % 3) * 0.15f);
            string name = Data.productMap.TryGetValue(it.pid, out var p) ? p.name : it.pid;
            c.lines.Add(new ReceiptLine { name = name, price = it.price });
            c.scannedTotal = Util.R2(c.scannedTotal + it.price);
            GameAudio.Play("beep", Center(c), 0.8f);
            if (active == c) Haptics.Play("light");
        }

        void AnimateBelt(float dt)
        {
            foreach (var c in counters.Values)
            {
                foreach (var it in c.items)
                {
                    if (it.go == null) continue;
                    if (it.appear < 1)
                    {
                        it.appear = Mathf.Min(1, it.appear + dt * 4.5f);
                        if (it.appear < 0) continue;
                        if (!it.go.activeSelf) it.go.SetActive(true);
                        float t = it.appear;
                        Put(it, it.to + new Vector3(0, (1 - t * t) * 0.22f, 0));
                        continue;
                    }
                    if (it.anim <= 0 || it.anim >= 1) continue;
                    it.anim = Mathf.Min(1, it.anim + dt * 3.2f);
                    float k = it.anim;
                    Put(it, Vector3.Lerp(it.from, it.to, k) + new Vector3(0, Mathf.Sin(k * Mathf.PI) * 0.12f, 0));
                }
            }
        }

        // ------------------------------------------------------------------ payment
        /// <summary>Payment done: money in, stats, the customer packs up and leaves.</summary>
        void Complete(Counter c, bool exact, bool tipOk, bool byStaff, double overpaid = 0, bool underpaid = false)
        {
            var cu = c.serving;
            if (cu == null) return;
            double sum = 0;
            foreach (var b in cu.basket) sum += b.price;
            double total = Util.R2(System.Math.Max(0, c.scannedTotal != 0 ? c.scannedTotal : sum));
            var center = Center(c);
            double mul = 1;
            if (S.HasUpgrade("loyalty")) mul += 0.05;
            if (S.HasUpgrade("app")) mul += 0.05;
            if (S.HasUpgrade("premium")) mul += 0.1;
            if (S.HasUpgrade("pharmacy")) mul += 0.06;
            double revenue = Util.R2(total * mul);
            g.eco.Earn(revenue, "sales", center);
            if (!cu.payByCard) c.f.s.cash = Util.R2(c.f.s.cash + revenue);
            double cogs = 0;
            var t = S.today;
            var bought = new List<string>();
            foreach (var b in cu.basket)
            {
                if (Data.productMap.TryGetValue(b.pid, out var p)) cogs += p.cost;
                t.sold[b.pid] = (t.sold.TryGetValue(b.pid, out var v) ? v : 0) + 1;
                bought.Add(b.pid);
            }
            t.cogs = Util.R2(t.cogs + cogs);
            t.itemsSold += cu.basket.Count;
            t.served++;
            S.totals.itemsSold += cu.basket.Count;
            S.totals.revenue = Util.R2(S.totals.revenue + revenue);
            if (S.HasUpgrade("cafe")) g.eco.Earn(0.8, "cafe"); // the café earns a little from every customer
            if (S.HasUpgrade("fuel")) g.eco.Earn(1.5, "fuel"); // customers fill up at the store's fuel pumps
            if (S.HasUpgrade("homedelivery")) g.eco.Earn(Util.R2(revenue * 0.15), "online"); // online orders on top
            if (overpaid > 0) g.eco.Spend(overpaid, "cashErrors");
            if (underpaid)
            {
                cu.mood -= 18;
                cu.notes.Add("change");
                cu.Think("😡", 3);
            }
            else if (exact && !byStaff)
            {
                cu.mood += 5;
                if (tipOk && cu.mood > 70 && Chance(0.6f))
                {
                    double tip = Util.R2(System.Math.Max(0.25, total * R(0.04f, 0.12f)));
                    g.eco.Earn(tip, "tips");
                    Floaties.Add(center + new Vector3(0, 0.4f, 0), "Tip +" + Util.Money(tip), Floaties.Gold);
                }
            }
            if (!byStaff)
            {
                g.eco.AddXP(cu.basket.Count + 3 + (exact ? 2 : 0), center);
                servedHere++;
                if (active == c) PrintReceipt(c, cu, revenue);
                g.missions?.Bump("serve");
                if (exact && !cu.payByCard) g.missions?.Bump("exact");
            }
            else g.interact.GainXP(cu.basket.Count * 0.6f + 1);
            GameAudio.Play("chaching", center, 0.8f);
            g.tutorial?.Event("sale");
            cu.spent = revenue;
            cu.basket.Clear();
            // the shopping goes into bags: a basket is swapped for a bag, a cart keeps the bagged shopping
            if (cu.prop != null)
            {
                if (cu.prop.Kind == PropKind.Cart) cu.prop.SetItems(bought);
                else cu.prop.Set(PropKind.Bag, BagColors[rng.Next(BagColors.Length)]);
            }
            cu.mood += 2;
            ClearBelt(c);
            c.serving = null;
            c.phase = CoPhase.Idle;
            c.helpNeeded = false;
            if (active == c) ResetPayment();
            g.customers.FinishVisit(cu);
        }

        void PrintReceipt(Counter c, Customer cu, double paid)
        {
            var r = new Receipt { store = S.storeName.ToUpperInvariant(), day = S.day, lane = Mathf.Max(1, c.f.s.laneNo), total = paid, cash = c.cashGiven, card = cu.payByCard };
            r.lines.AddRange(c.lines);
            receipt = r;
        }

        /// <summary>Some customers bring a coupon: shown on the register and taken off the total.</summary>
        void ApplyCoupon(Counter c)
        {
            var cu = c.serving;
            if (cu == null || cu.coupon <= 0) return;
            foreach (var l in c.lines) if (l.name == "COUPON") return;
            double v = Util.R2(System.Math.Min(cu.coupon, c.scannedTotal * 0.25));
            if (v <= 0) return;
            c.lines.Add(new ReceiptLine { name = "COUPON", price = -v });
            c.scannedTotal = Util.R2(c.scannedTotal - v);
            if (active == c) Toasts.Show($"Customer used a coupon: -{Util.Money(v)}", ToastKind.Info, 2, "🎟");
        }

        /// <summary>Realistic cash the customer hands over for a total.</summary>
        double CashGivenFor(double total)
        {
            var opts = new List<double>();
            foreach (double d in new double[] { 1, 5, 10, 20, 50, 100 })
            {
                double v = System.Math.Ceiling(total / d - 1e-9) * d;
                if (v >= total && v - total < d && v <= total + 100) opts.Add(v);
            }
            if (Chance(0.15f)) return System.Math.Ceiling(total - 1e-9);
            var nice = opts.FindAll(v => v > total + 1e-9);
            double pick = nice.Count > 0 ? nice[rng.Next(Mathf.Min(3, nice.Count))] : System.Math.Ceiling(total + 1);
            return Util.R2(pick);
        }

        // ------------------------------------------------------------------ returns
        void StartReturn(Counter c, Customer cu)
        {
            ClearBelt(c);
            string pid = cu.returnPid;
            Data.productMap.TryGetValue(pid, out var p);
            float price = g.shelves.PriceOf(pid);
            var it = MakeItem(c, pid, price, BeltPos(c, 0, 1), 0);
            it.scanned = true;
            c.items.Add(it);
            c.lines.Clear();
            c.lines.Add(new ReceiptLine { name = "RETURN " + (p != null ? p.name : pid), price = -price });
            c.scannedTotal = -price;
            c.phase = CoPhase.Return;
            c.timer = 0;
            Pose(cu, "talk");
            cu.Think("↩", 3);
            if (cu.prop != null && cu.prop.Kind == PropKind.Bag) cu.prop.Set(PropKind.None); // the product came in the bag
        }

        /// <summary>Refund or refuse a returned product.</summary>
        public void ProcessReturn(Counter c, bool accept, bool byStaff)
        {
            var cu = c.serving;
            if (cu == null || cu.returnPid == null || c.phase != CoPhase.Return) return;
            Data.productMap.TryGetValue(cu.returnPid, out var p);
            double price = System.Math.Abs(c.scannedTotal);
            bool faulty = cu.returnReason != "Changed my mind";
            var center = Center(c);
            string pname = p != null ? p.name : cu.returnPid;
            if (accept)
            {
                g.eco.Spend(price, "returns");
                GameAudio.Play("drawer", center, 0.6f);
                cu.mood = Mathf.Max(cu.mood, 55) + 15;
                cu.Think("😊", 2.5f);
                S.AddStat("returns", 1);
                bool restocked = false;
                if (!faulty && p != null)
                {
                    // an unopened item goes back on a shelf if there is room
                    foreach (var r in g.shelves.AssignedSlots(p.id))
                    {
                        var st = r.Stock;
                        if (st == null || st.count >= g.shelves.Capacity(r, p.id)) continue;
                        float exp = p.shelfLife > 0 ? S.day + Mathf.Max(1, p.shelfLife / 2) : 0;
                        restocked = g.shelves.Place(r, p.id, 1, exp) > 0;
                        if (restocked) break;
                    }
                }
                if (!byStaff) Toasts.Show($"Refunded {Util.Money(price)} for {pname}{(restocked ? " (put back on the shelf)" : "")}", ToastKind.Info, 2.6f, "↩");
            }
            else
            {
                GameAudio.Play("error", center, 0.5f);
                if (faulty)
                {
                    cu.mood -= 35;
                    cu.notes.Add("refund");
                    S.reputation = Mathf.Clamp(S.reputation - 0.02f, 0.5f, 5);
                    cu.Think("😡", 3);
                }
                else
                {
                    cu.mood -= 10;
                    cu.Think("😒", 2.5f);
                }
                if (!byStaff)
                    Toasts.Show(faulty ? "You refused a faulty product. The customer is furious!" : "Refund refused: the customer accepts store policy.",
                        faulty ? ToastKind.Bad : ToastKind.Info, 2.6f, "🙅");
            }
            if (!byStaff) g.eco.AddXP(accept || !faulty ? 3 : 1, center);
            cu.returnPid = null;
            ClearBelt(c);
            c.serving = null;
            c.phase = CoPhase.Idle;
            c.lines.Clear();
            c.scannedTotal = 0;
            if (active == c) ResetPayment();
            Pose(cu, cu.agent.human.idleState);
            g.customers.FinishVisit(cu);
        }

        // ------------------------------------------------------------------ the player at the register
        /// <summary>Steps behind a register: the camera looks at the belt and the screen, touches scan products.</summary>
        public void Enter(FurnRT f)
        {
            if (f.s.broken)
            {
                Toasts.Show("This register is broken. Repair it first!", ToastKind.Bad, 3, "🔧");
                return;
            }
            var c = Get(f);
            if (active != null && active != c) Leave();
            active = c;
            servedHere = 0;
            ResetPayment();
            g.input.capture = true;
            g.input.CancelUiTouch();
            var pos = WS.U(Local(c, 0.95f, 1.72f, -1.0f));
            var look = WS.U(Local(c, -0.25f, 0.8f, 0.35f));
            g.player.SetView(pos, Quaternion.LookRotation(look - pos, Vector3.up));
            g.tutorial?.Event("checkout");
        }

        public void Leave()
        {
            if (active == null) return;
            int served = servedHere;
            servedHere = 0;
            active = null;
            ResetPayment();
            receipt = null;
            g.input.capture = false;
            g.input.CancelUiTouch();
            g.player.ClearView();
            RegisterLeft?.Invoke(served);
        }

        void ResetPayment()
        {
            given.Clear();
            posState = 0;
            chargeT = 0;
            chargeFor = null;
            cardEntry = "";
            cardWrongT = 0;
            tooMuchT = 0;
        }

        void UpdatePlayerMode(float dt)
        {
            var c = active;
            var input = g.input;
            if (c.f.s.broken || !counters.ContainsKey(c.f.s.uid))
            {
                Leave();
                return;
            }
            bool used = false;
            if (c.phase == CoPhase.Scan)
            {
                foreach (var t in input.taps)
                    if (!input.IsOverUi(t)) TryScanAt(t);
                if (input.actionPressed)
                {
                    used = true;
                    foreach (var i in c.items)
                        if (i.Ready) { Scan(c, i); break; }
                }
                if (c.items.Count > 0 && c.Left == 0 && c.serving != null)
                {
                    c.phase = CoPhase.Pay;
                    ApplyCoupon(c);
                    if (!c.serving.payByCard) c.cashGiven = CashGivenFor(c.scannedTotal);
                    ResetPayment();
                    GameAudio.Play("drawer", Center(c), 0.5f);
                }
            }
            if (c.phase == CoPhase.Pay && c.serving != null && c.serving.payByCard && posState == 0)
            {
                // keyboard: type the amount, Enter (or E) = OK, Backspace deletes
                foreach (char ch in Input.inputString)
                {
                    if (ch >= '0' && ch <= '9') CardKey(ch.ToString());
                    else if (ch == '.' || ch == ',') CardKey(".");
                    else if (ch == '\b') CardKey("<");
                    else if (ch == '\n' || ch == '\r') CardOk();
                }
                if (input.actionPressed && !used) CardOk();
            }
            if (cardWrongT > 0) cardWrongT -= dt;
            if (tooMuchT > 0) tooMuchT -= dt;
            if (posState > 0)
            {
                // the customer taps the card, the bank approves
                chargeT += dt;
                if (c.serving != chargeFor || c.phase != CoPhase.Pay) ResetPayment();
                else if (posState == 1 && chargeT >= 0.85f)
                {
                    posState = 2;
                    GameAudio.Play("approved");
                    Haptics.Play("medium");
                }
                else if (posState == 2 && chargeT >= 1.3f)
                {
                    ResetPayment();
                    Complete(c, true, true, false);
                }
            }
            if (input.dropPressed || Input.GetKeyDown(KeyCode.Escape)) Leave();
        }

        static bool RaySphere(Ray r, Vector3 center, float rad, out float t)
        {
            var oc = r.origin - center;
            float b = Vector3.Dot(oc, r.direction);
            float cc = oc.sqrMagnitude - rad * rad;
            float h = b * b - cc;
            t = 0;
            if (h < 0) return false;
            float sq = Mathf.Sqrt(h);
            t = -b - sq;
            if (t < 0) t = -b + sq;
            return t > 0;
        }

        /// <summary>A touch on the belt scans the product under it (generous spheres, small products are hard to hit).</summary>
        void TryScanAt(Vector2 gui)
        {
            var c = active;
            var cam = g.player.cam;
            var ray = cam.ScreenPointToRay(new Vector3(gui.x, Screen.height - gui.y, 0));
            BeltItem best = null;
            float bestD = float.MaxValue;
            foreach (var it in c.items)
            {
                if (!it.Ready || it.go == null) continue;
                if (RaySphere(ray, it.go.transform.position + new Vector3(0, 0.05f, 0), 0.11f, out float d) && d < bestD)
                {
                    bestD = d;
                    best = it;
                }
            }
            if (best != null) Scan(c, best);
        }

        /// <summary>The register sends the amount to the card reader; the customer taps the card.</summary>
        public void ChargeCard()
        {
            var c = active;
            if (c == null || c.serving == null || posState != 0 || c.phase != CoPhase.Pay || !c.serving.payByCard) return;
            posState = 1;
            chargeT = 0;
            chargeFor = c.serving;
            GameAudio.Play("key");
            // the customer reaches out with the card
            c.serving.agent.human.Play("take", 0.25f, null, 0.3f, 1.7f);
            c.poseT = 1.6f;
        }

        bool CardTyping => active != null && active.serving != null && posState == 0 && active.phase == CoPhase.Pay && active.serving.payByCard;

        /// <summary>A key on the card terminal: a digit, "." or "&lt;" (delete).</summary>
        public void CardKey(string k)
        {
            if (!CardTyping || string.IsNullOrEmpty(k)) return;
            int dot = cardEntry.IndexOf('.');
            if (k == "<")
            {
                if (cardEntry.Length > 0) cardEntry = cardEntry.Substring(0, cardEntry.Length - 1);
            }
            else if (k == ".")
            {
                if (dot >= 0) return;
                cardEntry = (cardEntry.Length == 0 ? "0" : cardEntry) + ".";
            }
            else if (k.Length == 1 && k[0] >= '0' && k[0] <= '9')
            {
                if (dot >= 0 && cardEntry.Length - dot > 2) return; // two decimals at most
                if (dot < 0 && cardEntry.Length >= 5) return;       // $99999 at most
                if (cardEntry == "0") cardEntry = "";
                cardEntry += k;
            }
            else return;
            cardWrongT = 0;
            GameAudio.Play("key", null, 0.5f);
        }

        /// <summary>The typed amount in cents (-1 = nothing typed yet).</summary>
        public int CardEntryCents
        {
            get
            {
                if (string.IsNullOrEmpty(cardEntry) || cardEntry == ".") return -1;
                return double.TryParse(cardEntry, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v)
                    ? Cents(v) : -1;
            }
        }

        /// <summary>The typed amount is the total (OK will work).</summary>
        public bool CardEntryMatches => CardTyping && CardEntryCents == Cents(active.scannedTotal);

        /// <summary>OK on the card terminal: the right amount goes to the card reader; a wrong one is cleared and the
        /// terminal shows the amount to type.</summary>
        public void CardOk()
        {
            if (!CardTyping) return;
            if (CardEntryMatches)
            {
                ChargeCard();
                return;
            }
            cardEntry = "";
            cardWrongT = 2.5f;
            GameAudio.Play("error");
            Haptics.Play("medium");
        }

        public int DueCents(Counter c) => c == null ? 0 : Mathf.Max(0, Cents(c.cashGiven) - Cents(c.scannedTotal));

        /// <summary>The bill or coin to give next for the rest of the change (cents), or 0 when nothing is missing.</summary>
        public int NextPieceCents()
        {
            int r = DueCents(active) - GivenCents;
            if (r <= 0) return 0;
            foreach (int p in ChangePieces) if (p <= r) return p;
            return 0;
        }

        /// <summary>Seconds left of the "too much" flash on the change panel.</summary>
        public float tooMuchT;

        /// <summary>A bill or coin tapped on the change panel: counted out unless it would be more than the change.</summary>
        public bool GivePiece(int cents)
        {
            var c = active;
            if (c == null || c.serving == null || c.phase != CoPhase.Pay || c.serving.payByCard) return false;
            if (GivenCents + cents > DueCents(c))
            {
                tooMuchT = 1.2f;
                GameAudio.Play("error", null, 0.6f);
                Haptics.Play("light");
                return false;
            }
            AddGiven(cents / 100.0);
            return true;
        }

        /// <summary>Takes all the counted change back into the drawer (RESET).</summary>
        public void ResetGiven()
        {
            if (given.Count == 0) return;
            given.Clear();
            GameAudio.Play("drawer", null, 0.4f);
        }

        public int GivenCents
        {
            get
            {
                int s = 0;
                foreach (var v in given) s += v;
                return s;
            }
        }

        public void AddGiven(double denom)
        {
            if (given.Count >= 40) return;
            given.Add(Cents(denom));
            GameAudio.Play(denom >= 1 ? "cash" : "coins", null, 0.5f);
        }

        public void RemoveGiven(int i)
        {
            if (i >= 0 && i < given.Count) given.RemoveAt(i);
        }

        /// <summary>The register counts the rest of the change with as few bills and coins as possible.</summary>
        public void AutoCount()
        {
            int r = DueCents(active) - GivenCents;
            if (r <= 0) return;
            GameAudio.Play("coins", null, 0.6f);
            foreach (var d in Denoms)
            {
                int dc = Cents(d);
                while (r >= dc)
                {
                    given.Add(dc);
                    r -= dc;
                }
            }
        }

        public void ConfirmCash()
        {
            var c = active;
            if (c == null || c.serving == null || c.phase != CoPhase.Pay || c.serving.payByCard) return;
            int due = DueCents(c), sum = GivenCents;
            if (sum < due) return;
            double over = (sum - due) / 100.0;
            given.Clear();
            if (over > 0.001)
            {
                GameAudio.Play("error");
                Toasts.Show($"You gave {Util.Money(over)} too much change!", ToastKind.Bad, 3, "💸");
            }
            else
            {
                GameAudio.Play("success");
                Toasts.Show("Correct change!", ToastKind.Good, 1.4f, "👍");
            }
            Complete(c, over <= 0.001, over <= 0.001, false, over > 0.001 ? over : 0);
        }

        /// <summary>What the player should do now (the line at the bottom of the register screen).</summary>
        public string HelpText()
        {
            var c = active;
            if (c == null) return null;
            var cu = c.serving;
            if (cu == null) return c.queue.Count > 0 ? "Next customer is coming…" : "No customers. Wait here or press LEAVE.";
            switch (c.phase)
            {
                case CoPhase.Walk: return cu.returnPid != null ? "Customer is coming to return an item…" : "Customer is putting items on the belt…";
                case CoPhase.Return: return "Product return: refund or refuse?";
                case CoPhase.Scan:
                    return (g.input.touchMode ? "Tap each item on the belt to scan it" : "Click the items on the belt (or press E) to scan them") + $" ({c.Left} left)";
                case CoPhase.Pay:
                    if (cu.payByCard)
                        return posState == 0 ? $"Card: type {Util.Money(c.scannedTotal)} on the terminal and tap OK" : "The customer is paying by card…";
                    int due = DueCents(c), sum = GivenCents;
                    if (due == 0) return "No change needed: tap OK";
                    if (sum > due) return "Too much change! Tap RESET and count again";
                    if (sum == due) return "That's right! Tap OK to give the change";
                    return $"Give {Util.Money((due - sum) / 100.0)} more change (the shining money helps)";
            }
            return "";
        }

        // ------------------------------------------------------------------ cash
        /// <summary>Counts all register cash at the office safe (after closing).</summary>
        public void CountCash()
        {
            double total = 0;
            foreach (var f in g.furniture.items.Values)
            {
                if (f.def.interact == "checkout" && f.s.cash > 0)
                {
                    total += f.s.cash;
                    f.s.cash = 0;
                }
            }
            if (total <= 0)
            {
                Toasts.Show("No cash to count right now. Come back after closing!", ToastKind.Info, 3, "🔐");
                return;
            }
            S.AddStat("counted", 1);
            GameAudio.Play("coins");
            Toasts.Show($"Counted {Util.Money(total)} from the registers and locked it in the safe.", ToastKind.Good, 3.5f, "🔐");
            g.eco.AddXP(Mathf.Min(40, 5 + (float)total / 50));
        }

        // ------------------------------------------------------------------ lane number lights
        void UpdateSigns()
        {
            foreach (var c in counters.Values)
            {
                if (c.self) continue;
                var f = c.f;
                if (f.s.laneNo <= 0)
                {
                    var used = new HashSet<int>();
                    foreach (var o in counters.Values) if (!o.self && o != c) used.Add(o.f.s.laneNo);
                    int n = 1;
                    while (used.Contains(n)) n++;
                    f.s.laneNo = n;
                }
                if (c.sign == null || c.signNo != f.s.laneNo || c.sign.transform.parent != f.root)
                {
                    if (c.sign != null) Object.Destroy(c.sign);
                    c.sign = MakeSign(f, f.s.laneNo);
                    c.signNo = f.s.laneNo;
                }
            }
        }

        static Mesh SignMesh()
        {
            if (signMesh != null) return signMesh;
            var b = new MeshBuild();
            var red = Data.HexLinear("#d32f2f");
            // a light box with the number on both sides: white face, red band on top (0.27 x 0.2 m)
            const float w = 0.27f, h = 0.2f, band = 0.0375f, z = 0.045f;
            b.Plane(w, h, Color.white, 0, 0, z);
            b.Plane(w, band, red, 0, h / 2 - band / 2, z + 0.0005f);
            b.Plane(w, h, Color.white, 0, 0, -z, Mathf.PI);
            b.Plane(w, band, red, 0, h / 2 - band / 2, -z - 0.0005f, Mathf.PI);
            signMesh = b.ToMesh("lane_sign");
            return signMesh;
        }

        GameObject MakeSign(FurnRT f, int n)
        {
            if (signFont == null) signFont = Mats.GetFont("LilitaOne");
            var go = new GameObject("lane_" + n);
            go.transform.SetParent(f.root, false);
            go.transform.localPosition = WS.U(-1.25f, 2.1f, -0.3f);
            go.AddComponent<MeshFilter>().sharedMesh = SignMesh();
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = Mats.Unlit("lane_sign", Color.white);
            mr.shadowCastingMode = ShadowCastingMode.Off;
            for (int side = 0; side < 2; side++)
            {
                var tgo = new GameObject("number");
                tgo.transform.SetParent(go.transform, false);
                // web +z is Unity -z: the front text sits just in front of the face and faces web +z
                float z = (side == 0 ? 1 : -1) * 0.0465f;
                tgo.transform.localPosition = WS.U(0, -0.02f, z);
                tgo.transform.localRotation = side == 0 ? Quaternion.identity : Quaternion.Euler(0, 180, 0);
                var tm = tgo.AddComponent<TextMesh>();
                tm.font = signFont;
                tm.fontSize = 64;
                tm.characterSize = 0.021f;
                tm.anchor = TextAnchor.MiddleCenter;
                tm.alignment = TextAlignment.Center;
                tm.color = UiKit.Hex("#16212b");
                tm.text = n.ToString();
                var tr = tgo.GetComponent<MeshRenderer>();
                tr.sharedMaterial = Mats.Text(signFont);
                tr.shadowCastingMode = ShadowCastingMode.Off;
            }
            return go;
        }
    }
}
