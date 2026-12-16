// In-game HUD (same look as the web version's ui/hud.css): open/closed status, money, level + XP bar, energy,
// day and clock, the menu, crosshair, interaction prompt and action buttons, toasts, floating texts, dialogs,
// the virtual joystick and the run button on phones. Drawn with IMGUI through UiKit; sizes are the web
// version's CSS pixels scaled to the screen.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Supermarket
{
    /// <summary>An on-screen action button (touch) / key hint (desktop) offered by the interaction system.</summary>
    public class HudAction
    {
        public string id, label, key;
        public Color color;
        public bool enabled = true;
    }

    public class Hud : MonoBehaviour
    {
        GameRoot g;
        GameInput input;
        float hintTimer = 10;
        string hint;
        float s => UiKit.s;

        /// <summary>What the crosshair points at ("Pick up Apples box"), set every frame by the interaction system.</summary>
        public string prompt;
        public readonly List<HudAction> actions = new List<HudAction>();
        /// <summary>Action buttons tapped this frame (ids), read by the interaction system.</summary>
        public readonly List<string> tappedActions = new List<string>();
        /// <summary>Extra full-screen UI drawn by other systems (phone app...): returns true while it stays open.</summary>
        public Func<bool> overlay;

        enum Menu { None, Main, Save, Load, NewGame, Settings }
        Menu menu = Menu.None;
        string newName = "SuperMart";
        TouchScreenKeyboard keyboard;
        List<SaveMeta> saves;
        float menuScroll;

        static readonly Color DayRed = UiKit.Hex("#e32b2b"), XpBlue = UiKit.Hex("#2aa8ff");

        public void Init(GameRoot root, GameInput gi)
        {
            g = root;
            input = gi;
            hint = input.touchMode
                ? "Welcome to your store! Drag on the left side to walk and on the right side to look around."
                : "Welcome to your store! WASD walks, Shift runs. Click to look around with the mouse (Esc frees it).";
            if (g.state.day > 1 || g.state.totals.days > 0) hintTimer = 0;
        }

        public bool MenuOpen => menu != Menu.None;

        void Update()
        {
            if (g == null || g.state == null) return;
            hintTimer -= Time.deltaTime;
            tappedActions.Clear();
            // Esc frees the mouse (GameInput) and opens or closes the menu
            if ((Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.Tab)) && overlay == null) ToggleMenu();
            if (menu == Menu.NewGame) TypeName();
        }

        void ToggleMenu()
        {
            if (Dialogs.Open) return;
            menu = menu == Menu.None ? Menu.Main : Menu.None;
            menuScroll = 0;
        }

        void TypeName()
        {
            if (keyboard != null)
            {
                newName = keyboard.text;
                if (keyboard.status != TouchScreenKeyboard.Status.Visible) keyboard = null;
                return;
            }
            foreach (char c in Input.inputString)
            {
                if (c == '\b') { if (newName.Length > 0) newName = newName.Substring(0, newName.Length - 1); }
                else if (c == '\n' || c == '\r') { }
                else if (newName.Length < 22 && !char.IsControl(c)) newName += c;
            }
        }

        string StatusText() => g.state.open ? "OPEN" : g.state.phase == "prep" ? "CLOSED" : "CLOSED · NIGHT";

        // ------------------------------------------------------------------ drawing
        void OnGUI()
        {
            if (g == null || g.state == null || Event.current.type != EventType.Repaint) return;
            UiKit.Begin(input);
            var st = g.state;
            var safe = UiKit.safe;
            float top = safe.y + 8 * s;
            float right = safe.xMax - 10 * s;
            float h = 44 * s;

            // ---------------------------------------------------------------- top bar
            var gearRect = new Rect(right - h, top, h, h);
            var dayRect = new Rect(gearRect.x - 8 * s - 108 * s, top, 108 * s, h);
            var lvlRect = new Rect(dayRect.x - 8 * s - 150 * s, top, 150 * s, h);
            string moneyText = Util.Money(st.money);
            float mw = 54 * s + UiKit.TextWidth(moneyText.Substring(st.money < 0 ? 2 : 1), 22);
            var moneyRect = new Rect(lvlRect.x - 8 * s - mw, top, mw, h);
            var openRect = new Rect(safe.x + 10 * s, top, UiKit.TextWidth(StatusText(), 18) + 28 * s, 36 * s);
            bool modalUi = Dialogs.Open || menu != Menu.None || overlay != null;

            UiKit.Panel(openRect, st.open ? UiKit.Green : UiKit.Red);
            UiKit.Text(openRect, StatusText(), 18, TextAnchor.MiddleCenter, Color.white, true);
            UiKit.Block(openRect);
            if (!modalUi && UiKit.Tapped(openRect)) g.ToggleOpen();

            // end of the day
            if (g.CanEndDay)
            {
                var endRect = new Rect(openRect.x, openRect.yMax + 8 * s, 150 * s, 40 * s);
                UiKit.Block(endRect);
                if (UiKit.Button(endRect, "END DAY", UiKit.Orange, 18) && !modalUi) g.RequestEndDay(false);
            }

            // money
            UiKit.Panel(moneyRect, UiKit.PillBg);
            UiKit.Circle(new Vector2(moneyRect.x + 21 * s, moneyRect.center.y), 13 * s, st.money < 0 ? UiKit.Red : UiKit.Hex("#3ccf5a"));
            UiKit.Text(new Rect(moneyRect.x + 8 * s, moneyRect.y, 26 * s, moneyRect.height), "$", 17, TextAnchor.MiddleCenter, Color.white, true);
            UiKit.Text(new Rect(moneyRect.x + 42 * s, moneyRect.y, moneyRect.width - 46 * s, moneyRect.height), moneyText.Substring(st.money < 0 ? 2 : 1), 22,
                TextAnchor.MiddleLeft, st.money < 0 ? UiKit.Hex("#ff8a80") : Color.white, true);

            // level badge + XP bar + energy
            UiKit.Panel(lvlRect, UiKit.PillBg);
            var badge = new Vector2(lvlRect.x + 21 * s, lvlRect.center.y);
            UiKit.Circle(new Vector2(badge.x, badge.y + 2 * s), 16 * s, UiKit.Hex("#0d5e99"));
            UiKit.Circle(badge, 16 * s, XpBlue);
            UiKit.Text(new Rect(badge.x - 18 * s, lvlRect.y, 36 * s, lvlRect.height), st.level.ToString(), st.level >= 100 ? 12 : 15, TextAnchor.MiddleCenter, Color.white, true);
            var bar = new Rect(lvlRect.x + 44 * s, lvlRect.center.y - 9 * s, lvlRect.width - 54 * s, 12 * s);
            UiKit.Fill(bar, UiKit.Hex("#0b1520"), 6);
            float xpFrac = g.XpFraction();
            if (xpFrac > 0.01f) UiKit.Fill(new Rect(bar.x, bar.y, Mathf.Max(bar.height, bar.width * xpFrac), bar.height), XpBlue, 6);
            var ebar = new Rect(bar.x, bar.yMax + 4 * s, bar.width, 5 * s);
            UiKit.Fill(ebar, UiKit.Hex("#0b1520"), 3);
            float en = Mathf.Clamp01(st.energy / 100f);
            if (en > 0.02f) UiKit.Fill(new Rect(ebar.x, ebar.y, ebar.width * en, ebar.height), en < 0.15f ? UiKit.Red : UiKit.Hex("#ffca28"), 3);

            // day + clock
            UiKit.Panel(dayRect, Color.white, 8);
            var dayTop = new Rect(dayRect.x, dayRect.y, dayRect.width, Mathf.Round(dayRect.height * 0.46f));
            UiKit.Fill(dayTop, DayRed, 8);
            UiKit.Fill(new Rect(dayTop.x, dayTop.yMax - 8 * s, dayTop.width, 8 * s), DayRed);
            UiKit.Text(dayTop, "DAY " + st.day, 15, TextAnchor.MiddleCenter, Color.white);
            UiKit.Text(new Rect(dayRect.x, dayTop.yMax, dayRect.width, dayRect.height - dayTop.height), st.ClockText, 19, TextAnchor.MiddleCenter, UiKit.Ink);

            // menu button
            UiKit.Panel(gearRect, UiKit.PillBg);
            for (int i = -1; i <= 1; i++) UiKit.Fill(new Rect(gearRect.center.x - 10 * s, gearRect.center.y + i * 7 * s - 1.5f * s, 20 * s, 3 * s), Color.white, 1.5f);
            UiKit.Block(gearRect);
            if (UiKit.Tapped(gearRect) && !Dialogs.Open && overlay == null) ToggleMenu();

            if (!modalUi) DrawWorldUi(safe);
            DrawToasts(safe, moneyRect.yMax + 12 * s);

            // ---------------------------------------------------------------- full-screen layers
            if (overlay != null && !overlay()) overlay = null;
            if (menu != Menu.None) DrawMenu(safe);
            if (Dialogs.Open) DrawDialog(Dialogs.Current, safe);
        }

        void DrawWorldUi(Rect safe)
        {
            // floating "+$" texts
            var cam = g.player != null ? g.player.cam : null;
            if (cam != null)
            {
                foreach (var f in Floaties.items)
                {
                    float k = f.age / Floaties.LIFE;
                    var sp = cam.WorldToScreenPoint(WS.U(f.web + new Vector3(0, k * 0.6f, 0)));
                    if (sp.z <= 0.1f) continue;
                    UiKit.alpha = 1 - Mathf.Clamp01((k - 0.6f) / 0.4f);
                    var r = new Rect(sp.x - 100 * s, Screen.height - sp.y - 14 * s, 200 * s, 28 * s);
                    UiKit.Text(r, f.text, 20, TextAnchor.MiddleCenter, f.color, true);
                }
                UiKit.alpha = 1;
            }

            // crosshair
            var c = new Vector2(Screen.width / 2f, Screen.height / 2f);
            bool target = !string.IsNullOrEmpty(prompt);
            UiKit.Circle(c, (target ? 8 : 6) * s, new Color(0, 0, 0, 0.35f));
            UiKit.Circle(c, (target ? 6 : 4) * s, target ? UiKit.Hex("#ffd54f") : Color.white);

            // interaction prompt under the crosshair
            if (target)
            {
                float w = UiKit.TextWidth(prompt, 17) + 28 * s;
                var pr = new Rect(c.x - w / 2, c.y + 28 * s, w, 34 * s);
                UiKit.Panel(pr, UiKit.PillBg, 17, false);
                UiKit.Text(pr, prompt, 17, TextAnchor.MiddleCenter, Color.white);
            }

            // action buttons: a column on the right (touch) or key hints at the bottom (desktop)
            if (actions.Count > 0)
            {
                if (input.touchMode)
                {
                    float bw = 150 * s, bh = 52 * s;
                    float x = safe.xMax - 18 * s - bw, y = safe.yMax - 190 * s - (actions.Count - 1) * (bh + 10 * s);
                    foreach (var a in actions)
                    {
                        var r = new Rect(x, y, bw, bh);
                        UiKit.Block(r);
                        if (UiKit.Button(r, a.label, a.color, 17, a.enabled)) tappedActions.Add(a.id);
                        y += bh + 10 * s;
                    }
                }
                else
                {
                    float total = 0;
                    var widths = new float[actions.Count];
                    for (int i = 0; i < actions.Count; i++) { widths[i] = UiKit.TextWidth($"[{actions[i].key}] {actions[i].label}", 16) + 26 * s; total += widths[i] + 10 * s; }
                    float x = c.x - total / 2, y = safe.yMax - 70 * s;
                    for (int i = 0; i < actions.Count; i++)
                    {
                        var a = actions[i];
                        var r = new Rect(x, y, widths[i], 40 * s);
                        UiKit.Panel(r, a.enabled ? a.color : UiKit.Grey, 10);
                        UiKit.Text(r, $"[{a.key}] {a.label}", 16, TextAnchor.MiddleCenter, Color.white);
                        UiKit.Block(r);
                        if (a.enabled && UiKit.Tapped(r)) tappedActions.Add(a.id);
                        x += widths[i] + 10 * s;
                    }
                }
            }

            // welcome hint
            if (hintTimer > 0 && !string.IsNullOrEmpty(hint))
            {
                UiKit.alpha = Mathf.Clamp01(hintTimer / 0.6f);
                float w = Mathf.Min(420 * s, safe.width - 20 * s);
                var hr = new Rect(safe.xMax - 10 * s - w, safe.y + 64 * s, w, 60 * s);
                UiKit.Panel(hr, new Color(24 / 255f, 40 / 255f, 54 / 255f, 0.92f));
                UiKit.Text(new Rect(hr.x + 14 * s, hr.y, hr.width - 28 * s, hr.height), hint, 15, TextAnchor.MiddleLeft, Color.white, false, true);
                UiKit.alpha = 1;
            }

            if (input.touchMode)
            {
                if (input.joyActive)
                {
                    UiKit.Circle(input.joyCenter, input.joyRadius, new Color(20 / 255f, 30 / 255f, 40 / 255f, 0.18f));
                    UiKit.Circle(input.joyCenter, input.joyRadius, new Color(1, 1, 1, 0.35f), 3);
                    UiKit.Circle(input.joyKnob, input.joyRadius * 0.5f, new Color(40 / 255f, 55 / 255f, 70 / 255f, 0.75f));
                    UiKit.Circle(input.joyKnob, input.joyRadius * 0.5f, new Color(1, 1, 1, 0.6f), 3);
                }
                var runRect = new Rect(safe.xMax - 104 * s, safe.yMax - 104 * s, 72 * s, 72 * s);
                if (g.state.energy <= 0) input.runToggle = false;
                UiKit.Block(runRect);
                UiKit.Circle(runRect.center, runRect.width / 2, input.runToggle ? UiKit.Hex("#ffb300") : UiKit.PillBg);
                UiKit.Text(runRect, "RUN", 17, TextAnchor.MiddleCenter, Color.white, true);
                if (UiKit.Tapped(runRect)) input.runToggle = !input.runToggle;
            }
        }

        void DrawToasts(Rect safe, float y)
        {
            foreach (var t in Toasts.items)
            {
                float a = Mathf.Clamp01(t.age / 0.15f) * Mathf.Clamp01((t.life - t.age) / 0.4f);
                UiKit.alpha = a;
                float maxW = Mathf.Min(560 * s, safe.width - 40 * s);
                float tw = Mathf.Min(maxW - 32 * s, UiKit.TextWidth(t.text, 16));
                float th = UiKit.TextHeight(t.text, 16, tw + 2) + 14 * s;
                var r = new Rect(Screen.width / 2f - (tw + 32 * s) / 2, y, tw + 32 * s, Mathf.Max(38 * s, th));
                Color bg = t.kind == ToastKind.Good ? UiKit.Hex("#1f9e42") : t.kind == ToastKind.Bad ? UiKit.Hex("#c62828") : UiKit.PillBg;
                UiKit.Panel(r, bg, 12);
                UiKit.Text(new Rect(r.x + 16 * s, r.y, r.width - 32 * s, r.height), t.text, 16, TextAnchor.MiddleCenter, Color.white, false, true);
                y += r.height + 8 * s;
            }
            UiKit.alpha = 1;
        }

        // ------------------------------------------------------------------ dialogs
        void DrawDialog(Dialog d, Rect safe)
        {
            UiKit.Backdrop();
            float w = Mathf.Min(540 * s, safe.width - 24 * s);
            float pad = 18 * s;
            float innerW = w - pad * 2;
            float titleH = 52 * s;
            float badgeH = string.IsNullOrEmpty(d.badge) ? 0 : 56 * s;
            float subH = string.IsNullOrEmpty(d.subtitle) ? 0 : 30 * s;
            float textH = string.IsNullOrEmpty(d.text) ? 0 : UiKit.TextHeight(d.text, 16, innerW, UiKit.body) + 10 * s;
            float rowsH = 0;
            foreach (var r in d.rows) rowsH += r.header ? 38 * s : 30 * s;
            float btnH = 54 * s;
            float fixedH = titleH + badgeH + subH + textH + btnH + pad * 3;
            float maxH = safe.height - 24 * s;
            float listH = Mathf.Min(rowsH, Mathf.Max(60 * s, maxH - fixedH));
            float hgt = fixedH + listH;
            var box = new Rect(safe.center.x - w / 2, safe.center.y - hgt / 2, w, hgt);
            UiKit.Panel(box, UiKit.Light, 16);
            var title = new Rect(box.x, box.y, box.width, titleH);
            UiKit.Fill(title, d.accent, 16);
            UiKit.Fill(new Rect(title.x, title.yMax - 16 * s, title.width, 16 * s), d.accent);
            UiKit.Text(title, d.title, 24, TextAnchor.MiddleCenter, Color.white, true);
            float y = title.yMax + pad * 0.6f;
            if (badgeH > 0)
            {
                UiKit.Text(new Rect(box.x, y, box.width, badgeH), d.badge, 44, TextAnchor.MiddleCenter, d.accent, false);
                y += badgeH;
            }
            if (subH > 0)
            {
                UiKit.Text(new Rect(box.x, y, box.width, subH), d.subtitle, 20, TextAnchor.MiddleCenter, UiKit.Muted);
                y += subH;
            }
            if (textH > 0)
            {
                UiKit.Text(new Rect(box.x + pad, y, innerW, textH), d.text, 16, TextAnchor.UpperCenter, UiKit.Ink, false, true, UiKit.body);
                y += textH;
            }
            if (rowsH > 0)
            {
                var area = new Rect(box.x + pad, y, innerW, listH);
                UiKit.BeginScroll(area, ref d.scroll, rowsH);
                float ry = 0;
                foreach (var r in d.rows)
                {
                    if (r.header)
                    {
                        UiKit.Text(new Rect(0, ry + 8 * s, innerW, 28 * s), r.label.ToUpperInvariant(), 16, TextAnchor.MiddleLeft, d.accent);
                        ry += 38 * s;
                        continue;
                    }
                    UiKit.Fill(new Rect(0, ry + 29 * s, innerW, 1 * s), new Color(0, 0, 0, 0.07f));
                    UiKit.Text(new Rect(4 * s, ry, innerW * 0.62f, 30 * s), r.label, 16, TextAnchor.MiddleLeft, UiKit.Ink, false, false, r.bold ? UiKit.display : UiKit.body);
                    UiKit.Text(new Rect(innerW * 0.4f, ry, innerW * 0.6f - 4 * s, 30 * s), r.value, 16, TextAnchor.MiddleRight, r.color, false, false, r.bold ? UiKit.display : UiKit.body);
                    ry += 30 * s;
                }
                UiKit.EndScroll();
                UiKit.ScrollBar(area, d.scroll, rowsH);
                y += listH;
            }
            // buttons
            y += pad * 0.8f;
            int n = d.buttons.Count;
            float gap = 10 * s;
            float bw = (innerW - gap * (n - 1)) / n;
            for (int i = 0; i < n; i++)
            {
                var b = d.buttons[i];
                var r = new Rect(box.x + pad + i * (bw + gap), y, bw, btnH - 8 * s);
                if (UiKit.Button(r, b.label, b.color, n > 2 ? 15 : 18))
                {
                    if (!b.keepOpen) Dialogs.Close(d);
                    b.onTap?.Invoke();
                    break;
                }
            }
        }

        // ------------------------------------------------------------------ pause menu
        void DrawMenu(Rect safe)
        {
            UiKit.Backdrop(0.6f);
            float w = Mathf.Min(460 * s, safe.width - 24 * s);
            float bh = 52 * s, gap = 10 * s, pad = 18 * s;
            var items = new List<(string label, Color color, Action act, bool enabled)>();
            string title = "MENU";
            string sub = null;
            switch (menu)
            {
                case Menu.Main:
                    sub = $"{g.state.storeName} · Day {g.state.day} · Level {g.state.level}";
                    items.Add(("RESUME", UiKit.Green, () => menu = Menu.None, true));
                    items.Add(("SAVE GAME", UiKit.Blue, () => { saves = SaveSystem.List(); menu = Menu.Save; }, true));
                    items.Add(("LOAD GAME", UiKit.Blue, () => { saves = SaveSystem.List(); menu = Menu.Load; }, true));
                    items.Add(("SETTINGS", UiKit.Grey, () => menu = Menu.Settings, true));
                    items.Add(("NEW GAME", UiKit.Orange, () => { newName = "SuperMart"; menu = Menu.NewGame; }, true));
                    break;
                case Menu.Save:
                    title = "SAVE GAME";
                    for (int i = 1; i <= 3; i++)
                    {
                        string slot = "slot" + i;
                        var m = saves.Find(x => x.slot == slot);
                        string label = m != null ? $"SLOT {i}: {m.storeName}" : $"SLOT {i}: empty";
                        items.Add((label, UiKit.Blue, () => { g.Save(slot); saves = SaveSystem.List(); menu = Menu.None; }, true));
                    }
                    items.Add(("BACK", UiKit.Grey, () => menu = Menu.Main, true));
                    break;
                case Menu.Load:
                    title = "LOAD GAME";
                    foreach (var slot in SaveSystem.Slots)
                    {
                        var m = saves.Find(x => x.slot == slot);
                        string name = slot == "auto" ? "AUTOSAVE" : "SLOT " + slot.Substring(4);
                        if (m == null) items.Add(($"{name}: empty", UiKit.Grey, null, false));
                        else items.Add(($"{name}: {m.storeName} · {SaveSystem.Describe(m)}", UiKit.Blue, () =>
                        {
                            menu = Menu.None;
                            Dialogs.Confirm("Load game", $"Load {m.storeName} (day {m.day})? Unsaved progress is lost.", "LOAD", () => g.LoadSlot(slot));
                        }, true));
                    }
                    items.Add(("BACK", UiKit.Grey, () => menu = Menu.Main, true));
                    break;
                case Menu.Settings:
                    title = "SETTINGS";
                    var st = g.settings;
                    items.Add(($"LOOK SPEED: {st.sensitivity:0.0}  (tap to change)", UiKit.Blue, () =>
                    {
                        st.sensitivity = st.sensitivity >= 2.4f ? 0.4f : Mathf.Round((st.sensitivity + 0.2f) * 10) / 10;
                        input.sensitivity = st.sensitivity;
                        SaveSystem.SaveSettings(st);
                    }, true));
                    items.Add(($"FIELD OF VIEW: {st.fov:0}  (tap to change)", UiKit.Blue, () =>
                    {
                        st.fov = st.fov >= 90 ? 60 : st.fov + 5;
                        g.player.cam.fieldOfView = st.fov;
                        SaveSystem.SaveSettings(st);
                    }, true));
                    items.Add(("BACK", UiKit.Grey, () => menu = Menu.Main, true));
                    break;
                case Menu.NewGame:
                    title = "NEW GAME";
                    sub = "Store name: " + newName + (Time.unscaledTime % 1 < 0.5f ? "|" : " ");
                    if (input.touchMode) items.Add(("CHANGE NAME", UiKit.Blue, () => keyboard = TouchScreenKeyboard.Open(newName, TouchScreenKeyboardType.Default, false, false, false, false, "Store name", 22), true));
                    items.Add(("START NEW STORE", UiKit.Orange, () =>
                    {
                        menu = Menu.None;
                        string n = string.IsNullOrWhiteSpace(newName) ? "SuperMart" : newName.Trim();
                        Dialogs.Confirm("New game", $"Start a new store called {n}? The autosave is replaced (manual save slots are kept).", "START", () => g.NewGame(n));
                    }, true));
                    items.Add(("BACK", UiKit.Grey, () => menu = Menu.Main, true));
                    break;
            }
            float headH = 58 * s + (sub != null ? 30 * s : 0);
            float listH = items.Count * (bh + gap);
            float maxH = safe.height - 24 * s;
            float visH = Mathf.Min(listH, maxH - headH - pad * 2);
            var box = new Rect(safe.center.x - w / 2, safe.center.y - (headH + visH + pad * 2) / 2, w, headH + visH + pad * 2);
            UiKit.Panel(box, UiKit.Light, 16);
            UiKit.Text(new Rect(box.x, box.y + 10 * s, box.width, 44 * s), title, 28, TextAnchor.MiddleCenter, UiKit.Ink);
            if (sub != null) UiKit.Text(new Rect(box.x + pad, box.y + 52 * s, box.width - pad * 2, 28 * s), sub, 16, TextAnchor.MiddleCenter, UiKit.Muted, false, false, UiKit.body);
            var area = new Rect(box.x + pad, box.y + headH + pad * 0.5f, box.width - pad * 2, visH);
            UiKit.BeginScroll(area, ref menuScroll, listH);
            float y = 0;
            Action chosen = null;
            foreach (var it in items)
            {
                if (UiKit.Button(new Rect(0, y, area.width, bh), it.label, it.color, it.label.Length > 26 ? 14 : 18, it.enabled)) chosen = it.act;
                y += bh + gap;
            }
            UiKit.EndScroll();
            if (chosen != null) { menuScroll = 0; chosen(); }
        }
    }
}
