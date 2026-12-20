// Game data exported from the web version (Resources/WebExport/data.json), as typed C# objects.
// Everything here is in WEB coordinates: x right, y up, store front at z = 0, store interior at z < 0.
// Use WS.U(...) / WS.Yaw(...) to place things in Unity.
using System.Collections.Generic;
using UnityEngine;

namespace Supermarket
{
    public class ProductDef
    {
        public string id, name, category, shape, color, color2, label, icon, season;
        public string[] display;
        public float w, h, d; // dims in meters
        public float cost, price, popularity;
        public int perBox, level, shelfLife;
    }

    public class CategoryDef
    {
        public string id, name, aisle, color;
        /// <summary>License needed to sell this category (null name = always allowed).</summary>
        public string licenseName;
        public int licenseLevel, licenseCost;
        public bool NeedsLicense => !string.IsNullOrEmpty(licenseName);
    }

    public class SlotDef
    {
        public float x, y, z, ry, tilt, w, d, h;
        public string kind, layout;
    }

    public class FurnDef
    {
        public string id, name, desc, cat, placement, interact, icon, poster, season;
        public float price, power, beauty, frontClear;
        public float? coolTarget;
        public int level;
        public float sizeW, sizeD, sizeH; // size = [w (x), d (z), h]
        public SlotDef[] slots = new SlotDef[0];
        public Vector3[] rackSpots = new Vector3[0];
        public bool breaks;
    }

    public class DoorDef
    {
        public string id, room, axis, kind, label;
        public float x, z, w, h;
        public int[] plot; // null when always present
    }

    public class RoomDef
    {
        public string id, name, requires, floor, wall, band, desc;
        public float x0, z0, x1, z1, height; // rect in web coordinates (z0 < z1 <= 0)
        public int level, cost;
        public int[] requiresPlot;
        public bool isPublic;
    }

    public class WallDef { public Vector2 a, b; public float h; }
    public class PropDef { public string room, id; public float x, z, ry; }
    public class ExpansionDef { public List<Vector2Int> plots = new List<Vector2Int>(); public int level, cost; }

    public class LayoutDef
    {
        public float PLOT = 8, SALES_H = 4.4f, BLD_H = 5.2f, ROOM_H = 3f, WALL_T = 0.3f, FLOOR_Y = 0.02f;
        public int COLS = 8, ROWS = 4;
        /// <summary>Store sizes (Corner Shop .. Mega Hypermarket): the plots each one needs, and its name.</summary>
        public int[] tierPlots = { 2, 4, 8, 14, 20, 32 };
        public string[] tierNames = { "Corner Shop", "Small Supermarket", "Medium Supermarket", "Large Supermarket", "Hypermarket", "Mega Hypermarket" };

        /// <summary>The store size index (0 = Corner Shop) for a number of owned plots.</summary>
        public int TierFor(int plotCount)
        {
            int t = 0;
            for (int i = 0; i < tierPlots.Length; i++) if (plotCount >= tierPlots[i]) t = i;
            return t;
        }

        public string TierName(int plotCount) => tierNames[Mathf.Clamp(TierFor(plotCount), 0, tierNames.Length - 1)];
        public List<Vector2Int> startPlots = new List<Vector2Int>();
        public int[] entranceCols;
        public List<ExpansionDef> expansions = new List<ExpansionDef>();
        public List<RoomDef> rooms = new List<RoomDef>();
        public List<DoorDef> doors = new List<DoorDef>();
        public List<WallDef> bohWalls = new List<WallDef>();
        public List<PropDef> roomProps = new List<PropDef>();
        public List<PropDef> alwaysProps = new List<PropDef>();
        public Vector2 deliverySpot, truckStop;
        public float sidewalkSpawnZ;

        public RoomDef Room(string id) => rooms.Find(r => r.id == id);
    }

    public class StreetDef { public float sidewalkZ0, sidewalkZ1, roadZ0, roadZ1, farWalkZ1, roadY, laneNear, laneFar; }

    public static class Data
    {
        public static List<ProductDef> products = new List<ProductDef>();
        public static Dictionary<string, ProductDef> productMap = new Dictionary<string, ProductDef>();
        public static List<CategoryDef> categories = new List<CategoryDef>();
        public static Dictionary<string, CategoryDef> categoryMap = new Dictionary<string, CategoryDef>();
        public static List<FurnDef> furniture = new List<FurnDef>();
        public static Dictionary<string, FurnDef> furnMap = new Dictionary<string, FurnDef>();
        public static LayoutDef layout = new LayoutDef();
        public static StreetDef street = new StreetDef();
        public static Vector2 checkoutCashier, checkoutPay, checkoutQueue0;
        public static int maxLevel = 500;
        public static int[] xpToNext = new int[0];
        public static int[] levelReward = new int[0];
        public static JNode config, ads, roles, names, reviews, upgrades, titles, startState, atlas;
        public static bool loaded;

        public static float Cfg(string key, float def = 0) => config != null ? config[key].F(def) : def;

        public static void Load()
        {
            if (loaded) return;
            var ta = Resources.Load<TextAsset>("WebExport/data");
            if (ta == null)
            {
                Debug.LogError("Supermarket: Resources/WebExport/data.json is missing. Run tools/export-unity.mjs in supermarket-simulator.");
                return;
            }
            var root = JNode.Parse(ta.text);

            foreach (var p in root["products"].Items)
            {
                var dims = p["dims"].Floats();
                var pd = new ProductDef
                {
                    id = p["id"].S(), name = p["name"].S(), category = p["category"].S(), shape = p["shape"].S(),
                    color = p["color"].S(), color2 = p["color2"].S(), label = p["label"].S(), icon = p["icon"].S(), season = p["season"].S(),
                    display = p["display"].Strings(),
                    w = dims.Length > 0 ? dims[0] : 0.1f, h = dims.Length > 1 ? dims[1] : 0.1f, d = dims.Length > 2 ? dims[2] : 0.1f,
                    cost = p["cost"].F(), price = p["price"].F(), popularity = p["popularity"].F(1),
                    perBox = p["perBox"].I(12), level = p["level"].I(1), shelfLife = p["shelfLife"].I(0),
                };
                products.Add(pd);
                productMap[pd.id] = pd;
            }
            foreach (var c in root["categories"].Items)
            {
                var lic = c["license"];
                var cd = new CategoryDef
                {
                    id = c["id"].S(), name = c["name"].S(), aisle = c["aisle"].S(), color = c["color"].S(),
                    licenseName = lic["name"].S(), licenseLevel = lic["level"].I(), licenseCost = lic["cost"].I(),
                };
                categories.Add(cd);
                categoryMap[cd.id] = cd;
            }

            foreach (var f in root["furniture"].Items)
            {
                var size = f["size"].Floats();
                var fd = new FurnDef
                {
                    id = f["id"].S(), name = f["name"].S(), desc = f["desc"].S(), cat = f["cat"].S(), placement = f["placement"].S(),
                    interact = f["interact"].S(), icon = f["icon"].S(), poster = f["poster"].S(), season = f["season"].S(),
                    price = f["price"].F(), power = f["power"].F(), beauty = f["beauty"].F(), frontClear = f["frontClear"].F(),
                    coolTarget = f.Has("coolTarget") ? f["coolTarget"].F() : (float?)null,
                    level = f["level"].I(1), breaks = f["breaks"].B(),
                    sizeW = size.Length > 0 ? size[0] : 1, sizeD = size.Length > 1 ? size[1] : 1, sizeH = size.Length > 2 ? size[2] : 1,
                };
                var slots = new List<SlotDef>();
                foreach (var s in f["slots"].Items)
                    slots.Add(new SlotDef
                    {
                        x = s["x"].F(), y = s["y"].F(), z = s["z"].F(), ry = s["ry"].F(), tilt = s["tilt"].F(),
                        w = s["w"].F(), d = s["d"].F(), h = s["h"].F(), kind = s["kind"].S(), layout = s["layout"].S("upright"),
                    });
                fd.slots = slots.ToArray();
                var racks = new List<Vector3>();
                foreach (var r in f["rackSpots"].Items) { var v = r.Floats(); if (v.Length >= 3) racks.Add(new Vector3(v[0], v[1], v[2])); }
                fd.rackSpots = racks.ToArray();
                furniture.Add(fd);
                furnMap[fd.id] = fd;
            }

            var cs = root["checkoutSpots"];
            checkoutCashier = V2(cs["cashier"]);
            checkoutPay = V2(cs["pay"]);
            checkoutQueue0 = V2(cs["queue0"]);

            var L = root["layout"];
            layout.PLOT = L["PLOT"].F(8); layout.COLS = L["COLS"].I(8); layout.ROWS = L["ROWS"].I(4);
            layout.SALES_H = L["SALES_H"].F(4.4f); layout.BLD_H = L["BLD_H"].F(5.2f); layout.ROOM_H = L["ROOM_H"].F(3);
            layout.WALL_T = L["WALL_T"].F(0.3f); layout.FLOOR_Y = L["FLOOR_Y"].F(0.02f);
            foreach (var p in L["START_PLOTS"].Items) layout.startPlots.Add(new Vector2Int(p[0].I(), p[1].I()));
            layout.entranceCols = System.Array.ConvertAll(L["ENTRANCE_COLS"].Floats(), x => (int)x);
            foreach (var e in L["EXPANSIONS"].Items)
            {
                var ex = new ExpansionDef { level = e["level"].I(), cost = e["cost"].I() };
                foreach (var p in e["plots"].Items) ex.plots.Add(new Vector2Int(p[0].I(), p[1].I()));
                layout.expansions.Add(ex);
            }
            foreach (var r in L["ROOMS"].Items)
            {
                var rect = r["rect"].Floats();
                layout.rooms.Add(new RoomDef
                {
                    id = r["id"].S(), name = r["name"].S(), requires = r["requires"].S(), floor = r["floor"].S("concrete"), wall = r["wall"].S("#e0e0e0"),
                    band = r["band"].S("#d23b2c"), desc = r["desc"].S(), x0 = rect[0], z0 = rect[1], x1 = rect[2], z1 = rect[3],
                    height = r["height"].F(3), level = r["level"].I(), cost = r["cost"].I(), isPublic = r["public"].B(),
                    requiresPlot = r.Has("requiresPlot") ? System.Array.ConvertAll(r["requiresPlot"].Floats(), x => (int)x) : null,
                });
            }
            foreach (var d in L["DOORS"].Items)
                layout.doors.Add(new DoorDef
                {
                    id = d["id"].S(), room = d["room"].S(), axis = d["axis"].S("x"), kind = d["kind"].S("single"), label = d["label"].S(),
                    x = d["x"].F(), z = d["z"].F(), w = d["w"].F(1), h = d["h"].F(2.2f),
                    plot = d.Has("plot") ? System.Array.ConvertAll(d["plot"].Floats(), x => (int)x) : null,
                });
            foreach (var w in L["BOH_WALLS"].Items) layout.bohWalls.Add(new WallDef { a = V2(w["a"]), b = V2(w["b"]), h = w["h"].F(5.2f) });
            foreach (var p in L["ROOM_PROPS"].Items) layout.roomProps.Add(new PropDef { room = p["room"].S(), id = p["id"].S(), x = p["x"].F(), z = p["z"].F(), ry = p["ry"].F() });
            foreach (var p in L["ALWAYS_PROPS"].Items) layout.alwaysProps.Add(new PropDef { id = p["id"].S(), x = p["x"].F(), z = p["z"].F(), ry = p["ry"].F() });
            layout.deliverySpot = new Vector2(L["DELIVERY_SPOT"]["x"].F(), L["DELIVERY_SPOT"]["z"].F());
            var tiers = new List<int>();
            var tierNames = new List<string>();
            foreach (var t in L["TIERS"].Items)
            {
                tiers.Add(t["minPlots"].I());
                tierNames.Add(t["name"].S());
            }
            if (tiers.Count > 0)
            {
                layout.tierPlots = tiers.ToArray();
                layout.tierNames = tierNames.ToArray();
            }
            layout.truckStop = new Vector2(L["TRUCK_STOP"]["x"].F(), L["TRUCK_STOP"]["z"].F());
            layout.sidewalkSpawnZ = L["SIDEWALK_SPAWN_Z"].F(3.2f);

            var S = root["street"];
            street = new StreetDef
            {
                sidewalkZ0 = S["sidewalkZ0"].F(), sidewalkZ1 = S["sidewalkZ1"].F(5), roadZ0 = S["roadZ0"].F(5.25f), roadZ1 = S["roadZ1"].F(15.25f),
                farWalkZ1 = S["farWalkZ1"].F(20), roadY = S["roadY"].F(-0.15f), laneNear = S["laneNear"].F(8), laneFar = S["laneFar"].F(12.5f),
            };

            var lv = root["levels"];
            maxLevel = lv["max"].I(500);
            xpToNext = System.Array.ConvertAll(lv["xpToNext"].Floats(), x => (int)x);
            levelReward = System.Array.ConvertAll(lv["reward"].Floats(), x => (int)x);
            titles = lv["titles"];
            upgrades = lv["upgrades"];
            roles = root["roles"];
            names = root["names"];
            reviews = root["reviews"];
            config = root["config"];
            ads = root["ads"];
            startState = root["startState"];
            atlas = root["atlas"];
            loaded = true;
            Debug.Log($"Supermarket data: {products.Count} products, {furniture.Count} furniture types, {layout.rooms.Count} rooms");
        }

        static Vector2 V2(JNode n) => new Vector2(n[0].F(), n[1].F());

        public static Color Hex(string hex, float a = 1f)
        {
            if (!string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString(hex, out var c)) { c.a = a; return c; }
            return new Color(1, 0, 1, a);
        }

        /// <summary>Hex color converted to linear space (vertex colors are linear, as in the web version).</summary>
        public static Color HexLinear(string hex) => Hex(hex).linear;

        public static string LevelTitle(int level)
        {
            string t = "Shop Assistant";
            if (titles == null) return t;
            foreach (var e in titles.Items) if (level >= e[0].I()) t = e[1].S(t);
            return t;
        }
    }
}
