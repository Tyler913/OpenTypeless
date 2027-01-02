#!/usr/bin/env python3
"""Draw the README's pictures: real captures of both apps, set like a product page.

    python3 scripts/readme_images.py <macos> <windows> <out> [language ...]

Nobody has to run this. On every push to main, CI's `readme` job gives it the newest captures (`main/macos` and
`main/windows` of the `ci-screenshots` branch) and puts what it draws on the `readme-pictures` branch, which every README
shows, so the README has the app as it looks now.

Each scene is a page of HTML: a headline (readme/strings.json, in the README's nine languages), captures, and the look
(readme/page.css). Chrome draws it at twice its size into `<out>/<language>/<scene>.webp`. To change what the README
shows, change a scene here. A missing capture stops the run before anything is drawn (exit code 3), and CI keeps the
pictures it had. Needs Pillow, Chrome or Chromium ($CHROME, if it isn't on the path), and the fonts Inter and Noto Sans CJK.
"""

import html
import json
import math
import os
import random
import shutil
import subprocess
import sys
import tempfile
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

from PIL import Image

HERE = Path(__file__).resolve().parent / "readme"
SCALE = 2
WIDE_HERO, WIDE, HALF = (880, 600), (880, 560), (640, 560)

# The Mac's live captures are the real window, with its buttons and its glass; the off-screen ones are its inside.
CAPTURES = {
    "capsule": "macos/en-dark-live/hud-preview.png",
    "answer": "macos/en-dark-live/hud-answer.png",
    "mac-home": "macos/en-dark-live/opening-en-home.png",
    "mac-history": "macos/en-light-used-live/opening-en-history.png",
    "mac-panel": "macos/en-light-used-live/popover-live.png",
    "windows-home": "windows/en-light-used/wide-en-home.png",
    "windows-providers": "windows/en-dark/default-en-settings-ai.png",
}
# The wall of pages, column by column: the Mac's dark, Windows' light. At the size the window opens at, which just has room
# for the two columns: any wider, and a page this small is mostly empty.
WALL = [
    ["macos/en-dark/default-en-modes.png", "windows/en-light-used/default-en-apps.png", "macos/en-dark/default-en-history.png"],
    ["windows/en-light-used/default-en-home.png", "macos/en-dark/default-en-home.png", "windows/en-light-used/default-en-words.png"],
    ["macos/en-dark/default-en-words.png", "windows/en-light-used/default-en-history.png", "macos/en-dark/default-en-settings-ai.png"],
]


def waveform(width=640, height=190):
    """A long dictation: stretches of voice with a pause after each, which is where the app cuts it."""
    bars, x, pick = [], -4, random.Random(7)
    while x < width:
        stretch = pick.choice([13, 17, 22])
        for bar in range(stretch):
            tall = 18 + (40 + 110 * pick.random()) * math.sin(math.pi * (bar + 0.6) / stretch) ** 0.6
            bars.append(f'<rect x="{x}" y="{(height - tall) / 2:.1f}" width="6" height="{tall:.1f}" rx="3"/>')
            x += 10
        x += 24
    return f'<svg width="{width}" height="{height}">{"".join(bars)}</svg>'


def scenes(shot):
    """Scene → (its look, its size, what stands in it beside the headline). `shot(name or path, class)` is a capture."""
    wall = "".join('<div class="column">' + "".join(shot(path) for path in column) + "</div>" for column in WALL)
    return {
        "hero": ("night wide", WIDE_HERO, '<div class="glow amber"></div><div class="glow crimson"></div>'
                 + shot("windows-home", "win") + shot("mac-home", "mac") + shot("capsule", "capsule")),
        "long": ("sun half", HALF, waveform() + shot("capsule", "capsule")),
        "clean": ("paper half", HALF, f'<div class="crop">{shot("mac-history")}</div>'),
        "voice": ("rose half", HALF, shot("mac-panel", "mac") + shot("answer", "answer")),
        "keys": ("night half", HALF, f'<div class="glow"></div><div class="crop">{shot("windows-providers")}</div>'),
        "both": ("night wide", WIDE, f'<div class="glow"></div><div class="shade"></div><div class="wall">{wall}</div>'),
    }


def chrome():
    for name in (os.environ.get("CHROME"), "google-chrome", "chromium", "/opt/pw-browsers/chromium"):
        if name and (found := shutil.which(name)):
            return found
    raise SystemExit("No Chrome or Chromium: set CHROME to one.")


def draw(browser, page, size, target):
    """Draws `page` (HTML) into `target`, and stops the run if what comes back isn't a picture of that size."""
    with tempfile.TemporaryDirectory() as folder:
        source, picture = Path(folder) / "page.html", Path(folder) / "page.png"
        source.write_text(page, encoding="utf-8")
        result = subprocess.run(
            [browser, "--headless", "--no-sandbox", "--disable-gpu", "--hide-scrollbars", f"--user-data-dir={folder}/profile",
             "--default-background-color=00000000", f"--window-size={size[0]},{size[1]}",
             f"--force-device-scale-factor={SCALE}", f"--screenshot={picture}", source.as_uri()],
            capture_output=True, text=True, timeout=120)
        if not picture.is_file():
            raise SystemExit(f"Chrome drew nothing for {target}:\n{result.stderr[-2000:]}")
        with Image.open(picture) as image:
            image = image.convert("RGBA")
        if image.size != (size[0] * SCALE, size[1] * SCALE):
            raise SystemExit(f"{target}: {image.size}, not {SCALE} x {size}")
        target.parent.mkdir(parents=True, exist_ok=True)
        image.save(target, format="WEBP", quality=88, method=6)
    return target


def main(argv: list[str]) -> int:
    if len(argv) < 4:
        print(__doc__.strip().splitlines()[2].strip(), file=sys.stderr)
        return 2
    roots = {"macos": Path(argv[1]).resolve(), "windows": Path(argv[2]).resolve()}
    out = Path(argv[3])
    strings = json.loads((HERE / "strings.json").read_text(encoding="utf-8"))
    languages = argv[4:] or list(strings)

    def path(source):
        platform, rest = CAPTURES.get(source, source).split("/", 1)
        return roots[platform] / rest

    missing = [str(path(source)) for source in [*CAPTURES, *(page for column in WALL for page in column)]
               if not path(source).is_file()]
    if missing:
        print("Missing captures, nothing drawn:\n  " + "\n  ".join(missing), file=sys.stderr)
        return 3
    style = (HERE / "page.css").read_text(encoding="utf-8")
    browser = chrome()
    jobs = []
    for language in languages:
        for name, (look, size, inside) in scenes(lambda s, c="": f'<img class="{c}" src="{path(s).as_uri()}">').items():
            page = (f'<!doctype html><html lang="{language}"><meta charset="utf-8"><style>{style}</style>'
                    f'<body><div class="scene {look}" id="{name}"><h1>{html.escape(strings[language][name])}</h1>{inside}</div>')
            jobs.append((page, size, out / language / f"{name}.webp"))
    with ThreadPoolExecutor(4) as pool:
        made = list(pool.map(lambda job: draw(browser, *job), jobs))
    print(f"{len(made)} pictures, {sum(target.stat().st_size for target in made) / 1024:.0f} KB, in {out}")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
