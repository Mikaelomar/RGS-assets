// Colour emoji for the IMGUI texts. Unity's GUI cannot draw colour emoji fonts, so the emoji the game's texts
// use come from a 16 x 10 icon atlas (Resources/UI/emoji.png, made by Tools/UI/make_emoji_atlas.py from
// Noto Color Emoji). Text with emoji is split into parts (text runs and icons) and drawn part by part.
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Supermarket
{
    public static class Emoji
    {
        const int COLS = 16, ROWS = 10;

        // the atlas order (row by row); must match KEYS in Tools/UI/make_emoji_atlas.py
        static readonly string[] KEYS =
        {
            "🔒", "🤢", "💡", "❌", "🥵", "🥶", "⏳", "😠", "😡", "🔍", "🤑", "💲", "😒", "💸", "😊", "❓",
            "🧾", "😳", "🙂", "🙋", "↩", "🚨", "🎟", "👍", "💳", "🙅", "🛒", "🧺", "🔧", "🔐", "😐", "⭐",
            "👋", "😤", "🤝", "🙏", "📦", "🗑", "♻", "☕", "🍫", "⚡", "🛋", "🖥", "🏷", "💰", "🎉", "🔥",
            "⚠", "📉", "🏦", "🎄", "❄", "🧹", "💬", "🚚", "🎁", "😃", "💵", "🪙", "✅", "🔔", "📋", "🏪",
            "✋", "🏗", "🚜", "🔓", "⤵", "🧽", "🌙", "🛻", "📱", "⛔", "📺", "✨", "⚙", "🧊", "🎯", "👥",
            "🚪", "📜", "💾", "💧", "🌀", "🗄", "🪑", "▶", "🎓", "🕒", "📣", "🚧", "📂", "🔄", "🏃", "🛍",
            "🍎", "⬇", "😴", "🤒", "🪵", "🔨", "🏧", "🥖", "🔋", "☀", "📰", "👔", "🥩", "🚰", "📈", "🏠",
            "🕹", "🍪", "👀", "🚶", "🥣", "😞", "🧻", "📥", "ℹ", "⬆", "🌡", "📠", "🧮", "📬", "📻", "🪧",
            "🤳", "🕵", "💥", "👮", "🥐", "🥬", "🥛", "🐟", "🪴", "🍽", "🥤", "🚽", "🧴", "🖼", "🎵", "🚛",
            "📹", "🅿", "💊", "⛽", "🛵", "🏆", "🎖", "🍞", "🥚", "🧀", "🍳", "🧃", "🍌", "⏰", "📊", "🏬",
        };

        public struct Part
        {
            public int icon;     // atlas tile, or -1 for text
            public string text;
        }

        static Texture2D atlas;
        static bool loaded;
        static Dictionary<int, int> tiles;
        static readonly Dictionary<string, List<Part>> cache = new Dictionary<string, List<Part>>();

        static Texture2D Atlas
        {
            get
            {
                if (!loaded)
                {
                    loaded = true;
                    atlas = Resources.Load<Texture2D>("UI/emoji");
                }
                return atlas;
            }
        }

        static Dictionary<int, int> Tiles
        {
            get
            {
                if (tiles != null) return tiles;
                tiles = new Dictionary<int, int>();
                for (int i = 0; i < KEYS.Length; i++)
                {
                    int cp = char.ConvertToUtf32(KEYS[i], 0);
                    tiles[cp] = i;
                }
                return tiles;
            }
        }

        // emoji that are drawn as colour emoji even without the FE0F selector (Emoji_Presentation in the BMP);
        // text symbols such as ★ ✓ → ■ stay text
        const string PRESENTATION_BMP = "⌚⌛⏩⏪⏫⏬⏰⏳◽◾☔☕♈♉♊♋♌♍♎♏♐♑♒♓♿⚓⚡⚪⚫⚽⚾⛄⛅⛎⛔⛪⛲⛳⛵⛺⛽✅✊✋✨❌❎❓❔❕❗➕➖➗➰➿⬛⬜⭐⭕";

        static bool IsEmojiCodePoint(int cp, int next) =>
            cp >= 0x1F000 || (cp < 0x10000 && PRESENTATION_BMP.IndexOf((char)cp) >= 0) ||
            (next == 0xFE0F && cp >= 0x2000);

        /// <summary>Quick test: could the text contain emoji? (Most texts don't, and are drawn as they are.)</summary>
        public static bool MaybeEmoji(string s)
        {
            if (s == null) return false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c >= 0x2190 && (char.IsSurrogate(c) || c <= 0x2BFF || c == 0xFE0F || c == 0x200D)) return true;
            }
            return false;
        }

        /// <summary>The text parts only (the icons left out).</summary>
        public static string Strip(List<Part> parts)
        {
            var sb = new StringBuilder();
            foreach (var p in parts) if (p.icon < 0) sb.Append(p.text);
            return sb.ToString();
        }

        /// <summary>Text and icons. Emoji without an icon are left out (the font would draw boxes).</summary>
        public static List<Part> Parse(string s)
        {
            if (s == null) s = "";
            if (cache.TryGetValue(s, out var hit)) return hit;
            var parts = new List<Part>();
            var sb = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                int cp;
                if (char.IsHighSurrogate(s[i]) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]))
                {
                    cp = char.ConvertToUtf32(s[i], s[i + 1]);
                    i++;
                }
                else cp = s[i];
                int next = i + 1 < s.Length ? s[i + 1] : 0;
                // variation selectors, joiners and skin tones only change how the previous emoji looks
                if (cp == 0xFE0F || cp == 0xFE0E || cp == 0x200D || (cp >= 0x1F3FB && cp <= 0x1F3FF)) continue;
                if (Tiles.TryGetValue(cp, out int tile))
                {
                    if (sb.Length > 0) { parts.Add(new Part { icon = -1, text = sb.ToString() }); sb.Length = 0; }
                    parts.Add(new Part { icon = tile, text = null });
                    continue;
                }
                if (IsEmojiCodePoint(cp, next)) continue;
                sb.Append(char.ConvertFromUtf32(cp));
            }
            if (sb.Length > 0) parts.Add(new Part { icon = -1, text = sb.ToString() });
            // trim the space next to a dropped emoji at the ends
            if (parts.Count > 0 && parts[0].icon < 0) parts[0] = new Part { icon = -1, text = parts[0].text.TrimStart() };
            if (parts.Count > 0 && parts[parts.Count - 1].icon < 0)
                parts[parts.Count - 1] = new Part { icon = -1, text = parts[parts.Count - 1].text.TrimEnd() };
            parts.RemoveAll(p => p.icon < 0 && string.IsNullOrEmpty(p.text));
            if (cache.Count > 600) cache.Clear();
            cache[s] = parts;
            return parts;
        }

        /// <summary>The atlas tile of a single emoji (e.g. "🛒"), or -1.</summary>
        public static int TileOf(string s)
        {
            if (string.IsNullOrEmpty(s)) return -1;
            var p = Parse(s);
            return p.Count > 0 && p[0].icon >= 0 ? p[0].icon : -1;
        }

        /// <summary>True when the text has no icons (it can be drawn as plain text).</summary>
        public static bool Plain(List<Part> parts) => parts.Count == 0 || (parts.Count == 1 && parts[0].icon < 0);

        /// <summary>The width in screen pixels (text size and icon size in css px).</summary>
        public static float Width(List<Part> parts, float css, float iconCss, Font font = null)
        {
            float w = 0;
            foreach (var p in parts)
                w += p.icon >= 0 ? (iconCss + IconGap(iconCss)) * UiKit.s : UiKit.TextWidth(p.text, css, font);
            return w;
        }

        static float IconGap(float iconCss) => iconCss * 0.18f;

        /// <summary>One icon filling `r` (screen pixels).</summary>
        public static void Icon(Rect r, int tile)
        {
            var tex = Atlas;
            if (tex == null || tile < 0 || tile >= COLS * ROWS) return;
            int col = tile % COLS, row = tile / COLS;
            UiKit.Image(r, tex, new Rect(col / (float)COLS, 1f - (row + 1) / (float)ROWS, 1f / COLS, 1f / ROWS));
        }

        /// <summary>Text with icons on one line in `r`, vertically centred (left, centre or right aligned).</summary>
        public static void Draw(Rect r, List<Part> parts, float css, float iconCss, Color textColor, Font font = null,
            TextAnchor anchor = TextAnchor.MiddleLeft, bool shadow = false)
        {
            float w = Width(parts, css, iconCss, font);
            float x = r.x;
            if (anchor == TextAnchor.MiddleCenter || anchor == TextAnchor.UpperCenter || anchor == TextAnchor.LowerCenter)
                x = r.x + (r.width - w) / 2;
            else if (anchor == TextAnchor.MiddleRight || anchor == TextAnchor.UpperRight || anchor == TextAnchor.LowerRight)
                x = r.xMax - w;
            float ic = iconCss * UiKit.s, gap = IconGap(iconCss) * UiKit.s;
            for (int i = 0; i < parts.Count; i++)
            {
                var p = parts[i];
                if (p.icon >= 0)
                {
                    // a little air on the side that touches text
                    float lead = i > 0 ? gap * 0.5f : 0;
                    Icon(new Rect(x + lead, r.y + (r.height - ic) / 2, ic, ic), p.icon);
                    x += ic + gap;
                }
                else
                {
                    float tw = UiKit.TextWidth(p.text, css, font);
                    UiKit.Text(new Rect(x, r.y, tw + 2, r.height), p.text, css, TextAnchor.MiddleLeft, textColor, shadow, false, font);
                    x += tw;
                }
            }
        }

        /// <summary>Shorthand: parses and draws a string.</summary>
        public static void Draw(Rect r, string s, float css, float iconCss, Color textColor, Font font = null,
            TextAnchor anchor = TextAnchor.MiddleLeft, bool shadow = false) =>
            Draw(r, Parse(s), css, iconCss, textColor, font, anchor, shadow);
    }
}
