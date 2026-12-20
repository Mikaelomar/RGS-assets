// Messages for the player: toasts (short notes at the top of the screen), floating "+$2.40" texts at a world
// position, and modal dialogs with buttons. Game code only adds entries here; the HUD draws them.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Supermarket
{
    public enum ToastKind { Info, Good, Bad }

    public static class Toasts
    {
        public class Item { public string text, icon; public ToastKind kind; public float age, life; }
        public static readonly List<Item> items = new List<Item>();

        /// <summary>A note at the top of the screen; icon is an emoji drawn before the text (e.g. "🚚").</summary>
        public static void Show(string text, ToastKind kind = ToastKind.Info, float seconds = 3f, string icon = null)
        {
            if (string.IsNullOrEmpty(text)) return;
            foreach (var it in items)
                if (it.text == text) { it.age = Mathf.Min(it.age, 0.3f); it.life = Mathf.Max(it.life, seconds); return; }
            items.Add(new Item { text = text, icon = icon, kind = kind, life = seconds });
            while (items.Count > 4) items.RemoveAt(0);
        }

        public static void Tick(float dt)
        {
            for (int i = items.Count - 1; i >= 0; i--)
            {
                items[i].age += dt;
                if (items[i].age > items[i].life) items.RemoveAt(i);
            }
        }

        public static void Clear() => items.Clear();
    }

    public static class Floaties
    {
        public class Item { public Vector3 web; public string text; public Color color; public float age; }
        public static readonly List<Item> items = new List<Item>();
        public const float LIFE = 1.4f;
        public static readonly Color Money = UiKit.Hex("#2ecc58"), Xp = UiKit.Hex("#42a5f5"), Bad = UiKit.Hex("#ff5252");
        public static readonly Color Gold = UiKit.Hex("#ffca28");

        /// <summary>Text rising from a web-space position.</summary>
        public static void Add(Vector3 web, string text, Color color)
        {
            items.Add(new Item { web = web, text = text, color = color });
            if (items.Count > 24) items.RemoveAt(0);
        }

        public static void Tick(float dt)
        {
            for (int i = items.Count - 1; i >= 0; i--)
            {
                items[i].age += dt;
                if (items[i].age > LIFE) items.RemoveAt(i);
            }
        }
    }

    /// <summary>Bobbing emoji over places in the world ("⬇" over the tutorial's next target, "📦" over a delivery);
    /// an edge marker turns into an arrow at the screen edge while its place is out of view.</summary>
    public static class Markers
    {
        public class Item { public string id, emoji; public Func<Vector3?> pos; public float ttl; public bool edge; }
        public static readonly List<Item> items = new List<Item>();

        public static void Add(string id, Func<Vector3?> pos, string emoji, float ttl = float.PositiveInfinity, bool edge = false)
        {
            Remove(id);
            items.Add(new Item { id = id, pos = pos, emoji = emoji, ttl = ttl, edge = edge });
        }

        public static void Add(string id, Vector3 web, string emoji, float ttl = float.PositiveInfinity, bool edge = false) =>
            Add(id, () => web, emoji, ttl, edge);

        public static bool Has(string id) => items.Exists(m => m.id == id);

        public static void Remove(string id) => items.RemoveAll(m => m.id == id);

        public static void Tick(float dt)
        {
            for (int i = items.Count - 1; i >= 0; i--)
            {
                items[i].ttl -= dt;
                if (items[i].ttl <= 0) items.RemoveAt(i);
            }
        }

        public static void Clear() => items.Clear();
    }

    /// <summary>Thought and speech bubbles above people's heads ("🛒", "😠 Too slow!").</summary>
    public static class Bubbles
    {
        public class Item { public Agent agent; public string text; public float age, life; }
        public static readonly List<Item> items = new List<Item>();

        public static void Show(Agent agent, string text, float seconds = 2.2f)
        {
            if (agent == null || string.IsNullOrEmpty(text)) return;
            foreach (var it in items)
                if (it.agent == agent)
                {
                    if (it.text != text) it.age = 0;
                    it.text = text;
                    it.life = it.age + seconds;
                    return;
                }
            items.Add(new Item { agent = agent, text = text, life = seconds });
            while (items.Count > 40) items.RemoveAt(0);
        }

        public static void Remove(Agent agent) => items.RemoveAll(it => it.agent == agent);

        public static void Tick(float dt)
        {
            for (int i = items.Count - 1; i >= 0; i--)
            {
                var it = items[i];
                it.age += dt;
                if (it.age > it.life || it.agent == null || it.agent.human == null) items.RemoveAt(i);
            }
        }

        public static void Clear() => items.Clear();
    }

    public class DialogButton
    {
        public string label;
        public Color color;
        public Action onTap;
        /// <summary>Keep the dialog open after the tap (for toggles inside a dialog).</summary>
        public bool keepOpen;
    }

    public class DialogRow
    {
        public string label, value;
        public Color color = UiKit.Ink;
        public bool bold, header;
    }

    public class Dialog
    {
        public string title, subtitle, text;
        public Color accent = UiKit.Blue;
        public readonly List<DialogRow> rows = new List<DialogRow>();
        public readonly List<DialogButton> buttons = new List<DialogButton>();
        public float scroll;
        /// <summary>Big highlighted number under the title (e.g. a level).</summary>
        public string badge;

        public Dialog Row(string label, string value, Color? color = null, bool bold = false)
        {
            rows.Add(new DialogRow { label = label, value = value, color = color ?? UiKit.Ink, bold = bold });
            return this;
        }

        public Dialog Header(string label)
        {
            rows.Add(new DialogRow { label = label, header = true });
            return this;
        }

        public Dialog Button(string label, Color color, Action onTap = null)
        {
            buttons.Add(new DialogButton { label = label, color = color, onTap = onTap });
            return this;
        }
    }

    public static class Dialogs
    {
        public static readonly List<Dialog> queue = new List<Dialog>();
        public static Dialog Current => queue.Count > 0 ? queue[0] : null;
        public static bool Open => queue.Count > 0;

        public static Dialog Show(Dialog d)
        {
            if (d.buttons.Count == 0) d.Button("OK", UiKit.Blue);
            if (UiKit.input != null) UiKit.input.CancelUiTouch();
            queue.Add(d);
            return d;
        }

        /// <summary>Yes / no question.</summary>
        public static void Confirm(string title, string text, string yes, Action onYes, Action onNo = null, string no = "Cancel")
        {
            var d = new Dialog { title = title, text = text };
            d.Button(no, UiKit.Grey, onNo);
            d.Button(yes, UiKit.Green, onYes);
            Show(d);
        }

        public static void Close(Dialog d) => queue.Remove(d);
        public static void Clear() => queue.Clear();
    }
}
