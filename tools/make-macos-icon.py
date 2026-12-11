# /// script
# requires-python = ">=3.11"
# dependencies = ["pillow>=10"]
# ///
"""Make the macOS app icon by insetting the full-bleed logo to Apple's icon grid.

macOS app icons draw their artwork at 824 of a 1024 canvas, with transparent padding
around it. A full-bleed logo draws about a quarter larger than the other apps in the
Dock, so the macOS bundle and the development Dock icon use this padded copy instead.

Usage: uv run tools/make-macos-icon.py [source] [output]
Defaults: docs/assets/icons/icon-512.png -> Toucan.Avalonia/Assets/AppIcon.macOS.png
"""

import sys
from pathlib import Path

from PIL import Image

ROOT = Path(__file__).resolve().parents[1]
SOURCE = ROOT / "docs/assets/icons/icon-512.png"
OUTPUT = ROOT / "Toucan.Avalonia/Assets/AppIcon.macOS.png"
CANVAS = 512


def inset(source: Path, output: Path, canvas: int = CANVAS) -> None:
    """Write `source` scaled to Apple's 824/1024 grid and centred on a transparent `canvas` square."""
    content = round(canvas * 824 / 1024)
    logo = Image.open(source).convert("RGBA").resize((content, content), Image.LANCZOS)
    icon = Image.new("RGBA", (canvas, canvas), (0, 0, 0, 0))
    offset = (canvas - content) // 2
    icon.paste(logo, (offset, offset), logo)
    icon.save(output, optimize=True)
    print(
        f"{output.relative_to(ROOT)}: {canvas}px canvas, artwork {content}px at {offset}px"
    )


if __name__ == "__main__":
    args = [Path(arg).resolve() for arg in sys.argv[1:3]]
    inset(args[0] if args else SOURCE, args[1] if len(args) > 1 else OUTPUT)
