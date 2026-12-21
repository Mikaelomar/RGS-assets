// Drawing and input helpers for the IMGUI screens (HUD, phone app, dialogs, menus), in the web version's
// CSS pixels scaled to the screen. Touches do not reach IMGUI (simulateMouseWithTouches is off), so buttons react to
// GameInput taps. Call everything from OnGUI during the Repaint event: Begin() first, then draw.
using System.Collections.Generic;
using UnityEngine;

namespace Supermarket
{
    public static class UiKit
    {
        public static float s = 1;
        public static float alpha = 1;
        public static Font display, body;
        public static GameInput input;
        /// <summary>Safe area in GUI coordinates (y down).</summary>
        public static Rect safe;

        public static readonly Color Ink = Hex("#1d2e3c"), PillBg = new Color(24 / 255f, 40 / 255f, 54 / 255f, 0.9f);
        public static readonly Color Green = Hex("#22a845"), Red = Hex("#c62828"), Blue = Hex("#1e88e5"), Orange = Hex("#ff9800");
        public static readonly Color Grey = Hex("#90a4ae"), Light = Hex("#f4f6f8"), Card = Color.white, Muted = Hex("#5f7383");
        static readonly Color ShadowCol = new Color(0, 0, 0, 0.25f);

        static GUIStyle style;

        struct Group { public Rect screen; public Vector2 origin; }
        static readonly List<Group> groups = new List<Group>();

        public static Color Hex(string h) { ColorUtility.TryParseHtmlString(h, out var c); return c; }

        /// <summary>Starts a frame of UI drawing (scale, fonts, safe area).</summary>
        public static void Begin(GameInput gi)
        {
            input = gi;
            s = gi.touchMode ? Screen.height / 390f : Mathf.Max(1f, Screen.height / 900f);
            // phones in portrait: base the scale on the width instead
            if (gi.touchMode && Screen.height > Screen.width) s = Screen.width / 390f;
            s = Mathf.Clamp(s, 0.75f, 6f);
            var sa = Screen.safeArea;
            // the safe area should come in the game's pixels; when it comes in the screen's own pixels while the game
            // renders below them (GraphicsQuality), scale it down
            if (sa.xMax > Screen.width + 2 || sa.yMax > Screen.height + 2)
            {
                float k = GraphicsQuality.ResScale;
                sa = new Rect(sa.x * k, sa.y * k, sa.width * k, sa.height * k);
            }
            sa = Rect.MinMaxRect(Mathf.Max(0, sa.xMin), Mathf.Max(0, sa.yMin), Mathf.Min(Screen.width, sa.xMax), Mathf.Min(Screen.height, sa.yMax));
            if (sa.width < Screen.width * 0.5f || sa.height < Screen.height * 0.5f) sa = new Rect(0, 0, Screen.width, Screen.height);
            safe = new Rect(sa.x, Screen.height - (sa.y + sa.height), sa.width, sa.height);
            if (display == null) display = Mats.GetFont("LilitaOne");
            if (body == null) body = Mats.GetFont("Nunito-ExtraBold");
            alpha = 1;
            groups.Clear();
        }

        public static Color A(Color c) => new Color(c.r, c.g, c.b, c.a * alpha);

        // ------------------------------------------------------------------ drawing
        public static void Fill(Rect r, Color c, float radiusCss = 0)
        {
            float rad = Mathf.Min(radiusCss * s, Mathf.Min(r.width, r.height) / 2);
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, A(c), 0, rad);
        }

        public static void Outline(Rect r, Color c, float widthCss, float radiusCss = 0)
        {
            float rad = Mathf.Min(radiusCss * s, Mathf.Min(r.width, r.height) / 2);
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, A(c), widthCss * s, rad);
        }

        public static void Panel(Rect r, Color c, float radiusCss = 10, bool shadow = true)
        {
            if (shadow) Fill(new Rect(r.x, r.y + 3 * s, r.width, r.height), ShadowCol, radiusCss);
            Fill(r, c, radiusCss);
        }

        public static void Circle(Vector2 center, float radius, Color c, float outlineCss = 0)
        {
            GUI.DrawTexture(new Rect(center.x - radius, center.y - radius, radius * 2, radius * 2), Texture2D.whiteTexture,
                ScaleMode.StretchToFill, true, 0, A(c), outlineCss * s, radius);
        }

        public static GUIStyle Style(float css, TextAnchor anchor, Color c, Font f = null, bool wrap = false)
        {
            if (style == null) style = new GUIStyle { richText = false, clipping = TextClipping.Overflow };
            style.font = f ?? display;
            style.fontSize = Mathf.Max(6, Mathf.RoundToInt(css * s));
            style.alignment = anchor;
            style.normal.textColor = c;
            style.wordWrap = wrap;
            style.clipping = wrap ? TextClipping.Clip : TextClipping.Overflow;
            return style;
        }

        public static void Text(Rect r, string text, float css, TextAnchor anchor, Color c, bool shadow = false, bool wrap = false, Font f = null)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (Emoji.MaybeEmoji(text))
            {
                // colour emoji come from the icon atlas (one line); wrapped text drops them
                var parts = Emoji.Parse(text);
                if (!wrap && !Emoji.Plain(parts))
                {
                    Emoji.Draw(r, parts, css, css * 1.2f, c, f, anchor, shadow);
                    return;
                }
                text = Emoji.Strip(parts);
                if (text.Length == 0) return;
            }
            if (shadow) GUI.Label(new Rect(r.x, r.y + 1.5f * s, r.width, r.height), text, Style(css, anchor, A(new Color(0, 0, 0, 0.45f)), f, wrap));
            GUI.Label(r, text, Style(css, anchor, A(c), f, wrap));
        }

        public static float TextWidth(string text, float css, Font f = null)
        {
            if (Emoji.MaybeEmoji(text))
            {
                var parts = Emoji.Parse(text);
                if (!Emoji.Plain(parts)) return Emoji.Width(parts, css, css * 1.2f, f);
                text = Emoji.Strip(parts);
            }
            return Style(css, TextAnchor.MiddleLeft, Color.white, f).CalcSize(new GUIContent(text)).x;
        }

        public static float TextHeight(string text, float css, float width, Font f = null)
        {
            if (Emoji.MaybeEmoji(text)) text = Emoji.Strip(Emoji.Parse(text));
            return Style(css, TextAnchor.UpperLeft, Color.white, f, true).CalcHeight(new GUIContent(text), width);
        }

        /// <summary>A modal backdrop that also blocks the world input under it.</summary>
        public static void Backdrop(float dim = 0.55f)
        {
            var r = new Rect(0, 0, Screen.width, Screen.height);
            Fill(r, new Color(0, 0, 0, dim));
            input.SetModal();
        }

        // ------------------------------------------------------------------ input
        /// <summary>Marks a screen area as UI: touches starting there do not walk or look (takes effect next frame).</summary>
        public static void Block(Rect r)
        {
            input.BlockRect(ToScreen(r));
        }

        static Rect ToScreen(Rect r)
        {
            if (groups.Count == 0) return r;
            var g = groups[groups.Count - 1];
            var sr = new Rect(r.x + g.origin.x, r.y + g.origin.y, r.width, r.height);
            // clip to the visible part of the group
            float x0 = Mathf.Max(sr.x, g.screen.x), y0 = Mathf.Max(sr.y, g.screen.y);
            float x1 = Mathf.Min(sr.xMax, g.screen.xMax), y1 = Mathf.Min(sr.yMax, g.screen.yMax);
            return x1 > x0 && y1 > y0 ? Rect.MinMaxRect(x0, y0, x1, y1) : new Rect(0, 0, 0, 0);
        }

        /// <summary>True when a tap ended inside the rect this frame (rect in the current group's coordinates).</summary>
        public static bool Tapped(Rect r)
        {
            var sr = ToScreen(r);
            if (sr.width <= 0) return false;
            return input.Tapped(sr);
        }

        /// <summary>Forgets this frame's taps (after a tap changed the screen, so it does not also hit what is drawn next).</summary>
        public static void ConsumeTaps() => input.taps.Clear();

        /// <summary>Draws a whole texture with rounded corners (radius in screen pixels; half the width = a circle).</summary>
        public static void Picture(Rect r, Texture tex, float radiusPx)
        {
            if (tex == null) return;
            GUI.DrawTexture(r, tex, ScaleMode.StretchToFill, true, 0, A(Color.white), 0, radiusPx);
        }

        /// <summary>Draws a texture region (uv in 0..1, y up) into a rect.</summary>
        public static void Image(Rect r, Texture tex, Rect uv)
        {
            if (tex == null) return;
            var old = GUI.color;
            GUI.color = new Color(1, 1, 1, alpha);
            GUI.DrawTextureWithTexCoords(r, tex, uv, true);
            GUI.color = old;
        }

        /// <summary>A rounded button; returns true when tapped. Disabled buttons are greyed out and never fire.</summary>
        public static bool Button(Rect r, string label, Color bg, float css = 18, bool enabled = true, Color? fg = null, string sound = "click")
        {
            Fill(new Rect(r.x, r.y + 3 * s, r.width, r.height), new Color(0, 0, 0, 0.22f), 10);
            Fill(r, enabled ? bg : Color.Lerp(bg, Grey, 0.7f), 10);
            Text(r, label, css, TextAnchor.MiddleCenter, fg ?? Color.white, false, false);
            if (!enabled || !Tapped(r)) return false;
            if (sound != null) GameAudio.Play(sound);
            return true;
        }

        // ------------------------------------------------------------------ scrolling groups
        /// <summary>Begins a clipped, scrollable area: draw content at y = 0.. in its coordinates, then EndScroll().</summary>
        public static void BeginScroll(Rect r, ref float scroll, float contentH)
        {
            float max = Mathf.Max(0, contentH - r.height);
            var sr = ToScreen(r);
            if (sr.width > 0)
            {
                scroll -= input.ScrollIn(sr);
                scroll = Mathf.Clamp(scroll, 0, max);
            }
            GUI.BeginGroup(r);
            var parentOrigin = groups.Count > 0 ? groups[groups.Count - 1].origin : Vector2.zero;
            groups.Add(new Group { screen = sr, origin = parentOrigin + new Vector2(r.x, r.y - scroll) });
            // GUI.BeginGroup made (r.x, r.y) the origin; shift the content up by the scroll amount
            GUI.BeginGroup(new Rect(0, -scroll, r.width, Mathf.Max(contentH, r.height) + scroll));
        }

        public static void EndScroll()
        {
            GUI.EndGroup();
            GUI.EndGroup();
            if (groups.Count > 0) groups.RemoveAt(groups.Count - 1);
        }

        /// <summary>A thin scroll indicator on the right edge of a scroll area.</summary>
        public static void ScrollBar(Rect r, float scroll, float contentH)
        {
            if (contentH <= r.height + 1) return;
            float h = Mathf.Max(24 * s, r.height * r.height / contentH);
            float y = r.y + (r.height - h) * (scroll / (contentH - r.height));
            Fill(new Rect(r.xMax - 5 * s, y, 3 * s, h), new Color(0, 0, 0, 0.25f), 2);
        }
    }
}
