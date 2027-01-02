import base64
import contextlib
import copy
from datetime import datetime
import importlib.util
import io
import json
import os
from pathlib import Path
import re
import shutil
import sys
import subprocess
import tempfile
import time
import unittest
import urllib.error
import urllib.request
from unittest.mock import patch
import wave

from PIL import Image

import check_gate
from check_gate import arm64_got_no_runner, failures, only_macos_failed
from check_snapshots import (BOTTOM_DIFFERENCE, BOTTOM_LANGUAGES, BOTTOM_PAGES, CLOSE_BUTTON, CROWDED_PAGES,
                             LINKS_LANGUAGES, NOT_KEY, bottom_errors, check, expected_files, find_pictures, inventory, is_red, landed_errors,
                             LAYOUT_FILE, layout_errors, links_errors, PAGES, PAIRED_PAGES, SIDEBAR_FILE, sidebar_errors,
                             SINGLE_PAGES, TWO_COLUMN_PAGES, warning_errors)
import check_version
from coverage_summary import dotnet_rows, swift_rows
import dictation_audio
import fake_provider
import run_dictation
import run_measurements
import run_ondevice
import run_paste_check
import run_snapshots
import check_snapshots
import trim_baseline

ROOT = Path(__file__).resolve().parents[2]


def key_window(image, colour=(255, 95, 87), scale=1):
    """The image with a close button drawn where a live Settings window has it, red as in the key window by default."""
    image = image.convert("RGB")
    x, y = (scale * c for c in CLOSE_BUTTON)
    for i in range(x - 6 * scale, x + 6 * scale + 1):
        for j in range(y - 6 * scale, y + 6 * scale + 1):
            if 0 <= i < image.width and 0 <= j < image.height and (i - x) ** 2 + (j - y) ** 2 <= (6 * scale) ** 2:
                image.putpixel((i, j), colour)
    return image


WINDOW_PICTURES = ("default", "settings", "bottom", "narrow", "wide", "links", "search", "landed", "warning", "crowded",
                   "opening", "history-long", "history-long-end", "history-long-next", "providers-removed",
                   "history-conversation", "history-filter-questions", "history-redone")
WINDOW_WIDTHS = {"default": 1180, "settings": 960, "bottom": 960, "narrow": 860, "wide": 1600, "links": 860, "search": 960,
                 "landed": 960, "warning": 960, "crowded": 1600, "opening": 1180, "history-long": 1600,
                 "history-long-end": 1600, "history-long-next": 1600, "providers-removed": 1600,
                 "history-conversation": 1600, "history-filter-questions": 1600, "history-redone": 1600}
WINDOW_HEIGHTS = {"default": 760, "settings": 660, "bottom": 660, "narrow": 540, "wide": 1000, "links": 540, "search": 660,
                  "landed": 660, "warning": 660, "crowded": 1000, "opening": 760, "history-long": 1000,
                  "history-long-end": 1000, "history-long-next": 1000, "providers-removed": 1000,
                  "history-conversation": 1000, "history-filter-questions": 1000, "history-redone": 1000}
# The pictures at a Settings window's size, by prefix: rescaled together when a test changes the capture's scale.
WINDOW_PREFIXES = tuple(f"{kind}-" for kind in WINDOW_PICTURES)
# What a live run takes at the other sizes, from the real window (round 9, WO-42).
LIVE_RESIZED = {f"{size}-en-{page}.png" for size in ("narrow", "wide") for page in ("home", "history")}
# The README's pictures: every page of a live run at the size the window opens at.
LIVE_OPENING = {f"opening-en-{page}.png" for page in PAGES} | {"opening-en-models.png"}


def picture(name, width=None, height=None, scale=1):
    """A picture with something visible in it, as big as the app draws the one of that name at `scale`: a Settings page
    960 × 660 at the default size (scrolled to its end too), 860 × 540 at the minimum, 1600 × 1000 wide; the panel 360 ×
    500 with its ink in the middle, away from its sides (WO-176); 32 × 32 for the rest (at any scale). A page scrolled to its end (`bottom-*`) or to its links at the minimum (`links-*`, 860 ×
    540) has its lower half grey, so it differs from the page's first screen as a scrolled page does. One landed on a
    row in the middle (`landed-*`) has its middle half grey, so it differs from both the first screen and the end."""
    kind = name.split("-")[0]
    if name.startswith("history-long-"):
        kind = ("history-long-end" if name.startswith("history-long-end-")
                else "history-long-next" if name.startswith("history-long-next-") else "history-long")
    if name.startswith("providers-removed-"):
        kind = "providers-removed"
    if name.startswith(("history-conversation-", "history-filter-questions-", "history-redone-")):
        kind = name.rsplit("-", 1)[0]
    panel = kind == "popover"
    if width is None:
        width = round(WINDOW_WIDTHS[kind] * scale) if kind in WINDOW_PICTURES else round(360 * scale) if panel else 32
    if height is None:
        height = round(WINDOW_HEIGHTS[kind] * scale) if kind in WINDOW_PICTURES else round(500 * scale) if panel else 32
    image = Image.new("RGB", (width, height), "white")
    image.putpixel((width // 2, height // 2) if panel else (4, 4), (0, 0, 0))
    if kind in ("bottom", "links", "history-long-end"):
        image.paste((128, 128, 128), (0, height // 2, width, height))
    if kind in ("landed", "history-long-next"):
        image.paste((128, 128, 128), (0, height // 4, width, 3 * height // 4))
    return image


def write_layout(directory, language, lines=None):
    """`layout.txt` as the apps write it (WO-101): every settings page at the size the app opens at, the two-column ones
    balanced, the single ones in one column; or `lines` in its place."""
    if lines is None:
        lines = ([f"default-{language}-{page}.png\ttwoColumn\t600\t500" for page in TWO_COLUMN_PAGES + PAIRED_PAGES]
                 + [f"default-{language}-{page}.png\tsingle\t900\t0" for page in SINGLE_PAGES])
    (Path(directory) / LAYOUT_FILE).write_text("".join(line + "\n" for line in lines), encoding="utf-8")


def write_sidebar(directory, language, lines=None):
    """`sidebar.txt` as the apps write it (WO-103): every settings page at every size, its last row over the status chip;
    or `lines` in its place."""
    if lines is None:
        lines = [f"{size}-{language}-{page}.png\t{bottom}\t{footer}"
                 for size, bottom, footer in (("wide", 470, 928), ("default", 470, 688), ("narrow", 449, 459))
                 for page in PAGES]
    (Path(directory) / SIDEBAR_FILE).write_text("".join(line + "\n" for line in lines), encoding="utf-8")


def write_text_rects(directory, names, blank=(), missing=()):
    """`textrects.txt` as the apps write it (WO-176): each named text of the ink check's pictures (INK_TEXTS) among
    `names`, drawn as a grey block in its rectangle, or left out of the picture (`blank`, by how the text starts) or of the
    file too (`missing`)."""
    lines = []
    for name, texts in check_snapshots.INK_TEXTS.items():
        if name not in names:
            continue
        with Image.open(Path(directory) / name) as opened:
            image = opened.convert("RGB")
        for row, (_, start) in enumerate(texts):
            if start in missing:
                continue
            left, top, right, bottom = 2, 2 + 10 * row, 30, 10 + 10 * row
            if start not in blank:
                image.paste((60, 60, 60), (left + 4, top + 3, left + 18, top + 6))
            lines.append(f"{name}\t{start} and more\t{left}\t{top}\t{right}\t{bottom}\t{image.width}\t{image.height}")
        image.save(Path(directory) / name)
    (Path(directory) / check_snapshots.TEXT_RECTS_FILE).write_text("".join(line + "\n" for line in lines), encoding="utf-8")


def scenario_pictures():
    """How many pictures the off-screen scenarios write in all, each from its own language (WO-19 note 4; German
    and French take the links too)."""
    return sum(len(expected_files(language, used=name == run_snapshots.LIGHT_USED))
               for name, language, *_ in run_snapshots.scenarios())


class SnapshotChecks(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.directory = Path(self.temp.name)
        for name in expected_files("en"):
            picture(name).save(self.directory / name)
        write_layout(self.directory, "en")
        write_sidebar(self.directory, "en")

    def as_live(self):
        """The folder as a live run leaves it: no `narrow-*` or `wide-*` pictures but Home's and History's, no
        `bottom-*` or `warning-*`, every page at the size the window opens at (`opening-*`), and the HUD's glass over
        its backdrop (`hud-glass.png`, WO-66), and the Ask card's real panel (`hud-answer-live.png`, WO-90). The real menu-bar
        panel is left to each test."""
        for name in expected_files("en") - expected_files("en", live=True):
            (self.directory / name).unlink()
        for name in expected_files("en", live=True) - expected_files("en"):
            if name.startswith("opening-") or name in ("hud-glass.png", "hud-answer-live.png"):
                picture(name).save(self.directory / name)

    def test_complete_render_passes(self):
        self.assertEqual(check(self.directory, "en"), [])

    def test_missing_page_fails_even_when_popover_exists(self):
        (self.directory / "settings-en-history.png").unlink()
        self.assertTrue(check(self.directory, "en"))

    def test_corrupt_and_blank_renders_fail(self):
        path = self.directory / "hud-error.png"
        for data in (b"", b"\x89PNG\r\n\x1a\n", b"not an image"):
            path.write_bytes(data)
            self.assertTrue(check(self.directory, "en"))
        for color in ((255, 255, 255, 255), (0, 0, 0, 0)):
            Image.new("RGBA", (32, 32), color).save(path)
            self.assertTrue(check(self.directory, "en"))

    def test_error_file_fails_even_with_all_images(self):
        (self.directory / "error.txt").write_text("render exception")
        self.assertTrue(check(self.directory, "en"))

    def test_wrong_language_fails(self):
        self.assertTrue(check(self.directory, "zh"))

    def test_history_long_is_en_light_used_only_and_must_be_scrolled(self):
        # WO-64: History wide on the long dictation, then scrolled to its comparison, right after History's wide picture.
        names = inventory("en", used=True)
        wide = names.index("wide-en-history.png")
        self.assertEqual(names[wide + 1:wide + 4], ["history-long-en.png", "history-long-end-en.png", "history-long-next-en.png"])
        self.assertEqual(expected_files("en", used=True) - expected_files("en"),
                         {"history-long-en.png", "history-long-end-en.png", "history-long-next-en.png",
                          "history-deleted-en.png", "narrow-de-history-long.png", "history-conversation-en.png",
                          "history-filter-questions-en.png", "history-custom-en.png", "narrow-en-history-list.png",
                          "history-redone-en.png", "apps-mode-en.png", "apps-closed-en.png",
                          "apps-website-en.png", "apps-website-error-en.png",
                          "modes-custom-mode-context-en.png", "modes-new-en.png", "modes-mode-examples-en.png",
                          *check_snapshots.MODE_PAGES_PICTURES, *check_snapshots.HOME_TEACH_PICTURES,
                          *check_snapshots.HOME_UPDATED_PICTURES})
        # WO-93: the German one at the minimum comes after the Undo; WO-99: then the conversation and the Questions chip.
        self.assertEqual(names[names.index("history-deleted-en.png") + 1:names.index("history-deleted-en.png") + 4],
                         ["narrow-de-history-long.png", "history-conversation-en.png", "history-filter-questions-en.png"])
        for language in ("zh", "de"):
            self.assertEqual(expected_files(language, used=True), expected_files(language))
        self.assertEqual(expected_files("en", live=True, used=True), expected_files("en", live=True))
        # Without them an en-light-used folder fails; with them it passes.
        self.assertTrue(check(self.directory, "en", used=True))
        for name in ("history-long-en.png", "history-long-end-en.png", "history-long-next-en.png", "history-deleted-en.png",
                     "narrow-de-history-long.png", "history-conversation-en.png", "history-filter-questions-en.png",
                     "history-custom-en.png", "narrow-en-history-list.png", "history-redone-en.png", "apps-mode-en.png",
                     "apps-closed-en.png", "apps-website-en.png", "apps-website-error-en.png",
                     "modes-custom-mode-context-en.png", "modes-new-en.png",
                     "modes-mode-examples-en.png", *check_snapshots.MODE_PAGES_PICTURES,
                     *check_snapshots.HOME_TEACH_PICTURES, *check_snapshots.HOME_UPDATED_PICTURES):
            picture(name).save(self.directory / name)
        self.assertEqual(check(self.directory, "en", used=True), [])
        # WO-93: the German one at another size than History's minimum fails.
        picture("narrow-de-history-long.png", width=960, height=660).save(self.directory / "narrow-de-history-long.png")
        self.assertIn("isn't History's window at its minimum", " ".join(check(self.directory, "en", used=True)))
        picture("narrow-de-history-long.png").save(self.directory / "narrow-de-history-long.png")
        self.assertEqual(check(self.directory, "en", used=True), [])
        # WO-99: the conversation at another size than History's wide window fails.
        picture("history-conversation-en.png", width=960, height=660).save(self.directory / "history-conversation-en.png")
        self.assertIn("history-conversation-en.png: 960×660", " ".join(check(self.directory, "en", used=True)))
        picture("history-conversation-en.png").save(self.directory / "history-conversation-en.png")
        self.assertEqual(check(self.directory, "en", used=True), [])
        # Unexpected in any other scenario.
        self.assertTrue(check(self.directory, "en"))
        # An end that wasn't scrolled, or a picture of another size, fails.
        picture("history-long-en.png").save(self.directory / "history-long-end-en.png")
        self.assertIn("wasn't scrolled", " ".join(check(self.directory, "en", used=True)))
        picture("history-long-end-en.png", width=960, height=660).save(self.directory / "history-long-end-en.png")
        self.assertIn("isn't History's wide window", " ".join(check(self.directory, "en", used=True)))
        # WO-85: a Next that didn't move to a change fails too.
        picture("history-long-end-en.png").save(self.directory / "history-long-end-en.png")
        picture("history-long-en.png").save(self.directory / "history-long-next-en.png")
        self.assertIn("Next didn't scroll to a change", " ".join(check(self.directory, "en", used=True)))

    def test_the_long_dictation_is_about_3000_characters_that_clean_up_changed(self):
        heard, cleaned = run_snapshots.long_dictation()
        self.assertGreater(len(cleaned), 2_500)
        self.assertLess(len(cleaned), 3_500)
        self.assertGreater(len(heard), len(cleaned))
        # Past CleanupDiff's 2M-cell table (WO-50), so the picture is of the long comparison, not the short one.
        self.assertGreater(len(heard) * len(cleaned), 2_000_000)
        self.assertEqual(run_snapshots.long_dictation(), (heard, cleaned))
        with tempfile.TemporaryDirectory() as directory:
            data = Path(directory) / "en-light-used-data"
            run_snapshots.seed_sample_data(data, long=True)
            records = [json.loads((folder / "session.json").read_text(encoding="utf-8"))
                       for folder in (data / "Sessions").iterdir()]
            self.assertEqual(len(records), len(run_snapshots.SAMPLE_DICTATIONS) + 1)
            long = [r for r in records if len(r["rawText"]) > 2_000]
            self.assertEqual(len(long), 1)
            self.assertEqual((long[0]["rawText"], long[0]["polishedText"]), (heard, cleaned))
            # Not the newest: History still opens on the newest dictation in every other picture.
            self.assertNotEqual(max(r["date"] for r in records), long[0]["date"])

    def test_live_inventory_is_the_off_screen_one_at_one_size_plus_the_real_panel(self):
        # 61 with Vocabulary & Style's Undo foot (`crowded-en-style-undo.png`, WO-68), 62 with a removed provider's
        # (`providers-removed-en.png`, WO-78), 63 with a question's answer card (`hud-answer.png`, WO-75), 64 with a long
        # answer scrolled to its end (`hud-answer-long.png`, WO-81), 68 with Ask and sync switched on (WO-84: Shortcut,
        # History, General and the panel), 69 with the sync row's kept versions (`general-sync-kept-en.png`, WO-86), 70
        # with snippets' variables (`style-snippets-en.png`, WO-94), off screen only; 71 with a follow-up's answer card
        # (`hud-answer-followup.png`, WO-88); 72 with a follow-up being recorded over the answer
        # (`hud-answer-followup-listening.png`, WO-96); 76 with nine pages (WO-100: General split in two, Vocabulary &
        # Style in two, Providers and Models in one); 77 with Translate's options open in Modes (WO-105); 78 with the
        # capsule's last second of a hands-free pause (`hud-finishing.png`, WO-115); 83 with the speaker's own modes
        # (WO-125: `modes-custom-modes-en.png`, `narrow-en-modes-custom-modes.png`, `modes-custom-mode-edit-en.png`,
        # `modes-custom-modes-full-en.png`, off screen only, and `hud-custom.png`); 85 with a mode's editor at the minimum
        # and its model's picker (`narrow-en-modes-mode-editor.png`, WO-170, `modes-mode-model-picker-en.png`, WO-171); 87
        # with "Try it" in a mode's editor and on Style (`modes-mode-try-en.png`, `style-try-en.png`, WO-178); 86
        # without Words scrolled to its end, which fits one screen since 3.22.0 (`bottom-en-words.png`); 84 without
        # Translate's options open in Modes and "Try it" on Style, whose places are the modes' pages in en-light-used
        # (WO-194); 85 with another mode picked while speaking (`hud-mode.png`, WO-207);
        # 86 with a mode's check (`hud-check.png`, WO-219); 85 with Modes in one view (WO-216: a mode's pane beside the list is
        # `modes-own-en.png`, which was two pictures); 84 without Modes scrolled to its end, which fits one screen since 4.11
        # (`bottom-en-modes.png`).
        # Round 26, batch C: the onboarding's try step without its permissions (WO-183), the Scratchpad searched (WO-185).
        batch_c = {"onboarding-en-3-permission.png", "scratchpad-search-en.png"}
        self.assertTrue(batch_c <= expected_files("en"))
        # Round 27, batch C: the panel with six modes (`popover-en-modes.png`, WO-193).
        batch_c.add("popover-en-modes.png")
        # The sidebar's search with no hits, and the Scratchpad without a note.
        batch_c |= {"search-none-en.png", "scratchpad-empty-en.png"}
        self.assertIn("popover-en-modes.png", expected_files("en"))
        # 85 with the keys' pane and its mouse button (`modes-keys-mouse-en.png`, 4.12); 86 with the dictations transcribed
        # by themselves (`hud-recovered.png`); 87 with the minute before the longest recording (`hud-ends-soon.png`).
        self.assertEqual(len(expected_files("en") - batch_c), 87)
        switched_on = {"shortcut-ask-set-en.png", "history-question-en.png", "general-sync-on-en.png", "popover-en-ask.png",
                       "general-sync-kept-en.png", "words-snippets-en.png", "modes-own-en.png",
                       "modes-mode-model-picker-en.png", "modes-custom-modes-full-en.png",
                       "modes-try-en.png", "modes-keys-mouse-en.png"}
        self.assertTrue(switched_on <= expected_files("en"))
        resized = {name for name in expected_files("en")
                   if name.startswith(("default-", "narrow-", "wide-", "bottom-", "crowded-", "providers-removed-"))}
        # 38 with `narrow-en-modes-custom-modes.png` (WO-125); 39 with `narrow-en-modes-mode-editor.png` (WO-170); 38 without
        # `bottom-en-words.png` (3.22.0); 37 without `bottom-en-modes.png` (4.11).
        self.assertEqual(len(resized), 37)
        # WO-26: the search and the landing are taken live too, from the real window; round 9 (WO-42): Home and History
        # at the minimum and wide too, resizing the real window; Models' warning off screen only.
        self.assertTrue(LIVE_RESIZED <= resized)
        self.assertEqual(expected_files("en", live=True),
                         expected_files("en") - resized - {"warning-en-settings-ai.png"} - switched_on - batch_c | LIVE_RESIZED | LIVE_OPENING
                         | {"popover-live.png", "hud-glass.png", "hud-answer-live.png"})
        self.assertEqual(set(inventory("en", live=True)), expected_files("en", live=True))
        # No name twice (44 with `hud-answer-live.png`, WO-90; 45 with `hud-answer-followup.png`, WO-88; 46 with
        # `hud-answer-followup-listening.png`, WO-96; 49 with nine pages and the README's `opening-en-models.png`, WO-100;
        # 50 with `hud-finishing.png`, WO-115; 51 with `hud-custom.png`, WO-125; 52 with
        # `hud-mode.png`, WO-207; 53 with `hud-check.png`, WO-219; 54 with `hud-recovered.png`; 55 with
        # `hud-ends-soon.png`).
        self.assertEqual(len(inventory("en", live=True)), 55)
        self.assertTrue({"search-en.png", "landed-en.png"} <= expected_files("en", live=True))
        # A live run without the real panel fails; with it, it passes; the panel in an off-screen run is unexpected.
        # (The live Settings windows are key: see test_live_settings_windows_must_be_key.)
        self.as_live()
        for page in PAGES:
            key_window(Image.open(self.directory / f"settings-en-{page}.png")).save(self.directory / f"settings-en-{page}.png")
        self.assertEqual(check(self.directory, "en", live=True), ["missing popover-live.png"])
        image = Image.new("RGB", (32, 32), "white")
        image.putpixel((4, 4), (0, 0, 0))
        image.save(self.directory / "popover-live.png")
        self.assertEqual(check(self.directory, "en", live=True), [])
        self.assertTrue(check(self.directory, "en"))

    def test_live_settings_windows_must_be_key(self):
        image = Image.new("RGB", (32, 32), "white")
        image.putpixel((4, 4), (0, 0, 0))
        image.save(self.directory / "popover-live.png")
        self.as_live()
        # Style: a live run takes it at its default size only (Home's narrow and wide pictures would also be rescaled).
        home = self.directory / "settings-en-words-you.png"
        for page in PAGES:
            key_window(Image.open(self.directory / f"settings-en-{page}.png")).save(self.directory / f"settings-en-{page}.png")
        self.assertEqual(check(self.directory, "en", live=True), [])
        # A window in the background: the traffic lights are grey (as sampled from the phase-A live pictures).
        for grey in ((65, 65, 65), (220, 220, 220)):
            key_window(Image.new("RGB", (960, 660), (30, 30, 30)), grey).save(home)
            errors = check(self.directory, "en", live=True)
            self.assertEqual(len(errors), 1, errors)
            self.assertTrue(errors[0].startswith(f"settings-en-words-you.png: {NOT_KEY}: "), errors)
            # Only a live run asks: off screen no window is key (the only complaints are the live-only panel and the
            # pictures at the other sizes, which a live run doesn't take, and the live-only `opening-*`).
            self.assertEqual([error for error in check(self.directory, "en")
                              if not error.startswith(("missing ", "unexpected opening-"))],
                             ["unexpected hud-answer-live.png; update the snapshot inventory if intentional",
                              "unexpected hud-glass.png; update the snapshot inventory if intentional",
                              "unexpected popover-live.png; update the snapshot inventory if intentional"])
        # The key window's red (#FF5F57), at 1x and in a 2x capture.
        key_window(Image.new("RGB", (960, 660), (30, 30, 30))).save(home)
        self.assertEqual(check(self.directory, "en", live=True), [])
        key_window(Image.new("RGB", (1920, 1320), (30, 30, 30)), scale=2).save(home)
        self.assertEqual(check(self.directory, "en", live=True), [])
        key_window(Image.new("RGB", (1920, 1320), (30, 30, 30))).save(home)  # the red at 1x places is the wrong place
        self.assertTrue(check(self.directory, "en", live=True))
        # Too small to have a close button there.
        image = Image.new("RGB", (20, 20), "white")
        image.putpixel((4, 4), (0, 0, 0))
        image.save(home)
        self.assertIn("too small", " ".join(check(self.directory, "en", live=True)))
        # The red the check wants, and colours it doesn't take for red.
        self.assertTrue(is_red((255, 95, 87)))
        for colour in ((65, 65, 65), (230, 230, 230), (255, 150, 87), (255, 95, 160), (180, 60, 60)):
            self.assertFalse(is_red(colour), colour)

    def test_models_with_a_warning_is_captured_off_screen_at_the_default_size(self):
        # Round 9 (WO-42): every off-screen scenario, right after AI providers' other pictures (Models' steps since
        # WO-100); never live.
        for language in ("en", "zh", "de", "fr"):
            names = inventory(language)
            models = [name for name in names if name.endswith(f"-{language}-settings-ai.png")]
            self.assertEqual(models[-1], f"warning-{language}-settings-ai.png")
            # After the crowded pictures and the removed provider in English (WO-51, WO-78).
            self.assertIn(names[names.index(models[-1]) - 1], (models[-2], f"providers-removed-{language}.png"))
            self.assertNotIn(f"warning-{language}-settings-ai.png", expected_files(language, live=True))
        warning = self.directory / "warning-en-settings-ai.png"
        for platform in ("macos", "windows"):
            self.assertEqual(check(self.directory, "en", platform=platform), [])
        # Another size than the page's own picture: not the same window at the default size.
        picture("warning", 860, 540).save(warning)
        for platform in ("macos", "windows"):
            errors = [e for e in check(self.directory, "en", platform=platform) if e.startswith("warning-en-settings-ai.png: ")]
            self.assertTrue(any("not the size of settings-en-settings-ai.png" in e for e in errors), (platform, errors))
        self.assertEqual(warning_errors(self.directory, "en", live=True), [])
        # macOS: as tall as the default size.
        picture("warning", 960, 700).save(warning)
        self.assertTrue(any("px tall" in e for e in check(self.directory, "en", platform="macos")))
        warning.unlink()
        self.assertEqual(check(self.directory, "en"), ["missing warning-en-settings-ai.png"])

    def test_the_crowded_pages_are_captured_wide_in_english_off_screen(self):
        # WO-51: Words, Apps and AI providers with far more in their lists, right after each page's wide picture, in
        # English only and never live.
        self.assertEqual(CROWDED_PAGES, ("words", "apps", "settings-ai"))
        names = inventory("en")
        for page in CROWDED_PAGES:
            self.assertEqual(names.index(f"crowded-en-{page}.png"), names.index(f"wide-en-{page}.png") + 1)
            self.assertNotIn(f"crowded-en-{page}.png", expected_files("en", live=True))
        # WO-68: Words after one removal, with its Undo foot, right after its crowded picture.
        self.assertEqual(names.index("crowded-en-words-undo.png"), names.index("crowded-en-words.png") + 1)
        self.assertNotIn("crowded-en-words-undo.png", expected_files("en", live=True))
        # WO-78: AI providers with one provider shown as just removed, right after its crowded picture.
        self.assertEqual(names.index("providers-removed-en.png"), names.index("crowded-en-settings-ai.png") + 1)
        self.assertNotIn("providers-removed-en.png", expected_files("en", live=True))
        for language in ("zh", "de", "fr"):
            self.assertFalse([n for n in inventory(language) if n.startswith("crowded-")], language)
        crowded = self.directory / "crowded-en-apps.png"
        for platform in ("macos", "windows"):
            self.assertEqual(check(self.directory, "en", platform=platform), [])
        # Another size than the page's wide picture: not the same wide window.
        picture("crowded", 960, 1000).save(crowded)
        for platform in ("macos", "windows"):
            errors = check(self.directory, "en", platform=platform)
            self.assertTrue(any(e.startswith("crowded-en-apps.png: ") and "not the size of wide-en-apps.png" in e
                                for e in errors), (platform, errors))
        crowded.unlink()
        self.assertEqual(check(self.directory, "en"), ["missing crowded-en-apps.png"])

    def test_live_home_and_history_at_the_other_sizes_are_checked_like_the_off_screen_ones(self):
        # Round 9 (WO-42): the real window resized; live History and the Scratchpad stay in the live run.
        self.as_live()
        for page in PAGES:
            key_window(Image.open(self.directory / f"settings-en-{page}.png")).save(self.directory / f"settings-en-{page}.png")
        image = Image.new("RGB", (32, 32), "white")
        image.putpixel((4, 4), (0, 0, 0))
        image.save(self.directory / "popover-live.png")
        self.assertTrue(LIVE_RESIZED | {"settings-en-history.png", "scratchpad-en.png"} <= expected_files("en", live=True))
        self.assertEqual(check(self.directory, "en", live=True, platform="macos"), [])
        # A window that wasn't resized (it stayed at the size it opens at) fails, as off screen.
        picture("settings").save(self.directory / "narrow-en-home.png")
        picture("settings").save(self.directory / "wide-en-history.png")
        errors = check(self.directory, "en", live=True, platform="macos")
        self.assertTrue(any(e.startswith("narrow-en-home.png: ") for e in errors), errors)
        self.assertTrue(any(e.startswith("wide-en-history.png: ") for e in errors), errors)
        # Left out (a window that didn't become key in time): reported missing.
        (self.directory / "narrow-en-home.png").unlink()
        self.assertIn("missing narrow-en-home.png", check(self.directory, "en", live=True, platform="macos"))

    def test_every_page_at_the_minimum_and_home_and_history_wide_right_after_their_page(self):
        for language in ("en", "zh", "de", "fr"):
            names = inventory(language)
            # General's links picture sits between its minimum and its wide one (see the links test).
            names = [n for n in names if not n.startswith("links-")]
            for page in PAGES:
                at = names.index(f"settings-{language}-{page}.png")
                bottom = [f"bottom-{language}-{page}.png"] if language in ("en", "de") and page in BOTTOM_PAGES else []
                wide = [f"wide-{language}-{page}.png"]  # every page wide off screen (round 11)
                self.assertEqual(names[at + 1:at + 2 + len(bottom) + len(wide)],
                                 [*bottom, f"narrow-{language}-{page}.png", *wide])
            self.assertEqual(len(names), len(set(names)))
        self.assertEqual(sorted(n for n in inventory("fr") if n.startswith("wide-")),
                         sorted(f"wide-fr-{page}.png" for page in PAGES))
        self.assertIn("fr", run_snapshots.LANGUAGES)

    def test_a_picture_taken_without_the_resize_fails(self):
        narrow = self.directory / "narrow-en-words-you.png"
        wide = self.directory / "wide-en-history.png"
        for platform in ("macos", "windows"):
            self.assertEqual(check(self.directory, "en", platform=platform), [])
        # macOS draws the content at the minimum, 860 ± 2 px; Windows captures inside the frame of an 860 window (about
        # 844), so from 836 to 862. The default size (a presenter that ignored the resize) fails on both.
        for width, mac, windows in ((858, True, True), (862, True, True), (844, False, True), (836, False, True),
                                    (835, False, False), (863, False, False), (944, False, False), (960, False, False),
                                    (640, False, False)):
            picture("narrow", width).save(narrow)
            for platform, ok in (("macos", mac), ("windows", windows)):
                errors = check(self.directory, "en", platform=platform)
                self.assertEqual(errors == [], ok, (width, platform, errors))
                if not ok:
                    self.assertTrue(errors[0].startswith("narrow-en-words-you.png: "), errors)
        picture("narrow-en-words-you.png").save(narrow)
        # Wide: 1600 on macOS; on Windows at least 1400 (WO-55: the runner's 1024 × 768 screen clamped it to about 1012,
        # under the two columns, which then were never pictured).
        for width, mac, windows in ((1600, True, True), (1700, True, True), (1584, False, True), (1400, False, True),
                                    (1399, False, False), (1012, False, False), (1000, False, False),
                                    (960, False, False)):
            picture("wide", width).save(wide)
            self.assertEqual(check(self.directory, "en", platform="macos") == [], mac, width)
            self.assertEqual(check(self.directory, "en", platform="windows") == [], windows, width)
        # What the Windows app writes at 100 %: the area inside the frame of 1600, 960 and 860 DIP windows, and a log
        # of the sizes it got, which the check leaves alone.
        for name in expected_files("en"):
            if (width := {"default": 1164, "settings": 944, "bottom": 944, "narrow": 844, "wide": 1584, "search": 944, "landed": 944,
                          "warning": 944, "crowded": 1584, "providers-removed": 1584}
                          .get("providers-removed" if name.startswith("providers-removed-") else name.split("-")[0])):
                picture(name, width).save(self.directory / name)
        (self.directory / "window-sizes.txt").write_text("work area 1024 x 728\n")
        self.assertEqual(check(self.directory, "en", platform="windows"), [])
        # The scale is read from the default-size picture: a 2x Mac, a Windows runner at 125 %.
        for scale, platform in ((2, "macos"), (1.25, "windows")):
            for name in expected_files("en"):
                if name.startswith(WINDOW_PREFIXES):
                    picture(name, scale=scale).save(self.directory / name)
            self.assertEqual(check(self.directory, "en", platform=platform), [], scale)
            picture("narrow", round(960 * scale), scale=scale).save(narrow)
            self.assertTrue(check(self.directory, "en", platform=platform), scale)
            picture("narrow", scale=scale).save(narrow)
        # A missing default picture is reported as missing, not as a size.
        (self.directory / "settings-en-words-you.png").unlink()
        self.assertEqual(check(self.directory, "en", platform="windows"), ["missing settings-en-words-you.png"])

    def test_a_picture_not_at_the_size_the_app_opens_at_fails(self):
        # WO-55: `default-*` is the window at 1180 × 760, every page, before its `settings-*` picture, off screen only.
        for language in ("en", "zh", "de", "fr"):
            names = inventory(language)
            for page in PAGES:
                at = names.index(f"default-{language}-{page}.png")
                self.assertEqual(names[at + 1], f"settings-{language}-{page}.png")
            self.assertFalse([n for n in inventory(language, live=True) if n.startswith("default-")], language)
        opening = self.directory / "default-en-apps.png"
        # macOS draws the content at exactly 1180 ± 2 px; Windows captures inside the frame of a 1180 window (about
        # 1164), so from 1156 to 1182. The one-column size or the wide one (a resize that didn't happen) fails on both.
        for width, mac, windows in ((1180, True, True), (1178, True, True), (1182, True, True), (1164, False, True),
                                    (1156, False, True), (1155, False, False), (1183, False, False),
                                    (960, False, False), (1600, False, False)):
            picture("default", width).save(opening)
            for platform, ok in (("macos", mac), ("windows", windows)):
                errors = check(self.directory, "en", platform=platform)
                self.assertEqual(errors == [], ok, (width, platform, errors))
                if not ok:
                    self.assertTrue(errors[0].startswith("default-en-apps.png: "), errors)
        # macOS: 760 tall.
        picture("default", height=1000).save(opening)
        errors = check(self.directory, "en", platform="macos")
        self.assertEqual(len(errors), 1, errors)
        self.assertTrue(errors[0].startswith("default-en-apps.png: 1000 px tall, not 760 "), errors)
        self.assertEqual(check(self.directory, "en", platform="windows"), [])

    def test_a_mac_page_that_pushes_its_window_taller_fails(self):
        # WO-18 R1: the empty History reported a minimum height that held the off-screen window at 2056 pt (en),
        # 2608 (de), 2664 (fr), whatever size it was given. macOS draws the content at exactly 660, 540 and 1000 × scale.
        self.assertEqual(check(self.directory, "en", platform="macos"), [])
        for prefix, height in (("settings", 660), ("narrow", 540), ("wide", 1000)):
            path = self.directory / f"{prefix}-en-history.png"
            for tall, ok in ((height - 2, True), (height + 2, True), (height + 3, False), (height - 3, False),
                             (2056, False)):
                picture(prefix, height=tall).save(path)
                errors = check(self.directory, "en", platform="macos")
                self.assertEqual(errors == [], ok, (prefix, tall, errors))
                if not ok:
                    self.assertEqual(len(errors), 1, errors)
                    self.assertTrue(errors[0].startswith(f"{prefix}-en-history.png: {tall} px tall, not {height} "), errors)
            # Windows checks widths only: its frame and the runner's work area vary.
            self.assertEqual(check(self.directory, "en", platform="windows"), [], prefix)
            picture(prefix).save(path)
        # At 2x every height doubles; a 1x height in a 2x capture fails.
        for name in expected_files("en"):
            if name.startswith(WINDOW_PREFIXES):
                picture(name, scale=2).save(self.directory / name)
        self.assertEqual(check(self.directory, "en", platform="macos"), [])
        picture("narrow", 1720, 540).save(self.directory / "narrow-en-settings-general.png")
        self.assertEqual(len(check(self.directory, "en", platform="macos")), 1)

    def test_a_live_wide_window_is_held_to_the_size_it_was_asked_for(self):
        # WO-72: the CI screen is shorter than 1000 pt, so a live run fits its wide windows to the screen's visible
        # frame and logs what it asked for in window-sizes.txt; the picture is checked against that, and a short one
        # is called shorter, not "pushed taller".
        path = self.directory / "wide-en-home.png"
        picture("wide", height=677).save(path)
        errors = check(self.directory, "en", platform="macos")
        self.assertEqual(len(errors), 1, errors)
        self.assertTrue(errors[0].startswith("wide-en-home.png: 677 px tall, not 1000 "), errors)
        self.assertIn("shorter than it was sized", errors[0])
        self.assertNotIn("taller", errors[0])
        sizes = self.directory / "window-sizes.txt"
        sizes.write_text("wide-en-home.png: asked 1600 × 677 pt (1600 × 1000 fitted to the screen's visible frame "
                         "1600 × 677 pt); content 1600 × 677 pt\n"
                         "narrow-en-home.png: asked 860 × 540 pt; content 860 × 540 pt\n", encoding="utf-8")
        self.assertEqual(check(self.directory, "en", platform="macos"), [])
        # Taller than asked: a view pushed it.
        picture("wide", height=700).save(path)
        errors = check(self.directory, "en", platform="macos")
        self.assertEqual(len(errors), 1, errors)
        self.assertTrue(errors[0].startswith("wide-en-home.png: 700 px tall, not 677 "), errors)
        self.assertIn("pushed the window taller", errors[0])
        # A narrower screen: the width asked for is the least too.
        sizes.write_text("wide-en-home.png: asked 1440 × 677 pt; content 1440 × 677 pt\n", encoding="utf-8")
        picture("wide", width=1440, height=677).save(path)
        self.assertEqual(check(self.directory, "en", platform="macos"), [])
        picture("wide", width=1300, height=677).save(path)
        self.assertEqual(len(check(self.directory, "en", platform="macos")), 1)
        # The Windows run's lines (DIP) change nothing there, and Windows ignores the file.
        sizes.write_text("wide-en-home: asked 1600 × 1000 DIP; window 1600 × 1000 px, client 1584 × 992 px\n",
                         encoding="utf-8")
        picture("wide").save(path)
        self.assertEqual(check(self.directory, "en", platform="macos"), [])
        self.assertEqual(check(self.directory, "en", platform="windows"), [])

    def test_a_page_not_scrolled_to_its_end_fails(self):
        # The long pages, scrolled to their end at the default size, in English and German off screen only.
        self.assertEqual(BOTTOM_LANGUAGES, ("en", "de"))
        for language in ("en", "zh", "de", "fr"):
            bottoms = sorted(n for n in inventory(language) if n.startswith("bottom-"))
            self.assertEqual(bottoms, sorted(f"bottom-{language}-{page}.png" for page in BOTTOM_PAGES)
                             if language in BOTTOM_LANGUAGES else [], language)
            self.assertFalse([n for n in inventory(language, live=True) if n.startswith("bottom-")], language)
        self.assertEqual(set(BOTTOM_PAGES), {"settings-recording", "apps", "settings-ai"})
        # A pair that differs (the picture's lower half is other content) passes, on both platforms.
        for platform in ("macos", "windows"):
            self.assertEqual(check(self.directory, "en", platform=platform), [])
        self.assertEqual(bottom_errors(self.directory, "en"), [])
        bottom = self.directory / "bottom-en-settings-ai.png"
        # The same picture as the first screen: the capture didn't scroll.
        picture("settings-en-settings-ai.png").save(bottom)
        errors = check(self.directory, "en")
        self.assertEqual(len(errors), 1, errors)
        self.assertTrue(errors[0].startswith("bottom-en-settings-ai.png: differs from settings-en-settings-ai.png by 0.00"),
                        errors)
        # Nearly the same (a caret, a hover): still not scrolled. Just past the threshold: scrolled.
        for rows, ok in ((4, False), (60, True)):
            image = picture("settings-en-settings-ai.png")
            image.paste((0, 0, 0), (0, 0, 960, rows))
            image.save(bottom)
            difference = rows * 960 * 255 / (960 * 660)
            self.assertEqual(difference >= BOTTOM_DIFFERENCE, ok)
            self.assertEqual(check(self.directory, "en") == [], ok, (rows, difference))
        # Another size than the first screen isn't the same window scrolled (Windows: widths aren't otherwise checked).
        picture("bottom-en-settings-ai.png", width=900).save(bottom)
        errors = check(self.directory, "en", platform="windows")
        self.assertEqual(len(errors), 1, errors)
        self.assertIn("not the size of settings-en-settings-ai.png", errors[0])
        # A missing one fails, as missing (and isn't compared).
        bottom.unlink()
        self.assertEqual(check(self.directory, "en"), ["missing bottom-en-settings-ai.png"])
        # Languages without them neither expect nor compare them.
        self.assertEqual(bottom_errors(self.directory, "zh"), [])
        self.assertEqual(bottom_errors(self.directory, "en", live=True), [])

    def test_the_links_at_the_minimum_must_be_the_page_scrolled_to_them(self):
        # WO-19 R3: General's links (WO-105; they were on Modes) at the minimum size, right after its `narrow-*` picture, in German and
        # French off screen only.
        self.assertEqual(LINKS_LANGUAGES, ("de", "fr"))
        for language in ("en", "zh", "de", "fr"):
            names = inventory(language)
            links = [n for n in names if n.startswith("links-")]
            self.assertEqual(links, [f"links-{language}.png"] if language in LINKS_LANGUAGES else [], language)
            if links:
                self.assertEqual(names[names.index(f"narrow-{language}-settings-general.png") + 1], links[0])
            self.assertFalse([n for n in inventory(language, live=True) if n.startswith("links-")], language)
        with tempfile.TemporaryDirectory() as temp:
            directory = Path(temp)
            for name in expected_files("fr"):
                picture(name).save(directory / name)
            write_layout(directory, "fr")
            write_sidebar(directory, "fr")
            # A pair that differs passes, on both platforms; so does what Windows writes (inside an 860 DIP frame).
            for platform in ("macos", "windows"):
                self.assertEqual(check(directory, "fr", platform=platform), [])
            self.assertEqual(links_errors(directory, "fr"), [])
            links = directory / "links-fr.png"
            # The same picture as the page at its minimum: the capture didn't scroll.
            picture("narrow-fr-settings-general.png").save(links)
            errors = check(directory, "fr")
            self.assertEqual(len(errors), 1, errors)
            self.assertTrue(errors[0].startswith("links-fr.png: differs from narrow-fr-settings-general.png by 0.00"), errors)
            # Another size than the page at its minimum (the default size): the width check and the pair check say so.
            picture("settings-fr-settings-general.png").save(links)
            errors = check(directory, "fr", platform="windows")
            self.assertEqual(len(errors), 2, errors)
            self.assertTrue(errors[0].startswith("links-fr.png: 960 px wide, not the minimum"), errors)
            self.assertIn("not the size of narrow-fr-settings-general.png", errors[1])
            # macOS: as tall as the minimum window too.
            picture("links-fr.png", height=660).save(links)
            self.assertIn("links-fr.png: 660 px tall, not 540 ", " ".join(check(directory, "fr", platform="macos")))
            # A missing one fails, as missing (and isn't compared).
            links.unlink()
            self.assertEqual(check(directory, "fr"), ["missing links-fr.png"])
            self.assertEqual(links_errors(directory, "fr"), [])
        # Languages without them neither expect nor compare them.
        self.assertEqual(links_errors(self.directory, "en"), [])
        self.assertEqual(links_errors(self.directory, "de", live=True), [])

    def test_finding_a_setting_is_captured_and_a_landing_that_didnt_scroll_fails(self):
        # WO-22: the search and a landing, once per scenario, after the Settings pages; WO-26: in a live run too.
        for language in ("en", "zh", "de"):
            for live in (False, True):
                names = inventory(language, live=live)
                self.assertEqual(find_pictures(language, live=live), [f"search-{language}.png", f"landed-{language}.png"])
                at = names.index(f"search-{language}.png")
                self.assertEqual(names[at + 1], f"landed-{language}.png")
                self.assertTrue(names[at + 2].startswith("onboarding-"), names[at + 2])
        for platform in ("macos", "windows"):
            self.assertEqual(check(self.directory, "en", platform=platform), [])
        self.assertEqual(landed_errors(self.directory, "en"), [])
        landed = self.directory / "landed-en.png"
        # General's first screen again: the landing didn't scroll.
        picture("settings-en-settings-recording.png").save(landed)
        errors = check(self.directory, "en", platform="windows")
        self.assertEqual(len(errors), 1, errors)
        self.assertTrue(errors[0].startswith("landed-en.png: differs from settings-en-settings-recording.png by 0.00"), errors)
        # Only a highlight's worth of difference: still not scrolled. Past the threshold: scrolled.
        for rows, ok in ((4, False), (60, True)):
            image = picture("settings-en-settings-recording.png")
            image.paste((0, 0, 0), (0, 0, 960, rows))
            image.save(landed)
            self.assertEqual(check(self.directory, "en", platform="windows") == [], ok, rows)
        # Another size than General's first screen isn't the same window.
        picture("landed-en.png", width=900).save(landed)
        errors = check(self.directory, "en", platform="windows")
        self.assertEqual(len(errors), 1, errors)
        self.assertIn("not the size of settings-en-settings-recording.png", errors[0])
        picture("landed-en.png").save(landed)
        # On macOS both are 660 tall at the default size, like the pages.
        for name in ("search-en.png", "landed-en.png"):
            path = self.directory / name
            picture(name, height=700).save(path)
            errors = check(self.directory, "en", platform="macos")
            self.assertTrue(any(e.startswith(f"{name}: 700 px tall, not 660 ") for e in errors), errors)
            self.assertFalse([e for e in check(self.directory, "en", platform="windows") if "px tall" in e])
            picture(name).save(path)
        self.assertEqual(check(self.directory, "en", platform="macos"), [])
        # A missing one fails as missing, and isn't compared, in a live run too.
        landed.unlink()
        self.assertEqual(check(self.directory, "en"), ["missing landed-en.png"])
        self.assertEqual(landed_errors(self.directory, "en", live=True), [])

    def test_a_live_landing_is_compared_with_the_live_first_screen(self):
        # WO-26: the live run takes the landing from the real window and has no `bottom-*`, so it is compared with its
        # own General first screen alone.
        image = Image.new("RGB", (32, 32), "white")
        image.putpixel((4, 4), (0, 0, 0))
        image.save(self.directory / "popover-live.png")
        self.as_live()
        for page in PAGES:
            key_window(Image.open(self.directory / f"settings-en-{page}.png")).save(self.directory / f"settings-en-{page}.png")
        self.assertFalse((self.directory / "bottom-en-settings-recording.png").exists())
        self.assertEqual(check(self.directory, "en", live=True), [])
        landed = self.directory / "landed-en.png"
        # The first screen again: the landing didn't scroll.
        Image.open(self.directory / "settings-en-settings-recording.png").save(landed)
        errors = check(self.directory, "en", live=True)
        self.assertEqual(len(errors), 1, errors)
        self.assertTrue(errors[0].startswith("landed-en.png: differs from settings-en-settings-recording.png by 0.00"), errors)
        # A live picture that is missing is reported as missing (best effort, in run_snapshots), not compared.
        landed.unlink()
        self.assertEqual(check(self.directory, "en", live=True), ["missing landed-en.png"])

    def test_a_landing_that_only_scrolled_to_the_end_fails(self):
        # WO-22 should-fix 1: the row is in the middle of General, so its picture differs from the page's end too,
        # where the scenario captures the end (English and German).
        landed = self.directory / "landed-en.png"
        end = self.directory / "bottom-en-settings-recording.png"
        self.assertEqual(landed_errors(self.directory, "en"), [])
        # The page's end again: the landing only scrolled to the end.
        picture("bottom-en-settings-recording.png").save(landed)
        for platform in ("macos", "windows"):
            errors = check(self.directory, "en", platform=platform)
            self.assertEqual(len(errors), 1, errors)
            self.assertTrue(errors[0].startswith("landed-en.png: differs from bottom-en-settings-recording.png by 0.00"), errors)
        # The end with only a highlight's worth of difference: still the end. Past the threshold: somewhere else.
        for rows, ok in ((4, False), (60, True)):
            image = picture("bottom-en-settings-recording.png")
            image.paste((0, 0, 0), (0, 0, 960, rows))
            image.save(landed)
            self.assertEqual(landed_errors(self.directory, "en") == [], ok, rows)
        # No end to compare with: General's end missing (reported as missing, not compared), of another size (left to
        # bottom_errors), or not captured in the scenario (Chinese, French, a live run).
        picture("bottom-en-settings-recording.png").save(landed)
        end.unlink()
        self.assertEqual(landed_errors(self.directory, "en"), [])
        self.assertEqual(check(self.directory, "en"), ["missing bottom-en-settings-recording.png"])
        picture("bottom-en-settings-recording.png", width=900).save(end)
        self.assertEqual(landed_errors(self.directory, "en"), [])
        self.assertTrue(any(e.startswith("bottom-en-settings-recording.png:") for e in bottom_errors(self.directory, "en")))
        with tempfile.TemporaryDirectory() as temp:
            directory = Path(temp)
            for name in expected_files("fr"):
                picture(name).save(directory / name)
            write_layout(directory, "fr")
            write_sidebar(directory, "fr")
            picture("bottom-fr-settings-recording.png").save(directory / "landed-fr.png")
            picture("bottom-fr-settings-recording.png").save(directory / "bottom-fr-settings-recording.png")
            self.assertEqual(landed_errors(directory, "fr"), [])
        self.assertEqual(landed_errors(self.directory, "en", live=True), [])

    def test_both_apps_land_on_the_same_row_in_the_middle_of_recording(self):
        # WO-22 should-fix 1: the same anchor on both platforms, a row far enough down that the page has to scroll to
        # it, with rows enough after it that centring it isn't clamped at the page's end.
        swift = (ROOT / "macos/Sources/OpenTypeless/UISnapshots.swift").read_text()
        cs = (ROOT / "windows/src/OpenTypeless/UI/UISnapshots.cs").read_text()
        # macOS names the anchor once (`landedAnchor`) and lands on it off screen and live alike (WO-26).
        mac = re.search(r'static var landedAnchor: SettingsAnchor \{\s*SettingsAnchor\(page: \.recording, '
                        r'section: L\("([^"]+)", "([^"]+)"\), row: L\("([^"]+)", "([^"]+)"\)\)', swift)
        self.assertEqual(swift.count("navigation.land(on: landedAnchor)"), 2)
        win = re.search(r'window\.Land\(new SettingsAnchor\(SettingsPage\.Recording, L\("([^"]+)", "([^"]+)"\), '
                        r'L\("([^"]+)", "([^"]+)"\)\)\)', cs)
        self.assertTrue(mac and win)
        self.assertEqual(mac.groups(), win.groups())
        self.assertEqual(mac.groups(), ("麦克风", "Microphone", "输入设备", "Input device"))
        # Where the row is among Recording & text's rows, by the index both platforms share (every row that's on macOS),
        # which lists them in the page's one-column order (WO-100).
        index = (ROOT / "macos/Sources/TypelessCore/SettingsIndex.swift").read_text()
        rows = re.findall(r'row\("settings/recording", \("[^"]+", "([^"]+)"\), \("[^"]+", "([^"]+)"\), "[^"]*", \.(?:both|macOS)\)',
                          index)
        at = rows.index((mac[2], mac[4]))
        # Six rows at least before it, a screenful at the size it's taken, and after it (WO-115's row in While recording,
        # after it, made 14 rows, and WO-169's Live preview, after it too, 15: Input device is the 7th of them).
        self.assertGreaterEqual(at, 6, "the row is on the page's first screen or near it")
        self.assertGreaterEqual(len(rows) - at - 1, 6, "the row is so near the end that centring it is clamped")

    def test_the_column_rule_holds_at_the_size_the_app_opens_at(self):
        # WO-101: balanced two-column pages and one-column single pages pass; a two-column page 2.5× off, one in one
        # column, a single page in two, a page missing from layout.txt and no layout.txt at all fail.
        self.assertEqual(layout_errors(self.directory, "en"), [])
        self.assertEqual(set(TWO_COLUMN_PAGES) | set(SINGLE_PAGES) | set(PAIRED_PAGES) | {"home", "modes", "history"}, set(PAGES))
        lines = ([f"default-en-{page}.png\ttwoColumn\t600\t500" for page in TWO_COLUMN_PAGES + PAIRED_PAGES]
                 + [f"default-en-{page}.png\tsingle\t900\t0" for page in SINGLE_PAGES])
        lines[0] = "default-en-settings-recording.png\ttwoColumn\t1000\t400"
        write_layout(self.directory, "en", lines)
        self.assertEqual(layout_errors(self.directory, "en"), [])
        lines[0] = "default-en-settings-recording.png\ttwoColumn\t1300\t500"
        write_layout(self.directory, "en", lines)
        errors = layout_errors(self.directory, "en")
        self.assertEqual(len(errors), 1, errors)
        self.assertTrue(errors[0].startswith("default-en-settings-recording.png: its columns are 1300 and 500 tall, 2.6× apart"), errors)
        self.assertIn(errors[0], check(self.directory, "en"))
        lines[0] = "default-en-settings-recording.png	twoColumn	0	0"
        lines[-1] = "default-en-apps.png	single	700	600"
        write_layout(self.directory, "en", lines)
        errors = layout_errors(self.directory, "en")
        self.assertEqual(len(errors), 2, errors)
        self.assertIn("a two-column page in one column", errors[0])
        self.assertIn("default-en-apps.png: a single page laid out in two columns", errors[1])
        write_layout(self.directory, "en", lines[1:-1] + ["default-en-apps.png\ttwoColumn\t600\t500"])
        errors = layout_errors(self.directory, "en")
        self.assertEqual(errors, ["layout.txt: no line for default-en-settings-recording.png",
                                  "default-en-apps.png: layout.txt says twoColumn, but the page is single"])
        # Another language's lines don't count for this one; a live run writes none and isn't asked.
        write_layout(self.directory, "de")
        self.assertEqual(len(layout_errors(self.directory, "en")), len(TWO_COLUMN_PAGES + SINGLE_PAGES + PAIRED_PAGES))
        (self.directory / LAYOUT_FILE).unlink()
        self.assertEqual(layout_errors(self.directory, "en"),
                         ["missing layout.txt: the snapshot run writes each settings page's columns there (WO-101)"])
        self.assertEqual(layout_errors(self.directory, "en", live=True), [])

    def test_the_sidebar_fits_over_its_footer_at_every_size(self):
        # WO-103: every picture's last row over the status chip passes, even touching it; one row under it, one not
        # drawn, a page's narrow picture missing and no sidebar.txt at all fail. A live run writes none.
        self.assertEqual(sidebar_errors(self.directory, "en"), [])
        lines = [f"{size}-en-{page}.png\t449\t459" for size in ("default", "narrow") for page in PAGES]
        lines.append("search-en.png\t459\t459")
        write_sidebar(self.directory, "en", lines)
        self.assertEqual(sidebar_errors(self.directory, "en"), [])
        lines[-1] = "search-en.png\t460\t459"
        lines[len(PAGES)] = f"narrow-en-{PAGES[0]}.png\tnone\t459"
        write_sidebar(self.directory, "en", lines)
        errors = sidebar_errors(self.directory, "en")
        self.assertEqual(len(errors), 2, errors)
        self.assertTrue(errors[0].startswith(f"narrow-en-{PAGES[0]}.png: the sidebar's last row wasn't drawn"), errors)
        self.assertTrue(errors[1].startswith("search-en.png: the sidebar's last row ends at 460, under its foot "
                                             "at 459"), errors)
        self.assertIn(errors[1], check(self.directory, "en"))
        write_sidebar(self.directory, "en", [line for line in lines if not line.startswith("narrow-en-settings-general.png")])
        self.assertIn("sidebar.txt: no line for narrow-en-settings-general.png", sidebar_errors(self.directory, "en"))
        (self.directory / SIDEBAR_FILE).unlink()
        self.assertEqual(sidebar_errors(self.directory, "en"),
                         ["missing sidebar.txt: the snapshot run writes where the sidebar's last row and its footer are "
                          "(WO-103)"])
        self.assertEqual(sidebar_errors(self.directory, "en", live=True), [])
        # Both apps write it, measured from probes on the sidebar's last row and its footer.
        swift = (ROOT / "macos/Sources/OpenTypeless/UISnapshots.swift").read_text()
        cs = (ROOT / "windows/src/OpenTypeless/UI/UISnapshots.cs").read_text()
        self.assertIn('"sidebar.txt"', swift)
        self.assertIn('"sidebar.txt"', cs)
        window = (ROOT / "macos/Sources/OpenTypeless/SettingsWindow.swift").read_text()
        self.assertIn("SidebarProbe(part: .lastRow)", window)
        self.assertIn("SidebarProbe(part: .footer)", window)

    def test_the_old_page_names_still_land_and_the_readme_keeps_its_picture(self):
        # WO-100: every old page name maps to a page both apps have; the live run also writes the README's
        # `opening-<lang>-models.png` (AI providers), and only the live run.
        cases = json.loads((ROOT / "testdata/settings-page-cases.json").read_text(encoding="utf-8"))
        self.assertEqual(cases["pages"], ["home", "history", "modes", "words", "words/you", "apps", "settings/general",
                                          "settings/recording", "settings/ai"])
        self.assertEqual({page.replace("/", "-") for page in cases["pages"]}, set(PAGES))
        for old, new in check_snapshots.BASELINE_RENAMES.items():
            self.assertTrue(set(new) <= set(PAGES), old)
        self.assertIn("opening-en-models.png", expected_files("en", live=True))
        self.assertNotIn("opening-en-models.png", expected_files("en"))

    def test_no_sound_capsule_is_pictured_by_both_apps(self):
        # WO-59: the capsule's "No sound from … · Change" line, after the other capsule pictures, in every language.
        for language in ("en", "zh", "de"):
            names = inventory(language)
            self.assertIn("hud-nosound.png", names)
            self.assertEqual(names.index("hud-nosound.png"), names.index("hud-top.png") + 1)
        for path in ("macos/Sources/OpenTypeless/UISnapshots.swift", "windows/src/OpenTypeless/UI/UISnapshots.cs"):
            text = (ROOT / path).read_text()
            self.assertIn('"hud-nosound"', text, path)
            self.assertGreater(text.index('"hud-nosound"'), text.index('"hud-top"'), path)

    def test_custom_modes_are_pictured_by_both_apps(self):
        # WO-125, WO-216: the speaker's own modes in Modes in every language, the list beside a mode's pane at the size the
        # window opens at, each alone at the minimum, English with its model's picker (WO-171) and six
        # modes; the capsule's badge; History's chip and its list at the minimum in en-light-used. Both apps take them with
        # the same sample modes.
        for language in ("en", "zh", "de", "fr"):
            names = inventory(language)
            self.assertIn(f"modes-own-{language}.png", names)
            self.assertIn(f"narrow-{language}-modes-list.png", names)
            self.assertIn(f"narrow-{language}-modes-own.png", names)
            self.assertEqual("modes-mode-model-picker-en.png" in names, language == "en")
            self.assertIn("hud-custom.png", names)
            self.assertIn("hud-mode.png", names)
            self.assertEqual("modes-custom-modes-full-en.png" in names, language == "en")
        self.assertTrue({"history-custom-en.png", "narrow-en-history-list.png"} <= expected_files("en", used=True))
        self.assertFalse({"history-custom-en.png", "narrow-en-history-list.png"} & expected_files("en"))
        for path in ("macos/Sources/OpenTypeless/UISnapshots.swift", "windows/src/OpenTypeless/UI/UISnapshots.cs"):
            text = (ROOT / path).read_text()
            for name in ('"hud-custom"', '"hud-mode"', "modes-own-", "-modes-list.png", "-modes-own.png",
                         "modes-mode-model-picker-",
                         "modes-custom-modes-full-", "history-custom-", "-history-list.png", '"Email reply"',
                         '"Notes de réunion"', '"Förmliche E-Mail-Antwort"'):
                self.assertIn(name, text, path)

    def test_a_trial_is_pictured_by_both_apps(self):
        # WO-178: "Try it" with a made-up result, in a mode's stage in English, at the minimum in German; on Dictate's page
        # in its own picture (WO-194).
        self.assertIn("modes-try-en.png", inventory("en"))
        self.assertIn("narrow-de-modes-try.png", inventory("de"))
        for language, live in (("fr", False), ("zh", False), ("en", True)):
            self.assertFalse([name for name in inventory(language, live=live) if "-try-" in name or "-try." in name], language)
        for path in ("macos/Sources/OpenTypeless/UISnapshots.swift", "windows/src/OpenTypeless/UI/UISnapshots.cs"):
            text = (ROOT / path).read_text()
            for name in ("modes-try-", "-modes-try.png"):
                self.assertIn(name, text, path)

    def test_a_trial_goes_nowhere_but_its_page(self):
        # WO-178: neither app's trial touches History, the clipboard, another app, the capsule or the log, and both count
        # what it costs. The app's own code isn't in either test suite, so it's read here; how the requests are counted is
        # tested in the cores (CustomModeRunTests).
        for path, start, end, counts in (
                ("macos/Sources/OpenTypeless/SessionController.swift", "    func trial(", "    // MARK: - Links", "countRedo("),
                ("windows/src/OpenTypeless/Session/SessionController.Automation.cs", "Task<TrialOutcome> Try(",
                 "    // MARK: - Links", "CountRedo(")):
            text = (ROOT / path).read_text()
            body = text[text.index(start):]
            body = body[:body.index(end)]
            self.assertIn(counts, body, path)
            for word in ("history", "TextInserter", "clipboard", "pasteboard", "hud", "note(", "AppLog", "snippet", "context:"):
                self.assertNotIn(word.lower(), body.lower(), f"{path}: {word}")
        # WO-187: the page's Copy is the one thing that puts a result on the clipboard, and only when it's pressed.
        for path, copy in (
                ("macos/Sources/OpenTypeless/TryIt.swift",
                 "        Button {\n            TextInserter.copyToClipboard(self.text)\n"),
                ("windows/src/OpenTypeless/UI/TryIt.cs",
                 "        link.Click += async (_, _) =>\n        {\n            TextInserter.CopyToClipboard(_answer);\n")):
            text = (ROOT / path).read_text()
            self.assertEqual(text.count(copy), 1, f"{path}: Copy's press")
            text = text.replace(copy, "")
            for word in ("AppLog", "NSPasteboard", "TextInserter", "Clipboard.Set", "print(", ".update(", "HistoryStore.Shared.Update"):
                self.assertNotIn(word, text, path)

    def test_redone_record_and_apps_mode_are_pictured_by_both_apps(self):
        # WO-146: History on a record redone twice with its earlier versions open, and Apps with a mode chosen in the
        # open fold, in en-light-used only, from both apps; the redone record's versions are in the ink check.
        names = inventory("en", used=True)
        self.assertIn("history-redone-en.png", names)
        self.assertIn("apps-mode-en.png", names)
        # Listed with their pages: the redone record after History's custom-mode pictures, the fold with the Apps page's.
        self.assertEqual(names.index("history-redone-en.png"), names.index("narrow-en-history-list.png") + 1)
        self.assertLess(names.index("wide-en-apps.png"), names.index("apps-mode-en.png"))
        # WO-173: then the page with every app closed.
        self.assertEqual(names.index("apps-closed-en.png"), names.index("apps-mode-en.png") + 1)
        for language in ("zh", "de"):
            self.assertFalse({f"history-redone-{language}.png", f"apps-mode-{language}.png"} & expected_files(language, used=True))
        self.assertFalse({"history-redone-en.png", "apps-mode-en.png", "apps-closed-en.png"} & expected_files("en"))
        self.assertFalse({"history-redone-en.png", "apps-mode-en.png"} & expected_files("en", live=True, used=True))
        self.assertIn("history-redone-en.png", check_snapshots.INK_TEXTS)
        for path in ("macos/Sources/OpenTypeless/UISnapshots.swift", "windows/src/OpenTypeless/UI/UISnapshots.cs"):
            text = (ROOT / path).read_text()
            for name in ("history-redone-", "apps-mode-", "apps-closed-", "earlierVersions" if path.endswith(".swift") else "EarlierVersions"):
                self.assertIn(name, text, path)
        # The redone record at another size than History's wide window fails.
        for name in expected_files("en", used=True):
            picture(name).save(self.directory / name)
        self.assertEqual(check(self.directory, "en", used=True), [])
        picture("history-redone-en.png", width=960, height=660).save(self.directory / "history-redone-en.png")
        self.assertIn("history-redone-en.png: 960×660", " ".join(check(self.directory, "en", used=True)))

    def test_mode_context_is_pictured_by_both_apps(self):
        # WO-156: a mode's editor with its Context row (Selected text) in view, in en-light-used only, from both apps,
        # with that row in the ink check.
        name = "modes-custom-mode-context-en.png"
        self.assertIn(name, inventory("en", used=True))
        for language in ("zh", "de"):
            self.assertNotIn(f"modes-custom-mode-context-{language}.png", expected_files(language, used=True))
        self.assertNotIn(name, expected_files("en"))
        self.assertNotIn(name, expected_files("en", live=True, used=True))
        self.assertEqual([start for _, start in check_snapshots.INK_TEXTS[name]],
                         [check_snapshots.SAMPLE_INSTRUCTION, "Selected text", "Same as clean-up"])
        for path in ("macos/Sources/OpenTypeless/UISnapshots.swift", "windows/src/OpenTypeless/UI/UISnapshots.cs"):
            self.assertIn("modes-custom-mode-context-", (ROOT / path).read_text(), path)

    def test_new_modes_chooser_is_pictured_by_both_apps(self):
        # WO-188: Modes with New mode's chooser open, in en-light-used only, right after the mode with its context.
        names = inventory("en", used=True)
        self.assertEqual(names[names.index("modes-custom-mode-context-en.png") + 1], "modes-new-en.png")
        for language in ("zh", "de"):
            self.assertNotIn(f"modes-new-{language}.png", expected_files(language, used=True))
        self.assertNotIn("modes-new-mode-en.png", expected_files("en"))
        for path in ("macos/Sources/OpenTypeless/UISnapshots.swift", "windows/src/OpenTypeless/UI/UISnapshots.cs"):
            self.assertIn("modes-new-", (ROOT / path).read_text(), path)

    def test_a_modes_examples_are_pictured_by_both_apps(self):
        # WO-195: a mode's editor scrolled to its examples, in en-light-used only, right after New mode's chooser.
        names = inventory("en", used=True)
        self.assertEqual(names[names.index("modes-new-en.png") + 1], "modes-mode-examples-en.png")
        for language in ("zh", "de"):
            self.assertNotIn(f"modes-mode-examples-{language}.png", expected_files(language, used=True))
        self.assertNotIn("modes-mode-examples-en.png", expected_files("en"))
        for path in ("macos/Sources/OpenTypeless/UISnapshots.swift", "windows/src/OpenTypeless/UI/UISnapshots.cs"):
            self.assertIn("modes-mode-examples-", (ROOT / path).read_text(), path)

    def test_the_modes_pages_are_pictured_by_both_apps(self):
        # WO-194, WO-216: Dictate's, Ask's, Edit selection's and Translate's panes and the keys, and in German Dictate's, Ask's and
        # the keys there and at the minimum, in en-light-used only, right after a mode's examples; the pictures of what they replace are gone.
        names = inventory("en", used=True)
        pages = ["modes-dictate-en.png", "modes-ask-en.png", "modes-edit-en.png", "modes-translate-en.png", "modes-keys-en.png",
                 "modes-dictate-de.png", "modes-ask-de.png", "modes-keys-de.png", "narrow-de-modes-dictate.png", "narrow-de-modes-ask.png",
                 "narrow-de-modes-keys.png"]
        start = names.index("modes-mode-examples-en.png") + 1
        self.assertEqual(names[start:start + len(pages)], pages)
        self.assertFalse(set(pages) & expected_files("en"))
        for language in ("zh", "de"):
            self.assertFalse(set(pages) & expected_files(language, used=True))
        for name in pages:
            self.assertEqual(check_snapshots.picture_scope(name), "modes", name)
        for path in ("macos/Sources/OpenTypeless/UISnapshots.swift", "windows/src/OpenTypeless/UI/UISnapshots.cs"):
            text = (ROOT / path).read_text()
            for name in pages:
                self.assertIn(name.removesuffix(".png"), text, path)
            for name in ("modes-modes-open", "style-try"):
                self.assertNotIn(name, text, path)

    def test_homes_offer_to_teach_a_mode_is_pictured_by_both_apps(self):
        # WO-210: Home with "Teach a mode", in English and at the minimum in German, in en-light-used only. And after an
        # update that installed by itself (4.13).
        pages = ["default-en-home-teach.png", "narrow-de-home-teach.png", "default-en-home-updated.png", "narrow-de-home-updated.png"]
        self.assertTrue(set(pages) <= expected_files("en", used=True))
        self.assertFalse(set(pages) & expected_files("en"))
        self.assertFalse(set(pages) & expected_files("de", used=True))
        for name in pages:
            self.assertEqual(check_snapshots.picture_scope(name), "home", name)
            for path in ("macos/Sources/OpenTypeless/UISnapshots.swift", "windows/src/OpenTypeless/UI/UISnapshots.cs"):
                self.assertIn(name, (ROOT / path).read_text(), path)
        for name in check_snapshots.HOME_UPDATED_PICTURES[2:]:
            self.assertIn(name, expected_files("en", used=True))
            self.assertEqual(check_snapshots.picture_scope(name), "settings-general", name)

    def test_a_websites_settings_are_pictured_by_both_apps(self):
        # WO-209: Apps with a website open, and Add website's field with an error, in en-light-used only, after the page
        # with every app closed.
        pages = ["apps-website-en.png", "apps-website-error-en.png"]
        names = inventory("en", used=True)
        after = names.index("apps-closed-en.png") + 1
        self.assertEqual(names[after:after + 2], pages)
        self.assertFalse(set(pages) & expected_files("en"))
        self.assertFalse(set(pages) & expected_files("en", live=True, used=True))
        self.assertFalse({"apps-website-de.png", "apps-website-error-de.png"} & expected_files("de", used=True))
        for name in pages:
            self.assertEqual(check_snapshots.picture_scope(name), "apps", name)
        for path in ("macos/Sources/OpenTypeless/UISnapshots.swift", "windows/src/OpenTypeless/UI/UISnapshots.cs"):
            text = (ROOT / path).read_text()
            self.assertIn('"apps-website', text, path)
            self.assertIn('"apps-website-error', text, path)

    def test_finishing_capsule_is_pictured_by_both_apps(self):
        # WO-115: the capsule's last second of a hands-free pause (the ring round ↑ and "Finishing…"), in every
        # language, en and de included; both apps take it after "No sound".
        for language in ("en", "zh", "de"):
            self.assertIn("hud-finishing.png", inventory(language))
        for path in ("macos/Sources/OpenTypeless/UISnapshots.swift", "windows/src/OpenTypeless/UI/UISnapshots.cs"):
            text = (ROOT / path).read_text()
            self.assertIn('"hud-finishing"', text, path)
            self.assertGreater(text.index('"hud-finishing"'), text.index('"hud-nosound"'), path)

    def test_minute_before_the_longest_recording_is_pictured_by_both_apps(self):
        for language in ("en", "zh", "de"):
            self.assertIn("hud-ends-soon.png", inventory(language))
        for path in ("macos/Sources/OpenTypeless/UISnapshots.swift", "windows/src/OpenTypeless/UI/UISnapshots.cs"):
            self.assertIn('"hud-ends-soon"', (ROOT / path).read_text(), path)

    def test_answer_card_is_pictured_by_both_apps(self):
        # WO-75: a question's answer card, after the capsule's pictures, in every language, with made-up text.
        for language in ("en", "zh", "de"):
            names = inventory(language)
            self.assertEqual(names.index("hud-answer.png"), names.index("hud-nosound.png") + 1)
        for path in ("macos/Sources/OpenTypeless/UISnapshots.swift", "windows/src/OpenTypeless/UI/UISnapshots.cs"):
            text = (ROOT / path).read_text()
            self.assertIn('"hud-answer', text, path)
            self.assertGreater(text.index('"hud-answer'), text.index('"hud-nosound"'), path)

    def test_inventory_matches_both_apps(self):
        swift = (ROOT / "macos/Sources/OpenTypeless/SettingsWindow.swift").read_text()
        cs = (ROOT / "windows/src/OpenTypeless/UI/SettingsPage.cs").read_text()
        # A tab's raw value is written out ("settings/ai"), with a "-" in its pictures' names.
        cases = re.search(r"enum SettingsPage[^\{]+\{\s*case ([^\n]+)", swift)[1].replace(" ", "").split(",")
        self.assertEqual({case.split("=")[-1].strip('"').replace("/", "-") for case in cases}, set(PAGES))
        names = re.search(r"enum SettingsPage\s*\{([^}]+)", cs)[1].replace(" ", "").split(",")
        raw = dict(re.findall(r'SettingsPage\.(\w+) => "([^"]+)"', cs[cs.index("string RawValue(this SettingsPage"):cs.index("string PictureName(")]))
        self.assertEqual({raw.get(name, name.lower()).replace("/", "-") for name in names}, set(PAGES))
        self.assertIn('rawValue.replacingOccurrences(of: "/", with: "-")', swift)
        self.assertIn("page.RawValue().Replace('/', '-')", cs)
        for path, pattern in (
            ("macos/Sources/OpenTypeless/Onboarding.swift", r"enum OnboardingStep[^\{]+\{\s*case ([^\n]+)"),
            ("windows/src/OpenTypeless/UI/OnboardingWindow.cs", r"enum OnboardingStep\s*\{([^}]+)"),
        ):
            self.assertEqual(len(re.search(pattern, (ROOT / path).read_text())[1].split(",")), 4)
        for path in ("macos/Sources/OpenTypeless/UISnapshots.swift", "windows/src/OpenTypeless/UI/UISnapshots.cs"):
            states = set(re.findall(r'"(hud-[a-z]+(?:-[a-z]+)*)"', (ROOT / path).read_text()))
            self.assertEqual({state + ".png" for state in states}, {name for name in expected_files("en") if name.startswith("hud-")})
        # Both apps write the panel's three states, at rest first, as the inventory lists them.
        names = inventory("en")
        at = names.index("popover-en.png")
        self.assertEqual(names[at:at + 3], ["popover-en.png", "popover-en-recording.png", "popover-en-processing.png"])
        for path in ("macos/Sources/OpenTypeless/UISnapshots.swift", "windows/src/OpenTypeless/UI/UISnapshots.cs"):
            text = (ROOT / path).read_text()
            for state in ("recording", "processing"):
                self.assertIn(f'"{state}"', text, f"{path}: popover-{{language}}-{state}.png")
            self.assertRegex(text, r"popover-\\\(language\.rawValue\)-\\\(name\)\.png|popover-\{language\.RawValue\(\)\}-\{name\}\.png")
        # Both apps go through the sizes the check expects, wide, default and minimum, with the names it expects.
        swift = (ROOT / "macos/Sources/OpenTypeless/UISnapshots.swift").read_text()
        for name, size in (("settingsWide", "1600, height: 1000"), ("settingsDefault", "960, height: 660"),
                           ("settingsMinimum", "860, height: 540")):
            self.assertIn(f"static let {name} = NSSize(width: {size})", swift)
        self.assertIn('"wide-" + name', swift)
        self.assertIn('"narrow-" + name', swift)
        cs = (ROOT / "windows/src/OpenTypeless/UI/UISnapshots.cs").read_text()
        self.assertIn('[("wide", 1600, 1000), ("default", 1180, 760), ("settings", 960, 660), ("narrow", 860, 540)]', cs)
        # WO-55: the size the app opens at, from the app's own constant, between wide and the one-column size.
        self.assertIn("static let settingsOpening = SettingsWindowSize.opening", swift)
        self.assertIn("static let opening = NSSize(width: 1180, height: 760)",
                      (ROOT / "macos/Sources/OpenTypeless/SettingsWindow.swift").read_text())
        self.assertIn('WindowHelpers.SizeToWorkArea(this, Hwnd, 1180, 760, 860, 540);',
                      (ROOT / "windows/src/OpenTypeless/UI/SettingsWindow.xaml.cs").read_text())
        self.assertIn('"default-" + name', swift)
        # Both apps scroll the same pages to their end, with `--bottom`, named as the inventory names them.
        mac_pages = re.search(r"static let bottomPages: \[SettingsPage\] = \[([^\]]+)\]", swift)[1]
        bottom = {page.split("-")[-1] for page in BOTTOM_PAGES}
        self.assertEqual({page.strip().lstrip(".") for page in mac_pages.split(",")}, bottom)
        win_pages = re.search(r"BottomPages =\s*\[([^\]]+)\]", cs)[1]
        self.assertEqual({page.strip().removeprefix("SettingsPage.").lower() for page in win_pages.split(",")},
                         bottom)
        for text in (swift, cs):
            self.assertIn('"--bottom"', text)
        self.assertIn('"bottom-" + name', swift)
        self.assertIn('$"bottom-{name}.png"', cs)
        # Both apps capture the links with `--links`, named as the inventory names them.
        for text in (swift, cs):
            self.assertIn('"--links"', text)
        self.assertIn('"links-\\(language.rawValue).png"', swift)
        self.assertIn('$"links-{language.RawValue()}.png"', cs)
        # Both apps write the search and the landing, named as the inventory names them.
        for prefix in ("search", "landed"):
            self.assertIn(f'"{prefix}-\\(language.rawValue).png"', swift)
            self.assertIn(f'$"{prefix}-{{language.RawValue()}}.png"', cs)
        # Round 9 (WO-42): both apps write Models with clean-up on a provider that has no key, the same provider, and
        # put the setting back.
        self.assertIn('"warning-\\(language.rawValue)-settings-ai.png"', swift)
        self.assertIn('$"warning-{language.RawValue()}-settings-ai.png"', cs)
        # WO-101: both apps write layout.txt from the page's declared layout, with the names check_snapshots.py reads.
        for text in (swift, cs):
            self.assertIn('"layout.txt"', text)
            self.assertIn('"twoColumn"', text)
            self.assertIn('"single"', text)
        # WO-100: both apps declare the layouts the check knows, and the live run keeps the README's old picture name.
        def declared(text, pattern):
            return {page.lower() for page in re.findall(r"\.(\w+)", re.search(pattern, text)[1])}

        def named(*pages):
            return {page.split("-")[-1] for page in pages}

        mac = (ROOT / "macos/Sources/OpenTypeless/SettingsWindow.swift").read_text(encoding="utf-8")
        windows = (ROOT / "windows/src/OpenTypeless/UI/SettingsPage.cs").read_text(encoding="utf-8")
        self.assertEqual(declared(mac, r"case ([^:]+): return \.twoColumn"), named(*TWO_COLUMN_PAGES))
        self.assertEqual(declared(mac, r"case ([^:]+): return \.single"), named(*SINGLE_PAGES, *PAIRED_PAGES))
        self.assertEqual(declared(windows, r"\n +(SettingsPage[^=\n]+) => PageLayout\.TwoColumn"), named(*TWO_COLUMN_PAGES, *PAIRED_PAGES))
        self.assertIn('static let readmeAliases: [SettingsPage: String] = [.ai: "models"]', swift)
        self.assertIn("static let warningProvider = ProviderID.groq", swift)
        self.assertIn("private const ProviderId WarningProvider = ProviderId.Groq;", cs)
        self.assertIn("settings.polishProvider = provider", swift)
        self.assertIn("settings.PolishProvider = provider;", cs)
        # The live run's Home and History at the other sizes, the pages check_snapshots.py expects.
        live_pages = re.search(r"static let liveResizedPages: \[SettingsPage\] = \[([^\]]+)\]", swift)[1]
        self.assertEqual({page.strip().lstrip(".") for page in live_pages.split(",")}, {"home", "history"})
        # "Apps with one app expanded" is the Apps page's own picture: both apps' Apps page opens the first sample
        # profile in the snapshots.
        for path, pattern in (("macos/Sources/OpenTypeless/AppsPage.swift", r"UISnapshots\.active \? settings\.appProfiles\.first\?\.id"),
                              ("windows/src/OpenTypeless/UI/Pages/AppsPage.cs", r"UISnapshots\.Active && _settings\.AppProfiles\.FirstOrDefault\(\)")):
            self.assertRegex((ROOT / path).read_text(), pattern, path)


class GateChecks(unittest.TestCase):
    def setUp(self):
        self.needs = {name: {"result": "success"} for name in ("changes", "quality", "pipeline", "macos", "windows")}
        self.needs["changes"]["outputs"] = {"macos": "true", "windows": "true"}

    def test_all_required_jobs_pass(self):
        self.assertEqual(failures(self.needs), [])

    def test_required_skipped_failed_cancelled_and_missing_jobs_fail(self):
        for job in self.needs:
            for result in ("skipped", "failure", "cancelled", "abandoned", None):
                needs = copy.deepcopy(self.needs)
                needs[job]["result"] = result
                self.assertTrue(failures(needs), (job, result))

    def test_docs_only_and_single_platform_changes_pass(self):
        for platforms in (("macos", "windows"), ("windows",), ("macos",)):
            needs = copy.deepcopy(self.needs)
            for platform in platforms:
                needs["changes"]["outputs"][platform] = "false"
                needs[platform]["result"] = "skipped"
                if platform == "windows":
                    needs["pipeline"]["result"] = "skipped"
            self.assertEqual(failures(needs), [])

    def test_absent_filter_output_fails(self):
        self.needs["changes"]["outputs"] = {}
        self.assertTrue(failures(self.needs))

    def test_only_the_macos_build_may_be_looked_into(self):
        for result in ("abandoned", "cancelled", "failure"):
            self.needs["macos"]["result"] = result
            self.assertTrue(only_macos_failed(self.needs))
        self.needs["macos"]["result"] = "skipped"
        self.assertFalse(only_macos_failed(self.needs))
        for other in ("changes", "quality", "pipeline", "windows"):
            needs = copy.deepcopy(self.needs)
            needs["macos"]["result"] = "cancelled"
            needs[other]["result"] = "failure"
            self.assertFalse(only_macos_failed(needs), other)

    def test_an_arm64_mac_that_never_came_is_the_only_exception(self):
        # The jobs and the message are GitHub's own, from run 51192196589 (then one job for each Mac).
        unclaimed = "The job was not acquired by Runner of type hosted even after multiple attempts"
        never = {"status": "completed", "conclusion": "cancelled", "steps": [], "runner_name": ""}
        passed = {"status": "completed", "conclusion": "success", "steps": [{"name": "Test with coverage"}],
                  "runner_name": "GitHub Actions 1"}
        test, build = ({"id": 1, "name": name, **never} for name in check_gate.ARM64)
        intel = [{"id": 2, "name": name, **passed} for name in check_gate.INTEL]
        windows = {"id": 3, "name": "Windows / Build (arm64)", "status": "completed", "conclusion": "success"}

        def passes(jobs, message=unclaimed):
            return arm64_got_no_runner(jobs, lambda job: [message, "longer queue times"] if job["id"] == 1 else [])

        self.assertTrue(passes([test, build, *intel, windows]))
        # One of the two got a runner, and passed.
        self.assertTrue(passes([{**test, **passed}, build, *intel]))
        self.assertTrue(passes([test, {**build, **passed}, *intel]))
        # Nothing is missing: whatever failed, it isn't this.
        self.assertFalse(passes([{**test, **passed}, {**build, **passed}, *intel]))
        # Cancelled by hand or by a newer push: no such message.
        self.assertFalse(passes([test, build, *intel, windows], "The run was canceled by @someone."))
        # It ran, and failed or was cut off.
        ran = {"conclusion": "failure", "runner_name": "GitHub Actions 2", "steps": [{"name": "Test with coverage"}]}
        self.assertFalse(passes([{**test, **ran}, build, *intel]))
        self.assertFalse(passes([test, {**build, "status": "queued", "conclusion": None}, *intel]))
        # The Intel Mac has to have passed, and all have to be there under the names the gate knows: a pull request's quick
        # run has no Intel Mac, so nothing stands in for the arm64 one.
        self.assertFalse(passes([test, build, intel[0], {**intel[1], "conclusion": "failure"}]))
        self.assertFalse(passes([test, build]))
        self.assertFalse(passes([test, {**build, "name": "macOS / Build (arm64e)"}, *intel]))
        workflow = (ROOT / ".github/workflows/macos.yml").read_text()
        self.assertIn("name: Test (${{ matrix.arch }})", workflow)
        self.assertIn("name: Build (${{ matrix.arch }})", workflow)


class QuickChecks(unittest.TestCase):
    """A pull request and a push to main run the quick half of both builds; the night and a release run it all."""

    def test_the_night_runs_everything(self):
        ci = (ROOT / ".github/workflows/ci.yml").read_text(encoding="utf-8")
        full = "full: ${{ github.event_name == 'schedule' || github.event_name == 'workflow_dispatch' }}"
        self.assertEqual(2, ci.count(full))
        self.assertNotIn("full:", (ROOT / ".github/workflows/release.yml").read_text(encoding="utf-8"))
        for name, jobs, one in (("macos", 2, "arm64"), ("windows", 1, "x64")):
            workflow = (ROOT / f".github/workflows/{name}.yml").read_text(encoding="utf-8")
            # A release, and a run by hand, say nothing and get everything.
            self.assertEqual(2, workflow.count("type: boolean\n        default: true\n"), name)
            matrices = re.findall(r"arch: \$\{\{ fromJSON\(inputs\.full && '(.*?)' \|\| '(.*?)'\) \}\}", workflow)
            self.assertEqual(jobs, len(matrices), name)
            for full, quick in matrices:
                self.assertEqual({"arm64", "x64"}, set(json.loads(full)))
                self.assertEqual([one], json.loads(quick))
            self.assertIn("--ink-gate ${{ !inputs.full && '--quick' ||", workflow)

    def test_the_night_makes_up_for_the_day(self):
        ci = (ROOT / ".github/workflows/ci.yml").read_text(encoding="utf-8")
        # A merge cancels the run of the merge before it, never the night's.
        self.assertIn("group: ci-${{ github.event_name }}-${{ github.ref }}", ci)
        # What changed is counted from the last full run that passed, not from the push before: #154 changed the macOS app, its
        # run was cancelled by #163, which changed the README, and main was green with an app that no full run had seen.
        changes = ci.split("\n  changes:\n")[1].split("\n  macos:\n")[0]
        self.assertIn("base: ${{ steps.night.outputs.sha }}", changes)
        self.assertIn("actions: read", changes)
        for app in ("macos", "windows"):
            self.assertIn(f"{app}: ${{{{ steps.filter.outputs.{app} == 'true' || steps.night.outputs.all == 'true' }}}}", changes)
        # A push has a third of the pictures: it doesn't put them in the place of main's, which pull requests don't push out.
        screenshots = ci.split("\n  screenshots:\n")[1].split("\n  readme:\n")[0]
        self.assertIn("github.event_name != 'push' && github.ref == 'refs/heads/main'", screenshots)
        self.assertIn('if [ "$dir" = main ]; then continue; fi', screenshots)

    def test_the_quick_scenarios_are_some_of_all(self):
        quick, every = run_snapshots.scenarios(quick=True), run_snapshots.scenarios()
        self.assertEqual(list(run_snapshots.QUICK), [name for name, *_ in quick if name in run_snapshots.QUICK])
        self.assertEqual(len(run_snapshots.QUICK), len(quick))
        self.assertTrue(all(run in every for run in quick))
        # Both themes, and the app both new and in use.
        self.assertEqual({"light", "dark"}, {theme for _, _, theme, *_ in quick})
        self.assertEqual({True, False}, {seeded for _, _, _, seeded, _ in quick})
        text = run_snapshots.report([], [], False, quick=True)
        self.assertIn("Quick, as for a pull request: en-light, zh-dark, de-light", text)
        self.assertIn("3 scenarios", text)


class CutGateChecks(unittest.TestCase):
    """WO-91: a text cut off, or broken inside a word, that the previous run's pictures didn't have fails CI."""

    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.now = Path(self.temp.name) / "now"
        self.before = Path(self.temp.name) / "before"
        self.now.mkdir()
        self.before.mkdir()

    @staticmethod
    def write(directory, trimmed=(), breaks=()):
        (directory / "trimmed.txt").write_text("".join("\t".join(line) + "\n" for line in trimmed), encoding="utf-8")
        (directory / "wordbreaks.txt").write_text("".join("\t".join(line) + "\n" for line in breaks), encoding="utf-8")

    def test_a_new_trim_fails_naming_the_picture_and_the_text(self):
        old = ("scratchpad-en.png", "Send the weekly update")
        self.write(self.before, trimmed=[old, ("wide-en-history.png", "Weekly sync notes.", "expected")])
        self.write(self.now, trimmed=[old, ("default-de-shortcut.png", "Halte gedrückt und stell eine Frage"),
                                      ("wide-en-history.png", "A new preview, meant to be cut", "expected")])
        errors = check_snapshots.new_cut_errors(self.now, self.before, allowed=[])
        self.assertEqual(len(errors), 1, errors)
        self.assertTrue(errors[0].startswith("default-de-shortcut.png: new text cut off"), errors)
        self.assertIn("Halte gedrückt und stell eine Frage", errors[0])
        # The same cut in the baseline passes; one gone since passes too.
        self.write(self.now, trimmed=[])
        self.assertEqual(check_snapshots.new_cut_errors(self.now, self.before, allowed=[]), [])

    def test_a_baseline_from_before_the_regrouping_is_compared_under_the_new_page_names(self):
        # WO-100: a cut the baseline had on General, Shortcut, Providers, Models or Vocabulary & Style is the same cut on
        # each page those rows went to, so the first run after the regrouping only fails on a cut that is really new.
        self.write(self.before, trimmed=[("default-de-general.png", "Mikrofon testen"),
                                         ("default-de-shortcut.png", "Halte gedrückt und stell eine Frage"),
                                         ("crowded-en-style-undo.png", "Neovim entfernt"),
                                         ("warning-de-models.png", "Kein Schlüssel")])
        self.write(self.now, trimmed=[("default-de-settings-recording.png", "Mikrofon testen"),
                                      ("default-de-modes.png", "Halte gedrückt und stell eine Frage"),
                                      ("crowded-en-words-undo.png", "Neovim entfernt"),
                                      ("warning-de-settings-ai.png", "Kein Schlüssel"),
                                      ("default-de-settings-ai.png", "Mikrofon testen")])
        errors = check_snapshots.new_cut_errors(self.now, self.before, allowed=[])
        self.assertEqual(len(errors), 1, errors)
        self.assertTrue(errors[0].startswith("default-de-settings-ai.png: new text cut off"), errors)
        self.assertEqual(check_snapshots.baseline_names("shortcut-ask-set-de.png"),
                         {"shortcut-ask-set-de.png", "modes-ask-set-de.png"})
        self.assertEqual(check_snapshots.baseline_names("hud-error.png"), {"hud-error.png"})

    def test_a_baseline_from_before_the_six_places_is_compared_under_the_new_page_names(self):
        # WO-217: 3.25's pages moved into places and tabs, and their pictures took the new names: a cut the baseline had under
        # the old name is no new one, a cut the old page didn't have is, and every old name leads to a picture there is.
        moved = [("default-de-keys.png", "default-de-modes.png"), ("wide-de-recording.png", "wide-de-settings-recording.png"),
                 ("narrow-de-ai.png", "narrow-de-settings-ai.png"), ("default-de-general.png", "default-de-settings-general.png"),
                 ("settings-de-style.png", "settings-de-words-you.png"),
                 ("settings-de-keys.png", "settings-de-modes.png"),
                 ("narrow-de-keys.png", "narrow-de-modes.png"),
                 ("warning-de-ai.png", "warning-de-settings-ai.png"), ("bottom-de-ai.png", "bottom-de-settings-ai.png")]
        self.write(self.before, trimmed=[(old, "Lang") for old, _ in moved], breaks=[(old, "Wort", "Wort") for old, _ in moved])
        self.write(self.now, trimmed=[(new, "Lang") for _, new in moved], breaks=[(new, "Wort", "Wort") for _, new in moved])
        self.assertEqual(check_snapshots.new_cut_errors(self.now, self.before, allowed=[]), [])
        self.assertTrue({new for _, new in moved} <= expected_files("de"))
        self.write(self.now, trimmed=[(new, "Neu") for _, new in moved])
        self.assertEqual(len(check_snapshots.new_cut_errors(self.now, self.before, allowed=[])), len(moved))

    def test_a_new_word_break_fails(self):
        self.write(self.before)
        self.write(self.now, breaks=[("general-sync-on-en.png", "C:\\Users\\Sample\\OneDrive", "C:\\Users")])
        errors = check_snapshots.new_cut_errors(self.now, self.before, allowed=[])
        self.assertEqual(len(errors), 1, errors)
        self.assertIn("broken inside a word", errors[0])

    def test_an_allowed_cut_passes_and_every_allowed_cut_needs_a_reason(self):
        self.write(self.before)
        self.write(self.now, trimmed=[("general-sync-kept-en.png", "iCloud Drive/OpenTypeless · Synced 2 min ago · Show")])
        allow = Path(self.temp.name) / "allow.txt"
        allow.write_text("# a comment\n\ngeneral-sync-*-en.png\tiCloud Drive/OpenTypeless*\tWO-89 moves it\n",
                         encoding="utf-8")
        allowed = check_snapshots.read_allow(allow)
        self.assertEqual(allowed, [("general-sync-*-en.png", "iCloud Drive/OpenTypeless*", "WO-89 moves it")])
        self.assertEqual(check_snapshots.new_cut_errors(self.now, self.before, allowed), [])
        self.assertTrue(check_snapshots.new_cut_errors(self.now, self.before, allowed=[]))
        # Another picture isn't allowed by it.
        self.write(self.now, trimmed=[("general-sync-on-de.png", "iCloud Drive/OpenTypeless · Synchronisiert")])
        self.assertEqual(len(check_snapshots.new_cut_errors(self.now, self.before, allowed)), 1)
        for line in ("general-sync-*-en.png\tiCloud*\n", "general-sync-*-en.png\tiCloud*\t\n", "only a picture\n"):
            allow.write_text(line, encoding="utf-8")
            with self.assertRaises(ValueError):
                check_snapshots.read_allow(allow)

    def test_the_first_run_passes(self):
        self.write(self.now, trimmed=[("scratchpad-en.png", "Send the weekly update")],
                   breaks=[("general-sync-on-en.png", "C:\\Users", "C:\\Users")])
        self.assertEqual(check_snapshots.new_cut_errors(self.now, None, allowed=[]), [])
        self.assertEqual(check_snapshots.new_cut_errors(self.now, self.before / "missing", allowed=[]), [])
        # A baseline from before wordbreaks.txt: only trimmed.txt is compared.
        (self.before / "trimmed.txt").write_text("scratchpad-en.png\tSend the weekly update\n", encoding="utf-8")
        self.assertEqual(check_snapshots.new_cut_errors(self.now, self.before, allowed=[]), [])

    def test_every_squeezed_line_fails_unless_allowed_baseline_or_not(self):
        # WO-113: Translate's line, one word a line beside its controls (Windows' default-de-modes).
        squeezed = ("default-de-modes.png", "Sprich in jeder Sprache; die Übersetzung wird eingefügt", "7", "70")
        self.write(self.before)
        (self.now / "squeezed.txt").write_text("\t".join(squeezed) + "\n", encoding="utf-8")
        errors = check_snapshots.new_cut_errors(self.now, self.before, allowed=[])
        self.assertEqual(len(errors), 1, errors)
        self.assertTrue(errors[0].startswith("default-de-modes.png: text squeezed"), errors)
        self.assertIn("Sprich in jeder Sprache", errors[0])
        # Allowed (WO-110's pictures until it merges), it passes.
        allowed = [("*default-de-modes.png", "*", "WO-110 stacks the mode rows")]
        self.assertEqual(check_snapshots.new_cut_errors(self.now, self.before, allowed), [])
        # WO-127, the absolute rule: a baseline that has the line doesn't let it through (3.18.0's onboarding-fr-4.png
        # passed after its allowance was deleted, because the baseline had it).
        (self.before / "squeezed.txt").write_text("\t".join(squeezed) + "\n", encoding="utf-8")
        self.assertEqual(len(check_snapshots.new_cut_errors(self.now, self.before, allowed=[])), 1)
        self.assertEqual(check_snapshots.new_cut_errors(self.now, self.before, allowed), [])
        # A passing case: nothing squeezed.
        (self.now / "squeezed.txt").write_text("", encoding="utf-8")
        self.assertEqual(check_snapshots.new_cut_errors(self.now, self.before, allowed=[]), [])

    def test_a_new_clipped_line_fails(self):
        # WO-113: the onboarding's last line, wider than the window and clipped at both ends (Windows' fr-light).
        clipped = ("onboarding-fr-4.png", "Plus :", "out of 0…624: -31…12")
        self.write(self.before)
        (self.before / "clipped.txt").write_text("", encoding="utf-8")
        (self.now / "clipped.txt").write_text("\t".join(clipped) + "\n", encoding="utf-8")
        errors = check_snapshots.new_cut_errors(self.now, self.before, allowed=[])
        self.assertEqual(errors, ["onboarding-fr-4.png: text clipped (clipped.txt: every line needs a trim-allow.txt "
                                  "line with a reason, baseline or not): Plus :"])
        (self.now / "clipped.txt").write_text("", encoding="utf-8")
        self.assertEqual(check_snapshots.new_cut_errors(self.now, self.before, allowed=[]), [])
        # WO-127: with no baseline at all the line fails too: squeezed and clipped lines never pass on a baseline.
        (self.now / "clipped.txt").write_text("\t".join(clipped) + "\n", encoding="utf-8")
        self.assertEqual(len(check_snapshots.new_cut_errors(self.now, None, allowed=[])), 1)
        self.assertEqual(check_snapshots.new_cut_errors(self.now, None, [("onboarding-*-4.png", "Plus*", "why")]), [])

    def test_a_frame_wholly_outside_the_picture_is_not_a_clip_one_crossing_the_edge_is(self):
        # WO-118: the macOS side check is back for texts on screen. A frame wholly outside the picture belongs to
        # something not drawn there (the next onboarding step sliding in, a page kept laid out at its last size).
        self.assertFalse(check_snapshots.crosses_side(700, 1180, 640))
        self.assertFalse(check_snapshots.crosses_side(-520, -40, 640))
        self.assertFalse(check_snapshots.crosses_side(-520, 0, 640))
        self.assertFalse(check_snapshots.crosses_side(640, 900, 640))
        # One that crosses an edge is clipped, on either side; within the slack it's rounding.
        self.assertTrue(check_snapshots.crosses_side(100, 1000, 640))
        self.assertTrue(check_snapshots.crosses_side(-31, 12, 624))
        self.assertTrue(check_snapshots.crosses_side(-40, 700, 640))
        self.assertFalse(check_snapshots.crosses_side(-1, 641, 640))
        self.assertFalse(check_snapshots.crosses_side(20, 620, 640))
        self.assertEqual(check_snapshots.side_frame("out of 0…624: −31…655"), (624, -31, 655))
        self.assertIsNone(check_snapshots.side_frame("ideal 182 > frame 140"))
        self.assertTrue(check_snapshots.wholly_outside("out of 0…640: 700…1180"))
        self.assertFalse(check_snapshots.wholly_outside("out of 0…640: 100…1000"))
        self.assertFalse(check_snapshots.wholly_outside("ideal 182 > frame 140"))
        # In the gate: a line wholly outside never counts, one crossing the edge fails.
        self.write(self.before)
        (self.before / "clipped.txt").write_text("", encoding="utf-8")
        outside = ("onboarding-en-1.png", "Choose how you talk to the AI", "out of 0…640: 712…1188")
        crossing = ("onboarding-en-4.png", "A line wider than its window", "out of 0…640: 100…1000")
        (self.now / "clipped.txt").write_text("\t".join(outside) + "\n", encoding="utf-8")
        self.assertEqual(check_snapshots.new_cut_errors(self.now, self.before, allowed=[]), [])
        (self.now / "clipped.txt").write_text("\t".join(outside) + "\n" + "\t".join(crossing) + "\n", encoding="utf-8")
        self.assertEqual(check_snapshots.new_cut_errors(self.now, self.before, allowed=[]),
                         ["onboarding-en-4.png: text clipped (clipped.txt: every line needs a trim-allow.txt line with a "
                          "reason, baseline or not): A line wider than its window"])

    def test_a_frame_in_another_pages_scope_is_not_a_clip_one_in_this_pages_scope_is(self):
        # WO-126: macOS names a side clip's page or step ("scope=modes"). SwiftUI keeps pages and steps that aren't drawn
        # laid out (3.18.0: the Keys page's texts in narrow-de-history-long, the next step's in onboarding-en-1), so a
        # side clip of another scope than the picture's isn't one; a line of the picture's own scope that crosses the
        # edge is. Windows' lines have no scope column and count as before.
        scope = check_snapshots.picture_scope
        self.assertEqual(scope("narrow-de-history-long.png"), "history")
        self.assertEqual(scope("onboarding-en-1.png"), "onboarding-1")
        self.assertEqual(scope("onboarding-en-3-permission.png"), "onboarding-3")
        self.assertEqual(scope("default-zh-modes.png"), "modes")
        self.assertEqual(scope("crowded-en-words-undo.png"), "words")
        self.assertEqual(scope("narrow-de-words-you.png"), "words-you")
        self.assertEqual(scope("warning-de-settings-ai.png"), "settings-ai")
        self.assertEqual(scope("general-sync-on-de.png"), "settings-general")
        self.assertEqual(scope("modes-custom-modes-full-en.png"), "modes")
        self.assertEqual(scope("shortcut-ask-set-de.png"), "modes")
        self.assertEqual(scope("landed-fr.png"), "settings-recording")
        self.assertEqual(scope("providers-removed-en.png"), "settings-ai")
        self.assertIsNone(scope("hud-answer-long.png"))
        self.assertIsNone(scope("search-de.png"))
        self.write(self.before)
        (self.before / "clipped.txt").write_text("", encoding="utf-8")
        other_page = ("narrow-de-history-long.png", "Diktiertaste", "out of 0…860: 640…1120", "scope=modes")
        other_step = ("onboarding-en-1.png", "Choose how you talk to the AI", "out of 0…640: 400…900",
                      "scope=onboarding-2")
        this_page = ("narrow-de-history-long.png", "Verlauf durchsuchen", "out of 0…860: 300…900", "scope=history")
        unscoped = ("hud-error.png", "Microphone access needed", "out of 0…420: 20…460")
        (self.now / "clipped.txt").write_text("".join("\t".join(line) + "\n" for line in (other_page, other_step)),
                                              encoding="utf-8")
        self.assertEqual(check_snapshots.new_cut_errors(self.now, self.before, allowed=[]), [])
        (self.now / "clipped.txt").write_text(
            "".join("\t".join(line) + "\n" for line in (other_page, other_step, this_page, unscoped)), encoding="utf-8")
        errors = check_snapshots.new_cut_errors(self.now, self.before, allowed=[])
        self.assertEqual(len(errors), 2, errors)
        self.assertTrue(errors[0].startswith("hud-error.png: text clipped"), errors)
        self.assertTrue(errors[1].startswith("narrow-de-history-long.png: text clipped"), errors)
        self.assertIn("Verlauf durchsuchen", errors[1])

    def test_an_allowance_that_matches_nothing_is_stale(self):
        # WO-127: an allowance whose line is gone is listed as stale, so it gets deleted.
        allowed = [("narrow-fr-home.png", "Voix*Nettoyage*", "WO-63"),
                   ("settings-fr-home.png", "Pour les longues dictées*", "the tips"),
                   ("onboarding-fr-4.png", "Pour les longues dictées*", "WO-134 removes it")]
        cuts = {("narrow-fr-home.png", "Voix 0,26 $US · Nettoyage 0,15 $US"),
                ("onboarding-fr-4.png", "Pour les longues dictées — appuyez à nouveau pour terminer")}
        self.assertEqual(check_snapshots.stale_allowances(cuts, allowed),
                         [("settings-fr-home.png", "Pour les longues dictées*", "the tips")])
        self.assertEqual(check_snapshots.stale_allowances(set(), allowed), allowed)

    def test_the_repositorys_allow_list_no_longer_has_the_windows_onboarding_line(self):
        # WO-134 fixed Windows' onboarding-fr-4.png line (3.19.0's run listed its allowance as stale on both apps), so
        # the temporary allowance is gone and the line, if it came back, would fail the gate.
        allowed = check_snapshots.read_allow()
        line = "Pour les longues dictées — appuyez à nouveau pour terminer"
        self.assertFalse(check_snapshots.is_allowed("onboarding-fr-4.png", line, allowed))
        self.assertFalse(any(picture == "onboarding-fr-4.png" for picture, _, _ in allowed))

    def test_the_repositorys_allow_list_parses_and_says_why(self):
        allowed = check_snapshots.read_allow()
        self.assertTrue(all(reason for _, _, reason in allowed))

    def test_the_baseline_is_the_base_branchs_folder_then_mains(self):
        with patch.dict("os.environ", {"GITHUB_BASE_REF": "main", "TRIM_BASELINE_FOLDER": ""}):
            self.assertEqual(trim_baseline.folders(), ["main"])
        with patch.dict("os.environ", {"GITHUB_BASE_REF": "release", "TRIM_BASELINE_FOLDER": "pr-109"}):
            self.assertEqual(trim_baseline.folders(), ["pr-109", "release", "main"])
        paths = ["main/macos/en-light/trimmed.txt", "main/macos/en-light/wordbreaks.txt", "main/macos/en-light/a.png",
                 "main/macos/en-light/squeezed.txt", "main/macos/en-light/clipped.txt",
                 "main/windows/en-light/trimmed.txt", "main/macos/en-light-data/x/trimmed.txt", "pr-1/macos/de/trimmed.txt"]
        self.assertEqual(trim_baseline.wanted(paths, "main", "macos"),
                         [("main/macos/en-light/trimmed.txt", "en-light", "trimmed.txt"),
                          ("main/macos/en-light/wordbreaks.txt", "en-light", "wordbreaks.txt"),
                          ("main/macos/en-light/squeezed.txt", "en-light", "squeezed.txt"),
                          ("main/macos/en-light/clipped.txt", "en-light", "clipped.txt")])

    def test_run_snapshots_fails_a_scenario_with_a_new_cut(self):
        process = SnapshotProcessChecks()
        baseline = Path(self.temp.name) / "baseline"
        for scenario, *_ in run_snapshots.scenarios():
            (baseline / scenario).mkdir(parents=True)
            self.write(baseline / scenario, trimmed=[("scratchpad-en.png", "Send the weekly update")])

        def run(command, **kwargs):
            result = process.render(command, **kwargs)
            directory = Path(command[2])
            cut = [("scratchpad-en.png", "Send the weekly update")]
            if directory.name == "de-light":
                cut.append(("default-de-shortcut.png", "Halte gedrückt und stell eine Frage"))
            self.write(directory, trimmed=cut)
            return result

        out = Path(self.temp.name) / "snapshots"
        self.assertEqual(process.run_main(out, run, "--baseline", str(baseline)), 1)
        summary = (out / "summary.md").read_text(encoding="utf-8")
        self.assertIn("#### New cut lines (WO-91)", summary)
        self.assertIn("de-light: default-de-shortcut.png: new text cut off", summary)
        # Without a baseline the files stay report only.
        self.assertEqual(process.run_main(Path(self.temp.name) / "again", run), 0)


class InkChecks(unittest.TestCase):
    """WO-127: a text drawn in a clear brush fits perfectly, so the answers and the instruction box must have ink."""

    @staticmethod
    def hud(path, inked, size=(420, 340), background=(243, 243, 243), ink=(30, 30, 30), scroll_bar=True):
        image = Image.new("RGB", size, background)
        pixels = image.load()
        width, height = size
        # The question row and the buttons are inked in every picture, outside the band.
        for x in range(20, 300):
            for y in range(12, 26):
                pixels[x, y] = ink
            for y in range(height - 40, height - 14):
                pixels[x, y] = ink
        if scroll_bar:  # Windows' scroll bar, right of the band
            for x in range(width - 22, width - 18):
                for y in range(height // 2, height - 60):
                    pixels[x, y] = (120, 120, 120)
        if inked:  # lines of text, 2 px strokes every 16 px
            for y in range(round(0.24 * height), round(0.74 * height), 16):
                for x in range(30, 280, 3):
                    for dy in (0, 1):
                        pixels[x, y + dy] = ink
        image.save(path)

    def test_a_blank_band_is_blank_and_an_inked_one_is_inked(self):
        with tempfile.TemporaryDirectory() as directory:
            folder = Path(directory)
            self.hud(folder / "hud-answer-long.png", inked=False)
            self.hud(folder / "hud-answer.png", inked=True, size=(420, 170))
            results = {picture: share for picture, _, share in check_snapshots.ink_results(folder)}
            self.assertEqual(set(results), {"hud-answer-long.png", "hud-answer.png"})
            self.assertLess(results["hud-answer-long.png"], check_snapshots.INK_SHARE)
            self.assertGreater(results["hud-answer.png"], check_snapshots.INK_SHARE)
            errors = check_snapshots.ink_errors(folder)
            self.assertEqual(len(errors), 1, errors)
            self.assertTrue(errors[0].startswith("hud-answer-long.png: the answer, between the question row and the "
                                                 "buttons is blank"), errors)
            # Dark, with the text in a light grey, and inked: no error.
            self.hud(folder / "hud-answer-long.png", inked=True, background=(32, 32, 32), ink=(230, 230, 230))
            self.assertEqual(check_snapshots.ink_errors(folder), [])
            # A busy gradient with no text in it (macOS' backdrop) is blank.
            gradient = Image.new("RGB", (452, 324))
            pixels = gradient.load()
            for x in range(452):
                for y in range(324):
                    pixels[x, y] = (255 - x // 3, 60 + x // 4, 40 + x // 2)
            gradient.save(folder / "hud-answer-long.png")
            self.assertEqual(len(check_snapshots.ink_errors(folder)), 1)

    def test_a_named_text_with_ink_passes_and_a_blank_or_missing_one_fails(self):
        # WO-176: found by its words wherever its row is.
        name = "modes-custom-mode-context-en.png"
        with tempfile.TemporaryDirectory() as directory:
            folder = Path(directory)

            def draw(**options):
                Image.new("RGB", (400, 300), "white").save(folder / name)
                write_text_rects(folder, [name], **options)

            draw()
            self.assertEqual([(picture, check_snapshots.is_blank(share))
                              for picture, _, share in check_snapshots.ink_results(folder)], [(name, False)] * 3)
            self.assertEqual(check_snapshots.ink_errors(folder), [])
            # Its row painted over: the file still names it.
            draw(blank=["Selected text"])
            errors = check_snapshots.ink_errors(folder)
            self.assertEqual(len(errors), 1, errors)
            self.assertTrue(errors[0].startswith(f"{name}: the Context row's value (“Selected text…”) is blank (ink in 0.00%"),
                            errors)
            # Not drawn at all, and no file (an app that wrote none).
            draw(missing=["Same as clean-up"])
            errors = check_snapshots.ink_errors(folder)
            self.assertEqual(len(errors), 1, errors)
            self.assertTrue(errors[0].startswith(f"{name}: the Model row's value (“Same as clean-up…”) isn't in the picture"),
                            errors)
            (folder / check_snapshots.TEXT_RECTS_FILE).unlink()
            self.assertEqual(len(check_snapshots.ink_errors(folder)), 3)
            # Scrolled past the picture's end, or a line that doesn't parse: not in it either.
            draw()
            rects = folder / check_snapshots.TEXT_RECTS_FILE
            rects.write_text(rects.read_text(encoding="utf-8").replace("\t22\t30\t30\t", "\t290\t30\t302\t")
                             .replace("Selected text and more\t2\t", "Selected text and more\tnan?\t"), encoding="utf-8")
            self.assertEqual([share is None for _, _, share in check_snapshots.ink_results(folder)], [False, True, True])

    def test_both_apps_write_the_rectangles_of_the_named_texts(self):
        # The pictures' names are the same in both apps, and cover the check's.
        swift = (ROOT / "macos/Sources/OpenTypeless/FitProbe.swift").read_text(encoding="utf-8")
        cs = (ROOT / "windows/src/OpenTypeless/UI/TrimAudit.cs").read_text(encoding="utf-8")
        lists = [re.findall(r'"([^"]+)"', re.search(pattern, text, re.S).group(1)) for text, pattern in
                 ((swift, r"rectPictures = \[(.*?)\]"), (cs, r"RectPictures =\s*\[(.*?)\]"))]
        self.assertEqual(lists[0], lists[1])
        for name in check_snapshots.INK_TEXTS:
            self.assertTrue(name.startswith(tuple(lists[0])), name)
        for text in (swift, (ROOT / "windows/src/OpenTypeless/UI/UISnapshots.cs").read_text(encoding="utf-8")):
            self.assertIn(f'"{check_snapshots.TEXT_RECTS_FILE}"', text)
        # The sample mode's instruction, as both apps' demo data has it.
        for path in ("macos/Sources/OpenTypeless/UISnapshots.swift", "windows/src/OpenTypeless/UI/UISnapshots.cs"):
            self.assertIn(check_snapshots.SAMPLE_INSTRUCTION, (ROOT / path).read_text(encoding="utf-8"), path)

    @staticmethod
    def panel(path, shift=0, scroll_bar=False, scale=1):
        """A drawn panel, 340 × 420: a header, and rows with a name and at the right a shortcut, 14 in from its sides, on a
        background that changes from row to row; its content pushed `shift` to the right, or with a scroll bar."""
        image = Image.new("RGB", (340 * scale, 420 * scale))
        for y in range(image.height):
            image.paste((240 - y // (8 * scale),) * 3, (0, y, image.width, y + 1))

        def box(left, top, right, bottom, grey):
            image.paste((grey,) * 3, tuple(scale * c for c in (left + shift, top, right + shift, bottom)))

        box(14, 14, 326, 90, 210)
        for top in range(110, 380, 30):
            for stroke in [*range(14, 160, 5), *range(271, 325, 5)]:  # the letters
                box(stroke, top, stroke + 2, top + 12, 40)
        if scroll_bar:
            image.paste((150, 150, 150), tuple(scale * c for c in (332, 60, 336, 200)))
        image.save(path)

    def test_the_panels_sides_must_be_one_colour(self):
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / "popover-en.png"
            for scale in (1, 2):
                self.panel(path, scale=scale)
                self.assertIsNone(check_snapshots.panel_side_problem(path))
                self.panel(path, shift=20, scale=scale)
                self.assertIn("the panel's right side isn't one colour from row", check_snapshots.panel_side_problem(path))
                self.panel(path, shift=-20, scale=scale)
                self.assertIn("the panel's left side isn't one colour from row", check_snapshots.panel_side_problem(path))
                self.panel(path, scroll_bar=True, scale=scale)
                self.assertIn(f"the panel's right side isn't one colour from row {60 * scale} ",
                              check_snapshots.panel_side_problem(path))

    def test_a_windows_own_frame_round_the_panel_is_no_cut(self):
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / "popover-en.png"
            for shift, cut in ((0, False), (-20, True)):
                self.panel(path, shift=shift)
                image = Image.open(path).convert("RGB")
                width, height = image.size
                for box in ((0, 0, width, 2), (0, height - 2, width, height), (0, 0, 2, height), (width - 2, 0, width, height)):
                    image.paste((25, 25, 25), box)
                image.save(path)
                self.assertEqual(check_snapshots.panel_side_problem(path) is not None, cut)

    def test_the_checks_on_a_scenario_cover_the_panels_sides(self):
        with tempfile.TemporaryDirectory() as directory:
            folder = Path(directory)
            SnapshotProcessChecks.write_inventory(folder, "en", False)
            for state in ("", "-recording", "-processing"):  # as tall in every state (WO-182)
                self.panel(folder / f"popover-en{state}.png")
            self.assertEqual(check(folder, "en"), [])
            self.panel(folder / "popover-en-recording.png", shift=20)
            errors = check(folder, "en")
            self.assertEqual(len(errors), 1, errors)
            self.assertTrue(errors[0].startswith("popover-en-recording.png: the panel's right side"), errors)
        # The live panel is a picture of the screen, its shadow and its round corners in it.
        with tempfile.TemporaryDirectory() as directory:
            folder = Path(directory)
            SnapshotProcessChecks.write_inventory(folder, "en", True)
            self.panel(folder / "popover-live.png", shift=20)
            self.assertEqual(check(folder, "en", live=True), [])

    def test_the_panel_is_as_tall_in_every_state(self):
        with tempfile.TemporaryDirectory() as directory:
            folder = Path(directory)
            SnapshotProcessChecks.write_inventory(folder, "en", False)
            for scale in (1, 2):
                for state in ("", "-recording", "-processing"):
                    picture("popover-en.png", height=500 * scale, scale=scale).save(folder / f"popover-en{state}.png")
                self.assertEqual(check(folder, "en"), [])
                picture("popover-en.png", height=501 * scale, scale=scale).save(folder / "popover-en-recording.png")
                self.assertEqual(check(folder, "en"), [])
                picture("popover-en.png", height=476 * scale, scale=scale).save(folder / "popover-en-processing.png")
                self.assertEqual(check(folder, "en"), [
                    f"popover-en-processing.png: {476 * scale} px tall, but popover-en.png is {500 * scale}: "
                    "the panel moves when a dictation starts"])

    def test_the_onboardings_titles_start_at_one_height(self):
        # WO-183: the tile over step 1's name put its title 110 lower than step 2's.
        def line(step, text, left, top, right):
            return f"onboarding-en-{step}.png\t{text}\t{left}\t{top}\t{right}\t{top + 34}\t640\t580\n"

        with tempfile.TemporaryDirectory() as directory:
            folder = Path(directory)
            self.assertEqual(check_snapshots.onboarding_title_errors(folder, "en"), [])
            steps = [line(1, "OpenTypeless", 240, 62, 440), line(1, "Hold a key and speak.", 100, 100, 540),
                     line(2, "Connect a provider", 200, 62, 440), line(3, "Try it out", 240, 63.5, 400)]
            rects = folder / "textrects.txt"
            rects.write_text("".join(steps + [line(4, "You're all set", 230, 62, 410),
                                              line(4, "a note at the side", 0, 10, 80)]), encoding="utf-8")
            self.assertEqual(check_snapshots.onboarding_title_errors(folder, "en"), [])
            rects.write_text("".join(steps + [line(4, "You're all set", 230, 74, 410)]), encoding="utf-8")
            errors = check_snapshots.onboarding_title_errors(folder, "en")
            self.assertEqual(len(errors), 1, errors)
            self.assertTrue(errors[0].startswith("onboarding-en-4.png: its title starts at"), errors)
            # 4.10: a step with nothing on it (Windows' first one, until then).
            rects.write_text("".join(steps[2:] + [line(4, "You're all set", 230, 62, 410)]), encoding="utf-8")
            self.assertEqual(check_snapshots.onboarding_title_errors(folder, "en"),
                             ["onboarding-en-1.png: nothing is drawn on this step"])

    def test_a_number_box_has_its_number_and_unit_on_one_line_and_no_row_an_empty_one(self):
        # WO-184: Windows drew the number 3 px over its unit, and left an empty line under "Other audio".
        with tempfile.TemporaryDirectory() as directory:
            folder = Path(directory)
            (folder / "textrects.txt").write_text(
                "default-en-settings-recording.png\t20\t1000\t500\t1030\t524\t1180\t760\n"
                "default-en-settings-recording.png\tmin\t1034\t500\t1060\t520\t1180\t760\n", encoding="utf-8")
            self.assertEqual(check_snapshots.number_box_errors(folder), [])

            def draw(number_bottom, unit_bottom, scale=1, overshoot=0):
                image = Image.new("RGB", (1180 * scale, 760 * scale), "white")
                image.paste((239, 239, 237), (980 * scale, 496 * scale, 1090 * scale, 524 * scale))
                for left, right, bottom, colour in ((1010, 1026, number_bottom, (27, 27, 27)), (1036, 1056, unit_bottom, (100, 100, 100))):
                    image.paste(colour, (left * scale, (bottom - 10) * scale, right * scale, bottom * scale))
                if overshoot:
                    image.paste((200, 200, 200), (1018, number_bottom, 1024, number_bottom + overshoot))
                image.save(folder / "default-en-settings-recording.png")
                return check_snapshots.number_box_errors(folder)

            self.assertEqual(draw(514, 514), [])
            self.assertEqual(draw(514, 515), [])
            self.assertEqual(draw(514, 513, overshoot=1), [])
            self.assertEqual(draw(514, 515, scale=2), [])
            self.assertEqual(draw(511, 514), ["default-en-settings-recording.png: the number box's '20' stands on row 510 and its unit "
                                              "'min' on row 513"])
            self.assertEqual(len(draw(511, 514, scale=2)), 1)
            self.assertEqual(check_snapshots.tall_row_errors(folder), [])
            (folder / "rows.txt").write_text("", encoding="utf-8")
            self.assertEqual(check_snapshots.tall_row_errors(folder), [])
            (folder / "rows.txt").write_text("default-zh-settings-recording.png\t其他声音\t16.0\n", encoding="utf-8")
            self.assertEqual(check_snapshots.tall_row_errors(folder),
                             ["default-zh-settings-recording.png: the row '其他声音' is 16.0 DIPs taller than its text"])

    def test_a_prompt_is_quieter_than_what_is_typed_and_can_be_read(self):
        # WO-223: macOS drew every `prompt:` as dark as something typed (9.7:1), whatever the code said.
        def draw(folder, ground, ink, edge, mark="\tprompt"):
            image = Image.new("RGB", (400, 200), ground)
            for x in range(24, 120, 6):  # the letters' stems, and their softer edges
                image.paste(edge, (x - 1, 40, x + 2, 50))
                image.paste(ink, (x, 40, x + 1, 50))
            image.paste((62, 155, 110), (20, 30, 21, 32))  # two pixels of something beside it
            image.save(folder / "default-en-words-you.png")
            (folder / "textrects.txt").write_text(
                f"default-en-words-you.png\tFor example: Mira\t10\t15\t70\t30\t200\t100{mark}\n", encoding="utf-8")
            return check_snapshots.prompt_errors(folder)

        light, dark = (0xF0, 0xF0, 0xEE), (0x2C, 0x2C, 0x2C)
        with tempfile.TemporaryDirectory() as directory:
            folder = Path(directory)
            self.assertEqual(check_snapshots.prompt_errors(folder), [])
            self.assertEqual(draw(folder, light, (0x62, 0x62, 0x62), (0xB0, 0xB0, 0xB0)), [])
            (_, text, value), = check_snapshots.contrast_results(folder)
            self.assertEqual((text, round(value, 1)), ("For example: Mira", 5.3))
            self.assertEqual(draw(folder, dark, (0xA9, 0xA9, 0xA9), (0x60, 0x60, 0x60)), [])
            for ground, ink, edge in ((light, (0x1C, 0x1C, 0x1C), (0x62, 0x62, 0x62)), (dark, (0xED, 0xED, 0xED), (0xA9, 0xA9, 0xA9))):
                errors = draw(folder, ground, ink, edge)
                self.assertEqual(len(errors), 1, errors)
                self.assertIn("as dark as something typed", errors[0])
                # The checks on a scenario have it, and a text that isn't a prompt may be as dark as it likes.
                self.assertTrue(any("as dark as something typed" in error for error in check(folder, "en")))
                self.assertEqual(draw(folder, ground, ink, edge, mark=""), [])
            for ground, ink in ((light, (0xA0, 0xA0, 0xA0)), (dark, (0x70, 0x70, 0x70)), (light, light)):
                errors = draw(folder, ground, ink, ink)
                self.assertEqual(len(errors), 1, errors)
                self.assertTrue(errors[0].startswith("default-en-words-you.png: the empty field's “For example: Mira” is "), errors)
                self.assertIn("too faint", errors[0])
            # A "?" may be as dark as it likes, and no fainter than 3:1.
            for ink, count in (((0x1C, 0x1C, 0x1C), 0), ((0x62, 0x62, 0x62), 0), ((0xC8, 0xC8, 0xC8), 1)):
                draw(folder, light, ink, ink, mark="\thelp")
                self.assertEqual(len(check_snapshots.help_errors(folder)), count, ink)
                self.assertEqual(check_snapshots.prompt_errors(folder), [])
            # The last one's too faint, but not where a sheet or a menu lies over the page.
            for picture, count in (("general-sync-on-en.png", 1), ("general-sync-kept-en.png", 0), ("modes-new-en.png", 0)):
                shutil.copy(folder / "default-en-words-you.png", folder / picture)
                (folder / "textrects.txt").write_text(f"{picture}\t? Links\t10\t15\t70\t30\t200\t100\thelp\n", encoding="utf-8")
                self.assertEqual(len(check_snapshots.help_errors(folder)), count, picture)
        # The run's summary has the values.
        text = run_snapshots.prompt_report([("de-dark", [("a.png", "Mira", 5.94), ("b.png", "Mira", 5.86)], [("a.png", "? Words", 3.24)]),
                                            ("live", [], [])], "macOS")
        self.assertIn("- **de-dark**: “Mira” 5.9; 1 “?”, the faintest 3.2\n- **live**: none\n", text)
        # The app marks them so, through the one component every field's prompt goes through.
        sources = ROOT / "macos/Sources/OpenTypeless"
        for mark in (check_snapshots.PROMPT_MARK, check_snapshots.HELP_MARK):
            self.assertRegex((sources / "FitProbe.swift").read_text(encoding="utf-8"), rf"(?m)^        case {mark}$")
            self.assertIn(f"measured: .{mark})", (sources / "DesignSystem.swift").read_text(encoding="utf-8"))

    def test_what_has_room_for_one_line_stands_on_one(self):
        # WO-223: the panel's "→ Englisch" was once measured with 8 points its place didn't have, and took two lines.
        def errors(*lines):
            (folder / check_snapshots.TEXT_RECTS_FILE).write_text(
                "".join(f"{picture}\t{text}\t48\t100\t140\t{100 + height}\t340\t513\n" for picture, text, height in lines),
                encoding="utf-8")
            return check_snapshots.one_line_errors(folder)

        translate, name = "→ Englisch", "Förmliche E-Mail-Antwort"
        with tempfile.TemporaryDirectory() as directory:
            folder = Path(directory)
            self.assertEqual(check_snapshots.one_line_errors(folder), [])  # an app that wrote no rectangles
            self.assertEqual(errors(("popover-de.png", "Übersetzen", 17), ("popover-de.png", translate, 14)), [])
            self.assertEqual(errors(("popover-de.png", translate, 28)),
                             [f"popover-de.png: “{translate}” is 28 tall, over 22: on two lines, with room for one"])
            self.assertEqual(len(check(folder, "de")) - len([e for e in check(folder, "de") if "over 22" not in e]), 1)
            self.assertIn("isn't in the picture", errors(("popover-de.png", "Übersetzen", 17))[0])
            modes, page = "popover-en-modes.png", "modes-custom-modes-full-en.png"
            self.assertEqual(errors((modes, "→ English", 14), (modes, name, 17), (page, name, 20)), [])
            self.assertEqual([e.split(":")[0] for e in errors((modes, "→ English", 14), (modes, name, 40), (page, name, 40))],
                             [modes, page])
            # The same text where it has no such room, and a picture that isn't in the table.
            self.assertEqual(errors(("narrow-en-modes-list.png", name, 40), ("default-en-settings-recording.png", "a → b", 40)), [])
        # Both apps write those pictures' rectangles (their lists are the same, above), and the made-up mode has the name.
        swift = (ROOT / "macos/Sources/OpenTypeless/FitProbe.swift").read_text(encoding="utf-8")
        starts = tuple(re.findall(r'"([^"]+)"', re.search(r"rectPictures = \[(.*?)\]", swift, re.S).group(1)))
        for picture, _, _ in check_snapshots.ONE_LINE:
            self.assertTrue(picture.replace("*", "en").startswith(starts), picture)
        for path in ("macos/Sources/OpenTypeless/UISnapshots.swift", "windows/src/OpenTypeless/UI/UISnapshots.cs"):
            self.assertIn(name, (ROOT / path).read_text(encoding="utf-8"), path)

    def test_a_try_on_the_device_changes_no_setting(self):
        # WO-183: "Try on this Mac / PC" only sets the session's own flag, and leaving the step or closing takes it back.
        swift = (ROOT / "macos/Sources/OpenTypeless/Onboarding.swift").read_text()
        body = re.search(r"private func tryOnDevice\(\) \{\n(.*?)\n    \}", swift, re.S).group(1)
        self.assertEqual([line.strip() for line in body.splitlines()],
                         ["controller.triesOnDevice = true", "triesOnDevice = true"])
        self.assertEqual(swift.count("controller.triesOnDevice = false"), 2)
        windows = (ROOT / "windows/src/OpenTypeless/UI/OnboardingWindow.cs").read_text()
        body = re.search(r"private void TryOnDevice\(\)\s*\{\s*(.*?)\s*\n    \}", windows, re.S).group(1)
        self.assertEqual([line.strip() for line in body.splitlines()],
                         ["_controller.TriesOnDevice = _triesOnDevice = true;", "Render(animated: false);"])
        self.assertIn("_controller.TriesOnDevice = _triesOnDevice = false;", windows)
        self.assertIn("            _controller.TriesOnDevice = false;", windows)

    def test_the_panels_strengths_are_dictates_setting(self):
        # WO-182: a click on a strength in the panel changes the setting the segments on Dictate's page change (WO-194).
        sources = ROOT / "macos/Sources/OpenTypeless"
        self.assertRegex((sources / "MenuPopover.swift").read_text(), r"PanelCleanUpRow\(strength: \$settings\.polishStrength\)")
        self.assertRegex((sources / "MenuPopover.swift").read_text(), r"Button \{ strength = option \}")
        self.assertRegex((sources / "ModePage.swift").read_text(), r"SheetSegmented\([^\n]*selection: \$settings\.polishStrength")
        sources = ROOT / "windows/src/OpenTypeless/UI"
        self.assertIn("_settings.PolishStrength = strength;", (sources / "PopoverWindow.cs").read_text())
        self.assertRegex((sources / "Pages/DictateStrength.cs").read_text(), r"_settings\.PolishStrength = ")

    def test_run_snapshots_reports_ink_and_fails_on_blank_only_with_the_gate(self):
        process = SnapshotProcessChecks()

        def run(command, **kwargs):
            result = process.render(command, **kwargs)
            directory = Path(command[2])
            if (directory / "hud-answer-long.png").exists():
                self.hud(directory / "hud-answer-long.png", inked=directory.name != "de-dark")
            return result

        with tempfile.TemporaryDirectory() as directory:
            out = Path(directory) / "snapshots"
            self.assertEqual(process.run_main(out, run), 0)
            summary = (out / "summary.md").read_text(encoding="utf-8")
            self.assertIn("#### Ink (macOS)", summary)
            self.assertIn("Report only here (`--ink-gate` is off).", summary)
            self.assertRegex(summary, r"\*\*de-dark\*\*: `hud-answer-long.png` blank")
            self.assertRegex(summary, r"\*\*en-light\*\*: `hud-answer-long.png` inked")
            self.assertRegex(summary, r"\*\*en-light-used\*\*: .*`history-redone-en.png` the first earlier version \(“Tell Sam")
            self.assertIn("#### Allowances (macOS)", summary)
            self.assertEqual(process.run_main(Path(directory) / "gated", run, "--ink-gate"), 1)
            summary = (Path(directory) / "gated" / "summary.md").read_text(encoding="utf-8")
            self.assertIn("de-dark: hud-answer-long.png: the answer, between the question row and the buttons is blank",
                          summary)


class PictureTimeChecks(unittest.TestCase):
    """WO-197: how long each picture took is in the report, and a slow one fails on Apple silicon alone."""

    @staticmethod
    def slow(name, seconds):
        """The app's stand-in: the pictures a second apart, but `name` after `seconds`."""
        def run(command, **kwargs):
            result = SnapshotProcessChecks.render(command, **kwargs)
            at = time.time() - 1000
            for path in sorted(Path(command[2]).glob("*.png")):
                at += seconds if path.name == name else 1
                os.utime(path, (at, at))
            return result
        return run

    def test_the_time_is_from_the_picture_before(self):
        with tempfile.TemporaryDirectory() as directory:
            folder = Path(directory)
            for name, at in (("b.png", 107.5), ("a.png", 104), ("c.png", 124), ("trimmed.txt", 200)):
                (folder / name).touch()
                os.utime(folder / name, (at, at))
            times = run_snapshots.picture_times(folder, 100)
            self.assertEqual(times, [("a.png", 4), ("b.png", 3.5), ("c.png", 16.5)])
            self.assertEqual(run_snapshots.slow_picture_errors(times), ["c.png took 16.5 s (at most 15)"])
            # The first one waited for the app to start.
            self.assertEqual(run_snapshots.slow_picture_errors(run_snapshots.picture_times(folder, 50))[0][:5], "c.png")
            self.assertEqual(run_snapshots.picture_times(folder / "none", 0), [])
            self.assertEqual(run_snapshots.slow_picture_errors([]), [])

    def test_only_apple_silicon_fails(self):
        for system, processor, gated in (("darwin", "arm64", True), ("darwin", "x86_64", False),
                                         ("win32", "AMD64", False), ("linux", "x86_64", False)):
            with patch.object(run_snapshots.sys, "platform", system), \
                 patch.object(run_snapshots, "machine", return_value=processor):
                self.assertEqual(run_snapshots.times_gated(), gated, (system, processor))

    def test_a_slow_picture_is_named_and_fails_where_its_gated(self):
        name = "narrow-de-history-long.png"
        for gated in (True, False):
            with tempfile.TemporaryDirectory() as directory, \
                 patch.object(run_snapshots, "times_gated", return_value=gated):
                out = Path(directory) / "snapshots"
                self.assertEqual(SnapshotProcessChecks().run_main(out, self.slow(name, 20)), 1 if gated else 0)
                summary = (out / "summary.md").read_text(encoding="utf-8")
                self.assertIn(f"`{name}` 20.0 s", summary)
                self.assertEqual(f"{run_snapshots.LIGHT_USED}: {name} took 20.0 s (at most 15)" in summary, gated)
                listed = (out / run_snapshots.LIGHT_USED / run_snapshots.PICTURE_TIMES).read_text(encoding="utf-8")
                self.assertIn(f"{name}\t20.00\n", listed)


class IntelBudgetChecks(unittest.TestCase):
    """WO-176: the Intel Mac measures the performance budgets too, with wide limits, and says that they are."""

    def test_the_intel_job_measures_with_wide_limits_and_arm64_with_the_real_ones(self):
        workflow = (ROOT / ".github/workflows/macos.yml").read_text(encoding="utf-8")
        step = workflow[workflow.index("- name: Performance\n"):]
        step = step[:step.index("run: scripts/perf.sh")]
        self.assertIn("if: ${{ !startsWith(github.ref, 'refs/tags/') }}", step)
        self.assertIn("OPENTYPELESS_PERF_SCALE: ${{ matrix.arch == 'arm64' && '1' || '2.5' }}", step)
        bench = (ROOT / "macos/PerfBench/Tests/PerformanceTests/PerformanceTests.swift").read_text(encoding="utf-8")
        self.assertIn('environment["OPENTYPELESS_PERF_SCALE"]', bench)
        self.assertIn("milliseconds <= limit", bench)
        self.assertIn("OPENTYPELESS_PERF_SCALE", (ROOT / "macos/scripts/perf.sh").read_text(encoding="utf-8"))

    def test_both_apps_measure_the_long_versions_within_a_frame(self):
        name = '"History: three 60,000-character versions drawn", budget: 16'
        for path in ("macos/PerfBench/Tests/PerformanceTests/PerformanceTests.swift",
                     "windows/tests/TypelessCore.Tests/PerformanceTests.cs"):
            self.assertIn(name, (ROOT / path).read_text(encoding="utf-8"), path)

    def test_the_gate_says_when_only_the_intel_mac_ran(self):
        needs = {name: {"result": "success"} for name in ("changes", "quality", "pipeline", "windows")}
        needs["changes"]["outputs"] = {"macos": "true", "windows": "true"}
        needs["macos"] = {"result": "abandoned"}
        arm64 = [{"name": name, "id": 1, "status": "completed", "conclusion": "cancelled"} for name in check_gate.ARM64]
        intel = [{"name": name, "id": 2, "status": "completed", "conclusion": "success"} for name in check_gate.INTEL]

        def api(path):
            return [{"message": check_gate.NO_RUNNER + " of type hosted"}] if "check-runs" in path else {"jobs": [*arm64, *intel]}

        with tempfile.TemporaryDirectory() as directory:
            summary = Path(directory) / "summary.md"
            env = {"CI_NEEDS": json.dumps(needs), "GITHUB_REPOSITORY": "o/r", "GITHUB_RUN_ID": "1",
                   "GITHUB_STEP_SUMMARY": str(summary)}
            output = io.StringIO()
            with patch.dict(os.environ, env), patch.object(check_gate, "api", api), contextlib.redirect_stdout(output):
                check_gate.main()
            self.assertIn("::warning title=No macOS arm64 runner::", output.getvalue())
            text = summary.read_text(encoding="utf-8")
            self.assertIn("Only the Intel Mac ran", text)
            self.assertIn("limits 2.5 times the real budgets", text)


class VersionChecks(unittest.TestCase):
    def test_both_apps_have_the_same_version(self):
        macos, windows = check_version.versions()
        self.assertRegex(macos or "", r"^\d+\.\d+\.\d+$")
        self.assertEqual(check_version.problems(macos, windows), [])

    def test_matching_tags_and_other_refs_pass(self):
        for ref in ("", "refs/heads/main", "refs/pull/7/merge", "refs/tags/1.2.3", "refs/tags/v1.2.3", "refs/tags/V1.2.3"):
            self.assertEqual(check_version.problems("1.2.3", "1.2.3", ref), [], ref)

    def test_different_versions_wrong_tag_and_missing_version_fail(self):
        self.assertTrue(check_version.problems("1.2.3", "1.2.4"))
        self.assertTrue(check_version.problems("1.2.3", "1.2.3", "refs/tags/1.2.4"))
        self.assertTrue(check_version.problems("1.2.3", "1.2.3", "refs/tags/v1.2.30"))
        self.assertEqual(len(check_version.problems("1.2.3", "1.2.4", "refs/tags/1.2.3")), 2)
        self.assertTrue(check_version.problems(None, "1.2.3"))
        self.assertTrue(check_version.problems("1.2.3", None))

    def test_reads_both_files(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            (root / "macos/scripts").mkdir(parents=True)
            (root / "windows").mkdir()
            (root / check_version.MACOS).write_text('#!/bin/zsh\nAPP_NAME="OpenTypeless"\nVERSION="2.0.1"\n')
            (root / check_version.WINDOWS).write_text("<Project><PropertyGroup><Version>2.0.0</Version></PropertyGroup></Project>")
            self.assertEqual(check_version.versions(root), ("2.0.1", "2.0.0"))


class CoverageChecks(unittest.TestCase):
    def test_cobertura_merges_classes_without_counting_the_same_line_twice(self):
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / "coverage.xml"
            path.write_text('''<coverage><packages><package name="TypelessCore"><classes>
              <class filename="src/Core.cs"><lines><line number="1" hits="0"/><line number="2" hits="1"/></lines></class>
              <class filename="src/Core.cs"><lines><line number="1" hits="2"/></lines></class>
              </classes></package><package name="Tests"><classes><class filename="test.cs"><lines>
              <line number="3" hits="1"/></lines></class></classes></package></packages></coverage>''')
            self.assertEqual(dotnet_rows(path), [("src/Core.cs", 2, 2)])

    def test_cobertura_reports_merge_line_by_line(self):
        # WO-129: the coverage leg runs its timing tests apart, and their report is merged with the others'.
        with tempfile.TemporaryDirectory() as directory:
            first, second = Path(directory) / "a.xml", Path(directory) / "b.xml"
            first.write_text('''<coverage><packages><package name="TypelessCore"><classes>
              <class filename="src/WriteQueue.cs"><lines><line number="1" hits="1"/><line number="2" hits="0"/>
              <line number="3" hits="0"/></lines></class></classes></package></packages></coverage>''')
            second.write_text('''<coverage><packages><package name="TypelessCore"><classes>
              <class filename="src/WriteQueue.cs"><lines><line number="1" hits="0"/><line number="2" hits="4"/>
              <line number="3" hits="0"/></lines></class>
              <class filename="src/Other.cs"><lines><line number="9" hits="1"/></lines></class>
              </classes></package></packages></coverage>''')
            self.assertEqual(sorted(dotnet_rows(first, second)), [("src/Other.cs", 1, 1), ("src/WriteQueue.cs", 2, 3)])
            self.assertEqual(dotnet_rows(first), [("src/WriteQueue.cs", 1, 3)])

    def test_swift_excludes_test_and_generated_sources(self):
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / "coverage.json"
            path.write_text(json.dumps({"data": [{"files": [
                {"filename": "/repo/macos/Sources/TypelessCore/A.swift", "summary": {"lines": {"covered": 4, "count": 5}}},
                {"filename": "/repo/macos/Tests/A.swift", "summary": {"lines": {"covered": 100, "count": 100}}},
            ]}]}))
            self.assertEqual(swift_rows(path), [("A.swift", 4, 5)])


class SnapshotProcessChecks(unittest.TestCase):
    def test_crash_and_timeout_fail_even_if_image_validation_succeeds(self):
        for outcome in (subprocess.CompletedProcess([], 9), subprocess.TimeoutExpired("app", 180)):
            with tempfile.TemporaryDirectory() as directory:
                executable = Path(directory) / "app with spaces"
                executable.touch()
                out = Path(directory) / "snapshots"
                with patch.object(sys, "argv", ["run_snapshots.py", str(executable), str(out)]), \
                     patch.object(run_snapshots, "check", return_value=[]), \
                     patch.object(run_snapshots.subprocess, "run", side_effect=[outcome] * len(run_snapshots.scenarios())), \
                     patch("sys.stdout", new_callable=io.StringIO), \
                     patch.dict("os.environ", {"GITHUB_STEP_SUMMARY": ""}), self.assertRaises(SystemExit) as error:
                    run_snapshots.main()
                self.assertEqual(error.exception.code, 1)
                self.assertTrue((out / "summary.md").is_file())

    def test_an_app_that_ends_on_its_own_is_run_again_under_the_debugger_once(self):
        with tempfile.TemporaryDirectory() as directory:
            out, runs = Path(directory) / "run" / "snapshots", []

            def run(command, **options):
                runs.append(command)
                if command[0] == "cdb":
                    options["stdout"].write("ModLoad: a\n== stopped \ufffd\n".encode())
                    return subprocess.CompletedProcess(command, 0)
                return subprocess.CompletedProcess(command, 0xC0000005)

            with patch.object(run_snapshots, "debugger", return_value="cdb"):
                code = self.run_main(out, run, check_result=lambda *_, **__: [], executable=out.parent / "OpenTypeless.exe")
            self.assertEqual(code, 1)
            again = [command for command in runs if command[0] == "cdb"]
            # Page heap is on for that run alone.
            self.assertEqual([command[2] for command in runs if command[0] == "gflags.exe"], ["/enable", "/disable"])
            self.assertEqual(len(again), 1)
            first = run_snapshots.scenarios()[0][0]
            # The same scenario, its pictures away from the ones that are checked.
            self.assertIn("--snapshot-ui", again[0])
            self.assertFalse([argument for argument in again[0] if str(out) in str(argument)])
            self.assertIn("== stopped", (out / f"debugger-{first}.txt").read_text(encoding="utf-8"))

    def test_page_heap_run_fails_only_where_the_app_stopped(self):
        for stops in (False, True):
            with tempfile.TemporaryDirectory() as directory:
                out = Path(directory) / "run" / "snapshots"

                def run(command, **options):
                    if command[0] == "cdb":
                        options["stdout"].write(b"(1.2): C++ EH exception - code e06d7363 (first chance)\n")
                        if stops:
                            options["stdout"].write(b"== stopped\nLast event\n   ExceptionCode: c0000005 (Access violation)\n")
                    return subprocess.CompletedProcess(command, 0)

                with patch.object(run_snapshots, "debugger", return_value="cdb"):
                    self.run_main(out, run, "--page-heap", check_result=lambda *_, **__: [], executable=out.parent / "OpenTypeless.exe")
                summary = (out / "summary.md").read_text(encoding="utf-8")
                self.assertEqual("stopped at c0000005 with page heap on" in summary, stops)

    def run_main(self, out, run, *flags, check_result=None, environ=None, executable=None):
        """run_snapshots.main() with the app replaced by `run` (subprocess.run's stand-in); returns the exit code."""
        out.parent.mkdir(parents=True, exist_ok=True)
        executable = executable or out.parent / "app with spaces"
        executable.parent.mkdir(parents=True, exist_ok=True)
        executable.touch()
        patches = [patch.object(sys, "argv", ["run_snapshots.py", str(executable), str(out), *flags]),
                   patch.object(run_snapshots.subprocess, "run", side_effect=run),
                   patch("sys.stdout", new_callable=io.StringIO),
                   patch.dict("os.environ", {"GITHUB_STEP_SUMMARY": "", **(environ or {})})]
        if check_result is not None:
            patches.append(patch.object(run_snapshots, "check", side_effect=check_result))
        with contextlib.ExitStack() as stack:
            for p in patches:
                stack.enter_context(p)
            try:
                run_snapshots.main()
            except SystemExit as error:
                return error.code
        return 0

    @staticmethod
    def render(command, **_):
        """Stands in for the app: writes the scenario's whole inventory, each image with something visible in it, and a
        live run's Settings windows key (a red close button)."""
        directory, language = Path(command[2]), command[4]
        SnapshotProcessChecks.write_inventory(directory, language, "--live" in command, used="--history-long" in command)
        return subprocess.CompletedProcess(command, 0)

    @staticmethod
    def write_inventory(directory, language, live, key=True, used=False):
        if not live:
            write_layout(directory, language)
            write_sidebar(directory, language)
            # WO-113: both apps write these in every off-screen scenario, empty when nothing is squeezed or clipped
            # (a test that wrote its own keeps them).
            for name in (run_snapshots.SQUEEZED, run_snapshots.CLIPPED):
                if not (directory / name).exists():
                    (directory / name).write_text("", encoding="utf-8")
        for name in inventory(language, live=live, used=used):
            # At a quarter scale (the checks read the scale from the default-size picture): full-size pages in every
            # scenario of every run would make these tests ten times slower.
            image = picture(name, scale=0.25)
            settings = live and name.startswith("settings-")
            (key_window(image, (255, 95, 87) if key else (65, 65, 65)) if settings else image).save(directory / name)
        if not live:
            write_text_rects(directory, inventory(language, live=live, used=used))

    def test_live_scenarios_run_only_when_asked_with_the_apps_live_flag(self):
        for flags, live in (((), False), (("--live",), True)):
            with tempfile.TemporaryDirectory() as directory:
                out = Path(directory) / "snapshots"
                commands = []

                def run(command, **kwargs):
                    commands.append(command)
                    return self.render(command, **kwargs)

                self.assertEqual(self.run_main(out, run, *flags), 0)
                live_runs = [c for c in commands if "--live" in c]
                self.assertEqual(len(commands), len(run_snapshots.LANGUAGES) * len(run_snapshots.THEMES) + 1 + 3 * live)
                self.assertEqual(len(live_runs), 3 * live)
                for command in live_runs:
                    self.assertEqual(command[command.index("--lang") + 1], "en")
                    self.assertEqual(len(list(Path(command[2]).glob("*.png"))), 55)
                self.assertEqual({Path(c[2]).name for c in live_runs},
                                 {"en-light-live", "en-dark-live", "en-light-used-live"} if live else set())
                summary = (out / "summary.md").read_text(encoding="utf-8")
                self.assertEqual("Live (best effort)" in summary, live)

    def test_live_failures_are_reported_but_not_fatal(self):
        for failure in (subprocess.CompletedProcess([], 1), subprocess.TimeoutExpired("app", 120)):
            with tempfile.TemporaryDirectory() as directory:
                out = Path(directory) / "snapshots"

                def run(command, **kwargs):
                    if "--live" not in command:
                        return self.render(command, **kwargs)
                    if isinstance(failure, Exception):
                        raise failure
                    return failure

                self.assertEqual(self.run_main(out, run, "--live"), 0)
                off_screen, live = (out / "summary.md").read_text(encoding="utf-8").split("#### Live (best effort)")
                self.assertIn("en-light-live: missing popover-live.png", live)
                self.assertNotIn("-live", off_screen)
                if isinstance(failure, Exception):
                    # One live hang skips the other live scenario, not the report.
                    self.assertIn("en-light-live: app exceeded", live)
                    self.assertIn("en-dark-live: not run after the hang above", live)
                else:
                    self.assertIn("en-dark-live: app exited with 1", live)

    @staticmethod
    def sections(out):
        """(the off-screen part of the summary, the live part's not-key list, the rest of the live part)."""
        off_screen, live = (out / "summary.md").read_text(encoding="utf-8").split("#### Live (best effort)")
        if "**Not key (fails the run):**" not in live:
            return off_screen, "", live
        intro, rest = live.split("**Not key (fails the run):**")
        not_key, _, best_effort = rest.strip().partition("\n\n")
        return off_screen, not_key, intro + best_effort

    def test_a_live_window_that_isnt_key_fails_the_run(self):
        # The app says so (it stops at the first window that doesn't become key), or the pictures do (grey close buttons).
        def says_so(command, stdout=None, **kwargs):
            if "--live" not in command:
                return self.render(command, **kwargs)
            stdout.write("UI snapshot failed: [not-key] settings-en-home.png: the OpenTypeless window didn't become "
                         "the key window of the active app within 3 s (app active: false, window key: false)\n")
            return subprocess.CompletedProcess(command, 1)

        def grey(command, **kwargs):
            if "--live" not in command:
                return self.render(command, **kwargs)
            self.write_inventory(Path(command[2]), command[4], live=True, key=False)
            return subprocess.CompletedProcess(command, 0)

        for run, expected in ((says_so, "[not-key] settings-en-home.png: the OpenTypeless window"),
                              (grey, f"settings-en-home.png: {NOT_KEY}: the close button")):
            with tempfile.TemporaryDirectory() as directory:
                out = Path(directory) / "snapshots"
                commands = []

                def recorded(command, **kwargs):
                    commands.append(command)
                    return run(command, **kwargs)

                self.assertEqual(self.run_main(out, recorded, "--live"), 1)
                off_screen, not_key, best_effort = self.sections(out)
                self.assertIn(f"en-light-live: {expected}", not_key)
                self.assertIn(f"en-dark-live: {expected}", not_key)
                # The off-screen scenarios aren't touched: all written, all passing, nothing about live among them.
                self.assertNotIn("-live", off_screen)
                self.assertIn(f"All {scenario_pictures()} images decoded", off_screen)
                for scenario, language, *_, live in run_snapshots.scenarios():
                    self.assertEqual(check(out / scenario, language, live, used=scenario == run_snapshots.LIGHT_USED), [],
                                     scenario)
                # A bare binary (not in an .app) has no second try; the other live complaints stay best effort.
                self.assertFalse([c for c in commands if c[0] == "open"])
                self.assertNotIn("not key", best_effort.split("A window that isn't key fails the run")[1]
                                 .replace("tried again", ""))
                if run is says_so:
                    self.assertIn("en-dark-live: app exited with 1", best_effort)
                    self.assertIn("en-dark-live: missing settings-en-home.png", best_effort)

    def bundled(self, directory):
        return Path(directory) / "OpenTypeless.app" / "Contents" / "MacOS" / "OpenTypeless"

    @staticmethod
    def open_arguments(command):
        """The app's own arguments in an `open … --args …` command."""
        return command[command.index("--args") + 1:]

    def test_a_packaged_app_whose_windows_arent_key_is_tried_again_through_launch_services(self):
        with tempfile.TemporaryDirectory() as directory:
            out = Path(directory) / "snapshots"
            opened = []

            def run(command, **kwargs):
                if command[0] == "open":
                    opened.append(command)
                    arguments = self.open_arguments(command)
                    self.write_inventory(Path(arguments[1]), arguments[3], live=True)  # key this time
                    return subprocess.CompletedProcess(command, 0)
                if "--live" in command:
                    self.write_inventory(Path(command[2]), command[4], live=True, key=False)
                    (Path(command[2]) / "stray.png").write_bytes(b"from the first attempt")
                    return subprocess.CompletedProcess(command, 0)
                return self.render(command, **kwargs)

            self.assertEqual(self.run_main(out, run, "--live", executable=self.bundled(directory),
                                           environ={"OPENROUTER_API_KEY": "sk-or-v1-real"}), 0)
            self.assertEqual(len(opened), 3)
            for command in opened:
                arguments = self.open_arguments(command)
                folder = Path(arguments[1])
                self.assertEqual(command[:3], ["open", "-W", "-n"])
                self.assertEqual(command[command.index("--args") - 1], str(Path(directory) / "OpenTypeless.app"))
                self.assertEqual(arguments, ["--snapshot-ui", str(folder), "--lang", "en",
                                             "--dark" if "dark" in folder.name else "--light", "--demo", "--live"])
                env = {value.split("=", 1)[0]: value.split("=", 1)[1]
                       for flag, value in zip(command, command[1:]) if flag == "--env"}
                self.assertEqual(env["OPENTYPELESS_DATA_DIR"], str(out / f"{folder.name}-data"))
                seeded = "dark" in folder.name or folder.name == run_snapshots.LIGHT_USED_LIVE
                self.assertEqual(env.get("OPENROUTER_API_KEY"), run_snapshots.PLACEHOLDER_KEY if seeded else None)
                self.assertEqual(command[command.index("--stderr") + 1], str(folder / "launch.stderr.log"))
                # Only the second attempt's pictures are left, and they pass.
                self.assertEqual(check(folder, "en", live=True), [])
            _, not_key, best_effort = self.sections(out)
            self.assertEqual(not_key, "")
            self.assertIn("en-light-live: tried again through LaunchServices (`open`) after: settings-en-", best_effort)

    def test_launch_services_that_is_not_key_either_or_hangs_still_fails(self):
        for outcome in ("not key", "hang"):
            with tempfile.TemporaryDirectory() as directory:
                out = Path(directory) / "snapshots"
                stopped = []

                def run(command, **kwargs):
                    if command[0] == "pkill":
                        stopped.append(command)
                        return subprocess.CompletedProcess(command, 0)
                    if command[0] == "open":
                        if outcome == "hang":
                            raise subprocess.TimeoutExpired("open", 120)
                        folder = Path(self.open_arguments(command)[1])
                        (folder / "launch.stderr.log").write_text(
                            "UI snapshot failed: [not-key] settings-en-home.png: still in the background\n")
                        return subprocess.CompletedProcess(command, 0)
                    if "--live" in command:
                        self.write_inventory(Path(command[2]), command[4], live=True, key=False)
                        return subprocess.CompletedProcess(command, 0)
                    return self.render(command, **kwargs)

                self.assertEqual(self.run_main(out, run, "--live", executable=self.bundled(directory)), 1)
                off_screen, not_key, best_effort = self.sections(out)
                self.assertNotIn("-live", off_screen)
                if outcome == "hang":
                    # The app `open` started is ended; the first attempt's verdict stands; the other live run is skipped.
                    self.assertEqual(stopped, [["pkill", "-f", str(out / "en-light-live")]])
                    self.assertIn(f"en-light-live: settings-en-home.png: {NOT_KEY}:", not_key)
                    self.assertIn("en-dark-live: not run after the hang above", best_effort)
                else:
                    self.assertEqual(stopped, [])
                    self.assertIn("en-light-live: [not-key] settings-en-home.png: still in the background", not_key)
                    self.assertIn("en-dark-live: [not-key] settings-en-home.png: still in the background", not_key)
                    # The first attempt's grey pictures are gone, not counted against the second.
                    self.assertNotIn(f": {NOT_KEY}: ", not_key)
                    self.assertIn("en-light-live: missing settings-en-home.png", best_effort)

    def test_off_screen_failures_stay_fatal_with_live(self):
        with tempfile.TemporaryDirectory() as directory:
            out = Path(directory) / "snapshots"
            self.assertEqual(self.run_main(out, self.render, "--live",
                                           check_result=lambda d, language, live=False, used=False: [] if live else ["missing x.png"]), 1)
            off_screen, live = (out / "summary.md").read_text(encoding="utf-8").split("#### Live (best effort)")
            self.assertIn("en-light: missing x.png", off_screen)
            self.assertNotIn("missing x.png", live)
        with tempfile.TemporaryDirectory() as directory:
            out = Path(directory) / "snapshots"

            def run(command, **kwargs):
                return subprocess.CompletedProcess(command, 9) if command[4] == "de" else self.render(command, **kwargs)

            self.assertEqual(self.run_main(out, run, "--live"), 1)
            self.assertIn("de-dark: app exited with 9", (out / "summary.md").read_text(encoding="utf-8"))

    def test_contact_sheets_are_written_beside_the_scenario_folders(self):
        with tempfile.TemporaryDirectory() as directory:
            out = Path(directory) / "snapshots"
            self.assertEqual(self.run_main(out, self.render, "--live"), 0)
            for scenario, language, *_, live in run_snapshots.scenarios(live=True):
                sheet = out / f"contact-{scenario}.png"
                self.assertTrue(sheet.is_file(), scenario)
                with Image.open(sheet) as image:
                    image.load()
                    # Half-size 64×40 tiles, four to a row: wider than one tile, taller than one row.
                    self.assertGreater(image.width, 4 * 32)
                    self.assertGreater(image.height, 2 * 20)
                # The scenario's folder holds exactly its inventory (and the log): the check never sees the sheet.
                folder = out / scenario
                used = scenario == run_snapshots.LIGHT_USED
                self.assertEqual({p.name for p in folder.glob("*.png")}, expected_files(language, live, used))
                self.assertEqual(check(folder, language, live, used=used), [])
            self.assertFalse(list(out.glob("*/contact-*.png")))

    def test_contact_sheet_follows_the_inventory_and_skips_what_is_missing(self):
        with tempfile.TemporaryDirectory() as directory:
            folder = Path(directory) / "en-dark"
            folder.mkdir()
            self.assertIsNone(run_snapshots.write_contact_sheet(folder, "en", False, Path(directory) / "none.png"))
            Image.new("RGB", (420, 110), "blue").save(folder / "hud-top.png")
            Image.new("RGB", (960, 660), "red").save(folder / "settings-en-home.png")
            (folder / "hud-error.png").write_bytes(b"not an image")
            sheet = run_snapshots.write_contact_sheet(folder, "en", False, Path(directory) / "contact-en-dark.png")
            gap = run_snapshots.SHEET_GAP
            with Image.open(sheet) as image:
                image = image.convert("RGB")
                self.assertEqual(image.getpixel((0, 0)), run_snapshots.SHEET_BACKGROUND)
                self.assertEqual(image.getpixel((gap + 10, gap + 10)), (255, 0, 0))  # Home first, as in the inventory
                self.assertEqual(image.getpixel((gap + 480 + gap + 10, gap + 10)), (0, 0, 255))
                self.assertEqual(image.width, gap + 2 * (480 + gap))  # two tiles in the row, at half size

    def test_en_light_used_is_one_seeded_light_scenario_with_the_full_inventory(self):
        for live in (False, True):
            runs = [run for run in run_snapshots.scenarios(live=live) if run[0] == run_snapshots.LIGHT_USED]
            self.assertEqual(runs, [(run_snapshots.LIGHT_USED, "en", "light", True, False)])
        # The other light scenarios stay the first run; every dark one is seeded.
        for name, _, theme, seeded, _ in run_snapshots.scenarios(live=True):
            self.assertEqual(seeded, theme == "dark" or name in (run_snapshots.LIGHT_USED, run_snapshots.LIGHT_USED_LIVE),
                             name)
        # Round 9 (WO-42): its live twin, so History and Home are seen in use through the window server in light.
        self.assertEqual([run for run in run_snapshots.scenarios(live=True) if run[0] == run_snapshots.LIGHT_USED_LIVE],
                         [(run_snapshots.LIGHT_USED_LIVE, "en", "light", True, True)])
        self.assertEqual([run for run in run_snapshots.scenarios() if run[0] == run_snapshots.LIGHT_USED_LIVE], [])
        with tempfile.TemporaryDirectory() as directory:
            out = Path(directory) / "snapshots"
            commands = []

            def run(command, env=None, **kwargs):
                commands.append((command, env))
                return self.render(command, **kwargs)

            self.assertEqual(self.run_main(out, run), 0)
            used = [(command, env) for command, env in commands if Path(command[2]).name == run_snapshots.LIGHT_USED]
            self.assertEqual(len(used), 1)
            command, env = used[0]
            self.assertEqual(command[1:], ["--snapshot-ui", str(out / run_snapshots.LIGHT_USED), "--lang", "en",
                                           "--light", "--demo", "--bottom", "--crowded", "--history-long"])
            self.assertEqual(env["OPENROUTER_API_KEY"], run_snapshots.PLACEHOLDER_KEY)
            # Seeded with the same sample data as the dark scenarios, today included.
            usage = json.loads((out / f"{run_snapshots.LIGHT_USED}-data" / "usage.json").read_text(encoding="utf-8"))
            self.assertIn(datetime.now().astimezone().strftime("%Y-%m-%d"), usage["days"])
            self.assertTrue((out / f"{run_snapshots.LIGHT_USED}-data" / "Sessions").is_dir())
            self.assertFalse((out / "en-light-data" / "usage.json").exists())
            # The full inventory, its contact sheet, and counted in the summary.
            self.assertEqual({p.name for p in (out / run_snapshots.LIGHT_USED).glob("*.png")},
                             expected_files("en", used=True))
            # WO-64: its data has the long dictation clean-up rewrote; the dark scenarios' don't.
            self.assertEqual(len(list((out / f"{run_snapshots.LIGHT_USED}-data" / "Sessions").iterdir())),
                             len(run_snapshots.SAMPLE_DICTATIONS) + 1)
            self.assertEqual(len(list((out / "en-dark-data" / "Sessions").iterdir())), len(run_snapshots.SAMPLE_DICTATIONS))
            self.assertFalse([c for c, _ in commands if "--history-long" in c and Path(c[2]).name != run_snapshots.LIGHT_USED])
            self.assertTrue((out / f"contact-{run_snapshots.LIGHT_USED}.png").is_file())
            summary = (out / "summary.md").read_text(encoding="utf-8")
            self.assertIn(run_snapshots.LIGHT_USED, summary)
            self.assertIn(f"All {scenario_pictures()} images decoded", summary)

    def test_windows_trimmed_text_is_in_the_summary_and_required(self):
        # WO-55: the Windows app writes trimmed.txt (every text cut off with "…") and window-sizes.txt beside the
        # pictures; the summary lists both. A scenario that ends cleanly without trimmed.txt fails; the macOS app
        # writes none and isn't asked for one.
        many = [f"wide-en-home.png\tCaption {index} that is cut off" for index in range(run_snapshots.TRIMMED_SHOWN + 3)]
        for windows, written, code in ((True, True, 0), (True, False, 1), (False, False, 0)):
            with tempfile.TemporaryDirectory() as directory:
                out = Path(directory) / "snapshots"

                def run(command, **kwargs):
                    folder = Path(command[2])
                    if written:
                        lines = many if folder.name == "en-light" else []
                        (folder / run_snapshots.TRIMMED).write_text("\n".join(lines), encoding="utf-8")
                        (folder / run_snapshots.WINDOW_SIZES).write_text(
                            "en: work area 1920 × 1160 px at (0, 0), scale 1\n"
                            "wide-en-home: asked 1600 × 1000 DIP; window 1600 × 1000 px, client 1584 × 992 px\n",
                            encoding="utf-8")
                    return self.render(command, **kwargs)

                executable = Path(directory) / "app" / ("OpenTypeless.exe" if windows else "OpenTypeless")
                self.assertEqual(self.run_main(out, run, executable=executable), code, (windows, written))
                summary = (out / "summary.md").read_text(encoding="utf-8")
                self.assertEqual("Trimmed text (Windows" in summary, windows)
                if windows and written:
                    self.assertIn(f"**en-light**: {len(many)} trimmed, 0 expected — wide-en-home: asked 1600 × 1000 DIP",
                                  summary)
                    self.assertIn("`wide-en-home.png`: Caption 0 that is cut off", summary)
                    self.assertNotIn(f"Caption {run_snapshots.TRIMMED_SHOWN} that", summary)
                    self.assertIn(f"… and 3 more in `en-light/{run_snapshots.TRIMMED}`", summary)
                    self.assertIn("**en-dark**: 0 trimmed, 0 expected", summary)
                if windows and not written:
                    self.assertIn(f"en-light: missing {run_snapshots.TRIMMED}", summary)

    def test_expected_trims_are_listed_apart(self):
        # WO-72: a trimmed.txt line tagged `expected` (a dictation's preview, meant to be cut) is counted and listed
        # under its own heading, after the trims nobody meant, so dozens of previews don't hide one real trim.
        previews = [f"wide-en-history.png\tDictation {index} that goes on\texpected" for index in range(30)]
        for windows in (True, False):
            with tempfile.TemporaryDirectory() as directory:
                out = Path(directory) / "snapshots"

                def run(command, **kwargs):
                    folder = Path(command[2])
                    lines = ["default-de-models.png\tIn $0.825 · Out $4.13 / 1M tokens", *previews] \
                        if folder.name == "en-dark" else []
                    (folder / run_snapshots.TRIMMED).write_text("\n".join(lines), encoding="utf-8")
                    return self.render(command, **kwargs)

                executable = Path(directory) / "app" / ("OpenTypeless.exe" if windows else "OpenTypeless")
                self.assertEqual(self.run_main(out, run, executable=executable), 0, windows)
                summary = (out / "summary.md").read_text(encoding="utf-8")
                self.assertIn("**en-dark**: 1 trimmed, 30 expected", summary)
                self.assertIn("  - Trimmed (unexpected): 1\n    - `default-de-models.png`: In $0.825 · Out $4.13 / 1M "
                              "tokens\n  - Trimmed (expected: dictation previews): 30\n", summary)
                self.assertIn("`wide-en-history.png`: Dictation 0 that goes on", summary)
                self.assertNotIn(f"Dictation {run_snapshots.EXPECTED_SHOWN} that", summary)
                self.assertIn(f"… and {30 - run_snapshots.EXPECTED_SHOWN} more in `en-dark/{run_snapshots.TRIMMED}`",
                              summary)
                self.assertNotIn("\texpected", summary)
                self.assertIn("**en-light**: 0 trimmed, 0 expected", summary)
                self.assertIn("  - Trimmed (unexpected): 0\n  - Trimmed (expected: dictation previews): 0", summary)

    def test_windows_word_breaks_are_reported_only(self):
        # WO-63: the Windows app writes wordbreaks.txt (every wrapped text broken inside a word); the summary lists it,
        # and neither a break nor a missing file fails the run.
        for written in (True, False):
            with tempfile.TemporaryDirectory() as directory:
                out = Path(directory) / "snapshots"

                def run(command, **kwargs):
                    folder = Path(command[2])
                    (folder / run_snapshots.TRIMMED).write_text("", encoding="utf-8")
                    if written:
                        lines = ["default-fr-shortcut.png\tTouche d'envoi\td'envoi"] if folder.name == "fr-light" else []
                        (folder / run_snapshots.WORD_BREAKS).write_text("\n".join(lines), encoding="utf-8")
                    return self.render(command, **kwargs)

                executable = Path(directory) / "app" / "OpenTypeless.exe"
                self.assertEqual(self.run_main(out, run, executable=executable), 0, written)
                summary = (out / "summary.md").read_text(encoding="utf-8")
                self.assertIn("Broken inside a word (Windows", summary)
                if written:
                    self.assertIn("**fr-light**: 1 broken", summary)
                    self.assertIn("`default-fr-shortcut.png`: Touche d'envoi (“d'envoi”)", summary)
                    self.assertIn("**en-light**: 0 broken", summary)
                else:
                    self.assertIn(f"**en-light**: no `{run_snapshots.WORD_BREAKS}`", summary)

    def test_macos_trimmed_and_broken_texts_are_reported_only(self):
        # WO-66: the macOS app writes trimmed.txt and wordbreaks.txt from its probed texts (FitProbe.swift); the summary
        # lists them under macOS headings, and neither an entry nor a missing file fails the run.
        for written in (True, False):
            with tempfile.TemporaryDirectory() as directory:
                out = Path(directory) / "snapshots"

                def run(command, **kwargs):
                    folder = Path(command[2])
                    if written:
                        cut = ["popover-de.png\tWährend du sprichst"] if folder.name == "de-light" else []
                        (folder / run_snapshots.TRIMMED).write_text("\n".join(cut), encoding="utf-8")
                        broken = ["popover-de.png\tBereinigung\tBereinigung"] if folder.name == "de-dark" else []
                        (folder / run_snapshots.WORD_BREAKS).write_text("\n".join(broken), encoding="utf-8")
                    return self.render(command, **kwargs)

                executable = Path(directory) / "app" / "OpenTypeless"
                self.assertEqual(self.run_main(out, run, executable=executable), 0, written)
                summary = (out / "summary.md").read_text(encoding="utf-8")
                self.assertNotIn("(Windows, report only)", summary)
                self.assertEqual("Trimmed text (macOS, report only)" in summary, written)
                self.assertEqual("Broken inside a word (macOS, report only)" in summary, written)
                if written:
                    self.assertIn("**de-light**: 1 trimmed, 0 expected", summary)
                    self.assertIn("`popover-de.png`: Während du sprichst", summary)
                    self.assertIn("**de-dark**: 1 broken", summary)
                    self.assertIn("`popover-de.png`: Bereinigung (“Bereinigung”)", summary)
                    self.assertIn("**en-light**: 0 trimmed", summary)

    def test_squeezed_and_clipped_texts_are_in_the_summary_and_required(self):
        # WO-113: both apps write squeezed.txt and clipped.txt in every off-screen scenario; the summary lists them, and
        # an off-screen scenario that ends cleanly without them fails.
        for windows in (True, False):
            for written, code in ((True, 0), (False, 1)):
                with tempfile.TemporaryDirectory() as directory:
                    out = Path(directory) / "snapshots"

                    def run(command, **kwargs):
                        folder = Path(command[2])
                        (folder / run_snapshots.TRIMMED).write_text("", encoding="utf-8")
                        if written:
                            squeezed = (["default-de-modes.png\tSprich in jeder Sprache\t7\t70"]
                                        if folder.name == "de-light" else [])
                            (folder / run_snapshots.SQUEEZED).write_text("\n".join(squeezed), encoding="utf-8")
                            clipped = (["onboarding-fr-4.png\tPlus :\tout of 0…624: -31…12"]
                                       if folder.name == "fr-light" else [])
                            (folder / run_snapshots.CLIPPED).write_text("\n".join(clipped), encoding="utf-8")
                        result = self.render(command, **kwargs)
                        if not written and "--live" not in command:
                            (folder / run_snapshots.SQUEEZED).unlink()
                            (folder / run_snapshots.CLIPPED).unlink()
                        return result

                    executable = Path(directory) / "app" / ("OpenTypeless.exe" if windows else "OpenTypeless")
                    self.assertEqual(self.run_main(out, run, executable=executable), code, (windows, written))
                    summary = (out / "summary.md").read_text(encoding="utf-8")
                    platform = "Windows" if windows else "macOS"
                    self.assertIn(f"#### Squeezed text ({platform})", summary)
                    self.assertIn(f"#### Clipped text ({platform})", summary)
                    if written:
                        self.assertIn("**de-light**: 1", summary)
                        self.assertIn("`default-de-modes.png`: Sprich in jeder Sprache (7 · 70)", summary)
                        self.assertIn("`onboarding-fr-4.png`: Plus : (out of 0…624: -31…12)", summary)
                    else:
                        self.assertIn(f"en-light: missing {run_snapshots.SQUEEZED}", summary)
                        self.assertIn(f"en-light: missing {run_snapshots.CLIPPED}", summary)

    def test_only_the_seeded_scenarios_get_the_placeholder_key(self):
        with tempfile.TemporaryDirectory() as directory:
            out = Path(directory) / "snapshots"
            keys = {}

            def run(command, env=None, **kwargs):
                keys[Path(command[2]).name] = env.get("OPENROUTER_API_KEY")
                return self.render(command, **kwargs)

            # A developer's own key in the caller's environment reaches none of them.
            self.assertEqual(self.run_main(out, run, "--live", environ={"OPENROUTER_API_KEY": "sk-or-v1-real"}), 0)
            self.assertEqual(len(keys), len(run_snapshots.scenarios(live=True)))
            for scenario, key in keys.items():
                seeded = "-dark" in scenario or scenario in (run_snapshots.LIGHT_USED, run_snapshots.LIGHT_USED_LIVE)
                self.assertEqual(key, run_snapshots.PLACEHOLDER_KEY if seeded else None, scenario)

    def test_sample_data_is_what_both_apps_read(self):
        with tempfile.TemporaryDirectory() as directory:
            data = Path(directory) / "en-dark-data"
            run_snapshots.seed_sample_data(data)
            usage = json.loads((data / "usage.json").read_text(encoding="utf-8"))
            self.assertEqual(usage["version"], 1)
            self.assertGreater(len(usage["days"]), 60)
            for day, totals in usage["days"].items():
                self.assertRegex(day, r"^\d{4}-\d{2}-\d{2}$")
                # Every key: Swift's decoder takes none of them as optional.
                self.assertEqual(set(totals), {"words", "dictations", "seconds", "sttCost", "polishCost", "unpriced"})
            sessions = sorted((data / "Sessions").iterdir())
            self.assertEqual(len(sessions), len(run_snapshots.SAMPLE_DICTATIONS))
            for folder in sessions:
                record = json.loads((folder / "session.json").read_text(encoding="utf-8"))
                self.assertEqual(record["id"], folder.name)
                self.assertRegex(record["date"], r"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}Z$")
                self.assertLessEqual({"duration", "status", "rawText", "polishedText", "chunkTexts"}, set(record))
            # Clean-up changed two of them, so History has a raw transcript that differs from the text (the newest,
            # which History selects, among them); the rest went in as heard.
            records = [json.loads((folder / "session.json").read_text(encoding="utf-8")) for folder in sessions]
            changed = [r for r in records if r["rawText"] != r["polishedText"]]
            self.assertEqual(len(changed), 2)
            newest = max(records, key=lambda r: r["date"])
            self.assertTrue(newest["rawText"].startswith("Um, let's move"))
            self.assertEqual(newest["polishedText"], "Let's move the launch to Friday at 3, and post the notes on GitHub.")
            for _, _, text, raw in run_snapshots.SAMPLE_DICTATIONS:
                match = next(r for r in records if r["polishedText"] == text)
                self.assertEqual(match["rawText"], raw or text)
            # The newest, which History selects, has a recording (so its detail shows Re-transcribe and the recording
            # menu): 2 s of silence, mono 16-bit PCM at 16 kHz. The others are text only.
            # The newest has its timing in full, so History's Details list shows; every timing is one both apps read.
            self.assertEqual(newest["timing"], run_snapshots.SAMPLE_TIMINGS[0.4])
            timed = [r for r in records if "timing" in r]
            self.assertEqual(len(timed), len(run_snapshots.SAMPLE_TIMINGS))
            known = {"transcription", "transcriptionBackupChunks", "polishFirstToken", "polish", "polishModel", "usedBackup",
                     "speculativeTail", "lastChunkRoute", "polishHeadStart", "usedContext", "delivered", "delivery"}
            for r in timed:
                self.assertLessEqual(set(r["timing"]), known)
                self.assertIn(r["timing"]["delivery"], ("pasted", "scratchpad", "copied", "failed"))
            recorded = [folder for folder in sessions if (folder / "audio.wav").exists()]
            self.assertEqual([folder.name for folder in recorded], [newest["id"]])
            with wave.open(str(recorded[0] / "audio.wav"), "rb") as audio:
                self.assertEqual((audio.getnchannels(), audio.getsampwidth(), audio.getframerate()), (1, 2, 16_000))
                self.assertEqual(audio.getnframes(), 2 * 16_000)
                self.assertEqual(set(audio.readframes(audio.getnframes())), {0})

    def test_only_english_and_german_scenarios_ask_for_the_pages_scrolled(self):
        with tempfile.TemporaryDirectory() as directory:
            out = Path(directory) / "snapshots"
            commands = []

            def run(command, **kwargs):
                commands.append(command)
                return self.render(command, **kwargs)

            self.assertEqual(self.run_main(out, run, "--live"), 0)
            self.assertEqual(len(commands), len(run_snapshots.scenarios(live=True)))
            for command in commands:
                language, live = command[4], "--live" in command
                self.assertEqual("--bottom" in command, language in ("en", "de") and not live, command)
                self.assertEqual("--links" in command, language in ("de", "fr") and not live, command)
                self.assertEqual("--crowded" in command, language == "en" and not live, command)


class EvaluationFixtureChecks(unittest.TestCase):
    def test_both_evaluation_sets_have_unique_ids_and_valid_assertions(self):
        for path in sorted((ROOT / "eval").glob("polish-*.json")):
            cases = json.loads(path.read_text())
            self.assertTrue(cases, path)
            ids = set()
            for case in cases:
                self.assertIsInstance(case["id"], str)
                self.assertNotIn(case["id"], ids)
                ids.add(case["id"])
                self.assertIsInstance(case["input"], str)
                self.assertTrue(case["input"].strip())
                for field in ("mustContain", "mustNotContain"):
                    self.assertIsInstance(case.get(field, []), list)
                    self.assertTrue(all(isinstance(s, str) and s for s in case.get(field, [])))
                self.assertIsInstance(case.get("anyOf", []), list)
                for group in case.get("anyOf", []):
                    self.assertIsInstance(group, list)
                    self.assertTrue(group)
                    self.assertTrue(all(isinstance(s, str) and s for s in group))


class PackagingChecks(unittest.TestCase):
    def setUp(self):
        spec = importlib.util.spec_from_file_location("render", ROOT / "packaging/render.py")
        self.render = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(self.render)
        self.release = {"published_at": "2026-10-02T00:00:00Z", "assets": [
            {"name": f"OpenTypeless-1.2.3-{suffix}", "digest": "sha256:" + "ab" * 32}
            for suffix in self.render.FILES.values()
        ]}

    def render_release(self, directory, tag="v1.2.3"):
        with patch.object(self.render, "request", return_value=io.BytesIO(json.dumps(self.release).encode())), \
             patch.object(sys, "argv", ["render.py", tag, directory]), patch("sys.stdout", new_callable=io.StringIO):
            self.render.main()

    def test_templates_render_for_all_supported_tag_prefixes(self):
        for tag in ("1.2.3", "v1.2.3", "V1.2.3"):
            with tempfile.TemporaryDirectory() as directory:
                self.render_release(directory, tag)
                files = list(Path(directory).rglob("*.*"))
                self.assertEqual(len(files), 5)
                for path in files:
                    text = path.read_text()
                    self.assertNotRegex(text, r"@[A-Z0-9_]+@")
                    self.assertIn("1.2.3", text)
                cask = (Path(directory) / "homebrew/opentypeless.rb").read_text()
                self.assertIn("ab" * 32, cask)
                installer = (Path(directory) / "winget/TylerHong.OpenTypeless.installer.yaml").read_text()
                self.assertIn("AB" * 32, installer)
                self.assertIn(f"/download/{tag}/", installer)

    def test_draft_prerelease_and_missing_asset_are_rejected(self):
        for invalid in ({"draft": True}, {"prerelease": True}, {"assets": []}):
            original = self.release.copy()
            self.release.update(invalid)
            with tempfile.TemporaryDirectory() as directory, self.assertRaises(SystemExit):
                self.render_release(directory)
            self.release = original


class TranslationTableChecks(unittest.TestCase):
    def setUp(self):
        spec = importlib.util.spec_from_file_location("swift_table", ROOT / "i18n/swift_table.py")
        self.swift_table = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(self.swift_table)

    def test_raw_string_delimiter_outnumbers_any_run_of_hashes(self):
        text = '{\n  "C# and \\"##1\\"": {"ja": "#"}\n}\n'
        swift = self.swift_table.render(text)
        self.assertIn('static let json = ###"""\n' + text + '\n"""###\n', swift)
        self.assertIn('json = #"""', self.swift_table.render("{}\n"))

    def test_committed_swift_file_matches_strings_json(self):
        self.assertEqual(self.swift_table.current(), self.swift_table.expected())


class FormOfAddressChecks(unittest.TestCase):
    """i18n/check.py reports a translation that addresses the user with the form its language doesn't use."""

    def setUp(self):
        sys.path.insert(0, str(ROOT / "i18n"))
        self.addCleanup(sys.path.remove, str(ROOT / "i18n"))
        spec = importlib.util.spec_from_file_location("i18n_check", ROOT / "i18n/check.py")
        self.check = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(self.check)

    def problems(self, language, text):
        return self.check.address_problems({"Key": {language: text}})

    def test_the_other_form_is_reported(self):
        self.assertEqual(len(self.problems("de", "Halte Fn und sprich. Wählen Sie einen Ordner.")), 1)
        self.assertEqual(len(self.problems("de", "Lass los, und der Text erscheint an Ihrem Cursor.")), 1)
        self.assertEqual(len(self.problems("es", "Pulsa la tecla; usted puede cambiarla.")), 1)
        self.assertEqual(len(self.problems("fr", "Tu peux changer le raccourci.")), 1)
        self.assertEqual(len(self.problems("fr", "Ouvre-le et t'es prêt.")), 1)
        self.assertEqual(len(self.problems("pt", "O teu vocabulário")), 1)
        self.assertEqual(len(self.problems("ru", "Твой словарь")), 1)

    def test_the_usual_form_quotes_and_other_meanings_pass(self):
        self.assertEqual(self.problems("de", "Halte {0} gedrückt und sprich. Dein Text erscheint am Cursor."), [])
        self.assertEqual(self.problems("de", "Sie wirken zwischen Diktaten. Die Datei: Sie ist beschädigt."), [])
        self.assertEqual(self.problems("de", "Sag, wie er sich ändern soll („Können Sie das kürzen?“)."), [])
        self.assertEqual(self.problems("es", "Tu vocabulario se envía; «¿podría usted repetirlo?»"), [])
        self.assertEqual(self.problems("fr", "Garde mon ton décontracté"), [])
        self.assertEqual(self.problems("fr", "Vos dictées et votre ton"), [])
        self.assertEqual(self.problems("pt", "Seu vocabulário te ajuda"), [])
        self.assertEqual(self.problems("ru", "Ваш словарь"), [])

    def test_allowed_keys_are_skipped(self):
        self.check.ADDRESS_ALLOWED.add("Key")
        self.assertEqual(self.problems("de", "Wählen Sie einen Ordner."), [])

    def test_strings_json_uses_one_form_per_language(self):
        with open(ROOT / "i18n/strings.json", encoding="utf-8") as f:
            self.assertEqual(self.check.address_problems(json.load(f)), [])


class DictationChecks(unittest.TestCase):
    """The fake provider and the end-to-end check must notice a lost, repeated or cut word, not just a crash."""

    def post(self, server, path, body, key=fake_provider.API_KEY):
        request = urllib.request.Request(server.base_url + path, data=json.dumps(body).encode(), method="POST",
                                         headers={"Authorization": f"Bearer {key}", "Content-Type": "application/json"})
        try:
            with urllib.request.urlopen(request, timeout=10) as response:
                return response.status, response.read().decode()
        except urllib.error.HTTPError as error:
            return error.code, error.read().decode()

    def wav(self, words):
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / "words.wav"
            dictation_audio.write(path, words)
            return base64.b64encode(path.read_bytes()).decode()

    def test_transcribes_the_words_in_the_audio_after_one_503(self):
        words = dictation_audio.script(12)
        body = {"model": "m", "input_audio": {"data": self.wav(words), "format": "wav"}}
        with fake_provider.Server() as server:
            self.assertEqual(self.post(server, "/audio/transcriptions", body)[0], 503)
            status, text = self.post(server, "/audio/transcriptions", body)
            self.assertEqual(self.post(server, "/audio/transcriptions", body, key="wrong")[0], 401)
        self.assertEqual(status, 200)
        self.assertEqual(json.loads(text)["text"].split(), words)

    def test_a_word_cut_in_half_is_not_transcribed_as_that_word(self):
        samples = dictation_audio.samples(["typeless"])
        burst = next(i for i, s in enumerate(samples) if s)
        self.assertEqual(fake_provider.transcribe(samples[:burst + 1600]), "?")

    def test_streamed_clean_up_reassembles_split_utf8(self):
        with fake_provider.Server() as server:
            status, text = self.post(server, "/chat/completions", {"stream": True, "messages": [
                {"role": "user", "content": "<transcript>\n语音 输入\n</transcript>\n\n(reminder)"}]})
        self.assertEqual(status, 200)
        deltas = [json.loads(line[6:])["choices"][0]["delta"].get("content", "")
                  for line in text.splitlines() if line.startswith("data: {")]
        self.assertEqual("".join(deltas), fake_provider.polished("语音 输入"))

    def run_log(self, *texts, failed=True):
        log = [{"method": "POST", "path": "/api/v1/audio/transcriptions", "authorized": True, "seconds": 20.0,
                "status": 503}] if failed else []
        log += [{"method": "POST", "path": "/api/v1/audio/transcriptions", "authorized": True, "seconds": 20.0,
                 "status": 200, "text": t} for t in texts]
        return log

    def output(self, raw, cleaned=None):
        cleaned = fake_provider.polished(raw) if cleaned is None else cleaned
        return (f"\n===== Raw transcript ({len(raw)} chars) =====\n{raw}\n\n"
                f"===== Cleaned up ({len(cleaned)} chars) =====\n{cleaned}\n\n")

    def polish_log(self, raw):
        return [{"method": "POST", "path": "/api/v1/chat/completions", "authorized": True, "transcript": raw}]

    def test_a_faithful_run_passes(self):
        words = ["open", "语音", "works", "today"]
        raw = "open 语音 works today"
        log = self.run_log("open 语音", "works today") + self.polish_log(raw)
        self.assertEqual(run_dictation.check(0, self.output(raw), log, words), [])

    def test_lost_repeated_or_reordered_words_fail(self):
        words = ["open", "语音", "works", "today"]
        for raw in ("open 语音 today", "open 语音 works works today", "语音 open works today"):
            log = self.run_log("a", "b") + self.polish_log(raw)
            self.assertTrue(run_dictation.check(0, self.output(raw), log, words), raw)

    def test_no_retry_wrong_clean_up_and_crash_fail(self):
        words, raw = ["open", "works"], "open works"
        good = self.run_log("open", "works") + self.polish_log(raw)
        self.assertTrue(run_dictation.check(0, self.output(raw), self.run_log("open", "works", failed=False)
                                            + self.polish_log(raw), words))
        self.assertTrue(run_dictation.check(0, self.output(raw, "open works"), good, words))
        self.assertTrue(run_dictation.check(0, self.output(raw), self.run_log("open", "works"), words))
        self.assertTrue(run_dictation.check(2, self.output(raw), good, words))
        self.assertTrue(run_dictation.check(0, "", good, words))

    def test_macos_settings_reach_user_defaults_as_property_lists(self):
        arguments, _ = run_dictation.command(Path("/Apps/OpenTypeless"), Path("a.wav"),
                                             run_dictation.settings("http://127.0.0.1:1/api/v1"), Path("data"))
        self.assertIn("-baseURLs", arguments)
        self.assertEqual(arguments[arguments.index("-baseURLs") + 1], '{"openrouter" = "http://127.0.0.1:1/api/v1";}')
        self.assertEqual(arguments[arguments.index("-sttBackupEnabled") + 1], "NO")


class MeasurementChecks(unittest.TestCase):
    """WO-208: what the user waits for is measured and told; the fence is off until its numbers are in."""

    def budgets(self, **measured):
        budgets = json.loads(run_measurements.BUDGETS.read_text(encoding="utf-8"))
        for key, value in measured.items():
            budgets[key]["measured"]["windows"] = value
        return budgets

    def times(self, **changed):
        times = {key: [float(budget["target"]) / 4] * count for (key, _, count, _), budget in
                 zip(run_measurements.METRICS, (self.budgets()[key] for key, *_ in run_measurements.METRICS))}
        return times | changed

    def report(self, times, budgets, problems=(), notes=()):
        """(whether it passes, the table, what was printed, measurements.json)"""
        with tempfile.TemporaryDirectory() as folder:
            output, summary = Path(folder), Path(folder) / "step.md"
            printed = io.StringIO()
            with patch.dict(os.environ, {"GITHUB_STEP_SUMMARY": str(summary)}), contextlib.redirect_stdout(printed):
                passes = run_measurements.report("windows", times, list(notes), list(problems), budgets, output)
            return (passes, summary.read_text(encoding="utf-8"), printed.getvalue(),
                    json.loads((output / "measurements.json").read_text(encoding="utf-8")))

    def test_the_orders_targets_are_in_the_file(self):
        budgets = self.budgets()
        self.assertEqual({key: budgets[key]["target"] for key, *_ in run_measurements.METRICS},
                         {"release_to_request": 30, "press_to_request": 130, "last_token_to_text": 50, "settings_open": 300, "words_open": 150,
                          "words_keystroke": 16, "history_open": 300})
        self.assertEqual(set(budgets), {"about"} | {key for key, *_ in run_measurements.METRICS})
        for key, *_ in run_measurements.METRICS:
            self.assertEqual(set(budgets[key]["measured"]), set(run_measurements.PLATFORMS), key)

    def test_percentiles_are_values_that_were_measured(self):
        self.assertEqual(run_measurements.percentile(range(1, 31), 0.95), 29)
        self.assertEqual(run_measurements.percentile(range(1, 11), 0.95), 10)
        self.assertEqual(run_measurements.percentile([7], 0.95), 7)
        self.assertEqual(run_measurements.summarize([3, 1, 2]), {"median": 2, "p95": 3, "max": 3, "count": 3})

    def test_without_a_measured_value_a_slow_number_is_only_told(self):
        budgets = self.budgets(**{key: None for key, *_ in run_measurements.METRICS})
        passes, table, printed, saved = self.report(self.times(settings_open=[5000.0] * 10), budgets)
        self.assertTrue(passes)
        self.assertIn("| Settings opens | 5000.0 ms | 5000.0 ms | 300 ms | median 5000.0 ms | off | ⚠️ over target |", table)
        self.assertNotIn("::error", printed)
        self.assertEqual(saved["summary"]["settings_open"]["median"], 5000)
        self.assertEqual(saved["failed"], [])

    def test_a_run_without_numbers_is_seen_but_fails_nothing_while_the_fence_is_off(self):
        budgets = self.budgets(**{key: None for key, *_ in run_measurements.METRICS})
        times = self.times()
        del times["history_open"]
        passes, table, printed, saved = self.report(times, budgets, problems=["The windows: the app ended with 3: boom"])
        self.assertTrue(passes)
        self.assertIn("❌ no numbers", table)
        self.assertIn("- ❌ The windows: the app ended with 3: boom", table)
        self.assertIn("::error title=Measurements (windows)::The windows: the app ended with 3: boom", printed)
        self.assertEqual(saved["problems"], ["The windows: the app ended with 3: boom"])
        # Without a reason it's said all the same.
        self.assertIn("::error title=Measurements (windows)::History opens (5,000 dictations): no numbers",
                      self.report(times, budgets)[2])

    def test_the_fence_holds_25_percent_over_the_measured_value(self):
        budgets = self.budgets(settings_open=200, release_to_request=8)
        self.assertTrue(self.report(self.times(settings_open=[249.0] * 10), budgets)[0])
        passes, table, printed, _ = self.report(self.times(settings_open=[251.0] * 10), budgets)
        self.assertFalse(passes)
        self.assertIn("❌ slower than it was", table)
        self.assertIn("::error title=Measurements (windows)::Settings opens: median 251.0 ms, was 200 ms", printed)
        # One slow opening of ten isn't the app getting slower; a small number has 5 ms to move in.
        self.assertTrue(self.report(self.times(settings_open=[200.0] * 9 + [900.0]), budgets)[0])
        self.assertTrue(self.report(self.times(release_to_request=[12.9] * 30), budgets)[0])
        self.assertFalse(self.report(self.times(release_to_request=[13.1] * 30), budgets)[0])
        # And no number at all doesn't get past it, whatever the reason.
        self.assertFalse(self.report(self.times(settings_open=[]), budgets, problems=["The windows: nothing after 75 s"])[0])
        # The other platform's isn't this one's.
        self.assertEqual(run_measurements.judge("macos", self.times(settings_open=[900.0] * 10), budgets)[1], [])

    def dictation(self, start=100.0, raw=None):
        raw = " ".join(run_measurements.SPOKEN) if raw is None else raw
        line = {"pressed": start - 0.1, "released": start, "ready": start + 0.1, "raw": raw, "text": fake_provider.polished(raw)}
        return line, [{"time": start + 0.004, "answered": start + 0.02}, {"time": start + 0.022, "last_token": start + 0.09}]

    def test_the_two_clocks_stamps_make_the_waits(self):
        first, log = self.dictation()
        second, more = self.dictation(200.0)
        times = run_measurements.join([first, second], [{"time": 50.0, "answered": 50.1}, *log, *more])
        for key, expected in (("release_to_request", 4), ("press_to_request", 104), ("last_token_to_text", 10), ("transcript_to_clean_up", 2)):
            self.assertEqual([round(value, 6) for value in times[key]], [expected] * 2, key)

    def test_stamps_that_dont_fit_give_no_number(self):
        line, log = self.dictation()
        for lines, entries in (([line], log[:1]), ([line], log[1:]), ([line], [log[0], *log]),
                               ([line], [entry | {"time": entry["time"] + 50} for entry in log]),
                               ([self.dictation(raw="open")[0]], log), ([line | {"text": "open"}], log)):
            with self.assertRaises(ValueError):
                run_measurements.join(lines, entries)

    def test_the_provider_stamps_whole_events_when_measuring(self):
        with fake_provider.Server(measuring=True) as server:
            with tempfile.TemporaryDirectory() as directory:
                path = Path(directory) / "words.wav"
                seconds = dictation_audio.write(path, run_measurements.SPOKEN, run_measurements.LEAD_SECONDS, tail=0)
                audio = base64.b64encode(path.read_bytes()).decode()
            before = time.perf_counter()
            status, text = DictationChecks.post(self, server, "/audio/transcriptions",
                                                {"model": "m", "input_audio": {"data": audio, "format": "wav"}})
            self.assertEqual((status, json.loads(text)["text"].split()), (200, run_measurements.SPOKEN))
            status, text = DictationChecks.post(self, server, "/chat/completions", {"stream": True, "messages": [
                {"role": "user", "content": "<transcript>\nopen 很\n</transcript>"}]})
            after = time.perf_counter()
        self.assertLess(seconds, 2)
        speech, clean_up = server.log
        self.assertTrue(before <= speech["time"] <= speech["answered"] <= clean_up["time"] <= clean_up["last_token"] <= after)
        self.assertEqual(status, 200)
        deltas = [json.loads(line[6:])["choices"][0]["delta"].get("content", "")
                  for line in text.splitlines() if line.startswith("data: {")]
        self.assertEqual("".join(deltas), fake_provider.polished("open 很"))
        self.assertTrue(text.endswith("data: [DONE]\n\n"))

    def test_the_windows_are_measured_with_what_was_asked_for(self):
        report = {"words": 1000, "history": 5000, "first_open": 900.0, "without_frame": 0, "inactive": 2,
                  "settings_open": [1.0] * 10, "words_open": [1.0] * 10, "words_keystroke": [1.0] * 10, "history_open": [1.0] * 10}
        times, notes = run_measurements.read_ui(report)
        self.assertEqual(times["first_open"], [900.0])
        self.assertEqual(len(times), 5)
        self.assertEqual(len(notes), 1)
        # WO-216: how long another mode's pane takes, told by macOS.
        self.assertEqual(run_measurements.read_ui(report | {"mode_switch": [40.0, 60.0, 80.0]})[1][1:],
                         ["Another mode chosen in Modes: 60.0 ms, at most 80.0 ms."])
        for wrong in ({"words": 5}, {"history": 200}, {"words_open": [1.0] * 9}):
            with self.assertRaises(ValueError):
                run_measurements.read_ui(report | wrong)

    def test_the_memory_is_told_with_the_times(self):
        report = {"words": 1000, "history": 5000, "first_open": 900.0, "reopen_after_release": 210.4,
                  "memory": {"idle": 48.0, "open": 131.5, "closed": 129.0, "released": 62.25}}
        _, notes = run_measurements.read_ui(report)
        self.assertEqual(notes, ["Memory: no window yet 48.0 MB; Settings open 131.5 MB; closed, kept 129.0 MB; released 62.2 MB. "
                                 "Settings built again after its release in 210 ms."])
        windows = {key: {"working_set": 100.0, "private": 80.0} for key in ("idle", "released")}
        self.assertEqual(run_measurements.memory_note(windows),
                         "Memory: no window yet 100.0 MB working set, 80.0 MB private; released 100.0 MB working set, 80.0 MB private.")

    def test_the_launch_and_the_idle_app_are_told(self):
        mac = {"history": 5000, "launch_ms": 812.4, "launch_memory": 41.25,
               "background": {"seconds": 60.0, "cpu_seconds": 0.12, "interrupt_wakeups": 310, "idle_wakeups": 12, "memory": 41.0},
               "settings_open": {"seconds": 60.0, "cpu_seconds": 0.6, "interrupt_wakeups": 900, "idle_wakeups": 40, "memory": 120.0}}
        times, notes = run_measurements.read_idle(mac)
        self.assertEqual(times, {"launch": [812.4]})
        self.assertEqual(notes, [
            "Launch: ready for the hotkey 812 ms after the process started, memory 41.2 MB.",
            "Idle 60 s in the background, no window: 0.120 s of CPU (0.20 %), 310 wakeups (5.2/s), 12 out of idle; memory 41.0 MB.",
            "Idle 60 s with Settings open on Home: 0.600 s of CPU (1.00 %), 900 wakeups (15.0/s), 40 out of idle; memory 120.0 MB.",
        ])
        windows = {"history": 5000, "launch_ms": 1500.0, "launch_memory": {"working_set": 90.0, "private": 70.0},
                   "background": {"seconds": 60.0, "cpu_seconds": 0.3, "working_set": 80.0, "private": 60.0}}
        self.assertEqual(run_measurements.read_idle(windows)[1], [
            "Launch: ready for the hotkey 1500 ms after the process started, memory 90.0 MB working set, 70.0 MB private.",
            "Idle 60 s in the background, no window: 0.300 s of CPU (0.50 %); memory 80.0 MB working set, 60.0 MB private.",
        ])
        with self.assertRaises(ValueError):
            run_measurements.read_idle(mac | {"history": 200})
        # Told in the table, without a budget.
        rows, failed, told = run_measurements.judge("windows", times, json.loads(run_measurements.BUDGETS.read_text(encoding="utf-8")))
        self.assertIn("for information", [row for row in rows if row[0].startswith("Launch")][0])

    def test_a_windows_times_are_told_in_their_parts(self):
        runs = [{"Total": 10.0 + run, "Build": 6.0, "Layout": 3.0, "Frame": 1.0 + run, "Paused": 0.0, "Full": 0} for run in range(9)]
        runs.append({"Total": 300.0, "Build": 7.0, "Layout": 290.0, "Frame": 3.0, "Paused": 280.0, "Full": 1})
        report = {"words": 1000, "history": 5000, "first_open": 900.0, "words_open": [run["Total"] for run in runs],
                  "parts": {"words_open": runs, "settings_open": [], "mode_switch": runs}}
        _, notes = run_measurements.read_ui(report)
        self.assertEqual(notes, ["Words opens (1,000 words): building 6.0 ms, layout 3.0 ms, the frame 4.5 ms (medians). The slowest: "
                                 "7.0, 290.0 and 3.0 ms, 280.0 ms of it garbage collection. A full collection in 1 of 10.",
                                 "Another mode chosen in Modes: building 6.0 ms, layout 3.0 ms, the frame 4.5 ms (medians). The slowest: "
                                 "7.0, 290.0 and 3.0 ms, 280.0 ms of it garbage collection. A full collection in 1 of 10. In all 14.5 ms."])

    def test_the_data_is_what_the_budgets_are_about(self):
        words = run_measurements.vocabulary()
        self.assertEqual(len({word.lower() for word in words}), run_measurements.WORDS)
        self.assertFalse([word for word in words if not word.isalpha()])
        with tempfile.TemporaryDirectory() as folder:
            data = Path(folder)
            run_measurements.seed(data, count=40)
            sessions = list((data / "Sessions").glob("*/session.json"))
            self.assertEqual(len(sessions), 40)
            session = json.loads(sessions[0].read_text(encoding="utf-8"))
            self.assertEqual(session["id"], sessions[0].parent.name)
            days = json.loads((data / "usage.json").read_text(encoding="utf-8"))["days"]
            self.assertEqual(sum(day["dictations"] for day in days.values()), 40)
        settings = run_measurements.ui_settings()
        self.assertEqual(settings["vocabulary"].count(",") + 1, run_measurements.WORDS)
        # Two years of them: the default would delete all but the last month's as the app starts.
        self.assertEqual(settings["historyRetention"], "forever")
        self.assertRegex((ROOT / "macos/Sources/OpenTypeless/History.swift").read_text(encoding="utf-8"),
                         r"enum HistoryRetention: String.*\n    case .*\bforever\b")

    def test_one_that_crashes_leaves_the_other_its_numbers(self):
        def crashes():
            raise RuntimeError("boom")

        times, notes, problems = run_measurements.measure((("The dictation", crashes), ("The windows", lambda: ({"a": [1]}, ["n"]))))
        self.assertEqual((times, notes, problems), ({"a": [1]}, ["n"], ["The dictation: boom"]))

    def test_both_workflows_measure_the_packaged_app_and_keep_the_numbers(self):
        for name, arch in (("macos", "arm64"), ("windows", "x64")):
            workflow = (ROOT / f".github/workflows/{name}.yml").read_text(encoding="utf-8")
            step = workflow[workflow.index("- name: Measure what the user waits for\n"):]
            step = step[:step.index("\n\n")]
            self.assertIn(f"run_measurements.py {name} ", step)
            self.assertIn(f"matrix.arch == '{arch}'", step)
            self.assertIn("timeout-minutes: 10\n", step)
            self.assertIn(f"name: measurements-{name}-", workflow)
        # A hang of all three still ends before the step's ten minutes.
        self.assertLess(run_measurements.DICTATION_TIMEOUT + run_measurements.UI_TIMEOUT + run_measurements.IDLE_TIMEOUT, 570)

    def test_both_apps_have_what_is_run(self):
        for path, flags in (("macos/Sources/OpenTypeless/main.swift", ("--measure-dictation", "--runs", "--measure-ui")),
                            ("macos/Sources/OpenTypeless/UIMeasure.swift", ("--measure-idle",)),
                            ("macos/Sources/OpenTypeless/SoakMeasure.swift", ("--measure-soak", "--soak-runs", "--recording-audio")),
                            ("windows/src/OpenTypeless.Cli/Program.cs", ("--measure-dictation", "--runs")),
                            ("windows/src/OpenTypeless/Program.cs", ("--measure-ui", "--measure-idle", "--measure-soak",
                                                                     "--soak-runs", "--recording-audio"))):
            source = (ROOT / path).read_text(encoding="utf-8")
            for flag in flags:
                self.assertIn(f'"{flag}"', source, path)
        for path in ("macos/Sources/OpenTypeless/UIMeasure.swift", "windows/src/OpenTypeless/UI/UIMeasure.cs"):
            source = (ROOT / path).read_text(encoding="utf-8")
            for key, *_ in (*run_measurements.METRICS[3:], ("first_open",)):
                self.assertIn(f'"{key}"', source, path)
            self.assertRegex(source, r"(?i)runs = 10\b", path)


class SoakChecks(unittest.TestCase):
    """run_measurements.py --soak: the memory's line, how the dictations ended, and the requests dropped on purpose."""

    @staticmethod
    def report(**changes):
        points = [{"dictations": n, "private": 100 + n * 0.02, "working_set": 150.0} for n in range(0, 101, 10)]
        ended = {"ended": True, "state": "Idle", "status": "Done", "error": None, "text": "a"}
        report = {"runs": 100, "audio_seconds": 1.3, "seconds": 300, "memory": points,
                  "outcomes": [dict(ended, number=n) for n in range(101)], "microphone_lost": dict(ended, number=-1)}
        report.update(changes)
        return report

    def test_the_slope_is_per_hundred_dictations(self):
        points = [{"dictations": n, "private": 50 + n * 0.1} for n in range(0, 101, 10)]
        self.assertAlmostEqual(run_measurements.slope(points, "private"), 10.0)
        self.assertEqual(run_measurements.slope(points[:1], "private"), 0.0)

    def test_a_flat_line_and_dictations_that_all_ended_are_told_as_such(self):
        _, notes = run_measurements.read_soak(self.report())
        self.assertIn("+2.0 MB per 100", notes[0])
        self.assertIn("✅ flat", notes[0])
        self.assertIn("✅ every one ended", notes[1])
        self.assertIn("✅ it ended done", notes[-1])

    def test_a_steep_line_and_a_stuck_dictation_are_pointed_out(self):
        points = [{"dictations": n, "private": 100 + n * 0.2, "working_set": 150.0} for n in range(0, 101, 10)]
        outcomes = [{"number": 7, "ended": False, "state": "Processing", "status": "Processing"},
                    {"number": 8, "ended": True, "state": "Idle", "status": None},
                    {"number": 9, "ended": True, "state": "Idle", "status": "Recording"}]
        _, notes = run_measurements.read_soak(self.report(memory=points, outcomes=outcomes))
        self.assertIn("⚠️ steeper", notes[0])
        self.assertIn("dictation 7: still processing", notes[1])
        self.assertIn("dictation 8: no record", notes[1])
        self.assertIn("dictation 9: its record left recording", notes[1])

    def test_the_provider_hangs_up_on_the_requests_it_was_told_to(self):
        import http.client
        body = json.dumps({"stream": True, "messages": [{"role": "user", "content": "<transcript>\nab cd\n</transcript>"}]})
        with fake_provider.Server(measuring=True, faults={"completion": {2}}) as server:
            def ask():
                connection = http.client.HTTPConnection("127.0.0.1", server.server_address[1], timeout=5)
                connection.request("POST", "/api/v1/chat/completions", body.encode(),
                                   {"Authorization": f"Bearer {fake_provider.API_KEY}", "Content-Type": "application/json"})
                return connection.getresponse().read()
            self.assertIn(b"[DONE]", ask())
            with self.assertRaises(http.client.IncompleteRead):
                ask()
            self.assertIn(b"[DONE]", ask())

    def test_the_soak_has_its_own_step_that_fails_nothing(self):
        for name in ("macos", "windows"):
            workflow = (ROOT / f".github/workflows/{name}.yml").read_text(encoding="utf-8")
            step = workflow[workflow.index("- name: Soak many dictations in a row\n"):]
            step = step[:step.index("\n\n")]
            self.assertIn("continue-on-error: true", step)
            self.assertIn(f"run_measurements.py {name} ", step)
            self.assertIn("--soak", step)
        self.assertLess(run_measurements.SOAK_TIMEOUT, 12 * 60)


class PasteChecks(unittest.TestCase):
    """run_paste_check.py's judgment of the app's pastes beside a clipboard monitor (4.9.1)."""

    @staticmethod
    def paste(outcome="Pasted", after="before", **changes):
        return {"text": "text", "outcome": outcome, "milliseconds": 240, "before": "before", "after": after, "in_front": True,
                **changes}

    def test_pastes_told_as_what_they_were_pass(self):
        for monitor, reads in ((None, []), ("window", ["before", None]), ("unnamed", ["before", "text"])):
            self.assertEqual(run_paste_check.problems(monitor, "text", [self.paste()], "text", reads), [])
        self.assertEqual(run_paste_check.problems("rewrite", "text", [self.paste(after="text")], "text", ["text"]), [])
        for monitor, reads in ((None, []), ("window", ["before", None, "text"])):
            self.assertEqual(run_paste_check.problems(monitor, "button", [self.paste("NotPasted", "text")], "", reads), [])

    def test_the_false_copied_fails(self):
        errors = run_paste_check.problems("window", "text", [self.paste("NotPasted", "text")], "text", ["before", "text"])
        self.assertEqual(len(errors), 3, errors)
        self.assertIn("told as NotPasted", errors[0])
        self.assertIn("the clipboard holds 'text'", errors[1])
        self.assertIn("the monitor got the text", errors[2])

    def test_a_lost_paste_told_as_pasted_fails(self):
        errors = run_paste_check.problems("window", "button", [self.paste()], "", ["before", None])
        self.assertEqual(len(errors), 2, errors)

    def test_a_scenario_that_showed_nothing_fails(self):
        self.assertTrue(run_paste_check.problems(None, "text", [], "", []))
        self.assertTrue(run_paste_check.problems("window", "text", [self.paste()], "text", []))
        self.assertTrue(run_paste_check.problems(None, "text", [self.paste(in_front=False)], "text", []))
        self.assertTrue(run_paste_check.problems(None, "text", [self.paste()], "", []))


class OnDeviceChecks(unittest.TestCase):
    """scripts/ci/run_ondevice.py: what it reads from the CLI and what it takes for a right transcript."""

    def test_the_raw_transcript_is_read_from_the_output(self):
        stdout = "\n===== Raw transcript (12 chars) =====\n开饭时间早上9点至下午5点。\n\n"
        self.assertEqual(run_ondevice.raw_transcript(stdout), "开饭时间早上9点至下午5点。")
        self.assertIsNone(run_ondevice.raw_transcript("nothing"))

    def test_the_models_answers_pass_and_others_fail(self):
        answers = {
            "en.wav": "The tribal chieftain called for the boy and presented him with 50 pieces of code.",
            "zh.wav": "开饭时间早上9点至下午5点。",
        }
        for name, (_, expected) in run_ondevice.SAMPLES.items():
            text = run_ondevice.compact(answers[name])
            self.assertTrue(all(word in text for word in expected), name)
            self.assertFalse(all(word in run_ondevice.compact("hello there") for word in expected), name)

    def test_settings_choose_on_device_with_no_clean_up(self):
        with tempfile.TemporaryDirectory() as folder:
            run_ondevice.settings(Path(folder), "fr")
            values = json.loads((Path(folder) / "settings.json").read_text(encoding="utf-8"))
        self.assertEqual(values["speechEngine"], "onDevice")
        self.assertFalse(values["polishEnabled"])
        self.assertEqual(values["language"], "fr")


if __name__ == "__main__":
    unittest.main()
