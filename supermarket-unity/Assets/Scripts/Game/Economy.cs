// Business simulation core (port of game/Sim.ts): money ledger, XP and levels, the clock, opening and closing,
// daily bills and the start of a new day.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Supermarket
{
    public class Economy
    {
        readonly GameRoot g;
        GameState S => g.state;
        float minAcc;
        /// <summary>kWh used today (power system) and wages earned today (staff).</summary>
        public float kwhToday, wagesToday;

        public event Action<int> LevelUp;
        public event Action Minute;
        /// <summary>A new hour started (the hour of the day, 9 = 09:00).</summary>
        public event Action<int> Hour;
        public event Action<bool> OpenChanged;

        /// <summary>Investments / balance-sheet moves that are not operating costs.</summary>
        public static readonly HashSet<string> Capex = new HashSet<string> { "stock", "furniture", "expansion", "rooms", "licenses", "upgrades", "loanRepay" };
        public static readonly HashSet<string> NonProfitIncome = new HashSet<string> { "loan" };

        public Economy(GameRoot root) { g = root; }

        public static float Cfg(string key, float def) => Data.Cfg(key, def);

        // ------------------------------------------------------------------ money
        public bool CanAfford(double v) => S.money >= v - 1e-6;

        public bool Spend(double v, string cat)
        {
            if (v <= 0) return true;
            S.money = Util.R2(S.money - v);
            var t = S.today;
            t.expenses[cat] = Util.R2((t.expenses.TryGetValue(cat, out var o) ? o : 0) + v);
            return true;
        }

        /// <summary>Spend only if affordable.</summary>
        public bool Pay(double v, string cat)
        {
            if (!CanAfford(v))
            {
                Toasts.Show($"Not enough money (need {Util.Money(v)})", ToastKind.Bad);
                GameAudio.Play("error");
                return false;
            }
            return Spend(v, cat);
        }

        public void Earn(double v, string cat, Vector3? atWeb = null)
        {
            if (v <= 0) return;
            S.money = Util.R2(S.money + v);
            var t = S.today;
            if (cat == "sales") t.revenue = Util.R2(t.revenue + v);
            else if (cat == "tips") t.tips = Util.R2(t.tips + v);
            else t.income[cat] = Util.R2((t.income.TryGetValue(cat, out var o) ? o : 0) + v);
            if (atWeb.HasValue) Floaties.Add(atWeb.Value, "+" + Util.Money(v), Floaties.Money);
        }

        // ------------------------------------------------------------------ xp / level
        public static int XpToNext(int level) => Mathf.RoundToInt(30 + level * 9 + Mathf.Pow(level, 1.75f) * 0.35f);

        public static int LevelReward(int level)
        {
            float cash = 25 + level * 12;
            if (level % 10 == 0) cash *= 3;
            if (level % 50 == 0) cash *= 2;
            return Mathf.RoundToInt(cash);
        }

        public void AddXP(float n, Vector3? atWeb = null)
        {
            if (n <= 0 || S.level >= Data.maxLevel) return;
            S.xp += n;
            S.today.xp += n;
            if (atWeb.HasValue && n >= 1) Floaties.Add(atWeb.Value + new Vector3(0, 0.35f, 0), $"+{Mathf.RoundToInt(n)} XP", Floaties.Xp);
            while (S.level < Data.maxLevel && S.xp >= XpToNext(S.level))
            {
                S.xp -= XpToNext(S.level);
                S.level++;
                int reward = LevelReward(S.level);
                S.money = Util.R2(S.money + reward);
                S.today.income["levelup"] = Util.R2((S.today.income.TryGetValue("levelup", out var o) ? o : 0) + reward);
                GameAudio.Play("levelup");
                Haptics.Play("heavy");
                LevelUp?.Invoke(S.level);
            }
        }

        public float XpFraction() => S.level >= Data.maxLevel ? 1 : Mathf.Clamp01(S.xp / XpToNext(S.level));

        /// <summary>Everything that becomes available at a level (port of unlocksAt in data/levels.ts).</summary>
        public static List<(string kind, string name)> UnlocksAt(int level)
        {
            var o = new List<(string, string)>();
            foreach (var c in Data.categories) if (c.NeedsLicense && c.licenseLevel == level) o.Add(("License", c.licenseName));
            foreach (var p in Data.products) if (p.level == level && p.level > 1) o.Add(("Product", p.name));
            foreach (var f in Data.furniture) if (f.level == level && f.level > 1 && f.price > 0) o.Add(("Furniture", f.name));
            foreach (var r in Data.layout.rooms) if (r.level == level && r.cost > 0) o.Add(("Room", r.name));
            for (int i = 0; i < Data.layout.expansions.Count; i++) if (Data.layout.expansions[i].level == level) o.Add(("Expansion", $"Store expansion #{i + 1}"));
            foreach (var r in Data.roles.Items) if (r["level"].I() == level) o.Add(("Staff", r["name"].S()));
            foreach (var u in Data.upgrades.Items) if (u["level"].I() == level) o.Add(("Upgrade", u["name"].S()));
            if (Data.titles != null) foreach (var t in Data.titles.Items) if (t[0].I() == level && level > 1) o.Add(("Title", t[1].S()));
            return o;
        }

        // ------------------------------------------------------------------ clock
        public bool OpenStore()
        {
            if (S.open) return false;
            if (S.phase == "night" || S.minutes >= S.closeHour * 60 - 30)
            {
                Toasts.Show("Too late to open today. End the day and open tomorrow!", ToastKind.Bad);
                return false;
            }
            S.open = true;
            S.phase = "open";
            GameAudio.Play("chime");
            OpenChanged?.Invoke(true);
            return true;
        }

        public void CloseStore(bool auto)
        {
            if (!S.open) return;
            S.open = false;
            S.phase = S.minutes >= S.closeHour * 60 ? "night" : "closing";
            Toasts.Show(auto ? "Closing time! The store is now closed." : "Store closed.");
            GameAudio.Play("chime");
            OpenChanged?.Invoke(false);
        }

        /// <summary>Game minutes per real second right now.</summary>
        public float ClockRate()
        {
            if (S.phase == "open") return Cfg("minutesPerSecond", 1.45f);
            if (S.phase == "closing" || S.phase == "night") return S.open ? Cfg("minutesPerSecond", 1.45f) : Cfg("nightMinutesPerSecond", 3.5f);
            return 0;
        }

        public void Update(float dt)
        {
            S.playtime += dt;
            float rate = ClockRate();
            if (rate <= 0) return;
            minAcc += rate * dt;
            while (minAcc >= 1)
            {
                minAcc -= 1;
                TickMinute();
            }
        }

        void TickMinute()
        {
            S.minutes += 1;
            Minute?.Invoke();
            if (Mathf.RoundToInt(S.minutes) % 60 == 0) Hour?.Invoke(Mathf.RoundToInt(S.minutes) / 60);
            if (S.open && S.minutes >= S.closeHour * 60) CloseStore(true);
            if (!S.open && S.phase == "closing" && S.minutes >= S.closeHour * 60) S.phase = "night";
            // player energy drains slowly over time
            S.energy = Mathf.Max(0, S.energy - Cfg("energyDrainPerMin", 0.05f));
            if (S.minutes >= 26 * 60)
            {
                // 2 AM: forced end of day
                Toasts.Show("It is 2 AM... you fell asleep at work!", ToastKind.Bad);
                minAcc = 0;
                g.RequestEndDay(true);
            }
        }

        // ------------------------------------------------------------------ day cycle
        /// <summary>Computes and charges the daily bills. Returns the bills breakdown.</summary>
        public Dictionary<string, double> ChargeDailyBills()
        {
            var bills = new Dictionary<string, double>();
            int rooms = 0;
            foreach (var r in S.rooms) if (r != "corridor") rooms++;
            bills["rent"] = S.plots.Count * Cfg("rentPerPlot", 9) + rooms * Cfg("rentPerRoom", 5);
            bills["insurance"] = Cfg("insurancePerDay", 4) + Mathf.Round(S.plots.Count * 0.8f);
            float elecMul = S.HasUpgrade("solar") ? 0.7f : 1f;
            bills["electricity"] = Util.R2(kwhToday * Cfg("electricityPrice", 0.22f) * elecMul);
            bills["water"] = Util.R2(2 + S.today.customers * Cfg("waterPerCustomer", 0.015f) + (S.rooms.Contains("custwc") ? 3 : 0) + (S.rooms.Contains("staffwc") ? 1 : 0));
            bills["wages"] = Util.R2(wagesToday);
            if (S.loan > 0) bills["interest"] = Util.R2(S.loan * Cfg("loanInterestDaily", 0.008f));
            if (S.day % 7 == 0)
            {
                double profit = 0;
                int from = Mathf.Max(0, S.history.Count - 6);
                for (int i = from; i < S.history.Count; i++) profit += DayProfit(S.history[i]);
                profit += DayProfit(S.today);
                foreach (var v in bills.Values) profit -= v;
                if (profit > 0) bills["taxes"] = Util.R2(profit * Cfg("taxRate", 0.2f));
            }
            foreach (var kv in bills) if (kv.Value > 0) Spend(kv.Value, kv.Key);
            return bills;
        }

        /// <summary>Starts a fresh day (after the summary).</summary>
        public void StartNewDay()
        {
            S.history.Add(S.today);
            if (S.history.Count > 120) S.history.RemoveAt(0);
            S.totals.days++;
            S.day += 1;
            S.minutes = S.openHour * 60;
            S.phase = "prep";
            S.open = false;
            S.energy = 100;
            S.today = DayStats.New(S.day);
            kwhToday = 0;
            wagesToday = 0;
            minAcc = 0;
            OpenChanged?.Invoke(false);
        }

        /// <summary>Operating profit: sales - cost of goods sold - operating expenses.</summary>
        public static double DayProfit(DayStats d)
        {
            double inc = d.revenue + d.tips;
            foreach (var kv in d.income) if (!NonProfitIncome.Contains(kv.Key)) inc += kv.Value;
            double exp = d.cogs;
            foreach (var kv in d.expenses) if (!Capex.Contains(kv.Key)) exp += kv.Value;
            return Util.R2(inc - exp);
        }

        /// <summary>Net change of cash during the day.</summary>
        public static double DayCashFlow(DayStats d)
        {
            double v = d.revenue + d.tips;
            foreach (var x in d.income.Values) v += x;
            foreach (var x in d.expenses.Values) v -= x;
            return Util.R2(v);
        }
    }
}
