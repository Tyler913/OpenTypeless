#!/usr/bin/env python3
"""Require every UI smoke-test image to exist, decode, and contain visible content.

This is a rendering smoke test, not a pixel baseline or an interaction test.
Keep the inventory aligned with SettingsPage, OnboardingStep and UISnapshots on both platforms.

A macOS `--live` run is also checked for active windows: in each Settings picture the close button must be red, as it is
in the key window of the active app (grey means the window was captured in the background).
"""
import argparse
from pathlib import Path

from PIL import Image

PAGES = ("home", "general", "shortcut", "providers", "models", "style", "apps", "history")
HUD_STATES = ("recording", "working", "copied", "learned", "spending", "error", "preview", "top")

# The close button's centre in a live Settings picture, in pixels at 1x (the window is 960 points wide; a 2x capture is
# scaled), and the 5 × 5 pixels round it, averaged. Red (#FF5F57) in the key window, grey in the background.
CLOSE_BUTTON = (19, 19)
SETTINGS_WIDTH = 960
CLOSE_BUTTON_RADIUS = 2
# What a failed key-window check says: run_snapshots.py fails the run on it, while other live failures are best effort.
NOT_KEY = "not key"


def inventory(language, live=False):
    """Every image a scenario writes, in the order a reviewer reads them (the contact sheets use it).

    `live`: the macOS `--live` run, which also opens the real menu-bar panel from a status item (`popover-live.png`)."""
    return ([f"settings-{language}-{page}.png" for page in PAGES]
            + [f"onboarding-{language}-{step}.png" for step in range(1, 5)]
            + [f"popover-{language}.png", f"scratchpad-{language}.png"]
            + [f"hud-{state}.png" for state in HUD_STATES]
            + (["popover-live.png"] if live else []))


def expected_files(language, live=False):
    return set(inventory(language, live))


def is_red(rgb):
    red, green, blue = rgb[:3]
    return red > 200 and green < 110 and blue < 110


def close_button(image):
    """The average colour round the close button of a live Settings picture (RGB), or None if it's too small to have one."""
    scale = max(1, round(image.width / SETTINGS_WIDTH))
    x, y = (scale * c for c in CLOSE_BUTTON)
    r = scale * CLOSE_BUTTON_RADIUS
    if x + r >= image.width or y + r >= image.height:
        return None
    pixels = [image.getpixel((i, j)) for i in range(x - r, x + r + 1) for j in range(y - r, y + r + 1)]
    return tuple(round(sum(p[c] for p in pixels) / len(pixels)) for c in range(3))


def not_key(name, image):
    """Why a live Settings picture isn't of a key window, or None when its close button is red."""
    colour = close_button(image.convert("RGB"))
    if colour is None:
        return f"{name}: {NOT_KEY}: {image.size[0]}×{image.size[1]} is too small to show the close button"
    if is_red(colour):
        return None
    return (f"{name}: {NOT_KEY}: the close button near {CLOSE_BUTTON} is #{colour[0]:02X}{colour[1]:02X}{colour[2]:02X}, "
            "not red, so the window was captured in the background")


def check(directory, language, live=False):
    errors = []
    expected = expected_files(language, live)
    actual = {p.name for p in directory.glob("*.png")}
    for name in sorted(expected - actual):
        errors.append(f"missing {name}")
    for name in sorted(actual - expected):
        errors.append(f"unexpected {name}; update the snapshot inventory if intentional")
    if (directory / "error.txt").exists():
        errors.append("the app reported error.txt (see the diagnostics artifact)")
    for name in sorted(expected & actual):
        try:
            path = directory / name
            with Image.open(path) as image:
                if image.format != "PNG":
                    raise ValueError("not a PNG")
                image.verify()
            with Image.open(path) as image:
                image.load()  # verify alone does not decode all pixel data
                if min(image.size) < 16:
                    raise ValueError(f"implausible dimensions: {image.size}")
                rgba = image.convert("RGBA")
                visible = Image.alpha_composite(Image.new("RGBA", rgba.size, "white"), rgba).convert("RGB")
                if all(low == high for low, high in visible.getextrema()):
                    raise ValueError("blank or fully transparent image")
                if live and name.startswith("settings-") and (problem := not_key(name, visible)):
                    errors.append(problem)
        except (OSError, ValueError, SyntaxError) as error:
            errors.append(f"{name}: {error}")
    return errors


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    parser.add_argument("--lang", required=True)
    parser.add_argument("--live", action="store_true", help="a macOS --live run: also popover-live.png")
    args = parser.parse_args()
    errors = check(args.directory, args.lang, args.live)
    if errors:
        parser.exit(1, "UI smoke test failed:\n" + "\n".join(errors) + "\n")
    print(f"Validated all {len(expected_files(args.lang, args.live))} UI images in {args.directory}")


if __name__ == "__main__":
    main()
