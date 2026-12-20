// Marketing campaigns (port of game/Marketing.ts): pay once, get more customers for a few days.
// Saved like in the web version: "campaigns" [{id, untilDay}] and "marketing" (the combined traffic boost).
using System.Collections.Generic;
using UnityEngine;

namespace Supermarket
{
    public class CampaignDef
    {
        public string id, name, icon, desc;
        public int level, cost, days;
        /// <summary>Extra customer traffic, e.g. 0.25 = +25 %.</summary>
        public float boost;
    }

    public static class Marketing
    {
        public static readonly CampaignDef[] Campaigns =
        {
            new CampaignDef { id = "leaflets", name = "Leaflets in mailboxes", icon = "📬", level = 2, cost = 60, days = 1, boost = 0.15f, desc = "Neighbours find your weekly offers in their mailbox." },
            new CampaignDef { id = "newspaper", name = "Local newspaper ad", icon = "📰", level = 5, cost = 180, days = 2, boost = 0.25f, desc = "A half-page ad in the town paper." },
            new CampaignDef { id = "radio", name = "Radio commercial", icon = "📻", level = 10, cost = 450, days = 2, boost = 0.35f, desc = "A catchy jingle on the local radio station." },
            new CampaignDef { id = "social", name = "Social media campaign", icon = "📱", level = 15, cost = 700, days = 3, boost = 0.3f, desc = "Targeted posts to people living nearby." },
            new CampaignDef { id = "billboard", name = "Street billboard", icon = "🪧", level = 22, cost = 1200, days = 6, boost = 0.25f, desc = "A big billboard on the main road for almost a week." },
            new CampaignDef { id = "influencer", name = "Food influencer visit", icon = "🤳", level = 35, cost = 2400, days = 1, boost = 0.8f, desc = "A famous food blogger shows your store to thousands of fans." },
            new CampaignDef { id = "tv", name = "TV commercial", icon = "📺", level = 60, cost = 6000, days = 4, boost = 0.6f, desc = "A prime-time TV spot across the whole region." },
        };

        /// <summary>The combined boost is capped so the store does not drown in customers.</summary>
        const float MAX_BOOST = 1.2f;

        public static CampaignDef Def(string id)
        {
            foreach (var c in Campaigns) if (c.id == id) return c;
            return null;
        }

        /// <summary>Running campaigns (id, last day).</summary>
        public static List<(string id, int untilDay)> Active(GameState s)
        {
            var o = new List<(string, int)>();
            foreach (var c in s.raw["campaigns"].Items)
            {
                string id = c["id"].S();
                int until = c["untilDay"].I();
                if (until >= s.day && Def(id) != null) o.Add((id, until));
            }
            return o;
        }

        static void Store(GameState s, List<(string id, int untilDay)> list)
        {
            var arr = JNode.Arr();
            float b = 0;
            foreach (var c in list)
            {
                arr.Add(JNode.Obj().Set("id", JNode.Of(c.id)).Set("untilDay", JNode.Of(c.untilDay)));
                b += Def(c.id).boost;
            }
            s.raw.Set("campaigns", arr);
            s.raw.Set("marketing", JNode.Of(System.Math.Round(Mathf.Min(MAX_BOOST, b), 3)));
        }

        /// <summary>Drops finished campaigns and updates the traffic boost the customer spawner uses (each new day).</summary>
        public static void Recompute(GameState s) => Store(s, Active(s));

        /// <summary>Extra customers from all running campaigns (0.25 = +25 %).</summary>
        public static float Boost(GameState s) => s.raw["marketing"].F();

        public static int DaysLeft(GameState s, string id)
        {
            foreach (var c in Active(s)) if (c.id == id) return c.untilDay - s.day + 1;
            return 0;
        }

        public static bool BillboardRunning(GameState s)
        {
            foreach (var c in Active(s)) if (c.id == "billboard") return true;
            return false;
        }

        /// <summary>Launches (or extends) a campaign. Returns true when paid.</summary>
        public static bool Launch(GameRoot g, string id)
        {
            var s = g.state;
            var def = Def(id);
            if (def == null) return false;
            if (s.level < def.level)
            {
                Toasts.Show($"{def.name} unlocks at level {def.level}", ToastKind.Bad, 3, "🔒");
                GameAudio.Play("error");
                return false;
            }
            if (!g.eco.Pay(def.cost, "marketing")) return false;
            var list = Active(s);
            int i = list.FindIndex(c => c.id == id);
            if (i >= 0) list[i] = (id, list[i].untilDay + def.days);
            else
            {
                // launched after closing time it runs from tomorrow morning
                int start = s.phase == "closing" || s.phase == "night" ? s.day + 1 : s.day;
                list.Add((id, start + def.days - 1));
            }
            Store(s, list);
            g.RefreshMarketingVisuals();
            GameAudio.Play("unlock");
            int left = DaysLeft(s, id);
            Toasts.Show($"{def.name} is running for {left} day{(left > 1 ? "s" : "")}: +{Mathf.RoundToInt(def.boost * 100)}% customers! ({Util.Money(def.cost, 0)})", ToastKind.Good, 4.5f, "📣");
            return true;
        }
    }
}
