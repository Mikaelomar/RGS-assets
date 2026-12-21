// The player's register (port of the web version's register overlay): the register screen with the scanned
// items and the total, the LEAVE button, the line that says what to do next, the card terminal, the cash
// drawer for counting change, the product-return panel and the printed receipt.
// Scanning happens in the world: tapping (or clicking) the products on the belt (CheckoutSystem).
using UnityEngine;

namespace Supermarket
{
    public static class RegisterUi
    {
        static float s => UiKit.s;
        static readonly Color ScreenBg = UiKit.Hex("#0f1c26"), ScreenInk = UiKit.Hex("#b9f6ca"), ScreenDim = UiKit.Hex("#6f8f86");
        static readonly Color Device = UiKit.Hex("#263238"), Lcd = UiKit.Hex("#d7ecd9"), LcdInk = UiKit.Hex("#16302a");
        static readonly Color Bill = UiKit.Hex("#388e3c"), Coin = UiKit.Hex("#8a9aa5"), Copper = UiKit.Hex("#a1673f");
        static readonly string[] DenomLabels = { "$100", "$50", "$20", "$10", "$5", "$1", "25¢", "10¢", "5¢", "1¢" };

        public static void Draw(GameRoot g, Rect safe)
        {
            var co = g.checkout;
            var c = co.active;
            if (c == null) return;
            bool portrait = Screen.height > Screen.width;
            float topY = safe.y + (g.CanEndDay ? 104 : 60) * s;

            // ---------------------------------------------------------------- the register screen
            float sw = Mathf.Min(260 * s, safe.width * (portrait ? 0.62f : 0.34f));
            int shown = Mathf.Min(c.lines.Count, portrait ? 5 : 7);
            float lineH = 20 * s;
            var scr = new Rect(safe.x + 10 * s, topY, sw, 30 * s + Mathf.Max(1, shown) * lineH + 46 * s);
            UiKit.Panel(scr, ScreenBg, 10);
            UiKit.Block(scr);
            int waiting = c.queue.Count;
            UiKit.Text(new Rect(scr.x + 12 * s, scr.y + 4 * s, scr.width - 24 * s, 22 * s), "REGISTER " + Mathf.Max(1, c.signNo), 13,
                TextAnchor.MiddleLeft, ScreenDim, false, false, UiKit.body);
            UiKit.Text(new Rect(scr.x + 12 * s, scr.y + 4 * s, scr.width - 24 * s, 22 * s), waiting > 0 ? $"QUEUE {waiting}" : "", 13,
                TextAnchor.MiddleRight, waiting >= 4 ? UiKit.Hex("#ff8a80") : ScreenDim, false, false, UiKit.body);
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

            // ---------------------------------------------------------------- LEAVE
            // landscape: top right under the menu button, clear of the card terminal and the cash drawer
            var leave = new Rect(safe.xMax - 122 * s, portrait ? safe.y + safe.height * 0.3f : safe.y + 60 * s, 112 * s, 50 * s);
            UiKit.Block(leave);
            if (UiKit.Button(leave, g.input.touchMode ? "LEAVE" : "LEAVE (Q)", UiKit.Hex("#e53935"), g.input.touchMode ? 18 : 15))
            {
                UiKit.ConsumeTaps();
                co.Leave();
                return;
            }

            // ---------------------------------------------------------------- what to do now
            float bottom = safe.yMax - 10 * s;
            var cu = c.serving;
            if (c.phase == CoPhase.Pay && cu != null && !cu.payByCard) bottom = DrawCashDrawer(g, c, safe, portrait);
            else if (c.phase == CoPhase.Pay && cu != null) DrawTerminal(g, c, safe, portrait);
            else if (c.phase == CoPhase.Return && cu != null) bottom = DrawReturn(g, c, safe);

            string help = co.HelpText();
            if (!string.IsNullOrEmpty(help))
            {
                float hw = Mathf.Min(UiKit.TextWidth(help, 16) + 36 * s, safe.width - 24 * s);
                var hr = new Rect(safe.center.x - hw / 2, bottom - 44 * s, hw, 38 * s);
                UiKit.Panel(hr, UiKit.PillBg, 19, false);
                UiKit.Text(hr, help, 16, TextAnchor.MiddleCenter, Color.white);
            }

            // ---------------------------------------------------------------- the receipt
            var rc = co.receipt;
            if (rc != null) DrawReceipt(rc, new Vector2(scr.xMax + 10 * s, topY), safe);
        }

        static string Clip(string t, float maxW, float css)
        {
            if (UiKit.TextWidth(t, css, UiKit.body) <= maxW) return t;
            while (t.Length > 3 && UiKit.TextWidth(t + "…", css, UiKit.body) > maxW) t = t.Substring(0, t.Length - 1);
            return t + "…";
        }

        // ------------------------------------------------------------------ card terminal
        static void DrawTerminal(GameRoot g, Counter c, Rect safe, bool portrait)
        {
            var co = g.checkout;
            float w = 230 * s, h = 214 * s;
            var r = portrait
                ? new Rect(safe.center.x - w / 2, safe.yMax - h - 64 * s, w, h)
                : new Rect(safe.xMax - w - 16 * s, safe.yMax - h - 60 * s, w, h);
            UiKit.Panel(r, Device, 18);
            UiKit.Block(r);
            UiKit.Text(new Rect(r.x, r.y + 6 * s, r.width, 26 * s), "💳 CARD TERMINAL", 14, TextAnchor.MiddleCenter, UiKit.Hex("#b0bec5"));
            var lcd = new Rect(r.x + 14 * s, r.y + 36 * s, r.width - 28 * s, 92 * s);
            UiKit.Fill(lcd, Lcd, 8);
            UiKit.Text(new Rect(lcd.x, lcd.y + 6 * s, lcd.width, 18 * s), "AMOUNT DUE", 12, TextAnchor.MiddleCenter, LcdInk, false, false, UiKit.body);
            UiKit.Text(new Rect(lcd.x, lcd.y + 24 * s, lcd.width, 36 * s), Util.Money(c.scannedTotal), 28, TextAnchor.MiddleCenter, LcdInk);
            string status = co.posState == 0 ? "Press CHARGE" : co.posState == 1 ? "Tap card…" : "APPROVED ✅";
            Color sc = co.posState == 2 ? UiKit.Hex("#1b7a35") : LcdInk;
            UiKit.Text(new Rect(lcd.x, lcd.y + 62 * s, lcd.width, 24 * s), status, 15, TextAnchor.MiddleCenter, sc);
            var btn = new Rect(r.x + 14 * s, r.yMax - 66 * s, r.width - 28 * s, 50 * s);
            if (UiKit.Button(btn, co.posState == 0 ? "CHARGE" : co.posState == 1 ? "WAITING…" : "PAID", UiKit.Green, 20, co.posState == 0, sound: null))
            {
                UiKit.ConsumeTaps();
                co.ChargeCard();
            }
        }

        // ------------------------------------------------------------------ cash drawer
        /// <summary>Draws the drawer at the bottom of the screen; returns its top edge.</summary>
        static float DrawCashDrawer(GameRoot g, Counter c, Rect safe, bool portrait)
        {
            var co = g.checkout;
            int due = co.DueCents(c), given = co.GivenCents;
            float w = Mathf.Min(760 * s, safe.width - 16 * s);
            int perRow = portrait ? 5 : 10;
            float bw = (w - 24 * s - (perRow - 1) * 6 * s) / perRow, bh = (portrait ? 46 : 50) * s;
            int rows = Mathf.CeilToInt(CheckoutSystem.Denoms.Length / (float)perRow);
            float h = 12 * s + 30 * s + 40 * s + rows * (bh + 6 * s) + 52 * s + 10 * s;
            var r = new Rect(safe.center.x - w / 2, safe.yMax - h - 6 * s, w, h);
            UiKit.Panel(r, UiKit.Hex("#eceff1"), 14);
            UiKit.Block(r);
            float x = r.x + 12 * s, y = r.y + 10 * s;

            // the numbers: total, what the customer paid, the change to give, what is counted so far
            string[] labels = { "Total", "Paid", "CHANGE", "Counted" };
            string[] values = { Util.Money(c.scannedTotal), Util.Money(c.cashGiven), Util.Money(due / 100.0), Util.Money(given / 100.0) };
            float cw = (w - 24 * s) / 4;
            for (int i = 0; i < 4; i++)
            {
                var cr = new Rect(x + i * cw, y, cw, 30 * s);
                bool key = i == 2;
                Color col = i == 3 ? (given == due ? UiKit.Green : given > due ? UiKit.Red : UiKit.Ink) : key ? UiKit.Hex("#e65100") : UiKit.Ink;
                UiKit.Text(new Rect(cr.x, cr.y, cr.width, 13 * s), labels[i].ToUpperInvariant(), 11, TextAnchor.MiddleCenter, UiKit.Muted, false, false, UiKit.body);
                UiKit.Text(new Rect(cr.x, cr.y + 12 * s, cr.width, 20 * s), values[i], key ? 19 : 17, TextAnchor.MiddleCenter, col);
            }
            y += 34 * s;

            // the bills and coins counted out (tap one to take it back)
            var chips = new Rect(x, y, w - 24 * s, 34 * s);
            UiKit.Fill(chips, UiKit.Hex("#cfd8dc"), 8);
            if (co.given.Count == 0)
                UiKit.Text(chips, "Tap the bills and coins to count out the change", 13, TextAnchor.MiddleCenter, UiKit.Muted, false, false, UiKit.body);
            float chx = chips.x + 6 * s;
            for (int i = 0; i < co.given.Count; i++)
            {
                string lab = CentsLabel(co.given[i]);
                float chw = UiKit.TextWidth(lab, 13) + 14 * s;
                if (chx + chw > chips.xMax - 6 * s)
                {
                    UiKit.Text(new Rect(chx, chips.y, 30 * s, chips.height), "…", 14, TextAnchor.MiddleLeft, UiKit.Ink);
                    break;
                }
                var cr = new Rect(chx, chips.y + 5 * s, chw, chips.height - 10 * s);
                UiKit.Fill(cr, co.given[i] >= 100 ? Bill : co.given[i] == 1 ? Copper : Coin, 6);
                UiKit.Text(cr, lab, 13, TextAnchor.MiddleCenter, Color.white);
                if (UiKit.Tapped(cr))
                {
                    UiKit.ConsumeTaps();
                    co.RemoveGiven(i);
                    break;
                }
                chx += chw + 4 * s;
            }
            y += 40 * s;

            // the drawer: bills and coins
            for (int i = 0; i < CheckoutSystem.Denoms.Length; i++)
            {
                int row = i / perRow, col = i % perRow;
                var br = new Rect(x + col * (bw + 6 * s), y + row * (bh + 6 * s), bw, bh);
                double d = CheckoutSystem.Denoms[i];
                Color bg = d >= 1 ? Bill : d <= 0.011 ? Copper : Coin;
                if (UiKit.Button(br, DenomLabels[i], bg, portrait ? 17 : 18, sound: null))
                {
                    UiKit.ConsumeTaps();
                    co.AddGiven(d);
                }
            }
            y += rows * (bh + 6 * s);

            // count for me / give
            float half = (w - 24 * s - 8 * s) / 2;
            var auto = new Rect(x, y + 2 * s, half, 46 * s);
            var give = new Rect(x + half + 8 * s, y + 2 * s, half, 46 * s);
            if (UiKit.Button(auto, "COUNT FOR ME", UiKit.Hex("#546e7a"), 16, given < due, sound: null))
            {
                UiKit.ConsumeTaps();
                co.AutoCount();
            }
            if (UiKit.Button(give, "GIVE " + Util.Money(given / 100.0), UiKit.Green, 17, given >= due, sound: null))
            {
                UiKit.ConsumeTaps();
                co.ConfirmCash();
            }
            return r.y - 4 * s;
        }

        static string CentsLabel(int cents) => cents >= 100 ? "$" + (cents / 100) : cents + "¢";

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
            if (UiKit.Button(yes, "REFUND", UiKit.Green, 19))
            {
                UiKit.ConsumeTaps();
                g.checkout.ProcessReturn(c, true, false);
            }
            else if (UiKit.Button(no, "REFUSE", UiKit.Red, 19))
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
