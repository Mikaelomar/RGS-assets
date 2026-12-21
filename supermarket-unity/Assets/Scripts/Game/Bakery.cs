// Bakery oven (port of game/Bakery.ts): fresh bread, rolls and pastries baked in the store, by the player or a
// baker. The ingredients cost about half of ordering the same box, and the goods are as fresh as it gets: after
// 25 game minutes they come out as a box in front of the oven. The bake in progress is kept in the oven's saved
// state ("bake": pid, count, doneAt in minutes since day 0).
using UnityEngine;

namespace Supermarket
{
    public class Bakery
    {
        public const int BAKE_MIN = 25;

        readonly GameRoot g;
        GameState S => g.state;

        public Bakery(GameRoot root)
        {
            g = root;
            g.eco.Minute += Tick;
        }

        double Now => S.day * 1440.0 + S.minutes;

        public static bool Baking(FurnState s) => s.raw != null && s.raw.Has("bake");

        public static double IngredientCost(ProductDef p) => Util.R2(p.cost * p.perBox * 0.55);

        /// <summary>The first oven that works (null = none).</summary>
        public FurnRT Oven()
        {
            foreach (var f in g.furniture.items.Values)
                if (f.def.interact == "oven" && !f.s.broken && !f.hidden) return f;
            return null;
        }

        /// <summary>The bakery product needed most right now (null = nothing can be baked: no permit, nothing
        /// unlocked).</summary>
        public ProductDef Choose()
        {
            if (!S.licenses.Contains("bakery")) return null;
            ProductDef best = null;
            float bestScore = float.MaxValue;
            foreach (var p in Data.products)
            {
                if (p.category != "bakery" || p.level > S.level || !Season.InSeason(p.season)) continue;
                int stock = g.shelves.ShelfCount(p.id);
                foreach (var b in g.boxes.ByPid(p.id)) stock += b.s.count;
                // what has shelf space waiting for it comes first
                float score = stock - g.shelves.AssignedSlots(p.id).Count * 6;
                if (score < bestScore)
                {
                    bestScore = score;
                    best = p;
                }
            }
            return best;
        }

        public bool CanBake()
        {
            var o = Oven();
            return o != null && !Baking(o.s) && Choose() != null;
        }

        /// <summary>Minutes until the oven is done (0 = not baking).</summary>
        public int MinutesLeft(FurnRT f)
        {
            if (!Baking(f.s)) return 0;
            return Mathf.Max(0, Mathf.CeilToInt((float)(f.s.raw["bake"]["doneAt"].D() - Now)));
        }

        public bool StartBake(FurnRT f, ProductDef p = null)
        {
            if (f == null || Baking(f.s) || f.s.broken) return false;
            p = p ?? Choose();
            if (p == null || !g.eco.Pay(IngredientCost(p), "stock")) return false;
            if (f.s.raw == null) f.s.raw = JNode.Obj();
            f.s.raw.Set("bake", JNode.Obj()
                .Set("pid", JNode.Of(p.id))
                .Set("count", JNode.Of(p.perBox))
                .Set("doneAt", JNode.Of(Now + BAKE_MIN)));
            GameAudio.Play("click", Interaction.FurnBounds(f).center);
            Toasts.Show($"Baking {p.name}… ready in {BAKE_MIN} minutes", ToastKind.Info, 3, "🔥");
            return true;
        }

        void Tick()
        {
            double now = Now;
            foreach (var f in g.furniture.items.Values)
            {
                if (f.def.interact != "oven" || !Baking(f.s)) continue;
                var b = f.s.raw["bake"];
                if (now < b["doneAt"].D()) continue;
                f.s.raw.Set("bake", JNode.NullNode);
                if (!Data.productMap.TryGetValue(b["pid"].S() ?? "", out var p)) continue;
                // the tray comes out in front of the oven
                var pos = f.world.MultiplyPoint3x4(new Vector3(0, 0, f.def.sizeD / 2 + 0.6f));
                g.AddBox(new BoxState
                {
                    uid = Uid.Next(), pid = p.id, count = b["count"].I(p.perBox), exp = S.day + p.shelfLife + 1,
                    x = pos.x, y = 0.02f, z = pos.z, ry = f.s.ry, kind = "box",
                });
                GameAudio.Play("chime", pos);
                Toasts.Show($"Fresh {p.name} is ready by the oven!", ToastKind.Good, 3, "🥖");
            }
        }
    }
}
