// The store's own announcements from the ceiling speakers, like in a real supermarket: every few minutes a soft
// three-note chime and a friendly recorded voice (fresh fruit has arrived, bread from the bakery, today's offers,
// closing time...). They play only while the store is open and the player is inside, never two at once, and the
// music dips under the voice. What is announced fits the store: the bakery only with an oven or a bread rack, the
// freezers only with freezers, the team only with staff. A welcome when the doors open, "closing soon" near the end
// of the day. The voices are clips in Resources/Announcements (made by Tools/Audio/make_announcements.ps1); a missing
// clip is skipped. The setting STORE ANNOUNCEMENTS turns them off.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Supermarket
{
    public static class Announcer
    {
        /// <summary>The setting STORE ANNOUNCEMENTS.</summary>
        public static bool enabled = true;

        /// <summary>The everyday announcements (clip names) and when each one makes sense.</summary>
        static readonly (string id, Func<GameRoot, bool> when)[] Lines =
        {
            ("fruit", g => Has(g, "fruit_rack", "produce_table")),
            ("bakery", g => Has(g, "bakery_oven", "bread_rack")),
            ("frozen", g => Has(g, "freezer_chest", "freezer_glass")),
            ("dairy", g => Has(g, "fridge_1", "fridge_2", "dairy_open")),
            ("offers", g => true),
            ("snacks", g => true),
            ("bags", g => true),
            ("thanks", g => true),
            ("staff", g => g.staff != null && g.staff.list.Count > 0),
            ("checkouts", g => Registers(g) >= 2 && g.customers != null && g.customers.InStore >= 6),
            ("cleanup", g => g.cleaning != null && g.cleaning.spills.Count > 0),
            ("christmas", g => Season.Current() == "christmas"),
        };

        static GameState seen;
        static bool wasOpen;
        static float wait = 45, nextAt;
        static int closingDay = -1;
        static string next;
        static readonly List<string> recent = new List<string>();

        /// <summary>Every frame, from the game's audio update.</summary>
        public static void Tick(GameRoot g, bool outside)
        {
            var S = g.state;
            if (S == null) return;
            if (S != seen)
            {
                // a game was started or loaded: no welcome for a store that is already open
                seen = S;
                wasOpen = S.open;
                next = null;
                wait = 45;
            }
            if (S.open && !wasOpen) Special("welcome", 3);
            wasOpen = S.open;
            if (!S.open) { next = null; return; }
            int close = S.closeHour * 60;
            if (S.day != closingDay && S.minutes >= close - 30 && S.minutes < close - 5)
            {
                closingDay = S.day;
                Special("closing", 1);
            }
            // a welcome or a closing call that could not be played in time is dropped
            if (next != null && Time.unscaledTime - nextAt > 40) next = null;
            if (!enabled || Time.timeScale <= 0 || outside || GameAudio.Announcing) return;
            if ((wait -= Time.unscaledDeltaTime) > 0) return;
            string id = next ?? Pick(g);
            next = null;
            wait = UnityEngine.Random.Range(150f, 230f);
            if (id != null && GameAudio.Announce(id))
            {
                recent.Add(id);
                if (recent.Count > 5) recent.RemoveAt(0);
            }
        }

        static void Special(string id, float inSeconds)
        {
            next = id;
            nextAt = Time.unscaledTime;
            wait = Mathf.Min(wait, inSeconds);
        }

        static string Pick(GameRoot g)
        {
            var list = new List<string>();
            foreach (var l in Lines)
                if (!recent.Contains(l.id) && l.when(g)) list.Add(l.id);
            return list.Count > 0 ? list[UnityEngine.Random.Range(0, list.Count)] : null;
        }

        static bool Has(GameRoot g, params string[] ids)
        {
            if (g.furniture == null) return false;
            foreach (var f in g.furniture.items.Values)
                if (!f.hidden && Array.IndexOf(ids, f.def.id) >= 0) return true;
            return false;
        }

        static int Registers(GameRoot g)
        {
            int n = 0;
            if (g.furniture == null) return 0;
            foreach (var f in g.furniture.items.Values)
                if (!f.hidden && (f.def.interact == "checkout" || f.def.interact == "selfcheckout")) n++;
            return n;
        }
    }
}
