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
        public JNode raw; // other fields (temperature, rack, cash, bake...)
    }

    public class PlayerPose { public float x, y, z, yaw, pitch; }

    public class GameState
    {
        public string storeName = "SuperMart";
        public float money = 400;
        public int level = 1, xp, day = 1;
        public float minutes = 480;
        public bool open;
        public string phase = "prep";
        public int openHour = 8, closeHour = 22;
        public List<string> plots = new List<string>();
        public List<string> rooms = new List<string>();
        public List<string> licenses = new List<string>();
        public List<string> upgrades = new List<string>();
        public Dictionary<string, float> prices = new Dictionary<string, float>();
        public List<FurnState> furniture = new List<FurnState>();
        public PlayerPose player = new PlayerPose();
        public int nextUid = 1;
        public string weather = "sunny";
        public JNode raw = JNode.Obj();

        public static GameState FromJson(JNode j)
        {
            var s = new GameState { raw = j };
            s.storeName = j["storeName"].S("SuperMart");
            s.money = j["money"].F(400);
            s.level = j["level"].I(1);
            s.xp = j["xp"].I();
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
            foreach (var f in j["furniture"].Items) s.furniture.Add(ReadFurniture(f));
            var p = j["player"];
            s.player = new PlayerPose { x = p["x"].F(6.5f), y = p["y"].F(), z = p["z"].F(3.6f), yaw = p["yaw"].F(), pitch = p["pitch"].F() };
            s.nextUid = j["nextUid"].I(1);
            s.weather = j["weather"].S("sunny");
            return s;
        }

        static FurnState ReadFurniture(JNode f)
        {
            var fs = new FurnState
            {
                uid = f["uid"].I(), id = f["id"].S(), x = f["x"].F(), z = f["z"].F(), ry = f["ry"].F(),
                cond = f["cond"].F(100), broken = f["broken"].B(), room = f["room"].S(), laneNo = f["laneNo"].I(), raw = f,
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
            return fs;
        }

        static JNode Strs(List<string> l)
        {
            var a = JNode.Arr();
            foreach (var x in l) a.Add(JNode.Of(x));
            return a;
        }

        /// <summary>The full save as JSON (web-compatible).</summary>
        public JNode ToJson()
        {
            var j = raw ?? JNode.Obj();
            j.Set("storeName", JNode.Of(storeName)).Set("money", JNode.Of(System.Math.Round(money * 100) / 100)).Set("level", JNode.Of(level))
             .Set("xp", JNode.Of(xp)).Set("day", JNode.Of(day)).Set("minutes", JNode.Of(minutes)).Set("open", JNode.Of(open))
             .Set("phase", JNode.Of(phase)).Set("openHour", JNode.Of(openHour)).Set("closeHour", JNode.Of(closeHour))
             .Set("plots", Strs(plots)).Set("rooms", Strs(rooms)).Set("licenses", Strs(licenses)).Set("upgrades", Strs(upgrades))
             .Set("nextUid", JNode.Of(nextUid)).Set("weather", JNode.Of(weather));
            var pr = JNode.Obj();
            foreach (var kv in prices) pr.Set(kv.Key, JNode.Of(kv.Value));
            j.Set("prices", pr);
            var fa = JNode.Arr();
            foreach (var f in furniture)
            {
                var o = f.raw ?? JNode.Obj();
                o.Set("uid", JNode.Of(f.uid)).Set("id", JNode.Of(f.id)).Set("x", JNode.Of(f.x)).Set("z", JNode.Of(f.z)).Set("ry", JNode.Of(f.ry))
                 .Set("cond", JNode.Of(f.cond)).Set("broken", JNode.Of(f.broken));
                if (f.room != null) o.Set("room", JNode.Of(f.room));
                if (f.laneNo != 0) o.Set("laneNo", JNode.Of(f.laneNo));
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
                fa.Add(o);
            }
            j.Set("furniture", fa);
            var p = j["player"].kind == JNode.Kind.Object ? j["player"] : JNode.Obj();
            p.Set("x", JNode.Of(player.x)).Set("y", JNode.Of(player.y)).Set("z", JNode.Of(player.z)).Set("yaw", JNode.Of(player.yaw)).Set("pitch", JNode.Of(player.pitch));
            j.Set("player", p);
            return j;
        }

        /// <summary>A new game, exactly like the web version's createNewGame().</summary>
        public static GameState NewGame(string storeName)
        {
            var copy = JNode.Parse(Data.startState.ToString());
            var s = FromJson(copy);
            s.storeName = string.IsNullOrEmpty(storeName) ? "SuperMart" : storeName;
            return s;
        }

        // ------------------------------------------------------------------ clock helpers
        public int Hour => Mathf.FloorToInt(minutes / 60f) % 24;
        public string ClockText => $"{Hour:00}:{Mathf.FloorToInt(minutes % 60):00}";
    }
}
