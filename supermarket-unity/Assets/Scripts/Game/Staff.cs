// Employees (port of game/Staff.ts): applicants and hiring, shifts and wages, energy and breaks, the staff
// rooms (lockers, break room, staff restroom) and the work of every role. Cashiers work a register, stockers
// (and the bakers, butchers and department managers for their own goods) fill shelves from boxes, cleaners
// mop spills and dirty floors and empty the bins, warehouse workers put loose boxes on the racks, security
// guards stop shoplifters, technicians repair broken equipment and the store manager opens the store and
// orders stock. The employees are kept in the save's "employees" list in the web version's format.
using System.Collections.Generic;
using Supermarket.Characters;
using UnityEngine;

namespace Supermarket
{
    public class RoleDef
    {
        public string id, name, icon, desc, uniform, promoteTo;
        public int level;
        public float wage;
    }

    /// <summary>What an employee is doing right now (walk to a box, fill a shelf, mop a spill...).</summary>
    public class StaffTask
    {
        public string kind;
        public int step;
        public float t;
        public BoxRT box;
        public SlotRef slot;
        public FurnRT f;
        public int spill;
        public Vector3 pos;
        public int rackSpot = -1;
        public string which;
    }

    public class Employee
    {
        // saved fields (web EmployeeState)
        public readonly JNode s;
        public int uid, skill = 1, shiftStart = 8, shiftEnd = 16, look, daysWorked, trainedDay;
        public string name = "Employee", role = "stocker", avatar;
        public double wage = 12;
        public float energy = 100, morale = 75;
        public bool female, sick;

        // runtime
        internal StaffSystem sys;
        public Agent agent;
        /// <summary>off, arriving, lockers, working, break, wc or leaving.</summary>
        public string status = "off";
        public float statusT, retryT;
        public StaffTask task;
        public bool atStation;
        public FurnRT station;
        public Vector3? stationSpot;
        public int stationTries;
        public BoxRT carrying;
        public Transform holder;
        public float nextWC = Random.Range(90f, 240f);
        /// <summary>Energy level at which this person takes a break (staggered between employees).</summary>
        public float breakAt = Random.Range(16f, 32f);

        public Employee(JNode j)
        {
            s = j ?? JNode.Obj();
            uid = s.Has("uid") ? s["uid"].I() : Uid.Next();
            name = s["name"].S("Employee");
            role = s["role"].S("stocker");
            skill = Mathf.Clamp(s["skill"].I(1), 1, 5);
            wage = s["wage"].D(12);
            shiftStart = s["shiftStart"].I(8);
            shiftEnd = s["shiftEnd"].I(16);
            energy = s["energy"].F(100);
            morale = s["morale"].F(75);
            look = s["look"].I();
            female = s["female"].B();
            daysWorked = s["daysWorked"].I();
            sick = s["sick"].B();
            trainedDay = s["trainedDay"].I();
            avatar = s["avatar"].S();
        }

        public RoleDef Def => StaffSystem.RoleOf(role);
        public string RoleName => Def != null ? Def.name : role;
        public string Icon => Def != null ? Def.icon : "";
        public bool OnDuty => status == "working" || status == "break" || status == "wc" || status == "lockers";

        /// <summary>How fast they work: skill, morale, a department manager on duty and tiredness.</summary>
        public float SpeedMul
        {
            get
            {
                float boost = sys != null ? sys.boost : 1;
                return (0.75f + skill * 0.13f) * (0.75f + 0.25f * (morale / 100f)) * boost * (energy < 20 ? 0.7f : 1f);
            }
        }

        /// <summary>What they are doing, for the staff list.</summary>
        public string StatusText
        {
            get
            {
                if (sick) return "Sick today";
                switch (status)
                {
                    case "off": return $"Off duty · shift {Hour(shiftStart)}-{Hour(shiftEnd)}";
                    case "arriving": return "Coming to work";
                    case "lockers": return "Changing clothes";
                    case "break": return "On a break";
                    case "wc": return "Restroom break";
                    case "leaving": return "Going home";
                }
                if (task != null)
                    switch (task.kind)
                    {
                        case "stock": return task.slot != null && task.slot.Stock != null && task.slot.Stock.pid != null && Data.productMap.TryGetValue(task.slot.Stock.pid, out var p) ? "Restocking " + p.name : "Restocking";
                        case "expired": return "Removing expired goods";
                        case "spill": return "Mopping a spill";
                        case "floor": return "Mopping the floor";
                        case "bin": return "Emptying a trash bin";
                        case "wc": return "Cleaning the restroom";
                        case "litter": return "Picking up litter";
                        case "glass": return "Cleaning fridge glass";
                        case "rack": return "Storing a box";
                        case "recycle": return "Recycling a box";
                        case "repair": return "Repairing equipment";
                        case "service": return "Servicing equipment";
                    }
                if (role == "cashier") return atStation ? "At the register" : "Going to a register";
                if (role == "security") return "Watching the entrance";
                return "Working";
            }
        }

        public static string Hour(int h) => h == 24 ? "24:00" : (h % 24).ToString("00") + ":00";

        /// <summary>Writes the fields back into the saved object (keeps fields this version does not know).</summary>
        public JNode ToJson()
        {
            s.Set("uid", JNode.Of(uid)).Set("name", JNode.Of(name)).Set("role", JNode.Of(role)).Set("skill", JNode.Of(skill))
             .Set("wage", JNode.Of(Util.R2(wage))).Set("shiftStart", JNode.Of(shiftStart)).Set("shiftEnd", JNode.Of(shiftEnd))
             .Set("energy", JNode.Of(Mathf.Round(energy * 10) / 10)).Set("morale", JNode.Of(Mathf.Round(morale * 10) / 10))
             .Set("look", JNode.Of(look)).Set("female", JNode.Of(female)).Set("daysWorked", JNode.Of(daysWorked))
             .Set("sick", JNode.Of(sick));
            if (trainedDay > 0) s.Set("trainedDay", JNode.Of(trainedDay));
            if (!string.IsNullOrEmpty(avatar)) s.Set("avatar", JNode.Of(avatar));
            return s;
        }
    }

    public class StaffSystem
    {
        readonly GameRoot g;
        public readonly List<Employee> list = new List<Employee>();
        public readonly List<Employee> candidates = new List<Employee>();
        /// <summary>1.15 while a department manager is on duty (everybody works faster).</summary>
        public float boost = 1;
        float autoOrderT = 20;

        static List<RoleDef> roles;
        static Dictionary<string, RoleDef> roleMap;
        static readonly Vector2 Far = new Vector2(9999, 9999);

        public const int HireLevel = 5;

        public StaffSystem(GameRoot root)
        {
            g = root;
            Load();
        }

        GameState S => g.state;
        People P => g.people;

        // ------------------------------------------------------------------ roles
        public static List<RoleDef> Roles { get { LoadRoles(); return roles; } }

        public static RoleDef RoleOf(string id)
        {
            LoadRoles();
            return id != null && roleMap.TryGetValue(id, out var r) ? r : null;
        }

        static void LoadRoles()
        {
            if (roles != null && roles.Count > 0) return;
            roles = new List<RoleDef>();
            roleMap = new Dictionary<string, RoleDef>();
            if (Data.roles == null) return;
            foreach (var j in Data.roles.Items)
            {
                var r = new RoleDef
                {
                    id = j["id"].S(), name = j["name"].S("Employee"), icon = j["icon"].S(""), desc = j["desc"].S(""),
                    uniform = j["uniform"].S("#1e88e5"), promoteTo = j["promoteTo"].S(), level = j["level"].I(1), wage = j["wage"].F(12),
                };
                if (r.id == null) continue;
                roles.Add(r);
                roleMap[r.id] = r;
            }
        }

        // ------------------------------------------------------------------ load / save
        public void Load()
        {
            ClearAgents();
            list.Clear();
            candidates.Clear();
            foreach (var j in S.raw["employees"].Items) if (j.kind == JNode.Kind.Object) Add(list, new Employee(j));
            foreach (var j in S.raw["candidates"].Items) if (j.kind == JNode.Kind.Object) Add(candidates, new Employee(j));
            foreach (var e in list) Uid.Bump(e.uid);
            foreach (var e in candidates) Uid.Bump(e.uid);
            if (candidates.Count == 0) RefreshCandidates();
        }

        void Add(List<Employee> into, Employee e)
        {
            e.sys = this;
            into.Add(e);
        }

        /// <summary>Copies the employees and applicants into the save.</summary>
        public void SyncStates()
        {
            var arr = JNode.Arr();
            foreach (var e in list) arr.Add(e.ToJson());
            S.raw.Set("employees", arr);
            var ca = JNode.Arr();
            foreach (var e in candidates) ca.Add(e.ToJson());
            S.raw.Set("candidates", ca);
        }

        public Employee Get(int uid)
        {
            foreach (var e in list) if (e.uid == uid) return e;
            return null;
        }

        public Employee ByAgent(Agent a)
        {
            if (a == null) return null;
            foreach (var e in list) if (e.agent == a) return e;
            return null;
        }

        public int CountRole(string role)
        {
            int n = 0;
            foreach (var e in list) if (e.role == role) n++;
            return n;
        }

        public bool AnyOnDuty(string role)
        {
            foreach (var e in list) if (e.role == role && e.OnDuty) return true;
            return false;
        }

        public int OnShiftCount()
        {
            int n = 0;
            foreach (var e in list) if (e.OnDuty) n++;
            return n;
        }

        /// <summary>Wages of everybody per hour (for the staff list).</summary>
        public double WagesPerHour()
        {
            double v = 0;
            foreach (var e in list) v += e.wage;
            return v;
        }

        // ------------------------------------------------------------------ HR
        public bool CanHire => S.level >= HireLevel;

        public Employee MakeCandidate(string role = null)
        {
            var avail = new List<RoleDef>();
            foreach (var r in Roles) if (r.level <= S.level) avail.Add(r);
            var def = role != null ? RoleOf(role) : avail.Count > 0 ? Util.Pick(avail) : null;
            if (def == null) return null;
            bool female = Util.Chance(0.5f);
            int skill = Util.Chance(0.08f) ? 4 : Util.Chance(0.25f) ? 3 : Util.Chance(0.45f) ? 2 : 1;
            var e = new Employee(JNode.Obj())
            {
                name = RandomName(female), role = def.id, skill = skill,
                wage = Util.R2(def.wage * (1 + 0.22 * (skill - 1)) * Util.Rand(0.92f, 1.12f)),
                shiftStart = 8, shiftEnd = 16, energy = 100, morale = 75, look = Random.Range(0, 1000000), female = female,
            };
            e.sys = this;
            return e;
        }

        static string RandomName(bool female)
        {
            var n = Data.names;
            var first = n != null ? n[female ? "female" : "male"].Strings() : null;
            var last = n != null ? n["last"].Strings() : null;
            string a = first != null && first.Length > 0 ? Util.Pick(first) : (female ? "Anna" : "Mark");
            string b = last != null && last.Length > 0 ? Util.Pick(last) : "Smith";
            return a + " " + b;
        }

        /// <summary>New applicants (every morning, from level 5).</summary>
        public void RefreshCandidates()
        {
            candidates.Clear();
            if (!CanHire) return;
            for (int i = 0; i < 5; i++)
            {
                var c = MakeCandidate();
                if (c != null) candidates.Add(c);
            }
        }

        public static double HireFee(Employee c) => System.Math.Round(c.wage * 4);
        public static int TrainCost(Employee e) => 150 * e.skill;

        public bool Hire(Employee c)
        {
            if (!candidates.Contains(c)) return false;
            if (!g.eco.Pay(HireFee(c), "hiring")) return false;
            candidates.Remove(c);
            // a sensible default shift: every second person of the same job works the evening
            if (CountRole(c.role) % 2 == 1) { c.shiftStart = 14; c.shiftEnd = 22; }
            else { c.shiftStart = 8; c.shiftEnd = 16; }
            Add(list, c);
            Toasts.Show($"{c.name} joined as {c.RoleName}!", ToastKind.Good, 3, c.Icon);
            GameAudio.Play("success");
            g.tutorial?.Event("hire");
            return true;
        }

        /// <summary>Lets an employee go (one day of severance), or they quit (nothing paid).</summary>
        public void Fire(Employee e, bool quit = false)
        {
            if (e == null || !list.Contains(e)) return;
            if (!quit) g.eco.Spend(Util.R2(e.wage * 8), "wages");
            Release(e);
            DespawnAgent(e);
            list.Remove(e);
            if (!quit) Toasts.Show($"{e.name} was let go (1 day severance paid).", ToastKind.Info, 3, "👋");
        }

        public bool Train(Employee e)
        {
            if (e == null || e.skill >= 5) return false;
            if (e.trainedDay == S.day)
            {
                Toasts.Show("Already trained today", ToastKind.Bad);
                return false;
            }
            if (!g.eco.Pay(TrainCost(e), "training")) return false;
            e.skill++;
            e.trainedDay = S.day;
            e.wage = Util.R2(e.wage * 1.12);
            e.morale = Mathf.Min(100, e.morale + 10);
            Toasts.Show($"{e.name} is now skill {e.skill} ★", ToastKind.Good, 3, "🎓");
            return true;
        }

        /// <summary>The job an employee can be promoted to right now (null = none).</summary>
        public RoleDef PromotionFor(Employee e)
        {
            var to = e != null && e.Def != null ? RoleOf(e.Def.promoteTo) : null;
            return to != null && to.level <= S.level ? to : null;
        }

        public bool Promote(Employee e)
        {
            var to = PromotionFor(e);
            if (to == null) return false;
            Release(e);
            e.role = to.id;
            e.wage = Util.R2(System.Math.Max(e.wage * 1.2, to.wage * (1 + 0.15 * (e.skill - 1))));
            e.morale = Mathf.Min(100, e.morale + 25);
            Toasts.Show($"{e.name} promoted to {to.name}!", ToastKind.Good, 3, to.icon);
            return true;
        }

        public void SetShift(Employee e, int start, int end)
        {
            if (e == null) return;
            e.shiftStart = Mathf.Clamp(start, 0, 23);
            e.shiftEnd = Mathf.Clamp(end, e.shiftStart + 2, 26);
        }

        // ------------------------------------------------------------------ people
        static string AvatarRole(string role) => role == "security" ? "security" : role == "baker" || role == "butcher" ? "bakery" : "staff";

        Agent SpawnAgent(Employee e, float x, float z, float yaw)
        {
            if (P == null) return null;
            AvatarDef def = null;
            // the same person every day when the character is free
            if (!string.IsNullOrEmpty(e.avatar) && !P.AvatarInUse(e.avatar))
            {
                def = CharacterLibrary.Get(e.avatar);
                if (def != null && def.gender != (e.female ? "f" : "m")) def = null;
            }
            if (def == null)
            {
                def = P.PickAvatarFor(AvatarRole(e.role), e.female ? "f" : "m");
                if (def != null) e.avatar = def.id;
            }
            return P.SpawnAgent(def, x, z, yaw, 1.55f, true);
        }

        void DespawnAgent(Employee e)
        {
            if (e.agent == null) return;
            DropCarry(e);
            SetProp(e, PropKind.None);
            P.Despawn(e.agent);
            e.agent = null;
            e.holder = null;
        }

        /// <summary>Stops what they were doing (a break, the end of the shift, a promotion...).</summary>
        void Release(Employee e)
        {
            if (g.checkout != null) g.checkout.ReleaseCashier(e.uid);
            DropCarry(e);
            SetProp(e, PropKind.None);
            e.task = null;
            e.atStation = false;
            e.station = null;
            e.stationSpot = null;
            e.stationTries = 0;
        }

        /// <summary>A piece of furniture is moved or sold: whoever works at it or walks to it stops (and picks
        /// something else to do).</summary>
        public void ReleaseFurniture(FurnRT f)
        {
            foreach (var e in list)
            {
                var t = e.task;
                if (e.station == f || (t != null && (t.f == f || (t.slot != null && t.slot.f == f)))) Release(e);
            }
        }

        void DropCarry(Employee e)
        {
            var b = e.carrying;
            e.carrying = null;
            if (e.agent != null) e.agent.human.SetArms(null);
            if (b == null || !g.boxes.items.ContainsKey(b.s.uid)) return;
            var p = e.agent != null ? e.agent.pos : b.WebPos;
            g.boxes.Release(b, new Vector3(p.x + 0.3f, Data.layout.FLOOR_Y + 0.3f, p.z + 0.3f), Vector3.zero, e.agent != null ? e.agent.yaw : 0);
        }

        /// <summary>Everybody goes home (a new day, another save was loaded).</summary>
        public void ClearAgents()
        {
            foreach (var e in list)
            {
                Release(e);
                DespawnAgent(e);
                e.status = "off";
                e.statusT = 0;
            }
        }

        public IEnumerable<Agent> Agents()
        {
            foreach (var e in list) if (e.agent != null) yield return e.agent;
        }

        static Vector2 Entrance()
        {
            foreach (var d in Data.layout.doors) if (d.id == "d_entr1") return new Vector2(d.x, d.z);
            return new Vector2(12, 0);
        }

        // ------------------------------------------------------------------ update
        public void Tick(float dt)
        {
            if (dt <= 0 || P == null) return;
            float hour = S.minutes / 60f;
            float rate = g.eco.ClockRate();
            var playerXZ = g.player == null || (g.checkout != null && g.checkout.PlayerAtRegister) ? Far : g.player.WebXZ;
            boost = 1;
            foreach (var o in list) if (o.role == "deptmanager" && o.OnDuty) { boost = 1.15f; break; }
            if (list.Exists(o => o.role == "manager" && o.OnDuty)) AutoOrder(dt);
            for (int i = 0; i < list.Count; i++)
            {
                var e = list[i];
                bool inShift = !e.sick && ((hour >= e.shiftStart && hour < e.shiftEnd && S.phase != "night") || (S.phase == "prep" && e.shiftStart <= S.openHour));
                e.statusT += dt;
                if (inShift && e.status == "off")
                {
                    bool left = Util.Chance(0.5f);
                    e.agent = SpawnAgent(e, left ? Util.Rand(-30, -24) : Util.Rand(70, 78), Util.Rand(2, 4), left ? Mathf.PI / 2 : -Mathf.PI / 2);
                    if (e.agent == null) continue;
                    var door = Entrance();
                    e.agent.GoTo(door.x, -1.8f, P.nav);
                    e.status = "arriving";
                    e.statusT = 0;
                }
                else if (!inShift && e.status != "off" && e.status != "leaving")
                {
                    Release(e);
                    e.status = "leaving";
                    e.statusT = 0;
                    if (e.agent != null)
                    {
                        e.agent.hidden = false;
                        e.agent.GoTo(Util.Rand(-32, -26), Util.Rand(2, 4), P.nav);
                    }
                }
                var a = e.agent;
                if (a == null) continue;
                switch (e.status)
                {
                    case "arriving":
                        if (a.arrived || e.statusT > 40)
                        {
                            e.statusT = 0;
                            if (g.store.HasRoom("lockers"))
                            {
                                e.status = "lockers";
                                a.GoTo(-2.2f, -15 + Util.Rand(-1, 1), P.nav);
                            }
                            else e.status = "working";
                        }
                        break;
                    case "lockers":
                        if (a.arrived)
                        {
                            a.hidden = true;
                            if (e.statusT > 6)
                            {
                                a.hidden = false;
                                e.morale = Mathf.Min(100, e.morale + 2);
                                e.status = "working";
                                e.statusT = 0;
                            }
                        }
                        else if (e.statusT > 40)
                        {
                            e.status = "working";
                            e.statusT = 0;
                        }
                        break;
                    case "leaving":
                        if (a.arrived || e.statusT > 60)
                        {
                            DespawnAgent(e);
                            e.status = "off";
                            continue;
                        }
                        break;
                    case "break":
                    {
                        bool room = g.store.HasRoom("breakroom");
                        if (a.arrived) Pose(a, room ? "phone" : null);
                        e.energy = Mathf.Min(100, e.energy + dt * (room ? 1.6f : 0.6f) * 1.45f);
                        if (e.energy >= 98)
                        {
                            Pose(a, null);
                            e.status = "working";
                            e.statusT = 0;
                        }
                        break;
                    }
                    case "wc":
                        if (a.arrived)
                        {
                            a.hidden = true;
                            if (e.statusT > 8)
                            {
                                a.hidden = false;
                                if (g.cleaning != null) g.cleaning.AddWcDirt("staff", 0.06f);
                                e.status = "working";
                                e.statusT = 0;
                            }
                        }
                        else if (e.statusT > 40)
                        {
                            e.status = "working";
                            e.statusT = 0;
                        }
                        break;
                    case "working":
                        Working(e, a, dt, rate);
                        break;
                }
                if (e.agent != null) e.agent.Update(dt, P.nav, P.agents, playerXZ);
            }
        }

        void Working(Employee e, Agent a, float dt, float rate)
        {
            g.eco.wagesToday += (float)(e.wage / 60 * dt * (S.phase == "prep" ? 0 : rate));
            e.energy = Mathf.Max(0, e.energy - dt * rate * 0.28f * (1.2f - e.skill * 0.05f));
            int onBreak = 0, sameRole = 0;
            foreach (var o in list)
            {
                if (o.role != e.role) continue;
                if (o != e && o.status == "break") onBreak++;
                if (o.OnDuty) sameRole++;
            }
            bool breakOk = e.energy < 8 || onBreak < Mathf.Max(1, sameRole / 2);
            if (e.energy < e.breakAt && e.carrying == null && breakOk)
            {
                Release(e);
                e.status = "break";
                e.statusT = 0;
                Bubbles.Show(a, "☕", 2.5f);
                if (g.store.HasRoom("breakroom")) a.GoTo(-12.2f + Util.Rand(-0.8f, 0.8f), -21.3f + Util.Rand(-0.4f, 0.4f), P.nav);
                else a.Stop();
                return;
            }
            if (g.store.HasRoom("staffwc") && e.statusT > e.nextWC && e.carrying == null && e.task == null)
            {
                e.nextWC = Util.Rand(200, 400);
                Release(e);
                e.status = "wc";
                e.statusT = 0;
                a.GoTo(-1.2f, -20.2f, P.nav);
                return;
            }
            switch (e.role)
            {
                case "cashier": Cashier(e, dt); break;
                case "stocker": Stocker(e, dt, p => true); break;
                case "baker": Stocker(e, dt, p => p.category == "bakery", true); break;
                case "butcher": Stocker(e, dt, p => p.category == "meat" || p.category == "fish"); break;
                case "deptmanager": Stocker(e, dt, p => true); break;
                case "cleaner": Cleaner(e, dt); break;
                case "warehouse": Warehouse(e, dt); break;
                case "security": Security(e, dt); break;
                case "technician": Technician(e, dt); break;
                case "manager": Manager(e, dt); break;
                default: Wander(e, dt); break;
            }
        }

        // ------------------------------------------------------------------ helpers
        /// <summary>Plays a standing pose (null = the idle pose). Walking always wins over poses.</summary>
        static void Pose(Agent a, string state)
        {
            var h = a != null ? a.human : null;
            if (h == null || h.moveSpeed > 0.12f) return;
            string cur = h.State;
            if (state == null)
            {
                if (cur != h.idleState && cur != "walk" && cur != "stroll" && cur != "idle" && cur != "idle2") h.Play(h.idleState, 0.3f);
            }
            else if (cur != state) h.Play(state, 0.3f);
        }

        /// <summary>The pose for working at a shelf of a given height (web y of the slot).</summary>
        static string ShelfPose(float y) => y < 0.55f ? "crouch" : "work";

        static float Dist(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        static float YawTo(Vector3 from, Vector3 to) => Mathf.Atan2(to.x - from.x, to.z - from.z);

        void SetProp(Employee e, PropKind kind, string color = null)
        {
            if (e.agent == null || e.agent.human == null) return;
            var cp = CarriedProp.Of(e.agent.human);
            if (cp.Kind == kind && kind != PropKind.Bag) return;
            if (cp.Kind == PropKind.None && kind == PropKind.None) return;
            cp.Set(kind, color);
            if (kind == PropKind.None && e.carrying != null) CarryArms(e, true);
        }

        void SetMopping(Employee e, bool on)
        {
            if (e.agent == null || e.agent.human == null) return;
            var cp = e.agent.human.GetComponent<CarriedProp>();
            if (cp != null) cp.mopping = on;
        }

        static void CarryArms(Employee e, bool on)
        {
            if (e.agent == null || e.agent.human == null) return;
            if (on) e.agent.human.SetArms("work_table", ArmSide.Both, 0.4f);
            else e.agent.human.SetArms(null);
        }

        /// <summary>Takes a box into the hands (in front of the chest).</summary>
        void PickUp(Employee e, BoxRT b)
        {
            FreeRackSpot(b);
            if (e.holder == null)
            {
                var go = new GameObject("held_box");
                go.transform.SetParent(e.agent.human.transform, false);
                e.holder = go.transform;
            }
            e.holder.localPosition = new Vector3(0, 0.8f, 0.2f + b.size.z * 0.5f);
            e.holder.localRotation = Quaternion.identity;
            g.boxes.HoldNpc(b, e.holder);
            e.carrying = b;
            CarryArms(e, true);
        }

        /// <summary>Puts the carried box down on the floor next to the employee.</summary>
        void PutDown(Employee e, BoxRT b, float side = 0.5f)
        {
            var a = e.agent;
            float yaw = a.faceYaw ?? a.yaw;
            // to the right of where they face, on the floor
            var right = new Vector3(Mathf.Cos(yaw), 0, -Mathf.Sin(yaw));
            var p = a.pos + right * side;
            p.y = Data.layout.FLOOR_Y;
            g.boxes.PlaceAt(b, p, yaw, true);
            if (e.carrying == b) e.carrying = null;
            CarryArms(e, false);
        }

        bool Claimed(SlotRef r)
        {
            foreach (var o in list) if (o.task != null && o.task.slot == r) return true;
            return false;
        }

        bool BoxClaimed(BoxRT b)
        {
            foreach (var o in list) if ((o.task != null && o.task.box == b) || o.carrying == b) return true;
            return false;
        }

        bool FurnClaimed(FurnRT f)
        {
            foreach (var o in list) if (o.task != null && o.task.f == f) return true;
            return false;
        }

        bool SpillClaimed(int uid)
        {
            foreach (var o in list) if (o.task != null && o.task.kind == "spill" && o.task.spill == uid) return true;
            return false;
        }

        bool RackClaimed(FurnRT f, int spot)
        {
            foreach (var o in list) if (o.task != null && o.task.f == f && o.task.rackSpot == spot) return true;
            return false;
        }

        /// <summary>The player carries the box, or moves the pallet it is on.</summary>
        bool PlayerHas(BoxRT b) => (g.interact != null && g.interact.carry == b) || (g.pallets != null && g.pallets.Moving(b));

        /// <summary>Where to stand to pick the box up (in front of its rack, or where it lies).</summary>
        Vector3 BoxAccess(BoxRT b)
        {
            if (b.s.OnRack && g.furniture.items.TryGetValue(b.s.rackF, out var f) && b.s.rackSpot < f.def.rackSpots.Length)
                return f.world.MultiplyPoint3x4(new Vector3(f.def.rackSpots[b.s.rackSpot].x, 0, f.def.sizeD / 2 + 0.6f));
            return b.WebPos;
        }

        static Vector3 Front(FurnRT f, float extra) => f.world.MultiplyPoint3x4(new Vector3(0, 0, f.def.sizeD / 2 + extra));

        void FreeRackSpot(BoxRT b)
        {
            if (!b.s.OnRack) return;
            if (g.furniture.items.TryGetValue(b.s.rackF, out var f) && f.s.rack != null && b.s.rackSpot < f.s.rack.Count && f.s.rack[b.s.rackSpot] == b.s.uid)
                f.s.rack[b.s.rackSpot] = 0;
            b.s.rackF = 0;
            b.s.rackSpot = 0;
        }

        bool PutOnRack(BoxRT b, FurnRT f, int spot)
        {
            if (f == null || !g.furniture.items.ContainsKey(f.s.uid) || spot < 0 || spot >= f.def.rackSpots.Length) return false;
            if (f.s.rack == null) f.s.rack = new List<int>(new int[f.def.rackSpots.Length]);
            if (spot >= f.s.rack.Count || f.s.rack[spot] != 0) return false;
            f.s.rack[spot] = b.s.uid;
            g.boxes.PlaceAt(b, f.world.MultiplyPoint3x4(f.def.rackSpots[spot]), f.s.ry, true);
            b.s.rackF = f.s.uid;
            b.s.rackSpot = spot;
            return true;
        }

        /// <summary>The nearest free rack spot (lower spots first).</summary>
        bool FindRackSpot(Vector3 from, out FurnRT best, out int bestSpot, out Vector3 access)
        {
            best = null;
            bestSpot = -1;
            access = Vector3.zero;
            float bd = float.MaxValue;
            foreach (var f in g.furniture.items.Values)
            {
                if (f.hidden || f.def.rackSpots.Length == 0) continue;
                for (int i = 0; i < f.def.rackSpots.Length; i++)
                {
                    if (f.s.rack != null && i < f.s.rack.Count && f.s.rack[i] != 0) continue;
                    if (RackClaimed(f, i)) continue;
                    var pos = f.world.MultiplyPoint3x4(f.def.rackSpots[i]);
                    var acc = f.world.MultiplyPoint3x4(new Vector3(f.def.rackSpots[i].x, 0, f.def.sizeD / 2 + 0.6f));
                    float d = Dist(acc, from) + pos.y * 0.5f;
                    if (d < bd)
                    {
                        bd = d;
                        best = f;
                        bestSpot = i;
                        access = acc;
                    }
                }
            }
            return best != null;
        }

        FurnRT NearestRecycler(Vector3 from)
        {
            FurnRT best = null;
            float bd = float.MaxValue;
            foreach (var f in g.furniture.items.Values)
            {
                if (f.hidden) continue;
                string it = f.def.interact;
                if (it != "recycle" && it != "baler" && !(it == "trash" && Interaction.RawF(f.s, "fill") < 9)) continue;
                float d = Dist(Front(f, 0.5f), from) * (it == "trash" ? 1.4f : 1);
                if (d < bd)
                {
                    bd = d;
                    best = f;
                }
            }
            return best;
        }

        Vector3 NearestDumpster(Vector3 from)
        {
            var best = new Vector3(-11, 0, 2.2f);
            float bd = float.MaxValue;
            bool any = false;
            foreach (var f in g.furniture.items.Values)
            {
                if (f.hidden || f.def.interact != "dumpster") continue;
                var p = Front(f, 0.7f);
                float d = Dist(p, from);
                if (d < bd)
                {
                    bd = d;
                    best = p;
                    any = true;
                }
            }
            return any ? best : new Vector3(-11, 0, 2.2f);
        }

        /// <summary>An empty box goes into the bin or the recycling (the box is removed from the game).</summary>
        void Dispose(BoxRT b, FurnRT bin)
        {
            if (bin != null && bin.def.interact == "trash") Interaction.SetRaw(bin.s, "fill", Mathf.Min(10, Interaction.RawF(bin.s, "fill") + 1));
            else if (bin != null) g.eco.Earn(Data.Cfg("recyclingPerBox", 0.1f) * (bin.def.interact == "baler" ? 3 : 1), "recycling");
            g.RemoveBox(b.s.uid);
        }

        void Wander(Employee e, float dt, Vector2? home = null)
        {
            var a = e.agent;
            if (!a.arrived) return;
            Pose(a, null);
            if (!Util.Chance(dt * 0.08f)) return;
            if (home.HasValue) a.GoTo(home.Value.x + Util.Rand(-2, 2), home.Value.y + Util.Rand(-2, 2), P.nav);
            else
            {
                var b = g.store.SalesBounds();
                a.GoTo(Util.Rand(b.x + 1, b.z - 1), Util.Rand(b.y + 1, b.w - 1), P.nav);
            }
        }

        // ------------------------------------------------------------------ cashier
        void Cashier(Employee e, float dt)
        {
            var a = e.agent;
            var co = g.checkout;
            if (co == null)
            {
                Wander(e, dt);
                return;
            }
            if (e.station == null || !e.stationSpot.HasValue || !g.furniture.items.ContainsKey(e.station.s.uid) || e.station.s.broken || e.station.hidden)
            {
                if (e.station != null) co.ReleaseCashier(e.uid);
                e.station = null;
                if ((e.retryT -= dt) > 0)
                {
                    Wander(e, dt);
                    return;
                }
                e.retryT = 2;
                e.station = co.FreeCounterFor(e.uid);
                e.atStation = false;
                e.stationTries = 0;
                e.stationSpot = e.station != null ? co.CashierSpotFor(e.station) : null;
                if (e.station != null && !e.stationSpot.HasValue)
                {
                    // nobody can stand behind this register: tell the player and try another counter
                    co.BlockForStaff(e.station);
                    e.station = null;
                }
                if (e.station == null)
                {
                    Wander(e, dt);
                    return;
                }
                a.GoTo(e.stationSpot.Value.x, e.stationSpot.Value.z, P.nav);
            }
            var spot = e.stationSpot.Value;
            if (!e.atStation && a.arrived)
            {
                if (Dist(a.pos, spot) < 0.7f) e.atStation = true;
                else if (++e.stationTries <= 2) a.GoTo(spot.x, spot.z, P.nav); // got stuck somewhere else (e.g. across the counter)
                else
                {
                    co.BlockForStaff(e.station);
                    Release(e);
                    return;
                }
            }
            if (e.atStation)
            {
                // stand exactly behind the register, facing the belt and the customer
                if (Dist(a.pos, spot) > 0.05f) a.pos = new Vector3(spot.x, a.pos.y, spot.z);
                a.Stop();
                a.faceYaw = e.station.s.ry;
                Pose(a, co.HasWaiting(e.station) ? "work_table" : null);
            }
        }

        // ------------------------------------------------------------------ stockers
        /// <summary>The emptiest shelf slot (below half full) with a box of its product somewhere.</summary>
        bool FindNeed(System.Func<ProductDef, bool> filter, out SlotRef bestSlot, out BoxRT bestBox)
        {
            bestSlot = null;
            bestBox = null;
            float bestScore = float.MaxValue;
            foreach (var r in g.shelves.All)
            {
                var st = r.Stock;
                if (st == null || st.pid == null || r.f.hidden) continue;
                if (!Data.productMap.TryGetValue(st.pid, out var p) || !filter(p)) continue;
                int cap = g.shelves.Capacity(r, st.pid);
                if (cap <= 0 || st.count > cap * 0.5f) continue;
                float score = st.count / (float)cap;
                if (score >= bestScore || Claimed(r) || !g.shelves.CanPlace(r, st.pid, out _)) continue;
                BoxRT box = null;
                float bd = float.MaxValue;
                foreach (var b in g.boxes.items.Values)
                {
                    if (b.def == null || b.def.id != st.pid || b.Kind != "box" || b.s.count <= 0 || b.held || PlayerHas(b) || BoxClaimed(b)) continue;
                    float d = (b.WebPos - r.slot.accessWeb).sqrMagnitude;
                    if (d < bd)
                    {
                        bd = d;
                        box = b;
                    }
                }
                if (box == null) continue;
                bestScore = score;
                bestSlot = r;
                bestBox = box;
            }
            return bestSlot != null;
        }

        void Stocker(Employee e, float dt, System.Func<ProductDef, bool> filter, bool bake = false)
        {
            var a = e.agent;
            var t = e.task;
            if (t == null)
            {
                if ((e.retryT -= dt) > 0)
                {
                    Wander(e, dt);
                    return;
                }
                // expired goods first
                foreach (var r in g.shelves.All)
                {
                    var st = r.Stock;
                    if (st == null || st.pid == null || r.f.hidden || g.shelves.ExpiredCount(r) <= 0) continue;
                    if (!Data.productMap.TryGetValue(st.pid, out var p) || !filter(p) || Claimed(r)) continue;
                    e.task = new StaffTask { kind = "expired", slot = r };
                    a.GoTo(r.slot.accessWeb.x, r.slot.accessWeb.z, P.nav);
                    return;
                }
                // bakers keep the oven busy
                if (bake && g.bakery != null && g.bakery.CanBake())
                {
                    var oven = g.bakery.Oven();
                    if (oven != null && !FurnClaimed(oven))
                    {
                        var op = oven.world.MultiplyPoint3x4(new Vector3(0, 0, oven.def.sizeD / 2 + 0.45f));
                        e.task = new StaffTask { kind = "bake", f = oven };
                        a.GoTo(op.x, op.z, P.nav);
                        return;
                    }
                }
                if (!FindNeed(filter, out var slot, out var box))
                {
                    e.retryT = 1.5f;
                    Wander(e, dt);
                    return;
                }
                e.task = new StaffTask { kind = "stock", slot = slot, box = box };
                var ba = BoxAccess(box);
                a.GoTo(ba.x, ba.z, P.nav);
                return;
            }
            if (t.kind == "expired")
            {
                if (!a.arrived)
                {
                    t.t += dt;
                    if (t.t > 40) e.task = null;
                    return;
                }
                if (t.step == 0)
                {
                    t.step = 1;
                    t.t = 0;
                }
                a.faceYaw = t.slot.slot.face;
                Pose(a, ShelfPose(t.slot.slot.centerWeb.y));
                t.t += dt * e.SpeedMul;
                if (t.t > 2)
                {
                    int n = g.shelves.RemoveExpired(t.slot);
                    if (n > 0) S.AddStat("wasted", n);
                    Pose(a, null);
                    e.task = null;
                }
                return;
            }
            if (t.kind == "bake")
            {
                if (!a.arrived)
                {
                    t.t += dt;
                    if (t.t > 40) e.task = null;
                    return;
                }
                if (t.step == 0)
                {
                    t.step = 1;
                    t.t = 0;
                }
                a.faceYaw = t.f.s.ry + Mathf.PI; // facing the oven door
                Pose(a, "work");
                t.t += dt * e.SpeedMul;
                if (t.t > 3)
                {
                    if (g.furniture.items.ContainsKey(t.f.s.uid) && !t.f.hidden) g.bakery.StartBake(t.f);
                    Pose(a, null);
                    e.task = null;
                }
                return;
            }
            var bx = t.box;
            var sl = t.slot;
            bool boxGone = !g.boxes.items.ContainsKey(bx.s.uid) || PlayerHas(bx) || (bx.held && e.carrying != bx);
            if (boxGone)
            {
                if (e.carrying == bx) e.carrying = null;
                CarryArms(e, false);
                Pose(a, null);
                e.task = null;
                return;
            }
            switch (t.step)
            {
                case 0: // walk to the box
                    t.t += dt;
                    if (a.arrived || Dist(a.pos, bx.WebPos) < 1.0f)
                    {
                        a.Stop();
                        PickUp(e, bx);
                        t.step = 1;
                        t.t = 0;
                        a.GoTo(sl.slot.accessWeb.x, sl.slot.accessWeb.z, P.nav);
                    }
                    else if (t.t > 30) e.task = null;
                    break;
                case 1: // carry it to the shelf
                    t.t += dt;
                    if (a.arrived || t.t > 45)
                    {
                        a.faceYaw = sl.slot.face;
                        a.yaw = sl.slot.face;
                        PutDown(e, bx, 0.45f);
                        t.step = 2;
                        t.t = 0;
                    }
                    break;
                case 2: // fill the shelf from the box
                    a.faceYaw = sl.slot.face;
                    Pose(a, ShelfPose(sl.slot.centerWeb.y));
                    t.t += dt * e.SpeedMul;
                    if (t.t > 0.28f)
                    {
                        t.t = 0;
                        int placed = bx.s.count > 0 && g.shelves.CanPlace(sl, bx.def.id, out _) ? g.shelves.Place(sl, bx.def.id, 1, bx.s.exp) : 0;
                        if (placed > 0)
                        {
                            bx.s.count -= placed;
                            g.boxes.RefreshContents(bx);
                        }
                        else
                        {
                            // done: the empty box goes to the recycling, a leftover box back on a rack
                            Pose(a, null);
                            PickUp(e, bx);
                            t.step = 3;
                            if (bx.s.count <= 0)
                            {
                                t.f = NearestRecycler(a.pos);
                                if (t.f != null)
                                {
                                    var p = Front(t.f, 0.5f);
                                    a.GoTo(p.x, p.z, P.nav);
                                }
                                else t.step = 4;
                            }
                            else if (FindRackSpot(a.pos, out var rack, out int spot, out var acc))
                            {
                                t.f = rack;
                                t.rackSpot = spot;
                                a.GoTo(acc.x, acc.z, P.nav);
                            }
                            else t.step = 4;
                        }
                    }
                    break;
                case 3: // to the recycling / the rack
                    t.t += dt;
                    if (a.arrived || t.t > 45)
                    {
                        if (bx.s.count <= 0)
                        {
                            e.carrying = null;
                            CarryArms(e, false);
                            Dispose(bx, t.f);
                            e.task = null;
                        }
                        else if (t.f != null && t.rackSpot >= 0)
                        {
                            e.carrying = null;
                            CarryArms(e, false);
                            if (!PutOnRack(bx, t.f, t.rackSpot)) PutDown(e, bx);
                            e.task = null;
                        }
                        else t.step = 4;
                    }
                    break;
            }
            if (e.task != null && t.step == 4)
            {
                // nowhere to take it: leave it here
                PutDown(e, bx);
                Pose(a, null);
                e.task = null;
            }
        }

        // ------------------------------------------------------------------ cleaners
        void Cleaner(Employee e, float dt)
        {
            var a = e.agent;
            var t = e.task;
            var cl = g.cleaning;
            if (t == null)
            {
                if ((e.retryT -= dt) > 0)
                {
                    Wander(e, dt);
                    return;
                }
                // priorities: spills > full bins > restrooms > litter > dirty floor > fridge glass
                if (cl != null)
                    foreach (var sp in cl.spills)
                    {
                        if (SpillClaimed(sp.uid) || !g.store.IsIndoors(sp.x, sp.z)) continue;
                        e.task = new StaffTask { kind = "spill", spill = sp.uid, pos = new Vector3(sp.x, 0, sp.z) };
                        a.GoTo(sp.x, sp.z, P.nav);
                        SetProp(e, PropKind.Mop);
                        return;
                    }
                foreach (var f in g.furniture.items.Values)
                {
                    if (f.hidden || f.def.interact != "trash" || Interaction.RawF(f.s, "fill") < 7 || FurnClaimed(f)) continue;
                    e.task = new StaffTask { kind = "bin", f = f, pos = Front(f, 0.7f) };
                    SetProp(e, PropKind.None);
                    a.GoTo(e.task.pos.x, e.task.pos.z, P.nav);
                    return;
                }
                if (cl != null)
                    foreach (var which in new[] { "cust", "staff" })
                    {
                        string room = which == "cust" ? "custwc" : "staffwc";
                        if (cl.Wc(which) <= 0.45f || !g.store.HasRoom(room)) continue;
                        bool taken = false;
                        foreach (var o in list) if (o.task != null && o.task.kind == "wc" && o.task.which == which) taken = true;
                        if (taken) continue;
                        e.task = new StaffTask { kind = "wc", which = which, pos = which == "cust" ? new Vector3(-2.0f, 0, -24.5f) : new Vector3(-1.2f, 0, -20.4f) };
                        SetProp(e, PropKind.None);
                        a.GoTo(e.task.pos.x, e.task.pos.z, P.nav);
                        return;
                    }
                foreach (var b in g.boxes.items.Values)
                {
                    if (b.Kind != "litter" || b.held || PlayerHas(b) || BoxClaimed(b)) continue;
                    var bp = b.WebPos;
                    if (!g.store.IsIndoors(bp.x, bp.z)) continue;
                    e.task = new StaffTask { kind = "litter", box = b, pos = bp };
                    a.GoTo(bp.x, bp.z, P.nav);
                    return;
                }
                if (cl != null)
                {
                    float dirt = cl.DirtiestSpot(out float dx, out float dz);
                    bool taken = false;
                    foreach (var o in list) if (o != e && o.task != null && o.task.kind == "floor" && Dist(o.task.pos, new Vector3(dx, 0, dz)) < 2.5f) taken = true;
                    if (dirt > 0.25f && !taken)
                    {
                        e.task = new StaffTask { kind = "floor", pos = new Vector3(dx, 0, dz) };
                        a.GoTo(dx, dz, P.nav);
                        SetProp(e, PropKind.Mop);
                        return;
                    }
                }
                foreach (var f in g.furniture.items.Values)
                {
                    if (f.hidden || !f.def.coolTarget.HasValue || Interaction.RawF(f.s, "dirt") <= 0.4f || FurnClaimed(f)) continue;
                    e.task = new StaffTask { kind = "glass", f = f, pos = Front(f, 0.5f) };
                    SetProp(e, PropKind.None);
                    a.GoTo(e.task.pos.x, e.task.pos.z, P.nav);
                    return;
                }
                SetProp(e, PropKind.None);
                e.retryT = 2;
                Wander(e, dt);
                return;
            }
            if (t.step == 0)
            {
                // walking there
                t.t += dt;
                if (t.kind == "spill" && (cl == null || cl.Find(t.spill) == null)) { EndClean(e); return; }
                if (t.kind == "litter" && !g.boxes.items.ContainsKey(t.box.s.uid)) { EndClean(e); return; }
                if (!a.arrived && t.t < 40) return;
                t.step = 1;
                t.t = 0;
                if (t.f != null) a.faceYaw = YawTo(a.pos, t.f.world.MultiplyPoint3x4(Vector3.zero));
            }
            t.t += dt * e.SpeedMul;
            switch (t.kind)
            {
                case "spill":
                    SetMopping(e, true);
                    if (cl == null || cl.Find(t.spill) == null) { EndClean(e); break; }
                    if (t.t > 4)
                    {
                        cl.RemoveSpill(t.spill);
                        EndClean(e);
                    }
                    break;
                case "floor":
                    SetMopping(e, true);
                    if (cl != null) cl.MopAt(a.pos.x, a.pos.z, dt * e.SpeedMul * 0.8f);
                    if (t.t > 6) EndClean(e);
                    break;
                case "bin":
                    if (t.step == 1)
                    {
                        Pose(a, "work");
                        if (t.t > 1.5f)
                        {
                            Interaction.SetRaw(t.f.s, "fill", 0);
                            Pose(a, null);
                            SetProp(e, PropKind.Bag, "#1f2a24");
                            t.step = 2;
                            t.t = 0;
                            var d = NearestDumpster(a.pos);
                            a.GoTo(d.x, d.z, P.nav);
                        }
                    }
                    else if (a.arrived || t.t > 40)
                    {
                        SetProp(e, PropKind.None);
                        e.task = null;
                    }
                    break;
                case "wc":
                    Pose(a, "work");
                    if (t.t > 5)
                    {
                        if (cl != null) cl.SetWc(t.which, 0);
                        EndClean(e);
                    }
                    break;
                case "litter":
                    Pose(a, "crouch");
                    if (t.t > 1.2f)
                    {
                        if (g.boxes.items.ContainsKey(t.box.s.uid) && !PlayerHas(t.box)) g.RemoveBox(t.box.s.uid);
                        EndClean(e);
                    }
                    break;
                case "glass":
                    Pose(a, "work");
                    if (t.t > 2.5f)
                    {
                        Interaction.SetRaw(t.f.s, "dirt", 0);
                        EndClean(e);
                    }
                    break;
                default:
                    EndClean(e);
                    break;
            }
        }

        void EndClean(Employee e)
        {
            SetMopping(e, false);
            Pose(e.agent, null);
            e.task = null;
        }

        // ------------------------------------------------------------------ warehouse
        void Warehouse(Employee e, float dt)
        {
            var a = e.agent;
            var t = e.task;
            var home = new Vector2(-4, -6);
            if (t == null)
            {
                if ((e.retryT -= dt) > 0)
                {
                    Wander(e, dt, home);
                    return;
                }
                // empty boxes lying around → recycling; full boxes outside or in the warehouse → racks
                BoxRT target = null;
                foreach (var b in g.boxes.items.Values)
                {
                    if (b.held || b.s.OnRack || b.Kind != "box" || b.s.count > 0 || PlayerHas(b) || BoxClaimed(b)) continue;
                    target = b;
                    break;
                }
                if (target == null && g.store.HasRoom("storage") && FindRackSpot(new Vector3(home.x, 0, home.y), out _, out _, out _))
                {
                    float bd = float.MaxValue;
                    foreach (var b in g.boxes.items.Values)
                    {
                        if (b.held || b.s.OnRack || b.Kind != "box" || b.s.count <= 0 || PlayerHas(b) || BoxClaimed(b)) continue;
                        var bp = b.WebPos;
                        string area = g.store.AreaAt(bp.x, bp.z);
                        if (area != "outside" && area != "storage" && area != "storage2") continue;
                        float d = Dist(bp, a.pos);
                        if (d < bd)
                        {
                            bd = d;
                            target = b;
                        }
                    }
                }
                if (target == null)
                {
                    e.retryT = 2;
                    Wander(e, dt, home);
                    return;
                }
                e.task = new StaffTask { kind = target.s.count <= 0 ? "recycle" : "rack", box = target };
                var ba = BoxAccess(target);
                a.GoTo(ba.x, ba.z, P.nav);
                return;
            }
            var box = t.box;
            t.t += dt;
            if (!g.boxes.items.ContainsKey(box.s.uid) || PlayerHas(box) || (box.held && e.carrying != box))
            {
                if (e.carrying == box) e.carrying = null;
                CarryArms(e, false);
                e.task = null;
                return;
            }
            if (t.step == 0)
            {
                if (a.arrived || Dist(a.pos, box.WebPos) < 1.1f)
                {
                    a.Stop();
                    PickUp(e, box);
                    t.step = 1;
                    t.t = 0;
                    if (t.kind == "recycle")
                    {
                        t.f = NearestRecycler(a.pos);
                        if (t.f == null) { t.step = 9; }
                        else
                        {
                            var p = Front(t.f, 0.5f);
                            a.GoTo(p.x, p.z, P.nav);
                        }
                    }
                    else if (FindRackSpot(a.pos, out var rack, out int spot, out var acc))
                    {
                        t.f = rack;
                        t.rackSpot = spot;
                        a.GoTo(acc.x, acc.z, P.nav);
                    }
                    else t.step = 9;
                }
                else if (t.t > 40) e.task = null;
            }
            else if (t.step == 1 && (a.arrived || t.t > 45))
            {
                e.carrying = null;
                CarryArms(e, false);
                if (t.kind == "recycle") Dispose(box, t.f);
                else if (!PutOnRack(box, t.f, t.rackSpot)) PutDown(e, box);
                e.task = null;
            }
            if (e.task != null && t.step == 9)
            {
                PutDown(e, box);
                e.task = null;
            }
        }

        // ------------------------------------------------------------------ security
        void Security(Employee e, float dt)
        {
            var a = e.agent;
            var door = Entrance();
            if (a.arrived && Util.Chance(dt * 0.05f)) a.GoTo(door.x + Util.Rand(-3, 3), Util.Rand(-4, -1.5f), P.nav);
            if (a.arrived) Pose(a, null);
            if (g.customers == null) return;
            foreach (var c in g.customers.list)
            {
                if (c.removed || c.state != CState.Steal) continue;
                if (Dist(c.agent.pos, a.pos) < 6 && Util.Chance(dt * 0.9f))
                {
                    a.faceYaw = YawTo(a.pos, c.agent.pos);
                    g.customers.CatchThief(c, false);
                    break;
                }
            }
        }

        // ------------------------------------------------------------------ technicians
        void Technician(Employee e, float dt)
        {
            var a = e.agent;
            var t = e.task;
            if (t == null)
            {
                // the main breaker tripped: the technician resets it in the electrical room
                if (g.power.Tripped && S.rooms.Contains("electrical") && !list.Exists(o => o.task != null && o.task.kind == "breaker"))
                {
                    e.task = new StaffTask { kind = "breaker" };
                    a.GoTo(-14.8f, -28.8f, P.nav);
                    return;
                }
                if ((e.retryT -= dt) > 0)
                {
                    Wander(e, dt);
                    return;
                }
                FurnRT worn = null;
                foreach (var f in g.furniture.items.Values) if (!f.hidden && f.s.broken && !FurnClaimed(f)) { worn = f; break; }
                if (worn == null)
                    foreach (var f in g.furniture.items.Values) if (!f.hidden && f.def.breaks && f.s.cond < 55 && !FurnClaimed(f)) { worn = f; break; }
                if (worn == null)
                {
                    e.retryT = 2;
                    Wander(e, dt);
                    return;
                }
                e.task = new StaffTask { kind = worn.s.broken ? "repair" : "service", f = worn };
                var p = Front(worn, 0.55f);
                a.GoTo(p.x, p.z, P.nav);
                return;
            }
            if (t.step == 0)
            {
                t.t += dt;
                if (!a.arrived && t.t < 45) return;
                t.step = 1;
                t.t = 0;
                a.faceYaw = t.f != null ? YawTo(a.pos, t.f.world.MultiplyPoint3x4(Vector3.zero)) : YawTo(a.pos, new Vector3(-15.85f, 0, -28.8f));
            }
            Pose(a, "work");
            t.t += dt * e.SpeedMul;
            if (t.kind == "breaker")
            {
                if (t.t > 3)
                {
                    g.power.ResetBreaker();
                    Pose(a, null);
                    e.task = null;
                }
                return;
            }
            if (t.t > 5)
            {
                var f = t.f;
                if (g.furniture.items.ContainsKey(f.s.uid))
                {
                    if (f.s.broken)
                    {
                        g.eco.Spend(Interaction.RepairCost(f), "repairs");
                        g.power.Repaired(f);
                        Toasts.Show($"{e.name} repaired the {f.def.name}", ToastKind.Good, 3, "🔧");
                    }
                    else f.s.cond = 100;
                }
                Pose(a, null);
                e.task = null;
            }
        }

        // ------------------------------------------------------------------ the store manager
        void Manager(Employee e, float dt)
        {
            if (S.phase == "prep" && !S.open && !g.endingDay && S.minutes >= S.openHour * 60)
            {
                if (g.eco.OpenStore()) Toasts.Show($"{e.name} opened the store", ToastKind.Info, 3, "👔");
            }
            Wander(e, dt, new Vector2(-11, -15));
        }

        /// <summary>Loose boxes of products still waiting to be unpacked (at the delivery spot, on the floor, carried);
        /// boxes kept on the storage racks do not count.</summary>
        int WaitingBoxes()
        {
            int n = 0;
            foreach (var b in g.boxes.items.Values)
                if (b.Kind == "box" && b.s.count > 0 && b.s.rackF == 0) n++;
            return n;
        }

        // the manager orders at most a truckload at a time, and nothing while this many boxes still wait to be
        // unpacked: in a big store the team could not keep up and the boxes piled up on the street
        const int AUTO_ORDER_BOXES = 12, AUTO_ORDER_WAITING = 30;

        /// <summary>The store manager orders products that are running out (every 45 s while on duty), the emptiest
        /// first.</summary>
        void AutoOrder(float dt)
        {
            if ((autoOrderT -= dt) > 0) return;
            autoOrderT = 45;
            int waiting = WaitingBoxes();
            if (waiting >= AUTO_ORDER_WAITING) return;
            var want = new List<(OrderLine line, float fill)>();
            var seen = new HashSet<string>();
            foreach (var r in g.shelves.All)
            {
                var st = r.Stock;
                if (st == null || st.pid == null || !seen.Add(st.pid)) continue;
                if (!Data.productMap.TryGetValue(st.pid, out var p)) continue;
                int shelf = g.shelves.ShelfCount(st.pid), boxes = g.boxes.CountInBoxes(st.pid);
                bool pending = false;
                foreach (var o in S.orders) foreach (var l in o.lines) if (l.pid == st.pid) pending = true;
                int slots = g.shelves.AssignedSlots(st.pid).Count;
                int need = Mathf.Max(p.perBox, slots * 8);
                if (!pending && shelf + boxes < need)
                    want.Add((new OrderLine { pid = st.pid, qty = Mathf.Max(1, Mathf.Min(4, Mathf.CeilToInt(slots / 2f))) }, (shelf + boxes) / (float)need));
            }
            want.Sort((a, b) => a.fill.CompareTo(b.fill));
            var lines = new List<OrderLine>();
            int room = Mathf.Min(AUTO_ORDER_BOXES, AUTO_ORDER_WAITING - waiting);
            foreach (var w in want)
            {
                if (room <= 0) break;
                var line = w.line;
                line.qty = Mathf.Min(line.qty, room);
                room -= line.qty;
                lines.Add(line);
            }
            if (lines.Count == 0) return;
            double total = 0;
            foreach (var l in lines) total += OrderSystem.LinePrice(l);
            if (!g.eco.CanAfford(total + 200)) return;
            if (g.orders.Place(lines, false)) Toasts.Show($"The store manager ordered {lines.Count} product{(lines.Count == 1 ? "" : "s")}", ToastKind.Info, 3, "👔");
        }

        /// <summary>The player sends a tired employee on a break right away.</summary>
        public void SendOnBreak(Employee e)
        {
            if (e == null || e.agent == null || e.status != "working" || e.carrying != null) return;
            Release(e);
            e.status = "break";
            e.statusT = 0;
            Bubbles.Show(e.agent, "☕", 2.5f);
            if (g.store.HasRoom("breakroom")) e.agent.GoTo(-12.2f + Util.Rand(-0.8f, 0.8f), -21.3f + Util.Rand(-0.4f, 0.4f), P.nav);
            else e.agent.Stop();
            Toasts.Show($"{e.name} is taking a break", ToastKind.Info, 2, "☕");
        }

        // ------------------------------------------------------------------ the day
        /// <summary>Morning bookkeeping: everybody is rested, morale from the staff rooms, sick days, new applicants.</summary>
        public void DayStart()
        {
            ClearAgents();
            var quit = new List<Employee>();
            foreach (var e in list)
            {
                e.daysWorked++;
                e.energy = 100;
                e.sick = S.day > 3 && Util.Chance(0.03f);
                float mor = e.morale;
                mor += g.store.HasRoom("breakroom") ? 2 : -2;
                if (g.store.HasRoom("lockers")) mor += 1;
                mor += g.store.HasRoom("staffwc") ? 1 : -1;
                e.morale = Mathf.Clamp(mor, 10, 100);
                if (e.sick) Toasts.Show($"{e.name} called in sick today", ToastKind.Bad, 4, "🤒");
                if (e.morale < 20 && Util.Chance(0.3f)) quit.Add(e);
            }
            foreach (var e in quit)
            {
                Toasts.Show($"{e.name} quit because of low morale!", ToastKind.Bad, 5, "😞");
                Fire(e, true);
            }
            RefreshCandidates();
        }
    }
}
