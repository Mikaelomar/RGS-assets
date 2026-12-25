"""Caption ribbons and the end card for the Google Play promo video (1920 x 1080).

    python3 make_video_art.py   (writes cap1.png ... and endcard.png next to this file)

The captions are red ribbons like the one on the feature graphic, with white Lilita One letters; the end card is
the feature graphic (the owner's key art) on a blurred copy of itself with the tagline. make_promo_video.ps1 puts
them over the recorded game footage.
"""
from pathlib import Path

from PIL import Image, ImageDraw, ImageFilter, ImageFont

HERE = Path(__file__).resolve().parent
UNITY = HERE.parents[2]
FONT = str(UNITY / "Assets/Resources/Fonts/LilitaOne.ttf")
FEATURE = UNITY.parent / "supermarket-simulator/store/graphics/feature-graphic.png"
W, H = 1920, 1080

CAPTIONS = [
    "RUN YOUR OWN SUPERMARKET!",
    "SERVE YOUR CUSTOMERS",
    "FRESH FRUIT & VEGGIES",
    "STOCK THE SHELVES",
    "HIRE YOUR DREAM TEAM",
    "GROW TO A MEGA HYPERMARKET!",
]


def ribbon(text, size=86, top=56, color_top=(255, 82, 72), color_bottom=(206, 30, 36)):
    """A pill-shaped ribbon with the text, centered at the top of a transparent 1920 x 1080 picture."""
    font = ImageFont.truetype(FONT, size)
    l, t, r, b = font.getbbox(text)
    tw, th = r - l, b - t
    pad_x, rh = 64, int(size * 1.55)
    rw = tw + 2 * pad_x
    x0, y0 = (W - rw) // 2, top
    canvas = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    # soft shadow under the ribbon
    sh = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    ImageDraw.Draw(sh).rounded_rectangle((x0, y0 + 10, x0 + rw, y0 + rh + 10), radius=rh // 2, fill=(0, 0, 0, 120))
    canvas.alpha_composite(sh.filter(ImageFilter.GaussianBlur(14)))
    # the ribbon: a vertical red gradient with a white rim
    grad = Image.new("RGBA", (rw, rh))
    gd = ImageDraw.Draw(grad)
    for y in range(rh):
        k = y / max(1, rh - 1)
        c = tuple(int(color_top[i] + (color_bottom[i] - color_top[i]) * k) for i in range(3))
        gd.line((0, y, rw, y), fill=c + (255,))
    # a little gloss on the upper half
    gloss = Image.new("RGBA", (rw, rh), (0, 0, 0, 0))
    ImageDraw.Draw(gloss).rounded_rectangle((10, 6, rw - 10, rh // 2), radius=rh // 4, fill=(255, 255, 255, 38))
    grad.alpha_composite(gloss)
    mask = Image.new("L", (rw, rh), 0)
    ImageDraw.Draw(mask).rounded_rectangle((0, 0, rw - 1, rh - 1), radius=rh // 2, fill=255)
    pill = Image.new("RGBA", (rw, rh), (0, 0, 0, 0))
    pill.paste(grad, (0, 0), mask)
    canvas.alpha_composite(pill, (x0, y0))
    ImageDraw.Draw(canvas).rounded_rectangle((x0, y0, x0 + rw - 1, y0 + rh - 1), radius=rh // 2, outline=(255, 255, 255, 255), width=6)
    # the letters: white with a dark red edge and a small drop shadow
    tx, ty = (W - tw) // 2 - l, y0 + (rh - th) // 2 - t
    d = ImageDraw.Draw(canvas)
    d.text((tx, ty + 5), text, font=font, fill=(110, 0, 0, 150))
    d.text((tx, ty), text, font=font, fill=(255, 255, 255, 255), stroke_width=3, stroke_fill=(140, 10, 16, 255))
    return canvas


def endcard():
    art = Image.open(FEATURE).convert("RGB")
    # background: the same picture, filling the frame, blurred and a little darker
    bg = art.resize((W, int(W * art.height / art.width)), Image.LANCZOS)
    top = (bg.height - H) // 2
    bg = bg.crop((0, top, W, top + H)) if bg.height >= H else bg.resize((W, H))
    bg = bg.filter(ImageFilter.GaussianBlur(28))
    bg = Image.blend(bg, Image.new("RGB", (W, H), (20, 10, 10)), 0.35).convert("RGBA")
    fw = 1560
    fg = art.resize((fw, int(fw * art.height / art.width)), Image.LANCZOS).convert("RGBA")
    fx, fy = (W - fw) // 2, 70
    # rounded corners, a white frame and a shadow for the picture
    m = Image.new("L", fg.size, 0)
    ImageDraw.Draw(m).rounded_rectangle((0, 0, fg.width - 1, fg.height - 1), radius=36, fill=255)
    sh = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    ImageDraw.Draw(sh).rounded_rectangle((fx, fy + 14, fx + fg.width, fy + fg.height + 14), radius=40, fill=(0, 0, 0, 150))
    bg.alpha_composite(sh.filter(ImageFilter.GaussianBlur(20)))
    framed = Image.new("RGBA", fg.size, (0, 0, 0, 0))
    framed.paste(fg, (0, 0), m)
    bg.alpha_composite(framed, (fx, fy))
    ImageDraw.Draw(bg).rounded_rectangle((fx, fy, fx + fg.width - 1, fy + fg.height - 1), radius=36, outline=(255, 255, 255, 255), width=8)
    tag = ribbon("FROM CORNER SHOP TO HYPERMARKET", size=72, top=fy + fg.height + 40,
                 color_top=(255, 196, 46), color_bottom=(236, 140, 0))
    bg.alpha_composite(tag)
    return bg.convert("RGB")


if __name__ == "__main__":
    for i, text in enumerate(CAPTIONS, 1):
        ribbon(text).save(HERE / f"cap{i}.png", optimize=True)
    endcard().save(HERE / "endcard.png", optimize=True)
    print("ok")
