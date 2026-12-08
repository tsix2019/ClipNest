"""Generates the MSIX visual assets in packaging/Assets from src/ClipNest.App/Assets/Logo.png.

Sizes follow "Construct your Windows app's icon" (learn.microsoft.com/windows/apps/design/iconography/app-icon-construction):
100%, 200% and 400% of each manifest image, plus the Square44x44Logo target sizes in plated, unplated (dark theme)
and light-unplated variants so the taskbar and Start show the icon without a backplate.

Logo.png is 256 px. Anything larger is drawn by tools/make-icon.py's vector renderer (the same design) instead of
being upscaled, so the 400% tiles stay sharp.

Usage: python packaging/make-assets.py   (needs Pillow). The PNGs are committed; CI does not run this.
"""
import importlib.util
from pathlib import Path

from PIL import Image

ROOT = Path(__file__).resolve().parent.parent
SOURCE = ROOT / "src" / "ClipNest.App" / "Assets" / "Logo.png"
OUT = Path(__file__).resolve().parent / "Assets"

SCALES = (100, 200, 400)
TARGET_SIZES = (16, 20, 24, 30, 32, 36, 40, 48, 60, 64, 72, 80, 96, 256)

_logo = Image.open(SOURCE).convert("RGBA")
_renderer = None


def icon(size):
    """The app icon at size x size: Logo.png when it is large enough, the vector renderer otherwise."""
    global _renderer
    if size <= _logo.width:
        return _logo.resize((size, size), Image.LANCZOS)
    if _renderer is None:
        spec = importlib.util.spec_from_file_location("make_icon", ROOT / "tools" / "make-icon.py")
        _renderer = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(_renderer)
    return _renderer.render(size)


def tile(width, height, fraction):
    """Transparent tile with the icon centered, its side = fraction of the shorter edge."""
    canvas = Image.new("RGBA", (width, height), (0, 0, 0, 0))
    side = max(1, round(min(width, height) * fraction))
    canvas.alpha_composite(icon(side), ((width - side) // 2, (height - side) // 2))
    return canvas


def save(image, name):
    image.save(OUT / name, optimize=True)


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    for old in OUT.glob("*.png"):
        old.unlink()
    for scale in SCALES:
        f = scale / 100
        # App list / taskbar icon: the squircle fills the square (no padding needed, it has its own margin).
        save(icon(round(44 * f)), f"Square44x44Logo.scale-{scale}.png")
        save(icon(round(50 * f)), f"StoreLogo.scale-{scale}.png")
        save(tile(round(71 * f), round(71 * f), 0.75), f"SmallTile.scale-{scale}.png")
        save(tile(round(150 * f), round(150 * f), 0.66), f"Square150x150Logo.scale-{scale}.png")
        save(tile(round(310 * f), round(150 * f), 0.66), f"Wide310x150Logo.scale-{scale}.png")
        save(tile(round(310 * f), round(310 * f), 0.5), f"LargeTile.scale-{scale}.png")
    for size in TARGET_SIZES:
        image = icon(size)
        save(image, f"Square44x44Logo.targetsize-{size}.png")
        save(image, f"Square44x44Logo.targetsize-{size}_altform-unplated.png")
        save(image, f"Square44x44Logo.targetsize-{size}_altform-lightunplated.png")
    print("wrote", len(list(OUT.glob("*.png"))), "images to", OUT)


if __name__ == "__main__":
    main()
