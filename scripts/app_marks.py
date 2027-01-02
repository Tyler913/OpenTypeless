#!/usr/bin/env python3
"""Takes the mark's small drawings out of the Windows icon, for the apps to show inside their windows.

    python3 scripts/app_marks.py        (from anywhere; standard library only)

The icon is drawn by hand (docs/brand/README.md): each size up to 64 px has its own drawing in AppIcon.ico, its strokes on
whole pixels. The same drawings serve inside the apps (`AppMark`), so the mark in a window's title is as sharp as the
one in the taskbar. Run it after AppIcon.ico changes.

Writes:
    windows/src/OpenTypeless/Assets/Mark/16.png … 64.png
    macos/Resources/Mark/32.png, 64.png                     32 pt, on a plain screen and on a Retina one
"""

import os
import struct

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
ICON = os.path.join(ROOT, "windows/src/OpenTypeless/Assets/AppIcon.ico")
TARGETS = {"windows/src/OpenTypeless/Assets/Mark": (16, 20, 24, 32, 40, 48, 64), "macos/Resources/Mark": (32, 64)}


def drawings(path):
    """The icon's PNG entries by their side in pixels."""
    with open(path, "rb") as f:
        data = f.read()
    found = {}
    for i in range(struct.unpack_from("<H", data, 4)[0]):
        side, _, _, _, _, _, length, offset = struct.unpack_from("<BBBBHHII", data, 6 + 16 * i)
        found[side or 256] = data[offset:offset + length]
    return found


def main():
    found = drawings(ICON)
    for folder, sides in TARGETS.items():
        os.makedirs(os.path.join(ROOT, folder), exist_ok=True)
        for side in sides:
            with open(os.path.join(ROOT, folder, f"{side}.png"), "wb") as f:
                f.write(found[side])
        print("✓", folder, *sides)


if __name__ == "__main__":
    main()
