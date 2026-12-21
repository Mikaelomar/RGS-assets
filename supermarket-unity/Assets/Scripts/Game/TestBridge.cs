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
                case "mark": Log("---- " + string.Join(" ", a, 1, a.Length - 1)); break;
                default: Log("unknown command " + a[0]); break;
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
