// Growing the store (port of Game.tryExpansion / checkConstruction / tryUnlockRoom in the web version): buying
// the next block of plots (builders work on it for a couple of game hours, or until the day ends), unlocking
// the back-of-house rooms, and rebuilding the building, the walkable grid and the checkouts afterwards.
// The construction in progress is saved as "construction": { index, doneDay, doneMin }, like the web game.
using UnityEngine;

namespace Supermarket
{
    public class Expansion
    {
        readonly GameRoot g;
        GameState S => g.state;
        static LayoutDef L => Data.layout;
        int lastMinute = -1;

        public Expansion(GameRoot g) { this.g = g; }

        /// <summary>The next block of plots to buy (-1 = the store is fully expanded).</summary>
        public int NextIndex()
        {
            for (int i = 0; i < L.expansions.Count; i++)
                foreach (var p in L.expansions[i].plots)
                    if (!S.plots.Contains(p.x + "," + p.y)) return i;
            return -1;
        }

        static JNode Cons(GameState s) => s != null && s.raw != null ? s.raw["construction"] : JNode.NullNode;

        /// <summary>True while builders are working on an expansion.</summary>
        public static bool Building(GameState s) => Cons(s).kind == JNode.Kind.Object;
        public bool IsBuilding => Building(S);
        public static int BuildingIndex(GameState s) => Building(s) ? Cons(s)["index"].I(-1) : -1;

        /// <summary>"at 14:30" or "tomorrow" for the expansion being built.</summary>
        public string ReadyText()
        {
            var c = Cons(S);
            if (c.kind != JNode.Kind.Object) return "";
            int day = c["doneDay"].I(), min = c["doneMin"].I();
            return day > S.day ? "tomorrow" : $"at {min / 60}:{min % 60:00}";
        }

        public static int AreaM2(ExpansionDef e) => e.plots.Count * Mathf.RoundToInt(L.PLOT * L.PLOT);

        /// <summary>Asks, pays and starts building expansion `index`. `started` runs once the builders are on it.</summary>
        public void TryExpansion(int index, System.Action started = null)
        {
            if (index < 0 || index >= L.expansions.Count) return;
            var e = L.expansions[index];
            if (IsBuilding)
            {
                Toasts.Show("Construction is already in progress!", ToastKind.Info, 3, "🏗️");
                return;
            }
            if (S.level < e.level)
            {
                Toasts.Show($"Expansion requires level {e.level}", ToastKind.Bad, 3, "🔒");
                GameAudio.Play("error");
                return;
            }
            int buildMin = 120 + index * 15;
            float hours = Mathf.Round(buildMin / 60f * 10) / 10;
            Dialogs.Confirm("Expand the store",
                $"Build +{AreaM2(e)} m² of new sales floor for {Util.Money(e.cost, 0)}? Construction takes about {hours:0.#} hours.",
                "BUILD IT!", () =>
                {
                    if (IsBuilding || !g.eco.Pay(e.cost, "expansion")) return;
                    int doneMin = Mathf.FloorToInt(S.minutes) + buildMin, doneDay = S.day;
                    if (doneMin >= 24 * 60) { doneMin -= 24 * 60; doneDay++; }
                    S.raw.Set("construction", JNode.Obj().Set("index", JNode.Of(index)).Set("doneDay", JNode.Of(doneDay)).Set("doneMin", JNode.Of(doneMin)));
                    RebuildStore();
                    GameAudio.Play("unlock");
                    Haptics.Play("heavy");
                    Toasts.Show($"Builders are on it! The expansion is ready {ReadyText()} (or when the day ends).", ToastKind.Good, 5, "🏗️");
                    started?.Invoke();
                    Ads.Break("expansion");
                });
        }

        /// <summary>Once a game minute (and forced at the start of a day): finishes the construction when it is due.</summary>
        public void Tick()
        {
            if (S == null) return;
            int m = Mathf.FloorToInt(S.minutes);
            if (m == lastMinute) return;
            lastMinute = m;
            CheckConstruction(false);
        }

        public void CheckConstruction(bool force)
        {
            var c = Cons(S);
            if (c.kind != JNode.Kind.Object) return;
            int day = c["doneDay"].I(), min = c["doneMin"].I(), index = c["index"].I(-1);
            if (!force && (S.day < day || (S.day == day && S.minutes < min))) return;
            S.raw.Set("construction", JNode.NullNode);
            if (index < 0 || index >= L.expansions.Count)
            {
                RebuildStore();
                return;
            }
            int tierBefore = L.TierFor(S.plots.Count);
            foreach (var p in L.expansions[index].plots)
            {
                string k = p.x + "," + p.y;
                if (!S.plots.Contains(k)) S.plots.Add(k);
            }
            RebuildStore();
            GameAudio.Play("levelup");
            int tierAfter = L.TierFor(S.plots.Count);
            if (tierAfter > tierBefore) Toasts.Show($"Construction finished! Your store is now a {L.TierName(S.plots.Count)}!", ToastKind.Good, 6, "🏪");
            else Toasts.Show("Construction finished! More room for shelves.", ToastKind.Good, 5, "🏗️");
            g.eco.AddXP(25 + index * 10);
        }

        // ------------------------------------------------------------------ rooms
        /// <summary>Why a room cannot be unlocked right now (null = it can).</summary>
        public string RoomBlocker(RoomDef r)
        {
            if (r == null || S.rooms.Contains(r.id)) return "Already open";
            if (S.level < r.level) return $"{r.name} unlocks at level {r.level}";
            if (!string.IsNullOrEmpty(r.requires) && !S.rooms.Contains(r.requires))
            {
                var req = L.Room(r.requires);
                return $"Unlock the {(req != null ? req.name : r.requires)} first";
            }
            if (r.requiresPlot != null && r.requiresPlot.Length >= 2 && !S.plots.Contains(r.requiresPlot[0] + "," + r.requiresPlot[1]))
                return "Expand the store next to this room first";
            return null;
        }

        public void TryUnlockRoom(string id, System.Action unlocked = null)
        {
            var r = L.Room(id);
            if (r == null || S.rooms.Contains(id)) return;
            string why = RoomBlocker(r);
            if (why != null)
            {
                Toasts.Show(why, ToastKind.Bad, 3, "🔒");
                if (S.level < r.level) GameAudio.Play("error");
                return;
            }
            Dialogs.Confirm($"Unlock {r.name}", $"{r.desc}\n\nCost: {Util.Money(r.cost, 0)}", "UNLOCK", () =>
            {
                if (S.rooms.Contains(id) || !g.eco.Pay(r.cost, "rooms")) return;
                S.rooms.Add(id);
                if (id == "office" && !S.rooms.Contains("corridor")) S.rooms.Add("corridor");
                RebuildStore();
                GameAudio.Play("unlock");
                Haptics.Play("medium");
                Toasts.Show($"{r.name} unlocked!", ToastKind.Good, 3, "🔓");
                g.eco.AddXP(15);
                unlocked?.Invoke();
            });
        }

        /// <summary>Rebuilds the building after plots or rooms changed (or the store was renamed).</summary>
        public void RebuildStore()
        {
            g.store.Rebuild(S);
            if (g.people != null) g.people.FurnitureChanged();
            if (g.checkout != null) g.checkout.Sync();
        }
    }
}
