// Electricity, HVAC and temperatures, cooler temperatures and spoilage, breakdowns and power outages
// (port of game/Power.ts). The power state is saved in the game state's "power" object like in the web version.
using UnityEngine;

namespace Supermarket
{
    public class PowerSystem
    {
        readonly GameRoot g;
        GameState S => g.state;
        /// <summary>Power used right now (kW), the outdoor and the indoor temperature (°C).</summary>
        public float currentKW, outdoorTemp = 18, indoorTemp = 21;
        bool hvacBroken;
        bool? applied;

        public PowerSystem(GameRoot root)
        {
            g = root;
            g.eco.Minute += TickMinute;
            g.eco.Hour += TickHour;
        }

        JNode P
        {
            get
            {
                var p = S.raw["power"];
                if (p.kind != JNode.Kind.Object)
                {
                    p = JNode.Obj().Set("outageMin", JNode.Of(0)).Set("tripped", JNode.Of(false));
                    S.raw.Set("power", p);
                }
                return p;
            }
        }

        public int OutageMin
        {
            get => P["outageMin"].I();
            set => P.Set("outageMin", JNode.Of(value));
        }

        public bool Tripped
        {
            get => P["tripped"].B();
            set => P.Set("tripped", JNode.Of(value));
        }

        /// <summary>No power from the grid (an area outage or the main breaker tripped).</summary>
        public bool Outage => OutageMin > 0 || Tripped;
        bool Generator => S.HasUpgrade("generator");
        /// <summary>The store has no electricity right now (an outage without a backup generator).</summary>
        public bool Dark => Outage && !Generator;

        public float CapacityKW() => 6 + S.plots.Count * 2.2f + (S.rooms.Contains("electrical") ? 6 : 0);

        /// <summary>Furniture in a back room that is not built yet does not use power or wear out.</summary>
        bool InUse(FurnRT f) => !f.hidden && (string.IsNullOrEmpty(f.s.room) || S.rooms.Contains(f.s.room));

        float ComputeKW()
        {
            float kw = 0;
            float led = S.HasUpgrade("led") ? 0.6f : 1;
            var p = g.player.WebPos;
            bool lightsOn = S.phase != "night" || g.store.IsIndoors(p.x, p.z);
            if (lightsOn) kw += (S.plots.Count * 0.32f + S.rooms.Count * 0.08f) * led;
            foreach (var f in g.furniture.items.Values)
            {
                if (f.s.broken || f.def.power <= 0 || !InUse(f)) continue;
                if (f.def.interact == "oven") kw += f.s.raw != null && f.s.raw.Has("bake") ? f.def.power : 0.05f;
                else kw += f.def.power;
            }
            float hvacFactor = S.HasUpgrade("hvac2") ? 0.65f : 1;
            if (!hvacBroken) kw += Mathf.Abs(outdoorTemp - 21) * 0.025f * S.plots.Count * hvacFactor;
            return kw;
        }

        float OutdoorFor(float minutes)
        {
            float h = minutes / 60f;
            float season = Mathf.Sin(S.day / 28f * Mathf.PI * 2) * 6;
            float t = 15 + season + Mathf.Sin((h - 9) / 24f * Mathf.PI * 2) * 6;
            if (g.events != null)
            {
                if (g.events.Has("heatwave")) t += 10;
                if (g.events.Has("coldsnap")) t -= 14;
            }
            if (S.weather == "rain") t -= 3;
            if (S.weather == "snow") t -= 9;
            return t;
        }

        FurnRT Hvac()
        {
            foreach (var f in g.furniture.items.Values) if (f.def.id == "hvac") return f;
            return null;
        }

        void TickMinute()
        {
            outdoorTemp = OutdoorFor(S.minutes);
            bool dark = Dark;
            currentKW = dark ? 0 : ComputeKW();
            g.eco.kwhToday += currentKW / 60f;
            // indoor temperature: the HVAC keeps it at 21 °C
            var hvac = Hvac();
            hvacBroken = hvac != null && hvac.s.broken;
            bool drift = dark || hvacBroken;
            float target = drift ? outdoorTemp : 21;
            indoorTemp += (target - indoorTemp) * (drift ? 0.01f : 0.05f);
            // area outage countdown
            if (OutageMin > 0)
            {
                OutageMin = OutageMin - 1;
                if (OutageMin <= 0 && !Tripped) Restore("The power is back!");
            }
            // overload trips the main breaker
            if (!Outage && currentKW > CapacityKW() && Util.Chance(0.02f))
            {
                Tripped = true;
                ApplyPower();
                Toasts.Show("Overload! The main breaker tripped. Reset it in the Electrical room.", ToastKind.Bad, 5, "⚡");
                GameAudio.Play("buzz");
            }
            if (Tripped && !S.rooms.Contains("electrical"))
            {
                // no access to the panel: the landlord's electrician fixes it after a while
                OutageMin = Mathf.Max(OutageMin, 1);
                if (Util.Chance(1 / 25f))
                {
                    Tripped = false;
                    OutageMin = 0;
                    g.eco.Spend(40, "repairs");
                    Restore("An electrician reset the breaker ($40).");
                }
            }
            // coolers warm up without power and spoil their products after an hour
            dark = Dark;
            foreach (var f in g.furniture.items.Values)
            {
                if (!f.def.coolTarget.HasValue) continue;
                float tgt = f.def.coolTarget.Value;
                bool working = !f.s.broken && !dark;
                float now = f.s.raw != null && f.s.raw.Has("temp") ? f.s.raw["temp"].F() : tgt;
                float temp = working ? now + (tgt - now) * 0.12f : now + (indoorTemp - now) * 0.02f;
                Interaction.SetRaw(f.s, "temp", System.Math.Round(temp, 2));
                float safe = tgt < -5 ? -10 : tgt + 4.5f;
                if (temp > safe)
                {
                    int warm = Mathf.RoundToInt(Interaction.RawF(f.s, "warmMin")) + 1;
                    Interaction.SetRaw(f.s, "warmMin", warm);
                    if (warm == 60) Spoil(f);
                }
                else if (f.s.raw != null && f.s.raw.Has("warmMin")) Interaction.SetRaw(f.s, "warmMin", 0);
            }
        }

        /// <summary>Temperature of a cooler (°C).</summary>
        public static float TempOf(FurnRT f)
        {
            if (!f.def.coolTarget.HasValue) return 0;
            return f.s.raw != null && f.s.raw.Has("temp") ? f.s.raw["temp"].F() : f.def.coolTarget.Value;
        }

        void Spoil(FurnRT f)
        {
            int n = 0;
            foreach (var sl in f.slots)
            {
                var r = g.shelves.Find(f, sl);
                var st = r != null ? r.Stock : null;
                if (st == null || st.count <= 0) continue;
                g.shelves.Spoil(r);
                n += st.count;
            }
            if (n > 0)
            {
                Toasts.Show($"{n} products in the {f.def.name} spoiled (too warm)! Remove them.", ToastKind.Bad, 5, "🌡");
                GameAudio.Play("alarm", Interaction.FurnBounds(f).center, 0.6f);
            }
        }

        void TickHour(int hour)
        {
            if (S.phase == "prep") return;
            foreach (var f in g.furniture.items.Values)
            {
                if (!f.def.breaks || f.s.broken || !InUse(f)) continue;
                f.s.cond = Mathf.Max(0, f.s.cond - Random.Range(0.6f, 1.8f));
                float p = Mathf.Pow(1 - f.s.cond / 100f, 2) * 0.07f;
                if (S.day > 2 && Util.Chance(p)) BreakDown(f);
            }
        }

        static string MarkerId(FurnRT f) => "broken" + f.s.uid;

        public void BreakDown(FurnRT f)
        {
            f.s.broken = true;
            g.furniture.UpdateGlow(f);
            var center = Interaction.FurnBounds(f).center;
            Toasts.Show($"{f.def.name} broke down! Repair it (hold REPAIR) or hire a technician.", ToastKind.Bad, 5, "🔧");
            GameAudio.Play("buzz", center);
            AddMarker(f);
        }

        void AddMarker(FurnRT f)
        {
            int uid = f.s.uid;
            Markers.Add(MarkerId(f), () =>
            {
                if (!g.furniture.items.TryGetValue(uid, out var rt) || !rt.s.broken || rt.hidden) return null;
                var c = Interaction.FurnBounds(rt).center;
                return new Vector3(c.x, rt.def.sizeH + 0.4f, c.z);
            }, "⚠");
        }

        /// <summary>Called after the player or a technician repaired a piece of furniture.</summary>
        public void Repaired(FurnRT f)
        {
            f.s.broken = false;
            f.s.cond = 100;
            g.furniture.UpdateGlow(f);
            Markers.Remove(MarkerId(f));
        }

        /// <summary>Every frame: keeps the lights in sync (a bought generator, a loaded game).</summary>
        public void Tick() => ApplyPower();

        /// <summary>After loading a game: warning markers over the broken furniture and the lights as saved.</summary>
        public void Load()
        {
            foreach (var f in g.furniture.items.Values) if (f.s.broken) AddMarker(f);
            applied = null;
            ApplyPower();
            var hvac = Hvac();
            hvacBroken = hvac != null && hvac.s.broken;
            outdoorTemp = OutdoorFor(S.minutes);
            indoorTemp = Dark || hvacBroken ? outdoorTemp : 21;
        }

        public void StartOutage(int minutes)
        {
            OutageMin = minutes;
            ApplyPower();
            if (Generator) Toasts.Show("Power outage! The backup generator kicked in.", ToastKind.Info, 4, "🔋");
            else Toasts.Show($"Power outage in the area (~{Mathf.Round(minutes / 60f * 10) / 10} h). Coolers are warming up!", ToastKind.Bad, 5, "⚡");
            GameAudio.Play("buzz");
        }

        public void ResetBreaker()
        {
            if (Tripped)
            {
                Tripped = false;
                if (OutageMin <= 1) OutageMin = 0;
                Restore("Breaker reset. Power restored!");
            }
            else if (OutageMin > 0)
            {
                if (Generator) Restore("Generator running.");
                else Toasts.Show("This is a grid outage. Wait for the power company (or buy a generator).", ToastKind.Info, 4, "⚡");
            }
        }

        void Restore(string msg)
        {
            ApplyPower();
            Toasts.Show(msg, ToastKind.Good, 3, "💡");
            GameAudio.Play("unlock");
        }

        /// <summary>Lights, fridge glows and the store's key light follow the power state.</summary>
        public void ApplyPower()
        {
            bool on = !Dark;
            if (applied == on) return;
            applied = on;
            g.furniture.SetPower(on);
            g.dayNight.powerOn = on;
            g.store.SetPower(on);
        }
    }
}
