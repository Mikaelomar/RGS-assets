// Pictures for the buttons and the register, so the game can be played without reading much (children play it
// too): the action buttons show an emoji from the icon atlas or the drawn cash register, and the change panel
// shows bills and coins. register.png and money.png (Resources/UI) are made by Tools/UI/make_register_art.py.
using UnityEngine;

namespace Supermarket
{
    public static class UiArt
    {
        /// <summary>The icon name of the drawn cash register (the checkout button).</summary>
        public const string REGISTER = "register";

        static Texture2D money, register;
        static bool loaded;

        static void Load()
        {
            if (loaded) return;
            loaded = true;
            money = Resources.Load<Texture2D>("UI/money");
            register = Resources.Load<Texture2D>("UI/register");
        }

        public static Texture2D Money { get { Load(); return money; } }
        public static Texture2D Register { get { Load(); return register; } }

        // places in money.png (1024 x 1024), in pixels with y down
        static Rect Px(float x, float y, float w, float h) => new Rect(x / 1024f, 1f - (y + h) / 1024f, w / 1024f, h / 1024f);

        /// <summary>Where the picture of a bill or a coin (in cents) is in the money atlas (uv, y up).</summary>
        static bool MoneyUv(int cents, out Rect uv)
        {
            switch (cents)
            {
                case 100: uv = Px(8, 8, 480, 192); return true;
                case 500: uv = Px(8, 208, 480, 192); return true;
                case 1000: uv = Px(8, 408, 480, 192); return true;
                case 2000: uv = Px(8, 608, 480, 192); return true;
                case 5000: uv = Px(8, 808, 480, 192); return true;
                case 25: uv = Px(520, 8, 224, 224); return true;
                case 10: uv = Px(520, 240, 224, 224); return true;
                case 5: uv = Px(520, 472, 224, 224); return true;
                case 1: uv = Px(520, 704, 224, 224); return true;
            }
            uv = new Rect();
            return false;
        }

        /// <summary>Bills are wide (2.5 : 1), coins are round.</summary>
        public static bool IsBill(int cents) => cents >= 100;

        /// <summary>Draws a bill or a coin as big as fits in r, centred, keeping its shape.</summary>
        public static void DrawMoney(Rect r, int cents)
        {
            var tex = Money;
            if (tex == null || !MoneyUv(cents, out var uv)) return;
            float aspect = IsBill(cents) ? 2.5f : 1f;
            float w = Mathf.Min(r.width, r.height * aspect), h = w / aspect;
            UiKit.Image(new Rect(r.center.x - w / 2, r.center.y - h / 2, w, h), tex, uv);
        }

        /// <summary>The delete key picture of the card terminal (3 : 2).</summary>
        public static void DrawBackspace(Rect r)
        {
            var tex = Money;
            if (tex == null) return;
            float w = Mathf.Min(r.width, r.height * 1.5f), h = w / 1.5f;
            UiKit.Image(new Rect(r.center.x - w / 2, r.center.y - h / 2, w, h), tex, Px(760, 8, 240, 160));
        }

        /// <summary>Draws a button picture (an emoji or REGISTER), `css` big, centred in r.</summary>
        public static void DrawIcon(Rect r, string icon, float css)
        {
            if (string.IsNullOrEmpty(icon)) return;
            float px = css * UiKit.s;
            var ir = new Rect(r.center.x - px / 2, r.center.y - px / 2, px, px);
            if (icon == REGISTER)
            {
                var tex = Register;
                if (tex != null) UiKit.Image(ir, tex, new Rect(0, 0, 1, 1));
                return;
            }
            int tile = Emoji.TileOf(icon);
            if (tile >= 0) Emoji.Icon(ir, tile);
        }

        /// <summary>The picture for an action button from its word (and the prompt's mode and text when a word
        /// means two things); null = no picture.</summary>
        public static string ActionIcon(string label, string mode = null, string text = null)
        {
            switch ((label ?? "").Trim().ToLowerInvariant())
            {
                case "checkout": return REGISTER;
                case "pick up": return "✋";
                case "take": return mode == "mop" ? "🧹" : "✋";
                case "take back": return "↩";
                case "place": return "📦";
                case "price": return "🏷";
                case "throw":
                case "waste":
                case "remove":
                case "empty": return "🗑";
                case "open": return text != null && text.Contains("computer") ? "🖥" : "🔓";
                case "close": return "🔒";
                case "mop": return "🧹";
                case "wipe":
                case "clean": return "🧽";
                case "store": return "📥";
                case "drive": return "🚜";
                case "build": return "🔨";
                case "move": return "🛻";
                case "repair": return "🔧";
                case "return": return "↩";
                case "start": return "▶";
                case "bake": return "🍞";
                case "recycle": return "♻";
                case "drink":
                case "break": return "☕";
                case "buy": return "🍫";
                case "rest": return "🛋";
                case "help": return "🙋";
                case "count": return "💰";
                case "reset": return "⚡";
                case "info": return "ℹ";
                case "expand": return "🏗";
                case "unlock": return "🔓";
                case "stop": return "⛔";
                case "talk": return "💬";
                case "greet": return "👋";
            }
            return null;
        }
    }
}
