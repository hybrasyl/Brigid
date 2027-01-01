"""Builds Brigid's built-in art (BRIG-123) from its SVG sources.

Each SVG in Brigid.Rendering/Resources/BuiltIn/src is rendered to a PNG of the same name in
Brigid.Rendering/Resources/BuiltIn, which the build embeds. The PNG is the role's size at density 4 (an 18 by 18
logical px icon is 72 by 72), so it stays sharp at large window sizes. Run it after a change to an SVG, and commit the
SVG and the PNG together.

An icon that shows on a button also gets {role}.fill.png (BRIG-251): the inside of its closed shapes, which a theme
colours apart from the lines. The script finds the closed shapes in the rendered lines. For an open shape (the shoulders
of a person) or a solid one, the source has a path with id="fill" and no paint, which only the fill image shows.

    python -m pip install resvg-py pillow numpy
    python Scripts/build-builtin-art.py
"""

import io
import os
import sys

import numpy as np
import resvg_py
from PIL import Image, ImageDraw, ImageFilter

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
BUILT_IN = os.path.join(ROOT, "Brigid.Rendering", "Resources", "BuiltIn")
SOURCES = os.path.join(BUILT_IN, "src")

# the size of each image in art px, by the start of its role name
SIZES = {"cursor.": 64, "icon.status.": 72, "icon.hud.": 64, "icon.window.": 72, "icon.chat.": 64, "icon.inventory.": 64, "icon.panel.": 56, "icon.equipment.": 128, "icon.details.": 56, "icon.hotbar.": 56, "icon.trade.": 64, "icon.reputation.": 56, "icon.event.": 128, "icon.menu.": 80, "icon.tab.": 72}


# the icons that show on a button or a tab
FILLED = ("icon.window.", "icon.chat.", "icon.panel.", "icon.menu.", "icon.tab.", "icon.hotbar.", "icon.status.", "icon.hud.weight", "icon.inventory.currency")
FILL_PATH = '<path id="fill" fill="none" stroke="none"'


def alpha_of(svg, size):
    png = bytes(resvg_py.svg_to_bytes(svg_string=svg, width=size, height=size))

    return Image.open(io.BytesIO(png)).convert("RGBA").getchannel("A")


def fill_of(svg, size):
    """The fill image of an icon, or None when it has no inside."""
    lines = alpha_of(svg, size)

    # a border of one pixel joins all of the outside for the flood
    solid = Image.new("L", (size + 2, size + 2), 0)
    solid.paste(lines.point(lambda a: 255 if a >= 128 else 0), (1, 1))
    ImageDraw.floodfill(solid, (0, 0), 128)
    inside = solid.crop((1, 1, size + 1, size + 1)).point(lambda v: 255 if v == 0 else 0)

    # the soft inner edge of the lines belongs to the inside too, less the line's own cover
    inside = np.asarray(inside.filter(ImageFilter.MaxFilter(5)), dtype=int)
    alpha = np.clip(inside - np.asarray(lines, dtype=int), 0, 255)

    if FILL_PATH in svg:
        root = svg[:svg.index(">", svg.index("<svg")) + 1]
        path = svg[svg.index(FILL_PATH):]
        path = path[:path.index("/>") + 2].replace(FILL_PATH, '<path fill="#FFFFFF" stroke="none"')
        extra = np.asarray(alpha_of(root + path + "</svg>", size), dtype=int)

        # a solid icon has its fill over its own shape; an open one has it between its lines
        if 'fill="#FFFFFF"' not in svg:
            extra = np.minimum(extra, 255 - np.asarray(lines, dtype=int))

        alpha = np.maximum(alpha, extra)

    if not (alpha >= 128).any():
        return None

    image = np.full((size, size, 4), 255, dtype=np.uint8)
    image[..., 3] = alpha

    return Image.fromarray(image)


def size_for(role):
    for prefix, size in SIZES.items():
        if role.startswith(prefix):
            return size

    sys.exit(f"no size for {role}; add its role prefix to SIZES")


def main():
    for name in sorted(os.listdir(SOURCES)):
        if not name.endswith(".svg"):
            continue

        role = name[:-len(".svg")]
        size = size_for(role)
        png = bytes(resvg_py.svg_to_bytes(svg_path=os.path.join(SOURCES, name), width=size, height=size))

        with open(os.path.join(BUILT_IN, role + ".png"), "wb") as out:
            out.write(png)

        print(f"{role}.png ({size} by {size}, {len(png)} bytes)")

        if not role.startswith(FILLED):
            continue

        with open(os.path.join(SOURCES, name), encoding="utf-8") as source:
            fill = fill_of(source.read(), size)

        if fill is not None:
            fill.save(os.path.join(BUILT_IN, role + ".fill.png"))
            print(f"{role}.fill.png")


if __name__ == "__main__":
    main()
