#!/usr/bin/env python3
"""Cut the README pictures from CI's UI snapshots.

    python3 scripts/readme_images.py <snapshots-macos-arm64> <snapshots-windows-x64> docs/images

The two folders are the unzipped `snapshots-*` artifacts of one macOS and one Windows CI run (see docs/DEVELOPMENT.md,
"Continuous integration"). Each picture below is picked from a fixed scenario, cropped, scaled to at most its width and
saved as an optimised PNG with no metadata, so the same input gives the same bytes. Any missing input stops the run
before anything is written. Needs Pillow.
"""

import sys
from pathlib import Path

from PIL import Image

# (output, platform, picture in the artifact, widest it may be in px, crop box as fractions of the source or None).
# CI renders at a scale of 1, so today nothing is wider than its limit; a 2x capture would be scaled down to it.
PICTURES = [
    # The Settings pages at the size the window opens at, where they have two columns: the real macOS window
    # (`opening-*`, 1180 × 760) and the Windows window widened (`wide-*`, as wide as the runner's screen lets it).
    ("home.png", "macos", "en-dark-live/opening-en-home.png", 1600, None),
    ("home-windows.png", "windows", "en-dark/wide-en-home.png", 1600, None),
    ("history.png", "macos", "en-dark-live/opening-en-history.png", 1600, None),
    ("history-windows.png", "windows", "en-dark/wide-en-history.png", 1600, None),
    ("models.png", "macos", "en-dark-live/opening-en-models.png", 1600, None),
    ("vocabulary.png", "macos", "en-dark-live/opening-en-style.png", 1600, None),
    ("menu-bar.png", "macos", "en-dark-live/popover-live.png", 720, None),
    ("tray-windows.png", "windows", "en-dark/popover-en.png", 720, None),
    ("recording.png", "macos", "en-dark-live/hud-preview.png", 840, None),
    ("onboarding.png", "macos", "en-light-live/onboarding-en-2.png", 1600, None),
]


def trim_transparent(image: Image.Image) -> Image.Image:
    """Drops fully transparent margins (a live capture's empty shadow area)."""
    if image.mode != "RGBA":
        return image
    box = image.getchannel("A").point(lambda a: 255 if a > 8 else 0).getbbox()
    return image.crop(box) if box else image


def render(source: Path, width: int, crop) -> Image.Image:
    with Image.open(source) as opened:
        image = opened.convert("RGBA")
    if crop:
        w, h = image.size
        left, top, right, bottom = crop
        image = image.crop((round(left * w), round(top * h), round(right * w), round(bottom * h)))
    image = trim_transparent(image)
    if image.width > width:
        height = round(image.height * width / image.width)
        image = image.resize((width, height), Image.Resampling.LANCZOS)
    # Opaque pictures are stored without an alpha channel: smaller, and the same on any page background.
    if image.getchannel("A").getextrema()[0] == 255:
        image = image.convert("RGB")
    return image


def main(argv: list[str]) -> int:
    if len(argv) != 4:
        print(__doc__.strip().splitlines()[2].strip(), file=sys.stderr)
        return 2
    roots = {"macos": Path(argv[1]), "windows": Path(argv[2])}
    out = Path(argv[3])
    sources = [(name, roots[platform] / rel, width, crop) for name, platform, rel, width, crop in PICTURES]
    missing = [str(path) for _, path, _, _ in sources if not path.is_file()]
    if missing:
        print("Missing input, nothing written:\n  " + "\n  ".join(missing), file=sys.stderr)
        return 1
    out.mkdir(parents=True, exist_ok=True)
    total = 0
    for name, path, width, crop in sources:
        target = out / name
        render(path, width, crop).save(target, format="PNG", optimize=True)
        size = target.stat().st_size
        total += size
        print(f"{name:22} {size / 1024:7.0f} KB  <- {path}")
    print(f"{'total':22} {total / 1024:7.0f} KB")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
