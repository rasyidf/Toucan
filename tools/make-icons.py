# /// script
# requires-python = ">=3.11"
# dependencies = ["pillow==12.3.0", "resvg-py==0.5.0"]
# ///
"""Export the checked-in Toucan app and web icons, or render a small-size proof."""

import argparse
import subprocess
import sys
from io import BytesIO
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont
from resvg_py import svg_to_bytes

ROOT = Path(__file__).resolve().parents[1]
APP = ROOT / "Toucan.Avalonia/Assets"
WEB = ROOT / "docs/assets"
VARIANTS = ("universal", "light", "dark", "transparent-light", "transparent-dark", "mono")


def render(variant, size, color=None):
    svg = (ROOT / "assets" / f"toucan-{variant}.svg").read_text(encoding="utf-8")
    if color is not None:
        svg = svg.replace("<svg ", f'<svg color="{color}" ', 1)
    png = svg_to_bytes(svg_string=svg, width=size * 4, height=size * 4, skip_system_fonts=True)
    with Image.open(BytesIO(png)) as image:
        return image.convert("RGBA").resize((size, size), Image.Resampling.LANCZOS)


def save_ico(path, sizes):
    frames = [render("universal", size) for size in sizes]
    frames[-1].save(path, sizes=[frame.size for frame in frames], append_images=frames[:-1])


def export_dark():
    render("dark", 256).save(APP / "logo-dark.png", optimize=True)
    subprocess.run([sys.executable, str(ROOT / "tools/make-macos-icon.py"),
                    str(ROOT / "assets/toucan-dark.svg"), str(APP / "AppIcon.macOS.dark.png")], check=True)


def export():
    export_dark()
    logo = render("universal", 256)
    logo.save(APP / "logo.png", optimize=True)
    logo.save(WEB / "logo.png", optimize=True)
    render("transparent-dark", 256).save(APP / "start-logo.png", optimize=True)

    save_ico(APP / "WindowIcon.ico", (16, 24, 32, 48, 64, 128, 256))
    save_ico(WEB / "favicon.ico", (16, 32, 48, 64, 128, 256))
    for size in (192, 512):
        render("universal", size).save(WEB / "icons" / f"icon-{size}.png", optimize=True)

        # The launcher may crop to a circle with a radius of 40% of the canvas.
        bird_size = round(size * 0.78)
        bird = render("transparent-light", bird_size)
        offset = (size - bird_size) // 2
        maskable = Image.new("RGBA", (size, size), "white")
        maskable.alpha_composite(bird, (offset, offset))
        maskable.convert("RGB").save(WEB / "icons" / f"icon-{size}-maskable.png", optimize=True)

    touch = Image.new("RGBA", (180, 180), "white")
    touch.alpha_composite(render("light", 180))
    touch.convert("RGB").save(WEB / "icons/apple-touch-icon.png", optimize=True)

    subprocess.run([sys.executable, str(ROOT / "tools/make-macos-icon.py")], check=True)


def preview(path):
    sizes = (16, 18, 20, 24, 32)
    surfaces = (("Light surface", "#F6F7F9", "#171B22"), ("Dark surface", "#171B22", "#F4F6F8"))
    sheet = Image.new("RGB", (1040, 790), "white")
    draw = ImageDraw.Draw(sheet)
    title = ImageFont.load_default(size=25)
    label = ImageFont.load_default(size=15)
    small = ImageFont.load_default(size=13)
    draw.text((26, 18), "Toucan icon proofs", font=title, fill="#171B22")
    draw.text((27, 51), "Actual size above, enlarged 2x below", font=label, fill="#495466")

    for side, (surface, background, foreground) in enumerate(surfaces):
        start = 162 + side * 430
        draw.rounded_rectangle((start, 79, start + 420, 773), radius=13, fill=background)
        draw.text((start + 210, 103), surface, anchor="mm", font=label, fill=foreground)
        for column, size in enumerate(sizes):
            center = start + 44 + 83 * column
            draw.text((center, 130), f"{size} px", anchor="mm", font=small, fill=foreground)
            for row, variant in enumerate(VARIANTS):
                top = 149 + 102 * row
                if side == 0 and column == 0:
                    draw.text((26, top + 48), variant, anchor="lm", font=label, fill="#171B22")
                icon = render(variant, size, foreground if variant == "mono" else None)
                zoom = icon.resize((size * 2, size * 2), Image.Resampling.NEAREST)
                sheet.paste(icon, (center - size // 2, top + 16 - size // 2), icon)
                sheet.paste(zoom, (center - size, top + 65 - size), zoom)

    sheet.save(path, optimize=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--preview", type=Path, metavar="PNG", help="Write a proof sheet instead of exporting icons.")
    options = parser.parse_args()
    if options.preview is None:
        export()
    else:
        preview(options.preview)


if __name__ == "__main__":
    main()
