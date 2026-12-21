// The guided first day with the regional manager Mike: twelve steps, each with an arrow over the next thing to
// go to, then contextual tips about what needs attention (a port of game/Tutorial.ts). The HUD draws the task
// card from `icon`, `text` and `progress`; the arrow is the "tut" marker.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Supermarket
{
    public class Tutorial
    {
        sealed class Step
        {
            public string icon, touch, desk;
            public Func<Vector3?> target;
            public Func<bool> done;
        }

        readonly GameRoot g;
        readonly List<Step> steps = new List<Step>();
        readonly HashSet<string> flags = new HashSet<string>();
        GameState flagsFor;
        float lookAcc, lastYaw, tipT = 8, finaleT = -1;
        string tipMode = "";
        bool yawInit;
        int shownStep = -1;

        /// <summary>What the task card shows (icon null = no card).</summary>
        public string icon, text, progress;

        GameState S => g.state;
        BoxRT Carry => g.interact != null ? g.interact.carry : null;
        bool CarryEmpty => Carry == null || Carry.s.count <= 0;

        public bool Active => S != null && !S.tutorialDone;

        public Tutorial(GameRoot g)
        {
            this.g = g;
            Func<Vector3?> Furn(string id) => () =>
            {
                foreach (var f in g.furniture.items.Values)
                {
                    if (f.hidden || f.def.id != id) continue;
                    var c = Interaction.FurnBounds(f).center;
                    c.y = f.def.sizeH + 0.35f;
                    return c;
                }
                return null;
            };
            Func<Vector3?> BoxOf(string pid) => () =>
            {
                foreach (var b in g.boxes.items.Values)
                {
                    if (b.held || !b.IsProductBox || b.def.id != pid) continue;
                    var p = b.WebPos;
                    p.y += b.size.y + 0.4f;
                    return p;
                }
                return null;
            };
            var ds = Data.layout.deliverySpot;
            Add("👀", "Welcome to your new shop! Drag on the right side of the screen to look around.",
                "Welcome to your new shop! Click the game, then move the mouse to look around.",
                null, () => lookAcc > 0.9f);
            Add("🚶", "Drag on the left side of the screen to walk. Go to the DELIVERY SPOT outside (follow the arrow).",
                "Walk with W A S D to the DELIVERY SPOT outside (follow the arrow). Shift runs.",
                () => new Vector3(ds.x, 1.2f, ds.y),
                () => (g.player.WebXZ - ds).magnitude < 3.2f);
            Add("🍎", "See those apples? Look at the crate and tap PICK UP!",
                "See those apples? Look at the crate and press E to pick it up!",
                BoxOf("apple"), () => (Carry != null && Carry.IsProductBox && Carry.def.id == "apple") || flags.Contains("stock:apple"));
            Add("🧺", "Carry the apples inside and put them on the Produce Rack: tap PLACE (hold it to fill fast).",
                "Carry the apples inside and put them on the Produce Rack: press E (hold it to fill fast).",
                Furn("fruit_rack"), () => flags.Contains("stock:apple") && CarryEmpty);
            Add("🗑️", "That empty crate is just clutter. Toss it in the trash bin!",
                "That empty crate is just clutter. Toss it in the trash bin!",
                Furn("trash_bin"), () => flags.Contains("trash"));
            Add("🥣", "Now get the box of Fruity Bites cereal from the delivery spot and fill a shelf.",
                "Now get the box of Fruity Bites cereal from the delivery spot and fill a shelf.",
                BoxOf("cereal"), () => flags.Contains("stock:cereal") && CarryEmpty);
            Add("🏷️", "Look at a price tag on the shelf and tap PRICE to check or change the price.",
                "Look at a price tag on the shelf and press E to check or change the price.",
                Furn("shelf_small"), () => flags.Contains("price"));
            Add("🖥️", "Order more stock: use the computer next to the entrance (or the APP button).",
                "Order more stock: use the computer next to the entrance (or press Tab).",
                Furn("kiosk"), () => flags.Contains("order"));
            Add("🔓", "Time to open! Tap the CLOSED sign at the entrance (or CLOSED at the top left) to open your store.",
                "Time to open! Use the CLOSED sign at the entrance (or click CLOSED at the top left) to open your store.",
                () => g.store.openSignWeb.sqrMagnitude > 0 ? g.store.openSignWeb + new Vector3(0, 0.55f, 0) : (Vector3?)null,
                () => S.open);
            Add("🧾", "Customers are coming! Go to the checkout counter and tap CHECKOUT to work the register.",
                "Customers are coming! Go to the checkout counter and press E to work the register.",
                Furn("checkout"), () => flags.Contains("checkout"));
            Add("💳", "Tap each item on the belt to scan it. Card: type the total and tap OK. Cash: tap the money to give the change. Exact change earns tips!",
                "Click each item on the belt to scan it. Card: type the total and press OK. Cash: click the money to give the change. Exact change earns tips!",
                null, () => flags.Contains("sale"));
            Add("🎉", "Great job! Keep the shelves full, prices fair and the store clean. Grow from a corner shop to a hypermarket!",
                "Great job! Keep the shelves full, prices fair and the store clean. Grow from a corner shop to a hypermarket!",
                null, () => flags.Contains("finale"));
        }

        void Add(string ic, string touch, string desk, Func<Vector3?> target, Func<bool> done) =>
            steps.Add(new Step { icon = ic, touch = touch, desk = desk, target = target, done = done });

        /// <summary>Something the tutorial waits for happened ("stock" with the product id, "trash", "price"...).</summary>
        public void Event(string name, string data = null)
        {
            Reset();
            flags.Add(name);
            if (data != null) flags.Add(name + ":" + data);
        }

        public void Skip()
        {
            if (S == null) return;
            S.tutorialDone = true;
            S.tutorial = steps.Count;
            icon = text = progress = null;
            Markers.Remove("tut");
            shownStep = -1;
            tipT = 3;
        }

        /// <summary>Forgets the flags when another game was loaded.</summary>
        void Reset()
        {
            if (flagsFor == S) return;
            flagsFor = S;
            flags.Clear();
            finaleT = -1;
            yawInit = false;
            lookAcc = 0;
            tipT = 8;
            icon = text = progress = null;
            Markers.Remove("tut");
            shownStep = -1;
        }

        public void Tick(float dt)
        {
            if (S == null) return;
            Reset();
            if (S.tutorialDone)
            {
                progress = null;
                Tips(dt);
                return;
            }
            // look tracking for the first step
            float yaw = g.player.yaw;
            if (!yawInit)
            {
                lastYaw = yaw;
                yawInit = true;
            }
            float dy = Mathf.Abs(yaw - lastYaw);
            lastYaw = yaw;
            if (dy < 1) lookAcc += dy;
            if (finaleT > 0)
            {
                finaleT -= dt;
                if (finaleT <= 0) Event("finale");
            }
            if (S.tutorial < 0) S.tutorial = 0;
            if (S.tutorial >= steps.Count)
            {
                Skip();
                return;
            }
            var st = steps[S.tutorial];
            icon = st.icon;
            text = g.input.touchMode ? st.touch : st.desk;
            progress = $"Step {S.tutorial + 1}/{steps.Count}";
            if (shownStep != S.tutorial)
            {
                shownStep = S.tutorial;
                if (st.target != null) Markers.Add("tut", st.target, "⬇", float.PositiveInfinity, true);
                else Markers.Remove("tut");
            }
            if (!st.done()) return;
            S.tutorial++;
            GameAudio.Play("success");
            Markers.Remove("tut");
            shownStep = -1;
            if (S.tutorial == steps.Count - 1) finaleT = 9;
            if (S.tutorial >= steps.Count)
            {
                S.tutorialDone = true;
                icon = text = progress = null;
                g.eco.AddXP(10);
            }
        }

        /// <summary>After the tutorial: a hint about what needs attention, refreshed every few seconds.</summary>
        void Tips(float dt)
        {
            // entering or leaving build mode, or picking up a flat-pack, shows the matching tip right away
            string mode = g.build != null && g.build.Placing ? "place" : g.build != null && g.build.Selecting ? "select"
                : g.interact != null && g.interact.carry != null && g.interact.carry.Kind == "furniture" ? "pack" : "";
            if (mode != tipMode)
            {
                tipMode = mode;
                tipT = 0;
            }
            tipT -= dt;
            if (tipT > 0) return;
            tipT = 3;
            string ic = null, tx = null;
            int waiting = g.checkout != null ? g.checkout.WaitingCustomers() : 0;
            bool atRegister = g.checkout != null && g.checkout.PlayerAtRegister;
            bool touch = g.input != null && g.input.touchMode;
            var carry = g.interact != null ? g.interact.carry : null;
            if (g.build != null && g.build.Placing)
            {
                ic = "🏗";
                tx = touch ? "Look at the floor to choose the spot, turn it with ROTATE, then tap PLACE."
                    : "Look at the floor to choose the spot, turn it with R, then press E to place it.";
            }
            else if (g.build != null && g.build.Selecting)
            {
                ic = "🏗";
                tx = "Build mode: look at a piece of furniture to move it. You can also turn it, or sell it for half its price.";
            }
            else if (carry != null && carry.Kind == "furniture")
            {
                ic = "🔨";
                tx = touch ? "Look at the floor where it should stand and tap BUILD." : "Look at the floor where it should stand and press E to build it.";
            }
            else if (waiting > 0 && !atRegister)
            {
                ic = "🧾";
                tx = $"{waiting} customer{(waiting > 1 ? "s are" : " is")} waiting at the checkout!";
            }
            else if (S.energy < 20)
            {
                ic = "😴";
                tx = "You are exhausted! Drink a coffee in the break room or end the day.";
            }
            else if (g.power != null && g.power.Outage)
            {
                ic = "⚡";
                if (S.HasUpgrade("generator")) tx = "Power outage: the backup generator is running.";
                else if (g.power.Tripped) tx = S.rooms.Contains("electrical") ? "Power is out! Reset the breaker in the Electrical room." : "Power is out! An electrician is on the way.";
                else tx = "Power outage! Coolers are warming up.";
            }
            else if (AnyFurn(f => f.s.broken))
            {
                ic = "🔧";
                tx = "Something is broken! Look at it and hold REPAIR to fix it.";
            }
            else if (g.cleaning != null && g.cleaning.spills.Count > 0)
            {
                ic = "💧";
                tx = "There is a spill on the floor. Take the mop from the bucket and clean it.";
            }
            else if (AnyFurn(f => f.def.interact == "trash" && Interaction.RawF(f.s, "fill") >= 10))
            {
                ic = "🗑️";
                tx = "A trash bin is full. Empty it and take the bag to the dumpster.";
            }
            else if (g.expansion != null && g.expansion.IsBuilding)
            {
                ic = "🏗️";
                tx = "Construction in progress: ready " + g.expansion.ReadyText() + ".";
            }
            else if (S.phase == "prep")
            {
                ic = "🔓";
                tx = "The store is closed. Stock up, then open it with the sign at the entrance.";
            }
            else if (S.phase == "night" || S.phase == "closing")
            {
                ic = "🌙";
                tx = "Closed for today. Restock and clean, then tap END DAY.";
            }
            else
            {
                int empty = 0;
                foreach (var r in g.shelves.All)
                {
                    var st = r.Stock;
                    if (st != null && st.pid != null && st.count == 0) empty++;
                }
                if (empty > 0)
                {
                    ic = "📦";
                    tx = $"{empty} shelf spot{(empty > 1 ? "s are" : " is")} empty. Restock or order more!";
                }
            }
            icon = ic;
            text = tx;
        }

        bool AnyFurn(Func<FurnRT, bool> test)
        {
            foreach (var f in g.furniture.items.Values) if (!f.hidden && test(f)) return true;
            return false;
        }
    }
}
