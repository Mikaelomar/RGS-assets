#!/usr/bin/env python3
"""Builds Assets/Resources/UI/emoji.png: the 160 emoji icons the game's texts use, in a 16 x 10 atlas.

The web version shows emoji with the phone's own emoji font. Unity's IMGUI cannot draw colour emoji, so the
game draws these icons from an atlas instead (UI/Emoji.cs, the KEYS there must stay in this order).
The artwork is Noto Color Emoji (Apache License 2.0, see NOTO-EMOJI-LICENSE.txt next to the atlas).

    python3 Tools/UI/make_emoji_atlas.py [path/to/NotoColorEmoji.ttf]
"""
import os
import sys

from PIL import Image, ImageDraw, ImageFont

KEYS = [
    "🔒", "🤢", "💡", "❌", "🥵", "🥶", "⏳", "😠", "😡", "🔍", "🤑", "💲", "😒", "💸", "😊", "❓",
    "🧾", "😳", "🙂", "🙋", "↩", "🚨", "🎟", "👍", "💳", "🙅", "🛒", "🧺", "🔧", "🔐", "😐", "⭐",
    "👋", "😤", "🤝", "🙏", "📦", "🗑", "♻", "☕", "🍫", "⚡", "🛋", "🖥", "🏷", "💰", "🎉", "🔥",
    "⚠", "📉", "🏦", "🎄", "❄", "🧹", "💬", "🚚", "🎁", "😃", "💵", "🪙", "✅", "🔔", "📋", "🏪",
    "✋", "🏗", "🚜", "🔓", "⤵", "🧽", "🌙", "🛻", "📱", "⛔", "📺", "✨", "⚙", "🧊", "🎯", "👥",
    "🚪", "📜", "💾", "💧", "🌀", "🗄", "🪑", "▶", "🎓", "🕒", "📣", "🚧", "📂", "🔄", "🏃", "🛍",
    "🍎", "⬇", "😴", "🤒", "🪵", "🔨", "🏧", "🥖", "🔋", "☀", "📰", "👔", "🥩", "🚰", "📈", "🏠",
    "🕹", "🍪", "👀", "🚶", "🥣", "😞", "🧻", "📥", "ℹ", "⬆", "🌡", "📠", "🧮", "📬", "📻", "🪧",
    "🤳", "🕵", "💥", "👮", "🥐", "🥬", "🥛", "🐟", "🪴", "🍽", "🥤", "🚽", "🧴", "🖼", "🎵", "🚛",
    "📹", "🅿", "💊", "⛽", "🛵", "🏆", "🎖", "🍞", "🥚", "🧀", "🍳", "🧃", "🍌", "⏰", "📊", "🏬",
]
COLS, ROWS, TILE, PAD = 16, 10, 128, 6

def main():
    here = os.path.dirname(os.path.abspath(__file__))
    out = os.path.normpath(os.path.join(here, "..", "..", "Assets", "Resources", "UI", "emoji.png"))
    font_path = sys.argv[1] if len(sys.argv) > 1 else "/usr/share/fonts/truetype/noto/NotoColorEmoji.ttf"
    font = ImageFont.truetype(font_path, 109)  # the colour bitmaps exist at this size only
    atlas = Image.new("RGBA", (COLS * TILE, ROWS * TILE), (0, 0, 0, 0))
    assert len(KEYS) == COLS * ROWS
    for i, ch in enumerate(KEYS):
        glyph = Image.new("RGBA", (200, 200), (0, 0, 0, 0))
        ImageDraw.Draw(glyph).text((20, 20), ch, font=font, embedded_color=True)
        box = glyph.getbbox()
        if box is None:
            raise SystemExit("no glyph for %r" % ch)
        glyph = glyph.crop(box)
        inner = TILE - 2 * PAD
        k = min(inner / glyph.width, inner / glyph.height)
        glyph = glyph.resize((max(1, round(glyph.width * k)), max(1, round(glyph.height * k))), Image.LANCZOS)
        col, row = i % COLS, i // COLS
        atlas.alpha_composite(glyph, (col * TILE + (TILE - glyph.width) // 2, row * TILE + (TILE - glyph.height) // 2))
    os.makedirs(os.path.dirname(out), exist_ok=True)
    atlas.save(out, optimize=True)
    print("wrote", out)

if __name__ == "__main__":
    main()
