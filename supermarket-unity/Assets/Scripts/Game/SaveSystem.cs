// Save slots (autosave + 3 manual) and settings (port of game/Save.ts). Saves are the web version's JSON,
// written atomically to Application.persistentDataPath/saves (a .bak copy survives a crash while writing).
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Supermarket
{
    public class SaveMeta
    {
        public string slot, storeName;
        public int day, level;
        public double money, savedAt, playtime;
    }

    public class Settings
    {
        /// <summary>The settings format. 2: the up/down look direction starts again from the normal "swipe up looks up"
        /// (on test phones it had been left inverted, which felt upside down).</summary>
        const int Version = 2;

        public float sensitivity = 1;
        public bool invertY;
        public float sfx = 0.8f, music = 0.35f;
        public bool vibration = true, showFps, headBob = true;
        public float fov = 70;
        /// <summary>"auto", "low", "medium" or "high".</summary>
        public string quality = "auto";
        /// <summary>Seasonal events by the calendar (Christmas).</summary>
        public bool seasonal = true;
        /// <summary>The store's own announcements over the ceiling speakers.</summary>
        public bool announcements = true;

        public JNode ToJson() => JNode.Obj().Set("v", JNode.Of(Version)).Set("sensitivity", JNode.Of(sensitivity)).Set("invertY", JNode.Of(invertY))
            .Set("sfx", JNode.Of(sfx)).Set("music", JNode.Of(music)).Set("vibration", JNode.Of(vibration)).Set("showFps", JNode.Of(showFps))
            .Set("headBob", JNode.Of(headBob)).Set("fov", JNode.Of(fov)).Set("quality", JNode.Of(quality)).Set("seasonal", JNode.Of(seasonal))
            .Set("announcements", JNode.Of(announcements));

        public static Settings FromJson(JNode j)
        {
            var s = new Settings
            {
                sensitivity = j["sensitivity"].F(1), invertY = j["invertY"].B(), sfx = j["sfx"].F(0.8f), music = j["music"].F(0.35f),
                vibration = j["vibration"].B(true), showFps = j["showFps"].B(), headBob = j["headBob"].B(true), fov = j["fov"].F(70),
                quality = j["quality"].S("auto"), seasonal = j["seasonal"].B(true), announcements = j["announcements"].B(true),
            };
            if (j["v"].I() < 2) s.invertY = false;
            return s;
        }
    }

    public static class SaveSystem
    {
        public static readonly string[] Slots = { "auto", "slot1", "slot2", "slot3" };
        const string SettingsKey = "smsim.v1.settings";

        static string Dir
        {
            get
            {
                string d = Path.Combine(Application.persistentDataPath, "saves");
                if (!Directory.Exists(d)) Directory.CreateDirectory(d);
                return d;
            }
        }

        static string FileFor(string slot) => Path.Combine(Dir, slot + ".json");
        static string MetaFor(string slot) => Path.Combine(Dir, slot + ".meta.json");

        static double Now => (DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalMilliseconds;

        static void WriteAtomic(string path, string text)
        {
            string tmp = path + ".tmp", bak = path + ".bak";
            File.WriteAllText(tmp, text);
            if (File.Exists(path))
            {
                if (File.Exists(bak)) File.Delete(bak);
                File.Move(path, bak);
            }
            File.Move(tmp, path);
        }

        static string ReadWithBackup(string path)
        {
            foreach (var p in new[] { path, path + ".bak" })
            {
                try
                {
                    if (!File.Exists(p)) continue;
                    string t = File.ReadAllText(p);
                    if (!string.IsNullOrWhiteSpace(t) && t.TrimStart().StartsWith("{")) return t;
                }
                catch (Exception e) { Debug.LogWarning("Supermarket: reading " + p + " failed: " + e.Message); }
            }
            return null;
        }

        public static bool Write(string slot, GameState s)
        {
            try
            {
                WriteAtomic(FileFor(slot), s.ToJson().ToString());
                var meta = JNode.Obj().Set("slot", JNode.Of(slot)).Set("storeName", JNode.Of(s.storeName)).Set("day", JNode.Of(s.day))
                    .Set("level", JNode.Of(s.level)).Set("money", JNode.Of(Util.R2(s.money))).Set("savedAt", JNode.Of(Now))
                    .Set("playtime", JNode.Of(Math.Round(s.playtime)));
                WriteAtomic(MetaFor(slot), meta.ToString());
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError("Supermarket: save failed: " + e);
                return false;
            }
        }

        public static GameState Read(string slot)
        {
            try
            {
                string text = ReadWithBackup(FileFor(slot));
                if (text == null) return null;
                var j = JNode.Parse(text);
                if (j.kind != JNode.Kind.Object || !j.Has("furniture")) return null;
                return GameState.FromJson(j);
            }
            catch (Exception e)
            {
                Debug.LogError("Supermarket: load failed: " + e);
                return null;
            }
        }

        public static bool Exists(string slot) => File.Exists(FileFor(slot)) || File.Exists(FileFor(slot) + ".bak");

        public static List<SaveMeta> List()
        {
            var o = new List<SaveMeta>();
            foreach (var slot in Slots)
            {
                if (!Exists(slot)) continue;
                string t = ReadWithBackup(MetaFor(slot));
                if (t == null) { o.Add(new SaveMeta { slot = slot, storeName = "Saved game" }); continue; }
                var j = JNode.Parse(t);
                o.Add(new SaveMeta
                {
                    slot = slot, storeName = j["storeName"].S("SuperMart"), day = j["day"].I(1), level = j["level"].I(1),
                    money = j["money"].D(), savedAt = j["savedAt"].D(), playtime = j["playtime"].D(),
                });
            }
            return o;
        }

        public static void Delete(string slot)
        {
            foreach (var p in new[] { FileFor(slot), FileFor(slot) + ".bak", MetaFor(slot), MetaFor(slot) + ".bak" })
                try { if (File.Exists(p)) File.Delete(p); } catch (Exception e) { Debug.LogWarning(e.Message); }
        }

        public static Settings LoadSettings()
        {
            try
            {
                string t = PlayerPrefs.GetString(SettingsKey, "");
                if (!string.IsNullOrEmpty(t)) return Settings.FromJson(JNode.Parse(t));
            }
            catch (Exception) { /* defaults */ }
            return new Settings();
        }

        public static void SaveSettings(Settings s)
        {
            PlayerPrefs.SetString(SettingsKey, s.ToJson().ToString());
            PlayerPrefs.Save();
        }

        /// <summary>"Day 12 · Lv 8 · $1,234 · 2 h ago" for the load screen.</summary>
        public static string Describe(SaveMeta m)
        {
            string ago = "";
            if (m.savedAt > 0)
            {
                double min = (Now - m.savedAt) / 60000.0;
                ago = min < 1 ? "just now" : min < 60 ? $"{(int)min} min ago" : min < 60 * 24 ? $"{(int)(min / 60)} h ago" : $"{(int)(min / 1440)} d ago";
            }
            return $"Day {m.day} · Lv {m.level} · {Util.MoneyShort(m.money)}" + (ago != "" ? " · " + ago : "");
        }
    }
}
