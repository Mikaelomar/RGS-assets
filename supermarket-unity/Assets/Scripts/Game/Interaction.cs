// What the crosshair points at, the prompt and the action buttons, and what a tap or a hold does (port of
// game/Actions.ts): picking up, carrying and dropping boxes, stocking shelves item by item, taking items back
// into a box, removing expired stock, prices, storage racks, trash bins, recycling, the dumpster, the computer,
// coffee and snacks and repairs. Flat-pack furniture is assembled in build mode (BuildMode), which uses the
// placement checks at the end of this file. Pallets are pushed with the pallet jack (Pallets) or lifted with the
// forklift (Forklift); while doing that, the prompt and the buttons belong to them.
using System.Collections.Generic;
using UnityEngine;

namespace Supermarket
{
    public class Interaction
    {
        public const float REACH = 2.7f;

        enum TK { Box, Slot, Rack, Furn, Floor, Person, Sign, Vehicle }
        enum ActKind { Tap, Hold, Repeat }

        class Target
        {
            public TK t;
            public BoxRT box;
            public SlotRef slot;
            public FurnRT f;
            public Customer cu;
            public Employee emp;
            public Store.WallSign sign;
            public int spot;
            public Vector3 point; // web space
        }

        /// <summary>Prompt for the current target: the main action (E / big button) and an optional second
        /// action (F / small button), e.g. "Place" and "Take back" on a shelf.</summary>
        class PromptInfo
        {
            public string text, sub;
            public string label, mode;       // main action; mode tells the action apart (place, take, price...)
            public string altLabel, altMode; // second action
            public bool hold, warn, repeat, altRepeat;
            public float holdTime = 1;
        }

        readonly GameRoot g;
        /// <summary>The box in the player's hands (null = nothing).</summary>
        public BoxRT carry;
        Target target;
        PromptInfo info;
        float holdT, repeatT, xpAcc;
        string holdKey = "", lockedMode;
        readonly RaycastHit[] hits = new RaycastHit[24];
        readonly Collider[] overlaps = new Collider[24];
        readonly HudAction actBtn = new HudAction { id = "act", key = "E" };
        readonly HudAction altBtn = new HudAction { id = "alt", key = "F" };
        readonly HudAction dropBtn = new HudAction { id = "drop", key = "Q", label = "DROP", icon = "⬇" };
        readonly HudAction toolBtn = new HudAction { id = "tool", key = "T", label = "MOP", icon = "🧹" };
        readonly HudAction forkBtn = new HudAction { id = "act", key = "E", label = "LIFT", icon = "⬆" };
        readonly HudAction exitBtn = new HudAction { id = "drop", key = "Q", label = "EXIT", icon = "🚪" };
        readonly HudAction setDownBtn = new HudAction { id = "act", key = "E", label = "SET DOWN", icon = "⬇" };
        Transform mopView;
        bool mopping;
        float mopT;
        static readonly Color Gold = UiKit.Hex("#ffca28");

        public Interaction(GameRoot root)
        {
            g = root;
            dropBtn.color = UiKit.Hex("#546e7a");
            toolBtn.color = UiKit.Hex("#00897b");
            altBtn.color = UiKit.Blue;
            exitBtn.color = UiKit.Hex("#546e7a");
            setDownBtn.color = UiKit.Orange;
        }

        GameState S => g.state;

        // ------------------------------------------------------------------ frame
        public void Tick(float dt)
        {
            var hud = g.hud;
            hud.actions.Clear();
            hud.prompt = null;
            hud.promptSub = null;
            hud.promptWarn = false;
            hud.holdProgress = -1;
            if (carry != null && carry.go == null) carry = null; // removed elsewhere
            UpdateMopView(dt);
            if (g.checkout != null && g.checkout.PlayerAtRegister)
            {
                // the register screen takes over (RegisterUi)
                target = null;
                info = null;
                lockedMode = null;
                holdT = 0;
                return;
            }
            // driving the forklift or pushing a pallet takes over the prompt and the buttons
            if (VehicleTick())
            {
                target = null;
                info = null;
                lockedMode = null;
                holdT = 0;
                return;
            }
            // build mode (B / the build button) takes over the prompt and the buttons
            if (g.build != null)
            {
                if (Input.GetKeyDown(KeyCode.B) && !g.input.modal) g.build.Toggle();
                if (g.build.Active)
                {
                    target = null;
                    info = null;
                    lockedMode = null;
                    holdT = 0;
                    g.build.Tick(dt);
                    return;
                }
            }

            target = Pick();
            info = target != null ? Prompt(target) : null;
            if (info != null)
            {
                hud.prompt = info.text;
                hud.promptSub = info.sub;
                hud.promptWarn = info.warn;
            }
            bool canAct = info != null && !string.IsNullOrEmpty(info.label);
            bool canAlt = info != null && !string.IsNullOrEmpty(info.altLabel);
            if (canAct)
            {
                actBtn.label = info.label.ToUpperInvariant();
                actBtn.icon = UiArt.ActionIcon(info.label, info.mode, info.text);
                actBtn.key = info.hold ? "Hold E" : "E";
                actBtn.color = info.warn ? UiKit.Orange : UiKit.Green;
                hud.actions.Add(actBtn);
            }
            if (canAlt)
            {
                altBtn.label = info.altLabel.ToUpperInvariant();
                altBtn.icon = UiArt.ActionIcon(info.altLabel, info.altMode, info.text);
                hud.actions.Add(altBtn);
            }
            if (carry != null) hud.actions.Add(dropBtn);
            bool hasMop = S.player.tool == "mop" || S.Stat("hasMop") > 0;
            if (hasMop && carry == null)
            {
                toolBtn.label = S.player.tool == "mop" ? "HANDS" : "MOP";
                toolBtn.icon = S.player.tool == "mop" ? "✋" : "🧹";
                hud.actions.Add(toolBtn);
            }

            var input = g.input;
            if (hasMop && ((Input.GetKeyDown(KeyCode.T) && !input.modal) || hud.ActionPressed("tool")))
            {
                if (carry != null) Toasts.Show("Put the box down first", ToastKind.Bad);
                else SetTool(S.player.tool == "mop" ? "none" : "mop");
            }
            mopping = false;
            if (carry != null && (input.dropPressed || hud.ActionPressed("drop")))
            {
                DropCarry();
                return;
            }
            bool pressed = input.actionPressed || hud.ActionPressed("act");
            bool down = input.actionDown || hud.ActionHeld("act");
            bool altPressed = Input.GetKeyDown(KeyCode.F) && !input.modal || hud.ActionPressed("alt");
            bool altDown = Input.GetKey(KeyCode.F) && !input.modal || hud.ActionHeld("alt");
            if (!down && !altDown) lockedMode = null;

            string key = target != null ? KeyOf(target) : "";
            if (key != holdKey)
            {
                holdKey = key;
                holdT = 0;
                repeatT = 0;
            }
            if (target == null || (!canAct && !canAlt)) return;

            if (canAct && info.hold)
            {
                if (down)
                {
                    holdT += dt;
                    float ht = info.holdTime;
                    hud.holdProgress = ht >= 999 ? holdT % 1 : holdT / ht;
                    WhileHold(target, dt);
                    if (ht < 999 && holdT >= ht)
                    {
                        holdT = 0;
                        Act(target, ActKind.Hold, info.mode);
                        hud.holdProgress = -1;
                    }
                }
                else holdT = 0;
            }
            else if (canAct && pressed)
            {
                lockedMode = info.mode;
                Act(target, ActKind.Tap, info.mode);
                repeatT = -0.35f;
                return;
            }
            if (canAlt && altPressed)
            {
                lockedMode = info.altMode;
                Act(target, ActKind.Tap, info.altMode);
                repeatT = -0.35f;
                return;
            }
            // holding the button repeats (stocking item by item); a run keeps the mode it started with,
            // so taking items back does not turn into placing them once the box is no longer empty
            if ((down || altDown) && lockedMode != null)
            {
                string mode = null;
                if (canAct && info.repeat && info.mode == lockedMode) mode = info.mode;
                else if (canAlt && info.altRepeat && info.altMode == lockedMode) mode = info.altMode;
                if (mode == null) return;
                repeatT += dt;
                if (repeatT >= 0.11f)
                {
                    repeatT = 0;
                    Act(target, ActKind.Repeat, mode);
                }
            }
        }

        /// <summary>The forklift's and the pallet jack's prompt and buttons. True while one of them is in use.</summary>
        bool VehicleTick()
        {
            var hud = g.hud;
            var input = g.input;
            bool touch = input.touchMode;
            var fk = g.forklift;
            if (fk != null && fk.driving)
            {
                hud.prompt = "🚜 Driving the forklift";
                hud.promptSub = fk.Carrying
                    ? (touch ? "LOWER sets the pallet down · EXIT gets out" : "E lowers the pallet · Q gets out")
                    : (touch ? "Drive the forks under a pallet, then LIFT · EXIT gets out" : "Drive the forks under a pallet, then E lifts it · Q gets out");
                forkBtn.label = fk.Carrying ? "LOWER" : "LIFT";
                forkBtn.icon = fk.Carrying ? "⬇" : "⬆";
                forkBtn.color = fk.Carrying ? UiKit.Orange : UiKit.Green;
                hud.actions.Add(forkBtn);
                hud.actions.Add(exitBtn);
                if (input.actionPressed || hud.ActionPressed("act")) fk.ToggleForks();
                else if (input.dropPressed || hud.ActionPressed("drop")) fk.Exit();
                return true;
            }
            var pl = g.pallets;
            if (pl != null && pl.Pushing)
            {
                int n = pl.PushedCount;
                hud.prompt = "🛻 Pushing a pallet";
                hud.promptSub = (n > 0 ? $"{n} box{(n == 1 ? "" : "es")} on it · " : "") + (touch ? "tap SET DOWN where you want it" : "E or Q sets it down");
                hud.actions.Add(setDownBtn);
                if (input.actionPressed || input.dropPressed || hud.ActionPressed("act")) pl.Release();
                return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ targeting
        public static bool RayBox(Ray r, Bounds b, out float t)
        {
            float tmin = 0, tmax = float.MaxValue;
            Vector3 o = r.origin, d = r.direction, mn = b.min, mx = b.max;
            for (int i = 0; i < 3; i++)
            {
                if (Mathf.Abs(d[i]) < 1e-8f)
                {
                    if (o[i] < mn[i] || o[i] > mx[i]) { t = 0; return false; }
                    continue;
                }
                float inv = 1f / d[i];
                float t1 = (mn[i] - o[i]) * inv, t2 = (mx[i] - o[i]) * inv;
                if (t1 > t2) { float tmp = t1; t1 = t2; t2 = tmp; }
                if (t1 > tmin) tmin = t1;
                if (t2 < tmax) tmax = t2;
                if (tmin > tmax) { t = 0; return false; }
            }
            t = tmin;
            return true;
        }

        /// <summary>World box of a furniture piece (web space).</summary>
        public static Bounds FurnBounds(FurnRT f)
        {
            var fp = FurnitureSystem.Footprint(f.def, f.s.x, f.s.z, f.s.ry);
            float y0 = Data.layout.FLOOR_Y;
            var b = new Bounds();
            b.SetMinMax(new Vector3(fp.x, y0, fp.y), new Vector3(fp.z, y0 + Mathf.Max(0.05f, f.def.sizeH), fp.w));
            return b;
        }

        Target Pick()
        {
            var camT = g.player.cam.transform;
            Vector3 o = WS.FromU(camT.position), d = WS.FromU(camT.forward);
            var ray = new Ray(o, d);
            Target best = null;
            float bestD = REACH;
            float px = o.x, pz = o.z;
            bool Near(Bounds b, float r) => b.max.x > px - r && b.min.x < px + r && b.max.z > pz - r && b.min.z < pz + r;
            bool Hit(Bounds b, float reach)
            {
                if (!RayBox(ray, b, out float dist) || dist >= bestD || dist > reach) return false;
                bestD = dist;
                return true;
            }

            // loose boxes
            foreach (var b in g.boxes.items.Values)
            {
                if (b.held || b.col == null || !b.col.enabled) continue;
                var ub = b.col.bounds;
                var bb = new Bounds(WS.FromU(ub.center), ub.size);
                if (!Near(bb, 4)) continue;
                bb.Expand(0.08f);
                if (Hit(bb, REACH)) best = new Target { t = TK.Box, box = b };
            }
            // furniture, its shelf slots and free rack spots
            foreach (var f in g.furniture.items.Values)
            {
                if (f.hidden) continue;
                var fb = FurnBounds(f);
                if (!Near(fb, 5)) continue;
                if (!RayBox(ray, fb, out float df) || df > REACH + 0.6f) continue;
                bool sub = false;
                foreach (var sl in f.slots)
                {
                    var r = g.shelves.Find(f, sl);
                    if (r == null) continue;
                    var sb = r.WebBounds;
                    sb.Expand(0.02f);
                    if (Hit(sb, REACH + 0.3f)) { best = new Target { t = TK.Slot, slot = r, f = f }; sub = true; }
                }
                if (carry != null && f.def.rackSpots.Length > 0)
                {
                    for (int i = 0; i < f.def.rackSpots.Length; i++)
                    {
                        if (f.s.rack != null && i < f.s.rack.Count && f.s.rack[i] != 0) continue;
                        var pos = f.world.MultiplyPoint3x4(f.def.rackSpots[i]);
                        var rb = new Bounds(new Vector3(pos.x, pos.y + 0.35f, pos.z), new Vector3(0.6f, 0.7f, 0.6f));
                        if (Hit(rb, REACH + 0.4f)) { best = new Target { t = TK.Rack, f = f, spot = i, point = pos }; sub = true; }
                    }
                }
                if (!sub && df < bestD)
                {
                    bestD = df;
                    best = new Target { t = TK.Furn, f = f };
                }
            }
            // the parked forklift
            if (g.forklift != null && g.forklift.Parked)
            {
                var vb = g.forklift.WebBounds;
                if (Near(vb, 5) && Hit(vb, REACH)) best = new Target { t = TK.Vehicle, point = g.forklift.WebPos };
            }
            // customers (to greet them, to hear a complaint, to stop a shoplifter)
            if (g.customers != null)
            {
                foreach (var cu in g.customers.list)
                {
                    var a = cu.agent;
                    if (a == null || a.hidden || cu.removed || a.human == null) continue;
                    float hgt = 1.75f * a.human.transform.localScale.y;
                    var pb = new Bounds(new Vector3(a.pos.x, a.pos.y + hgt / 2, a.pos.z), new Vector3(0.5f, hgt, 0.5f));
                    if (!Near(pb, 4)) continue;
                    if (Hit(pb, REACH + 0.8f)) best = new Target { t = TK.Person, cu = cu, point = a.pos };
                }
            }
            // employees (to see who they are and how they are doing)
            if (g.staff != null)
            {
                foreach (var e in g.staff.list)
                {
                    var a = e.agent;
                    if (a == null || a.hidden || a.human == null) continue;
                    float hgt = 1.75f * a.human.transform.localScale.y;
                    var pb = new Bounds(new Vector3(a.pos.x, a.pos.y + hgt / 2, a.pos.z), new Vector3(0.5f, hgt, 0.5f));
                    if (!Near(pb, 4)) continue;
                    if (Hit(pb, REACH + 0.8f)) best = new Target { t = TK.Person, emp = e, point = a.pos };
                }
            }
            // signs: the next expansion, locked rooms
            foreach (var sg in g.store.signs)
            {
                if (!Near(sg.box, 3.5f)) continue;
                if (Hit(sg.box, 3.5f)) best = new Target { t = TK.Sign, sign = sg };
            }
            // the floor
            if (d.y < -0.05f)
            {
                float tF = (Data.layout.FLOOR_Y - o.y) / d.y;
                if (tF > 0 && tF < Mathf.Min(bestD, 3.4f))
                {
                    best = new Target { t = TK.Floor, point = o + d * tF };
                    bestD = tF;
                }
            }
            // nothing behind walls or windows
            if (best != null)
            {
                int n = Physics.RaycastNonAlloc(camT.position, camT.forward, hits, bestD * 0.94f, ~(1 << BoxSystem.HELD_LAYER), QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n; i++) if (g.store.IsWall(hits[i].collider)) return null;
            }
            return best;
        }

        string KeyOf(Target t)
        {
            switch (t.t)
            {
                case TK.Box: return "b" + t.box.s.uid;
                case TK.Slot: return "s" + t.slot.Key;
                case TK.Rack: return "r" + t.f.s.uid + ":" + t.spot;
                case TK.Furn: return "f" + t.f.s.uid;
                case TK.Person: return t.emp != null ? "e" + t.emp.uid + ":" + t.emp.status : "p" + t.cu.GetHashCode() + ":" + t.cu.state;
                case TK.Sign: return "g" + t.sign.kind + t.sign.index + t.sign.room + (g.expansion != null && g.expansion.IsBuilding ? "b" : "") + S.level + (S.open ? "o" : S.phase);
                case TK.Vehicle: return "v";
                default:
                {
                    var sp = g.cleaning != null ? g.cleaning.SpillAt(t.point.x, t.point.z) : null;
                    return sp != null ? "spill" + sp.uid : "floor";
                }
            }
        }

        // ------------------------------------------------------------------ prompts
        static PromptInfo P(string text, string sub, string label, string mode = null, bool warn = false, bool hold = false, float holdTime = 1, bool repeat = false) =>
            new PromptInfo { text = text, sub = sub, label = label, mode = mode ?? label, warn = warn, hold = hold, holdTime = holdTime, repeat = repeat };

        static string PName(string pid) => Data.productMap.TryGetValue(pid ?? "", out var p) ? p.name : pid;
        static string FName(string fid) => Data.furnMap.TryGetValue(fid ?? "", out var f) ? f.name : fid;

        PromptInfo Prompt(Target t)
        {
            switch (t.t)
            {
                case TK.Box: return BoxPrompt(t.box);
                case TK.Slot: return SlotPrompt(t.slot);
                case TK.Rack:
                    if (carry == null) return null;
                    if (carry.Kind != "box") return P("Only product boxes go on racks", null, "", warn: true);
                    return P("Store the box on the rack", null, "Store");
                case TK.Furn: return FurnPrompt(t.f);
                case TK.Person: return carry != null ? null : t.emp != null ? StaffPrompt(t.emp) : PersonPrompt(t.cu);
                case TK.Sign: return carry != null ? null : SignPrompt(t.sign);
                case TK.Vehicle:
                    return carry != null ? P("🚜 Forklift", "Put down what you are carrying first", "", warn: true)
                        : P("🚜 Forklift", "Drive it to move whole pallets of boxes", "Drive");
                case TK.Floor:
                    if (carry != null && carry.Kind == "furniture" && Data.furnMap.TryGetValue(carry.s.furn ?? "", out var def))
                        return P($"Assemble {def.name}", "Choose the spot and turn it, then place it", "Build");
                    return carry == null ? FloorPrompt(t.point) : null;
            }
            return null;
        }

        PromptInfo BoxPrompt(BoxRT b)
        {
            if (carry != null) return null;
            switch (b.Kind)
            {
                case "trash": return P("Pick up trash bag", "Take it to a dumpster outside", "Pick up");
                case "litter": return P("Pick up litter", null, "Pick up");
                case "furniture": return P($"Pick up {FName(b.s.furn)} (flat-pack)", "Carry it where you want it and assemble", "Pick up");
                case "pallet": return PalletPrompt(b);
            }
            if (b.def == null) return null;
            var p = b.def;
            string exp = p.shelfLife > 0 && b.s.count > 0 ? $" · best before day {Mathf.RoundToInt(b.s.exp)}" : "";
            return P($"Pick up {p.name}", b.s.count > 0 ? $"{b.s.count} items{exp}" : "Empty box", "Pick up");
        }

        PromptInfo PalletPrompt(BoxRT b)
        {
            int n = g.pallets != null ? g.pallets.RidersOf(b).Count : 0;
            string boxes = n > 0 ? $"{n} box{(n == 1 ? "" : "es")} on it" : "Empty: the next delivery truck takes it back from the delivery spot";
            if (S.HasUpgrade("palletjack")) return P(n > 0 ? "🛻 Move the pallet with the pallet jack" : "🛻 Move the empty pallet", boxes, "Move");
            if (S.HasUpgrade("forklift")) return P("🪵 Pallet", n > 0 ? boxes + " · lift it with the forklift" : boxes, "");
            return P("🪵 Pallet", n > 0 ? "Buy the Pallet Jack upgrade to move whole pallets" : boxes, "");
        }

        PromptInfo SlotPrompt(SlotRef r)
        {
            var st = r.Stock;
            if (st == null) return null;
            var sh = g.shelves;
            if (carry != null && carry.IsProductBox)
            {
                var p = carry.def;
                // items of this slot can go back into the box when it is empty or holds the same product
                bool canTake = st.pid != null && st.count > 0 && (carry.s.count <= 0 || (st.pid == p.id && carry.s.count < p.perBox));
                if (carry.s.count <= 0)
                {
                    if (canTake) return new PromptInfo { text = $"Take {PName(st.pid)} back into the box", sub = $"{st.count} on shelf · hold to keep taking", label = "Take", mode = "take", repeat = true };
                    return P("The box is empty", "Throw it in a trash or recycling bin", "", warn: true);
                }
                PromptInfo pi;
                if (!sh.CanPlace(r, p.id, out var reason))
                {
                    string sub = st.pid != null && st.pid != p.id && st.count > 0 ? "Use an empty box to clear the slot first"
                        : reason == "Slot is full" ? null : "Needs: " + string.Join(" / ", p.display);
                    pi = P(reason, sub, "", warn: true);
                }
                else
                {
                    int have = st.pid == p.id ? st.count : 0;
                    pi = P($"Place {p.name}", $"{have}/{sh.Capacity(r, p.id)} on shelf · {carry.s.count} in box", "Place", "place", repeat: true);
                }
                if (canTake)
                {
                    pi.altLabel = "Take back";
                    pi.altMode = "take";
                    pi.altRepeat = true;
                }
                return pi;
            }
            if (carry != null) return null;
            int expired = sh.ExpiredCount(r);
            if (expired > 0) return P($"Remove {expired} expired items", "Customers hate expired food!", "Remove", "remove");
            if (st.pid == null) return P("Empty slot", $"{r.slot.def.kind} · bring a box of products", "");
            int cap = sh.Capacity(r, st.pid);
            return P($"{PName(st.pid)} · {Util.Money(sh.PriceOf(st.pid))}", $"{st.count}/{cap} on shelf · tap to change the price", "Price", "price");
        }

        public static float RawF(FurnState s, string key) => s.raw != null ? s.raw[key].F() : 0;

        public static void SetRaw(FurnState s, string key, double v)
        {
            if (s.raw == null) s.raw = JNode.Obj();
            s.raw.Set(key, JNode.Of(v));
        }

        public static int RepairCost(FurnRT f) => Mathf.RoundToInt(f.def.price * 0.06f + 8);

        PromptInfo FurnPrompt(FurnRT f)
        {
            var c = carry;
            var s = f.s;
            var def = f.def;
            string kind = c != null ? c.Kind : null;
            if (s.broken && c == null)
                return P($"Repair {def.name}", $"Broken! Parts {Util.Money(RepairCost(f))} · hold to repair", "Repair", hold: true, holdTime: 3.2f);
            if (c == null && def.coolTarget.HasValue && RawF(s, "dirt") > 0.35f)
                return P($"Clean the {def.name} glass", "Smudged glass looks bad · hold", "Wipe", "wipe", hold: true, holdTime: 1.4f);
            switch (def.interact)
            {
                case "mop":
                    if (c != null) return null;
                    return S.player.tool == "mop" ? P("Put the mop back", null, "Return", "mop") : P("Take the mop", "Clean spills and dirty floors", "Take", "mop");
                case "scrubber":
                    if (c != null) return null;
                    return S.HasUpgrade("scrubber") ? P("Start the floor scrubber", "Cleans the whole floor for $5", "Start", "scrub")
                        : P("Floor scrubber", "Buy the Floor Scrubber upgrade in the app (Store tab)", "");
                case "toilet":
                case "sink":
                {
                    if (c != null || g.cleaning == null) return null;
                    string which = s.room == "custwc" ? "cust" : "staff";
                    float wd = g.cleaning.Wc(which);
                    return wd > 0.25f ? P("Clean the restroom", $"Dirty {Mathf.RoundToInt(wd * 100)}% · hold", "Clean", "wc", hold: true, holdTime: 2.5f) : P("The restroom is clean", null, "");
                }
                case "lockers":
                    return c != null ? null : P("Staff lockers", g.staff != null ? $"{g.staff.OnShiftCount()} employees on shift" : null, "");
                case "oven":
                {
                    if (c != null || g.bakery == null) return null;
                    if (Bakery.Baking(s)) return P("🔥 Baking in progress", $"Ready in {g.bakery.MinutesLeft(f)} min", "");
                    var bp = g.bakery.Choose();
                    if (bp == null)
                        return P("Bakery oven", S.licenses.Contains("bakery") ? "Nothing to bake yet" : "Unlock the Bakery Permit in the app to bake", "");
                    return P($"🔥 Bake {bp.perBox} × {bp.name}", $"Ingredients {Util.Money(Bakery.IngredientCost(bp))} · ready in {Bakery.BAKE_MIN} min", "Bake");
                }
                case "trash":
                {
                    float fill = RawF(s, "fill");
                    if (c != null && kind == "box" && c.s.count <= 0)
                        return fill >= 10 ? P("Trash bin is full!", "Empty it first", "", warn: true) : P("Throw away the empty box", $"Bin {Mathf.RoundToInt(fill)}/10", "Throw");
                    if (c != null && kind == "litter") return P("Throw away litter", null, "Throw");
                    if (c != null && kind == "box" && c.s.count > 0)
                        return P("Throw away the box with products?", $"{c.s.count} items will be wasted · hold", "Waste", warn: true, hold: true, holdTime: 1.2f);
                    if (c == null) return fill > 0 ? P("Take out the trash", $"Bin {Mathf.RoundToInt(fill)}/10 · take the bag to a dumpster", "Empty") : P("Trash bin (empty)", null, "");
                    return null;
                }
                case "recycle":
                case "baler":
                {
                    float v = Data.Cfg("recyclingPerBox", 0.1f) * (def.interact == "baler" ? 3 : 1);
                    if (c != null && kind == "box" && c.s.count <= 0)
                        return P(def.interact == "baler" ? "Bale the cardboard" : "Recycle the empty box", "+" + Util.Money(v), "Recycle");
                    return c != null ? null : P(def.interact == "baler" ? "Cardboard baler" : "Cardboard recycling", "Bring empty boxes here for a small refund", "");
                }
                case "dumpster":
                    if (c != null && (kind == "trash" || kind == "litter" || (kind == "box" && c.s.count <= 0))) return P("Throw it in the dumpster", null, "Throw");
                    return c != null ? null : P("Dumpster", "Trash bags go here", "");
                case "computer":
                    return c != null ? null : P("Use the computer", "Order products & furniture, set prices", "Open");
                case "coffee":
                    return c != null ? null : P("Make a coffee (+30 energy)", "$1.00", "Drink");
                case "vending":
                    return c != null ? null : P("Buy a snack (+15 energy)", "$2.00", "Buy");
                case "sofa":
                    return c != null ? null : P("Rest on the sofa", "Hold to recover energy", "Rest", hold: true, holdTime: 999);
                case "checkout":
                {
                    if (c != null) return null;
                    int n = g.checkout != null ? g.checkout.QueueLength(f) : 0;
                    return P("Work the register", n > 0 ? $"{n} customer{(n == 1 ? "" : "s")} waiting" : "Scan items and take payments", "Checkout", "register");
                }
                case "selfcheckout":
                    if (c != null) return null;
                    if (g.checkout != null && g.checkout.SelfNeedsHelp(f))
                        return P("Help at the self-checkout", "A customer needs a staff member", "Help", "selfhelp", warn: true);
                    return P(def.name, "Customers scan and pay by themselves", "");
                case "safe":
                    return c != null ? null : P("Office safe", "Count the register cash after closing", "Count", "count");
                case "basket":
                case "carts":
                    return c != null ? null : P(def.name, "Customers use these while shopping", "");
                case "tv":
                    return c != null ? null : P("TV: the weather forecast", $"Today: {EventSystem.WeatherName(S.weather)}, {g.power.outdoorTemp:0}°C outside", "");
                case "atm":
                    return c != null ? null : P("ATM", "Earns small fees every day", "");
                case "breaker":
                    if (c != null) return null;
                    if (g.power.Outage)
                        return P(g.power.Tripped ? "Reset the main breaker" : "Grid outage: start the generator", "Hold to restore power", "Reset", hold: true, holdTime: 2.5f, warn: true);
                    return P("Breaker panel", $"Power use: {g.power.currentKW:0.0} kW of {g.power.CapacityKW():0} kW", "");
                case "hvac":
                    return c != null ? null : P("HVAC unit", $"Indoor {g.power.indoorTemp:0}°C · outdoor {g.power.outdoorTemp:0}°C", "");
            }
            if (c == null && def.cat != "fixed")
                return P(def.name, def.slots.Length > 0 ? "Look at a shelf level to stock it" : def.desc, "");
            return null;
        }

        // ------------------------------------------------------------------ actions
        void Act(Target t, ActKind kind, string mode)
        {
            switch (t.t)
            {
                case TK.Box:
                    if (carry != null || kind != ActKind.Tap) return;
                    if (t.box.Kind == "pallet") g.pallets?.Grab(t.box);
                    else PickUp(t.box);
                    return;
                case TK.Vehicle:
                    if (carry == null && kind == ActKind.Tap) g.forklift?.Enter();
                    return;
                case TK.Slot:
                    ActSlot(t.slot, kind, mode);
                    return;
                case TK.Rack:
                    if (carry != null && carry.Kind == "box" && kind == ActKind.Tap) StoreOnRack(t.f, t.spot);
                    return;
                case TK.Furn:
                    ActFurn(t.f, kind);
                    return;
                case TK.Floor:
                    if (carry != null && carry.Kind == "furniture" && kind == ActKind.Tap && g.build != null) g.build.StartAssemble(carry, t.point);
                    else if (carry == null && kind == ActKind.Hold && mode == "mopspill" && S.player.tool == "mop" && g.cleaning != null)
                    {
                        var sp = g.cleaning.SpillAt(t.point.x, t.point.z);
                        if (sp != null)
                        {
                            g.cleaning.RemoveSpill(sp.uid);
                            GameAudio.Play("success", t.point, 0.6f);
                            Toasts.Show("Spill cleaned up!", ToastKind.Good, 2, "✨");
                            GainXP(4, t.point);
                            g.tutorial?.Event("clean");
                            g.missions?.Bump("clean");
                        }
                    }
                    return;
                case TK.Person:
                    if (carry == null && kind == ActKind.Tap)
                    {
                        if (t.emp != null) ActStaff(t.emp, mode);
                        else ActPerson(t.cu, mode);
                    }
                    return;
                case TK.Sign:
                    if (t.sign.kind == "open")
                    {
                        if (carry != null || kind != ActKind.Tap) return;
                        if (S.open) g.eco.CloseStore(false);
                        else if (g.eco.OpenStore()) g.tutorial?.Event("open");
                        return;
                    }
                    if (carry == null && kind == ActKind.Tap && g.expansion != null)
                    {
                        if (t.sign.kind == "expansion") g.expansion.TryExpansion(t.sign.index);
                        else if (t.sign.room != null) g.expansion.TryUnlockRoom(t.sign.room);
                    }
                    return;
            }
        }

        // ------------------------------------------------------------------ signs
        PromptInfo SignPrompt(Store.WallSign sg)
        {
            if (sg.kind == "open")
                return S.open
                    ? P("🔒 Close the store", "No new customers will come in", "Close")
                    : P("🔓 Open the store", S.phase == "night" ? "Too late today" : $"Open until {S.closeHour}:00", "Open");
            var ex = g.expansion;
            if (ex == null) return null;
            if (sg.kind == "expansion")
            {
                if (sg.index < 0 || sg.index >= Data.layout.expansions.Count) return null;
                var e = Data.layout.expansions[sg.index];
                if (ex.IsBuilding) return P("🚧 Construction in progress", "Ready " + ex.ReadyText(), "Info");
                bool low = S.level < e.level;
                return P($"🏗️ Expand the store ({Util.Money(e.cost, 0)})", low ? $"Requires level {e.level}" : $"{e.plots.Count} new areas (+{Expansion.AreaM2(e)} m²)", "Expand", warn: low);
            }
            var room = Data.layout.Room(sg.room);
            if (room == null || S.rooms.Contains(room.id)) return null;
            string why = ex.RoomBlocker(room);
            return P($"🔓 Unlock {room.name} ({Util.Money(room.cost, 0)})", why ?? room.desc, "Unlock", warn: why != null);
        }

        // ------------------------------------------------------------------ customers
        static string MoodEmoji(float mood) => mood >= 80 ? "😃" : mood >= 60 ? "🙂" : mood >= 40 ? "😐" : mood >= 20 ? "😒" : "😠";

        static string StatusOf(Customer cu)
        {
            switch (cu.state)
            {
                case CState.Approach:
                case CState.Enter: return "Coming in";
                case CState.Basket: return "Taking a basket";
                case CState.Shop:
                case CState.Reach:
                    return cu.list.Count > 0 ? $"Shopping · {cu.basket.Count}/{cu.list.Count} items" : "Looking around";
                case CState.ToCheckout:
                case CState.Queue: return $"Waiting to pay · {cu.basket.Count} items";
                case CState.Counter: return "Paying";
                case CState.WC: return "Looking for the restroom";
                case CState.Leave:
                case CState.Exit: return "Leaving";
                default: return "";
            }
        }

        PromptInfo PersonPrompt(Customer cu)
        {
            switch (cu.state)
            {
                case CState.Steal:
                    return P("Stop the shoplifter!", "They are walking out without paying", "Stop", "stop", warn: true);
                case CState.Complain:
                    return P($"{cu.name} wants to complain", "Talk to them before they leave", "Talk", "talk", warn: true);
                case CState.Caught:
                    return P($"{cu.name} 😳", "Caught shoplifting", "");
            }
            string sub = StatusOf(cu);
            return P($"{cu.name} {MoodEmoji(cu.mood)}", sub, cu.greeted ? "" : "Greet", "greet");
        }

        void ActPerson(Customer cu, string mode)
        {
            var cs = g.customers;
            switch (mode)
            {
                case "stop":
                    if (cu.state == CState.Steal) cs.CatchThief(cu, true);
                    return;
                case "greet":
                    cs.Greet(cu);
                    return;
                case "talk":
                {
                    if (cu.state != CState.Complain) return;
                    var d = new Dialog { title = cu.name.ToUpperInvariant(), subtitle = "Customer complaint", accent = UiKit.Red };
                    d.text = "“" + CustomerSystem.ComplaintText(cu) + "”";
                    d.Button("🎟 Give $5 voucher", UiKit.Green, () =>
                        cs.ResolveComplaint(cu, 30, 0.04f, 5, "The customer is happy with the voucher.", 4));
                    d.Button("🙏 Apologize", UiKit.Blue, () =>
                        cs.ResolveComplaint(cu, 12, 0.01f, 0, "The customer accepted your apology.", 3));
                    d.Button("🙅 Not my problem", UiKit.Red, () =>
                        cs.ResolveComplaint(cu, -10, -0.03f, 0, "The customer left angry.", 0));
                    Dialogs.Show(d);
                    return;
                }
            }
        }

        void ActSlot(SlotRef r, ActKind kind, string mode)
        {
            var st = r.Stock;
            if (st == null) return;
            switch (mode)
            {
                case "place": PlaceOne(r, kind); return;
                case "take": TakeOne(r); return;
                case "remove":
                    if (kind != ActKind.Tap) return;
                    string name = PName(st.pid);
                    int n = g.shelves.RemoveExpired(r);
                    if (n <= 0) return;
                    S.AddStat("wasted", n);
                    GameAudio.Play("trash", r.slot.centerWeb);
                    Toasts.Show($"Removed {n} expired {name}");
                    GainXP(2, r.slot.centerWeb);
                    return;
                case "price":
                    if (kind == ActKind.Tap && st.pid != null) g.app.OpenPrice(st.pid);
                    return;
            }
        }

        void PlaceOne(SlotRef r, ActKind kind)
        {
            if (carry == null || !carry.IsProductBox || carry.s.count <= 0) return;
            var p = carry.def;
            if (!g.shelves.CanPlace(r, p.id, out _))
            {
                if (kind == ActKind.Tap) GameAudio.Play("error");
                return;
            }
            int n = g.shelves.Place(r, p.id, 1, carry.s.exp);
            if (n <= 0) return;
            carry.s.count -= n;
            g.boxes.RefreshContents(carry);
            GameAudio.Play("pop", r.slot.centerWeb, 0.8f);
            Haptics.Play("light");
            GainXP(0.25f);
            g.tutorial?.Event("stock", p.id);
            g.missions?.Bump("restock", n);
            if (carry.s.count <= 0)
            {
                Toasts.Show("Box empty! Throw it in the trash or recycling.", ToastKind.Info, 2);
                g.tutorial?.Event("boxEmpty");
            }
        }

        void TakeOne(SlotRef r)
        {
            var st = r.Stock;
            if (carry == null || !carry.IsProductBox || st == null || st.pid == null || st.count <= 0) return;
            if (carry.s.count > 0 && carry.def.id != st.pid) return;
            if (carry.def.id != st.pid) RetargetCarry(st.pid);
            if (carry.s.count >= carry.def.perBox) return;
            var exps = g.shelves.Take(r, 1);
            if (exps.Count == 0) return;
            // the box keeps the earliest best-before day of what it holds
            carry.s.exp = carry.s.count > 0 && carry.s.exp > 0 && exps[0] > 0 ? Mathf.Min(carry.s.exp, exps[0]) : exps[0];
            carry.s.count += 1;
            g.boxes.RefreshContents(carry);
            GameAudio.Play("pop", r.slot.centerWeb, 0.6f);
        }

        void ActFurn(FurnRT f, ActKind kind)
        {
            var c = carry;
            var s = f.s;
            var center = FurnBounds(f).center;
            if (s.broken && c == null)
            {
                if (kind != ActKind.Hold) return;
                if (!g.eco.Pay(RepairCost(f), "repairs")) return;
                g.power.Repaired(f);
                GameAudio.Play("success", center);
                Toasts.Show($"{f.def.name} repaired!", ToastKind.Good);
                GainXP(10, center);
                return;
            }
            string kc = c != null ? c.Kind : null;
            if (c == null && kind == ActKind.Hold && f.def.coolTarget.HasValue && RawF(s, "dirt") > 0.35f)
            {
                SetRaw(s, "dirt", 0);
                GameAudio.Play("success", center, 0.6f);
                GainXP(2, center);
                return;
            }
            switch (f.def.interact)
            {
                case "mop":
                    if (c == null && kind == ActKind.Tap)
                    {
                        S.stats["hasMop"] = 1;
                        SetTool(S.player.tool == "mop" ? "none" : "mop");
                        GameAudio.Play("pickup", center);
                        if (S.player.tool == "mop") Toasts.Show("Mop ready! Hold E on spills or a dirty floor. The MOP button switches tools.", ToastKind.Info, 3.5f, "🧹");
                    }
                    return;
                case "scrubber":
                    if (c == null && kind == ActKind.Tap && S.HasUpgrade("scrubber") && g.cleaning != null) g.cleaning.RunScrubber();
                    return;
                case "toilet":
                case "sink":
                    if (c == null && kind == ActKind.Hold && g.cleaning != null)
                    {
                        g.cleaning.SetWc(s.room == "custwc" ? "cust" : "staff", 0);
                        GameAudio.Play("flush", center);
                        Toasts.Show("The restroom is sparkling clean!", ToastKind.Good, 2, "✨");
                        GainXP(4, center);
                    }
                    return;
                case "trash":
                {
                    float fill = RawF(s, "fill");
                    if (c != null && kc == "box" && c.s.count <= 0 && kind == ActKind.Tap)
                    {
                        if (fill >= 10)
                        {
                            GameAudio.Play("error");
                            Toasts.Show("The bin is full: empty it first", ToastKind.Bad);
                            return;
                        }
                        SetRaw(s, "fill", fill + 1);
                        DestroyCarry();
                        GameAudio.Play("trash", center);
                        GainXP(1, center);
                        g.tutorial?.Event("trash");
                        g.missions?.Bump("trash");
                    }
                    else if (c != null && kc == "litter" && kind == ActKind.Tap)
                    {
                        SetRaw(s, "fill", Mathf.Min(10, fill + 0.25f));
                        DestroyCarry();
                        GameAudio.Play("trash", center);
                        GainXP(1, center);
                    }
                    else if (c != null && kc == "box" && c.s.count > 0 && kind == ActKind.Hold)
                    {
                        string name = c.def != null ? c.def.name : "the box";
                        S.AddStat("wasted", c.s.count);
                        SetRaw(s, "fill", Mathf.Min(10, fill + 1));
                        DestroyCarry();
                        GameAudio.Play("trash", center);
                        Toasts.Show($"Threw away {name}", ToastKind.Bad);
                    }
                    else if (c == null && fill > 0 && kind == ActKind.Tap)
                    {
                        SetRaw(s, "fill", 0);
                        SpawnCarry("trash");
                        GameAudio.Play("trash", center);
                        Toasts.Show("Take the trash bag to a dumpster (outside)");
                    }
                    return;
                }
                case "recycle":
                case "baler":
                    if (c != null && kc == "box" && c.s.count <= 0 && kind == ActKind.Tap)
                    {
                        float v = Data.Cfg("recyclingPerBox", 0.1f) * (f.def.interact == "baler" ? 3 : 1);
                        DestroyCarry();
                        GameAudio.Play("trash", center);
                        g.eco.Earn(v, "recycling", center);
                        GainXP(1.5f, center);
                        g.tutorial?.Event("trash");
                        g.missions?.Bump("trash");
                    }
                    return;
                case "dumpster":
                    if (c != null && kind == ActKind.Tap && (kc == "trash" || kc == "litter" || (kc == "box" && c.s.count <= 0)))
                    {
                        if (kc == "box") g.missions?.Bump("trash");
                        DestroyCarry();
                        GameAudio.Play("drop", center);
                        GainXP(2, center);
                        g.tutorial?.Event("trash");
                    }
                    return;
                case "checkout":
                    if (c == null && kind == ActKind.Tap && g.checkout != null) g.checkout.Enter(f);
                    return;
                case "selfcheckout":
                    if (c == null && kind == ActKind.Tap && g.checkout != null && g.checkout.SelfNeedsHelp(f)) g.checkout.HelpSelf(f);
                    return;
                case "safe":
                    if (c == null && kind == ActKind.Tap && g.checkout != null) g.checkout.CountCash();
                    return;
                case "computer":
                    if (c == null && kind == ActKind.Tap) g.app.Open();
                    return;
                case "oven":
                    if (c == null && kind == ActKind.Tap && g.bakery != null && !Bakery.Baking(s)) g.bakery.StartBake(f);
                    return;
                case "breaker":
                    if (c == null && kind == ActKind.Hold && g.power.Outage)
                    {
                        g.power.ResetBreaker();
                        GameAudio.Play("unlock", center);
                        GainXP(8, center);
                    }
                    return;
                case "coffee":
                    if (c == null && kind == ActKind.Tap && g.eco.Pay(1, "coffee"))
                    {
                        S.energy = Mathf.Min(100, S.energy + 30);
                        GameAudio.Play("coffee", center);
                        Floaties.Add(center, "+30 energy", Gold);
                    }
                    return;
                case "vending":
                    if (c == null && kind == ActKind.Tap && g.eco.Pay(2, "coffee"))
                    {
                        S.energy = Mathf.Min(100, S.energy + 15);
                        GameAudio.Play("drop", center, 0.5f);
                        Floaties.Add(center, "+15 energy", Gold);
                    }
                    return;
            }
        }

        /// <summary>Continuous effects while the action button is held.</summary>
        void WhileHold(Target t, float dt)
        {
            if (t.t == TK.Floor && carry == null && S.player.tool == "mop" && g.cleaning != null)
            {
                mopping = true;
                if (g.cleaning.SpillAt(t.point.x, t.point.z) == null)
                {
                    float cleaned = g.cleaning.MopAt(t.point.x, t.point.z, dt);
                    if (cleaned > 0) GainXP(cleaned * 6);
                }
                S.energy = Mathf.Max(0, S.energy - dt * 0.1f);
                if (Random.value < dt * 1.2f) GameAudio.Play("mop", t.point, 0.45f);
            }
            // repairing, wiping fridge glass, cleaning the restroom
            if (t.t == TK.Furn && carry == null && Random.value < dt * 1.5f)
            {
                var fs = t.f.s;
                bool scrub = (t.f.def.interact == "toilet" || t.f.def.interact == "sink") && g.cleaning != null;
                if (fs.broken || (t.f.def.coolTarget.HasValue && RawF(fs, "dirt") > 0.35f) || scrub)
                    GameAudio.Play(fs.broken ? "repair" : "spray", FurnBounds(t.f).center, 0.5f);
            }
            if (t.t == TK.Furn && t.f.def.interact == "sofa" && carry == null)
            {
                S.energy = Mathf.Min(100, S.energy + dt * 4);
                if (Random.value < dt) Floaties.Add(FurnBounds(t.f).center, "+energy", Gold);
            }
        }

        public void GainXP(float n, Vector3? at = null)
        {
            xpAcc += n;
            if (xpAcc < 1) return;
            int whole = Mathf.FloorToInt(xpAcc);
            xpAcc -= whole;
            g.eco.AddXP(whole, at);
        }

        // ------------------------------------------------------------------ carrying
        public void PickUp(BoxRT b, bool silent = false)
        {
            if (carry != null || b == null) return;
            if (S.player.tool == "mop") SetTool("none");
            FreeRackSpot(b);
            carry = b;
            g.boxes.Hold(b, g.player.holder);
            S.player.carry = b.s.uid;
            if (silent) return;
            GameAudio.Play("pickup");
            Haptics.Play("light");
            if (b.def != null) g.tutorial?.Event("pickup", b.def.id);
        }

        void FreeRackSpot(BoxRT b)
        {
            if (!b.s.OnRack) return;
            if (g.furniture.items.TryGetValue(b.s.rackF, out var f) && f.s.rack != null && b.s.rackSpot < f.s.rack.Count && f.s.rack[b.s.rackSpot] == b.s.uid)
                f.s.rack[b.s.rackSpot] = 0;
            b.s.rackF = 0;
            b.s.rackSpot = 0;
        }

        /// <summary>Puts the carried box down in front of the player (or where they look on the floor).</summary>
        public void DropCarry()
        {
            if (carry == null) return;
            var fwd = g.player.WebForward;
            var pp = g.player.WebPos;
            var pos = pp + fwd * 0.85f;
            if (target != null && target.t == TK.Floor && new Vector2(target.point.x - pp.x, target.point.z - pp.z).magnitude < 2.6f) pos = target.point;
            pos.y = pp.y + 0.9f;
            pos = ClearSpot(pp, pos, carry);
            var b = carry;
            carry = null;
            S.player.carry = 0;
            g.boxes.Release(b, pos, new Vector3(fwd.x * 0.4f, 0, fwd.z * 0.4f), g.player.yaw);
            GameAudio.Play("drop", pos, 0.6f);
        }

        /// <summary>A drop position that is not inside a wall, a shelf or another box: moves back towards the player.</summary>
        Vector3 ClearSpot(Vector3 from, Vector3 to, BoxRT b)
        {
            var half = b.size * 0.5f + new Vector3(0.01f, 0.01f, 0.01f);
            var rot = WS.Yaw(g.player.yaw);
            var flat = new Vector3(to.x - from.x, 0, to.z - from.z);
            float len = flat.magnitude;
            var dir = len > 1e-3f ? flat / len : g.player.WebForward;
            int mask = ~(1 << BoxSystem.HELD_LAYER);
            for (float d = len; d >= 0.45f; d -= 0.15f)
            {
                var p = new Vector3(from.x + dir.x * d, to.y, from.z + dir.z * d);
                if (!Physics.CheckBox(WS.U(p) + Vector3.up * half.y, half, rot, mask, QueryTriggerInteraction.Ignore)) return p;
            }
            return new Vector3(from.x + dir.x * 0.45f, to.y + 0.3f, from.z + dir.z * 0.45f);
        }

        void StoreOnRack(FurnRT f, int spot)
        {
            var b = carry;
            if (b == null) return;
            if (f.s.rack == null) f.s.rack = new List<int>(new int[f.def.rackSpots.Length]);
            if (spot >= f.s.rack.Count || f.s.rack[spot] != 0) return;
            carry = null;
            S.player.carry = 0;
            f.s.rack[spot] = b.s.uid;
            b.s.rackF = f.s.uid;
            b.s.rackSpot = spot;
            g.boxes.PlaceAt(b, f.world.MultiplyPoint3x4(f.def.rackSpots[spot]), f.s.ry, true);
            GameAudio.Play("thud", f.world.MultiplyPoint3x4(f.def.rackSpots[spot]), 0.6f);
            GainXP(1);
            g.missions?.Bump("rack");
        }

        /// <summary>Removes the carried box from the game (thrown away, recycled, assembled).</summary>
        public void DestroyCarry()
        {
            if (carry == null) return;
            var b = carry;
            carry = null;
            S.player.carry = 0;
            g.RemoveBox(b.s.uid);
        }

        void SpawnCarry(string kind)
        {
            var p = g.player.WebPos;
            var s = new BoxState { uid = Uid.Next(), pid = "apple", count = 0, exp = 0, x = p.x, y = 0, z = p.z, kind = kind };
            PickUp(g.AddBox(s), true);
        }

        /// <summary>Swaps the product of the (empty) carried box.</summary>
        void RetargetCarry(string pid)
        {
            if (carry == null) return;
            carry = g.boxes.Retarget(carry, pid);
        }

        /// <summary>After loading: the saved carried box goes back into the player's hands.</summary>
        public void RestoreCarry()
        {
            carry = null;
            int uid = S.player.carry;
            if (uid != 0 && g.boxes.items.TryGetValue(uid, out var b)) PickUp(b, true);
            else S.player.carry = 0;
        }

        /// <summary>Copies where the carried box is into its state before saving (it is saved at the player's feet).</summary>
        public void SyncCarry()
        {
            if (carry == null) return;
            var p = g.player.WebPos;
            carry.s.x = p.x;
            carry.s.y = 0;
            carry.s.z = p.z;
            carry.s.ry = g.player.yaw;
        }

        // ------------------------------------------------------------------ employees
        PromptInfo StaffPrompt(Employee e)
        {
            string stars = new string('★', Mathf.Clamp(e.skill, 1, 5));
            string sub = $"{e.StatusText} · energy {Mathf.RoundToInt(e.energy)}% · {stars}";
            string title = $"{e.Icon} {e.name} · {e.RoleName}";
            if (e.status == "working" && e.energy < 70 && e.carrying == null && e.task == null)
                return P(title, sub + " · send them on a break?", "Break", "break");
            return P(title, sub, "");
        }

        void ActStaff(Employee e, string mode)
        {
            if (mode == "break" && g.staff != null) g.staff.SendOnBreak(e);
        }

        // ------------------------------------------------------------------ the mop
        PromptInfo FloorPrompt(Vector3 pt)
        {
            if (g.cleaning == null) return null;
            var sp = g.cleaning.SpillAt(pt.x, pt.z);
            if (sp != null)
            {
                if (S.player.tool != "mop")
                    return P(sp.kind == "leak" ? "Water leak puddle" : "Spill on the floor!", "Get the mop from the mop bucket (🧹)", "", warn: true);
                return P("Mop the spill", "Hold to clean", "Mop", "mopspill", hold: true, holdTime: 1.6f + sp.size);
            }
            if (S.player.tool == "mop")
            {
                float dirt = g.cleaning.DirtAt(pt.x, pt.z);
                if (dirt > 0.08f) return P("Mop the dirty floor", $"Dirt {Mathf.RoundToInt(dirt * 100)}% · hold to clean", "Mop", "mopfloor", hold: true, holdTime: 999);
            }
            return null;
        }

        public void SetTool(string tool)
        {
            S.player.tool = tool == "mop" ? "mop" : "none";
        }

        /// <summary>The mop in the player's hands (drawn by the overlay camera like a carried box), swept while mopping.</summary>
        void UpdateMopView(float dt)
        {
            bool show = S.player.tool == "mop" && carry == null && !(g.checkout != null && g.checkout.PlayerAtRegister) && !(g.build != null && g.build.Active)
                && !(g.forklift != null && g.forklift.driving) && !(g.pallets != null && g.pallets.Pushing);
            if (!show)
            {
                if (mopView != null && mopView.gameObject.activeSelf) mopView.gameObject.SetActive(false);
                return;
            }
            if (mopView == null)
            {
                var go = new GameObject("mop_view");
                go.transform.SetParent(g.player.cam.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = CarriedProp.MopMesh();
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = Mats.Lit("carried_prop", Color.white, null, null, 0.35f);
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                go.layer = BoxSystem.HELD_LAYER;
                mopView = go.transform;
            }
            if (!mopView.gameObject.activeSelf) mopView.gameObject.SetActive(true);
            mopT = mopping ? mopT + dt : 0;
            float sway = mopping ? Mathf.Sin(mopT * 5.5f) * 0.28f : 0;
            // the head on the floor ahead, the handle up to the hands at the lower right of the view
            var head = new Vector3(0.12f + sway, -1.42f, 1.25f);
            var grip = new Vector3(0.3f, -0.42f, 0.45f);
            var dir = (grip - head).normalized;
            mopView.localPosition = head;
            mopView.localRotation = Quaternion.LookRotation(Vector3.Cross(Vector3.right, dir), dir);
        }

        // ------------------------------------------------------------------ furniture placement (BuildMode)
        string AllowedArea(FurnDef def, Vector4 fp)
        {
            float cx = (fp.x + fp.z) / 2, cz = (fp.y + fp.w) / 2;
            var pts = new[] { new Vector2(fp.x + 0.05f, fp.y + 0.05f), new Vector2(fp.z - 0.05f, fp.y + 0.05f), new Vector2(fp.x + 0.05f, fp.w - 0.05f), new Vector2(fp.z - 0.05f, fp.w - 0.05f), new Vector2(cx, cz) };
            foreach (var pt in pts)
            {
                string a = g.store.AreaAt(pt.x, pt.y);
                if (def.placement == "sales" && a != "sales") return "Must be on the sales floor";
                if (def.placement == "storage" && a != "storage" && a != "storage2") return "Must be in the warehouse";
                if (def.placement == "any" && (a == "outside" || (a != "sales" && !g.store.HasRoom(a)))) return "Must be indoors";
            }
            return null;
        }

        /// <summary>Why a piece of furniture cannot stand at pos / ry (null = it fits). self = the piece being moved.</summary>
        public string PlaceCheck(FurnDef def, Vector3 pos, float ry, FurnRT self)
        {
            var fp = FurnitureSystem.Footprint(def, pos.x, pos.z, ry);
            string area = AllowedArea(def, fp);
            if (area != null) return area;
            string blocked = Blocked(fp, def.sizeH, self);
            if (blocked != null) return blocked;
            // a checkout needs standing room behind the register for the cashier
            if (def.id == "checkout")
            {
                var back = CashierArea(pos.x, pos.z, ry);
                bool Sales(float x, float z) => g.store.AreaAt(x, z) == "sales";
                bool inside = Sales(back.x, back.y) && Sales(back.z, back.y) && Sales(back.x, back.w) && Sales(back.z, back.w);
                if (!inside || Blocked(back, 1.2f, self) != null) return "Leave room behind the register for the cashier";
            }
            // doorways stay free
            foreach (var d in Data.layout.doors)
            {
                float hw = d.w / 2 + 0.3f;
                bool ax = d.axis == "x";
                float dx0 = ax ? d.x - hw : d.x - 1.6f, dx1 = ax ? d.x + hw : d.x + 1.6f;
                float dz0 = ax ? d.z - 1.6f : d.z - hw, dz1 = ax ? d.z + 1.6f : d.z + hw;
                if (fp.z > dx0 && fp.x < dx1 && fp.w > dz0 && fp.y < dz1) return "Keep the doorway free";
            }
            var p = g.player.WebPos;
            if (p.x > fp.x - 0.3f && p.x < fp.z + 0.3f && p.z > fp.y - 0.3f && p.z < fp.w + 0.3f) return "Step back a little";
            foreach (var b in g.boxes.items.Values)
            {
                if (b.held || b == carry) continue;
                var bp = b.WebPos;
                if (bp.x > fp.x && bp.x < fp.z && bp.z > fp.y && bp.z < fp.w && bp.y < 0.5f) return "Move the boxes out of the way";
            }
            if (g.forklift != null && g.forklift.Parked)
            {
                var fb = g.forklift.WebBounds;
                if (fp.z > fb.min.x && fp.x < fb.max.x && fp.w > fb.min.z && fp.y < fb.max.z) return "Move the forklift out of the way";
            }
            return null;
        }

        /// <summary>Other furniture or a wall inside the footprint (web x0, z0, x1, z1)?</summary>
        string Blocked(Vector4 fp, float height, FurnRT self)
        {
            foreach (var f in g.furniture.items.Values)
            {
                if (f.hidden || f == self) continue;
                var o = FurnitureSystem.Footprint(f.def, f.s.x, f.s.z, f.s.ry);
                if (fp.z - 0.02f > o.x && fp.x + 0.02f < o.z && fp.w - 0.02f > o.y && fp.y + 0.02f < o.w) return "Blocked by the " + f.def.name.ToLowerInvariant();
            }
            // walls and pillars
            float h = Mathf.Max(0.1f, height);
            var center = WS.U((fp.x + fp.z) / 2, Data.layout.FLOOR_Y + 0.1f + h / 2, (fp.y + fp.w) / 2);
            var half = new Vector3((fp.z - fp.x) / 2 - 0.02f, h / 2, (fp.w - fp.y) / 2 - 0.02f);
            int n = Physics.OverlapBoxNonAlloc(center, half, overlaps, Quaternion.identity, ~(1 << BoxSystem.HELD_LAYER), QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) if (g.store.IsWall(overlaps[i])) return "Blocked by a wall";
            return null;
        }

        /// <summary>Where the cashier stands behind a checkout (local x 0.35..1.35, z -1.25..-0.47) as a world box.</summary>
        static Vector4 CashierArea(float x, float z, float ry)
        {
            float c = Mathf.Cos(ry), sn = Mathf.Sin(ry);
            float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
            foreach (var l in new[] { new Vector2(0.35f, -1.25f), new Vector2(1.35f, -1.25f), new Vector2(0.35f, -0.47f), new Vector2(1.35f, -0.47f) })
            {
                float wx = x + l.x * c + l.y * sn, wz = z - l.x * sn + l.y * c;
                x0 = Mathf.Min(x0, wx); z0 = Mathf.Min(z0, wz); x1 = Mathf.Max(x1, wx); z1 = Mathf.Max(z1, wz);
            }
            return new Vector4(x0, z0, x1, z1);
        }
    }
}
