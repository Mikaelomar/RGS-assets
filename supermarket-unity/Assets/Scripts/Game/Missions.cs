// Daily missions: three goals every morning with cash and XP rewards (a port of game/Missions.ts). A finished
// mission is claimed normally or doubled with an opt-in rewarded ad; finishing all three days in a row builds a
// streak (+10% rewards a day, max +50%). Saved in the web version's format under "missions".
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Supermarket
{
    public class Mission
    {
        public string kind, cat;
        public float target, count;
        public int reward, xp;
        public bool done, claimed;
    }

    public class MissionState
    {
        public int day, streak;
        public readonly List<Mission> list = new List<Mission>();
    }

    public class Missions
    {
        public const int HAPPY_MIN = 75;
        static readonly Dictionary<string, string> Icons = new Dictionary<string, string>
        {
            { "sell", "🛒" }, { "revenue", "💵" }, { "serve", "🧾" }, { "exact", "🪙" }, { "restock", "📦" },
            { "trash", "♻️" }, { "clean", "🧹" }, { "category", "🏷️" }, { "happy", "😊" }, { "rack", "🏗️" },
        };
        static readonly List<Mission> None = new List<Mission>();

        readonly GameRoot g;
        MissionState st;
        GameState parsedFor;
        float tick;
        bool busy;

        public Missions(GameRoot g) { this.g = g; }

        GameState S => g.state;

        /// <summary>Today's missions (null before the tutorial is done).</summary>
        public MissionState State { get { Sync(); return st; } }
        public List<Mission> List => State != null ? st.list : None;
        public static string Icon(string kind) => Icons.TryGetValue(kind ?? "", out var i) ? i : "🎯";

        // ------------------------------------------------------------------ saving
        void Sync()
        {
            if (parsedFor == S) return;
            parsedFor = S;
            st = S != null ? Parse(S.raw["missions"]) : null;
        }

        void Save()
        {
            if (S == null) return;
            S.raw.Set("missions", st != null ? ToJson(st) : JNode.NullNode);
        }

        static MissionState Parse(JNode j)
        {
            if (j == null || j.kind != JNode.Kind.Object) return null;
            var m = new MissionState { day = j["day"].I(), streak = j["streak"].I() };
            foreach (var x in j["list"].Items)
                m.list.Add(new Mission
                {
                    kind = x["kind"].S("sell"), cat = x["cat"].S(), target = x["target"].F(1), count = x["count"].F(),
                    reward = x["reward"].I(), xp = x["xp"].I(), done = x["done"].B(), claimed = x["claimed"].B(),
                });
            return m;
        }

        static JNode ToJson(MissionState m)
        {
            var arr = JNode.Arr();
            foreach (var x in m.list)
            {
                var o = JNode.Obj().Set("kind", JNode.Of(x.kind)).Set("target", JNode.Of(x.target)).Set("count", JNode.Of(Math.Round(x.count, 2)))
                    .Set("reward", JNode.Of(x.reward)).Set("xp", JNode.Of(x.xp)).Set("done", JNode.Of(x.done)).Set("claimed", JNode.Of(x.claimed));
                if (x.cat != null) o.Set("cat", JNode.Of(x.cat));
                arr.Add(o);
            }
            return JNode.Obj().Set("day", JNode.Of(m.day)).Set("list", arr).Set("streak", JNode.Of(m.streak));
        }

        // ------------------------------------------------------------------ the day's missions
        /// <summary>Once a second: today's missions exist and finished ones are noticed.</summary>
        public void Tick(float dt)
        {
            tick -= dt;
            if (tick > 0) return;
            tick = 1;
            Ensure();
            Check();
        }

        /// <summary>Makes sure today's missions exist (only after the tutorial).</summary>
        public void Ensure()
        {
            Sync();
            if (S == null || !S.tutorialDone) return;
            if (st != null && st.day == S.day) return;
            int streak = 0;
            if (st != null)
            {
                // finished but unclaimed missions from yesterday are paid out automatically
                foreach (var m in st.list) if (m.done && !m.claimed) Grant(m, true);
                bool allDone = st.list.Count > 0 && st.list.TrueForAll(m => m.done);
                streak = allDone && st.day == S.day - 1 ? st.streak + 1 : 0;
            }
            var next = new MissionState { day = S.day, streak = streak };
            next.list.AddRange(Generate());
            st = next;
            Save();
        }

        /// <summary>Reward multiplier from the completion streak (+10% a day, max +50%).</summary>
        public float StreakMul() => 1 + Mathf.Min(5, st != null ? st.streak : 0) * 0.1f;

        public int CashFor(Mission m) => JsRound(m.reward * StreakMul());

        static int JsRound(float v) => Mathf.FloorToInt(v + 0.5f);

        List<Mission> Generate()
        {
            int L = S.level;
            int tier = Data.layout.TierFor(S.plots.Count);
            double avgRev = 0;
            int n = 0;
            for (int i = Mathf.Max(0, S.history.Count - 3); i < S.history.Count; i++) { avgRev += S.history[i].revenue; n++; }
            if (n > 0) avgRev /= n;
            var cats = new List<string>();
            foreach (var pid in g.shelves.StockedProducts())
                if (Data.productMap.TryGetValue(pid, out var p) && !cats.Contains(p.category)) cats.Add(p.category);
            bool hasRack = false;
            foreach (var f in g.furniture.items.Values) if (!f.hidden && f.def.rackSpots != null && f.def.rackSpots.Length > 0) { hasRack = true; break; }
            float Round(float v, float step) => Mathf.Max(step, JsRound(v / step) * step);
            int RewardFor(float diff) => JsRound((25 + L * 6) * diff / 5) * 5;
            Mission Make(string kind, float target, float diff, string cat = null) =>
                new Mission { kind = kind, target = target, reward = RewardFor(diff), xp = JsRound((8 + L * 0.9f) * diff), cat = cat };
            var pool = new List<Func<Mission>>
            {
                () => Make("sell", Round(20 + L * 2.2f + tier * 12, 5), 1),
                () => Make("revenue", Round(avgRev > 0 ? (float)avgRev * UnityEngine.Random.Range(1.05f, 1.2f) : 60 + L * 15, 10), 1.1f),
                () => Make("serve", Mathf.Min(12, 3 + L / 10), 0.9f),
                () => Make("exact", Mathf.Min(6, 2 + L / 20), 0.9f),
                () => Make("restock", Round(Mathf.Min(300, 30 + L * 2), 5), 0.9f),
                () => Make("trash", Mathf.Min(15, 4 + L / 8), 0.8f),
                () => L >= 3 ? Make("clean", Mathf.Min(5, 2 + L / 25), 0.9f) : null,
                () => cats.Count > 0 ? Make("category", Round(Mathf.Min(80, 8 + L * 0.6f), 2), 1, cats[UnityEngine.Random.Range(0, cats.Count)]) : null,
                () => L >= 4 ? Make("happy", Round(Mathf.Min(40, 10 + L / 3f), 5), 1.2f) : null,
                () => hasRack ? Make("rack", Mathf.Min(12, 3 + L / 10), 0.8f) : null,
            };
            var outList = new List<Mission>();
            var used = new HashSet<string>();
            for (int tries = 0; tries < 40 && outList.Count < 3; tries++)
            {
                var m = pool[UnityEngine.Random.Range(0, pool.Count)]();
                if (m == null || used.Contains(m.kind)) continue;
                used.Add(m.kind);
                outList.Add(m);
            }
            return outList;
        }

        // ------------------------------------------------------------------ progress
        /// <summary>Event driven progress ("restock", "trash", "serve"...).</summary>
        public void Bump(string kind, float n = 1)
        {
            if (List.Count == 0) return;
            bool changed = false;
            foreach (var m in st.list)
            {
                if (m.kind != kind || m.done) continue;
                m.count += n;
                changed = true;
            }
            if (!changed) return;
            Save();
            Check();
        }

        public float Progress(Mission m)
        {
            var t = S.today;
            switch (m.kind)
            {
                case "sell": return t.itemsSold;
                case "revenue": return (float)t.revenue;
                case "category":
                {
                    double n = 0;
                    foreach (var kv in t.sold)
                        if (Data.productMap.TryGetValue(kv.Key, out var p) && p.category == m.cat) n += kv.Value;
                    return (float)n;
                }
                case "happy": return t.served;
                default: return m.count;
            }
        }

        public float Satisfaction()
        {
            var t = S.today;
            return t.satCount > 0 ? t.satSum / t.satCount : 100;
        }

        bool IsDone(Mission m)
        {
            if (Progress(m) < m.target) return false;
            if (m.kind == "happy") return Satisfaction() >= HAPPY_MIN;
            return true;
        }

        public void Check()
        {
            if (List.Count == 0) return;
            bool any = false;
            foreach (var m in st.list)
            {
                if (m.done || !IsDone(m)) continue;
                m.done = true;
                any = true;
                GameAudio.Play("success");
                Toasts.Show($"Mission complete: {Title(m)}! Claim your reward", ToastKind.Good, 4, Icon(m.kind));
            }
            if (!any) return;
            Save();
            if (st.list.TrueForAll(m => m.done)) Toasts.Show("All daily missions done! Tomorrow's rewards get a streak bonus", ToastKind.Good, 4.5f, "🔥");
        }

        public string Title(Mission m)
        {
            int t = Mathf.RoundToInt(m.target);
            switch (m.kind)
            {
                case "sell": return $"Sell {t} items";
                case "revenue": return $"Earn {Util.Money(m.target, 0)} in sales";
                case "serve": return $"Serve {t} customers at a register yourself";
                case "exact": return $"Give exact change to {t} cash customers";
                case "restock": return $"Put {t} products on the shelves";
                case "trash": return $"Throw away or recycle {t} empty boxes";
                case "clean": return $"Mop up {t} spills";
                case "category": return $"Sell {t} {(Data.categoryMap.TryGetValue(m.cat ?? "", out var c) ? c.name : m.cat)} products";
                case "happy": return $"Serve {t} customers with {HAPPY_MIN}%+ satisfaction";
                case "rack": return $"Store {t} boxes on storage racks";
            }
            return m.kind;
        }

        public int Claimable()
        {
            int n = 0;
            foreach (var m in List) if (m.done && !m.claimed) n++;
            return n;
        }

        // ------------------------------------------------------------------ rewards
        void Grant(Mission m, bool silent = false)
        {
            if (m.claimed) return;
            m.claimed = true;
            int cash = CashFor(m);
            g.eco.Earn(cash, "missions");
            g.eco.AddXP(m.xp);
            Save();
            if (silent) return;
            GameAudio.Play("coins");
            Toasts.Show($"+{Util.Money(cash, 0)} and +{m.xp} XP", ToastKind.Good, 3, "🎯");
        }

        /// <summary>Pays a finished mission; with the ad the same amount is paid again when the video was watched.</summary>
        public void Claim(Mission m, bool doubleWithAd)
        {
            if (busy || m == null || !m.done || m.claimed) return;
            if (!doubleWithAd || !Ads.RewardedReady)
            {
                Grant(m);
                return;
            }
            busy = true;
            int cash = CashFor(m);
            var forState = st;
            Ads.ShowRewarded(ok =>
            {
                busy = false;
                if (forState != st) return; // another game was loaded meanwhile
                if (ok)
                {
                    g.eco.Earn(cash, "reward");
                    Toasts.Show($"+{Util.Money(cash, 0)} bonus!", ToastKind.Good, 2.5f, "💵");
                }
                Grant(m);
            });
        }
    }
}
