// Build mode (port of game/Build.ts): assembling flat-pack furniture, and moving, turning or selling the
// furniture that is already in the store. A see-through copy of the piece follows the crosshair on the floor:
// green where it fits, red where it does not (the reason is shown under the crosshair).
using UnityEngine;

namespace Supermarket
{
    public class BuildMode
    {
        const float SNAP = 0.25f, MIN_DIST = 1.2f, MAX_DIST = 5.5f, SELECT_REACH = 5f;
        static readonly Color OkColor = new Color(0.25f, 1f, 0.44f, 0.45f);
        static readonly Color BadColor = new Color(1f, 0.25f, 0.25f, 0.45f);
        static readonly Color PickColor = new Color(0.35f, 0.8f, 1f, 0.28f);

        readonly GameRoot g;
        /// <summary>Looking for a piece of furniture to move (the build button or B).</summary>
        public bool Selecting { get; private set; }
        /// <summary>A piece is being placed: its preview follows the crosshair.</summary>
        public bool Placing => def != null;
        public bool Active => Selecting || Placing;

        FurnDef def;
        FurnRT moving; // the piece being moved (null while assembling a flat-pack)
        BoxRT pack;    // the flat-pack being assembled (in the player's hands, hidden meanwhile)
        Vector3 pos;   // web space, on the grid
        float ry;
        string reason;
        GameObject ghost, highlight;
        FurnRT hover;
        Material ghostMat, pickMat;
        bool? shownOk;
        readonly RaycastHit[] hits = new RaycastHit[16];

        readonly HudAction placeBtn = new HudAction { id = "act", key = "E", label = "PLACE", icon = "✅" };
        readonly HudAction cancelBtn = new HudAction { id = "drop", key = "Q", label = "CANCEL", icon = "❌" };
        readonly HudAction rotateBtn = new HudAction { id = "alt", key = "R", label = "ROTATE", icon = "🔄" };
        readonly HudAction sellBtn = new HudAction { id = "sell", key = "X", icon = "💵" };
        readonly HudAction moveBtn = new HudAction { id = "act", key = "E", label = "MOVE", icon = "✋" };
        readonly HudAction exitBtn = new HudAction { id = "drop", key = "Q", label = "EXIT", icon = "🚪" };

        public BuildMode(GameRoot root)
        {
            g = root;
            cancelBtn.color = UiKit.Red;
            exitBtn.color = UiKit.Red;
            rotateBtn.color = UiKit.Blue;
            sellBtn.color = UiKit.Orange;
            moveBtn.color = UiKit.Green;
        }

        public static double SellValue(FurnDef d) => Mathf.Round(d.price * 0.5f);

        static float Snap90(float a) => Mathf.Repeat(Mathf.Round(a / (Mathf.PI / 2)) * (Mathf.PI / 2), Mathf.PI * 2);

        static Vector3 SnapPos(Vector3 p) => new Vector3(Mathf.Round(p.x / SNAP) * SNAP, 0, Mathf.Round(p.z / SNAP) * SNAP);

        // ------------------------------------------------------------------ entering and leaving
        /// <summary>The build button / B: starts looking for furniture to move (or assembles the flat-pack in the
        /// hands), or leaves build mode.</summary>
        public void Toggle()
        {
            if ((g.forklift != null && g.forklift.driving) || (g.pallets != null && g.pallets.Pushing)) return;
            if (Placing)
            {
                Cancel();
                return;
            }
            if (Selecting)
            {
                StopSelecting();
                GameAudio.Play("click");
                return;
            }
            if (g.checkout != null && g.checkout.PlayerAtRegister) return;
            var carry = g.interact.carry;
            if (carry != null)
            {
                if (carry.Kind == "furniture") StartAssemble(carry, g.player.WebPos + g.player.WebForward * 2.2f);
                else
                {
                    GameAudio.Play("error");
                    Toasts.Show("Put down what you are carrying first", ToastKind.Bad);
                }
                return;
            }
            if (g.tutorial != null && g.tutorial.Active)
            {
                Toasts.Show("You can move furniture once the tutorial is done", ToastKind.Info, 2.5f, "🏗");
                return;
            }
            Selecting = true;
            GameAudio.Play("click");
            Toasts.Show("Build mode: look at furniture to move, turn or sell it", ToastKind.Info, 2.5f, "🏗");
        }

        /// <summary>Assembling the flat-pack in the hands: the preview starts where the player looks.</summary>
        public void StartAssemble(BoxRT box, Vector3 point)
        {
            if (box == null || !Data.furnMap.TryGetValue(box.s.furn ?? "", out var d)) return;
            StopSelecting();
            pack = box;
            moving = null;
            // the front of furniture is its local +z: the player's yaw turns it towards the player
            ry = Snap90(g.player.yaw);
            if (box.go != null) box.go.SetActive(false); // out of the way of the preview
            Begin(d, point);
        }

        void StartMove(FurnRT f)
        {
            string why = MoveBlocker(f);
            if (why != null)
            {
                GameAudio.Play("error");
                Toasts.Show(why, ToastKind.Bad);
                return;
            }
            StopSelecting();
            moving = f;
            pack = null;
            ry = Snap90(f.s.ry);
            g.furniture.SetHidden(f, true);
            // nobody keeps walking to (or working at) a piece that is no longer there
            if (g.customers != null) g.customers.FurnitureMoved(f);
            if (g.staff != null) g.staff.ReleaseFurniture(f);
            if (g.people != null) g.people.FurnitureChanged();
            GameAudio.Play("pickup", new Vector3(f.s.x, 0.5f, f.s.z), 0.7f);
            Begin(f.def, new Vector3(f.s.x, 0, f.s.z));
        }

        /// <summary>Why a piece cannot be picked up right now (null = it can).</summary>
        string MoveBlocker(FurnRT f)
        {
            var c = g.checkout != null ? g.checkout.CounterOf(f) : null;
            if (c != null && (c.queue.Count > 0 || c.serving != null || c.items.Count > 0))
                return "Customers are using this checkout: wait until they are done";
            if (f.s.rack != null)
                foreach (int uid in f.s.rack)
                    if (uid != 0) return "Take the boxes off the rack first";
            return null;
        }

        void Begin(FurnDef d, Vector3 point)
        {
            def = d;
            pos = SnapPos(point);
            if (ghostMat == null) ghostMat = Mats.Ghost("build_ghost", OkColor);
            ghost = g.furniture.BuildGhost(d, ghostMat);
            shownOk = null;
            reason = g.interact.PlaceCheck(def, pos, ry, moving);
            UpdateGhost();
        }

        void StopSelecting()
        {
            Selecting = false;
            SetHover(null);
        }

        /// <summary>Puts a piece being moved back where it was (a flat-pack stays in the hands) and leaves build
        /// mode. quiet: no sound (the day ends, another game is loaded).</summary>
        public void Cancel(bool quiet = false)
        {
            if (moving != null && moving.root != null)
            {
                Show(moving);
                if (g.people != null) g.people.FurnitureChanged();
            }
            if (pack != null && pack.go != null) pack.go.SetActive(true);
            if (!quiet && Active) GameAudio.Play("click");
            End();
            StopSelecting();
        }

        void End()
        {
            if (ghost != null) Object.Destroy(ghost);
            ghost = null;
            def = null;
            moving = null;
            pack = null;
            reason = null;
        }

        /// <summary>Shows a moved piece again at its (new) place with its products and price tags.</summary>
        void Show(FurnRT f)
        {
            g.furniture.SetHidden(f, false);
            g.furniture.Place(f);
            foreach (var sl in f.slots)
            {
                var r = g.shelves.Find(f, sl);
                if (r != null) g.shelves.Sync(r);
            }
        }

        // ------------------------------------------------------------------ frame
        /// <summary>Runs instead of the normal interactions while build mode is on (prompt, buttons, preview).</summary>
        public void Tick(float dt)
        {
            if (Placing) TickPlace();
            else if (Selecting) TickSelect();
        }

        void TickSelect()
        {
            var hud = g.hud;
            var input = g.input;
            var f = PickFurniture();
            SetHover(f);
            if (f != null)
            {
                hud.prompt = $"Move {f.def.name}";
                hud.promptSub = $"You can turn it or sell it for {Util.Money(SellValue(f.def), 0)}";
                hud.actions.Add(moveBtn);
            }
            else
            {
                hud.prompt = "🏗 Look at furniture to move it";
                hud.promptSub = input.touchMode ? "EXIT leaves build mode" : "Q or B leaves build mode";
            }
            hud.actions.Add(exitBtn);
            if (input.dropPressed || hud.ActionPressed("drop"))
            {
                StopSelecting();
                GameAudio.Play("click");
                return;
            }
            if (f != null && (input.actionPressed || hud.ActionPressed("act"))) StartMove(f);
        }

        void TickPlace()
        {
            var hud = g.hud;
            var input = g.input;
            if (moving != null && moving.root == null)
            {
                // removed meanwhile (another game was loaded)
                End();
                return;
            }
            var camT = g.player.cam.transform;
            Vector3 o = WS.FromU(camT.position), d = WS.FromU(camT.forward);
            if (d.y < -0.03f)
            {
                float t = (Data.layout.FLOOR_Y - o.y) / d.y;
                pos = SnapPos(o + d * Mathf.Clamp(t, MIN_DIST, MAX_DIST));
            }
            if ((Input.GetKeyDown(KeyCode.R) && !input.modal) || hud.ActionPressed("alt"))
            {
                ry = Snap90(ry + Mathf.PI / 2);
                GameAudio.Play("click");
            }
            reason = g.interact.PlaceCheck(def, pos, ry, moving);
            UpdateGhost();
            bool ok = reason == null;
            hud.prompt = ok ? $"Place {def.name}" : "⛔ " + reason;
            hud.promptSub = input.touchMode ? "Look at the floor to move it · ROTATE turns it" : "Look at the floor to move it · R turns it";
            hud.promptWarn = !ok;
            placeBtn.color = ok ? UiKit.Green : UiKit.Grey;
            hud.actions.Add(placeBtn);
            hud.actions.Add(cancelBtn);
            hud.actions.Add(rotateBtn);
            bool canSell = moving != null && moving.def.cat != "fixed";
            if (canSell)
            {
                sellBtn.label = "SELL " + Util.Money(SellValue(moving.def), 0);
                hud.actions.Add(sellBtn);
            }
            if (input.dropPressed || hud.ActionPressed("drop"))
            {
                // a moved piece goes back to its place and another one can be picked (EXIT leaves build mode)
                bool wasMove = moving != null;
                Cancel();
                Selecting = wasMove;
                return;
            }
            if (canSell && ((Input.GetKeyDown(KeyCode.X) && !input.modal) || hud.ActionPressed("sell")))
            {
                Sell();
                return;
            }
            if (input.actionPressed || hud.ActionPressed("act")) Confirm();
        }

        void UpdateGhost()
        {
            if (ghost == null) return;
            ghost.transform.localPosition = WS.U(pos.x, Data.layout.FLOOR_Y, pos.z);
            ghost.transform.localRotation = WS.Yaw(ry);
            bool ok = reason == null;
            if (shownOk != ok)
            {
                shownOk = ok;
                ghostMat.SetColor("_Color", ok ? OkColor : BadColor);
            }
        }

        /// <summary>The furniture under the crosshair (not the fixed room furniture, not through walls).</summary>
        FurnRT PickFurniture()
        {
            var camT = g.player.cam.transform;
            var ray = new Ray(WS.FromU(camT.position), WS.FromU(camT.forward));
            FurnRT best = null;
            float bd = SELECT_REACH;
            foreach (var f in g.furniture.items.Values)
            {
                if (f.hidden || f.def.cat == "fixed") continue;
                if (!Interaction.RayBox(ray, Interaction.FurnBounds(f), out float d) || d >= bd) continue;
                bd = d;
                best = f;
            }
            if (best == null) return null;
            int n = Physics.RaycastNonAlloc(camT.position, camT.forward, hits, bd * 0.94f, ~(1 << BoxSystem.HELD_LAYER), QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) if (g.store.IsWall(hits[i].collider)) return null;
            return best;
        }

        /// <summary>A light blue tint over the piece under the crosshair, so it is clear which one moves.</summary>
        void SetHover(FurnRT f)
        {
            if (f == hover) return;
            hover = f;
            if (highlight != null) Object.Destroy(highlight);
            highlight = null;
            if (f == null || f.root == null) return;
            if (pickMat == null) pickMat = Mats.Ghost("build_pick", PickColor);
            highlight = g.furniture.BuildGhost(f.def, pickMat);
            var t = highlight.transform;
            t.localPosition = f.root.localPosition;
            t.localRotation = f.root.localRotation;
            // a hair bigger than the piece, so it is drawn over it
            t.localScale = new Vector3(1.015f, 1.008f, 1.015f);
        }

        // ------------------------------------------------------------------ placing and selling
        void Confirm()
        {
            if (!Placing) return;
            if (reason != null)
            {
                GameAudio.Play("error");
                Toasts.Show(reason, ToastKind.Bad);
                return;
            }
            var d = def;
            var at = new Vector3(pos.x, 0.5f, pos.z);
            bool wasMove = moving != null;
            if (wasMove)
            {
                var f = moving;
                f.s.x = pos.x;
                f.s.z = pos.z;
                f.s.ry = ry;
                Show(f);
                if (g.people != null) g.people.FurnitureChanged();
                if (g.checkout != null) g.checkout.Moved(f);
            }
            else
            {
                g.AddFurniture(g.NewFurnitureState(d.id, pos.x, pos.z, ry));
                if (g.interact.carry == pack) g.interact.DestroyCarry();
                pack = null;
                Toasts.Show($"{d.name} assembled!", ToastKind.Good, 2.5f, "🔨");
                g.interact.GainXP(5, at);
                if (g.tutorial != null) g.tutorial.Event("furniture");
            }
            GameAudio.Play("thud", at);
            End();
            Selecting = wasMove; // the next piece can be moved right away
        }

        void Sell()
        {
            var f = moving;
            if (f == null) return;
            int items = 0;
            if (f.s.slots != null)
                foreach (var st in f.s.slots)
                    if (st != null) items += st.count;
            if (f.s.rack != null)
                foreach (int uid in f.s.rack)
                    if (uid != 0) items++;
            if (items > 0)
            {
                GameAudio.Play("error");
                Toasts.Show("Empty it first: take the products off", ToastKind.Bad);
                return;
            }
            double value = SellValue(f.def);
            string name = f.def.name;
            Dialogs.Confirm("Sell furniture", $"Sell {name} for {Util.Money(value, 0)}? It is taken away right now.", "SELL", () =>
            {
                if (moving != f) return; // build mode ended meanwhile
                int uid = f.s.uid;
                End();
                Selecting = true;
                g.RemoveFurniture(uid);
                g.eco.Earn(value, "sold");
                GameAudio.Play("coins");
                Toasts.Show($"Sold for {Util.Money(value, 0)}", ToastKind.Good, 2.5f, "💰");
            });
        }
    }
}
