// Small helpers shared by the game systems (port of core/util.ts): unique ids, money rounding and formatting,
// week days and random picks.
using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Supermarket
{
    /// <summary>Unique ids for furniture, boxes, orders, employees... (saved as GameState.nextUid).</summary>
    public static class Uid
    {
        static int next = 1;
        public static int Next() => next++;
        public static int Peek() => next;
        public static void Set(int n) => next = Mathf.Max(1, n);
        /// <summary>Makes sure future ids are above `min` (after loading objects that carry ids).</summary>
        public static void Bump(int min) { if (next <= min) next = min + 1; }
    }

    /// <summary>Seasonal events from the device's calendar (port of game/Season.ts): Christmas is 20 November - 6 January.</summary>
    public static class Season
    {
        public static bool enabled = true;

        /// <summary>"christmas" or null.</summary>
        public static string Current()
        {
            var d = DateTime.Now;
            int m = d.Month, day = d.Day;
            bool xmas = (m == 11 && day >= 20) || m == 12 || (m == 1 && day <= 6);
            return enabled && xmas ? "christmas" : null;
        }

        public static string Name(string id) => id == "christmas" ? "Christmas" : id;

        /// <summary>Products and furniture without a season are always available, seasonal ones only in their season.</summary>
        public static bool InSeason(string season) => string.IsNullOrEmpty(season) || season == Current();
    }

    public static class Util
    {
        public static readonly string[] Weekdays = { "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday" };

        public static double R2(double v) => Math.Round(v * 100, MidpointRounding.AwayFromZero) / 100;

        /// <summary>"$1,234.50" (like money() in the web version).</summary>
        public static string Money(double v, int decimals = 2)
        {
            string s = Math.Abs(v).ToString(decimals > 0 ? "#,0." + new string('0', decimals) : "#,0", CultureInfo.InvariantCulture);
            return (v < 0 ? "-$" : "$") + s;
        }

        /// <summary>Compact money: $950.25, $12.5K, $1.25M.</summary>
        public static string MoneyShort(double v)
        {
            double a = Math.Abs(v);
            string sign = v < 0 ? "-$" : "$";
            if (a >= 1e6) return sign + (a / 1e6).ToString(a >= 1e7 ? "0.0" : "0.00", CultureInfo.InvariantCulture) + "M";
            if (a >= 1e4) return sign + (a / 1e3).ToString(a >= 1e5 ? "0" : "0.0", CultureInfo.InvariantCulture) + "K";
            return Money(v, a >= 1000 ? 0 : 2);
        }

        public static string Weekday(int day) => Weekdays[((day - 1) % 7 + 7) % 7];

        public static float Rand(float a, float b) => UnityEngine.Random.Range(a, b);
        public static int RandInt(int a, int bInclusive) => UnityEngine.Random.Range(a, bInclusive + 1);
        public static bool Chance(float p) => UnityEngine.Random.value < p;
        public static T Pick<T>(IList<T> list) => list[UnityEngine.Random.Range(0, list.Count)];

        /// <summary>Random item with probability proportional to weight (weightedPick in the web version).</summary>
        public static T Weighted<T>(IList<T> items, Func<T, float> weight)
        {
            float total = 0;
            foreach (var it in items) total += Mathf.Max(0, weight(it));
            float r = UnityEngine.Random.value * total;
            foreach (var it in items)
            {
                r -= Mathf.Max(0, weight(it));
                if (r <= 0) return it;
            }
            return items[items.Count - 1];
        }

        /// <summary>Web-space XZ distance.</summary>
        public static float DistXZ(Vector3 a, Vector3 b) { float dx = a.x - b.x, dz = a.z - b.z; return Mathf.Sqrt(dx * dx + dz * dz); }
    }
}
