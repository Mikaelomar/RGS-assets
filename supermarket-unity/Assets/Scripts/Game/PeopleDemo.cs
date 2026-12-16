// The realistic people of the Unity version before the full customer simulation is ported: pedestrians on
// both sidewalks (some stop to text or to look at the shop windows), shoppers who come in through the
// entrance, take a basket from the basket stand, browse the stocked shelves (look around, reach for a product),
// queue at the checkout, put the basket on the counter, pay and leave with a shopping bag, and a cashier who
// serves them. Milestone 2 replaces the shopper plan with the port of game/Customers.ts and game/Checkout.ts
// (shopping lists, prices, mood, payments); Agent, NavGrid and HumanAnimator stay.
using System.Collections.Generic;
using Supermarket.Characters;
using UnityEngine;

namespace Supermarket
{
    [DefaultExecutionOrder(200)] // LateUpdate after HumanAnimator: carried props follow this frame's pose
    public class PeopleDemo : MonoBehaviour
    {
        enum Phase { Walk, Pause, Approach, Enter, ToStand, TakeBasket, Browse, Look, Take, ToQueue, Queue, Unload, Pay, Leave, Exit }
        enum Prop { None, Basket, Bag }

        sealed class Person
        {
            public Agent agent;
            public AvatarDef def;
            public bool shopper;
            public Phase phase;
            public float timer;
            public readonly List<SlotRT> targets = new List<SlotRT>();
            public int targetIdx;
            public float exitX, exitZ, pauseX = float.NaN, standFace, outsideSpeed, insideSpeed;
            public Vector2 door;
            public Prop prop;
            public Transform propT, hand;
            public bool propPlaced;
        }

        /// <summary>How many people walk past on the sidewalks in the daytime (a couple at night).</summary>
        public int maxPedestrians = 7;
        /// <summary>How many shoppers can be on their way or in the store at once while it is open.</summary>
        public int maxShoppers = 6;
        /// <summary>A cashier serves the first checkout (until hiring staff is ported).</summary>
        public bool demoCashier = true;
        public NavGrid nav;

        GameRoot g;
        readonly System.Random rng = new System.Random(20240611);
        readonly List<Person> people = new List<Person>();
        readonly List<Agent> agents = new List<Agent>();
        readonly List<Person> queue = new List<Person>();
        readonly HashSet<string> inUse = new HashSet<string>();
        Agent cashier;
        FurnRT checkout, basketStand;
        Vector3 cashierSpot, paySpot;
        Mesh basketMesh, bagMesh;
        Material propMat;
        float pedestrianT = 1.5f, shopperT = 3f;
        bool wasOpen;
        int nearShoppers;

        // sidewalk stretches where a pedestrian may stop (away from the entrances at x = 12 and 44)
        static readonly Vector2[] pauseRanges = { new Vector2(-24, 4), new Vector2(18, 38), new Vector2(50, 70) };

        public static PeopleDemo Create(GameRoot g)
        {
            var go = new GameObject("People");
            go.transform.SetParent(g.transform, false);
            var p = go.AddComponent<PeopleDemo>();
            p.g = g;
            p.nav = new NavGrid(g.store);
            CharacterLibrary.Load();
            p.FurnitureChanged();
            // the street is not empty when the game starts
            for (int i = 0; i < 4; i++) p.SpawnPedestrian(true);
            return p;
        }

        float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        bool Chance(float p) => rng.NextDouble() < p;

        /// <summary>Call after furniture is added, moved or removed: rebuilds the walkable grid and finds the checkout.</summary>
        public void FurnitureChanged()
        {
            nav.MarkDirty();
            checkout = null;
            basketStand = null;
            foreach (var rt in g.furniture.items.Values)
            {
                if (rt.hidden) continue;
                if (rt.def.id == "checkout" && checkout == null) checkout = rt;
                else if (rt.def.id == "basket_stand" && basketStand == null) basketStand = rt;
            }
            if (checkout != null)
            {
                cashierSpot = checkout.world.MultiplyPoint3x4(new Vector3(Data.checkoutCashier.x, 0, Data.checkoutCashier.y));
                paySpot = checkout.world.MultiplyPoint3x4(new Vector3(Data.checkoutPay.x, 0, Data.checkoutPay.y));
            }
            LayoutQueue();
        }

        /// <summary>Removes every shopper and pedestrian and starts over (after loading another game).</summary>
        public void ResetAll()
        {
            foreach (var p in people) Despawn(p);
            people.Clear();
            queue.Clear();
            nearShoppers = 0;
            wasOpen = g.state.open;
            pedestrianT = 1.5f;
            shopperT = 3f;
            FurnitureChanged();
            for (int i = 0; i < 4; i++) SpawnPedestrian(true);
        }

        /// <summary>Queue position k (0 = paying at the counter), in web space.</summary>
        Vector3 QueueSpot(int k)
        {
            if (k <= 0) return paySpot;
            var q0 = Data.checkoutQueue0;
            return checkout.world.MultiplyPoint3x4(new Vector3(q0.x - (k - 1) * 0.85f, 0, q0.y));
        }

        HashSet<string> InUse()
        {
            inUse.Clear();
            foreach (var p in people) if (p.def != null) inUse.Add(p.def.id);
            return inUse;
        }

        Agent SpawnAgent(AvatarDef def, float x, float z, float yaw, float speed, bool staff)
        {
            var human = CharacterLibrary.Spawn(def, transform);
            human.idleState = Chance(0.5f) ? "idle" : "idle2";
            float s = def != null && def.gender == "m" ? R(0.96f, 1.04f) : R(0.95f, 1.03f);
            human.transform.localScale = new Vector3(s, s, s);
            var a = new Agent(human, rng) { staff = staff, maxSpeed = speed };
            a.Place(x, z, yaw);
            agents.Add(a);
            return a;
        }

        void Despawn(Person p)
        {
            agents.Remove(p.agent);
            if (queue.Remove(p)) LayoutQueue();
            if (p.agent.human != null) Destroy(p.agent.human.gameObject);
        }

        // ------------------------------------------------------------------ spawning
        void SpawnPedestrian(bool midway)
        {
            var def = CharacterLibrary.Pick("customer", rng, null, InUse());
            if (def == null) return;
            bool east = Chance(0.5f);
            bool far = Chance(0.3f);
            // store side between the shop front and the lamp posts (z 4.5); far side between the lamps and the trees
            float z = far ? R(16.5f, 17.3f) : R(1.4f, 3.9f);
            float x = midway ? R(-28, 76) : east ? R(-52, -34) : R(84, 106);
            float speed = def.gender == "m" ? R(1.0f, 1.3f) : R(1.05f, 1.35f);
            var p = new Person
            {
                def = def,
                phase = Phase.Walk,
                exitX = east ? R(86, 108) : R(-54, -36),
                exitZ = far ? Mathf.Clamp(z + R(-0.3f, 0.3f), 16.45f, 17.35f) : Mathf.Clamp(z + R(-0.4f, 0.4f), 1.3f, 4.0f),
                outsideSpeed = speed,
            };
            p.agent = SpawnAgent(def, x, z, east ? Mathf.PI / 2 : -Mathf.PI / 2, speed, false);
            if (!p.agent.GoTo(p.exitX, p.exitZ, nav)) { Despawn(p); return; }
            if (!far && Chance(0.3f))
            {
                var r = pauseRanges[rng.Next(pauseRanges.Length)];
                float px = R(r.x, r.y);
                if (px > Mathf.Min(x, p.exitX) + 4 && px < Mathf.Max(x, p.exitX) - 4) p.pauseX = px;
            }
            if (Chance(0.2f)) GiveProp(p, Prop.Bag);
            people.Add(p);
        }

        bool EntranceDoor(float x, out Vector2 door)
        {
            door = Vector2.zero;
            float best = float.MaxValue;
            foreach (var d in Data.layout.doors)
            {
                if (d.kind != "auto") continue;
                if (d.plot != null && !g.store.IsPlot(d.plot[0], d.plot[1])) continue;
                float dist = Mathf.Abs(d.x - x);
                if (dist < best) { best = dist; door = new Vector2(d.x, d.z); }
            }
            return best < float.MaxValue;
        }

        void SpawnShopper(bool near)
        {
            var def = CharacterLibrary.Pick("customer", rng, null, InUse());
            if (def == null) return;
            bool fromWest = Chance(0.5f);
            float x = near ? (fromWest ? R(-14, -5) : R(27, 36)) : (fromWest ? R(-46, -30) : R(62, 80));
            float z = R(1.6f, 3.8f);
            if (!EntranceDoor(x, out var door)) return;
            float speed = def.gender == "m" ? R(1.0f, 1.25f) : R(1.05f, 1.3f);
            var p = new Person
            {
                def = def,
                shopper = true,
                phase = Phase.Approach,
                door = door,
                exitX = Chance(0.5f) ? R(72, 92) : R(-42, -26),
                exitZ = R(1.6f, 3.8f),
                outsideSpeed = speed,
                insideSpeed = R(0.78f, 0.94f),
            };
            p.agent = SpawnAgent(def, x, z, fromWest ? Mathf.PI / 2 : -Mathf.PI / 2, speed, false);
            PickTargets(p);
            if (p.targets.Count == 0 || !p.agent.GoTo(door.x + R(-0.4f, 0.4f), 1.5f, nav)) { Despawn(p); return; }
            people.Add(p);
        }

        /// <summary>2-4 stocked shelf slots on the sales floor, visited nearest first.</summary>
        void PickTargets(Person p)
        {
            var all = new List<SlotRT>();
            foreach (var rt in g.furniture.items.Values)
            {
                if (rt.hidden || rt.slots.Length == 0 || rt.s.slots == null) continue;
                for (int i = 0; i < rt.slots.Length && i < rt.s.slots.Count; i++)
                {
                    var st = rt.s.slots[i];
                    if (st == null || string.IsNullOrEmpty(st.pid) || st.count <= 0) continue;
                    var sl = rt.slots[i];
                    var area = g.store.AreaAt(sl.accessWeb.x, sl.accessWeb.z);
                    if (area != "sales")
                    {
                        var room = area == "outside" ? null : Data.layout.Room(area);
                        if (room == null || !room.isPublic) continue;
                    }
                    if (nav.NearestWalkable(sl.accessWeb.x, sl.accessWeb.z, false, 1f) == null) continue;
                    all.Add(sl);
                }
            }
            int n = Mathf.Min(all.Count, 2 + rng.Next(3));
            for (int i = 0; i < n; i++)
            {
                int k = rng.Next(all.Count);
                p.targets.Add(all[k]);
                all.RemoveAt(k);
            }
            var from = p.door;
            for (int i = 0; i < p.targets.Count; i++)
            {
                int bi = i;
                float bd = float.MaxValue;
                for (int j = i; j < p.targets.Count; j++)
                {
                    var a = p.targets[j].accessWeb;
                    float d = (new Vector2(a.x, a.z) - from).sqrMagnitude;
                    if (d < bd) { bd = d; bi = j; }
                }
                (p.targets[i], p.targets[bi]) = (p.targets[bi], p.targets[i]);
                from = new Vector2(p.targets[i].accessWeb.x, p.targets[i].accessWeb.z);
            }
        }

        /// <summary>A free spot next to the basket stand (the side nearest to <paramref name="from"/>) and the yaw facing it.</summary>
        bool StandSpot(Vector3 from, out Vector2 spot, out float face)
        {
            spot = default;
            face = 0;
            if (basketStand == null) return false;
            var c = basketStand.world.MultiplyPoint3x4(Vector3.zero);
            float hw = basketStand.def.sizeW / 2 + 0.6f, hd = basketStand.def.sizeD / 2 + 0.6f;
            float best = float.MaxValue;
            foreach (var lc in new[] { new Vector3(0, 0, hd), new Vector3(0, 0, -hd), new Vector3(hw, 0, 0), new Vector3(-hw, 0, 0) })
            {
                var w = basketStand.world.MultiplyPoint3x4(lc);
                if (!nav.Walkable(w.x, w.z)) continue;
                float d = new Vector2(w.x - from.x, w.z - from.z).sqrMagnitude;
                if (d < best) { best = d; spot = new Vector2(w.x, w.z); }
            }
            if (best == float.MaxValue) return false;
            face = Mathf.Atan2(c.x - spot.x, c.z - spot.y);
            return true;
        }

        // ------------------------------------------------------------------ carried props
        void EnsurePropMeshes()
        {
            if (propMat != null) return;
            var red = Data.HexLinear("#c62828");
            var grey = Data.HexLinear("#9aa3a8");
            // shopping basket: the handle bar is at the origin (in the hand), the basket hangs below it
            var mb = new MeshBuild();
            mb.BoxB(0.27f, 0.012f, 0.4f, red, 0, -0.36f, 0);
            mb.BoxB(0.012f, 0.21f, 0.4f, red, -0.129f, -0.36f, 0);
            mb.BoxB(0.012f, 0.21f, 0.4f, red, 0.129f, -0.36f, 0);
            mb.BoxB(0.27f, 0.21f, 0.012f, red, 0, -0.36f, -0.194f);
            mb.BoxB(0.27f, 0.21f, 0.012f, red, 0, -0.36f, 0.194f);
            mb.BoxB(0.014f, 0.14f, 0.014f, grey, 0, -0.15f, -0.15f);
            mb.BoxB(0.014f, 0.14f, 0.014f, grey, 0, -0.15f, 0.15f);
            mb.BoxB(0.02f, 0.02f, 0.32f, grey, 0, -0.02f, 0);
            basketMesh = mb.ToMesh("basket");
            // plastic shopping bag with the store's red stripe
            var white = Data.HexLinear("#f2f2ee");
            var stripe = Data.HexLinear("#d32f2f");
            var bb = new MeshBuild();
            bb.BoxB(0.13f, 0.30f, 0.28f, white, 0, -0.44f, 0);
            bb.BoxB(0.134f, 0.05f, 0.284f, stripe, 0, -0.31f, 0);
            bb.BoxB(0.012f, 0.13f, 0.012f, white, 0, -0.14f, -0.07f);
            bb.BoxB(0.012f, 0.13f, 0.012f, white, 0, -0.14f, 0.07f);
            bb.BoxB(0.014f, 0.014f, 0.16f, white, 0, -0.02f, 0);
            bagMesh = bb.ToMesh("shopping_bag");
            propMat = Mats.Lit("carried_prop", Color.white, null, null, 0.35f);
        }

        void GiveProp(Person p, Prop kind)
        {
            if (p.propT != null) Destroy(p.propT.gameObject);
            p.propT = null;
            p.prop = Prop.None;
            p.propPlaced = false;
            var h = p.agent.human;
            if (kind == Prop.None) { h.SetArms(null); return; }
            var hand = h.Bone("Bip01 L Hand");
            if (hand == null) return; // capsule fallback: nothing to hold it with
            EnsurePropMeshes();
            var go = new GameObject(kind == Prop.Basket ? "basket" : "shopping_bag");
            go.transform.SetParent(h.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = kind == Prop.Basket ? basketMesh : bagMesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = propMat;
            p.propT = go.transform;
            p.hand = hand;
            p.prop = kind;
            // the left arm holds it; the right arm stays free to swing and to reach for products
            h.SetArms("bag", ArmSide.Left);
            FollowHand(p);
        }

        static void FollowHand(Person p)
        {
            if (p.hand == null || p.propT == null) return;
            var root = p.agent.human.transform;
            float s = root.localScale.y;
            // the grip is a few cm below the wrist; keep the prop a little away from the leg
            p.propT.SetPositionAndRotation(p.hand.position + (Vector3.down * 0.07f - root.right * 0.035f) * s, root.rotation);
        }

        void PlaceBasketOnCounter(Person p)
        {
            if (p.prop != Prop.Basket || p.propT == null || checkout == null) return;
            // on the counter next to the belt, long side along the belt (the basket hangs 0.36 m below its handle)
            var w = checkout.world.MultiplyPoint3x4(new Vector3(-0.1f, 0.885f + 0.36f, 0.12f));
            p.propT.SetPositionAndRotation(WS.U(w), WS.Yaw(checkout.s.ry) * Quaternion.Euler(0, 90, 0));
            p.propPlaced = true;
            p.agent.human.SetArms(null);
        }

        void LateUpdate()
        {
            foreach (var p in people)
                if (p.propT != null && !p.propPlaced) FollowHand(p);
        }

        // ------------------------------------------------------------------ update
        /// <summary>Called by GameRoot every frame after the player was added to the door sensors.</summary>
        public void Tick(float dt)
        {
            if (dt <= 0) return;
            dt = Mathf.Min(dt, 0.1f);
            var playerXZ = g.player != null ? g.player.WebXZ : new Vector2(9999, 9999);
            float hour = g.state.minutes / 60f; // runs past 24:00 until the next day starts
            bool day = hour >= 7 && hour < 22;
            int pedCount = 0, shopCount = 0;
            foreach (var p in people) { if (p.shopper) shopCount++; else pedCount++; }

            pedestrianT -= dt;
            if (pedestrianT <= 0)
            {
                pedestrianT = R(2f, 5f);
                if (pedCount < (day ? maxPedestrians : 2)) SpawnPedestrian(false);
            }

            bool open = g.state.open;
            if (open && !wasOpen) { shopperT = 0.5f; nearShoppers = 2; } // the first customers come soon after opening
            wasOpen = open;
            shopperT -= dt;
            if (shopperT <= 0)
            {
                bool near = nearShoppers > 0;
                shopperT = near ? R(2.5f, 4.5f) : R(5f, 11f);
                if (open && checkout != null && shopCount < maxShoppers)
                {
                    SpawnShopper(near);
                    if (near) nearShoppers--;
                }
            }

            UpdateCashier(dt, playerXZ);
            for (int i = people.Count - 1; i >= 0; i--)
            {
                var p = people[i];
                p.agent.Update(dt, nav, agents, playerXZ);
                if (Step(p, dt))
                {
                    people.RemoveAt(i);
                    Despawn(p);
                }
            }
            // automatic doors open for everyone walking through them
            foreach (var a in agents) if (!a.hidden) g.store.doorAgents.Add(a.XZ);
        }

        static Vector3 HeadOf(Agent a) => WS.U(a.pos) + Vector3.up * (1.6f * a.human.transform.localScale.y);

        /// <summary>The player's eyes when they are close to the agent (people glance at you).</summary>
        Vector3? PlayerEye(Agent a, float maxD)
        {
            if (g.player == null || g.player.cam == null) return null;
            var eye = g.player.cam.transform.position;
            var me = WS.U(a.pos);
            float dx = eye.x - me.x, dz = eye.z - me.z;
            return dx * dx + dz * dz < maxD * maxD ? eye : (Vector3?)null;
        }

        void UpdateCashier(float dt, Vector2 playerXZ)
        {
            if (!demoCashier || checkout == null) return;
            if (cashier == null)
            {
                var def = CharacterLibrary.Pick("staff", rng);
                if (def == null) return;
                cashier = SpawnAgent(def, cashierSpot.x, cashierSpot.z, checkout.s.ry, 1.0f, true);
                cashier.faceYaw = checkout.s.ry;
                cashier.human.idleState = "idle";
            }
            cashier.Update(dt, nav, agents, playerXZ);
            var h = cashier.human;
            var spot = new Vector2(cashierSpot.x, cashierSpot.z);
            if (!cashier.arrived) { h.LookAt(null); return; }
            // pushed away by the player (or the checkout moved): back behind the counter
            float off = (cashier.XZ - spot).sqrMagnitude;
            if (off > 0.35f * 0.35f)
            {
                if (off < 2.5f * 2.5f) cashier.WalkTo(spot.x, spot.y); // the till itself is inside the counter's footprint
                else if (!cashier.GoTo(spot.x, spot.y, nav)) cashier.WalkTo(spot.x, spot.y);
                return;
            }
            cashier.faceYaw = checkout.s.ry;
            var payer = queue.Count > 0 && (queue[0].phase == Phase.Unload || queue[0].phase == Phase.Pay) ? queue[0] : null;
            if (payer != null)
            {
                h.Ensure("work_table", 0.4f); // scanning the shopping
                h.LookAt(payer.phase == Phase.Pay ? HeadOf(payer.agent) : (Vector3?)null);
            }
            else
            {
                h.Ensure(h.idleState, 0.5f);
                h.LookAt(PlayerEye(cashier, 3.5f));
            }
        }

        /// <summary>Advances a person's plan; returns true when they should be removed.</summary>
        bool Step(Person p, float dt)
        {
            var a = p.agent;
            var h = a.human;
            p.timer -= dt;
            switch (p.phase)
            {
                case Phase.Look:
                case Phase.Take:
                case Phase.TakeBasket:
                case Phase.Unload:
                    h.LookAt(null);
                    break;
                case Phase.Pay:
                    h.LookAt(cashier != null ? HeadOf(cashier) : (Vector3?)null);
                    break;
                default:
                    h.LookAt(PlayerEye(a, 2.6f));
                    break;
            }
            switch (p.phase)
            {
                case Phase.Walk:
                    if (!float.IsNaN(p.pauseX) && Mathf.Abs(a.pos.x - p.pauseX) < 0.5f)
                    {
                        p.pauseX = float.NaN;
                        a.Stop();
                        a.faceYaw = a.pos.z < 10 ? Mathf.PI : 0; // towards the shop windows
                        p.phase = Phase.Pause;
                        p.timer = R(3f, 7f);
                        h.Play(Chance(0.5f) ? "phone" : "look", 0.35f);
                        return false;
                    }
                    return a.arrived;
                case Phase.Pause:
                    if (p.timer <= 0)
                    {
                        p.phase = Phase.Walk;
                        if (!a.GoTo(p.exitX, p.exitZ, nav)) return true;
                    }
                    return false;
                case Phase.Approach:
                    if (a.arrived)
                    {
                        p.phase = Phase.Enter;
                        a.maxSpeed = p.insideSpeed;
                        a.GoTo(p.door.x + R(-0.5f, 0.5f), -2.0f, nav);
                    }
                    return false;
                case Phase.Enter:
                    if (a.arrived)
                    {
                        if (StandSpot(a.pos, out var spot, out p.standFace) && a.GoTo(spot.x, spot.y, nav)) p.phase = Phase.ToStand;
                        else
                        {
                            GiveProp(p, Prop.Basket);
                            NextTarget(p);
                        }
                    }
                    return false;
                case Phase.ToStand:
                    if (a.arrived)
                    {
                        // reach for a basket with the right hand
                        a.faceYaw = p.standFace;
                        bool f = h.gender == "f";
                        h.Play("take", 0.25f, null, f ? 0.5f : 0.3f, f ? 2.7f : 1.7f);
                        p.phase = Phase.TakeBasket;
                        p.timer = f ? 2.0f : 1.2f;
                    }
                    return false;
                case Phase.TakeBasket:
                    if (p.timer <= 0)
                    {
                        GiveProp(p, Prop.Basket);
                        NextTarget(p);
                    }
                    return false;
                case Phase.Browse:
                    if (a.arrived)
                    {
                        a.faceYaw = p.targets[p.targetIdx].face;
                        p.phase = Phase.Look;
                        p.timer = R(1.0f, 2.4f);
                        h.Play("look", 0.3f);
                    }
                    return false;
                case Phase.Look:
                    if (p.timer <= 0)
                    {
                        if (Chance(0.2f))
                        {
                            // did not find what they wanted here
                            p.targetIdx++;
                            NextTarget(p);
                            return false;
                        }
                        // reach into the shelf and look at the product (the documents_take clip)
                        float max = h.gender == "f" ? 4.2f : 3.4f;
                        h.Play("take", 0.25f, null, 0.3f, max);
                        p.phase = Phase.Take;
                        p.timer = max - 0.5f;
                    }
                    return false;
                case Phase.Take:
                    if (p.timer <= 0)
                    {
                        p.targetIdx++;
                        NextTarget(p);
                    }
                    return false;
                case Phase.ToQueue:
                case Phase.Queue:
                    {
                        if (!a.arrived) return false;
                        int k = queue.IndexOf(p);
                        if (k < 0) { Leave(p); return false; }
                        var front = k == 0 ? cashierSpot : QueueSpot(k - 1);
                        a.faceYaw = Mathf.Atan2(front.x - a.pos.x, front.z - a.pos.z);
                        if (k == 0)
                        {
                            // at the counter: unload the basket onto the belt
                            p.phase = Phase.Unload;
                            p.timer = R(2.2f, 3.2f);
                            PlaceBasketOnCounter(p);
                            h.Play("work_table", 0.35f);
                        }
                        else if (p.phase == Phase.ToQueue)
                        {
                            p.phase = Phase.Queue;
                            h.Play(Chance(0.35f) ? "phone" : "wait", 0.35f);
                        }
                        return false;
                    }
                case Phase.Unload:
                    if (p.timer <= 0)
                    {
                        p.phase = Phase.Pay;
                        p.timer = R(3.5f, 6f);
                        h.Play(Chance(0.5f) ? "listen" : "talk", 0.4f);
                    }
                    return false;
                case Phase.Pay:
                    if (p.timer <= 0)
                    {
                        queue.Remove(p);
                        LayoutQueue();
                        GiveProp(p, Prop.Bag); // the basket stays at the checkout
                        Leave(p);
                    }
                    return false;
                case Phase.Leave:
                    if (a.arrived)
                    {
                        p.phase = Phase.Exit;
                        a.maxSpeed = p.outsideSpeed;
                        if (!a.GoTo(p.exitX, p.exitZ, nav)) return true;
                    }
                    return false;
                case Phase.Exit:
                    return a.arrived;
            }
            return false;
        }

        void NextTarget(Person p)
        {
            var a = p.agent;
            while (p.targetIdx < p.targets.Count)
            {
                var sl = p.targets[p.targetIdx];
                if (a.GoTo(sl.accessWeb.x, sl.accessWeb.z, nav))
                {
                    p.phase = Phase.Browse;
                    return;
                }
                p.targetIdx++;
            }
            JoinQueue(p);
        }

        void JoinQueue(Person p)
        {
            if (checkout == null) { Leave(p); return; }
            queue.Add(p);
            p.phase = Phase.ToQueue;
            var s = QueueSpot(queue.Count - 1);
            if (!p.agent.GoTo(s.x, s.z, nav))
            {
                queue.Remove(p);
                Leave(p);
            }
        }

        void Leave(Person p)
        {
            if (p.prop == Prop.Basket) GiveProp(p, Prop.None);
            p.phase = Phase.Leave;
            if (!p.agent.GoTo(p.door.x + R(-0.5f, 0.5f), -1.4f, nav)) p.agent.GoTo(p.exitX, p.exitZ, nav);
        }

        /// <summary>Everybody waiting moves up to their place in the queue.</summary>
        void LayoutQueue()
        {
            if (checkout == null) return;
            for (int i = 0; i < queue.Count; i++)
            {
                var q = queue[i];
                if (q.phase != Phase.Queue && q.phase != Phase.ToQueue) continue;
                var s = QueueSpot(i);
                q.phase = Phase.ToQueue;
                q.agent.GoTo(s.x, s.z, nav);
            }
        }
    }
}
