// Ordering from suppliers and truck deliveries to the delivery spot, or inside the warehouse with the loading
// dock upgrade (port of game/Orders.ts). The truck drives in on the near lane, unloads the boxes one by one
// and drives away; street traffic waits behind it. With the pallet jack or the forklift, orders of three boxes or
// more come stacked on a pallet, and the driver takes empty pallets back.
using System.Collections.Generic;
using UnityEngine;

namespace Supermarket
{
    public class OrderSystem : MonoBehaviour
    {
        const float REAL_SEC_STANDARD = 32, REAL_SEC_EXPRESS = 9;

        /// <summary>One thing the driver unloads: a product box, a flat-pack, or the pallet they go on.</summary>
        class Drop { public string pid, fid; public bool pallet; }

        class Truck
        {
            public Transform root;
            public OrderState order;
            public float x, t, speed;
            public string phase; // in, unload, out
            public readonly Queue<Drop> queue = new Queue<Drop>();
            public Transform[] wheels;
            // the delivery pallet: where it was put down and how high each of its four stacks is (web y)
            public BoxRT pallet;
            public Vector3 palletAt;
            public int onPallet;
            public readonly float[] stackTop = new float[4];
        }

        GameRoot g;
        readonly List<Truck> trucks = new List<Truck>();
        readonly Dictionary<int, float> timers = new Dictionary<int, float>();
        static Mesh truckMesh, wheelMesh;

        public static OrderSystem Create(GameRoot g)
        {
            var go = new GameObject("Orders");
            go.transform.SetParent(g.transform, false);
            var o = go.AddComponent<OrderSystem>();
            o.g = g;
            return o;
        }

        GameState S => g.state;

        public static double LinePrice(OrderLine l)
        {
            if (l.pid != null && Data.productMap.TryGetValue(l.pid, out var p)) return Util.R2(p.cost * p.perBox * l.qty);
            if (l.fid != null && Data.furnMap.TryGetValue(l.fid, out var f)) return f.price * l.qty;
            return 0;
        }

        public bool Place(List<OrderLine> lines, bool express)
        {
            double goods = 0, stockCost = 0;
            foreach (var l in lines)
            {
                goods += LinePrice(l);
                if (l.pid != null) stockCost += LinePrice(l);
            }
            goods = Util.R2(goods);
            stockCost = Util.R2(stockCost);
            double fee = express ? Data.Cfg("expressFee", 15) : Data.Cfg("deliveryFee", 3);
            if (!g.eco.CanAfford(goods + fee))
            {
                Toasts.Show("Not enough money for this order", ToastKind.Bad);
                GameAudio.Play("error");
                return false;
            }
            double furnCost = Util.R2(goods - stockCost);
            if (stockCost > 0) g.eco.Spend(stockCost, "stock");
            if (furnCost > 0) g.eco.Spend(furnCost, "furniture");
            g.eco.Spend(fee, "delivery");
            var o = new OrderState
            {
                uid = Uid.Next(), placedDay = S.day, placedMin = S.minutes, etaDay = S.day, etaMin = S.minutes,
                total = Util.R2(goods + fee), status = "pending", express = express,
            };
            o.lines.AddRange(lines);
            S.orders.Add(o);
            timers[o.uid] = express ? REAL_SEC_EXPRESS : REAL_SEC_STANDARD;
            GameAudio.Play("chaching");
            Toasts.Show($"Order placed! The truck arrives in ~{(express ? "a few seconds" : "half a minute")}.", ToastKind.Good, 3, "🚚");
            g.tutorial?.Event("order");
            return true;
        }

        /// <summary>The truck is late (stuck in traffic): sec more real seconds.</summary>
        public void Delay(int uid, float sec)
        {
            if (timers.TryGetValue(uid, out var t)) timers[uid] = t + sec;
        }

        public float SecondsLeft(int uid) => timers.TryGetValue(uid, out var t) ? Mathf.Max(0, t) : 0;

        /// <summary>Delivers all pending orders right away (rewarded ad perk).</summary>
        public void RushAll()
        {
            foreach (var o in S.orders) if (o.status == "pending") timers[o.uid] = 0.5f;
        }

        /// <summary>After loading a game: orders on the way arrive a few seconds later.</summary>
        public void Load()
        {
            foreach (var t in trucks) if (t.root != null) Destroy(t.root.gameObject);
            trucks.Clear();
            timers.Clear();
            S.orders.RemoveAll(o => o.status == "delivered");
            foreach (var o in S.orders)
            {
                o.status = "pending";
                timers[o.uid] = 6;
            }
        }

        public void Tick(float dt)
        {
            foreach (var o in S.orders)
            {
                if (o.status != "pending") continue;
                float t = (timers.TryGetValue(o.uid, out var v) ? v : REAL_SEC_STANDARD) - dt;
                timers[o.uid] = t;
                // one truck at a time at the delivery spot: the next one comes when the last one leaves
                bool busy = trucks.Exists(tr => tr.phase != "out");
                if (t <= 0 && !busy)
                {
                    o.status = "arriving";
                    SpawnTruck(o);
                    break; // one truck per frame; the list changes
                }
            }
            for (int i = trucks.Count - 1; i >= 0; i--) UpdateTruck(trucks[i], dt);
            // the engine rumble of the nearest delivery truck
            float eng = 0;
            var pp = g.player.WebXZ;
            foreach (var tr in trucks)
            {
                float dx = tr.x - pp.x, dz = Data.street.laneNear - pp.y;
                eng = Mathf.Max(eng, Mathf.Clamp01(1 - Mathf.Sqrt(dx * dx + dz * dz) / 30));
            }
            // (a truck on the street is heard only faintly through the store's walls)
            GameAudio.SetLoop("engine", Mathf.Max(eng * 0.6f * GameAudio.OutdoorGain, g.forklift != null ? g.forklift.EngineLevel : 0));
        }

        /// <summary>Truck positions (web x, z) that street traffic must not drive through.</summary>
        public void AddBlockers(List<Vector2> into)
        {
            foreach (var t in trucks) into.Add(new Vector2(t.x, Data.street.laneNear));
        }

        // ------------------------------------------------------------------ the truck
        void BuildMeshes()
        {
            if (truckMesh != null) return;
            var b = new MeshBuild();
            Color C(string h) => Data.HexLinear(h);
            // cab faces -X (the driving direction)
            b.Box(2.2f, 2.0f, 2.3f, C("#e9eef2"), -3.2f, 1.45f, 0);
            b.Box(0.08f, 0.9f, 2.0f, C("#1e2a33"), -4.33f, 1.85f, 0);
            b.Box(1.3f, 0.65f, 0.05f, C("#1e2a33"), -3.2f, 1.9f, 1.16f);
            b.Box(1.3f, 0.65f, 0.05f, C("#1e2a33"), -3.2f, 1.9f, -1.16f);
            b.Box(0.15f, 0.25f, 2.2f, C("#cfd8dc"), -4.32f, 0.7f, 0);
            b.Box(0.05f, 0.15f, 0.4f, C("#fff8e1"), -4.35f, 0.85f, 0.8f);
            b.Box(0.05f, 0.15f, 0.4f, C("#fff8e1"), -4.35f, 0.85f, -0.8f);
            // cargo box
            b.BoxB(5.6f, 2.9f, 2.45f, C("#fafafa"), 0.8f, 0.75f, 0);
            b.BoxB(5.6f, 0.35f, 2.47f, C("#d23b2c"), 0.8f, 0.75f, 0);
            b.Box(0.06f, 2.8f, 2.4f, C("#cfd8dc"), 3.62f, 2.2f, 0);
            b.Box(0.08f, 0.2f, 0.2f, C("#e53935"), 3.65f, 1.0f, 1.0f);
            b.Box(0.08f, 0.2f, 0.2f, C("#e53935"), 3.65f, 1.0f, -1.0f);
            b.BoxB(7.6f, 0.3f, 2.0f, C("#37474f"), -0.2f, 0.45f, 0);
            truckMesh = b.ToMesh("delivery_truck");
            var w = new MeshBuild();
            w.Cyl(0.48f, 0.32f, C("#1b1b1b"), Vector3.zero, Vector3.forward, 14);
            w.Cyl(0.26f, 0.34f, C("#9ea7ad"), Vector3.zero, Vector3.forward, 10);
            wheelMesh = w.ToMesh("truck_wheel");
        }

        Transform BuildTruck(out Transform[] wheels)
        {
            BuildMeshes();
            var root = new GameObject("delivery_truck").transform;
            root.SetParent(transform, false);
            var body = new GameObject("body");
            body.transform.SetParent(root, false);
            body.AddComponent<MeshFilter>().sharedMesh = truckMesh;
            var mat = Mats.Lit("truck", Color.white, null, null, 0.45f, 0.1f);
            g.dayNight.RegisterOutdoor(mat);
            body.AddComponent<MeshRenderer>().sharedMaterial = mat;
            var list = new List<Transform>();
            foreach (var wx in new[] { -3.2f, 1.4f, 2.6f })
                foreach (var wz in new[] { -1.05f, 1.05f })
                {
                    var wgo = new GameObject("wheel");
                    wgo.transform.SetParent(root, false);
                    wgo.transform.localPosition = WS.U(wx, 0.48f, wz);
                    wgo.AddComponent<MeshFilter>().sharedMesh = wheelMesh;
                    wgo.AddComponent<MeshRenderer>().sharedMaterial = mat;
                    list.Add(wgo.transform);
                }
            wheels = list.ToArray();
            // logo on both sides of the cargo box
            var font = Mats.GetFont("LilitaOne");
            if (font != null)
                for (int side = -1; side <= 1; side += 2)
                {
                    var tgo = new GameObject("logo");
                    tgo.transform.SetParent(root, false);
                    var tm = tgo.AddComponent<TextMesh>();
                    tm.font = font;
                    tm.richText = true;
                    tm.text = "FRESH DELIVERY\n<size=40><color=#37474f>Groceries · Daily · Fast</color></size>";
                    tm.fontSize = 96;
                    tm.characterSize = 0.05f;
                    tm.anchor = TextAnchor.MiddleCenter;
                    tm.alignment = TextAlignment.Center;
                    tm.color = UiKit.Hex("#d23b2c");
                    tgo.GetComponent<MeshRenderer>().sharedMaterial = Mats.Text(font);
                    // web +z side faces Unity -z (TextMesh reads from -Z with no rotation)
                    tgo.transform.localPosition = WS.U(0.8f, 2.45f, side * 1.24f);
                    tgo.transform.localRotation = Quaternion.Euler(0, side > 0 ? 0 : 180, 0);
                }
            return root;
        }

        void SpawnTruck(OrderState o)
        {
            var tr = new Truck { order = o, x = 130, phase = "in", speed = 11 };
            tr.root = BuildTruck(out tr.wheels);
            int boxesCount = 0;
            foreach (var l in o.lines) if (l.pid != null) boxesCount += l.qty;
            if ((S.HasUpgrade("palletjack") || S.HasUpgrade("forklift")) && boxesCount >= 3) tr.queue.Enqueue(new Drop { pallet = true });
            foreach (var l in o.lines)
                for (int i = 0; i < l.qty; i++) tr.queue.Enqueue(new Drop { pid = l.pid, fid = l.fid });
            tr.root.position = WS.U(tr.x, Data.street.roadY, Data.street.laneNear);
            trucks.Add(tr);
            GameAudio.Play("horn", new Vector3(Data.layout.deliverySpot.x, 0, 8), 0.6f);
        }

        void UpdateTruck(Truck tr, float dt)
        {
            float stopX = Data.layout.deliverySpot.x - 2.2f;
            tr.t += dt;
            float moved = 0;
            if (tr.phase == "in")
            {
                float dist = tr.x - stopX;
                float v = Mathf.Min(tr.speed, Mathf.Max(0.6f, dist * 0.9f));
                moved = v * dt;
                tr.x -= moved;
                if (dist <= 0.05f)
                {
                    tr.x = stopX;
                    tr.phase = "unload";
                    tr.t = 0;
                    GameAudio.Play("reverse", new Vector3(tr.x, 0, 8), 0.4f);
                    CollectEmptyPallets();
                }
            }
            else if (tr.phase == "unload")
            {
                if (tr.t > 0.9f && tr.queue.Count > 0)
                {
                    tr.t = 0.55f;
                    DropItem(tr, tr.queue.Dequeue());
                }
                else if (tr.queue.Count == 0 && tr.t > 1.6f)
                {
                    tr.phase = "out";
                    tr.t = 0;
                    tr.order.status = "delivered";
                    S.orders.Remove(tr.order);
                    timers.Remove(tr.order.uid);
                    Toasts.Show("Delivery arrived! Boxes are at the delivery spot.", ToastKind.Good, 3, "📦");
                    g.tutorial?.Event("delivered");
                    var ds = Data.layout.deliverySpot;
                    Markers.Add("delivery", new Vector3(ds.x, 1.6f, ds.y), "📦", 25);
                }
            }
            else
            {
                tr.speed = Mathf.Min(12, 2 + tr.t * 4);
                moved = tr.speed * dt;
                tr.x -= moved;
                if (tr.x < -170)
                {
                    Destroy(tr.root.gameObject);
                    trucks.Remove(tr);
                    return;
                }
            }
            tr.root.position = WS.U(tr.x, Data.street.roadY, Data.street.laneNear);
            // wheels roll around the web z axis while driving towards -x
            if (moved > 0) foreach (var w in tr.wheels) w.Rotate(0, 0, moved / 0.48f * Mathf.Rad2Deg, Space.Self);
        }

        bool Dock => S.HasUpgrade("loadingdock") && S.rooms.Contains("storage");
        static readonly Vector2 DockPallet = new Vector2(-4.5f, -2.2f);

        /// <summary>The driver takes back the empty pallets lying at the delivery spot (or the loading dock).</summary>
        void CollectEmptyPallets()
        {
            var ds = Data.layout.deliverySpot;
            var spots = new List<Vector2> { ds };
            if (Dock) spots.Add(DockPallet);
            var take = new List<int>();
            foreach (var b in g.boxes.items.Values)
            {
                if (b.Kind != "pallet" || b.held || b.go == null || b.rb.isKinematic || take.Count >= 6) continue;
                var p = b.WebPos;
                bool near = false;
                foreach (var sp in spots) if ((new Vector2(p.x, p.z) - sp).sqrMagnitude < 7 * 7) near = true;
                if (!near || g.pallets == null || g.pallets.RidersOf(b).Count > 0) continue;
                take.Add(b.s.uid);
            }
            foreach (var uid in take) g.RemoveBox(uid);
            if (take.Count > 0) Toasts.Show(take.Count == 1 ? "The driver took the empty pallet back" : $"The driver took {take.Count} empty pallets back", ToastKind.Info, 3, "🪵");
        }

        /// <summary>Puts the delivery pallet down: on the free floor near the spot, or on top of things when it is full.</summary>
        void DropPallet(Truck tr)
        {
            var ds = Data.layout.deliverySpot;
            var at = Dock ? DockPallet : new Vector2(ds.x + 1.0f, ds.y);
            bool free = g.pallets != null && g.pallets.FreeSpot(at.x, at.y, out at);
            float gy = Pallets.GroundY(at.x, at.y);
            var bs = new BoxState { uid = Uid.Next(), pid = "apple", count = 0, exp = 0, x = at.x, y = free ? gy : gy + 0.7f, z = at.y, ry = 0, kind = "pallet" };
            var rt = g.AddBox(bs);
            // boxes only get stacked on a pallet that lies flat on the floor
            tr.pallet = free ? rt : null;
            tr.palletAt = new Vector3(at.x, gy, at.y);
            tr.onPallet = 0;
            for (int i = 0; i < 4; i++) tr.stackTop[i] = gy + rt.size.y;
            GameAudio.Play("thud", tr.palletAt, 0.7f);
        }

        /// <summary>Stacks a product box on the delivery pallet (2 x 2 stacks, two high). False when it is full or was moved.</summary>
        bool StackOnPallet(Truck tr, ProductDef p, int uid)
        {
            var pal = tr.pallet;
            if (pal == null || pal.go == null || pal.held || pal.rb.isKinematic || tr.onPallet >= 8) return false;
            var w = pal.WebPos;
            if ((new Vector2(w.x, w.z) - new Vector2(tr.palletAt.x, tr.palletAt.z)).sqrMagnitude > 0.05f * 0.05f) return false;
            int k = tr.onPallet++;
            int stack = k % 4;
            var size = BoxSystem.BoxSizeFor(p);
            // side by side with a small gap, so neighbouring boxes never overlap
            float x = tr.palletAt.x + ((stack % 2) - 0.5f) * 2 * Mathf.Max(0.28f, size.x / 2 + 0.005f);
            float z = tr.palletAt.z + ((stack / 2) - 0.5f) * 2 * Mathf.Max(0.23f, size.z / 2 + 0.005f);
            float y = tr.stackTop[stack] + 0.004f;
            tr.stackTop[stack] = y + size.y;
            var bs = new BoxState { uid = uid, pid = p.id, count = DeliveredCount(p), exp = p.shelfLife > 0 ? S.day + p.shelfLife : 0, x = x, y = y, z = z, ry = 0, kind = "box" };
            g.AddBox(bs);
            GameAudio.Play("thud", new Vector3(x, 0, z), 0.6f);
            return true;
        }

        void DropItem(Truck tr, Drop item)
        {
            if (item.pallet)
            {
                DropPallet(tr);
                return;
            }
            bool dock = Dock;
            int n = g.boxes.items.Count;
            var ds = Data.layout.deliverySpot;
            float x, z;
            if (dock)
            {
                x = -6.5f + (n % 5) * 0.8f + Random.Range(-0.1f, 0.1f);
                z = -1.6f - (n / 5 % 4) * 0.8f;
            }
            else
            {
                x = ds.x + Random.Range(-2.0f, 2.0f);
                z = ds.y + Random.Range(-1.1f, 1.3f);
            }
            int uid = Uid.Next();
            if (item.pid != null && Data.productMap.ContainsKey(item.pid))
            {
                var p = Data.productMap[SupplierIssues(item.pid)];
                if (StackOnPallet(tr, p, uid)) return;
                var bs = new BoxState { uid = uid, pid = p.id, count = DeliveredCount(p), exp = p.shelfLife > 0 ? S.day + p.shelfLife : 0, x = x, y = 1.4f, z = z, ry = Random.Range(-0.3f, 0.3f), kind = "box" };
                g.AddBox(bs, new Vector3(Random.Range(-0.4f, 0.4f), 0.5f, -1.2f));
            }
            else if (item.fid != null)
            {
                var bs = new BoxState { uid = uid, pid = "apple", count = 0, exp = 0, x = x, y = 1.4f, z = z, ry = Random.Range(-0.2f, 0.2f), kind = "furniture", furn = item.fid };
                g.AddBox(bs, new Vector3(0, 0.5f, -1.0f));
            }
            GameAudio.Play("thud", new Vector3(x, 0, z), 0.7f);
        }

        /// <summary>Occasionally the supplier sends the wrong product (you keep it, the ordered one is refunded).</summary>
        string SupplierIssues(string pid)
        {
            if (S.level < 3 || !S.tutorialDone || Random.value > 0.035f) return pid;
            var ordered = Data.productMap[pid];
            var options = Data.products.FindAll(p => p.id != pid && p.category == ordered.category && p.level <= S.level + 5 && string.IsNullOrEmpty(p.season));
            if (options.Count == 0) return pid;
            var got = options[Random.Range(0, options.Count)];
            double refund = Util.R2(ordered.cost * ordered.perBox);
            g.eco.Earn(refund, "refund");
            Toasts.Show($"Supplier mix-up: got {got.name} instead of {ordered.name}. Refunded {Util.Money(refund)}. Keep and sell the box.", ToastKind.Info, 6);
            return got.id;
        }

        /// <summary>Sometimes a few items arrive damaged: they are discarded and the supplier credits them.</summary>
        int DeliveredCount(ProductDef p)
        {
            bool fragile = p.shape == "eggs" || p.shape == "jar" || p.shape == "bottle" || p.shape == "berries";
            if (!S.tutorialDone || Random.value > (fragile ? 0.08f : 0.025f)) return p.perBox;
            int broken = Mathf.Min(p.perBox - 1, 1 + Random.Range(0, 2));
            double credit = Util.R2(broken * p.cost);
            g.eco.Earn(credit, "refund");
            S.AddStat("damaged", broken);
            Toasts.Show($"{broken} x {p.name} arrived damaged. Supplier credited {Util.Money(credit)}.", ToastKind.Info, 5);
            return p.perBox - broken;
        }
    }
}
