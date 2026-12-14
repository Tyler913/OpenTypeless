#!/usr/bin/env python3
"""Measures a sidebar flicker burst (WO-36) written by the macOS app's `--snapshot-ui <dir> --flicker`.

The app writes `<dir>/flicker/`: the sidebar's frames (`open<N>-<index>.png`), `frames.csv` (open, index, t_ms, file,
width, height; t_ms from the click on the panel's Settings), `states.csv` (open, t_ms and the window's state each time it
changed) and `burst.log`. This measures every frame's mean luminance and spread, and how much it differs from the frame
before (the mean of the per-pixel luminance difference), and calls a frame a swing when that difference, or the change
of the mean, is large. A window coming on screen and turning from inactive to active is one or two swings; more, and a
swing back the other way soon after, is the flicker. It writes `analysis.csv` beside the frames and a strip of the
frames with the swings outlined in red, and returns lines for the CI summary. It reports; it never fails anything.
"""
import csv
from pathlib import Path

from PIL import Image, ImageChops, ImageDraw, ImageFont, ImageStat

# A frame is a swing when its mean per-pixel luminance difference from the frame before is at least this (0–255), or
# its mean luminance moved by at least SWING_MEAN. A selection moving from one row to another changes about 3 % of the
# sidebar's pixels by about 30 levels: a difference near 1; the whole sidebar turning from one material to another, or
# its text and symbols changing colour, is several times that.
SWING_DIFFERENCE = 4.0
SWING_MEAN = 3.0
# A swing back the other way within this many frames of a swing is a reversal: a blink, not a change that stays.
REVERSAL_FRAMES = 6
# Frames are compared at this width (the difference of a frame's tiny shifts and the capture's scaling noise averages out).
COMPARE_WIDTH = 64
# How many swings a single open may have and still be steady: the window appearing, and its activation.
STEADY_SWINGS = 2

STRIP_HEIGHT = 200
STRIP_COLUMNS = 30
STRIP_GAP = 4
STRIP_LABEL = 11
STRIP_BACKGROUND = (128, 128, 128)
SWING_OUTLINE = (230, 40, 40)


def _font(size):
    try:
        return ImageFont.load_default(size=size)
    except TypeError:  # Pillow before 10.1, or without FreeType
        return ImageFont.load_default()


def _rows(path):
    if not path.is_file():
        return []
    with path.open(newline="", encoding="utf-8") as file:
        return list(csv.DictReader(file))


def _luma(path):
    """The frame as luminance on black (the window's corners are transparent), or None when it can't be read."""
    try:
        with Image.open(path) as image:
            image.load()
            rgba = image.convert("RGBA")
    except (OSError, ValueError, SyntaxError):
        return None
    black = Image.new("RGBA", rgba.size, (0, 0, 0, 255))
    return Image.alpha_composite(black, rgba).convert("L")


def _small(luma):
    height = max(1, round(luma.height * COMPARE_WIDTH / max(1, luma.width)))
    return luma.resize((COMPARE_WIDTH, height), Image.BILINEAR)


def analyze(folder):
    """{open: {"frames": [...], "states": [...], "swings": [...], "reversals": n}} for the burst in `folder` (the
    scenario's `flicker` folder). Each frame: index, t_ms, file, mean, spread, difference, delta, swing, and the state
    at that moment (the last state row at or before it)."""
    folder = Path(folder)
    frames = _rows(folder / "frames.csv")
    states = _rows(folder / "states.csv")
    opens = {}
    for row in frames:
        opens.setdefault(int(row["open"]), {"frames": [], "states": []})["frames"].append(row)
    for row in states:
        opens.setdefault(int(row["open"]), {"frames": [], "states": []})["states"].append(row)
    result = {}
    for open_, data in sorted(opens.items()):
        rows = sorted(data["frames"], key=lambda r: int(r["t_ms"]))
        state_rows = sorted(data["states"], key=lambda r: int(r["t_ms"]))
        measured = []
        previous = None
        for row in rows:
            luma = _luma(folder / row["file"])
            if luma is None:
                continue
            stat = ImageStat.Stat(luma)
            mean, spread = stat.mean[0], stat.stddev[0]
            small = _small(luma)
            difference = delta = None
            if previous is not None and previous[1].size == small.size:
                difference = ImageStat.Stat(ImageChops.difference(previous[1], small)).mean[0]
                delta = mean - previous[0]
            t = int(row["t_ms"])
            state = None
            for candidate in state_rows:
                if int(candidate["t_ms"]) <= t:
                    state = candidate
            measured.append({
                "index": int(row["index"]), "t_ms": t, "file": row["file"], "mean": mean, "spread": spread,
                "difference": difference, "delta": delta,
                "swing": difference is not None and (difference >= SWING_DIFFERENCE or abs(delta) >= SWING_MEAN),
                "state": state,
            })
            previous = (mean, small)
        swings = [frame for frame in measured if frame["swing"]]
        reversals = 0
        for i, swing in enumerate(swings):
            for later in swings[i + 1:]:
                if later["index"] - swing["index"] > REVERSAL_FRAMES:
                    break
                if swing["delta"] and later["delta"] and (swing["delta"] > 0) != (later["delta"] > 0):
                    reversals += 1
                    break
        result[open_] = {"frames": measured, "states": state_rows, "swings": swings, "reversals": reversals}
    return result


STATE_FIELDS = ("active", "visible", "key", "first_responder", "highlight", "table_style", "resets", "panel")


def write_analysis(analysis, path):
    """One row per frame: its measures and the state it was captured in."""
    with Path(path).open("w", newline="", encoding="utf-8") as file:
        writer = csv.writer(file)
        writer.writerow(["open", "index", "t_ms", "file", "mean", "spread", "difference", "delta", "swing",
                         *STATE_FIELDS])
        for open_, data in sorted(analysis.items()):
            for frame in data["frames"]:
                state = frame["state"] or {}
                writer.writerow([open_, frame["index"], frame["t_ms"], frame["file"], f"{frame['mean']:.2f}",
                                 f"{frame['spread']:.2f}",
                                 "" if frame["difference"] is None else f"{frame['difference']:.2f}",
                                 "" if frame["delta"] is None else f"{frame['delta']:.2f}",
                                 int(frame["swing"]), *(state.get(field, "") for field in STATE_FIELDS)])


def write_strip(folder, analysis, path):
    """The frames of each open in rows of STRIP_COLUMNS, STRIP_HEIGHT pixels tall, each with its time under it; a
    swing outlined in red. None when there's no frame."""
    folder = Path(folder)
    font = _font(STRIP_LABEL)
    label = STRIP_LABEL + 6
    blocks = []
    for open_, data in sorted(analysis.items()):
        tiles = []
        for frame in data["frames"]:
            try:
                with Image.open(folder / frame["file"]) as image:
                    image.load()
                    tile = image.convert("RGBA")
            except (OSError, ValueError, SyntaxError):
                continue
            width = max(1, round(tile.width * STRIP_HEIGHT / max(1, tile.height)))
            tiles.append((frame, tile.resize((width, STRIP_HEIGHT), Image.LANCZOS)))
        if tiles:
            blocks.append((open_, data, tiles))
    if not blocks:
        return None
    column = max(tile.width for _, _, tiles in blocks for _, tile in tiles) + STRIP_GAP
    heading = STRIP_LABEL + 10
    row_height = STRIP_HEIGHT + label + STRIP_GAP
    rows = sum((len(tiles) + STRIP_COLUMNS - 1) // STRIP_COLUMNS for _, _, tiles in blocks)
    width = STRIP_GAP + min(STRIP_COLUMNS, max(len(tiles) for _, _, tiles in blocks)) * column
    height = STRIP_GAP + len(blocks) * heading + rows * row_height
    sheet = Image.new("RGB", (width, height), STRIP_BACKGROUND)
    draw = ImageDraw.Draw(sheet)
    top = STRIP_GAP
    for open_, data, tiles in blocks:
        draw.text((STRIP_GAP, top), f"open {open_}: {len(data['swings'])} swings, {data['reversals']} reversals",
                  fill=(255, 255, 255), font=font)
        top += heading
        for start in range(0, len(tiles), STRIP_COLUMNS):
            for i, (frame, tile) in enumerate(tiles[start:start + STRIP_COLUMNS]):
                left = STRIP_GAP + i * column
                sheet.paste(tile, (left, top), tile)
                if frame["swing"]:
                    draw.rectangle((left - 2, top - 2, left + tile.width + 1, top + STRIP_HEIGHT + 1),
                                   outline=SWING_OUTLINE, width=2)
                draw.text((left, top + STRIP_HEIGHT + 3), f"{frame['t_ms']}", fill=(255, 255, 255), font=font)
            top += row_height
    sheet.save(path)
    return path


def transitions(states, limit=14):
    """The state changes of one open as short phrases: "+12 ms key 0→1", in order."""
    phrases = []
    before = None
    for row in states:
        if before is not None:
            changed = [f"{field} {before.get(field, '')}→{row.get(field, '')}" for field in STATE_FIELDS
                       if before.get(field) != row.get(field)]
            if changed:
                phrases.append(f"{int(row['t_ms']):+d} ms " + ", ".join(changed))
        else:
            phrases.append(f"{int(row['t_ms']):+d} ms start: " + ", ".join(f"{f}={row.get(f, '')}" for f in STATE_FIELDS))
        before = row
    if len(phrases) > limit:
        phrases = phrases[:limit] + [f"… {len(phrases) - limit} more in states.csv"]
    return phrases


def summarize(scenario, analysis, notes=()):
    """Markdown lines for one burst."""
    lines = [f"**{scenario}**"]
    lines += [f"- {note}" for note in notes]
    if not analysis:
        lines.append("- no frames or states were written")
        return lines
    for open_, data in sorted(analysis.items()):
        frames = data["frames"]
        if frames:
            span = (frames[-1]["t_ms"] - frames[0]["t_ms"]) / 1000
            rate = (len(frames) - 1) / span if span > 0 else 0
            swings = ", ".join(f"{s['t_ms']} ms (Δmean {s['delta']:+.1f}, diff {s['difference']:.1f})"
                               for s in data["swings"][:10]) or "none"
            verdict = ("steady" if len(data["swings"]) <= STEADY_SWINGS and not data["reversals"]
                       else "flicker suspected")
            lines.append(f"- open {open_}: {len(frames)} frames at about {rate:.0f} fps, mean luminance "
                         f"{min(f['mean'] for f in frames):.0f}–{max(f['mean'] for f in frames):.0f}; "
                         f"{len(data['swings'])} swings, {data['reversals']} reversals: **{verdict}**")
            lines.append(f"  - swings: {swings}")
        else:
            lines.append(f"- open {open_}: no frames")
        changes = transitions(data["states"])
        if changes:
            lines.append("  - states: " + "; ".join(changes))
    return lines


def report(scenario, folder, strip_path):
    """Analyses the burst in `folder`, writes analysis.csv there and the strip at `strip_path`; returns the summary's
    lines. Any failure becomes a line, never an exception."""
    folder = Path(folder)
    notes = []
    log = folder / "burst.log"
    if log.is_file():
        notes += [line for line in log.read_text(encoding="utf-8", errors="replace").splitlines()
                  if line.startswith(("mode:", "CGWindowList", "stopped:"))]
    if not folder.is_dir():
        return summarize(scenario, {}, notes)
    try:
        analysis = analyze(folder)
        write_analysis(analysis, folder / "analysis.csv")
        if write_strip(folder, analysis, strip_path):
            notes.append(f"strip: `{Path(strip_path).name}`")
    except (OSError, ValueError, KeyError) as error:
        return [f"**{scenario}**", *[f"- {note}" for note in notes], f"- not measured: {error}"]
    return summarize(scenario, analysis, notes)
