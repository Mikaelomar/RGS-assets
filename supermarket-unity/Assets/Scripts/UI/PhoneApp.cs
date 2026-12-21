// The store computer / manager app (port of ui/ManagerApp.ts, drawn with IMGUI): the market with products
// and flat-pack furniture, the cart with standard or express delivery, prices and promotions, deliveries on
// the way, the staff (hiring, shifts, training, promotions), licenses and upgrades, and the price card of a
// single product (opened from a shelf's price tag).
using System.Collections.Generic;
using UnityEngine;

namespace Supermarket
{
    public class PhoneApp
    {
        readonly GameRoot g;
        bool open;
        string tab = "market", sub = "products";
        int filter;
        readonly List<OrderLine> cart = new List<OrderLine>();
        readonly Dictionary<string, int> qtySel = new Dictionary<string, int>();
        bool express;
        float scrollMain, scrollCart;
        string pricePid;
        int openedFrame = -1;
        /// <summary>Something was bought while the app was open (a natural break for an ad when it closes).</summary>
        public bool bought;
        List<(string id, string name)> filters;

        static float s => UiKit.s;
        static readonly string[] Tabs = { "market", "prices", "orders", "staff", "store" };
        static readonly string[] TabNames = { "MARKET", "PRICES", "ORDERS", "STAFF", "STORE" };
        static readonly int[] Promos = { 0, 10, 20, 30, 50 };
        static readonly Color Line = new Color(0, 0, 0, 0.07f), TabOff = UiKit.Hex("#dfe5ea");

        public PhoneApp(GameRoot root) { g = root; }

        GameState S => g.state;
        public bool IsOpen => open || pricePid != null;

        // ------------------------------------------------------------------ open / close
        public void Open(string t = null)
        {
            if (t != null) tab = t;
            if (!open)
            {
                bought = false;
                scrollMain = 0;
            }
            open = true;
            Attach();
        }

        /// <summary>The price card for one product (from a shelf's price tag or the prices list).</summary>
        public void OpenPrice(string pid)
        {
            if (!Data.productMap.ContainsKey(pid)) return;
            pricePid = pid;
            Attach();
        }

        void Attach()
        {
            openedFrame = Time.frameCount;
            g.input.CancelUiTouch();
            g.hud.overlay = Draw;
        }

        /// <summary>The price card was closed: the player has seen (or changed) a price.</summary>
        void ClosePrice()
        {
            if (pricePid == null) return;
            pricePid = null;
            g.tutorial?.Event("price");
        }

        public void Close()
        {
            if (!IsOpen) return;
            bool wasApp = open;
            open = false;
            if (pricePid != null) ClosePrice();
            if (wasApp) g.OnAppClosed(bought);
        }

        /// <summary>Keys: Esc / Tab close the price card first, then the app.</summary>
        public void Tick()
        {
            if (!IsOpen || Time.frameCount == openedFrame) return;
            if (renameText != null)
            {
                TickRename();
                return;
            }
            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.Tab))
            {
                if (pricePid != null && open) ClosePrice();
                else Close();
            }
        }

        bool Draw()
        {
            if (!IsOpen) return false;
            // a question on top of the app (e.g. "let this employee go?") gets the taps, not the app below it
            List<Vector2> held = null;
            if (Dialogs.Open && g.input.taps.Count > 0)
            {
                held = new List<Vector2>(g.input.taps);
                g.input.taps.Clear();
            }
            UiKit.Backdrop(0.5f);
            if (open) DrawApp();
            if (pricePid != null) DrawPriceCard();
            if (held != null) g.input.taps.AddRange(held);
            return IsOpen;
        }

        // ------------------------------------------------------------------ helpers
        static bool Pill(Rect r, string text, bool on, float css = 15)
        {
            UiKit.Fill(r, on ? UiKit.Blue : TabOff, 17);
            UiKit.Text(r, text, css, TextAnchor.MiddleCenter, on ? Color.white : UiKit.Muted);
            if (on || !UiKit.Tapped(r)) return false;
            GameAudio.Play("click");
            return true;
        }

        static void FitText(Rect r, string text, float css, Color c, TextAnchor anchor = TextAnchor.MiddleLeft, Font f = null)
        {
            while (css > 11 && UiKit.TextWidth(text, css, f) > r.width) css -= 1;
            UiKit.Text(r, text, css, anchor, c, false, false, f);
        }

        /// <summary>The product's box label from the box atlas (brand, picture and count) as its icon.</summary>
        static void BoxTile(Rect r, ProductDef p)
        {
            var a = Data.atlas;
            int tile = a != null ? a["art"][p.id]["boxTile"].I(-1) : -1;
            var tex = tile >= 0 ? Mats.Tex("box_atlas") : null;
            if (tex == null)
            {
                UiKit.Fill(r, UiKit.Hex(string.IsNullOrEmpty(p.color) ? "#90a4ae" : p.color), 10);
                return;
            }
            int cols = a["cols"].I(16), ts = a["tile"].I(128), size = a["size"].I(2048);
            int x = tile % cols * ts, y = tile / cols * ts;
            var uv = new Rect((x + 2f) / size, 1 - (y + ts - 2f) / size, (ts - 4f) / size, (ts - 4f) / size);
            UiKit.Image(r, tex, uv);
        }

        string Unavailable(ProductDef p)
        {
            if (p.level > S.level) return "Level " + p.level;
            if (Data.categoryMap.TryGetValue(p.category, out var c) && c.NeedsLicense && !S.licenses.Contains(p.category)) return c.licenseName;
            return null;
        }

        List<(string id, string name)> Filters()
        {
            if (filters != null) return filters;
            filters = new List<(string, string)> { ("all", "All products"), ("stocked", "Sold in my store"), ("available", "Available now") };
            string season = Season.Current();
            if (season != null) filters.Add(("season", Season.Name(season) + " specials"));
            foreach (var c in Data.categories) filters.Add((c.id, c.name));
            return filters;
        }

        List<ProductDef> FilteredProducts()
        {
            var fl = Filters();
            if (filter >= fl.Count) filter = 0;
            string f = fl[filter].id;
            HashSet<string> stocked = null;
            if (f == "stocked")
            {
                stocked = new HashSet<string>();
                foreach (var r in g.shelves.All) { var st = r.Stock; if (st != null && st.pid != null) stocked.Add(st.pid); }
            }
            var list = new List<ProductDef>();
            foreach (var p in Data.products)
            {
                if (!Season.InSeason(p.season)) continue;
                if (f == "stocked" && !stocked.Contains(p.id)) continue;
                if (f == "available" && Unavailable(p) != null) continue;
                if (f == "season" && string.IsNullOrEmpty(p.season)) continue;
                if (f != "all" && f != "stocked" && f != "available" && f != "season" && p.category != f) continue;
                list.Add(p);
            }
            var keys = new Dictionary<ProductDef, int>();
            for (int i = 0; i < list.Count; i++) keys[list[i]] = (Unavailable(list[i]) != null ? 1 : 0) * 10000000 + list[i].level * 1000 + i;
            list.Sort((a, b) => keys[a].CompareTo(keys[b]));
            return list;
        }

        void AddCart(string pid, string fid, int n)
        {
            foreach (var l in cart)
                if (l.pid == pid && l.fid == fid) { l.qty += n; return; }
            cart.Add(new OrderLine { pid = pid, fid = fid, qty = n });
        }

        double CartTotal()
        {
            double t = 0;
            foreach (var l in cart) t += OrderSystem.LinePrice(l);
            return Util.R2(t);
        }

        void Buy()
        {
            if (cart.Count == 0) return;
            var lines = new List<OrderLine>();
            foreach (var l in cart) lines.Add(new OrderLine { pid = l.pid, fid = l.fid, qty = l.qty });
            if (g.orders.Place(lines, express && S.HasUpgrade("express")))
            {
                cart.Clear();
                bought = true;
            }
        }

        // ------------------------------------------------------------------ the app window
        void DrawApp()
        {
            var safe = UiKit.safe;
            float m = 8 * s;
            float w = Mathf.Min(1000 * s, safe.width - 2 * m), h = safe.height - 2 * m;
            var box = new Rect(safe.center.x - w / 2, safe.y + m, w, h);
            UiKit.Panel(box, UiKit.Light, 16);
            float hh = 44 * s;
            var head = new Rect(box.x, box.y, box.width, hh);
            UiKit.Fill(head, UiKit.Ink, 16);
            UiKit.Fill(new Rect(head.x, head.yMax - 16 * s, head.width, 16 * s), UiKit.Ink);
            UiKit.Text(new Rect(head.x + 16 * s, head.y, 260 * s, hh), "STORE MANAGER", 20, TextAnchor.MiddleLeft, Color.white);
            var close = new Rect(head.xMax - hh - 4 * s, head.y, hh, hh);
            UiKit.Text(new Rect(close.x - 250 * s, head.y, 240 * s, hh), "Cash " + Util.Money(S.money), 17, TextAnchor.MiddleRight,
                S.money < 0 ? UiKit.Hex("#ff8a80") : UiKit.Hex("#9be7a6"));
            UiKit.Fill(new Rect(close.x + 6 * s, close.y + 6 * s, close.width - 12 * s, close.height - 12 * s), UiKit.Red, 8);
            UiKit.Text(close, "X", 20, TextAnchor.MiddleCenter, Color.white);
            if (UiKit.Tapped(close))
            {
                GameAudio.Play("click");
                UiKit.ConsumeTaps();
                Close();
                return;
            }
            float th = 38 * s, tw = box.width / Tabs.Length;
            for (int i = 0; i < Tabs.Length; i++)
            {
                var r = new Rect(box.x + i * tw, head.yMax, tw, th);
                bool on = tab == Tabs[i];
                UiKit.Fill(r, on ? Color.white : TabOff);
                if (on) UiKit.Fill(new Rect(r.x, r.yMax - 3 * s, r.width, 3 * s), UiKit.Blue);
                string label = TabNames[i];
                if (Tabs[i] == "orders" && S.orders.Count > 0) label += " (" + S.orders.Count + ")";
                UiKit.Text(r, label, 16, TextAnchor.MiddleCenter, on ? UiKit.Blue : UiKit.Muted);
                if (!on && UiKit.Tapped(r))
                {
                    tab = Tabs[i];
                    scrollMain = 0;
                    GameAudio.Play("tab");
                    UiKit.ConsumeTaps();
                }
            }
            float top = head.yMax + th + 8 * s;
            var content = new Rect(box.x + 10 * s, top, box.width - 20 * s, box.yMax - top - 10 * s);
            switch (tab)
            {
                case "market": DrawMarket(content); break;
                case "prices": DrawPrices(content); break;
                case "orders": DrawOrders(content); break;
                case "staff": DrawStaff(content); break;
                case "store": DrawStore(content); break;
            }
        }

        // ------------------------------------------------------------------ market
        void DrawMarket(Rect c)
        {
            bool side = c.width >= 640 * s;
            float cartW = 270 * s, cartH = 150 * s;
            var main = side ? new Rect(c.x, c.y, c.width - cartW - 10 * s, c.height) : new Rect(c.x, c.y, c.width, c.height - cartH - 8 * s);
            var cartR = side ? new Rect(main.xMax + 10 * s, c.y, cartW, c.height) : new Rect(c.x, main.yMax + 8 * s, c.width, cartH);
            float bh = 34 * s;
            var pr = new Rect(main.x, main.y, 116 * s, bh);
            var fr = new Rect(pr.xMax + 6 * s, main.y, 116 * s, bh);
            if (Pill(pr, "PRODUCTS", sub == "products")) { sub = "products"; scrollMain = 0; UiKit.ConsumeTaps(); }
            if (Pill(fr, "FURNITURE", sub == "furniture")) { sub = "furniture"; scrollMain = 0; UiKit.ConsumeTaps(); }
            float listTop = main.y + bh + 8 * s;
            if (sub == "products")
            {
                // category filter: < name >
                float x0 = fr.xMax + 10 * s;
                var row = main.xMax - x0 >= 220 * s ? new Rect(x0, main.y, main.xMax - x0, bh) : new Rect(main.x, listTop, main.width, bh);
                if (row.y > main.y) listTop += bh + 8 * s;
                var fl = Filters();
                var prev = new Rect(row.x, row.y, bh, bh);
                var next = new Rect(row.xMax - bh, row.y, bh, bh);
                if (UiKit.Button(prev, "<", UiKit.Grey, 18)) { filter = (filter + fl.Count - 1) % fl.Count; scrollMain = 0; }
                if (UiKit.Button(next, ">", UiKit.Grey, 18)) { filter = (filter + 1) % fl.Count; scrollMain = 0; }
                var mid = new Rect(prev.xMax + 4 * s, row.y, next.x - prev.xMax - 8 * s, bh);
                UiKit.Fill(mid, Color.white, 10);
                FitText(mid, fl[Mathf.Min(filter, fl.Count - 1)].name, 16, UiKit.Ink, TextAnchor.MiddleCenter);
            }
            var list = new Rect(main.x, listTop, main.width, main.yMax - listTop);
            if (sub == "products") DrawProducts(list);
            else DrawFurnitureShop(list);
            DrawCart(cartR, side);
        }

        void DrawProducts(Rect list)
        {
            var items = FilteredProducts();
            float gap = 8 * s;
            int cols = Mathf.Max(1, Mathf.FloorToInt((list.width + gap) / (270 * s)));
            float cw = (list.width - gap * (cols - 1)) / cols, ch = 112 * s;
            int rows = (items.Count + cols - 1) / cols;
            float contentH = rows * (ch + gap);
            UiKit.BeginScroll(list, ref scrollMain, contentH);
            int r0 = Mathf.Max(0, Mathf.FloorToInt(scrollMain / (ch + gap)));
            int r1 = Mathf.Min(rows - 1, Mathf.FloorToInt((scrollMain + list.height) / (ch + gap)));
            for (int row = r0; row <= r1; row++)
                for (int col = 0; col < cols; col++)
                {
                    int i = row * cols + col;
                    if (i < items.Count) ProductCard(new Rect(col * (cw + gap), row * (ch + gap), cw, ch), items[i]);
                }
            UiKit.EndScroll();
            UiKit.ScrollBar(list, scrollMain, contentH);
            if (items.Count == 0) UiKit.Text(list, "Nothing here yet.", 16, TextAnchor.MiddleCenter, UiKit.Muted);
        }

        void ProductCard(Rect r, ProductDef p)
        {
            string why = Unavailable(p);
            UiKit.Panel(r, Color.white, 12, false);
            var icon = new Rect(r.x + 6 * s, r.y + 6 * s, 70 * s, 70 * s);
            BoxTile(icon, p);
            float tx = icon.xMax + 8 * s, tw = r.xMax - tx - 8 * s;
            FitText(new Rect(tx, r.y + 6 * s, tw, 22 * s), (p.season == "christmas" ? "Xmas: " : "") + p.name, 17, UiKit.Ink);
            UiKit.Text(new Rect(tx, r.y + 28 * s, tw, 18 * s), $"{p.perBox} per box · sells ~{Util.Money(p.price)}", 13, TextAnchor.MiddleLeft, UiKit.Muted, false, false, UiKit.body);
            int owned = g.shelves.ShelfCount(p.id) + g.boxes.CountInBoxes(p.id);
            string meta = (p.shelfLife > 0 ? $"Fresh {p.shelfLife} d" : "Long life") + (owned > 0 ? $" · you have {owned}" : "");
            UiKit.Text(new Rect(tx, r.y + 46 * s, tw, 18 * s), meta, 13, TextAnchor.MiddleLeft, owned > 0 ? UiKit.Blue : UiKit.Muted, false, false, UiKit.body);
            float by = r.yMax - 34 * s;
            UiKit.Text(new Rect(r.x + 10 * s, by, 96 * s, 28 * s), Util.Money(Util.R2(p.cost * p.perBox)), 18, TextAnchor.MiddleLeft, UiKit.Green);
            if (why != null)
            {
                UiKit.Fill(r, new Color(1, 1, 1, 0.5f), 12);
                var lr = new Rect(r.xMax - 168 * s, by, 160 * s, 28 * s);
                UiKit.Fill(lr, UiKit.Hex("#eceff1"), 8);
                FitText(new Rect(lr.x + 6 * s, lr.y, lr.width - 12 * s, lr.height), "LOCKED · " + why, 13, UiKit.Red, TextAnchor.MiddleCenter);
                return;
            }
            int q = qtySel.TryGetValue(p.id, out var qq) ? qq : 1;
            var add = new Rect(r.xMax - 62 * s, by, 54 * s, 28 * s);
            var plus = new Rect(add.x - 34 * s, by, 28 * s, 28 * s);
            var qtyR = new Rect(plus.x - 30 * s, by, 30 * s, 28 * s);
            var minus = new Rect(qtyR.x - 28 * s, by, 28 * s, 28 * s);
            if (UiKit.Button(minus, "-", UiKit.Grey, 18)) qtySel[p.id] = Mathf.Max(1, q - 1);
            UiKit.Text(qtyR, q.ToString(), 17, TextAnchor.MiddleCenter, UiKit.Ink);
            if (UiKit.Button(plus, "+", UiKit.Grey, 18)) qtySel[p.id] = Mathf.Min(50, q + 1);
            if (UiKit.Button(add, "ADD", UiKit.Blue, 15))
            {
                AddCart(p.id, null, q);
                qtySel[p.id] = 1;
            }
        }

        void DrawFurnitureShop(Rect list)
        {
            var items = new List<FurnDef>();
            foreach (var f in Data.furniture) if (f.cat != "fixed" && f.price > 0 && Season.InSeason(f.season)) items.Add(f);
            var keys = new Dictionary<FurnDef, int>();
            for (int i = 0; i < items.Count; i++) keys[items[i]] = (items[i].level > S.level ? 1 : 0) * 10000000 + items[i].level * 1000 + i;
            items.Sort((a, b) => keys[a].CompareTo(keys[b]));
            float gap = 8 * s;
            int cols = Mathf.Max(1, Mathf.FloorToInt((list.width + gap) / (270 * s)));
            float cw = (list.width - gap * (cols - 1)) / cols, ch = 112 * s;
            int rows = (items.Count + cols - 1) / cols;
            float contentH = rows * (ch + gap);
            UiKit.BeginScroll(list, ref scrollMain, contentH);
            int r0 = Mathf.Max(0, Mathf.FloorToInt(scrollMain / (ch + gap)));
            int r1 = Mathf.Min(rows - 1, Mathf.FloorToInt((scrollMain + list.height) / (ch + gap)));
            for (int row = r0; row <= r1; row++)
                for (int col = 0; col < cols; col++)
                {
                    int i = row * cols + col;
                    if (i < items.Count) FurnitureCard(new Rect(col * (cw + gap), row * (ch + gap), cw, ch), items[i]);
                }
            UiKit.EndScroll();
            UiKit.ScrollBar(list, scrollMain, contentH);
        }

        static readonly Dictionary<string, string> CatColors = new Dictionary<string, string>
        {
            { "display", "#ff9800" }, { "cold", "#29b6f6" }, { "checkout", "#66bb6a" }, { "storage", "#8d6e63" },
            { "utility", "#78909c" }, { "decor", "#ab47bc" },
        };

        void FurnitureCard(Rect r, FurnDef f)
        {
            bool locked = f.level > S.level;
            UiKit.Panel(r, Color.white, 12, false);
            var icon = new Rect(r.x + 6 * s, r.y + 6 * s, 70 * s, 70 * s);
            UiKit.Fill(icon, UiKit.Hex(CatColors.TryGetValue(f.cat ?? "", out var col) ? col : "#90a4ae"), 12);
            UiKit.Text(icon, (f.cat ?? "").ToUpperInvariant(), 12, TextAnchor.MiddleCenter, Color.white);
            float tx = icon.xMax + 8 * s, tw = r.xMax - tx - 8 * s;
            FitText(new Rect(tx, r.y + 6 * s, tw, 22 * s), f.name, 17, UiKit.Ink);
            UiKit.Text(new Rect(tx, r.y + 28 * s, tw, 36 * s), f.desc, 12, TextAnchor.UpperLeft, UiKit.Muted, false, true, UiKit.body);
            float by = r.yMax - 34 * s;
            UiKit.Text(new Rect(r.x + 10 * s, by, 110 * s, 28 * s), Util.Money(f.price, 0), 18, TextAnchor.MiddleLeft, UiKit.Green);
            if (f.power > 0) UiKit.Text(new Rect(r.x + 100 * s, by, 70 * s, 28 * s), f.power.ToString("0.#") + " kW", 13, TextAnchor.MiddleLeft, UiKit.Muted, false, false, UiKit.body);
            if (locked)
            {
                UiKit.Fill(r, new Color(1, 1, 1, 0.5f), 12);
                var lr = new Rect(r.xMax - 118 * s, by, 110 * s, 28 * s);
                UiKit.Fill(lr, UiKit.Hex("#eceff1"), 8);
                UiKit.Text(lr, "LOCKED · Level " + f.level, 13, TextAnchor.MiddleCenter, UiKit.Red);
                return;
            }
            int inCart = 0;
            foreach (var l in cart) if (l.fid == f.id) inCart = l.qty;
            var add = new Rect(r.xMax - 62 * s, by, 54 * s, 28 * s);
            if (inCart > 0) UiKit.Text(new Rect(add.x - 64 * s, by, 58 * s, 28 * s), "x" + inCart, 15, TextAnchor.MiddleRight, UiKit.Blue);
            if (UiKit.Button(add, "ADD", UiKit.Blue, 15)) AddCart(null, f.id, 1);
        }

        void DrawCart(Rect r, bool side)
        {
            UiKit.Panel(r, Color.white, 12, false);
            float pad = 10 * s;
            bool hasExpress = S.HasUpgrade("express");
            if (!hasExpress) express = false;
            double fee = express ? Data.Cfg("expressFee", 15) : Data.Cfg("deliveryFee", 3);
            double total = CartTotal();
            // controls: the bottom of the side panel, or the right part of the strip under the market (portrait)
            var ctrl = side ? new Rect(r.x + pad, r.yMax - pad - 112 * s, r.width - 2 * pad, 112 * s)
                            : new Rect(r.x + r.width * 0.52f, r.y + pad, r.width * 0.48f - pad, r.height - 2 * pad);
            var listR = side ? new Rect(r.x + pad, r.y + 32 * s, r.width - 2 * pad, ctrl.y - 8 * s - (r.y + 32 * s))
                             : new Rect(r.x + pad, r.y + 32 * s, r.width * 0.52f - 2 * pad, r.height - 32 * s - pad);
            UiKit.Text(new Rect(r.x + pad, r.y + 4 * s, 200 * s, 26 * s), "CART", 17, TextAnchor.MiddleLeft, UiKit.Ink);
            // lines
            float lh = 30 * s;
            float contentH = cart.Count * lh;
            if (cart.Count == 0) UiKit.Text(listR, "Your cart is empty. Add products or furniture.", 13, TextAnchor.MiddleCenter, UiKit.Muted, false, true, UiKit.body);
            UiKit.BeginScroll(listR, ref scrollCart, contentH);
            for (int i = 0; i < cart.Count; i++)
            {
                var l = cart[i];
                float y = i * lh;
                string name = l.pid != null ? (Data.productMap.TryGetValue(l.pid, out var p) ? p.name : l.pid) : (Data.furnMap.TryGetValue(l.fid, out var fd) ? fd.name : l.fid);
                var x = new Rect(listR.width - 26 * s, y + 3 * s, 24 * s, 24 * s);
                string price = Util.Money(OrderSystem.LinePrice(l));
                float pw = UiKit.TextWidth(price, 13, UiKit.body);
                FitText(new Rect(0, y, x.x - pw - 10 * s, lh), $"{l.qty}x {name}", 14, UiKit.Ink, TextAnchor.MiddleLeft, UiKit.body);
                UiKit.Text(new Rect(x.x - pw - 6 * s, y, pw + 2 * s, lh), price, 13, TextAnchor.MiddleRight, UiKit.Muted, false, false, UiKit.body);
                UiKit.Fill(new Rect(0, y + lh - 1 * s, listR.width, 1 * s), Line);
                if (UiKit.Button(x, "x", UiKit.Red, 13))
                {
                    cart.RemoveAt(i);
                    UiKit.ConsumeTaps();
                    break;
                }
            }
            UiKit.EndScroll();
            // delivery choice
            float half = (ctrl.width - 6 * s) / 2;
            var std = new Rect(ctrl.x, ctrl.y, half, 30 * s);
            var exp = new Rect(std.xMax + 6 * s, ctrl.y, half, 30 * s);
            if (UiKit.Button(std, "Standard " + Util.Money(Data.Cfg("deliveryFee", 3), 0), express ? UiKit.Grey : UiKit.Blue, 13)) express = false;
            if (UiKit.Button(exp, hasExpress ? "Express " + Util.Money(Data.Cfg("expressFee", 15), 0) : "Express (upgrade)", express ? UiKit.Orange : UiKit.Grey, 13, hasExpress)) express = true;
            var tot = new Rect(ctrl.x, std.yMax + 4 * s, ctrl.width, 30 * s);
            UiKit.Text(tot, "TOTAL", 16, TextAnchor.MiddleLeft, UiKit.Ink);
            UiKit.Text(tot, Util.Money(total + (cart.Count > 0 ? fee : 0)), 18, TextAnchor.MiddleRight, total + fee > S.money && cart.Count > 0 ? UiKit.Red : UiKit.Ink);
            var buy = new Rect(ctrl.x, tot.yMax + 4 * s, ctrl.width - 50 * s, 40 * s);
            var clear = new Rect(buy.xMax + 6 * s, buy.y, 44 * s, 40 * s);
            if (UiKit.Button(buy, "BUY", UiKit.Green, 20, cart.Count > 0)) { Buy(); UiKit.ConsumeTaps(); }
            if (UiKit.Button(clear, "X", UiKit.Red, 16, cart.Count > 0)) cart.Clear();
        }

        // ------------------------------------------------------------------ prices
        void DrawPrices(Rect c)
        {
            float bh = 34 * s, gap = 6 * s;
            float bw = (c.width - 2 * gap) / 3;
            if (UiKit.Button(new Rect(c.x, c.y, bw, bh), "All to market price", UiKit.Blue, 14)) BulkPrice(1);
            if (UiKit.Button(new Rect(c.x + bw + gap, c.y, bw, bh), "Market +10%", UiKit.Orange, 14)) BulkPrice(1.1f);
            if (UiKit.Button(new Rect(c.x + 2 * (bw + gap), c.y, bw, bh), "Market -5%", UiKit.Green, 14)) BulkPrice(0.95f);
            var note = new Rect(c.x, c.y + bh + 4 * s, c.width, 34 * s);
            UiKit.Text(note, "Customers compare your price with the market price. Above +15% many walk away; sales attract more shoppers.", 12,
                TextAnchor.MiddleLeft, UiKit.Muted, false, true, UiKit.body);
            var list = new Rect(c.x, note.yMax + 4 * s, c.width, c.yMax - note.yMax - 4 * s);
            var rel = new List<ProductDef>();
            foreach (var p in Data.products)
                if (g.shelves.AssignedSlots(p.id).Count > 0 || g.boxes.CountInBoxes(p.id) > 0 || g.boxes.ByPid(p.id).Count > 0 || S.today.sold.ContainsKey(p.id))
                    rel.Add(p);
            if (rel.Count == 0)
            {
                UiKit.Text(list, "Products you stock will appear here. You can also look at a shelf and tap its price tag.", 15, TextAnchor.MiddleCenter, UiKit.Muted, false, true, UiKit.body);
                return;
            }
            float rh = 52 * s;
            float contentH = rel.Count * rh;
            UiKit.BeginScroll(list, ref scrollMain, contentH);
            float w = list.width;
            int r0 = Mathf.Max(0, Mathf.FloorToInt(scrollMain / rh)), r1 = Mathf.Min(rel.Count - 1, Mathf.FloorToInt((scrollMain + list.height) / rh));
            for (int i = r0; i <= r1; i++) PriceRow(new Rect(0, i * rh, w, rh), rel[i]);
            UiKit.EndScroll();
            UiKit.ScrollBar(list, scrollMain, contentH);
        }

        void PriceRow(Rect r, ProductDef p)
        {
            UiKit.Fill(new Rect(r.x, r.yMax - 1 * s, r.width, 1 * s), Line);
            float w = r.width;
            var nameR = new Rect(r.x + 4 * s, r.y + 4 * s, w * 0.34f, 24 * s);
            FitText(nameR, p.name, 16, UiKit.Ink);
            UiKit.Text(new Rect(nameR.x, r.y + 26 * s, w * 0.34f, 20 * s), $"Cost {Util.Money(p.cost)} · Market {Util.Money(p.price)}", 12, TextAnchor.MiddleLeft, UiKit.Muted, false, false, UiKit.body);
            float price = S.prices.TryGetValue(p.id, out var v) ? v : p.price;
            float bx = r.x + w * 0.36f, bs = 30 * s, by = r.y + (r.height - bs) / 2;
            if (UiKit.Button(new Rect(bx, by, bs, bs), "-", UiKit.Red, 18, sound: "key")) g.shelves.SetPrice(p.id, price - 0.1f);
            var pr = new Rect(bx + bs, by, w * 0.3f - 2 * bs, bs);
            UiKit.Text(pr, Util.Money(g.shelves.PriceOf(p.id)), 16, TextAnchor.MiddleCenter, UiKit.Ink);
            if (UiKit.Tapped(pr)) { OpenPrice(p.id); UiKit.ConsumeTaps(); }
            if (UiKit.Button(new Rect(pr.xMax, by, bs, bs), "+", UiKit.Green, 18, sound: "key")) g.shelves.SetPrice(p.id, price + 0.1f);
            price = S.prices.TryGetValue(p.id, out v) ? v : p.price;
            float margin = price > 0 ? (price - p.cost) / price : 0;
            Color mc = price > p.price * 1.15f ? UiKit.Hex("#d32f2f") : margin < 0.1f ? UiKit.Hex("#e65100") : UiKit.Hex("#1f9e42");
            UiKit.Text(new Rect(r.x + w * 0.67f, r.y, w * 0.1f, r.height), Mathf.RoundToInt(margin * 100) + "%", 15, TextAnchor.MiddleCenter, mc);
            UiKit.Text(new Rect(r.x + w * 0.77f, r.y, w * 0.08f, r.height), g.shelves.ShelfCount(p.id).ToString(), 14, TextAnchor.MiddleCenter, UiKit.Muted, false, false, UiKit.body);
            int promo = S.promos.TryGetValue(p.id, out var pv) ? Mathf.RoundToInt(pv) : 0;
            var sale = new Rect(r.x + w * 0.86f, by, w * 0.14f - 4 * s, bs);
            if (UiKit.Button(sale, promo > 0 ? "-" + promo + "%" : "SALE", promo > 0 ? UiKit.Hex("#f9a825") : UiKit.Grey, 13))
            {
                int idx = System.Array.IndexOf(Promos, promo);
                g.shelves.SetPromo(p.id, Promos[(idx + 1) % Promos.Length]);
            }
        }

        void BulkPrice(float mul)
        {
            foreach (var p in Data.products) S.prices[p.id] = (float)Util.R2(Mathf.Max(0.05f, p.price * mul));
            g.shelves.RefreshTags();
            Toasts.Show(mul == 1 ? "All prices set to the market price" : $"All prices set to market {(mul > 1 ? "+" : "")}{Mathf.RoundToInt((mul - 1) * 100)}%", ToastKind.Good);
        }

        // ------------------------------------------------------------------ deliveries
        void DrawOrders(Rect c)
        {
            UiKit.Text(new Rect(c.x, c.y, c.width, 30 * s), "Deliveries on the way", 18, TextAnchor.MiddleLeft, UiKit.Ink);
            var list = new Rect(c.x, c.y + 36 * s, c.width, c.height - 36 * s);
            var orders = S.orders;
            if (orders.Count == 0)
            {
                UiKit.Text(list, "No deliveries on the way. Order products in the Market tab.", 15, TextAnchor.MiddleCenter, UiKit.Muted, false, true, UiKit.body);
                return;
            }
            float ch = 78 * s, gap = 8 * s;
            float contentH = orders.Count * (ch + gap);
            UiKit.BeginScroll(list, ref scrollMain, contentH);
            for (int i = 0; i < orders.Count; i++)
            {
                var o = orders[i];
                var r = new Rect(0, i * (ch + gap), list.width, ch);
                UiKit.Panel(r, Color.white, 12, false);
                var badge = new Rect(r.x + 8 * s, r.y + 8 * s, 62 * s, 62 * s);
                UiKit.Fill(badge, o.express ? UiKit.Orange : UiKit.Blue, 12);
                UiKit.Text(badge, o.express ? "EXPRESS" : "TRUCK", 12, TextAnchor.MiddleCenter, Color.white);
                float tx = badge.xMax + 10 * s, tw = r.xMax - tx - 8 * s;
                UiKit.Text(new Rect(tx, r.y + 6 * s, tw, 22 * s), $"Order #{o.uid} · {Util.Money(o.total)}", 16, TextAnchor.MiddleLeft, UiKit.Ink);
                var parts = new List<string>();
                foreach (var l in o.lines)
                    parts.Add($"{l.qty}x " + (l.pid != null ? (Data.productMap.TryGetValue(l.pid, out var p) ? p.name : l.pid) : (Data.furnMap.TryGetValue(l.fid ?? "", out var f) ? f.name : l.fid)));
                FitText(new Rect(tx, r.y + 28 * s, tw, 20 * s), string.Join(", ", parts), 13, UiKit.Muted, TextAnchor.MiddleLeft, UiKit.body);
                string status = o.status == "pending" ? $"Arrives in ~{Mathf.Max(1, Mathf.CeilToInt(g.orders.SecondsLeft(o.uid)))} s" : "The truck is unloading...";
                UiKit.Text(new Rect(tx, r.y + 50 * s, tw, 20 * s), status, 14, TextAnchor.MiddleLeft, o.status == "pending" ? UiKit.Blue : UiKit.Green, false, false, UiKit.body);
            }
            UiKit.EndScroll();
            UiKit.ScrollBar(list, scrollMain, contentH);
        }

        // ------------------------------------------------------------------ staff
        void DrawStaff(Rect c)
        {
            var st = g.staff;
            if (st == null) return;
            if (!st.CanHire)
            {
                DrawStaffLocked(c);
                return;
            }
            if (st.candidates.Count == 0) st.RefreshCandidates(); // like the web game: a new pool when all were hired
            float gap = 8 * s, headH = 32 * s;
            int cols = Mathf.Max(1, Mathf.FloorToInt((c.width + gap) / (320 * s)));
            float cw = (c.width - gap * (cols - 1)) / cols;
            float eh = 150 * s, ch = 96 * s;
            var team = st.list;
            var apps = st.candidates;
            int erows = Mathf.Max(1, (team.Count + cols - 1) / cols), crows = Mathf.Max(1, (apps.Count + cols - 1) / cols);
            float aTop = headH + erows * (eh + gap) + 10 * s;
            float contentH = aTop + headH + crows * (ch + gap);
            UiKit.BeginScroll(c, ref scrollMain, contentH);
            UiKit.Text(new Rect(0, 0, c.width, headH), $"YOUR TEAM ({team.Count})", 18, TextAnchor.MiddleLeft, UiKit.Ink);
            if (team.Count > 0)
                UiKit.Text(new Rect(0, 0, c.width - 8 * s, headH), $"Wages {Util.Money(st.WagesPerHour())}/h · {st.OnShiftCount()} at work", 14, TextAnchor.MiddleRight, UiKit.Muted, false, false, UiKit.body);
            if (team.Count == 0)
                UiKit.Text(new Rect(0, headH, c.width, eh), "Nobody works here yet. Hire your first employee from the applicants below!", 15, TextAnchor.MiddleCenter, UiKit.Muted, false, true, UiKit.body);
            Employee fire = null;
            for (int i = 0; i < team.Count; i++)
            {
                var r = new Rect(i % cols * (cw + gap), headH + i / cols * (eh + gap), cw, eh);
                if (r.yMax < scrollMain || r.y > scrollMain + c.height) continue;
                if (DrawEmployee(r, team[i])) fire = team[i];
            }
            UiKit.Text(new Rect(0, aTop, c.width, headH), "APPLICANTS", 18, TextAnchor.MiddleLeft, UiKit.Ink);
            UiKit.Text(new Rect(0, aTop, c.width - 8 * s, headH), "New applicants every morning", 14, TextAnchor.MiddleRight, UiKit.Muted, false, false, UiKit.body);
            if (apps.Count == 0)
                UiKit.Text(new Rect(0, aTop + headH, c.width, ch), "No applicants left today. Come back tomorrow!", 15, TextAnchor.MiddleCenter, UiKit.Muted, false, true, UiKit.body);
            Employee hire = null;
            for (int i = 0; i < apps.Count; i++)
            {
                var r = new Rect(i % cols * (cw + gap), aTop + headH + i / cols * (ch + gap), cw, ch);
                if (r.yMax < scrollMain || r.y > scrollMain + c.height) continue;
                if (DrawCandidate(r, apps[i])) hire = apps[i];
            }
            UiKit.EndScroll();
            UiKit.ScrollBar(c, scrollMain, contentH);
            if (hire != null) st.Hire(hire);
            if (fire != null)
            {
                var e = fire;
                Dialogs.Confirm($"Let {e.name} go?", $"You pay one day of wages as severance ({Util.Money(e.wage * 8)}).", "LET GO", () => st.Fire(e));
            }
        }

        void DrawStaffLocked(Rect c)
        {
            float y = c.y + 6 * s;
            UiKit.Text(new Rect(c.x, y, c.width, 30 * s), "Hire employees from level " + StaffSystem.HireLevel, 18, TextAnchor.MiddleLeft, UiKit.Ink);
            y += 32 * s;
            UiKit.Text(new Rect(c.x, y, c.width, 40 * s), "Run the store yourself for now. More jobs open up as your store grows:", 14, TextAnchor.UpperLeft, UiKit.Muted, false, true, UiKit.body);
            y += 44 * s;
            foreach (var r in StaffSystem.Roles)
            {
                if (y + 30 * s > c.yMax) break;
                var row = new Rect(c.x, y, c.width, 30 * s);
                UiKit.Fill(row, Color.white, 8);
                UiKit.Text(new Rect(row.x + 10 * s, row.y, row.width - 120 * s, row.height), $"{r.icon} {r.name}", 15, TextAnchor.MiddleLeft, UiKit.Ink);
                UiKit.Text(new Rect(row.xMax - 110 * s, row.y, 100 * s, row.height), "Level " + r.level, 14, TextAnchor.MiddleRight, UiKit.Blue);
                y += 34 * s;
            }
        }

        static Color RoleColor(RoleDef r) => r != null && !string.IsNullOrEmpty(r.uniform) ? UiKit.Hex(r.uniform) : UiKit.Blue;

        static void Bar(Rect r, float v, Color c)
        {
            UiKit.Fill(r, new Color(0, 0, 0, 0.08f), 3);
            UiKit.Fill(new Rect(r.x, r.y, r.width * Mathf.Clamp01(v), r.height), c, 3);
        }

        /// <summary>One employee card; returns true when "let go" was tapped.</summary>
        bool DrawEmployee(Rect r, Employee e)
        {
            var st = g.staff;
            var def = e.Def;
            UiKit.Panel(r, Color.white, 12, false);
            var badge = new Rect(r.x + 8 * s, r.y + 8 * s, 46 * s, 46 * s);
            UiKit.Fill(badge, RoleColor(def), 23);
            UiKit.Text(badge, e.Icon, 22, TextAnchor.MiddleCenter, Color.white);
            float tx = badge.xMax + 10 * s, tw = r.xMax - tx - 8 * s;
            FitText(new Rect(tx, r.y + 6 * s, tw - 70 * s, 22 * s), e.name, 16, UiKit.Ink);
            UiKit.Text(new Rect(r.xMax - 88 * s, r.y + 6 * s, 80 * s, 22 * s), Util.Money(e.wage) + "/h", 14, TextAnchor.MiddleRight, UiKit.Green, false, false, UiKit.body);
            FitText(new Rect(tx, r.y + 27 * s, tw, 18 * s), $"{e.RoleName} · {new string('★', e.skill)}{new string('☆', 5 - e.skill)}", 13, UiKit.Muted, TextAnchor.MiddleLeft, UiKit.body);
            FitText(new Rect(tx, r.y + 44 * s, tw, 18 * s), e.StatusText, 13, e.sick ? UiKit.Red : e.OnDuty ? UiKit.Green : UiKit.Muted, TextAnchor.MiddleLeft, UiKit.body);
            // energy and morale
            float by = r.y + 66 * s, bw = (r.width - 32 * s) / 2;
            UiKit.Text(new Rect(r.x + 10 * s, by, bw, 14 * s), $"Energy {Mathf.RoundToInt(e.energy)}%", 11, TextAnchor.MiddleLeft, UiKit.Muted, false, false, UiKit.body);
            Bar(new Rect(r.x + 10 * s, by + 15 * s, bw, 6 * s), e.energy / 100f, e.energy < 25 ? UiKit.Red : e.energy < 50 ? UiKit.Orange : UiKit.Green);
            UiKit.Text(new Rect(r.x + 22 * s + bw, by, bw, 14 * s), $"Morale {Mathf.RoundToInt(e.morale)}%", 11, TextAnchor.MiddleLeft, UiKit.Muted, false, false, UiKit.body);
            Bar(new Rect(r.x + 22 * s + bw, by + 15 * s, bw, 6 * s), e.morale / 100f, e.morale < 30 ? UiKit.Red : e.morale < 55 ? UiKit.Orange : UiKit.Blue);
            // shift: start and end from 06:00 to 24:00, at least 2 hours (the web app's two hour pickers)
            float sy = r.y + 92 * s, sh = 22 * s, bw2 = 26 * s, lw = 50 * s;
            UiKit.Text(new Rect(r.x + 10 * s, sy, 44 * s, sh), "Shift", 13, TextAnchor.MiddleLeft, UiKit.Muted, false, false, UiKit.body);
            float sx = r.x + 54 * s;
            if (UiKit.Button(new Rect(sx, sy, bw2, sh), "◀", UiKit.Grey, 13, e.shiftStart > 6)) st.SetShift(e, e.shiftStart - 1, e.shiftEnd);
            UiKit.Text(new Rect(sx + bw2, sy, lw, sh), Employee.Hour(e.shiftStart), 14, TextAnchor.MiddleCenter, UiKit.Ink);
            if (UiKit.Button(new Rect(sx + bw2 + lw, sy, bw2, sh), "▶", UiKit.Grey, 13, e.shiftStart < e.shiftEnd - 2)) st.SetShift(e, e.shiftStart + 1, e.shiftEnd);
            sx += 2 * bw2 + lw;
            UiKit.Text(new Rect(sx, sy, 14 * s, sh), "-", 14, TextAnchor.MiddleCenter, UiKit.Muted);
            sx += 14 * s;
            if (UiKit.Button(new Rect(sx, sy, bw2, sh), "◀", UiKit.Grey, 13, e.shiftEnd > e.shiftStart + 2)) st.SetShift(e, e.shiftStart, e.shiftEnd - 1);
            UiKit.Text(new Rect(sx + bw2, sy, lw, sh), Employee.Hour(e.shiftEnd), 14, TextAnchor.MiddleCenter, UiKit.Ink);
            if (UiKit.Button(new Rect(sx + bw2 + lw, sy, bw2, sh), "▶", UiKit.Grey, 13, e.shiftEnd < 24)) st.SetShift(e, e.shiftStart, e.shiftEnd + 1);
            // train, promote, let go
            float ay = r.yMax - 32 * s, ah = 26 * s, gap = 6 * s;
            float aw = (r.width - 16 * s - 2 * gap) / 3;
            var tr = new Rect(r.x + 8 * s, ay, aw, ah);
            bool canTrain = e.skill < 5 && e.trainedDay != S.day;
            string tl = e.skill >= 5 ? "MAX SKILL" : e.trainedDay == S.day ? "TRAINED" : "TRAIN " + Util.Money(StaffSystem.TrainCost(e), 0);
            if (UiKit.Button(tr, tl, UiKit.Blue, 12, canTrain)) st.Train(e);
            var to = st.PromotionFor(e);
            var pr = new Rect(tr.xMax + gap, ay, aw, ah);
            string pl = to != null ? "PROMOTE" : def != null && def.promoteTo != null && StaffSystem.RoleOf(def.promoteTo) != null ? "LV " + StaffSystem.RoleOf(def.promoteTo).level : "-";
            if (UiKit.Button(pr, pl, UiKit.Orange, 12, to != null))
            {
                var e2 = e;
                Dialogs.Confirm($"Promote {e.name}?", $"{e.name} becomes {to.name}. The wage goes up to about {Util.Money(System.Math.Max(e.wage * 1.2, to.wage * (1 + 0.15 * (e.skill - 1))))}/h.", "PROMOTE", () => st.Promote(e2));
            }
            var fr = new Rect(pr.xMax + gap, ay, aw, ah);
            return UiKit.Button(fr, "LET GO", UiKit.Red, 12);
        }

        /// <summary>One applicant card; returns true when "hire" was tapped.</summary>
        bool DrawCandidate(Rect r, Employee c)
        {
            var def = c.Def;
            UiKit.Panel(r, Color.white, 12, false);
            var badge = new Rect(r.x + 8 * s, r.y + 8 * s, 42 * s, 42 * s);
            UiKit.Fill(badge, RoleColor(def), 21);
            UiKit.Text(badge, c.Icon, 20, TextAnchor.MiddleCenter, Color.white);
            float tx = badge.xMax + 10 * s, tw = r.xMax - tx - 8 * s;
            FitText(new Rect(tx, r.y + 6 * s, tw - 80 * s, 22 * s), c.name, 16, UiKit.Ink);
            UiKit.Text(new Rect(r.xMax - 88 * s, r.y + 6 * s, 80 * s, 22 * s), Util.Money(c.wage) + "/h", 14, TextAnchor.MiddleRight, UiKit.Green, false, false, UiKit.body);
            FitText(new Rect(tx, r.y + 27 * s, tw, 18 * s), $"{c.RoleName} · {new string('★', c.skill)}{new string('☆', 5 - c.skill)}", 13, UiKit.Muted, TextAnchor.MiddleLeft, UiKit.body);
            FitText(new Rect(tx, r.y + 45 * s, tw, 16 * s), def != null ? def.desc : "", 12, UiKit.Muted, TextAnchor.MiddleLeft, UiKit.body);
            double fee = StaffSystem.HireFee(c);
            var br = new Rect(r.xMax - 128 * s, r.yMax - 34 * s, 120 * s, 28 * s);
            UiKit.Text(new Rect(r.x + 10 * s, r.yMax - 34 * s, 160 * s, 28 * s), "Hiring fee " + Util.Money(fee, 0), 13, TextAnchor.MiddleLeft, UiKit.Muted, false, false, UiKit.body);
            return UiKit.Button(br, "HIRE", UiKit.Green, 15, S.money >= fee);
        }

        // ------------------------------------------------------------------ licenses and upgrades
        void DrawStore(Rect c)
        {
            var ex = g.expansion;
            var L = Data.layout;
            var lic = new List<CategoryDef>();
            foreach (var cat in Data.categories) if (cat.NeedsLicense) lic.Add(cat);
            var ups = new List<JNode>();
            if (Data.upgrades != null) foreach (var u in Data.upgrades.Items) ups.Add(u);
            var rooms = new List<RoomDef>();
            foreach (var r in L.rooms) if (r.cost > 0) rooms.Add(r);
            float gap = 8 * s, headH = 32 * s;
            int cols = Mathf.Max(1, Mathf.FloorToInt((c.width + gap) / (270 * s)));
            float cw = (c.width - gap * (cols - 1)) / cols;
            float infoH = 62 * s, setH = 48 * s, mh = 112 * s, exH = 92 * s, rh = 104 * s, lh = 86 * s, uh = 100 * s;
            var camps = Marketing.Campaigns;
            int mrows = (camps.Length + cols - 1) / cols;
            int rrows = (rooms.Count + cols - 1) / cols, lrows = (lic.Count + cols - 1) / cols, urows = (ups.Count + cols - 1) / cols;
            float setTop = headH + infoH + 8 * s;
            float mTop = setTop + setH + 10 * s;
            float exTop = mTop + headH + mrows * (mh + gap) + 10 * s;
            float rTop = exTop + headH + exH + 10 * s;
            float lTop = rTop + headH + rrows * (rh + gap) + 10 * s;
            float uTop = lTop + headH + lrows * (lh + gap) + 10 * s;
            float contentH = uTop + headH + urows * (uh + gap);
            UiKit.BeginScroll(c, ref scrollMain, contentH);

            // the store at a glance
            UiKit.Text(new Rect(0, 0, c.width, headH), "YOUR STORE", 18, TextAnchor.MiddleLeft, UiKit.Ink);
            var info = new Rect(0, headH, c.width, infoH);
            if (info.yMax >= scrollMain && info.y <= scrollMain + c.height)
            {
                UiKit.Panel(info, Color.white, 12, false);
                int open = 0, all = 0;
                foreach (var r in L.rooms) if (r.cost > 0) { all++; if (S.rooms.Contains(r.id)) open++; }
                var kpis = new[]
                {
                    ("TYPE", L.TierName(S.plots.Count)),
                    ("SIZE", S.plots.Count * Mathf.RoundToInt(L.PLOT * L.PLOT) + " m²"),
                    ("LEVEL", S.level + " · " + Data.LevelTitle(S.level)),
                    ("ROOMS", open + " / " + all),
                };
                float kw = (info.width - 16 * s) / kpis.Length;
                for (int i = 0; i < kpis.Length; i++)
                {
                    var kr = new Rect(info.x + 8 * s + i * kw, info.y + 8 * s, kw - 6 * s, info.height - 16 * s);
                    UiKit.Text(new Rect(kr.x, kr.y, kr.width, 16 * s), kpis[i].Item1, 11, TextAnchor.MiddleLeft, UiKit.Muted, false, false, UiKit.body);
                    FitText(new Rect(kr.x, kr.y + 17 * s, kr.width, 24 * s), kpis[i].Item2, 16, UiKit.Ink);
                }
            }

            // name and opening hours
            var sr = new Rect(0, setTop, c.width, setH);
            if (sr.yMax >= scrollMain && sr.y <= scrollMain + c.height) DrawStoreSettings(sr);

            // marketing campaigns
            int boost = Mathf.RoundToInt(Marketing.Boost(S) * 100);
            UiKit.Text(new Rect(0, mTop, c.width, headH), "MARKETING" + (boost > 0 ? $"  ·  now +{boost}% customers" : ""), 18, TextAnchor.MiddleLeft, UiKit.Ink);
            for (int i = 0; i < camps.Length; i++)
            {
                var r = new Rect(i % cols * (cw + gap), mTop + headH + i / cols * (mh + gap), cw, mh);
                if (r.yMax < scrollMain || r.y > scrollMain + c.height) continue;
                DrawCampaignCard(r, camps[i]);
            }

            // the next expansion
            UiKit.Text(new Rect(0, exTop, c.width, headH), "STORE EXPANSION", 18, TextAnchor.MiddleLeft, UiKit.Ink);
            var er = new Rect(0, exTop + headH, c.width, exH);
            if (er.yMax >= scrollMain && er.y <= scrollMain + c.height) DrawExpansionCard(er, ex);

            // rooms
            UiKit.Text(new Rect(0, rTop, c.width, headH), "ROOMS", 18, TextAnchor.MiddleLeft, UiKit.Ink);
            for (int i = 0; i < rooms.Count; i++)
            {
                var r = new Rect(i % cols * (cw + gap), rTop + headH + i / cols * (rh + gap), cw, rh);
                if (r.yMax < scrollMain || r.y > scrollMain + c.height) continue;
                DrawRoomCard(r, rooms[i], ex);
            }

            UiKit.Text(new Rect(0, lTop, c.width, headH), "LICENSES", 18, TextAnchor.MiddleLeft, UiKit.Ink);
            for (int i = 0; i < lic.Count; i++)
            {
                var cat = lic[i];
                var r = new Rect(i % cols * (cw + gap), lTop + headH + i / cols * (lh + gap), cw, lh);
                if (r.yMax < scrollMain || r.y > scrollMain + c.height) continue;
                bool has = S.licenses.Contains(cat.id), locked = S.level < cat.licenseLevel;
                UiKit.Panel(r, Color.white, 12, false);
                var badge = new Rect(r.x + 8 * s, r.y + 8 * s, 8 * s, r.height - 16 * s);
                UiKit.Fill(badge, UiKit.Hex(string.IsNullOrEmpty(cat.color) ? "#90a4ae" : cat.color), 4);
                float tx = badge.xMax + 10 * s, tw = r.xMax - tx - 8 * s;
                FitText(new Rect(tx, r.y + 6 * s, tw, 22 * s), cat.licenseName, 16, UiKit.Ink);
                UiKit.Text(new Rect(tx, r.y + 28 * s, tw, 18 * s), "Sell " + cat.name, 13, TextAnchor.MiddleLeft, UiKit.Muted, false, false, UiKit.body);
                var br = new Rect(r.xMax - 108 * s, r.yMax - 36 * s, 100 * s, 28 * s);
                if (has)
                {
                    UiKit.Fill(br, UiKit.Hex("#e8f5e9"), 8);
                    UiKit.Text(br, "OWNED", 14, TextAnchor.MiddleCenter, UiKit.Green);
                    continue;
                }
                UiKit.Text(new Rect(tx, r.yMax - 36 * s, 100 * s, 28 * s), Util.Money(cat.licenseCost, 0), 17, TextAnchor.MiddleLeft, UiKit.Green);
                if (UiKit.Button(br, locked ? "Level " + cat.licenseLevel : "BUY", locked ? UiKit.Grey : UiKit.Green, 14, !locked)) BuyLicense(cat);
            }
            UiKit.Text(new Rect(0, uTop, c.width, headH), "UPGRADES", 18, TextAnchor.MiddleLeft, UiKit.Ink);
            for (int i = 0; i < ups.Count; i++)
            {
                var u = ups[i];
                var r = new Rect(i % cols * (cw + gap), uTop + headH + i / cols * (uh + gap), cw, uh);
                if (r.yMax < scrollMain || r.y > scrollMain + c.height) continue;
                string id = u["id"].S();
                int level = u["level"].I(), cost = u["cost"].I();
                bool has = S.upgrades.Contains(id), locked = S.level < level;
                UiKit.Panel(r, Color.white, 12, false);
                float tx = r.x + 10 * s, tw = r.width - 20 * s;
                FitText(new Rect(tx, r.y + 6 * s, tw, 22 * s), u["name"].S(id), 16, UiKit.Ink);
                UiKit.Text(new Rect(tx, r.y + 28 * s, tw, 34 * s), u["desc"].S(""), 12, TextAnchor.UpperLeft, UiKit.Muted, false, true, UiKit.body);
                var br = new Rect(r.xMax - 108 * s, r.yMax - 34 * s, 100 * s, 28 * s);
                if (has)
                {
                    UiKit.Fill(br, UiKit.Hex("#e8f5e9"), 8);
                    UiKit.Text(br, "OWNED", 14, TextAnchor.MiddleCenter, UiKit.Green);
                    continue;
                }
                UiKit.Text(new Rect(tx, r.yMax - 34 * s, 120 * s, 28 * s), Util.Money(cost, 0), 17, TextAnchor.MiddleLeft, UiKit.Green);
                if (UiKit.Button(br, locked ? "Level " + level : "BUY", locked ? UiKit.Grey : UiKit.Green, 14, !locked)) BuyUpgrade(id, u["name"].S(id), level, cost);
            }
            UiKit.EndScroll();
            UiKit.ScrollBar(c, scrollMain, contentH);
        }

        void DrawCampaignCard(Rect r, CampaignDef d)
        {
            bool locked = S.level < d.level;
            int left = Marketing.DaysLeft(S, d.id);
            UiKit.Panel(r, left > 0 ? UiKit.Hex("#f1f8e9") : Color.white, 12, false);
            var badge = new Rect(r.x + 8 * s, r.y + 8 * s, 40 * s, 40 * s);
            UiKit.Fill(badge, UiKit.Hex(left > 0 ? "#dcedc8" : "#fff3e0"), 10);
            UiKit.Text(badge, d.icon, 21, TextAnchor.MiddleCenter, UiKit.Ink);
            float tx = badge.xMax + 8 * s, tw = r.xMax - tx - 8 * s;
            FitText(new Rect(tx, r.y + 6 * s, tw, 22 * s), d.name, 16, locked ? UiKit.Muted : UiKit.Ink);
            string more = $"+{Mathf.RoundToInt(d.boost * 100)}% customers for {d.days} day{(d.days > 1 ? "s" : "")}.";
            UiKit.Text(new Rect(tx, r.y + 28 * s, tw, 40 * s), d.desc + " " + more, 12, TextAnchor.UpperLeft, UiKit.Muted, false, true, UiKit.body);
            var br = new Rect(r.xMax - 128 * s, r.yMax - 34 * s, 120 * s, 28 * s);
            var info = new Rect(r.x + 10 * s, r.yMax - 34 * s, br.x - r.x - 16 * s, 28 * s);
            if (left > 0)
            {
                UiKit.Fill(info, UiKit.Hex("#c8e6c9"), 8);
                FitText(info, $"RUNNING · {left} day{(left > 1 ? "s" : "")} left", 13, UiKit.Green, TextAnchor.MiddleCenter);
            }
            else UiKit.Text(info, Util.Money(d.cost, 0), 17, TextAnchor.MiddleLeft, UiKit.Green);
            string label = locked ? "Level " + d.level : left > 0 ? "EXTEND " + Util.Money(d.cost, 0) : "LAUNCH";
            if (UiKit.Button(br, label, locked ? UiKit.Grey : UiKit.Orange, 14, !locked) && Marketing.Launch(g, d.id)) bought = true;
        }

        // ------------------------------------------------------------------ store name and opening hours
        TouchScreenKeyboard renameKb;
        /// <summary>The new name being typed (null = not renaming).</summary>
        string renameText;

        void DrawStoreSettings(Rect r)
        {
            UiKit.Panel(r, Color.white, 12, false);
            float bh = 30 * s, by = r.y + (r.height - bh) / 2;
            float half = r.width * 0.56f;
            // the name (with a caret while it is being typed)
            var nameR = new Rect(r.x + 10 * s, r.y + 4 * s, half - 120 * s, r.height - 8 * s);
            UiKit.Text(new Rect(nameR.x, nameR.y, nameR.width, 14 * s), "STORE NAME", 11, TextAnchor.MiddleLeft, UiKit.Muted, false, false, UiKit.body);
            if (renameText != null)
            {
                string caret = renameKb == null && Time.unscaledTime % 1 < 0.5f ? "|" : "";
                FitText(new Rect(nameR.x, nameR.y + 14 * s, nameR.width, 24 * s), renameText + caret, 16, UiKit.Blue);
                var ok = new Rect(r.x + half - 108 * s, by, 52 * s, bh);
                var no = new Rect(r.x + half - 52 * s, by, 46 * s, bh);
                if (UiKit.Button(ok, "SAVE", UiKit.Green, 13)) ApplyRename();
                if (UiKit.Button(no, "X", UiKit.Grey, 13)) CancelRename();
            }
            else
            {
                FitText(new Rect(nameR.x, nameR.y + 14 * s, nameR.width, 24 * s), S.storeName, 16, UiKit.Ink);
                if (UiKit.Button(new Rect(r.x + half - 108 * s, by, 100 * s, bh), "RENAME", UiKit.Blue, 13)) StartRename();
            }
            // closing time
            float x2 = r.x + half + 8 * s, w2 = r.xMax - x2 - 10 * s;
            UiKit.Text(new Rect(x2, r.y + 4 * s, w2, 14 * s), $"OPENS {S.openHour}:00 · CLOSES", 11, TextAnchor.MiddleLeft, UiKit.Muted, false, false, UiKit.body);
            var minus = new Rect(x2, r.y + 18 * s, 34 * s, 26 * s);
            var hourR = new Rect(minus.xMax + 4 * s, minus.y, 70 * s, 26 * s);
            var plus = new Rect(hourR.xMax + 4 * s, minus.y, 34 * s, 26 * s);
            UiKit.Text(hourR, S.closeHour + ":00", 17, TextAnchor.MiddleCenter, UiKit.Ink);
            if (UiKit.Button(minus, "-", UiKit.Blue, 16, S.closeHour > 17, sound: "key")) SetCloseHour(S.closeHour - 1);
            if (UiKit.Button(plus, "+", UiKit.Blue, 16, S.closeHour < 24, sound: "key")) SetCloseHour(S.closeHour + 1);
            if (plus.xMax + 8 * s < r.xMax - 10 * s)
                FitText(new Rect(plus.xMax + 8 * s, minus.y, r.xMax - plus.xMax - 18 * s, 26 * s), "Late hours bring evening shoppers", 12, UiKit.Muted, TextAnchor.MiddleLeft, UiKit.body);
        }

        void SetCloseHour(int h)
        {
            h = Mathf.Clamp(h, 17, 24);
            if (h == S.closeHour) return;
            // the clock is already past the new closing time: the store closes right away
            S.closeHour = h;
            g.RefreshMarketingVisuals();
            Toasts.Show($"Store now closes at {h}:00", ToastKind.Info, 2.5f, "🕒");
        }

        void StartRename()
        {
            renameText = S.storeName;
            renameKb = null;
            if (g.input.touchMode && TouchScreenKeyboard.isSupported)
                renameKb = TouchScreenKeyboard.Open(S.storeName, TouchScreenKeyboardType.Default, false, false, false, false, "Store name", 22);
        }

        void TickRename()
        {
            if (renameKb != null)
            {
                renameText = renameKb.text ?? renameText;
                if (renameText.Length > 22) renameText = renameText.Substring(0, 22);
                var st = renameKb.status;
                if (st == TouchScreenKeyboard.Status.Done) ApplyRename();
                else if (st == TouchScreenKeyboard.Status.Canceled) CancelRename();
                else if (st != TouchScreenKeyboard.Status.Visible) renameKb = null; // closed: SAVE or X in the app
                return;
            }
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                CancelRename();
                return;
            }
            foreach (char ch in Input.inputString)
            {
                if (ch == '\b') { if (renameText.Length > 0) renameText = renameText.Substring(0, renameText.Length - 1); }
                else if (ch == '\n' || ch == '\r') { ApplyRename(); return; }
                else if (renameText.Length < 22 && !char.IsControl(ch)) renameText += ch;
            }
        }

        void CancelRename()
        {
            if (renameKb != null && renameKb.active) renameKb.active = false;
            renameKb = null;
            renameText = null;
        }

        void ApplyRename()
        {
            string v = (renameText ?? "").Trim();
            CancelRename();
            if (v.Length == 0 || v == S.storeName) return;
            S.storeName = v;
            g.expansion.RebuildStore();
            g.RefreshMarketingVisuals();
            GameAudio.Play("success");
            Toasts.Show($"Store renamed to {v}!", ToastKind.Good);
        }

        void DrawExpansionCard(Rect r, Expansion ex)
        {
            var L = Data.layout;
            UiKit.Panel(r, Color.white, 12, false);
            int next = ex != null ? ex.NextIndex() : -1;
            var badge = new Rect(r.x + 8 * s, r.y + 8 * s, 46 * s, 46 * s);
            UiKit.Fill(badge, UiKit.Hex("#fff3e0"), 12);
            UiKit.Text(badge, next < 0 ? "🏆" : "🏗️", 24, TextAnchor.MiddleCenter, UiKit.Ink);
            float tx = badge.xMax + 10 * s, tw = r.xMax - tx - 8 * s;
            if (next < 0)
            {
                FitText(new Rect(tx, r.y + 10 * s, tw, 22 * s), "Your store is fully expanded!", 16, UiKit.Ink);
                UiKit.Text(new Rect(tx, r.y + 34 * s, tw, 18 * s), "A true " + L.TierName(S.plots.Count) + ".", 13, TextAnchor.MiddleLeft, UiKit.Muted, false, false, UiKit.body);
                return;
            }
            var e = L.expansions[next];
            int after = S.plots.Count + e.plots.Count;
            FitText(new Rect(tx, r.y + 6 * s, tw, 22 * s), $"Expansion {next + 1} of {L.expansions.Count}: +{Expansion.AreaM2(e)} m²", 16, UiKit.Ink);
            FitText(new Rect(tx, r.y + 28 * s, tw, 18 * s), $"After: {L.TierName(after)} · more customers, more shelves", 13, UiKit.Muted, TextAnchor.MiddleLeft, UiKit.body);
            var br = new Rect(r.xMax - 168 * s, r.yMax - 36 * s, 160 * s, 28 * s);
            UiKit.Text(new Rect(tx, r.yMax - 36 * s, 120 * s, 28 * s), Util.Money(e.cost, 0), 17, TextAnchor.MiddleLeft, UiKit.Green);
            if (ex.IsBuilding)
            {
                UiKit.Fill(br, UiKit.Hex("#fff3e0"), 8);
                FitText(br, "🚧 Building · ready " + ex.ReadyText(), 13, UiKit.Orange, TextAnchor.MiddleCenter);
                return;
            }
            bool locked = S.level < e.level;
            if (UiKit.Button(br, locked ? "Level " + e.level : "EXPAND", locked ? UiKit.Grey : UiKit.Green, 14, !locked))
                ex.TryExpansion(next, Close);
        }

        void DrawRoomCard(Rect r, RoomDef room, Expansion ex)
        {
            bool has = S.rooms.Contains(room.id);
            string why = has || ex == null ? null : ex.RoomBlocker(room);
            bool levelLocked = S.level < room.level;
            UiKit.Panel(r, Color.white, 12, false);
            float tx = r.x + 10 * s, tw = r.width - 20 * s;
            FitText(new Rect(tx, r.y + 6 * s, tw, 22 * s), room.name, 16, UiKit.Ink);
            string desc = !has && why != null && !levelLocked ? why : room.desc;
            UiKit.Text(new Rect(tx, r.y + 28 * s, tw, 36 * s), desc, 12, TextAnchor.UpperLeft, !has && why != null && !levelLocked ? UiKit.Red : UiKit.Muted, false, true, UiKit.body);
            var br = new Rect(r.xMax - 108 * s, r.yMax - 34 * s, 100 * s, 28 * s);
            if (has)
            {
                UiKit.Fill(br, UiKit.Hex("#e8f5e9"), 8);
                UiKit.Text(br, "OPEN", 14, TextAnchor.MiddleCenter, UiKit.Green);
                return;
            }
            UiKit.Text(new Rect(tx, r.yMax - 34 * s, 120 * s, 28 * s), Util.Money(room.cost, 0), 17, TextAnchor.MiddleLeft, UiKit.Green);
            string label = levelLocked ? "Level " + room.level : why != null ? "LOCKED" : "UNLOCK";
            if (UiKit.Button(br, label, why != null ? UiKit.Grey : UiKit.Green, 14, why == null)) ex.TryUnlockRoom(room.id);
        }

        void BuyLicense(CategoryDef c)
        {
            if (!c.NeedsLicense || S.licenses.Contains(c.id) || S.level < c.licenseLevel) return;
            if (!g.eco.Pay(c.licenseCost, "licenses")) return;
            S.licenses.Add(c.id);
            GameAudio.Play("unlock");
            Toasts.Show($"{c.licenseName} acquired! You can now sell {c.name}.", ToastKind.Good, 3, "📜");
        }

        void BuyUpgrade(string id, string name, int level, int cost)
        {
            if (S.upgrades.Contains(id) || S.level < level) return;
            if (!g.eco.Pay(cost, "upgrades")) return;
            S.upgrades.Add(id);
            GameAudio.Play("unlock");
            Toasts.Show($"{name} installed!", ToastKind.Good);
            g.OnUpgradeBought(id);
        }

        // ------------------------------------------------------------------ the price card
        void DrawPriceCard()
        {
            if (!Data.productMap.TryGetValue(pricePid, out var p)) { pricePid = null; return; }
            var safe = UiKit.safe;
            if (open) UiKit.Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0, 0, 0, 0.35f));
            float w = Mathf.Min(470 * s, safe.width - 24 * s), h = Mathf.Min(300 * s, safe.height - 16 * s);
            var box = new Rect(safe.center.x - w / 2, safe.center.y - h / 2, w, h);
            UiKit.Panel(box, UiKit.Light, 16);
            float hh = 40 * s, pad = 12 * s;
            var head = new Rect(box.x, box.y, box.width, hh);
            UiKit.Fill(head, UiKit.Blue, 16);
            UiKit.Fill(new Rect(head.x, head.yMax - 16 * s, head.width, 16 * s), UiKit.Blue);
            UiKit.Text(head, "SET PRICE", 20, TextAnchor.MiddleCenter, Color.white, true);
            float cur = S.prices.TryGetValue(p.id, out var v) ? v : p.price;
            // product, info and the verdict
            var icon = new Rect(box.x + pad, head.yMax + 8 * s, 64 * s, 64 * s);
            BoxTile(icon, p);
            float tx = icon.xMax + 10 * s, tw = box.xMax - pad - tx;
            FitText(new Rect(tx, icon.y, tw, 22 * s), p.name, 18, UiKit.Ink);
            float margin = cur > 0 ? (cur - p.cost) / cur : 0;
            UiKit.Text(new Rect(tx, icon.y + 22 * s, tw, 20 * s), $"Cost {Util.Money(p.cost)} · Market {Util.Money(p.price)} · Margin {Mathf.RoundToInt(margin * 100)}%",
                12, TextAnchor.MiddleLeft, UiKit.Muted, false, false, UiKit.body);
            float ratio = cur / p.price;
            string verdict; Color vc;
            if (ratio > 1.25f) { verdict = "Customers think this is way too expensive"; vc = UiKit.Red; }
            else if (ratio > 1.1f) { verdict = "A bit pricey - some customers will skip it"; vc = UiKit.Hex("#e65100"); }
            else if (ratio < 0.9f) { verdict = "Bargain! Customers love it (low margin)"; vc = UiKit.Green; }
            else { verdict = "Fair price"; vc = UiKit.Green; }
            FitText(new Rect(tx, icon.y + 42 * s, tw, 20 * s), verdict, 14, vc, TextAnchor.MiddleLeft, UiKit.body);
            // the price
            var big = new Rect(box.x, icon.yMax + 2 * s, box.width, 46 * s);
            UiKit.Text(big, Util.Money(g.shelves.PriceOf(p.id)), 36, TextAnchor.MiddleCenter, UiKit.Ink);
            if (S.promos.TryGetValue(p.id, out var promo) && promo > 0)
                UiKit.Text(new Rect(big.xMax - 140 * s, big.y, 130 * s, big.height), $"sale -{Mathf.RoundToInt(promo)}%", 14, TextAnchor.MiddleRight, UiKit.Hex("#f9a825"));
            // steppers
            float[] steps = { -1, -0.1f, -0.01f, 0.01f, 0.1f, 1 };
            string[] labels = { "-1", "-0.10", "-0.01", "+0.01", "+0.10", "+1" };
            float gap = 6 * s, bw = (box.width - 2 * pad - gap * 5) / 6, by = big.yMax + 4 * s;
            for (int i = 0; i < 6; i++)
                if (UiKit.Button(new Rect(box.x + pad + i * (bw + gap), by, bw, 36 * s), labels[i], steps[i] < 0 ? UiKit.Red : UiKit.Green, 15, sound: "key"))
                    g.shelves.SetPrice(p.id, cur + steps[i]);
            float b3 = (box.width - 2 * pad - gap * 2) / 3, y2 = by + 36 * s + 8 * s;
            if (UiKit.Button(new Rect(box.x + pad, y2, b3, 38 * s), "Market price", UiKit.Grey, 15)) g.shelves.SetPrice(p.id, p.price);
            if (UiKit.Button(new Rect(box.x + pad + b3 + gap, y2, b3, 38 * s), "Round to .99", UiKit.Grey, 15)) g.shelves.SetPrice(p.id, Mathf.Floor(cur) + 0.99f);
            if (UiKit.Button(new Rect(box.x + pad + 2 * (b3 + gap), y2, b3, 38 * s), "Done", UiKit.Blue, 16))
            {
                ClosePrice();
                UiKit.ConsumeTaps();
            }
        }
    }
}
