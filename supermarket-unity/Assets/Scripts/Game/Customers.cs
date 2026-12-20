// Customers (port of game/Customers.ts): they come along the sidewalk, walk in through the automatic doors, take a
// basket or a cart, shop from their list (reacting to prices, empty shelves, expired food and a dirty store),
// queue at a checkout, pay and walk out, and write a review. Some only come to return a product, a few try to
// steal, and unhappy ones may ask for the manager. Positions are in WEB space.
using System.Collections.Generic;
using Supermarket.Characters;
using UnityEngine;

namespace Supermarket
{
    public enum CState { Approach, Enter, Basket, Shop, Reach, ToCheckout, Queue, Counter, Leave, Exit, WC, Steal, Caught, Complain }

    public class ListItem { public string pid; public int qty; public bool done; public int tried; }

    public class BasketItem { public string pid; public float exp, price; public SlotRef from; }

    public class Customer
    {
        public Agent agent;
        public CarriedProp prop;
        public CState state = CState.Approach;
        public readonly List<ListItem> list = new List<ListItem>();
        public readonly List<BasketItem> basket = new List<BasketItem>();
        public float budget, sensitivity = 1, mood = 70, patience = 75, waitT, stateT;
        public bool payByCard = true;
        public string name = "Customer";
        public bool shoplifter, shopper = true, usedWC, removed, wantsWC, needsHelp, greeted;
        /// <summary>The checkout this customer queues at or pays at.</summary>
        public FurnRT counter;
        public int queueIdx = -1;
        public ListItem curItem;
        public SlotRef curRef;
        /// <summary>What went wrong during the visit (missing, expensive, expired, dirty, wait, change, refund).</summary>
        public readonly HashSet<string> notes = new HashSet<string>();
        public float exitX, exitZ, insideSpeed = 0.9f, outsideSpeed = 1.15f;
        public int impulse;
        public double spent;
        public float coupon;
        /// <summary>Set for customers who only come to return a product at a staffed checkout.</summary>
        public string returnPid, returnReason;

        // the current action (taking a basket, looking at a shelf, reaching into it) and its timer
        public int actStep;
        public float actT, actFace, repathT;
        public bool wantCart, crouched;
        /// <summary>The standing pose of the current stop (queue, counter, complaint) was chosen.</summary>
        public bool posed;

        public Vector3 Pos => agent.pos;

        /// <summary>A thought bubble with emoji above the head.</summary>
        public void Think(string emoji, float secs = 2.2f) => Bubbles.Show(agent, emoji, secs);

        public void SetState(CState s)
        {
            state = s;
            stateT = 0;
            actStep = 0;
            actT = 0;
            posed = false;
        }

        public double Total()
        {
            double t = 0;
            foreach (var b in basket) t += b.price;
            return Util.R2(t);
        }

        readonly List<string> pids = new List<string>();

        /// <summary>Shows the products in the basket or cart.</summary>
        public void ShowItems()
        {
            if (prop == null) return;
            pids.Clear();
            foreach (var b in basket) pids.Add(b.pid);
            prop.SetItems(pids);
        }
    }

    public class CustomerSystem
    {
        static readonly float[] TierMul = { 1, 1.7f, 2.8f, 4.2f, 6.2f, 8.5f };
        static readonly int[] TierMax = { 6, 10, 16, 22, 30, 36 };
        static readonly int[] TierItems = { 3, 5, 7, 9, 12, 14 };
        static readonly string[] BasketColors = { "#d32f2f", "#1e88e5", "#43a047" };
        static readonly float[] Coupons = { 0.5f, 1, 1, 1.5f, 2 };
        static readonly string[] ReturnFood = { "Expired", "Damaged packaging", "Tastes off", "Changed my mind" };
        static readonly string[] ReturnOther = { "Damaged packaging", "Does not work", "Wrong item", "Changed my mind" };
        static readonly string[] SpillKinds = { "water", "milk", "juice" };
        static readonly Vector2 Far = new Vector2(9999, 9999);

        readonly GameRoot g;
        public readonly List<Customer> list = new List<Customer>();
        /// <summary>Items customers wanted but could not buy (empty shelves, too expensive), for the manager app.</summary>
        public readonly Dictionary<string, int> lostSales = new Dictionary<string, int>();
        float spawnAcc, varietyT;
        float variety = 0.25f;
        HashSet<string> stocked = new HashSet<string>();
        readonly List<Customer> tmp = new List<Customer>();
        readonly List<ProductDef> candidates = new List<ProductDef>();
        static string[] maleNames, femaleNames;

        public CustomerSystem(GameRoot root) { g = root; }

        GameState S => g.state;
        People P => g.people;

        /// <summary>Complaints and returns start once the player knows the basics.</summary>
        public bool TutorialDone => S.tutorialDone || S.level >= 3;

        /// <summary>Shoppers on their way in, inside or on their way out (the store's customer limit).</summary>
        public int Count
        {
            get
            {
                int n = 0;
                foreach (var c in list) if (c.shopper && c.state != CState.Exit) n++;
                return n;
            }
        }

        /// <summary>Customers inside the store right now.</summary>
        public int InStore
        {
            get
            {
                int n = 0;
                foreach (var c in list) if (c.state != CState.Exit && c.state != CState.Approach) n++;
                return n;
            }
        }

        static float TimeCurve(float h)
        {
            if (h < 8) return 0.3f;
            if (h < 10) return 0.65f;
            if (h < 12) return 0.95f;
            if (h < 14) return 1.35f;
            if (h < 16) return 0.9f;
            if (h < 19) return 1.45f;
            if (h < 21) return 0.85f;
            return 0.5f;
        }

        /// <summary>Expected customers per game minute.</summary>
        public float Rate()
        {
            int tier = Data.layout.TierFor(S.plots.Count);
            float rep = Mathf.Clamp(S.reputation, 0.5f, 5);
            float mul = 1;
            if (S.HasUpgrade("flyers")) mul += 0.1f;
            if (S.HasUpgrade("tvads")) mul += 0.2f;
            if (S.HasUpgrade("parking")) mul += 0.15f;
            if (S.HasUpgrade("app")) mul += 0.1f;
            if (S.HasUpgrade("pharmacy")) mul += 0.08f;
            if (S.HasUpgrade("flagship")) mul += 0.25f;
            if (S.HasUpgrade("loyalty")) mul += 0.08f;
            mul += S.raw["marketing"].F(0); // running marketing campaigns
            if (S.IsWeekend) mul *= 1.3f;
            if (S.weather == "rain") mul *= 0.8f;
            else if (S.weather == "snow") mul *= 0.9f;
            if (Season.Current() == "christmas") mul *= 1.15f; // Christmas shopping
            return Data.Cfg("baseCustomersPerHour", 7) / 60f * TierMul[Mathf.Clamp(tier, 0, 5)] * (0.35f + rep * 0.25f) * variety * mul * TimeCurve(S.minutes / 60f);
        }

        public int MaxActive()
        {
            int tier = Mathf.Clamp(Data.layout.TierFor(S.plots.Count), 0, 5);
            return Mathf.Min(TierMax[tier], Application.isMobilePlatform ? 16 : 30);
        }

        // ------------------------------------------------------------------ spawning
        static string RandomName(System.Random rng, bool male)
        {
            if (maleNames == null)
            {
                maleNames = Data.names != null ? Data.names["male"].Strings() : new string[0];
                femaleNames = Data.names != null ? Data.names["female"].Strings() : new string[0];
            }
            var arr = male ? maleNames : femaleNames;
            return arr.Length > 0 ? arr[rng.Next(arr.Length)] : "Customer";
        }

        /// <summary>The automatic entrance doors of the store (the second one comes with the expansion it is on).</summary>
        public DoorDef NearestEntrance(float x)
        {
            DoorDef best = null;
            float bd = float.MaxValue;
            foreach (var d in Data.layout.doors)
            {
                if (d.kind != "auto") continue;
                if (d.plot != null && !g.store.IsPlot(d.plot[0], d.plot[1])) continue;
                float dd = Mathf.Abs(d.x - x);
                if (dd < bd) { bd = dd; best = d; }
            }
            return best;
        }

        /// <summary>Where a new customer appears on the sidewalk: preferably somewhere the camera does not look.</summary>
        float SpawnX(bool fromLeft, float z)
        {
            var cam = g.player != null ? g.player.cam : null;
            float bestX = 0, bestD = -1;
            for (int i = 0; i < 6; i++)
            {
                float x = fromLeft ? P.R(-30, -5) : P.R(26, 62);
                if (cam == null) return x;
                var u = WS.U(x, 1, z);
                var vp = cam.WorldToViewportPoint(u);
                bool seen = vp.z > 0 && vp.z < 80 && vp.x > -0.1f && vp.x < 1.1f && vp.y > -0.2f && vp.y < 1.2f;
                if (!seen) return x;
                float d = (u - cam.transform.position).sqrMagnitude;
                if (d > bestD) { bestD = d; bestX = x; }
            }
            return bestX;
        }

        public Customer Spawn()
        {
            var def = P.PickAvatar("customer");
            if (def == null) return null;
            bool fromLeft = P.Chance(0.5f);
            float z = P.R(1.6f, 3.8f);
            float x = SpawnX(fromLeft, z);
            var door = NearestEntrance(x);
            if (door == null) return null;
            bool male = def.gender == "m";
            var a = P.SpawnAgent(def, x, z, fromLeft ? Mathf.PI / 2 : -Mathf.PI / 2, male ? P.R(1.0f, 1.3f) : P.R(1.05f, 1.35f), false);
            var c = new Customer { agent = a, prop = CarriedProp.Of(a.human) };
            c.outsideSpeed = a.maxSpeed;
            c.insideSpeed = P.R(0.82f, 1.0f); // people stroll in a shop
            c.name = RandomName(P.rng, male);
            c.exitX = fromLeft ? P.R(70, 86) : P.R(-34, -22);
            c.exitZ = P.R(1.6f, 3.8f);
            c.sensitivity = P.R(0.6f, 1.5f);
            c.patience = Data.Cfg("maxQueuePatienceSec", 75) * P.R(0.8f, 1.4f);
            c.payByCard = P.Chance(0.65f);
            if (P.Chance(0.12f)) c.coupon = P.Pick(Coupons);
            c.wantsWC = P.Chance(0.06f);
            c.needsHelp = P.Chance(0.07f);
            float thief = (S.HasUpgrade("cameras") ? 0.5f : 1f) * 0.025f;
            c.shoplifter = S.level >= 6 && P.Chance(thief);
            MakeList(c);
            if (TutorialDone && S.level >= 3 && P.Chance(0.04f)) MakeReturner(c);
            c.SetState(CState.Approach);
            if (!a.GoTo(door.x + P.R(-0.4f, 0.4f), 1.6f, P.nav))
            {
                P.Despawn(a);
                return null;
            }
            S.today.customers++;
            S.totals.customers++;
            list.Add(c);
            return c;
        }

        /// <summary>A customer who comes back to return something they bought earlier.</summary>
        void MakeReturner(Customer c)
        {
            if (stocked.Count == 0) return;
            var all = new List<string>(stocked);
            string pid = all[P.rng.Next(all.Count)];
            if (!Data.productMap.TryGetValue(pid, out var p)) return;
            c.returnPid = pid;
            c.returnReason = P.Pick(p.shelfLife > 0 ? ReturnFood : ReturnOther);
            c.list.Clear();
            c.budget = 0;
            c.shoplifter = false;
            c.wantsWC = false;
            c.needsHelp = false;
            c.coupon = 0;
            c.prop.Set(PropKind.Bag, "#ffffff");
        }

        static bool InList(Customer c, string pid)
        {
            foreach (var it in c.list) if (it.pid == pid) return true;
            return false;
        }

        float Promo(string pid) => S.promos.TryGetValue(pid, out var v) ? v : 0;

        ProductDef WeightedPick(List<ProductDef> items, System.Func<ProductDef, float> weight)
        {
            float total = 0;
            foreach (var it in items) total += Mathf.Max(0, weight(it));
            if (total <= 0) return null;
            float r = (float)P.rng.NextDouble() * total;
            foreach (var it in items)
            {
                r -= Mathf.Max(0, weight(it));
                if (r <= 0) return it;
            }
            return items[items.Count - 1];
        }

        void MakeList(Customer c)
        {
            int tier = Mathf.Clamp(Data.layout.TierFor(S.plots.Count), 0, 5);
            int n = Mathf.Max(1, Mathf.RoundToInt(P.R(1, TierItems[tier]) * (P.Chance(0.15f) ? 1.6f : 1)));
            candidates.Clear();
            foreach (var p in Data.products)
            {
                if (p.level > S.level + 3) continue;
                if (Data.categoryMap.TryGetValue(p.category, out var cat) && cat.NeedsLicense && !S.licenses.Contains(p.category) && !P.Chance(0.08f)) continue;
                candidates.Add(p);
            }
            c.list.Clear();
            for (int i = 0; i < n; i++)
            {
                var p = WeightedPick(candidates, q => q.popularity * (stocked.Contains(q.id) ? 4 : 0.35f) * (InList(c, q.id) ? 0 : 1)
                    * (1 + Promo(q.id) / 25f) * (string.IsNullOrEmpty(q.season) ? 1 : Season.InSeason(q.season) ? 1.3f : 0));
                if (p == null) break;
                c.list.Add(new ListItem { pid = p.id, qty = p.price < 1.2f && P.Chance(0.4f) ? Mathf.CeilToInt(P.R(1, 4)) : 1 });
            }
            float est = 0;
            foreach (var it in c.list) est += Data.productMap[it.pid].price * it.qty;
            c.budget = est * P.R(1.15f, 1.7f) + P.R(2, 8);
        }

        // ------------------------------------------------------------------ frame
        public void Tick(float dt)
        {
            if (dt <= 0) return;
            dt = Mathf.Min(dt, 0.1f);
            varietyT -= dt;
            if (varietyT <= 0)
            {
                varietyT = 1;
                stocked = g.shelves.StockedProducts();
                variety = Mathf.Clamp(stocked.Count / 8f, 0.25f, 1.6f);
            }
            if (S.open)
            {
                spawnAcc += Rate() * dt * Data.Cfg("minutesPerSecond", 1.45f);
                while (spawnAcc >= 1)
                {
                    spawnAcc -= 1;
                    if (Count < MaxActive()) Spawn();
                }
            }
            // working the register, the player stands behind the counter (people do not walk around the body)
            var playerXZ = g.player == null || g.checkout != null && g.checkout.PlayerAtRegister ? Far : g.player.WebXZ;
            tmp.Clear();
            tmp.AddRange(list);
            foreach (var c in tmp)
            {
                if (c.removed) continue;
                c.stateT += dt;
                Step(c, dt);
                if (c.removed) continue;
                c.agent.Update(dt, P.nav, P.agents, playerXZ);
                Animate(c);
            }
            list.RemoveAll(c => c.removed);
        }

        void Remove(Customer c)
        {
            if (c.removed) return;
            c.removed = true;
            if (g.checkout != null) g.checkout.LeaveQueue(c);
            P.Despawn(c.agent);
        }

        /// <summary>Walks back along the sidewalk and disappears.</summary>
        void GoExit(Customer c)
        {
            var a = c.agent;
            c.SetState(CState.Exit);
            a.maxSpeed = c.outsideSpeed;
            if (!a.GoTo(c.exitX, c.exitZ, P.nav)) Remove(c);
        }

        /// <summary>Decides what to do next.</summary>
        void Step(Customer c, float dt)
        {
            var a = c.agent;
            var h = a.human;
            switch (c.state)
            {
                case CState.Approach:
                    if (!S.open && c.stateT > 1)
                    {
                        c.Think("🔒");
                        c.shopper = false;
                        S.today.customers = Mathf.Max(0, S.today.customers - 1);
                        S.totals.customers = Mathf.Max(0, S.totals.customers - 1);
                        GoExit(c);
                        break;
                    }
                    if (a.arrived)
                    {
                        c.SetState(CState.Enter);
                        a.maxSpeed = c.insideSpeed;
                        if (!a.GoTo(a.pos.x + P.R(-0.6f, 0.6f), -2.0f, P.nav))
                        {
                            c.shopper = false;
                            GoExit(c);
                        }
                    }
                    break;

                case CState.Enter:
                    if (!a.arrived) break;
                    NoticeStore(c);
                    if (c.returnPid != null)
                    {
                        GoToCheckout(c);
                        break;
                    }
                    if (c.list.Count >= 2 && BasketSpot(c, out var spot, out float face, out bool cart) && a.GoTo(spot.x, spot.y, P.nav))
                    {
                        c.SetState(CState.Basket);
                        c.actFace = face;
                        c.wantCart = cart;
                        break;
                    }
                    NextItem(c);
                    break;

                case CState.Basket:
                    if (c.actStep == 0)
                    {
                        if (a.arrived && c.stateT > 0.3f)
                        {
                            // pull a basket out of the stack (or a cart out of the corral) with the right hand
                            a.faceYaw = c.actFace;
                            bool f = h.gender == "f";
                            h.Play("take", 0.25f, null, f ? 0.5f : 0.3f, f ? 2.7f : 1.7f);
                            c.actStep = 1;
                            c.actT = f ? 1.9f : 1.15f;
                        }
                        else if (!a.arrived && c.stateT > 15) NextItem(c);
                    }
                    else
                    {
                        c.actT -= dt;
                        if (c.actT <= 0)
                        {
                            c.prop.Set(c.wantCart ? PropKind.Cart : PropKind.Basket, P.Pick(BasketColors));
                            NextItem(c);
                        }
                    }
                    break;

                case CState.Shop:
                    if (c.curItem == null || c.curRef == null)
                    {
                        NextItem(c);
                        break;
                    }
                    if (a.arrived)
                    {
                        a.faceYaw = c.curRef.slot.face;
                        c.SetState(CState.Reach);
                        StartReach(c);
                    }
                    else if (c.stateT > 25)
                    {
                        c.curItem.tried++;
                        c.curItem = null;
                        c.curRef = null;
                        NextItem(c);
                    }
                    break;

                case CState.Reach:
                    c.actT -= dt;
                    if (c.actT > 0) break;
                    if (c.actStep == 0) ReachPose(c); // looked at the shelf long enough: reach into it
                    else if (c.actStep == 1)
                    {
                        TakeItem(c);
                        if (c.crouched)
                        {
                            // stand up again before walking on
                            c.crouched = false;
                            h.Play(h.idleState, 0.45f);
                            c.actStep = 2;
                            c.actT = 0.45f;
                        }
                        else NextItem(c);
                    }
                    else NextItem(c);
                    break;

                case CState.WC:
                    if (a.arrived && !a.hidden)
                    {
                        a.hidden = true;
                        c.stateT = 0;
                        Bubbles.Remove(a);
                    }
                    if (a.hidden && c.stateT > 7)
                    {
                        a.hidden = false;
                        var wc = RawObj(S.raw, "wcDirt");
                        float cust = Mathf.Min(1, wc["cust"].F() + 0.05f);
                        wc.Set("cust", JNode.Of(cust));
                        c.usedWC = true;
                        if (cust > 0.6f)
                        {
                            c.mood -= 8;
                            c.notes.Add("dirty");
                            c.Think("🤢");
                        }
                        NextItem(c);
                    }
                    break;

                case CState.ToCheckout:
                    if (c.counter == null || c.stateT > 40) GoToCheckout(c);
                    break;

                case CState.Queue:
                    c.waitT += dt;
                    if (c.waitT > 30) c.mood -= dt * 0.25f;
                    if (c.waitT > c.patience * 0.6f && P.rng.NextDouble() < dt * 0.2f) c.Think("⏳");
                    if (c.waitT > c.patience)
                    {
                        c.notes.Add("wait");
                        c.mood -= 25;
                        c.Think("😠", 3);
                        g.checkout.LeaveQueue(c);
                        Abandon(c);
                        S.today.walkouts++;
                        Toasts.Show("A customer gave up waiting at the checkout!", ToastKind.Bad, 3, "😠");
                    }
                    break;

                case CState.Counter:
                    break; // the checkout drives this state

                case CState.Steal:
                    if (a.arrived)
                    {
                        // made it out with the goods
                        double v = c.Total();
                        S.stats["stolen"] = Util.R2(S.Stat("stolen") + v);
                        if (v > 0) Toasts.Show($"A shoplifter got away with {Util.Money(v)} of goods!", ToastKind.Bad, 3.5f, "🚨");
                        c.basket.Clear();
                        c.ShowItems();
                        GoExit(c);
                    }
                    break;

                case CState.Caught:
                    if (c.stateT > 2.5f) GoExit(c);
                    break;

                case CState.Complain:
                    StepComplain(c, dt);
                    break;

                case CState.Leave:
                    if (a.arrived) GoExit(c);
                    break;

                case CState.Exit:
                    if (a.arrived) Remove(c);
                    break;
            }
        }

        void StepComplain(Customer c, float dt)
        {
            var a = c.agent;
            var pp = g.player.WebXZ;
            float dx = pp.x - a.pos.x, dz = pp.y - a.pos.z;
            float d = Mathf.Sqrt(dx * dx + dz * dz);
            a.faceYaw = Mathf.Atan2(dx, dz);
            c.repathT -= dt;
            if (d > 1.6f && c.repathT <= 0)
            {
                // walk up to the manager (stop a step away)
                c.repathT = 1.5f;
                c.posed = false;
                a.GoTo(pp.x - dx * 0.3f, pp.y - dz * 0.3f, P.nav);
            }
            if (d < 1.7f)
            {
                if (!a.arrived) a.Stop();
                if (!c.posed && a.human.moveSpeed < 0.1f)
                {
                    c.posed = true;
                    a.human.Play("talk", 0.4f);
                }
            }
            c.actT -= dt;
            if (c.actT <= 0)
            {
                c.actT = 3;
                c.Think("😡", 2.5f);
            }
            if (c.stateT > 45 || !g.store.IsIndoors(pp.x, pp.y) || g.checkout.PlayerAtRegister)
            {
                c.mood -= 5;
                FinishVisit(c, true);
            }
        }

        /// <summary>Head turns: people glance at the player walking by; at a register the player works, the paying
        /// customer looks at the cashier.</summary>
        void Animate(Customer c)
        {
            var a = c.agent;
            var h = a.human;
            if (a.hidden) return;
            if (c.state == CState.Counter && g.checkout.PlayerAtRegister && g.checkout.ActiveCounter == c.counter)
            {
                h.LookAt(g.player.cam.transform.position);
                return;
            }
            if (c.state == CState.Queue)
            {
                if (!a.arrived) c.posed = false;
                else if (!c.posed && h.moveSpeed < 0.1f)
                {
                    c.posed = true;
                    a.faceYaw = g.checkout.QueueFace(c);
                    h.Play(P.Chance(0.35f) ? "phone" : "wait", 0.4f);
                }
            }
            h.LookAt(c.state == CState.Reach || c.state == CState.Basket ? null : P.PlayerEye(a, c.state == CState.Complain ? 6f : 2.6f));
        }

        // ------------------------------------------------------------------ shopping
        /// <summary>A free spot in front of the nearest basket stand (a cart corral for big shopping lists) and the yaw facing it.</summary>
        bool BasketSpot(Customer c, out Vector2 spot, out float face, out bool cart)
        {
            spot = default;
            face = 0;
            var pos = c.agent.pos;
            // big shopping lists take a cart when there is a corral; everybody else (or if there is none) a basket
            FurnRT best = c.list.Count >= 6 ? NearestFurniture("cart_corral", pos) : null;
            cart = best != null;
            if (best == null) best = NearestFurniture("basket_stand", pos);
            if (best == null) return false;
            var center = best.world.MultiplyPoint3x4(Vector3.zero);
            float hw = best.def.sizeW / 2 + 0.55f, hd = best.def.sizeD / 2 + 0.55f;
            float sd = float.MaxValue;
            // the front first, then the sides and the back (a stand may stand against a wall)
            foreach (var lc in new[] { new Vector3(0, 0, hd), new Vector3(hw, 0, 0), new Vector3(-hw, 0, 0), new Vector3(0, 0, -hd) })
            {
                var w = best.world.MultiplyPoint3x4(lc);
                if (!P.nav.Walkable(w.x, w.z, false)) continue;
                float d = lc.z > 0 ? 0 : 1 + (new Vector2(w.x - pos.x, w.z - pos.z)).sqrMagnitude;
                if (d < sd) { sd = d; spot = new Vector2(w.x, w.z); }
            }
            if (sd == float.MaxValue) return false;
            face = Mathf.Atan2(center.x - spot.x, center.z - spot.y);
            return true;
        }

        FurnRT NearestFurniture(string id, Vector3 pos)
        {
            FurnRT best = null;
            float bd = float.MaxValue;
            foreach (var f in g.furniture.items.Values)
            {
                if (f.hidden || f.def.id != id) continue;
                float d = new Vector2(f.s.x - pos.x, f.s.z - pos.z).sqrMagnitude;
                if (d < bd) { bd = d; best = f; }
            }
            return best;
        }

        /// <summary>True for a shelf slot a customer can walk up to (on the sales floor or in a public room).</summary>
        bool CustomerCanReach(SlotRef r)
        {
            var acc = r.slot.accessWeb;
            string area = g.store.AreaAt(acc.x, acc.z);
            if (area == "outside") return false;
            if (area != "sales")
            {
                var room = Data.layout.Room(area);
                if (room == null || !room.isPublic) return false;
            }
            return true;
        }

        /// <summary>Chooses the nearest list item that can be found and walks there.</summary>
        void NextItem(Customer c)
        {
            var a = c.agent;
            c.curItem = null;
            c.curRef = null;
            for (int guard = 0; guard < 16; guard++)
            {
                // restroom visit
                if (c.wantsWC && !c.usedWC && g.store.HasRoom("custwc") && g.store.IsPlot(0, 2) && c.basket.Count > 0)
                {
                    c.usedWC = true;
                    if (a.GoTo(-1.8f, -24.5f, P.nav))
                    {
                        c.SetState(CState.WC);
                        return;
                    }
                }
                ListItem bestItem = null;
                SlotRef bestRef = null;
                float bestD = float.MaxValue;
                foreach (var it in c.list)
                {
                    if (it.done || it.tried > 1) continue;
                    foreach (var r in g.shelves.SlotsWith(it.pid))
                    {
                        var st = r.Stock;
                        if (st == null || st.count <= 0) continue;
                        if (r.f.s.broken && r.f.def.coolTarget.HasValue && st.batches.Count == 0) continue;
                        if (!CustomerCanReach(r)) continue;
                        var acc = r.slot.accessWeb;
                        float d = (new Vector2(acc.x - a.pos.x, acc.z - a.pos.z)).sqrMagnitude;
                        if (d < bestD) { bestD = d; bestItem = it; bestRef = r; }
                    }
                }
                if (bestItem == null)
                {
                    // an impulse buy now and then
                    if (c.impulse < 2 && P.Chance(0.25f) && stocked.Count > 0)
                    {
                        var all = new List<string>(stocked);
                        string pid = all[P.rng.Next(all.Count)];
                        if (!InList(c, pid))
                        {
                            c.list.Add(new ListItem { pid = pid, qty = 1 });
                            c.impulse++;
                            continue;
                        }
                    }
                    // everything not found counts as missing
                    foreach (var it in c.list)
                    {
                        if (it.done) continue;
                        it.done = true;
                        c.mood -= 7;
                        c.notes.Add("missing");
                        lostSales[it.pid] = (lostSales.TryGetValue(it.pid, out var n) ? n : 0) + it.qty;
                        if (Data.productMap.TryGetValue(it.pid, out var p)) c.Think("🔍❌ " + ShortName(p));
                    }
                    if (c.shoplifter && c.basket.Count > 0)
                    {
                        // heads for the door without paying
                        var door = NearestEntrance(a.pos.x);
                        if (door != null && a.GoTo(door.x, 2.5f, P.nav))
                        {
                            c.SetState(CState.Steal);
                            return;
                        }
                    }
                    if (c.basket.Count > 0) GoToCheckout(c);
                    else LeaveEmpty(c);
                    return;
                }
                var ac = bestRef.slot.accessWeb;
                if (a.GoTo(ac.x + P.R(-0.15f, 0.15f), ac.z + P.R(-0.1f, 0.1f), P.nav))
                {
                    c.curItem = bestItem;
                    c.curRef = bestRef;
                    c.SetState(CState.Shop);
                    return;
                }
                bestItem.tried++; // no way to get there: try something else
            }
            if (c.basket.Count > 0) GoToCheckout(c);
            else LeaveEmpty(c);
        }

        void StartReach(Customer c)
        {
            if (P.Chance(0.4f))
            {
                // first a look along the shelf
                c.actStep = 0;
                c.actT = P.R(0.6f, 1.4f);
                c.agent.human.Play("look", 0.3f);
            }
            else ReachPose(c);
        }

        void ReachPose(Customer c)
        {
            var h = c.agent.human;
            c.actStep = 1;
            float y = c.curRef != null ? c.curRef.slot.centerWeb.y : 1;
            if (y < 0.45f)
            {
                // bottom shelf: crouch down to it
                h.Play("crouch", 0.45f);
                c.crouched = true;
                c.actT = P.R(1.4f, 2.0f);
            }
            else
            {
                // reach in and look at the product (the documents_take clip)
                float max = h.gender == "f" ? 3.0f : 2.6f;
                h.Play("take", 0.25f, null, 0.3f, max);
                c.actT = max - 0.55f;
            }
        }

        void TakeItem(Customer c)
        {
            var item = c.curItem;
            var r = c.curRef;
            if (item == null || r == null) return;
            var st = r.Stock;
            if (st == null || st.pid != item.pid || st.count <= 0 || g.shelves.Find(r.f, r.slot) != r)
            {
                item.tried++;
                return;
            }
            var p = Data.productMap[item.pid];
            float price = g.shelves.PriceOf(p.id);
            float ratio = p.price > 0 ? price / p.price : 1;
            // reaction to the price
            float accept = 1;
            if (ratio > 1) accept = Mathf.Clamp01(1 - (ratio - 1) * 1.8f / c.sensitivity);
            if (ratio < 0.85f)
            {
                c.mood += 3;
                c.Think("🤑");
            }
            if (P.rng.NextDouble() > accept)
            {
                item.done = true;
                c.mood -= 5;
                c.notes.Add("expensive");
                c.Think("💲😒");
                lostSales[p.id] = (lostSales.TryGetValue(p.id, out var n) ? n : 0) + item.qty;
                return;
            }
            // freshness check: the oldest batch is out of date
            if (g.shelves.ExpiredCount(r) > 0 && st.batches.Count > 0 && st.batches[0].exp > 0 && st.batches[0].exp < S.day)
            {
                item.done = true;
                c.mood -= 14;
                c.notes.Add("expired");
                c.Think("🤢");
                return;
            }
            int qty = item.qty;
            double total = c.Total();
            if (total + price * qty > c.budget) qty = Mathf.Max(0, Mathf.FloorToInt((float)((c.budget - total) / price)));
            if (qty <= 0)
            {
                item.done = true;
                c.Think("💸");
                return;
            }
            var exps = g.shelves.Take(r, qty);
            foreach (var e in exps) c.basket.Add(new BasketItem { pid = p.id, exp = e, price = price, from = r });
            c.ShowItems();
            item.done = exps.Count >= item.qty;
            if (exps.Count > 0)
            {
                c.mood += 2;
                if (r.f.def.id == "promo_stand" || Promo(p.id) > 0) c.mood += 1;
                if (r.f.def.coolTarget.HasValue && r.f.s.raw != null && r.f.s.raw["dirt"].F() > 0.5f)
                {
                    c.mood -= 2;
                    c.notes.Add("dirty");
                }
            }
            else item.tried++;
        }

        /// <summary>Joins the best checkout queue (or gives up when the store has no checkout).</summary>
        public void GoToCheckout(Customer c)
        {
            var counter = g.checkout.PickCounter(c);
            if (counter == null)
            {
                c.Think("❓🧾");
                Abandon(c);
                return;
            }
            c.counter = counter;
            c.SetState(CState.Queue);
            c.waitT = 0;
            g.checkout.Join(counter, c);
        }

        /// <summary>The customer leaves without buying: the items go back to the shelf slots they came from.</summary>
        public void Abandon(Customer c)
        {
            PutBack(c);
            LeaveEmpty(c);
        }

        void PutBack(Customer c)
        {
            foreach (var b in c.basket)
            {
                if (b.from == null) continue;
                var r = g.shelves.Find(b.from.f, b.from.slot);
                if (r == null) continue;
                var st = r.Stock;
                if (st != null && (st.pid == b.pid || st.pid == null || st.count <= 0)) g.shelves.Place(r, b.pid, 1, b.exp);
            }
            c.basket.Clear();
            c.ShowItems();
        }

        public void LeaveEmpty(Customer c)
        {
            c.mood -= 5;
            FinishVisit(c);
        }

        /// <summary>Walks out and writes a review (unhappy customers may first come to complain).</summary>
        public void FinishVisit(Customer c, bool noComplaint = false)
        {
            var a = c.agent;
            if (c.state == CState.Leave || c.state == CState.Exit || c.removed) return;
            var pp = g.player.WebXZ;
            if (!noComplaint && c.state != CState.Complain && c.mood < 32 && c.notes.Count > 0 && P.Chance(0.4f) && TutorialDone
                && !g.checkout.PlayerAtRegister && !g.input.modal && g.store.AreaAt(pp.x, pp.y) == "sales" && !AnyComplaining())
            {
                c.SetState(CState.Complain);
                c.Think("😡", 3);
                Toasts.Show($"{c.name} wants to talk to the manager!", ToastKind.Bad, 3.5f, "😡");
                return;
            }
            // nobody walks out with the store's basket
            if (c.prop.Kind == PropKind.Basket) c.prop.Set(PropKind.None);
            Review(c);
            var door = NearestEntrance(a.pos.x);
            c.SetState(CState.Leave);
            a.maxSpeed = c.insideSpeed;
            if (door == null || !a.GoTo(door.x + P.R(-0.4f, 0.4f), 1.8f, P.nav)) GoExit(c);
        }

        bool AnyComplaining()
        {
            foreach (var o in list) if (o.state == CState.Complain && !o.removed) return true;
            return false;
        }

        void Review(Customer c)
        {
            float mood = Mathf.Clamp(c.mood, 0, 100);
            int stars = Mathf.Clamp(Mathf.FloorToInt(mood / 20 + 0.3f + 0.5f), 1, 5);
            S.today.satSum += mood;
            S.today.satCount++;
            S.reputation = Mathf.Clamp(S.reputation * 0.96f + stars * 0.04f, 0.5f, 5);
            if (mood >= 80) c.Think("😊");
            else if (mood < 40) c.Think("😠");
            // keep a few written reviews
            if (!P.Chance(0.35f) && stars > 2) return;
            string text;
            if (stars >= 4) text = RandomReview("great");
            else if (stars == 3) text = RandomReview("ok");
            else if (c.notes.Contains("refund")) text = "They refused to refund a faulty product. Never again.";
            else if (c.notes.Contains("missing")) text = "Shelves were empty! Could not find what I needed.";
            else if (c.notes.Contains("expensive")) text = "Way too expensive.";
            else if (c.notes.Contains("expired")) text = "Found expired food. Gross.";
            else if (c.notes.Contains("dirty")) text = "The store was dirty.";
            else if (c.notes.Contains("wait")) text = "I waited forever at the checkout.";
            else if (c.notes.Contains("change")) text = "The cashier gave me the wrong change!";
            else text = RandomReview("bad");
            if (text == null) return;
            var arr = S.raw["reviews"];
            if (arr.kind != JNode.Kind.Array)
            {
                arr = JNode.Arr();
                S.raw.Set("reviews", arr);
            }
            arr.list.Insert(0, JNode.Obj().Set("day", JNode.Of(S.day)).Set("stars", JNode.Of(stars)).Set("text", JNode.Of(text)).Set("name", JNode.Of(c.name)));
            while (arr.list.Count > 40) arr.list.RemoveAt(arr.list.Count - 1);
        }

        string RandomReview(string kind)
        {
            var arr = Data.reviews != null ? Data.reviews[kind].Strings() : null;
            return arr != null && arr.Length > 0 ? arr[P.rng.Next(arr.Length)] : null;
        }

        /// <summary>The player (or a security guard) stops a shoplifter: the goods go back on the shelves.</summary>
        public void CatchThief(Customer c, bool byPlayer)
        {
            if (c.state != CState.Steal) return;
            PutBack(c);
            c.agent.Stop();
            c.SetState(CState.Caught);
            c.agent.human.Play("talk", 0.3f);
            c.Think("😳", 2.5f);
            Toasts.Show(byPlayer ? "You stopped a shoplifter! Items recovered." : "Security caught a shoplifter!", ToastKind.Good, 3, "🚨");
            g.eco.AddXP(byPlayer ? 15 : 5, c.agent.pos + new Vector3(0, 1.8f, 0));
        }

        /// <summary>The player says hello: a wave back and a slightly happier customer.</summary>
        public void Greet(Customer c)
        {
            if (!c.greeted)
            {
                c.greeted = true;
                c.mood = Mathf.Min(100, c.mood + 4);
            }
            c.Think("👋", 1.5f);
            var a = c.agent;
            if (a.arrived && c.state != CState.Reach && c.state != CState.Basket && c.state != CState.Counter)
            {
                var pp = g.player.WebXZ;
                a.faceYaw = Mathf.Atan2(pp.x - a.pos.x, pp.y - a.pos.z);
                a.human.Play("wave", 0.25f);
                c.posed = true;
            }
        }

        /// <summary>A customer complaint was answered (voucher, apology or "not my problem").</summary>
        public void ResolveComplaint(Customer c, float mood, float rep, double cost, string msg, float xp)
        {
            if (c.removed || c.state != CState.Complain) return;
            if (cost > 0) g.eco.Spend(cost, "compensation");
            c.mood += mood;
            S.reputation = Mathf.Clamp(S.reputation + rep, 0.5f, 5);
            c.agent.human.Play(c.agent.human.idleState, 0.4f);
            c.Think(mood > 10 ? "🙂" : "😤", 2.5f);
            Toasts.Show(msg, mood > 0 ? ToastKind.Good : ToastKind.Bad, 3, mood > 0 ? "🤝" : "😤");
            if (xp > 0) g.eco.AddXP(xp, c.agent.pos + new Vector3(0, 1.8f, 0));
            FinishVisit(c, true);
        }

        /// <summary>What the customer complains about (the worst thing that happened).</summary>
        public static string ComplaintText(Customer c)
        {
            if (c.notes.Contains("refund")) return "You refused to refund a faulty product! I want my money back.";
            if (c.notes.Contains("expired")) return "I found expired food on your shelves. That is disgusting!";
            if (c.notes.Contains("change")) return "The cashier gave me the wrong change!";
            if (c.notes.Contains("wait")) return "I waited forever at the checkout. Hire more cashiers!";
            if (c.notes.Contains("missing")) return "I could not find half of the things on my list! Your shelves are empty.";
            if (c.notes.Contains("dirty")) return "This place is dirty. Do you ever clean the floor?";
            if (c.notes.Contains("expensive")) return "Your prices are way too high. I can get this cheaper elsewhere!";
            return "I could not find half of the things on my list! Your shelves are empty.";
        }

        /// <summary>The day ends: everybody still shopping puts the items back and leaves (with a review).</summary>
        public void EveryoneLeaves()
        {
            foreach (var c in list)
            {
                if (c.removed) continue;
                if (g.checkout != null) g.checkout.LeaveQueue(c);
                if (c.basket.Count > 0 && c.state != CState.Steal)
                {
                    PutBack(c);
                    c.mood -= 5;
                    Review(c);
                }
            }
            ClearAll();
        }

        /// <summary>Removes every customer (another game was loaded).</summary>
        public void ClearAll()
        {
            foreach (var c in list)
            {
                c.removed = true;
                P.Despawn(c.agent);
            }
            list.Clear();
            lostSales.Clear();
            spawnAcc = 0;
            varietyT = 0;
        }

        // ------------------------------------------------------------------ the store's state
        void NoticeStore(Customer c)
        {
            float clean = Cleanliness();
            if (clean < 0.55f)
            {
                c.mood -= (0.55f - clean) * 40;
                c.notes.Add("dirty");
                c.Think("🤢");
            }
            // power cuts and the indoor temperature come with the power system (M3)
            if (S.HasUpgrade("music")) c.mood += 3;
            if (S.HasUpgrade("premium")) c.mood += 6;
            c.mood += Beauty() * 0.8f;
        }

        /// <summary>Decoration bonus of plants, posters and the like (0..8).</summary>
        public float Beauty()
        {
            float b = 0;
            foreach (var f in g.furniture.items.Values) b += f.def.beauty;
            return Mathf.Min(8, b);
        }

        const int GX0 = -16, GZ0 = -32, GW = 80, GH = 32; // the dirt grid of the cleaning system (1 m cells)

        static int DirtCell(float x, float z)
        {
            int cx = Mathf.FloorToInt(x - GX0), cz = Mathf.FloorToInt(z - GZ0);
            if (cx < 0 || cz < 0 || cx >= GW || cz >= GH) return -1;
            return cz * GW + cx;
        }

        /// <summary>0 (filthy) .. 1 (spotless): dirty floors, spills, litter, full trash bins and a dirty restroom.</summary>
        public float Cleanliness()
        {
            var raw = S.raw;
            var dirt = raw["dirt"];
            float sum = 0;
            int n = 0;
            if (dirt.kind == JNode.Kind.Array && dirt.Count == GW * GH)
            {
                foreach (var k in S.plots)
                {
                    int comma = k.IndexOf(',');
                    if (comma < 0 || !int.TryParse(k.Substring(0, comma), out int pc) || !int.TryParse(k.Substring(comma + 1), out int pr)) continue;
                    for (int z = 0; z < 8; z += 2)
                        for (int x = 0; x < 8; x += 2)
                        {
                            int i = DirtCell(pc * 8 + x + 0.5f, -pr * 8 - z - 0.5f);
                            if (i >= 0) { sum += dirt[i].F(); n++; }
                        }
                }
            }
            float avg = n > 0 ? sum / n : 0;
            int litter = 0;
            foreach (var b in g.boxes.items.Values)
            {
                if (b.held || b.go == null) continue;
                string kind = b.s.kind ?? "box";
                if (kind == "litter") { litter++; continue; }
                if (kind != "box" || b.s.count > 0) continue;
                var w = WS.FromU(b.go.transform.position);
                if (g.store.AreaAt(w.x, w.z) == "sales") litter++;
            }
            int fullBins = 0;
            foreach (var f in g.furniture.items.Values)
                if (f.def.interact == "trash" && f.s.raw != null && f.s.raw["fill"].F() >= 10) fullBins++;
            int spills = raw["spills"].Count;
            float wc = raw["wcDirt"]["cust"].F();
            return Mathf.Clamp01(1 - avg * 1.5f - spills * 0.05f - litter * 0.025f - fullBins * 0.06f - wc * 0.12f);
        }

        /// <summary>An object in the save that later systems own (wcDirt...), created when missing.</summary>
        static JNode RawObj(JNode raw, string key)
        {
            var o = raw[key];
            if (o.kind != JNode.Kind.Object)
            {
                o = JNode.Obj();
                raw.Set(key, o);
            }
            return o;
        }

        static string ShortName(ProductDef p)
        {
            var w = p.name.Split(' ');
            return w.Length > 1 ? w[w.Length - 1] : p.name;
        }
    }
}
