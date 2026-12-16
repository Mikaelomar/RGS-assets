// In-game HUD (same look as the web version's ui/hud.css): open/closed status, money, level + XP bar,
// day and clock, menu button, crosshair, the virtual joystick and the run button on phones.
// Drawn with IMGUI; sizes are given in the web version's CSS pixels and scaled to the screen.
using System.Globalization;
using UnityEngine;

namespace Supermarket
{
    public class Hud : MonoBehaviour
    {
        GameRoot g;
        GameInput input;
        GUIStyle textStyle;
        Font display, body;
        float s = 1;
        float alpha = 1;
        Rect safe;
        Rect openRect, moneyRect, lvlRect, dayRect, gearRect, runRect;
        float hintTimer = 10;
        string hint;

        static readonly Color PillBg = new Color(24 / 255f, 40 / 255f, 54 / 255f, 0.88f);
        static readonly Color ShadowCol = new Color(0, 0, 0, 0.25f);
        static readonly Color Green = Hex("#22a845"), Red = Hex("#c62828"), Blue = Hex("#2aa8ff"), DayRed = Hex("#e32b2b"), Ink = Hex("#1d2e3c");

        static Color Hex(string h) { ColorUtility.TryParseHtmlString(h, out var c); return c; }

        public void Init(GameRoot root, GameInput gi)
        {
            g = root;
            input = gi;
            display = Mats.GetFont("LilitaOne");
            body = Mats.GetFont("Nunito-ExtraBold");
            hint = input.touchMode
                ? "Welcome to your store! Drag on the left side to walk and on the right side to look around."
                : "Welcome to your store! WASD walks, Shift runs. Click to look around with the mouse (Esc frees it).";
        }

        // ------------------------------------------------------------------ layout + input (every frame, before OnGUI)
        void Update()
        {
            if (g == null || g.state == null) return;
            s = input.touchMode ? Screen.height / 390f : Mathf.Max(1f, Screen.height / 900f);
            s = Mathf.Clamp(s, 0.75f, 6f);
            var sa = Screen.safeArea;
            safe = new Rect(sa.x, Screen.height - (sa.y + sa.height), sa.width, sa.height);
            float top = safe.y + 8 * s;
            float right = safe.xMax - 10 * s;
            float h = 44 * s;

            gearRect = new Rect(right - h, top, h, h);
            dayRect = new Rect(gearRect.x - 8 * s - 108 * s, top, 108 * s, h);
            lvlRect = new Rect(dayRect.x - 8 * s - 150 * s, top, 150 * s, h);
            float mw = 54 * s + TextWidth(MoneyText(), display, 22);
            moneyRect = new Rect(lvlRect.x - 8 * s - mw, top, mw, h);
            openRect = new Rect(safe.x + 10 * s, top, TextWidth(StatusText(), display, 18) + 28 * s, 36 * s);
            runRect = new Rect(safe.xMax - 104 * s, safe.yMax - 104 * s, 72 * s, 72 * s);

            input.uiRects.Clear();
            input.uiRects.Add(openRect);
            input.uiRects.Add(gearRect);
            if (input.touchMode) input.uiRects.Add(runRect);

            if (input.Tapped(openRect)) g.ToggleOpen();
            if (input.touchMode && input.Tapped(runRect)) input.runToggle = !input.runToggle;
            if (input.Tapped(gearRect)) g.CycleDebugTime();
            hintTimer -= Time.deltaTime;
        }

        string MoneyText() => "$" + g.state.money.ToString("#,0.00", CultureInfo.InvariantCulture);
        string StatusText() => g.state.open ? "OPEN" : g.state.phase == "prep" ? "CLOSED" : "CLOSED · NIGHT";

        float TextWidth(string text, Font f, float css) => Style(f, css, TextAnchor.MiddleLeft, Color.white).CalcSize(new GUIContent(text)).x;

        GUIStyle Style(Font f, float css, TextAnchor anchor, Color c)
        {
            if (textStyle == null) textStyle = new GUIStyle { richText = false, clipping = TextClipping.Overflow };
            textStyle.font = f;
            textStyle.fontSize = Mathf.Max(6, Mathf.RoundToInt(css * s));
            textStyle.alignment = anchor;
            textStyle.normal.textColor = c;
            textStyle.wordWrap = false;
            return textStyle;
        }

        Color A(Color c) => new Color(c.r, c.g, c.b, c.a * alpha);

        void Fill(Rect r, Color c, float radiusCss) =>
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, A(c), 0, Mathf.Min(radiusCss * s, Mathf.Min(r.width, r.height) / 2));

        void Panel(Rect r, Color c, float radiusCss = 10, bool shadow = true)
        {
            if (shadow) Fill(new Rect(r.x, r.y + 3 * s, r.width, r.height), ShadowCol, radiusCss);
            Fill(r, c, radiusCss);
        }

        void Text(Rect r, string text, Font f, float css, TextAnchor anchor, Color c, bool shadow = true, bool wrap = false)
        {
            if (shadow)
            {
                var st = Style(f, css, anchor, A(new Color(0, 0, 0, 0.45f)));
                st.wordWrap = wrap;
                GUI.Label(new Rect(r.x, r.y + 1.5f * s, r.width, r.height), text, st);
            }
            var s2 = Style(f, css, anchor, A(c));
            s2.wordWrap = wrap;
            GUI.Label(r, text, s2);
        }

        void Circle(Vector2 center, float radius, Color c, float outlineCss = 0)
        {
            GUI.DrawTexture(new Rect(center.x - radius, center.y - radius, radius * 2, radius * 2), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, A(c), outlineCss * s, radius);
        }

        // ------------------------------------------------------------------ drawing
        void OnGUI()
        {
            if (g == null || g.state == null || Event.current.type != EventType.Repaint) return;
            var st = g.state;
            alpha = 1;

            // open / closed status (tap to open or close the store)
            Panel(openRect, st.open ? Green : Red);
            Text(openRect, StatusText(), display, 18, TextAnchor.MiddleCenter, Color.white);

            // money
            Panel(moneyRect, PillBg);
            Circle(new Vector2(moneyRect.x + 21 * s, moneyRect.center.y), 13 * s, Hex("#3ccf5a"));
            Text(new Rect(moneyRect.x + 8 * s, moneyRect.y, 26 * s, moneyRect.height), "$", display, 17, TextAnchor.MiddleCenter, Color.white);
            Text(new Rect(moneyRect.x + 42 * s, moneyRect.y, moneyRect.width - 46 * s, moneyRect.height), MoneyText().Substring(1), display, 22, TextAnchor.MiddleLeft, Color.white);

            // level star + XP bar
            Panel(lvlRect, PillBg);
            // level badge (the fonts only carry Latin glyphs, so shapes instead of a star character)
            var badge = new Vector2(lvlRect.x + 21 * s, lvlRect.center.y);
            Circle(new Vector2(badge.x, badge.y + 2 * s), 16 * s, Hex("#0d5e99"));
            Circle(badge, 16 * s, Blue);
            Text(new Rect(badge.x - 18 * s, lvlRect.y, 36 * s, lvlRect.height), st.level.ToString(), display, 15, TextAnchor.MiddleCenter, Color.white);
            var bar = new Rect(lvlRect.x + 44 * s, lvlRect.center.y - 7 * s, lvlRect.width - 54 * s, 14 * s);
            Fill(bar, Hex("#0b1520"), 7);
            float xpFrac = g.XpFraction();
            if (xpFrac > 0.01f) Fill(new Rect(bar.x, bar.y, Mathf.Max(bar.height, bar.width * xpFrac), bar.height), Blue, 7);

            // day + clock
            Panel(dayRect, Color.white, 8);
            var dayTop = new Rect(dayRect.x, dayRect.y, dayRect.width, Mathf.Round(dayRect.height * 0.46f));
            Fill(dayTop, DayRed, 8);
            Fill(new Rect(dayTop.x, dayTop.yMax - 8 * s, dayTop.width, 8 * s), DayRed, 0);
            Text(dayTop, "DAY " + st.day, display, 15, TextAnchor.MiddleCenter, Color.white, false);
            Text(new Rect(dayRect.x, dayTop.yMax, dayRect.width, dayRect.height - dayTop.height), st.ClockText, display, 19, TextAnchor.MiddleCenter, Ink, false);

            // menu
            Panel(gearRect, PillBg);
            for (int i = -1; i <= 1; i++) Fill(new Rect(gearRect.center.x - 10 * s, gearRect.center.y + i * 7 * s - 1.5f * s, 20 * s, 3 * s), Color.white, 1.5f);

            // crosshair
            var c = new Vector2(Screen.width / 2f, Screen.height / 2f);
            Circle(c, 6 * s, new Color(0, 0, 0, 0.35f));
            Circle(c, 4 * s, Color.white);

            // welcome hint
            if (hintTimer > 0 && !string.IsNullOrEmpty(hint))
            {
                alpha = Mathf.Clamp01(hintTimer / 0.6f);
                var hr = new Rect(safe.xMax - 10 * s - 420 * s, moneyRect.yMax + 14 * s, 420 * s, 60 * s);
                Panel(hr, new Color(24 / 255f, 40 / 255f, 54 / 255f, 0.92f));
                Text(new Rect(hr.x + 14 * s, hr.y, hr.width - 28 * s, hr.height), hint, display, 15, TextAnchor.MiddleLeft, Color.white, false, true);
                alpha = 1;
            }

            if (input.touchMode)
            {
                if (input.joyActive)
                {
                    Circle(input.joyCenter, input.joyRadius, new Color(20 / 255f, 30 / 255f, 40 / 255f, 0.18f));
                    Circle(input.joyCenter, input.joyRadius, new Color(1, 1, 1, 0.35f), 3);
                    Circle(input.joyKnob, input.joyRadius * 0.5f, new Color(40 / 255f, 55 / 255f, 70 / 255f, 0.75f));
                    Circle(input.joyKnob, input.joyRadius * 0.5f, new Color(1, 1, 1, 0.6f), 3);
                }
                Circle(runRect.center, runRect.width / 2, input.runToggle ? Hex("#ffb300") : PillBg);
                Text(runRect, "RUN", display, 17, TextAnchor.MiddleCenter, Color.white);
            }
        }
    }
}
