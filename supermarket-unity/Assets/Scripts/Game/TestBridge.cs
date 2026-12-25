// Test APK only (SUPERMARKET_TEST_BUILD, never in the Google Play bundle): lets a computer test the game on a phone
// over USB. The computer writes commands into cmd.txt next to the saves
//   adb push cmd.txt /sdcard/Android/data/com.supermarketlife.sim/files/cmd.txt
// and reads the answers from the log (adb logcat -s Unity, lines starting with SMTEST). Commands, one per line:
//   info                       position, view, money, level, clock, prompt, action buttons (with their screen centers)
//   where                      furniture (bounds, shelf stock), boxes and the delivery spot
//   tp x z yawDeg [pitchDeg]   teleport (web coordinates)
//   aim x y z                  look at a point (web coordinates)
//   near uid n|s|e|w dist [y]  stand dist meters from a side of a furniture piece, looking at it (at height y)
//   nearbox uid dist           stand dist meters from a box, looking at it
//   cash v | xp n | energy v | time hh mm | speed s | rush | save | newgame [notut] | mark text
//   expandall | upgrades | hire role [n] | furnish (fills the expanded store with stocked shelves) | toast text
// Filming (screenshots and the promo video):
//   hud 0|1 | tips 0|1         the whole HUD, or the task card, toasts and markers, off or on
//   fixall                     repairs everything, removes spills, dirt and litter, puts the mop away
//   tidyboxes                  sends the boxes and pallets lying outdoors back to the supplier (refunded)
//   restock | agents | xmas 0|1  fills every shelf to the top | where the staff and shoppers are | Christmas trees
//   seasonal 0|1 | fov deg | announce id (a store announcement now)
//   cut x z yawDeg pitchDeg [eye]          a camera path, run in order: jump to a pose (eye: meters above the eyes),
//   fly x z yawDeg pitchDeg sec [eye] [0]  glide to a pose (eased in and out, 0 = steady speed),
//   hold sec | stop                        stay, or end the path ("path done" in the log at the end)
#if SUPERMARKET_TEST_BUILD
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace Supermarket
{
    public class TestBridge : MonoBehaviour
    {
        string path;
        float poll, fpsT, fps;
        int fpsN;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var go = new GameObject("TestBridge");
            DontDestroyOnLoad(go);
            go.AddComponent<TestBridge>();
        }

        void Start()
        {
            Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
            path = Path.Combine(Application.persistentDataPath, "cmd.txt");
            Log("ready " + path);
        }

        static void Log(string s) => Debug.Log("SMTEST " + s);
        static float F(string s) => float.Parse(s, CultureInfo.InvariantCulture);
        static string N(float v) => v.ToString("0.##", CultureInfo.InvariantCulture);

        void Update()
        {
            fpsN++;
            fpsT += Time.unscaledDeltaTime;
            if (fpsT >= 1)
            {
                fps = fpsN / fpsT;
                fpsN = 0;
                fpsT = 0;
            }
            if ((poll -= Time.unscaledDeltaTime) > 0) return;
            poll = 0.25f;
            if (path == null || !File.Exists(path)) return;
            string[] lines;
            try
            {
                lines = File.ReadAllLines(path);
                File.Delete(path);
            }
            catch (System.Exception e)
            {
                Log("read failed " + e.Message);
                return;
            }
            foreach (var raw in lines)
            {
                var line = raw.Trim();
                if (line.Length == 0) continue;
                try { Run(line.Split(' ')); }
                catch (System.Exception e) { Log("ERR " + line + ": " + e.Message); }
            }
        }

        void Run(string[] a)
        {
            var g = GameRoot.I;
            if (g == null || g.state == null || g.player == null)
            {
                Log("no game yet");
                return;
            }
            var S = g.state;
            switch (a[0])
            {
                case "info": Info(g); break;
                case "where": Where(g); break;
                case "tp":
                    g.player.SetPose(F(a[1]), F(a[2]), F(a[3]) * Mathf.Deg2Rad, a.Length > 4 ? F(a[4]) * Mathf.Deg2Rad : 0);
                    Info(g);
                    break;
                case "aim":
                    Aim(g, new Vector3(F(a[1]), F(a[2]), F(a[3])));
                    break;
                case "near": Near(g, int.Parse(a[1]), a[2], F(a[3]), a.Length > 4 ? F(a[4]) : -1); break;
                case "nearbox": NearBox(g, int.Parse(a[1]), F(a[2])); break;
                case "cash":
                    S.money = double.Parse(a[1], CultureInfo.InvariantCulture);
                    Log("cash " + S.money);
                    break;
                case "xp":
                    g.eco.AddXP(F(a[1]));
                    Log("level " + S.level + " xp " + N(S.xp));
                    break;
                case "energy": S.energy = F(a[1]); break;
                case "time":
                    S.minutes = int.Parse(a[1]) * 60 + int.Parse(a[2]);
                    Log("time " + S.ClockText);
                    break;
                case "speed":
                    Time.timeScale = Mathf.Clamp(F(a[1]), 0.1f, 8f);
                    Log("speed " + N(Time.timeScale));
                    break;
                case "rush":
                    g.orders.RushAll();
                    Log("rush");
                    break;
                case "save": Log("saved " + g.Save("auto", true)); break;
                case "newgame":
                    g.NewGame("SuperMart", !(a.Length > 1 && a[1] == "notut"));
                    Log("new game");
                    break;
                case "expandall":
                    // every block of plots and every back room, as if they had been bought and built
                    foreach (var e in Data.layout.expansions)
                        foreach (var p in e.plots)
                            if (!S.plots.Contains(p.x + "," + p.y)) S.plots.Add(p.x + "," + p.y);
                    foreach (var r in Data.layout.rooms)
                        if (!S.rooms.Contains(r.id)) S.rooms.Add(r.id);
                    S.raw.Set("construction", JNode.NullNode);
                    g.expansion.RebuildStore();
                    Log("expanded: " + S.plots.Count + " plots, " + S.rooms.Count + " rooms, " + Data.layout.TierName(S.plots.Count));
                    break;
                case "upgrades":
                    foreach (var u in Data.upgrades.Items)
                    {
                        string id = u["id"].S();
                        if (string.IsNullOrEmpty(id) || S.upgrades.Contains(id)) continue;
                        S.upgrades.Add(id);
                        g.OnUpgradeBought(id);
                    }
                    Log("upgrades " + string.Join(",", S.upgrades));
                    break;
                case "hire":
                {
                    // hire n people for a job (they are paid the usual fee)
                    int n = a.Length > 2 ? int.Parse(a[2]) : 1, hired = 0;
                    for (int i = 0; i < n; i++)
                    {
                        var c = g.staff.MakeCandidate(a[1]);
                        if (c == null) break;
                        g.staff.candidates.Add(c);
                        if (g.staff.Hire(c)) hired++;
                    }
                    Log("hired " + hired + " " + a[1] + ", staff " + g.staff.list.Count);
                    break;
                }
                case "furnish": Log(Furnish(g)); break;
                case "mark": Log("---- " + string.Join(" ", a, 1, a.Length - 1)); break;
                case "toast":
                    Toasts.Show(string.Join(" ", a, 1, a.Length - 1));
                    Log("toast shown");
                    break;
                case "hud": Hud.hideHud = a[1] == "0"; Log("hud " + a[1]); break;
                case "tips": Hud.hideTips = a[1] == "0"; Log("tips " + a[1]); break;
                case "fixall": Log(FixAll(g)); break;
                case "tidyboxes": Log(TidyBoxes(g)); break;
                case "restock": Log(Restock(g)); break;
                case "agents": Agents(g); break;
                case "xmas":
                {
                    int n = 0;
                    foreach (var f in g.furniture.items.Values)
                        if (f.def.id == "xmas_tree" && f.root != null)
                        {
                            f.root.gameObject.SetActive(a[1] == "1");
                            n++;
                        }
                    Log("xmas trees " + a[1] + " (" + n + ")");
                    break;
                }
                case "seasonal":
                    g.settings.seasonal = a[1] == "1";
                    g.ApplySettings();
                    Log("seasonal " + a[1]);
                    break;
                case "fov":
                    g.player.cam.fieldOfView = F(a[1]);
                    Log("fov " + a[1]);
                    break;
                case "announce": Log("announce " + a[1] + " " + GameAudio.Announce(a[1])); break;
                case "cut":
                case "fly":
                {
                    bool cut = a[0] == "cut";
                    var k = new Key { x = F(a[1]), z = F(a[2]), yaw = F(a[3]), pitch = F(a[4]), cut = cut, ease = true };
                    if (cut) k.eye = a.Length > 5 ? F(a[5]) : 0;
                    else
                    {
                        k.dur = F(a[5]);
                        k.eye = a.Length > 6 ? F(a[6]) : 0;
                        k.ease = !(a.Length > 7 && a[7] == "0");
                    }
                    shots.Add(k);
                    break;
                }
                case "hold": shots.Add(new Key { hold = true, dur = F(a[1]) }); break;
                case "stop":
                    shots.Clear();
                    flying = false;
                    g.player.eyeOffset = 0;
                    Log("path stopped");
                    break;
                default: Log("unknown command " + a[0]); break;
            }
        }

        // ---------------------------------------------------------------- the camera path (filming)
        struct Key { public float x, z, yaw, pitch, eye, dur; public bool cut, hold, ease; }
        readonly List<Key> shots = new List<Key>();
        Key from;
        bool flying;
        float segT;

        /// <summary>After the player has moved: the camera follows the path (smoothstep between the poses).</summary>
        void LateUpdate()
        {
            var g = GameRoot.I;
            if (shots.Count == 0 || g == null || g.player == null) return;
            if (!flying)
            {
                var p = g.player.WebPos;
                from = new Key { x = p.x, z = p.z, yaw = g.player.yaw * Mathf.Rad2Deg, pitch = g.player.pitch * Mathf.Rad2Deg, eye = g.player.eyeOffset };
                flying = true;
                segT = 0;
            }
            var k = shots[0];
            var to = k.hold ? from : k;
            segT += Time.unscaledDeltaTime;
            float u = k.cut || k.dur <= 0 ? 1 : Mathf.Clamp01(segT / k.dur);
            float e = k.ease ? u * u * (3 - 2 * u) : u;
            g.player.eyeOffset = Mathf.Lerp(from.eye, to.eye, e);
            g.player.SetPose(Mathf.Lerp(from.x, to.x, e), Mathf.Lerp(from.z, to.z, e), Mathf.LerpAngle(from.yaw, to.yaw, e) * Mathf.Deg2Rad,
                Mathf.Lerp(from.pitch, to.pitch, e) * Mathf.Deg2Rad);
            if (u < 1) return;
            from = to;
            shots.RemoveAt(0);
            segT = 0;
            if (shots.Count == 0)
            {
                flying = false;
                Log("path done");
            }
        }

        /// <summary>A tidy store for the camera: everything repaired, no spills, dirt or litter, the mop put away.</summary>
        static string FixAll(GameRoot g)
        {
            int broken = 0;
            foreach (var f in g.furniture.items.Values)
                if (f.s.broken)
                {
                    g.power.Repaired(f);
                    broken++;
                }
            int spills = 0;
            if (g.cleaning != null)
            {
                var ids = new List<int>();
                foreach (var sp in g.cleaning.spills) ids.Add(sp.uid);
                foreach (int id in ids) g.cleaning.RemoveSpill(id);
                spills = ids.Count;
                System.Array.Clear(g.cleaning.dirt, 0, g.cleaning.dirt.Length);
                typeof(CleaningSystem).GetField("texDirty", BindingFlags.NonPublic | BindingFlags.Instance)?.SetValue(g.cleaning, true);
            }
            var litter = new List<int>();
            foreach (var b in g.boxes.items.Values)
                if (b.Kind == "litter") litter.Add(b.s.uid);
            foreach (int id in litter) g.RemoveBox(id);
            g.state.player.tool = "none";
            g.state.stats["hasMop"] = 0;
            Markers.items.Clear();
            return "fixall: repaired " + broken + ", spills " + spills + ", litter " + litter.Count;
        }

        /// <summary>Fills every shelf, rack, cooler and freezer to the top with fresh goods; an empty slot that has no
        /// product yet gets one that belongs there (a different one along the piece).</summary>
        static string Restock(GameRoot g)
        {
            var S = g.state;
            int slots = 0, items = 0, assigned = 0;
            foreach (var r in new List<SlotRef>(g.shelves.All))
            {
                var st = r.Stock;
                if (st == null || r.f.hidden || (r.f.s.broken && r.f.def.coolTarget.HasValue)) continue;
                string pid = st.pid;
                if (pid == null)
                {
                    var options = Data.products.FindAll(p => System.Array.IndexOf(p.display, r.slot.def.kind) >= 0
                        && p.level <= S.level && string.IsNullOrEmpty(p.season));
                    if (options.Count == 0) continue;
                    pid = options[(r.f.s.uid * 7 + r.slot.index * 3) % options.Count].id;
                    assigned++;
                }
                if (!Data.productMap.TryGetValue(pid, out var pd)) continue;
                int n = g.shelves.Capacity(r, pid) - (st.pid == pid ? st.count : 0);
                if (n <= 0) continue;
                int k = g.shelves.Place(r, pid, n, pd.shelfLife > 0 ? S.day + pd.shelfLife : 0);
                if (k <= 0) continue;
                slots++;
                items += k;
            }
            return "restock: " + slots + " slots, " + items + " items, " + assigned + " newly assigned";
        }

        /// <summary>Where the staff and the shoppers are (role or state, web x z).</summary>
        static void Agents(GameRoot g)
        {
            if (g.staff != null)
                foreach (var e in g.staff.list)
                    Log("S " + e.role + " " + e.status + (e.agent != null ? " at " + N(e.agent.pos.x) + " " + N(e.agent.pos.z) : " away"));
            if (g.customers != null)
                foreach (var c in g.customers.list)
                    if (c.agent != null) Log("C " + c.state + " at " + N(c.agent.pos.x) + " " + N(c.agent.pos.z));
        }

        /// <summary>Clears the street: the loose product boxes, empty boxes and pallets lying outdoors go back to the
        /// supplier (product boxes are refunded at cost).</summary>
        static string TidyBoxes(GameRoot g)
        {
            var ids = new List<int>();
            double refund = 0;
            foreach (var b in g.boxes.items.Values)
            {
                if (b.held || b.go == null || b.s.rackF != 0) continue;
                string k = b.Kind;
                if (k != "box" && k != "pallet" && k != "trash") continue;
                var p = b.WebPos;
                if (g.store.IsIndoors(p.x, p.z)) continue;
                if (k == "box" && b.def != null) refund += b.def.cost * b.s.count;
                ids.Add(b.s.uid);
            }
            foreach (int id in ids) g.RemoveBox(id);
            if (refund > 0) g.eco.Earn(Util.R2(refund), "refund");
            return "tidyboxes: removed " + ids.Count + ", refund " + N((float)refund);
        }

        /// <summary>Fills the empty sales floor of a fully expanded store like a player at the top level would: aisles
        /// of shelves, fresh food, coolers along the back wall, counters along the side wall and more checkouts, all
        /// stocked (the furniture is free here). Pieces that do not fit (walls, doors, pillars) are skipped.</summary>
        static string Furnish(GameRoot g)
        {
            var S = g.state;
            foreach (var cat in Data.categories)
                if (cat.NeedsLicense && !S.licenses.Contains(cat.id)) S.licenses.Add(cat.id);
            // out of the way: placing keeps the player's own spot free
            g.player.SetPose(-4f, -6f, 0, 0);
            int placed = 0, tried = 0;
            const float Q = Mathf.PI / 2;

            bool Put(string id, float x, float z, float ry)
            {
                if (!Data.furnMap.TryGetValue(id, out var def)) return false;
                tried++;
                // against a wall the exact wall face is not known here: try a little further in too
                foreach (float nudge in new[] { 0f, 0.15f, 0.3f })
                {
                    float px = x, pz = z;
                    if (ry == 0 && z < -30) pz += nudge;
                    else if (ry == -Q && x > 62) px -= nudge;
                    else if (ry == Q && x < 2) px += nudge;
                    else if (nudge > 0) break;
                    if (g.interact.PlaceCheck(def, new Vector3(px, 0, pz), ry, null) != null) continue;
                    var rt = g.AddFurniture(g.NewFurnitureState(id, px, pz, ry));
                    if (rt == null) return false;
                    StockAll(g, rt);
                    placed++;
                    return true;
                }
                return false;
            }

            void PutRow(string id, float x0, float x1, float z, float ry)
            {
                var def = Data.furnMap[id];
                float w = def.sizeW + 0.06f;
                for (float x = x0 + w / 2; x + w / 2 <= x1 + 0.01f; x += w) Put(id, x, z, ry);
            }

            // more checkouts along the front (turned like lane 1), clear of the second entrance
            foreach (float x in new[] { 20f, 24f, 28f, 32f, 36f, 50f, 54f, 58f }) Put("checkout", x, -2.6f, -Q);
            // aisles: five rows, cross aisles between the blocks
            float[] x0s = { 2.6f, 15.2f, 28.2f, 41.2f, 54.2f }, x1s = { 12.6f, 25.2f, 38.2f, 51.2f, 60.2f };
            string[][] rows =
            {
                new[] { "produce_table", "fruit_rack", "bread_rack", "gondola", "promo_stand" },
                new[] { "gondola", "gondola", "gondola", "gondola", "gondola" },
                new[] { "freezer_chest", "gondola", "gondola", "gondola", "freezer_chest" },
                new[] { "gondola", "gondola", "gondola", "gondola", "gondola" },
                new[] { "gondola", "gondola", "gondola", "gondola", "gondola" },
            };
            float[] rowZ = { -12.5f, -16f, -19.5f, -23f, -26.5f };
            for (int r = 0; r < rows.Length; r++)
                for (int b = 0; b < x0s.Length; b++) PutRow(rows[r][b], x0s[b], x1s[b], rowZ[r], 0);
            // coolers along the back wall, facing the store
            PutRow("dairy_open", 1f, 16f, -31.45f, 0);
            PutRow("fridge_2", 16.3f, 33f, -31.45f, 0);
            PutRow("freezer_glass", 33.3f, 49f, -31.45f, 0);
            PutRow("fridge_2", 49.3f, 63f, -31.45f, 0);
            // fresh counters along the right wall, facing into the store
            foreach (float z in new[] { -10.5f, -13.1f }) Put("meat_counter", 63.15f, z, -Q);
            foreach (float z in new[] { -15.7f, -18.3f }) Put("fish_counter", 63.15f, z, -Q);
            foreach (float z in new[] { -21f, -23.1f, -25.2f, -27.3f }) Put("shelf_wall", 63.5f, z, -Q);
            // wall shelves along the left wall
            for (float z = -9.2f; z > -30.5f; z -= 2.06f) Put("shelf_wall", 0.45f, z, Q);
            // a welcoming front: plants, carts, baskets, an ATM, the Christmas tree and the legend banner
            Put("plant_decor", 41.4f, -0.8f, 0);
            Put("plant_decor", 46.6f, -0.8f, 0);
            Put("cart_corral", 48.4f, -1.4f, 0);
            Put("basket_stand", 40.4f, -0.7f, 0);
            Put("atm", 62.9f, -5.5f, -Q);
            Put("xmas_tree", 39.6f, -5.6f, 0);
            Put("poster_legend", 44f, -6.5f, 0);
            Put("trash_bin", 61.5f, -0.6f, 0);
            g.player.SetPose(44f, -1.5f, 0, 0);
            return "furnished " + placed + "/" + tried + ", furniture " + g.furniture.items.Count;
        }

        /// <summary>Fills every slot of a piece of furniture: one product per column, so it looks tidy.</summary>
        static void StockAll(GameRoot g, FurnRT rt)
        {
            if (rt.s.slots == null) return;
            var S = g.state;
            foreach (var sl in rt.slots)
            {
                var r = g.shelves.Find(rt, sl);
                if (r == null) continue;
                var list = new List<ProductDef>();
                foreach (var p in Data.products)
                    if (p.level <= S.level && string.IsNullOrEmpty(p.season) && System.Array.IndexOf(p.display, sl.def.kind) >= 0) list.Add(p);
                if (list.Count == 0) continue;
                int column = Mathf.RoundToInt(sl.def.x * 10) * 2 + (sl.def.z < 0 ? 1 : 0) + 100;
                var pick = list[(rt.s.uid * 7 + column * 13) % list.Count];
                float exp = pick.shelfLife > 0 ? S.day + pick.shelfLife : 0;
                g.shelves.Place(r, pick.id, 9999, exp);
            }
        }

        static void Aim(GameRoot g, Vector3 t)
        {
            var eye = WS.FromU(g.player.transform.position) + new Vector3(0, PlayerController.EYE, 0);
            float dx = t.x - eye.x, dz = t.z - eye.z;
            // web forward = (-sin yaw, -cos yaw); pitch up is positive
            g.player.yaw = Mathf.Atan2(-dx, -dz);
            g.player.pitch = Mathf.Atan2(t.y - eye.y, Mathf.Sqrt(dx * dx + dz * dz));
        }

        static void Near(GameRoot g, int uid, string side, float dist, float aimY)
        {
            if (!g.furniture.items.TryGetValue(uid, out var f))
            {
                Log("no furniture " + uid);
                return;
            }
            var b = Interaction.FurnBounds(f);
            Vector3 c = b.center;
            float x = c.x, z = c.z;
            switch (side)
            {
                case "n": z = b.max.z + dist; break;
                case "s": z = b.min.z - dist; break;
                case "e": x = b.max.x + dist; break;
                case "w": x = b.min.x - dist; break;
            }
            g.player.SetPose(x, z, 0, 0);
            Aim(g, new Vector3(c.x, aimY >= 0 ? aimY : Mathf.Min(1.1f, b.max.y * 0.6f), c.z));
        }

        static void NearBox(GameRoot g, int uid, float dist)
        {
            if (!g.boxes.items.TryGetValue(uid, out var b) || b.go == null)
            {
                Log("no box " + uid);
                return;
            }
            var w = b.WebPos;
            var me = g.player.WebPos;
            var dir = new Vector2(me.x - w.x, me.z - w.z);
            if (dir.sqrMagnitude < 0.01f) dir = new Vector2(0, 1);
            dir.Normalize();
            g.player.SetPose(w.x + dir.x * dist, w.z + dir.y * dist, 0, 0);
            Aim(g, w + new Vector3(0, b.size.y * 0.5f, 0));
        }

        void Info(GameRoot g)
        {
            var S = g.state;
            var p = g.player.WebPos;
            var sb = new StringBuilder();
            sb.Append("pos ").Append(N(p.x)).Append(' ').Append(N(p.z)).Append(" yaw ").Append(N(g.player.yaw * Mathf.Rad2Deg))
              .Append(" pitch ").Append(N(g.player.pitch * Mathf.Rad2Deg));
            sb.Append(" | $").Append(S.money.ToString("0.##", CultureInfo.InvariantCulture)).Append(" L").Append(S.level)
              .Append(" xp ").Append(N(S.xp)).Append(" day ").Append(S.day).Append(' ').Append(S.ClockText)
              .Append(S.open ? " OPEN " : " CLOSED ").Append(S.phase).Append(" energy ").Append(N(S.energy));
            sb.Append(" | fps ").Append(N(fps)).Append(" quality ").Append(GraphicsQuality.Setting)
              .Append(" in-store ").Append(g.customers != null ? g.customers.InStore : 0)
              .Append(" tut ").Append(S.tutorialDone ? "done" : S.tutorial.ToString());
            var c = g.interact.carry;
            sb.Append(" | carry ").Append(c != null ? c.Kind + ":" + c.s.pid + " x" + c.s.count : "-");
            sb.Append(" | prompt '").Append(g.hud.prompt).Append("' / '").Append(g.hud.promptSub).Append('\'');
            var rects = typeof(Hud).GetField("actionRects", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(g.hud) as Dictionary<string, Rect>;
            foreach (var act in g.hud.actions)
            {
                sb.Append(" | [").Append(act.id).Append("] ").Append(act.label);
                if (rects != null && rects.TryGetValue(act.id, out var r)) sb.Append(" @").Append(N(r.center.x)).Append(',').Append(N(r.center.y));
            }
            sb.Append(" | modal ").Append(g.input.modal).Append(" register ").Append(g.checkout != null && g.checkout.PlayerAtRegister)
              .Append(" app ").Append(g.app.IsOpen).Append(" dialog ").Append(Dialogs.Open);
            sb.Append(" | music ").Append(GameAudio.MusicInfo);
            Log(sb.ToString());
        }

        static void Where(GameRoot g)
        {
            var ds = Data.layout.deliverySpot;
            var me = g.player.WebPos;
            Log("delivery " + N(ds.x) + " " + N(ds.y) + " | player " + N(me.x) + " " + N(me.z));
            foreach (var f in g.furniture.items.Values)
            {
                if (f.hidden) continue;
                var b = Interaction.FurnBounds(f);
                var sb = new StringBuilder();
                sb.Append("F ").Append(f.s.uid).Append(' ').Append(f.s.id).Append(" room ").Append(f.s.room)
                  .Append(" x ").Append(N(b.min.x)).Append("..").Append(N(b.max.x))
                  .Append(" z ").Append(N(b.min.z)).Append("..").Append(N(b.max.z))
                  .Append(" h ").Append(N(b.max.y)).Append(" ry ").Append(N(f.s.ry * Mathf.Rad2Deg));
                if (f.s.slots != null)
                {
                    sb.Append(" slots");
                    foreach (var sl in f.s.slots) sb.Append(' ').Append(sl.pid ?? "-").Append(':').Append(sl.count);
                }
                Log(sb.ToString());
            }
            foreach (var b in g.boxes.items.Values)
            {
                var w = b.go != null ? b.WebPos : new Vector3(b.s.x, b.s.y, b.s.z);
                Log("B " + b.s.uid + " " + b.Kind + " " + b.s.pid + " x" + b.s.count + " at " + N(w.x) + " " + N(w.y) + " " + N(w.z) + (b.held ? " held" : ""));
            }
        }
    }
}
#endif
