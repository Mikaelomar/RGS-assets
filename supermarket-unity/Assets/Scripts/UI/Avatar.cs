// The portrait of Mike, the regional manager on the task card: drawn in code from the same shapes as the web
// version's canvas avatar (game/Tutorial.ts drawAvatar), 4 x 4 supersampled into a 128 x 128 texture.
using System.Collections.Generic;
using UnityEngine;

namespace Supermarket
{
    public static class Avatar
    {
        static Texture2D mike;

        public static Texture2D Mike
        {
            get
            {
                if (mike == null) mike = Render();
                return mike;
            }
        }

        delegate bool Inside(float x, float y);

        static Inside Ellipse(float cx, float cy, float rx, float ry) => (x, y) =>
        {
            float dx = (x - cx) / rx, dy = (y - cy) / ry;
            return dx * dx + dy * dy <= 1;
        };

        static Inside RectAt(float x0, float y0, float w, float h) => (x, y) => x >= x0 && x <= x0 + w && y >= y0 && y <= y0 + h;

        /// <summary>A filled path with the non-zero winding rule (canvas fill()).</summary>
        static Inside Poly(List<Vector2> pts) => (x, y) =>
        {
            int wind = 0;
            for (int i = 0; i < pts.Count; i++)
            {
                Vector2 a = pts[i], b = pts[(i + 1) % pts.Count];
                if (a.y <= y)
                {
                    if (b.y > y && Cross(a, b, x, y) > 0) wind++;
                }
                else if (b.y <= y && Cross(a, b, x, y) < 0) wind--;
            }
            return wind != 0;
        };

        static float Cross(Vector2 a, Vector2 b, float x, float y) => (b.x - a.x) * (y - a.y) - (x - a.x) * (b.y - a.y);

        static void Quad(List<Vector2> pts, Vector2 c, Vector2 to)
        {
            Vector2 from = pts[pts.Count - 1];
            for (int i = 1; i <= 12; i++)
            {
                float t = i / 12f, u = 1 - t;
                pts.Add(u * u * from + 2 * u * t * c + t * t * to);
            }
        }

        static Texture2D Render()
        {
            const int N = 128, SS = 4;
            Color Hex(string h) { ColorUtility.TryParseHtmlString(h, out var c); return c; }
            var hair = Hex("#4a2c1b");
            var skin = Hex("#e2aa86");
            var dark = Hex("#2b1a10");
            // the jacket: a V-neck over the white shirt
            var jacket = new List<Vector2> { new Vector2(44, 104), new Vector2(64, 128), new Vector2(84, 104), new Vector2(90, 128), new Vector2(38, 128) };
            // the beard: four quadratic curves around the chin
            var beard = new List<Vector2> { new Vector2(38, 62) };
            Quad(beard, new Vector2(40, 98), new Vector2(64, 98));
            Quad(beard, new Vector2(88, 98), new Vector2(90, 62));
            Quad(beard, new Vector2(86, 84), new Vector2(64, 86));
            Quad(beard, new Vector2(42, 84), new Vector2(38, 62));
            var shapes = new List<(Inside inside, Color color)>
            {
                (Ellipse(64, 132, 50, 34), Color.white),
                (Poly(jacket), Hex("#1e5fa8")),
                (RectAt(54, 84, 20, 18), skin),
                (Ellipse(64, 62, 27, 32), skin),
                ((x, y) => y <= 40 && Ellipse(64, 40, 29, 17)(x, y), hair),
                (RectAt(35, 38, 58, 8), hair),
                (Poly(beard), hair),
                (Ellipse(53, 60, 5.5f, 4), Color.white),
                (Ellipse(75, 60, 5.5f, 4), Color.white),
                (Ellipse(54, 60, 2.6f, 2.6f), dark),
                (Ellipse(76, 60, 2.6f, 2.6f), dark),
                (RectAt(46, 50, 13, 3), dark),
                (RectAt(69, 50, 13, 3), dark),
                // the smile: an 8 px arc under the nose, 3 px wide
                ((x, y) =>
                {
                    float dx = x - 64, dy = y - 76;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    if (Mathf.Abs(d - 8) > 1.5f) return false;
                    float a = Mathf.Atan2(dy, dx);
                    return a >= 0.2f && a <= Mathf.PI - 0.2f;
                }, Color.white),
                (Ellipse(64, 68, 4, 5), Hex("#d08f6c")),
            };
            Color top = Hex("#5aa9f0"), bottom = Hex("#2f6fb3");
            var px = new Color32[N * N];
            for (int py = 0; py < N; py++)
                for (int pxi = 0; pxi < N; pxi++)
                {
                    Color sum = Color.clear;
                    for (int sy = 0; sy < SS; sy++)
                        for (int sx = 0; sx < SS; sx++)
                        {
                            float x = pxi + (sx + 0.5f) / SS, y = py + (sy + 0.5f) / SS;
                            Color c = Color.Lerp(top, bottom, y / N);
                            foreach (var s in shapes) if (s.inside(x, y)) c = s.color;
                            sum += c;
                        }
                    sum /= SS * SS;
                    sum.a = 1;
                    // canvas y runs down, texture rows run up
                    px[(N - 1 - py) * N + pxi] = sum;
                }
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { name = "avatar_mike", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }
    }
}
