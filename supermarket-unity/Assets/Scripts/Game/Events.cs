// Random events and the weather (port of game/Events.ts): town festivals, heat waves and cold snaps,
// power outages, water leaks, product recalls, health inspections and late trucks. The events are saved in the
// game state's "events" list like in the web version.
using System.Collections.Generic;
using UnityEngine;

namespace Supermarket
{
    public class EventSystem
    {
        readonly GameRoot g;
        GameState S => g.state;
        /// <summary>Real seconds until the health inspector gives the verdict (negative = no inspection).</summary>
        float inspectT = -1;

        public EventSystem(GameRoot root)
        {
            g = root;
            g.eco.Hour += Hourly;
        }

        JNode List
        {
            get
            {
                var l = S.raw["events"];
                if (l.kind != JNode.Kind.Array)
                {
                    l = JNode.Arr();
                    S.raw.Set("events", l);
                }
                return l;
            }
        }

        public bool Has(string kind)
        {
            foreach (var e in List.Items) if (e["kind"].S() == kind && !e["resolved"].B()) return true;
            return false;
        }

        /// <summary>More customers during a town festival or a heat wave, fewer while the inspector is around.</summary>
        public float CustomerMul()
        {
            float m = 1;
            if (Has("rush")) m *= 1.8f;
            if (Has("heatwave")) m *= 1.1f;
            if (Has("inspection")) m *= 0.9f;
            return m;
        }

        /// <summary>Wet shoes: more spills on rainy and snowy days.</summary>
        public float SpillMul() => S.weather == "rain" || S.weather == "snow" ? 1.6f : 1;

        JNode Add(string kind, JNode data = null)
        {
            var ev = JNode.Obj()
                .Set("id", JNode.Of(Uid.Next().ToString()))
                .Set("kind", JNode.Of(kind))
                .Set("startDay", JNode.Of(S.day))
                .Set("startMin", JNode.Of(S.minutes))
                .Set("data", data ?? JNode.Obj());
            List.Add(ev);
            return ev;
        }

        // ------------------------------------------------------------------ weather
        /// <summary>The sky, the rain and the snow follow the saved weather.</summary>
        public void ApplyWeather()
        {
            if (S.weather == "snow" && Season.Current() != "christmas") S.weather = "cloudy";
            g.dayNight.rain = S.weather == "rain" ? 1 : 0;
            g.dayNight.snow = S.weather == "snow" ? 1 : 0;
        }

        void RollWeather()
        {
            float r = Random.value;
            if (Season.Current() == "christmas") S.weather = r < 0.3f ? "sunny" : r < 0.55f ? "cloudy" : "snow";
            else S.weather = r < 0.55f ? "sunny" : r < 0.8f ? "cloudy" : "rain";
            ApplyWeather();
        }

        public static string WeatherName(string w)
        {
            switch (w)
            {
                case "rain": return "Rainy";
                case "snow": return "Snowy";
                case "cloudy": return "Cloudy";
                default: return "Sunny";
            }
        }

        // ------------------------------------------------------------------ day start
        /// <summary>A new day: the weather, and maybe a festival, a heat wave or a cold snap.</summary>
        public void DayStart()
        {
            // finished events are dropped; leaks and recalls carry over until they are dealt with
            var keep = JNode.Arr();
            foreach (var e in List.Items)
            {
                string k = e["kind"].S();
                if (e["resolved"].B() || (k != "leak" && k != "recall")) continue;
                // yesterday's wasted water was already billed
                if (e["data"].kind == JNode.Kind.Object) e["data"].Set("water", JNode.Of(0));
                keep.Add(e);
            }
            S.raw.Set("events", keep);
            inspectT = -1;
            RollWeather();
            if (S.day < 3) return;
            if (Util.Chance(0.12f))
            {
                Add("rush");
                Toasts.Show("Town festival today: expect lots of customers!", ToastKind.Info, 5, "🎉");
            }
            else if (Util.Chance(0.07f))
            {
                Add("heatwave");
                Toasts.Show("Heat wave! Drinks and ice cream will sell fast.", ToastKind.Info, 5, "🥵");
            }
            else if (Util.Chance(0.05f))
            {
                Add("coldsnap");
                Toasts.Show("Cold snap! Heating bills go up today.", ToastKind.Info, 5, "🥶");
            }
        }

        /// <summary>After loading a game: the weather, and an unfinished inspection gets its verdict soon.</summary>
        public void Load()
        {
            ApplyWeather();
            inspectT = Has("inspection") ? 30 : -1;
        }

        // ------------------------------------------------------------------ hourly surprises
        void Hourly(int hour)
        {
            if (S.phase != "open" || S.day < 2 || !S.tutorialDone) return;
            // power outage in the area
            if (Util.Chance(0.012f)) g.power.StartOutage(Mathf.RoundToInt(Random.Range(25f, 80f)));
            // water leak
            if (Util.Chance(0.015f) && !Has("leak") && g.cleaning != null)
            {
                var spots = new List<Vector2> { new Vector2(-3, -6), new Vector2(-5, -9) };
                if (S.rooms.Contains("staffwc")) spots.Add(new Vector2(-2, -20.5f));
                if (S.rooms.Contains("custwc")) spots.Add(new Vector2(-2.2f, -24.8f));
                var p = Util.Pick(spots);
                if (g.store.IsIndoors(p.x, p.y) && (S.rooms.Contains("storage") || p.x >= 0))
                {
                    int before = g.cleaning.spills.Count;
                    g.cleaning.AddSpill(p.x, p.y, "leak", 0.9f);
                    if (g.cleaning.spills.Count > before)
                    {
                        var sp = g.cleaning.spills[g.cleaning.spills.Count - 1];
                        Add("leak", JNode.Obj().Set("ref", JNode.Of(sp.uid)));
                        Toasts.Show("A water pipe is leaking! Mop it up before it spreads.", ToastKind.Bad, 5, "💧");
                        GameAudio.Play("warn");
                    }
                }
            }
            // product recall: the supplier takes the product back and refunds it
            if (Util.Chance(0.01f) && S.level >= 8)
            {
                var stocked = new List<string>(g.shelves.StockedProducts());
                if (stocked.Count > 0)
                {
                    string pid = Util.Pick(stocked);
                    int n = 0;
                    foreach (var r in g.shelves.AssignedSlots(pid))
                    {
                        var st = r.Stock;
                        if (st == null || st.count <= 0) continue;
                        int c = st.count;
                        g.shelves.Take(r, c);
                        n += c;
                    }
                    if (n > 0 && Data.productMap.TryGetValue(pid, out var pd))
                    {
                        double refund = Util.R2(n * pd.cost);
                        g.eco.Earn(refund, "refund");
                        Toasts.Show($"Product recall: {pd.name} was removed from the shelves (refund {Util.Money(refund)}).", ToastKind.Info, 6, "⚠");
                    }
                }
            }
            // health inspection
            if (Util.Chance(0.01f) && S.level >= 10 && !Has("inspection"))
            {
                Add("inspection");
                Toasts.Show("A health inspector arrived! Keep it clean for the next hour.", ToastKind.Info, 5, "🕵");
                inspectT = 30;
            }
            // late truck
            var pending = S.orders.FindAll(o => o.status == "pending");
            if (pending.Count > 0 && Util.Chance(0.04f))
            {
                var o = Util.Pick(pending);
                g.orders.Delay(o.uid, 25);
                Toasts.Show("The delivery truck is stuck in traffic and will be late.", ToastKind.Info, 4, "🚚");
            }
        }

        void Inspect()
        {
            JNode ev = null;
            foreach (var e in List.Items) if (e["kind"].S() == "inspection" && !e["resolved"].B()) { ev = e; break; }
            if (ev == null) return;
            ev.Set("resolved", JNode.Of(true));
            float clean = g.cleaning != null ? g.cleaning.Cleanliness() : 1;
            int expired = 0;
            foreach (var r in g.shelves.All) if (!r.f.hidden) expired += g.shelves.ExpiredCount(r);
            bool warm = false;
            foreach (var f in g.furniture.items.Values)
                if (!f.hidden && f.def.coolTarget.HasValue && PowerSystem.TempOf(f) > f.def.coolTarget.Value + 5) { warm = true; break; }
            bool pass = clean > 0.65f && expired == 0 && !warm;
            if (pass)
            {
                g.eco.Earn(150 + S.level * 10, "inspection");
                S.reputation = Mathf.Min(5, S.reputation + 0.15f);
                Toasts.Show("Health inspection PASSED! Bonus received and reputation up.", ToastKind.Good, 5, "✅");
                GameAudio.Play("success");
            }
            else
            {
                int fine = 120 + S.level * 8;
                g.eco.Spend(fine, "fines");
                S.reputation = Mathf.Max(0.5f, S.reputation - 0.25f);
                string why = clean <= 0.65f ? "dirty store" : expired > 0 ? "expired products" : "warm coolers";
                Toasts.Show($"Health inspection FAILED ({why}). Fine: {Util.Money(fine, 0)}.", ToastKind.Bad, 6, "❌");
                GameAudio.Play("error");
            }
        }

        public void Tick(float dt)
        {
            if (inspectT > 0 && (inspectT -= dt) <= 0)
            {
                inspectT = -1;
                Inspect();
            }
            // leaks spread slowly and raise the water bill
            if (g.cleaning == null) return;
            foreach (var e in List.Items)
            {
                if (e["kind"].S() != "leak" || e["resolved"].B()) continue;
                var data = e["data"];
                if (data.kind != JNode.Kind.Object)
                {
                    data = JNode.Obj();
                    e.Set("data", data);
                }
                var sp = g.cleaning.Find(data["ref"].I());
                if (sp == null)
                {
                    e.Set("resolved", JNode.Of(true));
                    continue;
                }
                if (sp.size < 1.6f)
                {
                    sp.size += dt * 0.004f;
                    if (sp.go != null) sp.go.transform.localScale = new Vector3(sp.size * 2, 1, sp.size * 2);
                }
                data.Set("water", JNode.Of(data["water"].D() + dt * 0.02));
            }
        }

        /// <summary>Water wasted by leaks today (added to the water bill).</summary>
        public double ExtraWaterCost()
        {
            double w = 0;
            foreach (var e in List.Items) if (e["kind"].S() == "leak") w += e["data"]["water"].D();
            return Util.R2(w);
        }
    }
}
