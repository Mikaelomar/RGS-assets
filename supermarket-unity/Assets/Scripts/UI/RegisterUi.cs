// The player's register (port of the web version's register overlay): the register screen with the scanned
// items and the total (during a cash payment: received, total, change and what is given so far), the LEAVE
// button, the line that says what to do next, the card terminal with its number keys, the change panel with
// pictures of the bills and coins, the product-return panel and the printed receipt.
// Scanning happens in the world: tapping (or clicking) the products on the belt (CheckoutSystem).
// Made easy enough for children: big numbers, money pictures, the next bill or coin to give shines.
using UnityEngine;

namespace Supermarket
{
    public static class RegisterUi
    {
        static float s => UiKit.s;
        static readonly Color ScreenBg = UiKit.Hex("#0f1c26"), ScreenInk = UiKit.Hex("#b9f6ca"), ScreenDim = UiKit.Hex("#6f8f86");
        static readonly Color Device = UiKit.Hex("#263238"), Lcd = UiKit.Hex("#d7ecd9"), LcdInk = UiKit.Hex("#16302a");
        static readonly Color PanelBg = UiKit.Hex("#1c3550"), Cell = new Color(1, 1, 1, 0.1f), Shine = UiKit.Hex("#ffd54f");
        static readonly Color ChangeCol = UiKit.Hex("#ffd54f"), GoodCol = UiKit.Hex("#69f0ae"), BadCol = UiKit.Hex("#ff8a80");

        public static void Draw(GameRoot g, Rect safe)
        {
            var co = g.checkout;
            var c = co.active;
            if (c == null) return;
            bool portrait = Screen.height > Screen.width;
            float topY = safe.y + (g.CanEndDay ? 104 : 60) * s;
            var cu = c.serving;
            bool cash = c.phase == CoPhase.Pay && cu != null && !cu.payByCard;
            bool card = c.phase == CoPhase.Pay && cu != null && cu.payByCard;

            // ---------------------------------------------------------------- the register screen
            float sw = Mathf.Min(260 * s, safe.width * (portrait ? 0.62f : 0.34f));
            var scr = cash ? DrawCashScreen(co, c, new Vector2(safe.x + 10 * s, topY), sw) : DrawItemScreen(c, new Vector2(safe.x + 10 * s, topY), sw, portrait);

            // ---------------------------------------------------------------- LEAVE
            // landscape: top right under the menu button, clear of the card terminal and the change panel
            var leave = new Rect(safe.xMax - 122 * s, portrait ? safe.y + safe.height * 0.3f : safe.y + 60 * s, 112 * s, 50 * s);
            UiKit.Block(leave);
            if (UiKit.Button(leave, g.input.touchMode ? "🚪 LEAVE" : "LEAVE (Q)", UiKit.Hex("#e53935"), g.input.touchMode ? 17 : 15))
            {
                UiKit.ConsumeTaps();
                co.Leave();
                return;
            }

            // ---------------------------------------------------------------- what to do now
            float bottom = safe.yMax - 10 * s;
            var side = new Rect();
            if (cash) side = DrawChangePanel(co, c, safe, portrait, leave.yMax + 8 * s);
            else if (card) side = DrawTerminal(co, c, safe, portrait);
            else if (c.phase == CoPhase.Return && cu != null) bottom = DrawReturn(g, c, safe);

            string help = co.HelpText();
            if (!string.IsNullOrEmpty(help))
            {
                // under the panels in portrait; left of them in landscape
                float left = safe.x + 10 * s, right = safe.xMax - 10 * s;
                if (side.width > 0)
                {
                    if (portrait) bottom = side.y - 4 * s;
                    else right = side.x - 10 * s;
                }
                float css = 16;
                while (css > 11 && UiKit.TextWidth(help, css) + 36 * s > right - left) css -= 1;
                float hw = Mathf.Min(UiKit.TextWidth(help, css) + 36 * s, right - left);
                var hr = new Rect((left + right) / 2 - hw / 2, bottom - 44 * s, hw, 38 * s);
                UiKit.Panel(hr, UiKit.PillBg, 19, false);
                UiKit.Text(hr, help, css, TextAnchor.MiddleCenter, Color.white);
            }

            // ---------------------------------------------------------------- the receipt
            var rc = co.receipt;
            if (rc != null) DrawReceipt(rc, new Vector2(scr.xMax + 10 * s, topY), safe);
        }

        static float Pulse(float speed = 6) => 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * speed);

        // ------------------------------------------------------------------ the register screen
        static Rect ScreenHeader(Counter c, Rect scr)
        {
            UiKit.Panel(scr, ScreenBg, 10);
            UiKit.Block(scr);
            int waiting = c.queue.Count;
            var hr = new Rect(scr.x + 12 * s, scr.y + 4 * s, scr.width - 24 * s, 22 * s);
            UiKit.Text(hr, "REGISTER " + Mathf.Max(1, c.signNo), 13, TextAnchor.MiddleLeft, ScreenDim, false, false, UiKit.body);
            UiKit.Text(hr, waiting > 0 ? $"QUEUE {waiting}" : "", 13, TextAnchor.MiddleRight, waiting >= 4 ? BadCol : ScreenDim, false, false, UiKit.body);
            return hr;
        }

        /// <summary>The scanned items and the total.</summary>
        static Rect DrawItemScreen(Counter c, Vector2 at, float sw, bool portrait)
        {
            int shown = Mathf.Min(c.lines.Count, portrait ? 5 : 7);
            float lineH = 20 * s;
            var scr = new Rect(at.x, at.y, sw, 30 * s + Mathf.Max(1, shown) * lineH + 46 * s);
            ScreenHeader(c, scr);
            float ly = scr.y + 28 * s;
            if (c.lines.Count == 0)
                UiKit.Text(new Rect(scr.x + 12 * s, ly, scr.width - 24 * s, lineH), c.serving != null ? "Ready to scan" : "Waiting for customers", 14,
                    TextAnchor.MiddleLeft, ScreenDim, false, false, UiKit.body);
            for (int i = c.lines.Count - shown; i < c.lines.Count; i++)
            {
                var l = c.lines[i];
                var lr = new Rect(scr.x + 12 * s, ly, scr.width - 24 * s, lineH);
                string price = Util.Money(l.price);
                float pw = UiKit.TextWidth(price, 14, UiKit.body) + 8 * s;
                UiKit.Text(new Rect(lr.x, lr.y, lr.width - pw, lr.height), Clip(l.name, lr.width - pw, 14), 14, TextAnchor.MiddleLeft,
                    l.price < 0 ? UiKit.Hex("#ffcc80") : ScreenInk, false, false, UiKit.body);
                UiKit.Text(lr, price, 14, TextAnchor.MiddleRight, l.price < 0 ? UiKit.Hex("#ffcc80") : ScreenInk, false, false, UiKit.body);
                ly += lineH;
            }
            if (c.lines.Count == 0) ly += lineH;
            UiKit.Fill(new Rect(scr.x + 10 * s, ly + 4 * s, scr.width - 20 * s, 1.5f * s), ScreenDim);
            UiKit.Text(new Rect(scr.x + 12 * s, ly + 8 * s, scr.width - 24 * s, 32 * s), "TOTAL", 16, TextAnchor.MiddleLeft, ScreenDim);
            UiKit.Text(new Rect(scr.x + 12 * s, ly + 8 * s, scr.width - 24 * s, 32 * s), Util.Money(c.scannedTotal), 24, TextAnchor.MiddleRight, ScreenInk);
            return scr;
        }

        /// <summary>Cash payment: what the customer gave, the total, the change and what is counted out so far (tap a
        /// bill or coin in the tray to take it back).</summary>
        static Rect DrawCashScreen(CheckoutSystem co, Counter c, Vector2 at, float sw)
        {
            int due = co.DueCents(c), given = co.GivenCents;
            var scr = new Rect(at.x, at.y, sw, 214 * s);
            ScreenHeader(c, scr);
            float x = scr.x + 12 * s, w = scr.width - 24 * s, y = scr.y + 26 * s;
            UiKit.Text(new Rect(x, y, w, 22 * s), "💵 CASH PAYMENT", 15, TextAnchor.MiddleLeft, Color.white);
            y += 26 * s;
            void Row(string label, string value, float css, Color col)
            {
                var r = new Rect(x, y, w, (css + 8) * s);
                UiKit.Text(r, label, 13, TextAnchor.MiddleLeft, ScreenDim, false, false, UiKit.body);
                UiKit.Text(r, value, css, TextAnchor.MiddleRight, col);
                y += (css + 8) * s;
            }
            Row("RECEIVED", Util.Money(c.cashGiven), 19, ScreenInk);
            Row("TOTAL", Util.Money(c.scannedTotal), 19, ScreenInk);
            UiKit.Fill(new Rect(x - 2 * s, y + 1 * s, w + 4 * s, 1.5f * s), ScreenDim);
            y += 4 * s;
            Row("CHANGE", Util.Money(due / 100.0), 25, ChangeCol);
            Color gc = co.tooMuchT > 0 || given > due ? BadCol : given == due ? GoodCol : Color.white;
            Row(co.tooMuchT > 0 ? "TOO MUCH!" : "GIVING", Util.Money(given / 100.0), 21, gc);

            // the tray: small pictures of the counted bills and coins
            var tray = new Rect(x - 2 * s, y + 2 * s, w + 4 * s, scr.yMax - y - 10 * s);
            UiKit.Fill(tray, new Color(1, 1, 1, 0.07f), 6);
            if (co.given.Count == 0)
            {
                UiKit.Text(tray, due > 0 ? "Tap the money to give change" : "No change needed", 12, TextAnchor.MiddleCenter, ScreenDim, false, false, UiKit.body);
                return scr;
            }
            float tx = tray.x + 4 * s, th = tray.height - 6 * s;
            for (int i = 0; i < co.given.Count; i++)
            {
                int p = co.given[i];
                bool bill = UiArt.IsBill(p);
                float pw = bill ? th * 2.5f : th, step = bill ? th * 1.2f : th * 0.62f;
                if (tx + pw > tray.xMax - 4 * s)
                {
                    UiKit.Text(new Rect(tx, tray.y, tray.xMax - tx, tray.height), "…", 14, TextAnchor.MiddleLeft, Color.white);
                    break;
                }
                var pr = new Rect(tx, tray.y + 3 * s, pw, th);
                UiArt.DrawMoney(pr, p);
                tx += step;
            }
            // a tap on the tray gives back the last piece
            if (UiKit.Tapped(tray))
            {
                UiKit.ConsumeTaps();
                co.RemoveGiven(co.given.Count - 1);
            }
            return scr;
        }

        static string Clip(string t, float maxW, float css)
        {
            if (UiKit.TextWidth(t, css, UiKit.body) <= maxW) return t;
            while (t.Length > 3 && UiKit.TextWidth(t + "…", css, UiKit.body) > maxW) t = t.Substring(0, t.Length - 1);
            return t + "…";
        }

        // ------------------------------------------------------------------ card terminal
        static readonly string[] Keys = { "1", "2", "3", "4", "5", "6", "7", "8", "9", ".", "0", "<" };

        /// <summary>The card terminal: the total, the amount typed so far and number keys; OK sends it to the card.</summary>
        static Rect DrawTerminal(CheckoutSystem co, Counter c, Rect safe, bool portrait)
        {
            float w = Mathf.Min(330 * s, safe.width - 20 * s), h = 250 * s;
            var r = portrait
                ? new Rect(safe.center.x - w / 2, safe.yMax - h - 64 * s, w, h)
                : new Rect(safe.xMax - w - 12 * s, safe.yMax - h - 10 * s, w, h);
            UiKit.Panel(r, Device, 18);
            UiKit.Block(r);
            UiKit.Text(new Rect(r.x, r.y + 5 * s, r.width, 24 * s), "💳 CARD TERMINAL", 14, TextAnchor.MiddleCenter, UiKit.Hex("#b0bec5"));
            bool typing = co.posState == 0;

            // the screen
            float lw = Mathf.Min(140 * s, r.width * 0.43f);
            var lcd = new Rect(r.x + 12 * s, r.y + 32 * s, lw, 150 * s);
            bool wrong = co.cardWrongT > 0;
            UiKit.Fill(lcd, wrong ? Color.Lerp(Lcd, UiKit.Hex("#ffcdd2"), Pulse(10)) : Lcd, 8);
            float ly = lcd.y + 4 * s;
            UiKit.Text(new Rect(lcd.x, ly, lcd.width, 16 * s), "TOTAL", 11, TextAnchor.MiddleCenter, LcdInk, false, false, UiKit.body);
            UiKit.Text(new Rect(lcd.x, ly + 14 * s, lcd.width, 28 * s), Util.Money(c.scannedTotal), 22, TextAnchor.MiddleCenter, LcdInk);
            UiKit.Fill(new Rect(lcd.x + 10 * s, ly + 46 * s, lcd.width - 20 * s, 1.5f * s), new Color(LcdInk.r, LcdInk.g, LcdInk.b, 0.35f));
            UiKit.Text(new Rect(lcd.x, ly + 50 * s, lcd.width, 16 * s), "TYPE THE TOTAL", 10, TextAnchor.MiddleCenter, LcdInk, false, false, UiKit.body);
            var entry = new Rect(lcd.x + 8 * s, ly + 68 * s, lcd.width - 16 * s, 38 * s);
            UiKit.Fill(entry, Color.white, 6);
            bool match = co.CardEntryMatches;
            if (typing && match) UiKit.Outline(entry, UiKit.Green, 2.5f, 6);
            string shown = co.cardEntry.Length > 0 ? "$" + co.cardEntry : "";
            if (typing && Mathf.Repeat(Time.unscaledTime, 1f) < 0.55f) shown += "|";
            if (co.cardEntry.Length == 0 && !typing) shown = Util.Money(c.scannedTotal);
            float ecss = 24;
            while (ecss > 13 && UiKit.TextWidth(shown, ecss) > entry.width - 8 * s) ecss -= 1;
            UiKit.Text(entry, shown, ecss, TextAnchor.MiddleCenter, LcdInk);
            string status;
            Color sc = LcdInk;
            if (co.posState == 1) status = "Tap card…";
            else if (co.posState == 2) { status = "APPROVED ✅"; sc = UiKit.Hex("#1b7a35"); }
            else if (wrong) { status = "Not quite! Try again"; sc = UiKit.Red; }
            else if (match) { status = "Now tap OK"; sc = UiKit.Hex("#1b7a35"); }
            else status = co.cardEntry.Length == 0 ? "Use the number keys" : "Keep typing…";
            UiKit.Text(new Rect(lcd.x, lcd.yMax - 36 * s, lcd.width, 28 * s), status, 13, TextAnchor.MiddleCenter, sc);

            // OK under the screen
            var ok = new Rect(lcd.x, lcd.yMax + 8 * s, lcd.width, r.yMax - lcd.yMax - 18 * s);
            bool okOn = typing && co.cardEntry.Length > 0;
            if (okOn && match) UiKit.Fill(new Rect(ok.x - 4 * s, ok.y - 4 * s, ok.width + 8 * s, ok.height + 8 * s), new Color(Shine.r, Shine.g, Shine.b, 0.35f + 0.5f * Pulse()), 13);
            if (UiKit.Button(ok, co.posState == 0 ? "OK" : co.posState == 1 ? "WAITING…" : "PAID", UiKit.Green, 22, okOn, sound: null))
            {
                UiKit.ConsumeTaps();
                co.CardOk();
            }

            // the number keys
            float kx = lcd.xMax + 12 * s, kw = r.xMax - 12 * s - kx, gap = 6 * s;
            float bw = (kw - 2 * gap) / 3, bh = (r.yMax - 10 * s - lcd.y - 3 * gap) / 4;
            for (int i = 0; i < Keys.Length; i++)
            {
                var kr = new Rect(kx + (i % 3) * (bw + gap), lcd.y + (i / 3) * (bh + gap), bw, bh);
                string k = Keys[i];
                bool del = k == "<";
                if (UiKit.Button(kr, del ? "" : k, del ? UiKit.Hex("#ffcc80") : Color.white, 24, typing, UiKit.Ink, null))
                {
                    UiKit.ConsumeTaps();
                    co.CardKey(k);
                }
                if (del) UiArt.DrawBackspace(new Rect(kr.x + kr.width * 0.22f, kr.y + kr.height * 0.22f, kr.width * 0.56f, kr.height * 0.56f));
            }
            return r;
        }

        // ------------------------------------------------------------------ change panel
        /// <summary>The change panel: pictures of the bills and coins (tap to give one; the next one to give shines),
        /// RESET, HELP (counts the rest) and OK. Returns where it was drawn.</summary>
        static Rect DrawChangePanel(CheckoutSystem co, Counter c, Rect safe, bool portrait, float minY)
        {
            int due = co.DueCents(c), given = co.GivenCents, next = co.NextPieceCents();
            float w = Mathf.Min(340 * s, safe.width - 20 * s), h = 258 * s;
            var r = portrait
                ? new Rect(safe.center.x - w / 2, safe.yMax - h - 10 * s, w, h)
                : new Rect(safe.xMax - w - 12 * s, Mathf.Max(minY, safe.yMax - h - 6 * s), w, h);
            UiKit.Panel(r, PanelBg, 14);
            UiKit.Block(r);
            float x = r.x + 12 * s, iw = r.width - 24 * s, y = r.y + 8 * s;
            UiKit.Text(new Rect(x, y, iw, 22 * s), "GIVE THE CHANGE", 17, TextAnchor.MiddleCenter, Color.white);
            y += 28 * s;
            float pulse = Pulse();

            // bills: $1 $5 $10 / $20 $50 and what is given so far
            float gap = 8 * s, cw = (iw - 2 * gap) / 3, ch = 44 * s;
            int[] bills = { 100, 500, 1000, 2000, 5000 };
            for (int i = 0; i < 6; i++)
            {
                var cr = new Rect(x + (i % 3) * (cw + gap), y + (i / 3) * (ch + 6 * s), cw, ch);
                if (i == 5)
                {
                    // GIVING so far, next to the money
                    UiKit.Fill(cr, new Color(0, 0, 0, 0.25f), 8);
                    Color gc = co.tooMuchT > 0 ? BadCol : given == due ? GoodCol : Color.white;
                    UiKit.Text(new Rect(cr.x, cr.y + 2 * s, cr.width, 14 * s), co.tooMuchT > 0 ? "TOO MUCH!" : "GIVING", 10, TextAnchor.MiddleCenter,
                        co.tooMuchT > 0 ? BadCol : UiKit.Hex("#b0bec5"), false, false, UiKit.body);
                    UiKit.Text(new Rect(cr.x, cr.y + 14 * s, cr.width, cr.height - 16 * s), Util.Money(given / 100.0), 18, TextAnchor.MiddleCenter, gc);
                    continue;
                }
                MoneyCell(co, cr, bills[i], next == bills[i], pulse);
            }
            y += 2 * ch + 6 * s + 8 * s;

            // coins: 25¢ 10¢ 5¢ 1¢
            int[] coins = { 25, 10, 5, 1 };
            float qw = (iw - 3 * gap) / 4, qh = 54 * s;
            for (int i = 0; i < coins.Length; i++)
                MoneyCell(co, new Rect(x + i * (qw + gap), y, qw, qh), coins[i], next == coins[i], pulse);
            y += qh + 8 * s;

            // RESET · HELP · OK
            float bw = (iw - 2 * gap) / 3, bh = r.yMax - 10 * s - y;
            var reset = new Rect(x, y, bw, bh);
            var helpMe = new Rect(x + bw + gap, y, bw, bh);
            var ok = new Rect(x + 2 * (bw + gap), y, bw, bh);
            if (UiKit.Button(reset, "RESET", UiKit.Hex("#546e7a"), 16, given > 0, sound: null))
            {
                UiKit.ConsumeTaps();
                co.ResetGiven();
            }
            if (UiKit.Button(helpMe, "🙋 HELP", UiKit.Hex("#8e24aa"), 16, given < due, sound: null))
            {
                UiKit.ConsumeTaps();
                co.AutoCount();
            }
            bool ready = given == due;
            if (ready) UiKit.Fill(new Rect(ok.x - 4 * s, ok.y - 4 * s, ok.width + 8 * s, ok.height + 8 * s), new Color(Shine.r, Shine.g, Shine.b, 0.3f + 0.5f * pulse), 13);
            if (UiKit.Button(ok, "OK", UiKit.Green, 22, given >= due, sound: null))
            {
                UiKit.ConsumeTaps();
                co.ConfirmCash();
            }
            return r;
        }

        /// <summary>One bill or coin on the change panel: its picture, how many are given, a shine when it is next.</summary>
        static void MoneyCell(CheckoutSystem co, Rect cr, int cents, bool isNext, float pulse)
        {
            UiKit.Fill(cr, Cell, 8);
            if (isNext)
            {
                UiKit.Fill(cr, new Color(Shine.r, Shine.g, Shine.b, 0.12f + 0.2f * pulse), 8);
                UiKit.Outline(cr, new Color(Shine.r, Shine.g, Shine.b, 0.55f + 0.45f * pulse), 2.5f, 8);
            }
            float grow = isNext ? 1 + 0.06f * pulse : 1;
            float pw = cr.width * 0.9f * grow, ph = cr.height * 0.88f * grow;
            UiArt.DrawMoney(new Rect(cr.center.x - pw / 2, cr.center.y - ph / 2, pw, ph), cents);
            int n = 0;
            foreach (int v in co.given) if (v == cents) n++;
            if (n > 0)
            {
                var b = new Vector2(cr.xMax - 9 * s, cr.y + 9 * s);
                UiKit.Circle(b, 10 * s, UiKit.Hex("#e53935"));
                UiKit.Text(new Rect(b.x - 12 * s, b.y - 10 * s, 24 * s, 20 * s), n.ToString(), 12, TextAnchor.MiddleCenter, Color.white);
            }
            if (UiKit.Tapped(cr))
            {
                UiKit.ConsumeTaps();
                co.GivePiece(cents);
            }
        }

        // ------------------------------------------------------------------ product return
        static float DrawReturn(GameRoot g, Counter c, Rect safe)
        {
            var cu = c.serving;
            float w = Mathf.Min(420 * s, safe.width - 24 * s), h = 186 * s;
            var r = new Rect(safe.center.x - w / 2, safe.yMax - h - 10 * s, w, h);
            UiKit.Panel(r, Color.white, 14);
            UiKit.Block(r);
            UiKit.Text(new Rect(r.x, r.y + 8 * s, r.width, 26 * s), "↩ PRODUCT RETURN", 17, TextAnchor.MiddleCenter, UiKit.Hex("#e65100"));
            string pname = Data.productMap.TryGetValue(cu.returnPid ?? "", out var p) ? p.name : cu.returnPid;
            UiKit.Text(new Rect(r.x + 16 * s, r.y + 36 * s, r.width - 32 * s, 24 * s), pname + " · refund " + Util.Money(System.Math.Abs(c.scannedTotal)),
                16, TextAnchor.MiddleCenter, UiKit.Ink);
            UiKit.Text(new Rect(r.x + 16 * s, r.y + 62 * s, r.width - 32 * s, 40 * s), "“" + cu.returnReason + "”", 15, TextAnchor.MiddleCenter, UiKit.Muted,
                false, true, UiKit.body);
            float bw = (r.width - 40 * s) / 2;
            var yes = new Rect(r.x + 14 * s, r.yMax - 66 * s, bw, 52 * s);
            var no = new Rect(yes.xMax + 12 * s, yes.y, bw, 52 * s);
            if (UiKit.Button(yes, "✅ REFUND", UiKit.Green, 19))
            {
                UiKit.ConsumeTaps();
                g.checkout.ProcessReturn(c, true, false);
            }
            else if (UiKit.Button(no, "❌ REFUSE", UiKit.Red, 19))
            {
                UiKit.ConsumeTaps();
                g.checkout.ProcessReturn(c, false, false);
            }
            return r.y - 4 * s;
        }

        // ------------------------------------------------------------------ receipt
        static void DrawReceipt(Receipt rc, Vector2 at, Rect safe)
        {
            int n = Mathf.Min(rc.lines.Count, 8);
            float w = 190 * s, lh = 16 * s;
            float h = 64 * s + n * lh + (rc.lines.Count > n ? lh : 0) + 54 * s;
            if (at.x + w > safe.xMax - 130 * s) at.x = safe.x + 10 * s; // narrow screens: over the register screen
            float slide = Mathf.Clamp01(rc.age / 0.35f);
            UiKit.alpha = Mathf.Clamp01((3.3f - rc.age) / 0.5f);
            var r = new Rect(at.x, at.y - (1 - slide) * 30 * s, w, h);
            UiKit.Fill(new Rect(r.x + 2 * s, r.y + 3 * s, r.width, r.height), new Color(0, 0, 0, 0.2f), 4);
            UiKit.Fill(r, UiKit.Hex("#fffdf6"), 4);
            var ink = UiKit.Hex("#37474f");
            float y = r.y + 8 * s;
            UiKit.Text(new Rect(r.x, y, r.width, 20 * s), (rc.store ?? "SUPERMARKET").ToUpperInvariant(), 14, TextAnchor.MiddleCenter, ink);
            y += 20 * s;
            UiKit.Text(new Rect(r.x, y, r.width, 16 * s), $"Day {rc.day} · Lane {Mathf.Max(1, rc.lane)}", 11, TextAnchor.MiddleCenter, UiKit.Muted, false, false, UiKit.body);
            y += 22 * s;
            for (int i = 0; i < n; i++)
            {
                var l = rc.lines[i];
                var lr = new Rect(r.x + 10 * s, y, r.width - 20 * s, lh);
                string price = Util.Money(l.price);
                float pw = UiKit.TextWidth(price, 12, UiKit.body) + 6 * s;
                UiKit.Text(new Rect(lr.x, lr.y, lr.width - pw, lh), Clip(l.name, lr.width - pw, 12), 12, TextAnchor.MiddleLeft, ink, false, false, UiKit.body);
                UiKit.Text(lr, price, 12, TextAnchor.MiddleRight, ink, false, false, UiKit.body);
                y += lh;
            }
            if (rc.lines.Count > n)
            {
                UiKit.Text(new Rect(r.x + 10 * s, y, r.width - 20 * s, lh), $"+ {rc.lines.Count - n} more", 12, TextAnchor.MiddleLeft, UiKit.Muted, false, false, UiKit.body);
                y += lh;
            }
            UiKit.Fill(new Rect(r.x + 10 * s, y + 4 * s, r.width - 20 * s, 1 * s), UiKit.Grey);
            y += 8 * s;
            UiKit.Text(new Rect(r.x + 10 * s, y, r.width - 20 * s, 22 * s), "TOTAL", 15, TextAnchor.MiddleLeft, ink);
            UiKit.Text(new Rect(r.x + 10 * s, y, r.width - 20 * s, 22 * s), Util.Money(rc.total), 15, TextAnchor.MiddleRight, ink);
            y += 22 * s;
            string pay = rc.card ? "PAID BY CARD" : $"CASH {Util.Money(rc.cash)} · CHANGE {Util.Money(System.Math.Max(0, rc.cash - rc.total))}";
            UiKit.Text(new Rect(r.x + 6 * s, y, r.width - 12 * s, 16 * s), pay, 11, TextAnchor.MiddleCenter, UiKit.Muted, false, false, UiKit.body);
            UiKit.alpha = 1;
        }
    }
}
