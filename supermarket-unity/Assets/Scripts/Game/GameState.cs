// The saved game, same JSON shape as the web version's GameState (game/state.ts), so saves can move between versions.
// The fields the Unity code uses are typed; everything else is kept in `raw` and written back unchanged.
using System.Collections.Generic;
using UnityEngine;

namespace Supermarket
{
    public class Batch { public int n; public float exp; }

    public class SlotStock
    {
        public string pid;
        public int count;
        public List<Batch> batches = new List<Batch>();
    }

    public class FurnState
    {
        public int uid;
        public string id;
        public float x, z, ry;
        public float cond = 100;
        public bool broken;
        public string room;
        public int laneNo;
        public List<SlotStock> slots; // null for furniture without shelves
        /// <summary>Storage rack spots: uid of the box on each spot, 0 = free (null for other furniture).</summary>
        public List<int> rack;
        /// <summary>Checkout: cash collected in the drawer today.</summary>
        public double cash;
        public JNode raw; // other fields (temperature, bake...)
    }

    /// <summary>A box on the floor, on a rack or in the player's hands (also trash bags, litter, flat-pack furniture, pallets).</summary>
    public class BoxState
    {
        public int uid;
        public string pid = "apple";
        public int count;
        public float exp;
        public float x, y, z, ry;
        /// <summary>On a storage rack: furniture uid and spot (rackF 0 = not on a rack).</summary>
        public int rackF, rackSpot;
        public string furn;
        /// <summary>box, trash, furniture, litter or pallet.</summary>
        public string kind = "box";

        public bool OnRack => rackF != 0;
    }

    public class OrderLine { public string pid, fid; public int qty; }

    public class OrderState
    {
        public int uid;
        public List<OrderLine> lines = new List<OrderLine>();
        public int placedDay, etaDay;
        public float placedMin, etaMin;
        public double total;
        /// <summary>pending, arriving or delivered.</summary>
        public string status = "pending";
        public bool express;
        public string wrongItem;
    }

    public class DayStats
    {
        public int day;
        public double revenue, tips, cogs;
        public Dictionary<string, double> expenses = new Dictionary<string, double>();
        public Dictionary<string, double> income = new Dictionary<string, double>();
        public int customers, served, walkouts, itemsSold;
        public float satSum;
        public int satCount;
        public Dictionary<string, double> sold = new Dictionary<string, double>();
        public float xp;

        public static DayStats New(int day) => new DayStats { day = day };

        public static DayStats FromJson(JNode j)
        {
            var d = new DayStats
            {
                day = j["day"].I(1), revenue = j["revenue"].D(), tips = j["tips"].D(), cogs = j["cogs"].D(),
                customers = j["customers"].I(), served = j["served"].I(), walkouts = j["walkouts"].I(), itemsSold = j["itemsSold"].I(),
                satSum = j["satSum"].F(), satCount = j["satCount"].I(), xp = j["xp"].F(),
            };
            GameState.ReadMap(j["expenses"], d.expenses);
            GameState.ReadMap(j["income"], d.income);
            GameState.ReadMap(j["sold"], d.sold);
            return d;
        }

        public JNode ToJson() => JNode.Obj()
            .Set("day", JNode.Of(day)).Set("revenue", JNode.Of(Util.R2(revenue))).Set("tips", JNode.Of(Util.R2(tips))).Set("cogs", JNode.Of(Util.R2(cogs)))
            .Set("expenses", GameState.MapJson(expenses)).Set("income", GameState.MapJson(income))
            .Set("customers", JNode.Of(customers)).Set("served", JNode.Of(served)).Set("walkouts", JNode.Of(walkouts)).Set("itemsSold", JNode.Of(itemsSold))
            .Set("satSum", JNode.Of(satSum)).Set("satCount", JNode.Of(satCount)).Set("sold", GameState.MapJson(sold)).Set("xp", JNode.Of(xp));
    }

    public class Totals { public double revenue; public int customers, itemsSold, days; }

    public class PlayerPose
    {
        public float x, y, z, yaw, pitch;
        /// <summary>Uid of the carried box (0 = nothing).</summary>
        public int carry;
        /// <summary>none or mop.</summary>
        public string tool = "none";
    }

    public class GameState
    {
        public const int SAVE_VERSION = 1;
        public int version = SAVE_VERSION;
        public double created;
        public string storeName = "SuperMart";
        public double money = 400, loan;
        public int level = 1, day = 1;
        public float xp;
        public float minutes = 480;
        public bool open;
        /// <summary>prep, open, closing or night.</summary>
        public string phase = "prep";
        public int openHour = 8, closeHour = 22;
        public List<string> plots = new List<string>();
        public List<string> rooms = new List<string>();
        public List<string> licenses = new List<string>();
        public List<string> upgrades = new List<string>();
        public Dictionary<string, float> prices = new Dictionary<string, float>();
        public Dictionary<string, float> promos = new Dictionary<string, float>();
        public List<FurnState> furniture = new List<FurnState>();
        public List<BoxState> boxes = new List<BoxState>();
        public List<OrderState> orders = new List<OrderState>();
        public float reputation = 3;
        public DayStats today = DayStats.New(1);
        public List<DayStats> history = new List<DayStats>();
        public float energy = 100;
        public int tutorial;
        public bool tutorialDone;
        public string weather = "sunny";
        public PlayerPose player = new PlayerPose();
        public double playtime;
        public Totals totals = new Totals();
        public int negativeDays;
        public float lastAdMin;
        public int nextUid = 1;
        public Dictionary<string, double> stats = new Dictionary<string, double>();
        public JNode raw = JNode.Obj();

        public bool Has(List<string> list, string id) => list.Contains(id);
        public bool HasUpgrade(string id) => upgrades.Contains(id);
        public float Stat(string key) => stats.TryGetValue(key, out var v) ? (float)v : 0;
        public void AddStat(string key, double v) => stats[key] = (stats.TryGetValue(key, out var o) ? o : 0) + v;

        public static GameState FromJson(JNode j)
        {
            var s = new GameState { raw = j };
            s.version = j["version"].I(SAVE_VERSION);
            s.created = j["created"].D();
            s.storeName = j["storeName"].S("SuperMart");
            s.money = j["money"].D(400);
            s.loan = j["loan"].D();
            s.level = j["level"].I(1);
            s.xp = j["xp"].F();
            s.day = j["day"].I(1);
            s.minutes = j["minutes"].F(480);
            s.open = j["open"].B();
            s.phase = j["phase"].S("prep");
            s.openHour = j["openHour"].I(8);
            s.closeHour = j["closeHour"].I(22);
            s.plots = new List<string>(j["plots"].Strings());
            s.rooms = new List<string>(j["rooms"].Strings());
            s.licenses = new List<string>(j["licenses"].Strings());
            s.upgrades = new List<string>(j["upgrades"].Strings());
            foreach (var kv in j["prices"].Pairs) s.prices[kv.Key] = kv.Value.F();
            foreach (var kv in j["promos"].Pairs) s.promos[kv.Key] = kv.Value.F();
            foreach (var f in j["furniture"].Items) s.furniture.Add(ReadFurniture(f));
            foreach (var b in j["boxes"].Items) s.boxes.Add(ReadBox(b));
            foreach (var o in j["orders"].Items) s.orders.Add(ReadOrder(o));
            s.reputation = j["reputation"].F(3);
            s.today = j["today"].kind == JNode.Kind.Object ? DayStats.FromJson(j["today"]) : DayStats.New(s.day);
            foreach (var h in j["history"].Items) s.history.Add(DayStats.FromJson(h));
            s.energy = j["energy"].F(100);
            s.tutorial = j["tutorial"].I();
            s.tutorialDone = j["tutorialDone"].B();
            s.weather = j["weather"].S("sunny");
            var p = j["player"];
            s.player = new PlayerPose
            {
                x = p["x"].F(6.5f), y = p["y"].F(), z = p["z"].F(3.6f), yaw = p["yaw"].F(), pitch = p["pitch"].F(),
                carry = p["carry"].I(), tool = p["tool"].S("none"),
            };
            s.playtime = j["playtime"].D();
            var t = j["totals"];
            s.totals = new Totals { revenue = t["revenue"].D(), customers = t["customers"].I(), itemsSold = t["itemsSold"].I(), days = t["days"].I() };
            s.negativeDays = j["negativeDays"].I();
            s.lastAdMin = j["lastAdMin"].F();
            s.nextUid = j["nextUid"].I(1);
            ReadMap(j["stats"], s.stats);
            // ids must stay unique even if nextUid is missing or stale
            int maxUid = 0;
            foreach (var f in s.furniture) maxUid = Mathf.Max(maxUid, f.uid);
            foreach (var b in s.boxes) maxUid = Mathf.Max(maxUid, b.uid);
            foreach (var o in s.orders) maxUid = Mathf.Max(maxUid, o.uid);
            if (s.nextUid <= maxUid) s.nextUid = maxUid + 1;
            return s;
        }

        static FurnState ReadFurniture(JNode f)
        {
            var fs = new FurnState
            {
                uid = f["uid"].I(), id = f["id"].S(), x = f["x"].F(), z = f["z"].F(), ry = f["ry"].F(),
                cond = f["cond"].F(100), broken = f["broken"].B(), room = f["room"].S(), laneNo = f["laneNo"].I(), raw = f,
                cash = f["cash"].D(),
            };
            if (f.Has("slots"))
            {
                fs.slots = new List<SlotStock>();
                foreach (var sl in f["slots"].Items)
                {
                    var st = new SlotStock { pid = sl["pid"].S(), count = sl["count"].I() };
                    foreach (var b in sl["batches"].Items) st.batches.Add(new Batch { n = b["n"].I(), exp = b["exp"].F() });
                    fs.slots.Add(st);
                }
            }
            if (f.Has("rack"))
            {
                fs.rack = new List<int>();
                foreach (var r in f["rack"].Items) fs.rack.Add(r.I());
            }
            return fs;
        }

        static BoxState ReadBox(JNode b)
        {
            var bs = new BoxState
            {
                uid = b["uid"].I(), pid = b["pid"].S("apple"), count = b["count"].I(), exp = b["exp"].F(),
                x = b["x"].F(), y = b["y"].F(), z = b["z"].F(), ry = b["ry"].F(), furn = b["furn"].S(), kind = b["kind"].S("box"),
            };
            var r = b["rack"];
            if (r.kind == JNode.Kind.Object) { bs.rackF = r["f"].I(); bs.rackSpot = r["spot"].I(); }
            return bs;
        }

        static OrderState ReadOrder(JNode o)
        {
            var os = new OrderState
            {
                uid = o["uid"].I(), placedDay = o["placedDay"].I(), placedMin = o["placedMin"].F(), etaDay = o["etaDay"].I(), etaMin = o["etaMin"].F(),
                total = o["total"].D(), status = o["status"].S("pending"), express = o["express"].B(), wrongItem = o["wrongItem"].S(),
            };
            foreach (var l in o["lines"].Items) os.lines.Add(new OrderLine { pid = l["pid"].S(), fid = l["fid"].S(), qty = l["qty"].I(1) });
            return os;
        }

        public static void ReadMap(JNode j, Dictionary<string, double> into)
        {
            foreach (var kv in j.Pairs) into[kv.Key] = kv.Value.D();
        }

        public static JNode MapJson(Dictionary<string, double> m)
        {
            var o = JNode.Obj();
            foreach (var kv in m) o.Set(kv.Key, JNode.Of(kv.Value));
            return o;
        }

        static JNode Strs(List<string> l)
        {
            var a = JNode.Arr();
            foreach (var x in l) a.Add(JNode.Of(x));
            return a;
        }

        static JNode R2(double v) => JNode.Of(Util.R2(v));

        /// <summary>The full save as JSON (web-compatible).</summary>
        public JNode ToJson()
        {
            var j = raw ?? JNode.Obj();
            j.Set("version", JNode.Of(version)).Set("created", JNode.Of(created))
             .Set("storeName", JNode.Of(storeName)).Set("money", R2(money)).Set("loan", R2(loan)).Set("level", JNode.Of(level))
             .Set("xp", JNode.Of(xp)).Set("day", JNode.Of(day)).Set("minutes", JNode.Of(minutes)).Set("open", JNode.Of(open))
             .Set("phase", JNode.Of(phase)).Set("openHour", JNode.Of(openHour)).Set("closeHour", JNode.Of(closeHour))
             .Set("plots", Strs(plots)).Set("rooms", Strs(rooms)).Set("licenses", Strs(licenses)).Set("upgrades", Strs(upgrades))
             .Set("reputation", JNode.Of(reputation)).Set("energy", JNode.Of(energy)).Set("tutorial", JNode.Of(tutorial))
             .Set("tutorialDone", JNode.Of(tutorialDone)).Set("weather", JNode.Of(weather)).Set("playtime", JNode.Of(System.Math.Round(playtime, 1)))
             .Set("negativeDays", JNode.Of(negativeDays)).Set("lastAdMin", JNode.Of(lastAdMin))
             .Set("nextUid", JNode.Of(nextUid));
            var pr = JNode.Obj();
            foreach (var kv in prices) pr.Set(kv.Key, JNode.Of(System.Math.Round(kv.Value, 2)));
            j.Set("prices", pr);
            var pm = JNode.Obj();
            foreach (var kv in promos) pm.Set(kv.Key, JNode.Of(kv.Value));
            j.Set("promos", pm);

            var fa = JNode.Arr();
            foreach (var f in furniture)
            {
                var o = f.raw ?? JNode.Obj();
                o.Set("uid", JNode.Of(f.uid)).Set("id", JNode.Of(f.id)).Set("x", JNode.Of(f.x)).Set("z", JNode.Of(f.z)).Set("ry", JNode.Of(f.ry))
                 .Set("cond", JNode.Of(f.cond)).Set("broken", JNode.Of(f.broken));
                if (f.room != null) o.Set("room", JNode.Of(f.room));
                if (f.laneNo != 0) o.Set("laneNo", JNode.Of(f.laneNo));
                if (f.cash != 0 || o.Has("cash")) o.Set("cash", R2(f.cash));
                if (f.slots != null)
                {
                    var sa = JNode.Arr();
                    foreach (var sl in f.slots)
                    {
                        var ba = JNode.Arr();
                        foreach (var b in sl.batches) ba.Add(JNode.Obj().Set("n", JNode.Of(b.n)).Set("exp", JNode.Of(b.exp)));
                        sa.Add(JNode.Obj().Set("pid", JNode.Of(sl.pid)).Set("count", JNode.Of(sl.count)).Set("batches", ba));
                    }
                    o.Set("slots", sa);
                }
                if (f.rack != null)
                {
                    var ra = JNode.Arr();
                    foreach (var r in f.rack) ra.Add(JNode.Of(r));
                    o.Set("rack", ra);
                }
                fa.Add(o);
            }
            j.Set("furniture", fa);

            var bx = JNode.Arr();
            foreach (var b in boxes)
            {
                var o = JNode.Obj().Set("uid", JNode.Of(b.uid)).Set("pid", JNode.Of(b.pid)).Set("count", JNode.Of(b.count)).Set("exp", JNode.Of(b.exp))
                    .Set("x", JNode.Of(System.Math.Round(b.x, 2))).Set("y", JNode.Of(System.Math.Round(b.y, 2))).Set("z", JNode.Of(System.Math.Round(b.z, 2)))
                    .Set("ry", JNode.Of(System.Math.Round(b.ry, 2))).Set("kind", JNode.Of(b.kind));
                o.Set("rack", b.OnRack ? JNode.Obj().Set("f", JNode.Of(b.rackF)).Set("spot", JNode.Of(b.rackSpot)) : JNode.NullNode);
                if (b.furn != null) o.Set("furn", JNode.Of(b.furn));
                bx.Add(o);
            }
            j.Set("boxes", bx);

            var oa = JNode.Arr();
            foreach (var o in orders)
            {
                var la = JNode.Arr();
                foreach (var l in o.lines)
                {
                    var lj = JNode.Obj().Set("qty", JNode.Of(l.qty));
                    if (l.pid != null) lj.Set("pid", JNode.Of(l.pid));
                    if (l.fid != null) lj.Set("fid", JNode.Of(l.fid));
                    la.Add(lj);
                }
                var oj = JNode.Obj().Set("uid", JNode.Of(o.uid)).Set("lines", la).Set("placedDay", JNode.Of(o.placedDay)).Set("placedMin", JNode.Of(o.placedMin))
                    .Set("etaDay", JNode.Of(o.etaDay)).Set("etaMin", JNode.Of(o.etaMin)).Set("total", R2(o.total)).Set("status", JNode.Of(o.status))
                    .Set("express", JNode.Of(o.express));
                if (o.wrongItem != null) oj.Set("wrongItem", JNode.Of(o.wrongItem));
                oa.Add(oj);
            }
            j.Set("orders", oa);

            j.Set("today", today.ToJson());
            var ha = JNode.Arr();
            foreach (var h in history) ha.Add(h.ToJson());
            j.Set("history", ha);
            j.Set("totals", JNode.Obj().Set("revenue", R2(totals.revenue)).Set("customers", JNode.Of(totals.customers))
                .Set("itemsSold", JNode.Of(totals.itemsSold)).Set("days", JNode.Of(totals.days)));
            j.Set("stats", MapJson(stats));

            var p = j["player"].kind == JNode.Kind.Object ? j["player"] : JNode.Obj();
            p.Set("x", JNode.Of(System.Math.Round(player.x, 2))).Set("y", JNode.Of(0)).Set("z", JNode.Of(System.Math.Round(player.z, 2)))
             .Set("yaw", JNode.Of(System.Math.Round(player.yaw, 2))).Set("pitch", JNode.Of(System.Math.Round(player.pitch, 2)))
             .Set("carry", player.carry != 0 ? JNode.Of(player.carry) : JNode.NullNode).Set("tool", JNode.Of(player.tool ?? "none"));
            j.Set("player", p);
            return j;
        }

        /// <summary>A new game, exactly like the web version's createNewGame().</summary>
        public static GameState NewGame(string storeName)
        {
            var copy = JNode.Parse(Data.startState.ToString());
            var s = FromJson(copy);
            s.storeName = string.IsNullOrEmpty(storeName) ? "SuperMart" : storeName;
            s.created = (System.DateTime.UtcNow - new System.DateTime(1970, 1, 1)).TotalMilliseconds;
            s.today = DayStats.New(s.day);
            return s;
        }

        // ------------------------------------------------------------------ clock helpers
        public int Hour => Mathf.FloorToInt(minutes / 60f) % 24;
        public string ClockText => $"{Hour:00}:{Mathf.FloorToInt(minutes % 60):00}";
        public string Weekday => Util.Weekday(day);
        public bool IsWeekend => (day - 1) % 7 >= 5;
    }
}
