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
        /// <summary>The picture on the button (an emoji or UiArt.REGISTER); null = the word only.</summary>
        public string icon;
        public Color color;
        public bool enabled = true;
    }

    public class Hud : MonoBehaviour
    {
        /// <summary>For filming the game (the test build's bridge): no HUD at all, or no task card, toasts and markers.</summary>
        public static bool hideHud, hideTips;

        GameRoot g;
        GameInput input;
        float hintTimer = 10;
        string hint;
        float s => UiKit.s;

        /// <summary>What the crosshair points at ("Pick up Apples box"), set every frame by the interaction system.</summary>
        public string prompt;
        /// <summary>Second line of the prompt ("12 items · best before day 4").</summary>
        public string promptSub;
        /// <summary>The prompt is a warning (red): the action is not possible or has a cost.</summary>
        public bool promptWarn;
        /// <summary>0..1 progress of a hold action (repair, waste...), negative = none.</summary>
        public float holdProgress = -1;
        public readonly List<HudAction> actions = new List<HudAction>();
        /// <summary>Where each action button was drawn last frame (screen GUI rects), for press / hold detection.</summary>
        readonly Dictionary<string, Rect> actionRects = new Dictionary<string, Rect>();
        Rect appRect, buildRect;
        /// <summary>Action buttons tapped this frame (ids), read by the interaction system.</summary>
        public readonly List<string> tappedActions = new List<string>();
        /// <summary>Extra full-screen UI drawn by other systems (phone app...): returns true while it stays open.</summary>
        public Func<bool> overlay;

        enum Menu { None, Main, Save, Load, NewGame, Settings, Help, Credits }
        Menu menu = Menu.None;
        string newName = "SuperMart";
        bool newTutorial = true;
        // the task card (Mike + the tutorial step or a tip): folded away by tapping Mike
        bool hintCollapsed, hintBadge;
        // at the register the task card is folded into Mike unless the player opens it there (it would hide the belt)
        bool registerCardOpen;
        string hintKey = "";
        Rect cardRect;
        // the daily missions window
        bool missionsOpen;
        float missionsScroll;
        TouchScreenKeyboard keyboard;
        List<SaveMeta> saves;
        float menuScroll;
        // frames per second (settings: SHOW FPS)
        float fpsT, fpsShown;
        int fpsFrames;

        static readonly Color DayRed = UiKit.Hex("#e32b2b"), XpBlue = UiKit.Hex("#2aa8ff");

        public void Init(GameRoot root, GameInput gi)
        {
            g = root;
            input = gi;
            hint = input.touchMode
                ? "Welcome to your store! Drag on the left side to walk and on the right side to look around. Order products with APP."
                : "Welcome! WASD walks, Shift runs, E uses, Q drops, B moves furniture, Tab opens the manager app. Click to look around (Esc frees the mouse).";
            if (g.state.day > 1 || g.state.totals.days > 0) hintTimer = 0;
            try { hintCollapsed = PlayerPrefs.GetInt("sm_hint_collapsed", 0) == 1; } catch { hintCollapsed = false; }
        }

        public bool MenuOpen => menu != Menu.None;

        bool AtRegister => g.checkout != null && g.checkout.PlayerAtRegister;

        /// <summary>The on-screen action button went down this frame (touch).</summary>
        public bool ActionPressed(string id) => actionRects.TryGetValue(id, out var r) && input.UiPressedIn(r);

        /// <summary>The on-screen action button is being held (touch).</summary>
        public bool ActionHeld(string id) => actionRects.TryGetValue(id, out var r) && input.UiHeldIn(r);

        void Update()
        {
            if (g == null || g.state == null) return;
            hintTimer -= Time.deltaTime;
            tappedActions.Clear();
            fpsFrames++;
            fpsT += Time.unscaledDeltaTime;
            if (fpsT >= 0.5f)
            {
                fpsShown = fpsFrames / fpsT;
                fpsFrames = 0;
                fpsT = 0;
            }
            // Esc frees the mouse (GameInput) and opens or closes the menu; Tab opens the manager app
            // (at the register Esc leaves the register instead, see CheckoutSystem)
            if (AtRegister) { }
            else if (missionsOpen && Input.GetKeyDown(KeyCode.Escape)) missionsOpen = false;
            else if (Input.GetKeyDown(KeyCode.Escape) && overlay == null) ToggleMenu();
            else if (Input.GetKeyDown(KeyCode.Tab) && overlay == null && menu == Menu.None && !Dialogs.Open && g.app != null) g.app.Open();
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
            if (g == null || g.state == null || Event.current.type != EventType.Repaint || hideHud) return;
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
            string status = "🏪 " + StatusText();
            var openRect = new Rect(safe.x + 10 * s, top, UiKit.TextWidth(status, 18) + 28 * s, 36 * s);
            bool modalUi = Dialogs.Open || menu != Menu.None || overlay != null;

            UiKit.Panel(openRect, st.open ? UiKit.Green : UiKit.Red);
            UiKit.Text(openRect, status, 18, TextAnchor.MiddleCenter, Color.white, true);
            UiKit.Block(openRect);
            if (!modalUi && UiKit.Tapped(openRect)) { GameAudio.Play("click"); g.ToggleOpen(); }

            // end of the day
            if (g.CanEndDay)
            {
                var endRect = new Rect(openRect.x, openRect.yMax + 8 * s, 150 * s, 40 * s);
                UiKit.Block(endRect);
                if (UiKit.Button(endRect, "🌙 END DAY", UiKit.Orange, 18) && !modalUi) g.RequestEndDay(false);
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
            if (UiKit.Tapped(gearRect) && !Dialogs.Open && overlay == null) { GameAudio.Play("click"); ToggleMenu(); }

            // manager app (orders, prices)
            appRect = new Rect(right - 56 * s, top + h + 10 * s, 56 * s, 56 * s);
            if (!modalUi && !AtRegister)
            {
                // a phone picture with the word under it (the tutorial says "APP")
                UiKit.Circle(appRect.center, appRect.width / 2, UiKit.PillBg);
                UiArt.DrawIcon(new Rect(appRect.x, appRect.y - 5 * s, appRect.width, appRect.height), "📱", 27);
                UiKit.Text(new Rect(appRect.x, appRect.yMax - 19 * s, appRect.width, 13 * s), "APP", 11, TextAnchor.MiddleCenter, Color.white, true);
                int orders = st.orders.Count;
                if (orders > 0)
                {
                    var b = new Vector2(appRect.xMax - 8 * s, appRect.y + 8 * s);
                    UiKit.Circle(b, 11 * s, UiKit.Red);
                    UiKit.Text(new Rect(b.x - 11 * s, b.y - 11 * s, 22 * s, 22 * s), orders.ToString(), 13, TextAnchor.MiddleCenter, Color.white);
                }
                UiKit.Block(appRect);
                if (UiKit.Tapped(appRect) && g.app != null)
                {
                    UiKit.ConsumeTaps();
                    g.app.Open();
                }
                // (not over the action buttons when the box in the hands can be dropped)
                if (!(input.touchMode && actions.Exists(a => a.id == "drop")))
                    DrawRewardOffer(new Rect(appRect.x - 4 * s, appRect.yMax + 10 * s, appRect.width + 8 * s, 40 * s));
            }

            // build mode (move, turn and sell furniture) next to the app button; not during the tutorial
            buildRect = new Rect();
            bool inVehicle = (g.forklift != null && g.forklift.driving) || (g.pallets != null && g.pallets.Pushing);
            if (!modalUi && !AtRegister && !inVehicle && g.build != null && (g.build.Active || g.tutorial == null || !g.tutorial.Active))
            {
                buildRect = new Rect(appRect.x - 10 * s - 56 * s, appRect.y, 56 * s, 56 * s);
                bool on = g.build.Active;
                UiKit.Circle(buildRect.center, buildRect.width / 2, on ? UiKit.Orange : UiKit.PillBg);
                if (on) UiKit.Circle(buildRect.center, buildRect.width / 2, Color.white, 2.5f);
                UiKit.Text(buildRect, "🏗", 24, TextAnchor.MiddleCenter, Color.white);
                if (!input.touchMode)
                    UiKit.Text(new Rect(buildRect.xMax - 20 * s, buildRect.yMax - 20 * s, 18 * s, 18 * s), "B", 12, TextAnchor.MiddleCenter, Color.white, true);
                UiKit.Block(buildRect);
                if (UiKit.Tapped(buildRect))
                {
                    UiKit.ConsumeTaps();
                    g.build.Toggle();
                }
            }

            // daily missions (after the tutorial), next to the OPEN sign
            if (!modalUi && !AtRegister) DrawMissionsButton(new Rect(openRect.xMax + 10 * s, top, h, h));

            // the task card: under the OPEN sign while walking; at the register between its screen and the terminal
            actionRects.Clear();
            cardRect = new Rect();
            if (!modalUi && !hideTips)
            {
                float cardY = openRect.yMax + 8 * s + (g.CanEndDay ? 48 * s : 0);
                if (AtRegister)
                {
                    float left = safe.x + 10 * s + Mathf.Min(260 * s, safe.width * 0.34f) + 12 * s;
                    float rightEdge = safe.xMax - 262 * s;
                    cardRect = DrawTaskCard(rightEdge, top + h + 10 * s, rightEdge - left, false);
                }
                else cardRect = DrawTaskCard(safe.x + 10 * s, cardY, Mathf.Min(420 * s, safe.width * 0.46f), true);
            }
            if (!modalUi) DrawWorldUi(safe);

            // ---------------------------------------------------------------- full-screen layers
            if (overlay != null && !overlay()) overlay = null;
            if (menu != Menu.None) DrawMenu(safe);
            if (Dialogs.Open) DrawDialog(Dialogs.Current, safe);
            if (g.settings != null && g.settings.showFps)
            {
                string fps = Mathf.RoundToInt(fpsShown) + " FPS · " + GraphicsQuality.Level.ToUpperInvariant();
                var fr = new Rect(safe.center.x - 70 * s, safe.yMax - 30 * s, 140 * s, 24 * s);
                UiKit.Panel(fr, new Color(0, 0, 0, 0.45f), 12, false);
                UiKit.Text(fr, fps, 13, TextAnchor.MiddleCenter, fpsShown < 30 ? UiKit.Hex("#ff8a80") : Color.white, false, false, UiKit.body);
            }
            DrawToasts(safe, moneyRect.yMax + 12 * s);
            if (Ads.CountdownLeft > 0)
            {
                UiKit.Backdrop(0.35f);
                string t = "Ad in " + Mathf.CeilToInt(Ads.CountdownLeft) + "…";
                float w = UiKit.TextWidth(t, 22) + 48 * s;
                var r = new Rect(Screen.width / 2f - w / 2, Screen.height / 2f - 28 * s, w, 56 * s);
                UiKit.Panel(r, UiKit.PillBg, 28);
                UiKit.Text(r, t, 22, TextAnchor.MiddleCenter, Color.white);
            }
        }

        /// <summary>A small offer under the APP button: watch a video for free cash (or energy when tired).</summary>
        void DrawRewardOffer(Rect r)
        {
            if (!Ads.RewardedReady || g.state.level < 2) return;
            bool tired = g.state.energy < 25;
            double cash = Ads.RewardCash(g.state.level);
            string label = tired ? "⚡ +" + Mathf.RoundToInt(Ads.rewardEnergy) : "🎁 +" + Util.Money(cash, 0);
            float w = Mathf.Max(r.width, UiKit.TextWidth(label, 15) + 20 * s);
            var br = new Rect(r.xMax - w, r.y, w, r.height);
            UiKit.Block(br);
            if (!UiKit.Button(br, label, UiKit.Hex("#8e24aa"), 15)) return;
            UiKit.ConsumeTaps();
            string what = tired ? $"+{Mathf.RoundToInt(Ads.rewardEnergy)} energy" : Util.Money(cash, 0);
            Dialogs.Confirm(tired ? "Feeling tired?" : "Free cash", $"Watch a short video to get {what}?", "WATCH", () =>
                Ads.ShowRewarded(ok =>
                {
                    if (!ok) return;
                    if (tired)
                    {
                        g.state.energy = Mathf.Min(100, g.state.energy + Ads.rewardEnergy);
                        Toasts.Show($"+{Mathf.RoundToInt(Ads.rewardEnergy)} energy!", ToastKind.Good, 2.5f, "⚡");
                    }
                    else
                    {
                        g.eco.Earn(cash, "ads");
                        Toasts.Show($"You got {Util.Money(cash, 0)}!", ToastKind.Good, 2.5f, "💰");
                    }
                    GameAudio.Play("coins");
                }), null, "NO THANKS");
        }

        void DrawWorldUi(Rect safe)
        {
            var cam = g.player != null ? g.player.cam : null;
            if (cam != null)
            {
                DrawBubbles(cam);
                // floating "+$" texts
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
                if (!AtRegister) DrawMarkers(cam, safe);
            }
            if (AtRegister)
            {
                RegisterUi.Draw(g, safe);
                return;
            }

            // crosshair
            var c = new Vector2(Screen.width / 2f, Screen.height / 2f);
            bool target = !string.IsNullOrEmpty(prompt);
            UiKit.Circle(c, (target ? 8 : 6) * s, new Color(0, 0, 0, 0.35f));
            UiKit.Circle(c, (target ? 6 : 4) * s, target ? (promptWarn ? UiKit.Hex("#ff7043") : UiKit.Hex("#ffd54f")) : Color.white);
            // hold progress: a ring that fills around the crosshair
            if (holdProgress >= 0)
            {
                const int segs = 28;
                int lit = Mathf.Clamp(Mathf.RoundToInt(holdProgress * segs), 0, segs);
                for (int i = 0; i < segs; i++)
                {
                    float a = (i / (float)segs) * Mathf.PI * 2 - Mathf.PI / 2;
                    var pt = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 20 * s;
                    UiKit.Circle(pt, 3 * s, i < lit ? UiKit.Hex("#ffd54f") : new Color(0, 0, 0, 0.35f));
                }
            }

            // interaction prompt under the crosshair (and its second line)
            if (target)
            {
                bool hasSub = !string.IsNullOrEmpty(promptSub);
                float w = Mathf.Max(UiKit.TextWidth(prompt, 17), hasSub ? UiKit.TextWidth(promptSub, 14, UiKit.body) : 0) + 28 * s;
                w = Mathf.Min(w, safe.width - 20 * s);
                var pr = new Rect(c.x - w / 2, c.y + 28 * s, w, (hasSub ? 54 : 34) * s);
                UiKit.Panel(pr, promptWarn ? new Color(0.62f, 0.13f, 0.11f, 0.92f) : UiKit.PillBg, 17, false);
                UiKit.Text(new Rect(pr.x, pr.y + 2 * s, pr.width, 30 * s), prompt, 17, TextAnchor.MiddleCenter, Color.white);
                if (hasSub) UiKit.Text(new Rect(pr.x + 8 * s, pr.y + 28 * s, pr.width - 16 * s, 22 * s), promptSub, 14, TextAnchor.MiddleCenter, UiKit.Hex("#cfd8dc"), false, false, UiKit.body);
            }

            // action buttons: a column on the right (touch) or key hints at the bottom (desktop)
            if (actions.Count > 0)
            {
                if (input.touchMode)
                {
                    // fixed places so a button never moves under the thumb, two rows of columns from the right: the
                    // main action at the bottom right, drop above it, the second action left of the main one, then the rest
                    float bw = 150 * s, bh = 52 * s;
                    int extra = 3;
                    foreach (var a in actions)
                    {
                        int slot = a.id == "act" ? 0 : a.id == "drop" ? 1 : a.id == "alt" ? 2 : extra++;
                        int col = slot / 2, row = slot % 2;
                        float x = safe.xMax - 18 * s - bw - col * (bw + 10 * s);
                        var r = new Rect(x, safe.yMax - 190 * s - row * (bh + 10 * s), bw, bh);
                        UiKit.Block(r);
                        actionRects[a.id] = r;
                        if (PictureButton(r, a.icon, a.label, a.color, a.enabled))
                        {
                            tappedActions.Add(a.id);
                            Haptics.Play("light");
                        }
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

            // welcome hint (left of the app button)
            if (hintTimer > 0 && !string.IsNullOrEmpty(hint) && cardRect.width <= 0 && (g.tutorial == null || !g.tutorial.Active))
            {
                UiKit.alpha = Mathf.Clamp01(hintTimer / 0.6f);
                float hintRight = buildRect.width > 0 ? buildRect.x : appRect.x;
                float w = Mathf.Min(420 * s, hintRight - 20 * s - safe.x);
                var hr = new Rect(hintRight - 10 * s - w, safe.y + 64 * s, w, 60 * s);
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
                if (input.runToggle) UiKit.Circle(runRect.center, runRect.width / 2, Color.white, 2.5f);
                UiArt.DrawIcon(new Rect(runRect.x, runRect.y - 6 * s, runRect.width, runRect.height), "🏃", 36);
                UiKit.Text(new Rect(runRect.x, runRect.yMax - 22 * s, runRect.width, 14 * s), "RUN", 12, TextAnchor.MiddleCenter, Color.white, true);
                if (UiKit.Tapped(runRect)) { input.runToggle = !input.runToggle; GameAudio.Play("click"); }
            }
        }

        /// <summary>An action button: its picture on the left, the word next to it (the word alone when there is no
        /// picture). Returns true when tapped.</summary>
        bool PictureButton(Rect r, string icon, string label, Color bg, bool enabled)
        {
            UiKit.Fill(new Rect(r.x, r.y + 3 * s, r.width, r.height), new Color(0, 0, 0, 0.22f), 10);
            UiKit.Fill(r, enabled ? bg : Color.Lerp(bg, UiKit.Grey, 0.7f), 10);
            if (string.IsNullOrEmpty(icon))
                UiKit.Text(r, label, 17, TextAnchor.MiddleCenter, Color.white);
            else
            {
                const float ic = 32;
                var ir = new Rect(r.x + 5 * s, r.y, (ic + 8) * s, r.height);
                // a light disc behind the picture so it stands out on every button colour
                UiKit.Circle(ir.center, (ic / 2 + 4) * s, new Color(1, 1, 1, 0.28f));
                UiArt.DrawIcon(ir, icon, ic);
                var tr = new Rect(ir.xMax, r.y, r.xMax - ir.xMax - 6 * s, r.height);
                float css = 17;
                while (css > 11 && UiKit.TextWidth(label, css) > tr.width) css -= 1;
                UiKit.Text(tr, label, css, TextAnchor.MiddleCenter, Color.white);
            }
            return enabled && UiKit.Tapped(r);
        }

        // ------------------------------------------------------------------ task card and markers
        /// <summary>Mike's portrait and a bubble with the tutorial step or a tip: Mike at `x` and the bubble to his right
        /// (alignLeft), or Mike ending at `x` with the bubble to his left; at most `maxW` wide.</summary>
        Rect DrawTaskCard(float x, float y, float maxW, bool alignLeft)
        {
            var t = g.tutorial;
            if (t == null || string.IsNullOrEmpty(t.icon) || string.IsNullOrEmpty(t.text))
            {
                hintKey = "";
                return new Rect();
            }
            // at the register the line at the bottom of the screen says what to do, so Mike folds away from the belt
            bool atRegister = AtRegister;
            if (!atRegister) registerCardOpen = false;
            bool collapsed = atRegister ? !registerCardOpen : hintCollapsed;
            string key = t.icon + t.text;
            if (key != hintKey)
            {
                if (collapsed) hintBadge = true;
                hintKey = key;
            }
            if (!collapsed) hintBadge = false;
            string text = Emoji.Strip(Emoji.Parse(t.text)).Trim();
            bool prog = !string.IsNullOrEmpty(t.progress);
            float av = 58 * s, gapA = 8 * s;
            float bh = 0, bw = 0, ic = 28 * s, pad = 12 * s, gap = 10 * s, textW = 0;
            if (!collapsed)
            {
                float bubbleMax = maxW - av - gapA;
                textW = Mathf.Min(bubbleMax - ic - gap - pad * 2, UiKit.TextWidth(text, 15) + 4 * s);
                textW = Mathf.Max(textW, 60 * s);
                float th = UiKit.TextHeight(text, 15, textW);
                bh = Mathf.Max(ic, th + (prog ? 17 * s : 0)) + 16 * s;
                bw = textW + ic + gap + pad * 2;
            }
            // Mike stays at the top; a short bubble is centred on him, a tall one hangs down from his top
            var avatar = new Rect(alignLeft ? x : x - av, y, av, av);
            Rect card = avatar;
            if (!collapsed)
            {
                var bubble = new Rect(alignLeft ? avatar.xMax + gapA : avatar.x - gapA - bw, y + Mathf.Max(0, (av - bh) / 2), bw, bh);
                UiKit.Panel(bubble, new Color(24 / 255f, 40 / 255f, 54 / 255f, 0.92f), 10);
                int tile = Emoji.TileOf(t.icon);
                if (tile >= 0) Emoji.Icon(new Rect(bubble.x + pad, bubble.center.y - ic / 2, ic, ic), tile);
                float tx = bubble.x + pad + ic + gap;
                float th = UiKit.TextHeight(text, 15, textW);
                float ty = bubble.y + 8 * s;
                UiKit.Text(new Rect(tx, ty, textW + 2, th), text, 15, TextAnchor.UpperLeft, Color.white, false, true);
                if (prog) UiKit.Text(new Rect(tx, ty + th + 1 * s, textW, 16 * s), t.progress, 12, TextAnchor.UpperLeft, UiKit.Hex("#9fd1ff"), false, false, UiKit.body);
                UiKit.Block(bubble);
                card = Rect.MinMaxRect(Mathf.Min(bubble.x, avatar.x), Mathf.Min(bubble.y, avatar.y), Mathf.Max(bubble.xMax, avatar.xMax), Mathf.Max(bubble.yMax, avatar.yMax));
            }
            // Mike, with a white ring (tap: fold the card away or bring it back)
            UiKit.Circle(new Vector2(avatar.center.x, avatar.center.y + 3 * s), av / 2, new Color(0, 0, 0, 0.25f));
            UiKit.Circle(avatar.center, av / 2, Color.white);
            var inner = new Rect(avatar.x + 3 * s, avatar.y + 3 * s, av - 6 * s, av - 6 * s);
            UiKit.Circle(inner.center, inner.width / 2, UiKit.Hex("#4a90d9"));
            UiKit.Picture(inner, Avatar.Mike, inner.width / 2);
            if (collapsed && hintBadge)
            {
                float bob = Mathf.Abs(Mathf.Sin(Time.unscaledTime * Mathf.PI)) * 4 * s;
                var b = new Vector2(avatar.xMax - 4 * s, avatar.y + 4 * s - bob);
                UiKit.Circle(b, 11 * s, Color.white);
                UiKit.Circle(b, 9 * s, UiKit.Hex("#ef3b3b"));
                UiKit.Text(new Rect(b.x - 10 * s, b.y - 11 * s, 20 * s, 22 * s), "!", 14, TextAnchor.MiddleCenter, Color.white);
            }
            UiKit.Block(avatar);
            if (UiKit.Tapped(avatar))
            {
                GameAudio.Play("click");
                UiKit.ConsumeTaps();
                hintBadge = false;
                if (atRegister) registerCardOpen = !registerCardOpen;
                else
                {
                    hintCollapsed = !hintCollapsed;
                    try { PlayerPrefs.SetInt("sm_hint_collapsed", hintCollapsed ? 1 : 0); } catch { }
                }
            }
            return card;
        }

        /// <summary>Bobbing emoji over places in the world; edge markers become arrows at the screen edge when out of view.</summary>
        void DrawMarkers(Camera cam, Rect safe)
        {
            if (Markers.items.Count == 0 || hideTips) return;
            float size = 30 * s, m = 40 * s;
            float bob = (0.5f - 0.5f * Mathf.Cos(Time.unscaledTime * Mathf.PI * 2)) * 10 * s;
            foreach (var mk in Markers.items)
            {
                var p = mk.pos != null ? mk.pos() : null;
                if (!p.HasValue) continue;
                var sp = cam.WorldToScreenPoint(WS.U(p.Value));
                bool behind = sp.z <= 0.1f;
                float x = sp.x, y = Screen.height - sp.y;
                bool off = behind || x < m || x > Screen.width - m || y < m || y > Screen.height - m;
                int tile = Emoji.TileOf(mk.emoji);
                if (!off)
                {
                    if (tile >= 0) Emoji.Icon(new Rect(x - size / 2, y - size - bob, size, size), tile);
                    continue;
                }
                if (!mk.edge) continue;
                // an arrow at the screen edge, pointing towards the place
                var c = new Vector2(Screen.width / 2f, Screen.height / 2f);
                var dir = new Vector2(x, y) - c;
                if (behind) dir = -dir;
                if (dir.sqrMagnitude < 1) dir = Vector2.up;
                float hw = Screen.width / 2f - m, hh = Screen.height / 2f - m;
                float k = Mathf.Min(hw / Mathf.Max(1e-3f, Mathf.Abs(dir.x)), hh / Mathf.Max(1e-3f, Mathf.Abs(dir.y)));
                var at = c + dir * k;
                float r = 22 * s;
                UiKit.Circle(new Vector2(at.x, at.y + 2 * s), r, new Color(0, 0, 0, 0.3f));
                UiKit.Circle(at, r, UiKit.Hex("#ffd23f"));
                // the arrow: a "⬇" icon turned towards the target
                float ang = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90;
                var old = GUI.matrix;
                GUIUtility.RotateAroundPivot(ang, at);
                int arrow = Emoji.TileOf("⬇");
                float a = 26 * s;
                if (arrow >= 0) Emoji.Icon(new Rect(at.x - a / 2, at.y - a / 2, a, a), arrow);
                GUI.matrix = old;
            }
        }

        // ------------------------------------------------------------------ daily missions
        void DrawMissionsButton(Rect r)
        {
            var ms = g.missions;
            if (ms == null || ms.State == null) return;
            UiKit.Panel(r, UiKit.Hex("#ffc400"), 14);
            float ic = 32 * s;
            int tile = Emoji.TileOf("🎯");
            if (tile >= 0) Emoji.Icon(new Rect(r.center.x - ic / 2, r.center.y - ic / 2, ic, ic), tile);
            int n = ms.Claimable();
            if (n > 0)
            {
                var b = new Vector2(r.xMax - 4 * s, r.y + 4 * s);
                UiKit.Circle(b, 11 * s, Color.white);
                UiKit.Circle(b, 9 * s, UiKit.Hex("#ef3b3b"));
                UiKit.Text(new Rect(b.x - 10 * s, b.y - 11 * s, 20 * s, 22 * s), n.ToString(), 13, TextAnchor.MiddleCenter, Color.white);
            }
            UiKit.Block(r);
            if (!UiKit.Tapped(r)) return;
            GameAudio.Play("click");
            UiKit.ConsumeTaps();
            OpenMissions();
        }

        public void OpenMissions()
        {
            var ms = g.missions;
            if (ms == null) return;
            ms.Ensure();
            if (ms.State == null)
            {
                Toasts.Show("Finish the tutorial to unlock daily missions", ToastKind.Info, 3, "🎯");
                return;
            }
            missionsOpen = true;
            missionsScroll = 0;
            g.input.CancelUiTouch();
            overlay = DrawMissionsPanel;
        }

        bool DrawMissionsPanel()
        {
            var ms = g.missions;
            var st = ms != null ? ms.State : null;
            if (!missionsOpen || st == null)
            {
                missionsOpen = false;
                return false;
            }
            // a question on top (none today, but keep the app's rule) gets the taps, not the window below it
            List<Vector2> held = null;
            if (Dialogs.Open && g.input.taps.Count > 0)
            {
                held = new List<Vector2>(g.input.taps);
                g.input.taps.Clear();
            }
            UiKit.Backdrop(0.5f);
            var safe = UiKit.safe;
            float w = Mathf.Min(560 * s, safe.width - 24 * s);
            float pad = 14 * s, cardH = 86 * s, gap = 8 * s, headH = 46 * s;
            const string note = "Finish all three missions to start a streak: every day in a row adds +10% to mission rewards (max +50%). Unclaimed rewards are paid automatically the next morning.";
            float noteH = UiKit.TextHeight(note, 12, w - pad * 2, UiKit.body) + 6 * s;
            float contentH = 28 * s + st.list.Count * (cardH + gap) + noteH;
            float bodyH = Mathf.Min(contentH, safe.height - 16 * s - headH - pad * 2);
            var box = new Rect(safe.center.x - w / 2, safe.center.y - (headH + bodyH + pad * 2) / 2, w, headH + bodyH + pad * 2);
            UiKit.Panel(box, UiKit.Light, 16);
            var head = new Rect(box.x, box.y, box.width, headH);
            var gold = UiKit.Hex("#f9a825");
            UiKit.Fill(head, gold, 16);
            UiKit.Fill(new Rect(head.x, head.yMax - 16 * s, head.width, 16 * s), gold);
            UiKit.Text(head, "DAILY MISSIONS", 22, TextAnchor.MiddleCenter, Color.white, true);
            var close = new Rect(head.xMax - headH, head.y, headH, headH);
            UiKit.Fill(new Rect(close.x + 7 * s, close.y + 7 * s, close.width - 14 * s, close.height - 14 * s), UiKit.Red, 8);
            UiKit.Text(close, "X", 20, TextAnchor.MiddleCenter, Color.white);
            if (UiKit.Tapped(close))
            {
                GameAudio.Play("click");
                UiKit.ConsumeTaps();
                missionsOpen = false;
                return false;
            }
            var area = new Rect(box.x + pad, head.yMax + pad, box.width - pad * 2, bodyH);
            UiKit.BeginScroll(area, ref missionsScroll, contentH);
            float y = 0, mul = ms.StreakMul();
            UiKit.Text(new Rect(0, y, area.width, 22 * s), $"Day {st.day} · new missions every morning", 13, TextAnchor.MiddleLeft, UiKit.Muted, false, false, UiKit.body);
            if (st.streak > 0)
                Emoji.Draw(new Rect(0, y, area.width, 22 * s), $"🔥 {st.streak}-day streak · +{Mathf.RoundToInt((mul - 1) * 100)}% rewards", 13, 16, UiKit.Hex("#e65100"), UiKit.body, TextAnchor.MiddleRight);
            y += 28 * s;
            foreach (var m in st.list)
            {
                DrawMissionCard(new Rect(0, y, area.width, cardH), m);
                y += cardH + gap;
            }
            UiKit.Text(new Rect(0, y, area.width, noteH), note, 12, TextAnchor.UpperLeft, UiKit.Muted, false, true, UiKit.body);
            UiKit.EndScroll();
            if (held != null) g.input.taps.AddRange(held);
            return missionsOpen;
        }

        void DrawMissionCard(Rect r, Mission m)
        {
            var ms = g.missions;
            float p = Mathf.Min(m.target, ms.Progress(m));
            float frac = m.done ? 1 : Mathf.Clamp01(p / Mathf.Max(0.0001f, m.target));
            UiKit.Panel(r, m.done ? UiKit.Hex("#effbea") : Color.white, 14);
            float ic = 30 * s;
            int tile = Emoji.TileOf(Missions.Icon(m.kind));
            if (tile >= 0) Emoji.Icon(new Rect(r.x + 12 * s, r.center.y - ic / 2, ic, ic), tile);
            bool claimable = m.done && !m.claimed;
            float rightW = claimable ? 96 * s : 72 * s;
            float x0 = r.x + 12 * s + ic + 12 * s, x1 = r.xMax - 12 * s - rightW - 8 * s, mw = x1 - x0;
            string title = ms.Title(m);
            float tcss = 16;
            while (tcss > 11 && UiKit.TextWidth(title, tcss) > mw) tcss -= 0.5f;
            UiKit.Text(new Rect(x0, r.y + 8 * s, mw + 2, 24 * s), title, tcss, TextAnchor.MiddleLeft, UiKit.Ink);
            var bar = new Rect(x0, r.y + 38 * s, mw, 10 * s);
            UiKit.Fill(bar, UiKit.Hex("#e3e9ee"), 5);
            if (frac > 0.01f) UiKit.Fill(new Rect(bar.x, bar.y, Mathf.Max(bar.height, bar.width * frac), bar.height), UiKit.Hex("#36b24a"), 5);
            string shown = m.kind == "revenue" ? $"{Util.Money(p, 0)} / {Util.Money(m.target, 0)}" : $"{Mathf.FloorToInt(p)} / {Mathf.RoundToInt(m.target)}";
            string extra = m.kind == "happy" ? $" · satisfaction now {Mathf.RoundToInt(ms.Satisfaction())}%" : "";
            var meta = Emoji.Parse($"{shown}{extra} · reward 💵 {Util.Money(ms.CashFor(m), 0)} + ⭐ {m.xp} XP");
            float mcss = 12;
            while (mcss > 9 && Emoji.Width(meta, mcss, mcss + 2, UiKit.body) > mw) mcss -= 0.5f;
            Emoji.Draw(new Rect(x0, r.y + 54 * s, mw, 22 * s), meta, mcss, mcss + 2, UiKit.Hex("#607080"), UiKit.body);
            var right = new Rect(r.xMax - 12 * s - rightW, r.y, rightW, r.height);
            if (m.claimed) Emoji.Draw(right, "✅ Claimed", 14, 16, UiKit.Hex("#2e7d32"), UiKit.body, TextAnchor.MiddleRight);
            else if (claimable)
            {
                bool ad = Ads.RewardedReady;
                float bh = 32 * s;
                var claim = new Rect(right.x, ad ? r.center.y - bh - 3 * s : r.center.y - bh / 2, right.width, bh);
                if (UiKit.Button(claim, "CLAIM", UiKit.Green, 15, sound: null)) ms.Claim(m, false);
                if (ad)
                {
                    var dbl = new Rect(right.x, r.center.y + 3 * s, right.width, bh);
                    if (UiKit.Button(dbl, "", UiKit.Orange, 15)) ms.Claim(m, true);
                    Emoji.Draw(dbl, "📺 x2", 15, 18, Color.white, null, TextAnchor.MiddleCenter);
                }
            }
            else UiKit.Text(right, Mathf.RoundToInt(frac * 100) + "%", 18, TextAnchor.MiddleRight, UiKit.Hex("#90a4ae"));
        }

        void DrawToasts(Rect safe, float y)
        {
            if (hideTips) return;
            // Mike's task card on the left stays readable: the messages go in the free space between the card and
            // the round buttons on the right, or under the card when that space is too narrow (portrait)
            float zoneL = safe.x + 20 * s, zoneR = safe.xMax - 20 * s;
            if (cardRect.width > 0 && cardRect.center.x < Screen.width / 2f && y < cardRect.yMax)
            {
                float l = cardRect.xMax + 12 * s, r = (buildRect.width > 0 ? buildRect.x : appRect.x) - 12 * s;
                if (r - l >= 200 * s)
                {
                    zoneL = l;
                    zoneR = r;
                }
                else y = cardRect.yMax + 8 * s;
            }
            float maxW = Mathf.Min(560 * s, zoneR - zoneL);
            foreach (var t in Toasts.items)
            {
                float a = Mathf.Clamp01(t.age / 0.15f) * Mathf.Clamp01((t.life - t.age) / 0.4f);
                UiKit.alpha = a;
                // the icon: given, or the first emoji of the text
                var parts = Emoji.Parse(t.text);
                int icon = Emoji.TileOf(t.icon);
                if (icon < 0) foreach (var p in parts) if (p.icon >= 0) { icon = p.icon; break; }
                string text = Emoji.Strip(parts).Trim();
                float ic = icon >= 0 ? 24 * s : 0, gap = icon >= 0 ? 10 * s : 0;
                // a long message in a narrow space gets a smaller font rather than many lines
                float css = 16;
                float tw = Mathf.Min(maxW - 32 * s - ic - gap, UiKit.TextWidth(text, css));
                if (UiKit.TextHeight(text, css, tw + 2) > 66 * s)
                {
                    css = 14;
                    tw = Mathf.Min(maxW - 32 * s - ic - gap, UiKit.TextWidth(text, css));
                }
                float th = UiKit.TextHeight(text, css, tw + 2) + 14 * s;
                float w = tw + ic + gap + 32 * s;
                var r = new Rect((zoneL + zoneR) / 2 - w / 2, y, w, Mathf.Max(38 * s, th));
                Color bg = t.kind == ToastKind.Good ? UiKit.Hex("#1f9e42") : t.kind == ToastKind.Bad ? UiKit.Hex("#c62828") : UiKit.PillBg;
                UiKit.Panel(r, bg, 12);
                if (icon >= 0) Emoji.Icon(new Rect(r.x + 14 * s, r.center.y - ic / 2, ic, ic), icon);
                UiKit.Text(new Rect(r.x + 16 * s + ic + gap, r.y, tw + 2, r.height), text, css, TextAnchor.MiddleCenter, Color.white, false, true);
                y += r.height + 8 * s;
            }
            UiKit.alpha = 1;
        }

        /// <summary>Thought and speech bubbles above people's heads (customers' emoji).</summary>
        void DrawBubbles(Camera cam)
        {
            var camPos = cam.transform.position;
            foreach (var b in Bubbles.items)
            {
                var a = b.agent;
                if (a == null || a.hidden || a.human == null) continue;
                var head = People.HeadOf(a) + Vector3.up * 0.35f;
                float dist = Vector3.Distance(camPos, head);
                if (dist > 16) continue;
                var sp = cam.WorldToScreenPoint(head);
                if (sp.z <= 0.2f) continue;
                float k = Mathf.Clamp(5.5f / Mathf.Max(0.5f, dist), 0.55f, 1.15f);
                float fadeIn = Mathf.Clamp01(b.age / 0.18f), fadeOut = Mathf.Clamp01((b.life - b.age) / 0.35f);
                UiKit.alpha = fadeIn * fadeOut * Mathf.Clamp01((16 - dist) / 3f);
                var parts = Emoji.Parse(b.text);
                float css = 14 * k, icss = 24 * k;
                float w = Emoji.Width(parts, css, icss) + 18 * s * k, h = 36 * s * k;
                float pop = 0.7f + 0.3f * Mathf.Clamp01(b.age / 0.15f);
                w *= pop;
                h *= pop;
                float x = sp.x - w / 2, y = Screen.height - sp.y - h;
                // the tail: two small dots under the bubble
                UiKit.Circle(new Vector2(sp.x - 2 * s * k, y + h + 5 * s * k), 4.5f * s * k, Color.white);
                UiKit.Circle(new Vector2(sp.x - 6 * s * k, y + h + 12 * s * k), 2.5f * s * k, Color.white);
                var r = new Rect(x, y, w, h);
                UiKit.Fill(new Rect(r.x, r.y + 2 * s * k, r.width, r.height), new Color(0, 0, 0, 0.18f), 18 * k);
                UiKit.Fill(r, Color.white, 18 * k);
                if (pop > 0.95f) Emoji.Draw(r, parts, css, icss, UiKit.Ink, null, TextAnchor.MiddleCenter);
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
            float bh = 52 * s, gap = 10 * s, pad = 18 * s;
            var items = new List<(string label, Color color, Action act, bool enabled)>();
            string title = "MENU";
            string sub = null;
            // help and credits: rows of text (an icon and a paragraph) above the buttons
            List<(string icon, string text)> info = null;
            switch (menu)
            {
                case Menu.Main:
                    sub = $"{g.state.storeName} · Day {g.state.day} · Level {g.state.level}";
                    items.Add(("RESUME", UiKit.Green, () => menu = Menu.None, true));
                    items.Add(("SAVE GAME", UiKit.Blue, () => { saves = SaveSystem.List(); menu = Menu.Save; }, true));
                    items.Add(("LOAD GAME", UiKit.Blue, () => { saves = SaveSystem.List(); menu = Menu.Load; }, true));
                    items.Add(("SETTINGS", UiKit.Grey, () => menu = Menu.Settings, true));
                    items.Add(("HOW TO PLAY", UiKit.Grey, () => menu = Menu.Help, true));
                    if (g.tutorial != null && g.tutorial.Active)
                        items.Add(("SKIP TUTORIAL", UiKit.Orange, () =>
                        {
                            menu = Menu.None;
                            Dialogs.Confirm("Skip the tutorial?", "Mike stops showing the steps of your first day. Daily missions start right away.", "SKIP", () =>
                            {
                                g.tutorial.Skip();
                                Toasts.Show("Tutorial skipped");
                            });
                        }, true));
                    if (Ads.PrivacyOptionsRequired) items.Add(("PRIVACY SETTINGS", UiKit.Grey, () => { menu = Menu.None; Ads.ShowPrivacyOptions(); }, true));
                    items.Add(("NEW GAME", UiKit.Orange, () => { newName = "SuperMart"; menu = Menu.NewGame; }, true));
                    items.Add(("CREDITS", UiKit.Grey, () => menu = Menu.Credits, true));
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
                    sub = "Tap a setting to change it";
                    var st = g.settings;
                    string q = st.quality == "auto" ? "AUTO (" + GraphicsQuality.Level.ToUpperInvariant() + ")" : st.quality.ToUpperInvariant();
                    items.Add(($"GRAPHICS: {q}", UiKit.Blue, () =>
                    {
                        st.quality = st.quality == "auto" ? "low" : st.quality == "low" ? "medium" : st.quality == "medium" ? "high" : "auto";
                        g.ApplySettings();
                        Toasts.Show(st.quality == "auto" ? "AUTO adjusts the resolution and shadows to keep the game smooth" : $"Graphics: {st.quality.ToUpperInvariant()}", ToastKind.Info, 2.5f, "⚙");
                    }, true));
                    items.Add(($"LOOK SPEED: {st.sensitivity:0.0}", UiKit.Blue, () =>
                    {
                        st.sensitivity = st.sensitivity >= 2.4f ? 0.4f : Mathf.Round((st.sensitivity + 0.2f) * 10) / 10;
                        g.ApplySettings();
                    }, true));
                    // said the way it feels: what moving the finger (or the mouse) up does
                    items.Add(($"{(input.touchMode ? "SWIPE UP" : "MOUSE UP")}: LOOK {(st.invertY ? "DOWN" : "UP")}", UiKit.Blue,
                        () => { st.invertY = !st.invertY; g.ApplySettings(); }, true));
                    items.Add(($"FIELD OF VIEW: {st.fov:0}", UiKit.Blue, () =>
                    {
                        st.fov = st.fov >= 90 ? 60 : st.fov + 5;
                        g.ApplySettings();
                    }, true));
                    items.Add(($"HEAD BOB: {OnOff(st.headBob)}", UiKit.Blue, () => { st.headBob = !st.headBob; g.ApplySettings(); }, true));
                    items.Add(($"SOUND EFFECTS: {Mathf.RoundToInt(st.sfx * 100)}%", UiKit.Blue, () =>
                    {
                        st.sfx = st.sfx >= 0.99f ? 0 : Mathf.Min(1, Mathf.Round((st.sfx + 0.2f) * 5) / 5);
                        g.ApplySettings();
                    }, true));
                    items.Add(($"MUSIC: {Mathf.RoundToInt(st.music * 100)}%", UiKit.Blue, () =>
                    {
                        st.music = st.music >= 0.99f ? 0 : Mathf.Min(1, Mathf.Round((st.music + 0.2f) * 5) / 5);
                        g.ApplySettings();
                    }, true));
                    items.Add(($"STORE ANNOUNCEMENTS: {OnOff(st.announcements)}", UiKit.Blue, () => { st.announcements = !st.announcements; g.ApplySettings(); }, true));
                    if (Application.isMobilePlatform)
                        items.Add(($"VIBRATION: {OnOff(st.vibration)}", UiKit.Blue, () =>
                        {
                            st.vibration = !st.vibration;
                            g.ApplySettings();
                            Haptics.Play("medium");
                        }, true));
                    items.Add(($"SEASONAL EVENTS: {OnOff(st.seasonal)}", UiKit.Blue, () => { st.seasonal = !st.seasonal; g.ApplySettings(); }, true));
                    items.Add(($"SHOW FPS: {OnOff(st.showFps)}", UiKit.Blue, () => { st.showFps = !st.showFps; g.ApplySettings(); }, true));
                    items.Add(("BACK", UiKit.Grey, () => menu = Menu.Main, true));
                    break;
                case Menu.Help:
                    title = "HOW TO PLAY";
                    info = HelpRows();
                    items.Add(("BACK", UiKit.Grey, () => menu = Menu.Main, true));
                    break;
                case Menu.Credits:
                    title = "CREDITS";
                    info = CreditRows;
                    items.Add(("BACK", UiKit.Grey, () => menu = Menu.Main, true));
                    break;
                case Menu.NewGame:
                    title = "NEW GAME";
                    sub = "Store name: " + newName + (Time.unscaledTime % 1 < 0.5f ? "|" : " ");
                    if (input.touchMode) items.Add(("CHANGE NAME", UiKit.Blue, () => keyboard = TouchScreenKeyboard.Open(newName, TouchScreenKeyboardType.Default, false, false, false, false, "Store name", 22), true));
                    items.Add((newTutorial ? "TUTORIAL: ON (recommended)" : "TUTORIAL: OFF", newTutorial ? UiKit.Green : UiKit.Grey, () => newTutorial = !newTutorial, true));
                    items.Add(("START NEW STORE", UiKit.Orange, () =>
                    {
                        menu = Menu.None;
                        string n = string.IsNullOrWhiteSpace(newName) ? "SuperMart" : newName.Trim();
                        bool tut = newTutorial;
                        Dialogs.Confirm("New game", $"Start a new store called {n}? The autosave is replaced (manual save slots are kept).", "START", () => g.NewGame(n, tut));
                    }, true));
                    items.Add(("BACK", UiKit.Grey, () => menu = Menu.Main, true));
                    break;
            }
            float w = Mathf.Min((info != null ? 620 : 460) * s, safe.width - 24 * s);
            float headH = 58 * s + (sub != null ? 30 * s : 0);
            // the info rows: an icon column (none for the credits) and wrapped text
            float innerW = w - pad * 2;
            float iconW = 34 * s, rowGap = 12 * s;
            float infoH = 0;
            var infoHeights = info != null ? new float[info.Count] : null;
            if (info != null)
            {
                for (int i = 0; i < info.Count; i++)
                {
                    float tw = innerW - (info[i].icon != null ? iconW + 10 * s : 0);
                    infoHeights[i] = Mathf.Max(info[i].icon != null ? iconW : 0, UiKit.TextHeight(info[i].text, 16, tw, UiKit.body));
                    infoH += infoHeights[i] + rowGap;
                }
                infoH += 6 * s;
            }
            float listH = infoH + items.Count * (bh + gap);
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
            if (info != null)
            {
                for (int i = 0; i < info.Count; i++)
                {
                    var (icon, text) = info[i];
                    float rh = infoHeights[i];
                    if (icon != null)
                    {
                        Emoji.Icon(new Rect(0, y + 1 * s, iconW, iconW), Emoji.TileOf(icon));
                        UiKit.Text(new Rect(iconW + 10 * s, y, area.width - iconW - 10 * s, rh), text, 16, TextAnchor.UpperLeft, UiKit.Ink, false, true, UiKit.body);
                    }
                    else UiKit.Text(new Rect(0, y, area.width, rh), text, 16, TextAnchor.UpperCenter, UiKit.Ink, false, true, UiKit.body);
                    y += rh + rowGap;
                }
                y += 6 * s;
            }
            foreach (var it in items)
            {
                if (UiKit.Button(new Rect(0, y, area.width, bh), it.label, it.color, it.label.Length > 26 ? 14 : 18, it.enabled)) chosen = it.act;
                y += bh + gap;
            }
            UiKit.EndScroll();
            if (chosen != null) { menuScroll = 0; chosen(); }
        }

        static string OnOff(bool on) => on ? "ON" : "OFF";

        /// <summary>The HOW TO PLAY page (web Menus.help), with the controls of this device.</summary>
        List<(string icon, string text)> HelpRows() => new List<(string icon, string text)>
        {
            ("🕹", input.touchMode
                ? "Drag on the left side of the screen to walk and on the right side to look around. RUN switches running on and off."
                : "WASD walks, Shift runs and the mouse looks around. E = use, F = second action, Q = drop, T = mop, B = build mode, Tab = manager app, Esc = menu."),
            ("✋", "Look at things and use the action buttons. Hold them to fill shelves quickly, mop, repair and clean."),
            ("📦", "Order products in the APP or on the computer. A truck drops the boxes at the yellow delivery spot. Carry them inside and stock the shelves, or store them on the warehouse racks."),
            ("🏷", "Look at a shelf to see its price and tap Price to change it. Too expensive and customers walk away. Sales bring more shoppers."),
            ("🔓", "Tap the CLOSED sign at the top left (or the sign at the entrance) to open the store. Serve customers at the checkout: scan the items, then take card or cash. Exact change earns tips!"),
            ("🧹", "Keep it clean: mop spills and dirty floors, empty the trash bins, clean the restrooms and the fridge glass."),
            ("🧊", "Coolers need power. Broken fridges warm up and food spoils. Repair them fast or hire a technician."),
            ("👥", "From level 5 you can hire cashiers, stockers, cleaners and more. They need breaks, so build a break room!"),
            ("🏗", "The build button next to APP moves, turns and sells furniture. Expand the store and unlock rooms as you level up, all the way to level 500."),
            ("🚜", "Bigger deliveries come on pallets. Move them with the Pallet Jack or drive a forklift (Upgrades in the APP)."),
            ("🌙", "Close at night, finish your work, then tap END DAY. Pay your bills and don't go bankrupt!"),
        };

        static readonly List<(string icon, string text)> CreditRows = new List<(string icon, string text)>
        {
            (null, "Supermarket Life\nby Supermarket Life Games"),
            (null, "Game design, code, 3D models of the store and the town, textures, music and sounds made for this game."),
            (null, "The music is played with the Fluid R3 soundfont by Frank Wen (MIT License)."),
            (null, "The store announcements are spoken by the Kokoro text-to-speech voices by hexgrad (Apache License 2.0)."),
            (null, "People and their motion-captured animations: Microsoft Rocketbox Avatar Library (MIT License)."),
            (null, "Emoji icons: Noto Color Emoji (Apache License 2.0). Fonts: Lilita One and Nunito (SIL Open Font License)."),
            (null, "Made with Unity. All brands and products in the game are fictional."),
        };
    }
}
