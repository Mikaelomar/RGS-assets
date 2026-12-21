#!/usr/bin/env python3
"""Draws the pictures of the register UI: the cash register icon of the CHECKOUT button (Resources/UI/register.png)
and the play money of the change panel plus the delete key of the card terminal (Resources/UI/money.png, 1024 x 1024;
the places of the pictures are in UI/UiArt.cs).

    python3 Tools/UI/make_register_art.py
"""
import os, sys
from PIL import Image, ImageChops, ImageDraw, ImageFont, ImageFilter

ROOT = sys.argv[1] if len(sys.argv) > 1 else os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
FONT = os.path.join(ROOT, "Assets", "Resources", "Fonts", "LilitaOne.ttf")
OUT = os.path.join(ROOT, "Assets", "Resources", "UI")
SS = 4  # supersampling

def hexc(h, a=255):
    h = h.lstrip("#")
    return (int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16), a)

def font(px):
    return ImageFont.truetype(FONT, px)

def text_center(d, cx, cy, s, f, fill, stroke=0, stroke_fill=None):
    box = d.textbbox((0, 0), s, font=f, stroke_width=stroke)
    w, h = box[2] - box[0], box[3] - box[1]
    d.text((cx - w / 2 - box[0], cy - h / 2 - box[1]), s, font=f, fill=fill, stroke_width=stroke, stroke_fill=stroke_fill)

# ---------------------------------------------------------------- the cash register icon (256 x 256)
def register():
    S = 256 * SS
    im = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    k = SS
    ol = hexc("#1d2e3c")
    # receipt paper out of the top
    d.rounded_rectangle((150 * k, 18 * k, 200 * k, 92 * k), 6 * k, fill=hexc("#ffffff"), outline=ol, width=5 * k)
    for i in range(3):
        d.line((160 * k, (34 + i * 14) * k, 190 * k, (34 + i * 14) * k), fill=hexc("#90a4ae"), width=4 * k)
    # display on a post
    d.rounded_rectangle((44 * k, 30 * k, 142 * k, 92 * k), 10 * k, fill=hexc("#263238"), outline=ol, width=6 * k)
    d.rounded_rectangle((54 * k, 40 * k, 132 * k, 80 * k), 6 * k, fill=hexc("#1de9b6"))
    text_center(d, 93 * k, 61 * k, "$", font(40 * k), hexc("#0b3d33"))
    d.rectangle((84 * k, 90 * k, 102 * k, 110 * k), fill=hexc("#37474f"), outline=ol, width=5 * k)
    # body with the keypad
    d.polygon([(26 * k, 196 * k), (230 * k, 196 * k), (214 * k, 104 * k), (42 * k, 104 * k)], fill=hexc("#ff7043"), outline=ol)
    d.line([(26 * k, 196 * k), (42 * k, 104 * k), (214 * k, 104 * k), (230 * k, 196 * k)], fill=ol, width=7 * k, joint="curve")
    keys = ["#fff3e0", "#fff3e0", "#fff3e0", "#fff3e0", "#fff3e0", "#fff3e0", "#fff3e0", "#fff3e0", "#66bb6a"]
    for r in range(3):
        for c in range(4):
            x0 = (58 + c * 36 - r * 3) * k
            x0 += int(r * 0)
            y0 = (114 + r * 26) * k
            col = "#ffd54f" if c == 3 else "#fff3e0"
            if r == 2 and c == 3: col = "#66bb6a"
            d.rounded_rectangle((x0, y0, x0 + 28 * k, y0 + 18 * k), 5 * k, fill=hexc(col), outline=ol, width=3 * k)
    # cash drawer
    d.rounded_rectangle((18 * k, 192 * k, 238 * k, 238 * k), 10 * k, fill=hexc("#455a64"), outline=ol, width=7 * k)
    d.rounded_rectangle((98 * k, 208 * k, 158 * k, 222 * k), 6 * k, fill=hexc("#cfd8dc"), outline=ol, width=3 * k)
    im = im.resize((256, 256), Image.LANCZOS)
    im.save(os.path.join(OUT, "register.png"), optimize=True)

# ---------------------------------------------------------------- play money (bills and coins) in one 1024 x 1024 atlas
BILLS = [("1", "#43a047", "#1b5e20", "#c8e6c9"), ("5", "#1e88e5", "#0d47a1", "#bbdefb"), ("10", "#fb8c00", "#bf360c", "#ffe0b2"),
         ("20", "#8e24aa", "#4a148c", "#e1bee7"), ("50", "#e53935", "#8e0000", "#ffcdd2")]
COINS = [("25", "#eceff1", "#90a4ae", "#546e7a"), ("10", "#eceff1", "#90a4ae", "#546e7a"), ("5", "#e0e0e0", "#9e9e9e", "#616161"),
         ("1", "#ffcc80", "#c47a3e", "#7b4320")]
BW, BH = 480, 192   # a bill tile
CD = 224            # a coin tile

def bill(value, base, dark, light):
    W, H = BW * SS, BH * SS
    k = SS
    im = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    d.rounded_rectangle((4 * k, 4 * k, W - 4 * k, H - 4 * k), 18 * k, fill=hexc(base), outline=hexc(dark), width=7 * k)
    d.rounded_rectangle((20 * k, 20 * k, W - 20 * k, H - 20 * k), 12 * k, outline=hexc(light), width=4 * k)
    # a pattern of rings, like engraving (kept inside the inner border)
    cx, cy = W / 2, H / 2
    pat = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    pd = ImageDraw.Draw(pat)
    for i in range(7):
        rx, ry = (60 + i * 26) * k, (38 + i * 13) * k
        pd.ellipse((cx - rx, cy - ry, cx + rx, cy + ry), outline=hexc(light, 70), width=2 * k)
    mask = Image.new("L", (W, H), 0)
    ImageDraw.Draw(mask).rounded_rectangle((24 * k, 24 * k, W - 24 * k, H - 24 * k), 10 * k, fill=255)
    pat.putalpha(ImageChops.multiply(pat.getchannel("A"), mask))
    im.alpha_composite(pat)
    d = ImageDraw.Draw(im)
    # the middle oval with the value
    d.ellipse((cx - 88 * k, cy - 70 * k, cx + 88 * k, cy + 70 * k), fill=hexc("#ffffff", 235), outline=hexc(dark), width=6 * k)
    text_center(d, cx, cy + 2 * k, "$" + value, font((84 if len(value) < 2 else 74) * k), hexc(dark))
    # corner numbers
    f = font(40 * k)
    for (x, y) in ((54, 50), (BW - 54, 50), (54, BH - 50), (BW - 54, BH - 50)):
        text_center(d, x * k, y * k, value, f, hexc("#ffffff"), stroke=4 * k, stroke_fill=hexc(dark))
    return im.resize((BW, BH), Image.LANCZOS)

def coin(value, face, edge, ink):
    W = CD * SS
    k = SS
    im = Image.new("RGBA", (W, W), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    d.ellipse((6 * k, 6 * k, W - 6 * k, W - 6 * k), fill=hexc(edge), outline=hexc(ink), width=6 * k)
    d.ellipse((22 * k, 22 * k, W - 22 * k, W - 22 * k), fill=hexc(face))
    # soft shine at the top left
    shine = Image.new("RGBA", (W, W), (0, 0, 0, 0))
    sd = ImageDraw.Draw(shine)
    sd.ellipse((40 * k, 34 * k, 130 * k, 104 * k), fill=(255, 255, 255, 120))
    shine = shine.filter(ImageFilter.GaussianBlur(14 * k))
    im.alpha_composite(shine)
    d = ImageDraw.Draw(im)
    d.ellipse((34 * k, 34 * k, W - 34 * k, W - 34 * k), outline=hexc(edge), width=5 * k)
    # dots around the edge
    import math
    for i in range(24):
        a = i / 24 * math.tau
        r = (CD / 2 - 14) * k
        x, y = W / 2 + math.cos(a) * r, W / 2 + math.sin(a) * r
        d.ellipse((x - 3 * k, y - 3 * k, x + 3 * k, y + 3 * k), fill=hexc(face, 200))
    text_center(d, W / 2, W / 2 + 2 * k, value + "¢", font((78 if len(value) > 1 else 88) * k), hexc(ink))
    return im.resize((CD, CD), Image.LANCZOS)

def backspace():
    """The delete key of the card terminal: an arrow-shaped label with an x (240 x 160)."""
    W, H = 240 * SS, 160 * SS
    k = SS
    im = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    ink = hexc("#1d2e3c")
    pts = [(14 * k, 80 * k), (78 * k, 16 * k), (226 * k, 16 * k), (226 * k, 144 * k), (78 * k, 144 * k)]
    d.polygon(pts, fill=ink)
    d.line((118 * k, 48 * k, 182 * k, 112 * k), fill=hexc("#ffffff"), width=18 * k)
    d.line((182 * k, 48 * k, 118 * k, 112 * k), fill=hexc("#ffffff"), width=18 * k)
    return im.resize((240, 160), Image.LANCZOS)

def money():
    atlas = Image.new("RGBA", (1024, 1024), (0, 0, 0, 0))
    for i, b in enumerate(BILLS):
        atlas.alpha_composite(bill(*b), (8, 8 + i * (BH + 8)))
    for j, c in enumerate(COINS):
        atlas.alpha_composite(coin(*c), (512 + 8, 8 + j * (CD + 8)))
    atlas.alpha_composite(backspace(), (760, 8))
    atlas.save(os.path.join(OUT, "money.png"), optimize=True)
    # rects (x, y, w, h in px, y down) for the code
    for i, b in enumerate(BILLS): print("bill", b[0], (8, 8 + i * (BH + 8), BW, BH))
    for j, c in enumerate(COINS): print("coin", c[0], (520, 8 + j * (CD + 8), CD, CD))
    print("backspace", (760, 8, 240, 160))

register()
money()
print("ok")
