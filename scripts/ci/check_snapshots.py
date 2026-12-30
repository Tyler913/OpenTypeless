#!/usr/bin/env python3
"""Require every UI smoke-test image to exist, decode, and contain visible content.

This is a rendering smoke test, not a pixel baseline or an interaction test.
Keep the inventory aligned with SettingsPage, OnboardingStep and UISnapshots on both platforms.

Every Settings page is also captured at the window's minimum (`narrow-*`), Home and History wide too (`wide-*`), after
resizing one window: their widths are checked, so a capture that ignored the resize fails. On macOS their heights are
checked too, so a page that pushes its window taller than it was sized fails.

The long Settings pages are also captured scrolled to their end (`bottom-*`, at the default size, in English and German,
not in a live run), and each must differ from the page's first screen, so a capture that didn't scroll fails.

General's links are also captured at the minimum size with the disclosure's header at the top (`links-*`, in
German and French, not in a live run): the header and its rows at the narrowest width, in the two longest languages.
Each must be as wide as the page's `narrow-*` picture and differ from it, so a capture that didn't scroll fails.

Finding a setting (WO-22) is captured too: `search-<lang>` (Recording & text behind the sidebar's search with its
results) and `landed-<lang>` (Recording & text landed on Microphone › Input device, in the middle of the page, its
highlight held; WO-100), which must differ from the page's first screen as a `bottom-*` picture must, so a landing that
didn't scroll fails, and, where the scenario has `bottom-<lang>-settings-recording`, from the page's end the same way, so a
landing that only scrolled to the end fails too. A macOS `--live` run takes both from the real Settings window (WO-26):
the query typed into the sidebar's search field while it has the focus, and the landing; its `landed-*` is compared
with its own `settings-*-settings-recording` the same way.

A macOS `--live` run is also checked for active windows: in each Settings picture the close button must be red, as it is
in the key window of the active app (grey means the window was captured in the background). It also captures Home and
History at the minimum and wide from the real window (round 9, WO-42), checked like the off-screen ones.

AI providers is also captured with clean-up on a provider that has no key (`warning-<lang>-settings-ai`, at the default size,
not in a live run; round 9, WO-42), so the pipeline's warning is seen beside a step that is set up. It must be the size
of the page's `settings-*` picture.

The pages whose lists grow with the user's data (Words, Apps, AI providers) are also captured wide with far more in
their lists than anyone starts with (`crowded-<lang>-<page>`, in English, not in a live run; WO-51), so a judge sees
every list stay bounded. Each must be the size of the page's `wide-*` picture. AI providers is also captured with one
provider shown as just removed, the app's one Undo look in its row's place (`providers-removed-<lang>`, WO-78), the
same size.

The column rule (WO-101): each off-screen run writes `layout.txt`, a line per settings page at the size the app opens at
(`<picture>\t<twoColumn|single>\t<left>\t<right>`, its two columns' heights). A two-column page fails when it isn't in
two columns there, or when its taller column is over COLUMN_RATIO_MAX times its shorter; a single page fails when it was
laid out in two columns.

The sidebar fits (WO-103): each off-screen run writes `sidebar.txt`, a line per picture with the settings sidebar in it
(`<picture>\t<lastRowBottom>\t<footerTop>`, from the picture's top: where its last row ends and where the status chip
under it starts). A picture fails when its last row ends below the footer's top, or wasn't drawn (`none`), at any size and
in any language; so does a run whose file is missing or lacks a page's `narrow-*` picture. Not in a live run.

Every Settings page is also captured at the size the app really opens at, 1180 × 760 (`default-<lang>-<page>`, before
its `settings-*` picture, not in a live run; WO-55): the two columns the owner sees first. Its width is checked as
`narrow-*`'s is. On Windows the wide pictures must now be really wide (at least 1400 px at 1x): CI raises the runner's
display and the snapshot run lets the window grow past the screen (WO-55), so Windows' two columns are pictured too. The
Windows run also writes `trimmed.txt`, every text cut off with "…" in each picture (see run_snapshots.py).

The seeded light scenario (en-light-used) also has a dictation of about 3,000 characters that clean-up rewrote, and
captures History wide on it (`history-long-en`), its detail scrolled to the comparison (`history-long-end-en`;
WO-64), and the comparison after Next, scrolled to a change and highlighting it (`history-long-next-en`, WO-85): all the
size of `wide-en-history`, the end and the Next different from the first screen. Then History with the Undo a delete
shows (`history-deleted-en`, WO-69), and History at the minimum on the long dictation in German, its comparison's
summary at the top (`narrow-de-history-long`, WO-93): the size of `narrow-en-history`. Last, History wide on a made-up
three-turn Ask conversation (`history-conversation-en`) and with its Questions chip on (`history-filter-questions-en`,
WO-99), and on a made-up dictation redone twice with its earlier versions open (`history-redone-en`, WO-146): the size
of `wide-en-history`. The same scenario has the Apps page with a mode chosen in the open fold (`apps-mode-en`, WO-146) and with every app
closed (`apps-closed-en`, WO-173), then with a website open (`apps-website-en`) and with Add website's field and what it
says about a wrong address (`apps-website-error-en`, WO-209).

The cut-line gate (WO-91): each off-screen scenario's *unexpected* cuts, the `trimmed.txt` lines not tagged `expected`
and every `wordbreaks.txt` line, are compared with the same scenario's in a baseline: the previous run's on the
ci-screenshots branch (the base branch's folder, fetched by trim_baseline.py). A cut that the baseline didn't have fails
the run, naming the picture and the text, unless `trim-allow.txt` allows it (a line each: picture, text and the reason,
tab-separated; the picture and the text may be `fnmatch` patterns). With no baseline for a scenario, the first run
passes.

The squeezed and clipped checks (WO-113): both apps also write `squeezed.txt`, every wrapped text of 3 lines or more in a
block under 160 px / pt wide (`<picture>\t<text>\t<lines>\t<width>`: a line squeezed beside its controls, one word a
line), and `clipped.txt`, every text clipped without an ellipsis (`<picture>\t<text>\t<why>`): a text that doesn't wrap
and is narrower than its text, or one whose frame runs out past the picture's left or right edge (button labels, sidebar
rows and stat units included). With a baseline, the gate fails on **every** line in either that `trim-allow.txt` doesn't
allow, whether the baseline has it or not (WO-127): an allowance deleted, or never written, isn't hidden by a baseline.
macOS writes a side clip's page or step in a fourth column (`scope=<page>`, WO-126), and one of another page or step
than the picture's (`picture_scope`) isn't a clip.

The ink check (WO-127, `--ink-gate`): a text drawn in a clear brush fits perfectly, so for the pictures whose text must
be seen, what's drawn is measured: at least INK_SHARE of the pixels INK_CONTRAST or more from the median grey. The HUD's
answers are looked for in a band of the picture (INK_BANDS). The other texts are looked for by name (INK_TEXTS, WO-176: a
mode's instruction, its Context and Model rows' values, a redone record's earlier version): the app writes where each
text of those pictures is drawn (`textrects.txt`), so a row that moves is still checked, and a text that isn't there
fails too. run_snapshots.py reports it always; with `--ink-gate` a blank or missing text fails.

The panel's sides (WO-176): in every `popover-*.png` but the live ones, the PANEL_SIDE columns just inside the left and
the right edge must be one colour in each row of pixels. Content pushed past a side, or a scroll bar, isn't.

The panel holds still (WO-182): `popover-<lang>-recording` and `popover-<lang>-processing` must be as tall as
`popover-<lang>`, within a point, so nothing moves under the pointer when a dictation starts. Not in a live run.

The onboarding's titles (WO-183): on the four steps they start at one height, within 2 points, as `textrects.txt` says
(4.5: each step has its own height, the window's top edge stays).

The settings rows (WO-184): none is taller than its text needs (`rows.txt`, Windows), and in Maximum recording's box the
number and its unit stand on one baseline, within a point.

The prompts (WO-223, macOS): what an empty field says is quieter than something typed and can still be read. In every
picture `textrects.txt` has the prompts it shows ("prompt" in a ninth column); in each one's rectangle the strongest ink
is PROMPT_MIN to PROMPT_MAX to the field's fill. The colour in the code says nothing: SwiftUI drew another. A "?" ("help"
in that column) is at least HELP_MIN.

One line (WO-223): the texts that have the room for one line and once took two (ONE_LINE), by the height of their
rectangles in `textrects.txt`: the panel's "Fn + ⇧ → Englisch", and a mode's name in the panel and on Modes.
"""
import argparse
import fnmatch
from pathlib import Path
import re
import sys

from PIL import Image, ImageChops, ImageStat

# The settings window's pages as their pictures name them (WO-217: SettingsPage.id, PictureName): the sidebar's places in
# their order, History last as before, and for Words and Settings each tab ("words-you", "settings-ai").
PAGES = ("home", "modes", "words", "words-you", "apps", "settings-general", "settings-recording", "settings-ai", "history")
# How each settings page lays out (WO-101): two columns where its halves are peers, else one. Home, Modes and
# History lay themselves out and aren't listed.
TWO_COLUMN_PAGES = ("settings-recording", "settings-general")
SINGLE_PAGES = ("apps",)
# 4.0's pages of pairs under a stage: macOS draws them in one column whose pairs are as tall as each other (`SheetPairs`),
# Windows in its two-column panel, which keeps the column rule.
PAIRED_PAGES = ("words", "words-you", "settings-ai")
LAYOUT_FILE = "layout.txt"
COLUMN_RATIO_MAX = 2.5  # Sheet.columnRatioMax / Sheet.ColumnRatioMax
# The cut gate's baseline (WO-100, WO-217): a picture named after a page an earlier version had is compared as each page its
# rows went to, so the first run after a regrouping compares the old pictures with the new ones, and a page renamed isn't
# taken for a page of new cuts.
BASELINE_RENAMES = {
    # 3.15 to 3.25.
    "keys": ("modes",),
    "recording": ("settings-recording",),
    "ai": ("settings-ai",),
    # 3.14 and earlier; General and Style were later pages' names too.
    "general": ("settings-general", "settings-recording", "modes"),
    "shortcut": ("modes",),
    "providers": ("settings-ai",),
    "models": ("settings-ai",),
    "style": ("words-you", "words", "modes"),
}
# The README's live pictures that WO-100 renamed (scripts/readme_images.py takes models.png from
# `opening-<lang>-models.png`): the live run also captures the page under its old name.
README_ALIASES = {"settings-ai": "models"}
HUD_STATES = ("recording", "working", "copied", "learned", "spending", "check", "error", "preview", "top", "nosound",
              "answer", "answer-long", "answer-followup", "answer-followup-listening", "finishing", "custom", "mode")

# The close button's centre in a live Settings picture, in pixels at 1x (the window is 960 points wide; a 2x capture is
# scaled), and the 5 × 5 pixels round it, averaged. Red (#FF5F57) in the key window, grey in the background.
CLOSE_BUTTON = (19, 19)
SETTINGS_WIDTH = 960
CLOSE_BUTTON_RADIUS = 2
# What a failed key-window check says: run_snapshots.py fails the run on it, while other live failures are best effort.
NOT_KEY = "not key"


# Every Settings page is captured after a resize, in one window: laid out wide (`wide-*`), then at the size the app
# opens at (`default-*`, WO-55), then at the one-column size the older pictures call the default (`settings-*`), then at
# the minimum (`narrow-*`). The sizes at 1x, in points / DIP: wide 1600 × 1000, opening 1180 × 760, one column
# 960 × 660, minimum 860 × 540, the same on both platforms.
# - macOS draws the window's content at exactly that size: narrow is 860 × scale (± 2 px), wide at least 1600 × scale.
# - Windows sizes the whole window and captures the area inside its frame, about 16 px narrower at 100 %: narrow is
#   between (860 − 24) × scale and 860 × scale + 2, and `default-*` the same way round 1180. Wide has to be at least
#   1400 × scale (WO-55: before, the runner's 1024 × 768 screen clamped it to about 1012, under the two columns' width,
#   so Windows' two-column pages were never pictured; CI now raises the display, and the snapshot run lets the window
#   grow past the screen). UISnapshots.cs logs the sizes it got in window-sizes.txt.
WIDE_PAGES = ("home", "history")
NARROW_WIDTH = 860
WIDE_WIDTH = 1600
OPENING_WIDTH = 1180  # `default-*` (WO-55): SettingsWindowSize.opening, SettingsWindow's 1180 × 760
OPENING_HEIGHT = 760
SIZE_TOLERANCE = 2  # pixels
WINDOWS_FRAME = 24  # pixels at 1x: the most the Windows frame may take off the window's width
WINDOWS_WIDE_WIDTH = 1400
# - macOS draws the content at exactly the window's height too: 660 at the default size, 540 at the minimum, 1000 wide,
#   × scale (± 2 px). A taller picture means a view reported a minimum height that pushed the window open (WO-18 R1: an
#   empty state wrapped at no width made History 2000+ pt tall off screen). Windows' height isn't checked: its frame
#   and the runner's work area vary.
# - A live macOS run (WO-72) fits its resized real windows to the screen's visible frame (the CI screen is shorter than
#   1000 pt) and logs the size each was asked for in window-sizes.txt ("wide-zh-home.png: asked 1600 × 677 pt …"):
#   those pictures are checked against that size instead.
WINDOW_SIZES = "window-sizes.txt"
ASKED_SIZE = re.compile(r"^(\S+\.png): asked (\d+) × (\d+) pt")
MAC_HEIGHTS = {"default": OPENING_HEIGHT, "settings": 660, "bottom": 660, "narrow": 540, "wide": 1000, "crowded": 1000, "warning": 660}
# The pictures of finding a setting (WO-22), one per scenario rather than per page, at the default size; in a live run
# too (WO-26), from the real window.
FIND_PICTURES = ("search", "landed")
# The page the landing is on, compared with its first screen and its end (WO-100: General's landing moved with
# Microphone).
LANDED_PAGE = "settings-recording"
MAC_FIND_HEIGHT = 660

# The pages long enough to have something below the fold, captured at the default size scrolled to their end
# (`bottom-*`), right after their `settings-*` picture, in these languages (light and dark, every off-screen scenario of
# the language; not a live run). German is the longest language for most keys, so its pages are the longest.
BOTTOM_PAGES = ("settings-recording", "apps", "settings-ai")  # You, General, Words and (4.3, denser rows) Modes fit one screen
BOTTOM_LANGUAGES = ("en", "de")
# The least mean absolute difference (0-255) between a `bottom-*` picture and its `settings-*` picture, in grey, for
# the scroll to count: an unscrolled capture of the same page differs by a fraction of this (a caret, a hover).
BOTTOM_DIFFERENCE = 2.0

# General's links (on Modes until WO-105), at the minimum size, scrolled so the disclosure's header (and its count) is at the top
# (`links-<lang>.png`, right after `narrow-<lang>-settings-general.png`), in these languages, light and dark, not live: German
# and French are where a summary or a link would first run out of room (WO-19 R3). Checked against the page's
# `narrow-*` picture as `bottom-*` is against `settings-*`: the same size, and different by BOTTOM_DIFFERENCE.
LINKS_PAGE = "settings-general"
LINKS_LANGUAGES = ("de", "fr")

# The pages whose lists grow with the user's data (WO-51), captured wide with far more in them than anyone starts with
# (`crowded-<lang>-<page>.png`: 60 vocabulary terms, 14 learned ones, 14 snippets, 24 apps, eleven providers), right
# after the page's `wide-*` picture, in English (light, dark and the seeded light scenario; not live), so a judge sees
# that every list stays bounded and the columns keep their proportions. Checked to be the size of the page's `wide-*`.
CROWDED_PAGES = ("words", "apps", "settings-ai")
CROWDED_LANGUAGES = ("en",)
# Words crowded after one removal, with its Undo foot (`crowded-<lang>-words-undo.png`, WO-68), right after the page's
# `crowded-*` picture.
CROWDED_UNDO_PAGE = "words"
# AI providers crowded with one provider shown as just removed, the app's one Undo look in its row's place
# (`providers-removed-<lang>.png`, WO-78; a snapshot flag, nothing removed), right after the page's `crowded-*` picture.
# Checked to be the size of the page's `wide-*`, as `crowded-*` is.
PROVIDERS_REMOVED_PAGE = "settings-ai"
PROVIDERS_REMOVED_PICTURE = "providers-removed"

# History wide on a dictation of about 3,000 characters that clean-up rewrote (round 13b SF-11, WO-64): its first screen
# (`history-long-<lang>.png`) and its detail scrolled to the end, where the comparison is (`history-long-end-<lang>.png`),
# then "What clean-up changed" after Next, scrolled to a change it highlights (`history-long-next-<lang>.png`, WO-85),
# right after History's `wide-*` picture. Only in en-light-used (`used`), whose data has that dictation; not live. All
# must be the size of `wide-*-history`, and the end and the Next must differ from the first screen as `bottom-*` does.
HISTORY_LONG_LANGUAGES = ("en",)
HISTORY_LONG_PICTURES = ("history-long", "history-long-end", "history-long-next")
# Then History wide with "Deleted dictation · Undo" over the detail's bar (WO-69), in the same scenario.
HISTORY_DELETED_PICTURE = "history-deleted"
# Then History at the minimum on the long dictation, in German (the longest summary line, "20 Änderungen in 5 von 14
# Absätzen", which must wrap) with the comparison's summary at the top and the floating bar's "‹ 1 of 5 ›" (WO-93): the
# size of `narrow-<lang>-history`.
HISTORY_LONG_NARROW_PICTURE = "narrow-de-history-long.png"
# Then History wide on a made-up three-turn Ask conversation, its "Conversation" under the answer, and with the
# Questions chip on (WO-99): the size of `wide-<lang>-history`.
HISTORY_THREAD_PICTURES = ("history-conversation", "history-filter-questions")
# Then History wide on a made-up dictation in a custom mode, its chip with the mode's name, and History's list at the
# minimum (WO-125: `history-custom-<lang>.png`, `narrow-<lang>-history-list.png`), which opens on the list, not the detail.
HISTORY_CUSTOM_PICTURES = ("history-custom-{language}.png", "narrow-{language}-history-list.png")
# Then History wide on a made-up dictation redone twice, Email reply over a clean-up, with "Earlier versions · 2" open
# (WO-142, WO-146: `history-redone-<lang>.png`): the size of `wide-<lang>-history`.
HISTORY_REDONE_PICTURE = "history-redone-{language}.png"
# And the Apps page at the size the window opens at with Mail (macOS) / Outlook (Windows) first and open, its Mode on
# Email reply (WO-135, WO-146: `apps-mode-<lang>.png`), in the same scenario: listed with the Apps page's pictures.
APPS_MODE_PAGE = "apps"
APPS_MODE_PICTURE = "apps-mode-{language}.png"
# Then the same page as it opens for the user, every app closed (WO-173).
APPS_CLOSED_PICTURE = "apps-closed-{language}.png"
# Then a website first and open, and every one closed with Add website's field, wrong (WO-209).
APPS_WEBSITE_PICTURES = ("apps-website-{language}.png", "apps-website-error-{language}.png")
# And the sample Email reply's editor (WO-170) at the size the window opens at, its Context on "Selected text" and the app
# it runs in as a chip (WO-152, WO-156: `modes-custom-mode-context-<lang>.png`), in the same scenario: listed with the
# page's custom-mode pictures.
CUSTOM_MODE_CONTEXT_PICTURE = "modes-custom-mode-context-{language}.png"
# Then Modes at that size with New mode's chooser open (WO-188: `modes-new-<lang>.png`).
NEW_MODE_PICTURE = "modes-new-{language}.png"
# And the sample Email reply's editor again, scrolled to its two examples, their fold open (WO-195:
# `modes-mode-examples-<lang>.png`).
MODE_EXAMPLES_PICTURE = "modes-mode-examples-{language}.png"
# Then the built-in modes' panes (WO-194, WO-216), beside the list as their rows open them, at that size: Dictate's with a
# made-up trial, Ask's with made-up questions asked lately, Edit selection's, Translate's and the keys; and Dictate's, Ask's
# (nothing asked yet) and the keys in German, there and at the minimum, the stage's sides stacked.
MODE_PAGES_PICTURES = ("modes-dictate-en.png", "modes-ask-en.png", "modes-edit-en.png", "modes-translate-en.png",
                       "modes-keys-en.png", "modes-dictate-de.png", "modes-ask-de.png", "modes-keys-de.png",
                       "narrow-de-modes-dictate.png", "narrow-de-modes-ask.png", "narrow-de-modes-keys.png")

# And Home with its "Teach a mode" (WO-210), which needs no mode of the speaker's own: at the size the window opens at, and in
# German at the minimum, scrolled to the row, in the same scenario.
HOME_TEACH_PICTURES = ("default-en-home-teach.png", "narrow-de-home-teach.png")

# Ask and sync switched on (WO-84), wide, after the page's `wide-*` (and crowded, long) pictures, in every off-screen scenario: the
# Modes page with the Ask shortcut set (`shortcut-ask-set-<lang>.png`), History on a sample question
# (`history-question-<lang>.png`) and General with the sync row on a sample folder (`general-sync-on-<lang>.png`). Not
# live. Then the panel's Ask tile (`popover-<lang>-ask.png`) after its other states.
SWITCHED_ON_PICTURES = {"modes": "shortcut-ask-set", "history": "history-question", "settings-general": "general-sync-on"}
# Then General with the sync row once the last sync kept older versions, and the list its Show opens (WO-86), made up.
SYNC_KEPT_PAGE = "settings-general"
SYNC_KEPT_PICTURE = "general-sync-kept"
POPOVER_ASK = "ask"
# And in English the panel with six modes, three listed over "All modes ›" (WO-193), its picture after the Ask tile's.
POPOVER_MODES = "modes"
# Then, on Modes, the speaker's own modes (WO-125, WO-216), sample modes, in every off-screen scenario: the list beside the
# first one's pane, its instruction a long one, at the size the window opens at (`modes-own-<lang>.png`); at the minimum, where
# they show one at a time, the list (`narrow-<lang>-modes-list.png`) and the pane, the stage's sides stacked
# (`narrow-<lang>-modes-own.png`); in English also its model's picker on 60 made-up models (WO-171), and six modes, "6 / 6".
CUSTOM_MODES_PAGE = "modes"
CUSTOM_MODES_PICTURES = ("modes-own-{language}.png", "narrow-{language}-modes-list.png", "narrow-{language}-modes-own.png")
CUSTOM_MODES_ENGLISH = ("modes-mode-model-picker-en.png", "modes-custom-modes-full-en.png")
# "Try it" with a made-up result (WO-178), every off-screen scenario of the language, by (language, page): in the stage of
# a mode's pane at the size the window opens at, and in German at the minimum (WO-216). Dictate's
# trial is in `modes-dictate-en.png` (WO-194).
TRY_PICTURES = {("en", "modes"): ("modes-try-en.png",), ("de", "modes"): ("narrow-de-modes-try.png",)}
# Then Words wide with made-up snippets whose texts hold variables, shown as tokens, one open in its editor with the
# variables listed, scrolled to the page's end (`words-snippets-<lang>.png`, WO-94). Every off-screen scenario.
SNIPPETS_PAGE = "words"
SNIPPETS_PICTURE = "words-snippets"

# The size the app opens at (WO-55): every page, every off-screen scenario, before its `settings-*` picture.
OPENING_PREFIX = "default"

# AI providers with clean-up on a provider that has no key (round 9, WO-42): the pipeline with its warning beside a step
# that is set up (`warning-<lang>-settings-ai.png`, at the default size, right after the page's other pictures). Every off-screen
# scenario, not live. Checked to be the size of the page's `settings-*` picture: the same window, another setting.
WARNING_PAGE = "settings-ai"


def has_bottom(language, live=False):
    """Whether a scenario of `language` captures the long pages scrolled to their end (`bottom-*`)."""
    return not live and language in BOTTOM_LANGUAGES


def has_crowded(language, live=False):
    """Whether a scenario of `language` captures the pages with growing lists crowded (`crowded-*`, WO-51)."""
    return not live and language in CROWDED_LANGUAGES


def has_history_long(language, live=False, used=False):
    """Whether a scenario captures History on the long dictation (`history-long-*`, WO-64): en-light-used only."""
    return used and not live and language in HISTORY_LONG_LANGUAGES


def has_links(language, live=False):
    """Whether a scenario of `language` captures General's links at the minimum size (`links-*`)."""
    return not live and language in LINKS_LANGUAGES


def settings_pictures(language, page, live=False, used=False):
    """A page's Settings pictures, in reading order: the size the app opens at (`default-*`, off screen), the
    one-column size, scrolled to its end (the long pages, in English
    and German), then the minimum (and for General in German and French, its links there), then wide (Home,
    History), then Models with its warning (`warning-*`).

    A `--live` run captures the real window at the size it opens at, and Home and History also at the minimum and wide
    (round 9, WO-42), resizing the real window."""
    names = [] if live else [f"{OPENING_PREFIX}-{language}-{page}.png"]
    names.append(f"settings-{language}-{page}.png")
    if has_bottom(language, live) and page in BOTTOM_PAGES:
        names.append(f"bottom-{language}-{page}.png")
    if not live or page in WIDE_PAGES:
        names.append(f"narrow-{language}-{page}.png")
    if has_links(language, live) and page == LINKS_PAGE:
        names.append(f"links-{language}.png")
    # Off screen every page is kept wide too (round 11: General and the other settings pages go to two columns there);
    # live, only Home and History are resized.
    if not live or page in WIDE_PAGES:
        names.append(f"wide-{language}-{page}.png")
    if has_crowded(language, live) and page in CROWDED_PAGES:
        names.append(f"crowded-{language}-{page}.png")
        if page == CROWDED_UNDO_PAGE:
            names.append(f"crowded-{language}-{page}-undo.png")
        if page == PROVIDERS_REMOVED_PAGE:
            names.append(f"{PROVIDERS_REMOVED_PICTURE}-{language}.png")
    if has_history_long(language, live, used) and page == "history":
        names += [f"{name}-{language}.png" for name in HISTORY_LONG_PICTURES]
        names.append(f"{HISTORY_DELETED_PICTURE}-{language}.png")
        names.append(HISTORY_LONG_NARROW_PICTURE)
        names += [f"{name}-{language}.png" for name in HISTORY_THREAD_PICTURES]
        names += [name.format(language=language) for name in HISTORY_CUSTOM_PICTURES]
        names.append(HISTORY_REDONE_PICTURE.format(language=language))
    if has_history_long(language, live, used) and page == "home":
        names += HOME_TEACH_PICTURES
    if has_history_long(language, live, used) and page == APPS_MODE_PAGE:
        names.append(APPS_MODE_PICTURE.format(language=language))
        names.append(APPS_CLOSED_PICTURE.format(language=language))
        names += [name.format(language=language) for name in APPS_WEBSITE_PICTURES]
    if not live and page in SWITCHED_ON_PICTURES:
        names.append(f"{SWITCHED_ON_PICTURES[page]}-{language}.png")
        if page == CUSTOM_MODES_PAGE:
            names += [name.format(language=language) for name in CUSTOM_MODES_PICTURES]
            if language == "en":
                names += list(CUSTOM_MODES_ENGLISH)
            if has_history_long(language, live, used):
                names.append(CUSTOM_MODE_CONTEXT_PICTURE.format(language=language))
                names.append(NEW_MODE_PICTURE.format(language=language))
                names.append(MODE_EXAMPLES_PICTURE.format(language=language))
                names += MODE_PAGES_PICTURES
    if not live and page == SYNC_KEPT_PAGE:
        names.append(f"{SYNC_KEPT_PICTURE}-{language}.png")
    if not live and page == SNIPPETS_PAGE:
        names.append(f"{SNIPPETS_PICTURE}-{language}.png")
    # Live, every page also at the size the window opens at (1180 × 760, two columns), for the README.
    if live:
        names.append(f"opening-{language}-{page}.png")
        if page in README_ALIASES:
            names.append(f"opening-{language}-{README_ALIASES[page]}.png")
    if not live and page == WARNING_PAGE:
        names.append(f"warning-{language}-{page}.png")
    if not live:
        names += TRY_PICTURES.get((language, page), ())
    return names


def find_pictures(language, live=False):
    """Finding a setting (WO-22): the search with its results, then a landing. A live run (WO-26) takes both from the
    real Settings window: the query typed into the focused search field, and the landing."""
    return [f"{name}-{language}.png" for name in FIND_PICTURES]


def inventory(language, live=False, used=False):
    """Every image a scenario writes, in the order a reviewer reads them (the contact sheets use it). The same on both
    platforms.

    `live`: the macOS `--live` run, which keeps the off-screen run's set without the `narrow-*` pictures but Home's and
    History's and without `warning-*` (a real window at the default size and at the size it opens at, `opening-*`, Home
    and History also at the minimum and wide; its `search-*` and `landed-*` too, WO-26) and also opens the real menu-bar panel from a status item
    (`popover-live.png`), and draws the HUD's real glass over a fixed busy backdrop (`hud-glass.png`, WO-66), and shows the Ask card in its own real
    panel, never key (`hud-answer-live.png`, WO-90). `used`:
    en-light-used, which also has History on a long dictation (`history-long-*`)."""
    return ([name for page in PAGES for name in settings_pictures(language, page, live, used)]
            + find_pictures(language, live)
            + [f"onboarding-{language}-{step}.png" for step in range(1, 5)]
            # WO-183: the try step while a permission is missing.
            + (["onboarding-en-3-permission.png"] if language == "en" and not live else [])
            + [f"popover-{language}.png", f"popover-{language}-recording.png", f"popover-{language}-processing.png"]
            + ([] if live else [f"popover-{language}-{POPOVER_ASK}.png"])
            + ([f"popover-en-{POPOVER_MODES}.png"] if language == "en" and not live else [])
            + [f"scratchpad-{language}.png"]
            # WO-185: twelve notes, searched.
            + (["scratchpad-search-en.png"] if language == "en" and not live else [])
            + [f"hud-{state}.png" for state in HUD_STATES]
            + (["popover-live.png", "hud-glass.png", "hud-answer-live.png"] if live else []))


def expected_files(language, live=False, used=False):
    return set(inventory(language, live, used))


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


def current_platform():
    return "windows" if sys.platform == "win32" else "macos"


def scale_of(default_width):
    """The capture's scale (1, 1.25, 1.5, 2…), from a default-size Settings picture: its width over 960, to a quarter."""
    return max(0.25, round(default_width / SETTINGS_WIDTH * 4) / 4)


def narrow_range(scale, platform, width=NARROW_WIDTH):
    """The widths (lowest, highest) a `narrow-*` picture may have, in pixels (`width`: another window width in points,
    checked the same way: OPENING_WIDTH for `default-*`)."""
    high = round(width * scale) + SIZE_TOLERANCE
    if platform == "windows":
        return round((width - WINDOWS_FRAME) * scale), high
    return round(width * scale) - SIZE_TOLERANCE, high


def wide_minimum(scale, platform):
    """The least width a `wide-*` picture may have, in pixels."""
    if platform == "windows":
        return round(WINDOWS_WIDE_WIDTH * scale)
    return round(WIDE_WIDTH * scale) - SIZE_TOLERANCE


def asked_sizes(directory):
    """The sizes a live macOS run asked its resized windows for, in points (WO-72: `window-sizes.txt`), by picture name.
    Empty when the file isn't there (an off-screen run), and for the Windows run's lines, which are in DIP."""
    path = directory / WINDOW_SIZES
    if not path.is_file():
        return {}
    asked = {}
    for line in path.read_text(encoding="utf-8-sig", errors="replace").splitlines():
        if match := ASKED_SIZE.match(line.strip()):
            asked[match[1]] = (int(match[2]), int(match[3]))
    return asked


def size_errors(widths, language, platform, asked=None):
    """Each `narrow-*` / `wide-*` picture whose width shows the window wasn't resized (see WIDE_PAGES for the rules).
    `widths`: the decoded pictures' widths by name. The scale is read from the page's default-size picture. `asked`
    (macOS live, WO-72): the sizes in points the app logged it asked for, which a `wide-*` picture is held to instead."""
    asked = asked or {}
    errors = []
    for page in PAGES:
        default = widths.get(f"settings-{language}-{page}.png")
        if default is None:
            continue
        scale = scale_of(default)
        narrow_name = f"narrow-{language}-{page}.png"
        if (narrow := widths.get(narrow_name)) is not None:
            low, high = narrow_range(scale, platform)
            if not low <= narrow <= high:
                errors.append(f"{narrow_name}: {narrow} px wide, not the minimum ({low}–{high} px at {scale:g}×): "
                              "the window wasn't shrunk to its minimum before the capture")
        opening_name = f"{OPENING_PREFIX}-{language}-{page}.png"
        if (opening := widths.get(opening_name)) is not None:
            low, high = narrow_range(scale, platform, OPENING_WIDTH)
            if not low <= opening <= high:
                errors.append(f"{opening_name}: {opening} px wide, not the size the app opens at ({low}–{high} px at "
                              f"{scale:g}×): the window wasn't resized to 1180 × 760 before the capture")
        links_name = f"links-{language}.png"
        if page == LINKS_PAGE and (links := widths.get(links_name)) is not None:
            low, high = narrow_range(scale, platform)
            if not low <= links <= high:
                errors.append(f"{links_name}: {links} px wide, not the minimum ({low}–{high} px at {scale:g}×): "
                              "the window wasn't at its minimum for the capture")
        wide_name = f"wide-{language}-{page}.png"
        least = wide_minimum(scale, platform)
        if platform == "macos" and wide_name in asked:
            least = min(least, round(asked[wide_name][0] * scale) - SIZE_TOLERANCE)
        if (wide := widths.get(wide_name)) is not None and wide < least:
            errors.append(f"{wide_name}: {wide} px wide, less than {least} px at {scale:g}×: "
                          "the window wasn't widened before the capture"
                          + (" (on Windows: the runner's display wasn't raised, see window-sizes.txt)"
                             if platform == "windows" else ""))
    return errors


def height_message(name, height, expected, scale, asked=False):
    """What a picture not as tall as its window was sized says: shorter or taller, and what that means (WO-72: a live
    wide picture held short by the screen was reported as pushed taller)."""
    where = f"{height} px tall, not {expected} ± {SIZE_TOLERANCE} px at {scale:g}×"
    if asked:
        where += f" (the size the app logged in {WINDOW_SIZES})"
    if height < expected:
        return (f"{name}: {where}: the window is shorter than it was sized (a live window is held to the screen's "
                f"visible frame; see {WINDOW_SIZES})")
    return f"{name}: {where}: a view's minimum height pushed the window taller than it was sized"


def height_errors(sizes, language, platform, asked=None):
    """Each macOS Settings picture (`default-*`, `settings-*`, `bottom-*`, `narrow-*`, `wide-*`, `links-*`) not as tall as its window
    was sized (see MAC_HEIGHTS; `links-*` as `narrow-*`). `sizes`: the decoded pictures' (width, height) by name. The scale is read from the page's
    default-size picture. `asked` (macOS live, WO-72): the sizes in points the app logged it asked for, which win over
    MAC_HEIGHTS. Windows: none."""
    if platform != "macos":
        return []
    asked = asked or {}
    errors = []
    for page in PAGES:
        default = sizes.get(f"settings-{language}-{page}.png")
        if default is None:
            continue
        scale = scale_of(default[0])
        pictures = [(f"{prefix}-{language}-{page}.png", height) for prefix, height in MAC_HEIGHTS.items()]
        if page == LINKS_PAGE:
            pictures.append((f"links-{language}.png", MAC_HEIGHTS["narrow"]))
        for name, height in pictures:
            if (size := sizes.get(name)) is None:
                continue
            logged = name in asked
            expected = round((asked[name][1] if logged else height) * scale)
            if abs(size[1] - expected) > SIZE_TOLERANCE:
                errors.append(height_message(name, size[1], expected, scale, logged))
    # Finding a setting: at the default size, the landing page's scale.
    if (landing := sizes.get(f"settings-{language}-{LANDED_PAGE}.png")) is not None:
        scale = scale_of(landing[0])
        expected = round(MAC_FIND_HEIGHT * scale)
        for prefix in FIND_PICTURES:
            name = f"{prefix}-{language}.png"
            if (size := sizes.get(name)) is not None and abs(size[1] - expected) > SIZE_TOLERANCE:
                errors.append(height_message(name, size[1], expected, scale))
    return errors


def grey(path):
    """The picture at `path` in grey (white under any transparency), decoded."""
    with Image.open(path) as image:
        image.load()
        rgba = image.convert("RGBA")
    return Image.alpha_composite(Image.new("RGBA", rgba.size, "white"), rgba).convert("L")


def bottom_errors(directory, language, live=False):
    """Each `bottom-*` picture that isn't its page scrolled: another size than the page's `settings-*` picture, or
    differing from it by less than BOTTOM_DIFFERENCE on average (an unscrolled capture). A picture that is missing or
    can't be read is left to `check`, which reports it as such."""
    if not has_bottom(language, live):
        return []
    errors = []
    for page in BOTTOM_PAGES:
        top, bottom = f"settings-{language}-{page}.png", f"bottom-{language}-{page}.png"
        try:
            first, end = grey(directory / top), grey(directory / bottom)
        except (OSError, ValueError, SyntaxError):
            continue
        if first.size != end.size:
            errors.append(f"{bottom}: {end.size[0]}×{end.size[1]}, not the size of {top} "
                          f"({first.size[0]}×{first.size[1]}): it isn't the same window scrolled")
            continue
        difference = ImageStat.Stat(ImageChops.difference(first, end)).mean[0]
        if difference < BOTTOM_DIFFERENCE:
            errors.append(f"{bottom}: differs from {top} by {difference:.2f} on average, less than "
                          f"{BOTTOM_DIFFERENCE}: the page wasn't scrolled to its end before the capture")
    return errors


def links_errors(directory, language, live=False):
    """`links-*` that isn't General scrolled to its links at the minimum size: another size than the page's
    `narrow-*` picture, or differing from it by less than BOTTOM_DIFFERENCE on average (a capture that didn't scroll).
    A picture that is missing or can't be read is left to `check`."""
    if not has_links(language, live):
        return []
    top, links = f"narrow-{language}-{LINKS_PAGE}.png", f"links-{language}.png"
    try:
        first, scrolled = grey(directory / top), grey(directory / links)
    except (OSError, ValueError, SyntaxError):
        return []
    if first.size != scrolled.size:
        return [f"{links}: {scrolled.size[0]}×{scrolled.size[1]}, not the size of {top} "
                f"({first.size[0]}×{first.size[1]}): it isn't the page at its minimum"]
    difference = ImageStat.Stat(ImageChops.difference(first, scrolled)).mean[0]
    if difference < BOTTOM_DIFFERENCE:
        return [f"{links}: differs from {top} by {difference:.2f} on average, less than {BOTTOM_DIFFERENCE}: "
                "the page wasn't scrolled to its links before the capture"]
    return []


def warning_errors(directory, language, live=False):
    """`warning-<lang>-settings-ai.png` if it isn't the size of the page's `settings-*` picture: the same window at the
    default size, with clean-up on a provider that has no key. A picture that is missing or can't be read is left to
    `check`."""
    if live:
        return []
    top, warning = f"settings-{language}-{WARNING_PAGE}.png", f"warning-{language}-{WARNING_PAGE}.png"
    try:
        first, warned = grey(directory / top), grey(directory / warning)
    except (OSError, ValueError, SyntaxError):
        return []
    if first.size != warned.size:
        return [f"{warning}: {warned.size[0]}×{warned.size[1]}, not the size of {top} "
                f"({first.size[0]}×{first.size[1]}): it isn't the same window at the default size"]
    return []


def landed_errors(directory, language, live=False):
    """`landed-<lang>.png` if it isn't LANDED_PAGE scrolled to the row it landed on, in the middle of the page: another
    size than the page's `settings-*` picture, or differing from it by less than BOTTOM_DIFFERENCE on average (a landing
    that didn't scroll); or, where the scenario has the page's `bottom-*` picture, differing from that by less than
    BOTTOM_DIFFERENCE (a landing that only scrolled to the page's end). A live run (WO-26) is checked against its own
    `settings-*` picture; it has no `bottom-*`. A picture that is missing or can't be read is left to `check`, and a
    `bottom-*` picture of another size to `bottom_errors`."""
    top, landed = f"settings-{language}-{LANDED_PAGE}.png", f"landed-{language}.png"
    try:
        first, there = grey(directory / top), grey(directory / landed)
    except (OSError, ValueError, SyntaxError):
        return []
    if first.size != there.size:
        return [f"{landed}: {there.size[0]}×{there.size[1]}, not the size of {top} "
                f"({first.size[0]}×{first.size[1]}): it isn't the same window landed on a row"]
    difference = ImageStat.Stat(ImageChops.difference(first, there)).mean[0]
    if difference < BOTTOM_DIFFERENCE:
        return [f"{landed}: differs from {top} by {difference:.2f} on average, less than {BOTTOM_DIFFERENCE}: "
                "the page wasn't scrolled to the row it landed on before the capture"]
    if not has_bottom(language, live):
        return []
    end = f"bottom-{language}-{LANDED_PAGE}.png"
    try:
        last = grey(directory / end)
    except (OSError, ValueError, SyntaxError):
        return []
    if last.size != there.size:
        return []
    difference = ImageStat.Stat(ImageChops.difference(last, there)).mean[0]
    if difference < BOTTOM_DIFFERENCE:
        return [f"{landed}: differs from {end} by {difference:.2f} on average, less than {BOTTOM_DIFFERENCE}: "
                "the page was scrolled to its end, not to the row it landed on in its middle"]
    return []


def crowded_errors(sizes, language, live=False):
    """Each `crowded-*` picture (WO-51) not the size of its page's `wide-*` picture, ± SIZE_TOLERANCE: the same wide
    window, with more data. `sizes`: the decoded pictures' (width, height) by name; a missing one is left to `check`."""
    if not has_crowded(language, live):
        return []
    errors = []
    pairs = [(f"wide-{language}-{page}.png", f"crowded-{language}-{page}.png") for page in CROWDED_PAGES]
    pairs.append((f"wide-{language}-{PROVIDERS_REMOVED_PAGE}.png", f"{PROVIDERS_REMOVED_PICTURE}-{language}.png"))
    for wide, crowded in pairs:
        if (first := sizes.get(wide)) is None or (second := sizes.get(crowded)) is None:
            continue
        if any(abs(a - b) > SIZE_TOLERANCE for a, b in zip(first, second)):
            errors.append(f"{crowded}: {second[0]}×{second[1]}, not the size of {wide} ({first[0]}×{first[1]}): "
                          "it isn't the same wide window")
    return errors


def history_long_errors(directory, language, live=False, used=False):
    """`history-long-*` (WO-64, WO-85) not History wide on the long dictation: another size than `wide-*-history`, or
    the end or the Next differing from the first screen by less than BOTTOM_DIFFERENCE (a detail that wasn't scrolled
    to its comparison, or a Next that didn't move to a change). A picture that is missing or can't be read is left to
    `check`."""
    if not has_history_long(language, live, used):
        return []
    wide = f"wide-{language}-history.png"
    first, *later = (f"{name}-{language}.png" for name in HISTORY_LONG_PICTURES)
    try:
        page, top = grey(directory / wide), grey(directory / first)
        scrolled = [(name, grey(directory / name)) for name in later]
    except (OSError, ValueError, SyntaxError):
        return []
    errors = [f"{name}: {image.size[0]}×{image.size[1]}, not the size of {wide} ({page.size[0]}×{page.size[1]}): "
              "it isn't History's wide window"
              for name, image in [(first, top)] + scrolled
              if any(abs(a - b) > SIZE_TOLERANCE for a, b in zip(page.size, image.size))]
    # WO-93: the German one at the minimum, as History's own narrow picture.
    narrow = f"narrow-{language}-history.png"
    try:
        minimum, german = grey(directory / narrow), grey(directory / HISTORY_LONG_NARROW_PICTURE)
    except (OSError, ValueError, SyntaxError):
        minimum = german = None
    if minimum is not None and any(abs(a - b) > SIZE_TOLERANCE for a, b in zip(minimum.size, german.size)):
        errors.append(f"{HISTORY_LONG_NARROW_PICTURE}: {german.size[0]}×{german.size[1]}, not the size of {narrow} "
                      f"({minimum.size[0]}×{minimum.size[1]}): it isn't History's window at its minimum")
    # WO-99: the conversation and the Questions chip, wide; WO-146: the record redone twice, wide too.
    for name in [f"{name}-{language}.png" for name in HISTORY_THREAD_PICTURES] + [HISTORY_REDONE_PICTURE.format(language=language)]:
        try:
            image = grey(directory / name)
        except (OSError, ValueError, SyntaxError):
            continue
        if any(abs(a - b) > SIZE_TOLERANCE for a, b in zip(page.size, image.size)):
            errors.append(f"{name}: {image.size[0]}×{image.size[1]}, not the size of {wide} ({page.size[0]}×{page.size[1]}): "
                          "it isn't History's wide window")
    if errors:
        return errors
    for name, image in scrolled:
        if image.size != top.size:
            continue
        difference = ImageStat.Stat(ImageChops.difference(top, image)).mean[0]
        if difference < BOTTOM_DIFFERENCE:
            what = ("Next didn't scroll to a change" if name.startswith("history-long-next-")
                    else "the detail wasn't scrolled to the comparison")
            errors.append(f"{name}: differs from {first} by {difference:.2f} on average, less than {BOTTOM_DIFFERENCE}: "
                          f"{what} before the capture")
    return errors


def check(directory, language, live=False, platform=None, used=False):
    """Every problem with a scenario's pictures. `platform`: "macos" or "windows" (which `wide-*` rule applies); by
    default the one this runs on. `used`: the scenario is en-light-used (History on a long dictation too)."""
    platform = platform or current_platform()
    errors = []
    sizes = {}
    expected = expected_files(language, live, used)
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
                sizes[name] = image.size
            if not live and name.startswith("popover-") and (problem := panel_side_problem(path)):
                errors.append(f"{name}: {problem}")
        except (OSError, ValueError, SyntaxError) as error:
            errors.append(f"{name}: {error}")
    widths = {name: size[0] for name, size in sizes.items()}
    asked = asked_sizes(directory) if platform == "macos" else {}
    return (errors + size_errors(widths, language, platform, asked) + height_errors(sizes, language, platform, asked)
            + bottom_errors(directory, language, live) + links_errors(directory, language, live)
            + landed_errors(directory, language, live) + warning_errors(directory, language, live)
            + crowded_errors(sizes, language, live) + history_long_errors(directory, language, live, used)
            + layout_errors(directory, language, live) + sidebar_errors(directory, language, live)
            + panel_height_errors(sizes, language, live) + onboarding_title_errors(directory, language)
            + number_box_errors(directory) + tall_row_errors(directory) + prompt_errors(directory)
            + help_errors(directory) + one_line_errors(directory))


def read_layout(directory):
    """`layout.txt` (WO-101) as {picture: (layout, left, right)}; None when the file isn't there. A line that doesn't
    parse is left out."""
    path = Path(directory) / LAYOUT_FILE
    if not path.is_file():
        return None
    layout = {}
    for line in path.read_text(encoding="utf-8-sig", errors="replace").splitlines():
        columns = [column.strip() for column in line.split("\t")]
        if len(columns) != 4:
            continue
        try:
            layout[columns[0]] = (columns[1], float(columns[2]), float(columns[3]))
        except ValueError:
            continue
    return layout


def layout_errors(directory, language, live=False):
    """The column rule (WO-101), at the size the app opens at (`default-*`): a two-column page that isn't in two
    columns, or whose taller column is over COLUMN_RATIO_MAX times its shorter; a single page laid out in two columns; a
    page missing from `layout.txt`, or the file missing. Not in a live run, which writes none."""
    if live:
        return []
    layout = read_layout(directory)
    if layout is None:
        return [f"missing {LAYOUT_FILE}: the snapshot run writes each settings page's columns there (WO-101)"]
    errors = []
    for page in TWO_COLUMN_PAGES + SINGLE_PAGES + PAIRED_PAGES:
        picture = f"{OPENING_PREFIX}-{language}-{page}.png"
        if picture not in layout:
            errors.append(f"{LAYOUT_FILE}: no line for {picture}")
            continue
        kind, left, right = layout[picture]
        wanted = kind if page in PAIRED_PAGES else "twoColumn" if page in TWO_COLUMN_PAGES else "single"
        if kind != wanted:
            errors.append(f"{picture}: {LAYOUT_FILE} says {kind}, but the page is {wanted}")
        elif wanted == "twoColumn":
            if min(left, right) <= 0:
                errors.append(f"{picture}: a two-column page in one column at the size the app opens at "
                              f"({left:.0f} and {right:.0f})")
            elif max(left, right) / min(left, right) > COLUMN_RATIO_MAX:
                errors.append(f"{picture}: its columns are {left:.0f} and {right:.0f} tall, "
                              f"{max(left, right) / min(left, right):.1f}× apart, over {COLUMN_RATIO_MAX}×: "
                              "make it single (WO-101) or balance its sections")
        elif right > 0:
            errors.append(f"{picture}: a single page laid out in two columns ({left:.0f} and {right:.0f})")
    return errors


SIDEBAR_FILE = "sidebar.txt"


def read_sidebar(directory):
    """`sidebar.txt` (WO-103) as {picture: (lastRowBottom or None, footerTop)}; None when the file isn't there. The last
    row's bottom is None where the line says `none` (the row wasn't drawn). A line that doesn't parse is left out."""
    path = Path(directory) / SIDEBAR_FILE
    if not path.is_file():
        return None
    sidebar = {}
    for line in path.read_text(encoding="utf-8-sig", errors="replace").splitlines():
        columns = [column.strip() for column in line.split("\t")]
        if len(columns) != 3:
            continue
        try:
            bottom = None if columns[1] == "none" else float(columns[1])
            sidebar[columns[0]] = (bottom, float(columns[2]))
        except ValueError:
            continue
    return sidebar


def sidebar_errors(directory, language, live=False):
    """The sidebar fits (WO-103): a picture whose last row ends below the footer's top (the status), or wasn't
    drawn; the file missing, or without a page's `narrow-*` picture (the minimum size, where it's tightest). Not in a
    live run, which writes none."""
    if live:
        return []
    sidebar = read_sidebar(directory)
    if sidebar is None:
        return [f"missing {SIDEBAR_FILE}: the snapshot run writes where the sidebar's last row and its footer are (WO-103)"]
    errors = []
    for page in PAGES:
        picture = f"narrow-{language}-{page}.png"
        if picture not in sidebar:
            errors.append(f"{SIDEBAR_FILE}: no line for {picture}")
    for picture, (bottom, footer) in sorted(sidebar.items()):
        if bottom is None:
            errors.append(f"{picture}: the sidebar's last row wasn't drawn ({SIDEBAR_FILE}): the pages don't fit over "
                          "its foot")
        elif bottom > footer:
            errors.append(f"{picture}: the sidebar's last row ends at {bottom:.0f}, under its foot at "
                          f"{footer:.0f} ({SIDEBAR_FILE}): the pages don't fit at this size")
    return errors


# The cut-line gate (WO-91): the files it compares, and the allowed cuts.
TRIMMED_FILE = "trimmed.txt"
WORD_BREAKS_FILE = "wordbreaks.txt"
# WO-113: every wrapped text of SQUEEZED_LINES lines or more in a block under SQUEEZED_WIDTH px / pt
# (`<picture>\t<text>\t<lines>\t<width>`), and every text clipped without an ellipsis: narrower than its text, or out
# past the picture's left or right edge (`<picture>\t<text>\t<why>`). Both apps write both (UISnapshots.cs,
# FitProbe.swift).
SQUEEZED_FILE = "squeezed.txt"
CLIPPED_FILE = "clipped.txt"
SQUEEZED_LINES = 3
SQUEEZED_WIDTH = 160
# The files new in WO-113 hold every line to trim-allow.txt, whatever the baseline has (WO-127): an allowance deleted, or
# never written, would otherwise be invisible once its line is in a baseline (3.18.0's onboarding-fr-4.png). The older
# files keep WO-91's rule: a line fails only if the baseline didn't have it, and a baseline without the file isn't
# compared.
STRICT_FILES = (SQUEEZED_FILE, CLIPPED_FILE)
CUT_FILES = (TRIMMED_FILE, WORD_BREAKS_FILE) + STRICT_FILES
TRIM_ALLOW = Path(__file__).with_name("trim-allow.txt")
WHAT = {
    TRIMMED_FILE: "cut off",
    WORD_BREAKS_FILE: "broken inside a word",
    SQUEEZED_FILE: f"squeezed ({SQUEEZED_LINES}+ lines under {SQUEEZED_WIDTH})",
    CLIPPED_FILE: "clipped",
}


# How far past the picture's edge a frame may reach before it's clipped: rounding (FitProbe.clipSlack, UISnapshots.cs'
# ClipSlack).
CLIP_SLACK = 1
# A side clip's reason in clipped.txt: "out of 0…624: -31…12" (the picture's width, then the frame's left and right).
# Windows may write a minus sign (U+2212) for the hyphen.
OUT_OF = re.compile(r"out of 0…(-?\d+): ([-−]?\d+)…([-−]?\d+)")


def side_frame(why):
    """The (width, left, right) of a side clip's reason ("out of 0…624: -31…12"), or None for another reason."""
    match = OUT_OF.fullmatch(why.strip())
    if not match:
        return None
    width, left, right = (int(value.replace("−", "-")) for value in match.groups())
    return width, left, right


def crosses_side(left, right, width, slack=CLIP_SLACK):
    """WO-118, the rule of FitProbe.crossesSide: a frame from `left` to `right` is cut by a side of a picture `width`
    wide when some of it is in the picture and it reaches past an edge by more than `slack`. A frame wholly outside
    belongs to something not drawn there (a step sliding away, a page kept laid out at its last size)."""
    if width <= 0 or right <= left:
        return False
    in_picture = right > 0 and left < width
    return in_picture and (left < -slack or right > width + slack)


def wholly_outside(why):
    """Whether a clipped.txt reason is a side clip whose frame is wholly outside the picture: not a clip (WO-118)."""
    frame = side_frame(why)
    if frame is None:
        return False
    width, left, right = frame
    return not (right > 0 and left < width)


# WO-126: the page or step a picture shows, the same table as FitProbe.scope(ofPicture:). macOS writes a side clip's
# text's own page or step in a fourth column ("scope=modes"), and a side clip of another page or step than the
# picture's isn't a clip: SwiftUI keeps pages and onboarding steps that aren't drawn laid out.
SCOPE_ALIASES = {"landed": "settings-recording", "links": "settings-general", "general": "settings-general", "providers": "settings-ai",
                 "shortcut": "modes"}
SCOPE_SIZED = ("default", "settings", "wide", "narrow", "bottom", "crowded", "warning", "opening")
SCOPE_COLUMN = "scope="


def picture_scope(picture):
    """WO-126: the page or onboarding step `picture` shows, or None for a picture of no page (the HUD, the panel, the
    Scratchpad, search's results). `onboarding-<lang>-<n>.png` (and `…-<n>-permission.png`) is `onboarding-<n>`; `<size>-<lang>-<page>….png` its
    page, the longest there is (`words-you` before `words`); `<page>-….png` its page; `landed-*`, `links-*`, `general-*`,
    `providers-removed-*` and `shortcut-ask-set-*` the page they're on."""
    stem = picture[:-4] if picture.endswith(".png") else picture
    words = stem.split("-")
    first = words[0]
    if first == "onboarding":
        return f"onboarding-{words[2]}" if len(words) >= 3 else None
    if first in SCOPE_SIZED:
        return next((page for page in ("-".join(words[2:4]), words[2]) if page in PAGES), None) if len(words) >= 3 else None
    if first in PAGES:
        return first
    return SCOPE_ALIASES.get(first)


def out_of_scope(picture, columns):
    """WO-126: whether a clipped.txt line's columns name a scope (`scope=<page or step>`) other than its picture's."""
    scope = next((column[len(SCOPE_COLUMN):] for column in columns[3:] if column.startswith(SCOPE_COLUMN)), None)
    return scope is not None and scope != picture_scope(picture)


def unexpected_cuts(directory):
    """A scenario's cuts nobody meant, by file: {file name: {(picture, text)}}. `trimmed.txt` lines tagged `expected`
    (a dictation's preview, WO-72) are left out; every `wordbreaks.txt`, `squeezed.txt` and `clipped.txt` line counts,
    except a side clip whose frame is wholly outside the picture (WO-118: something not drawn there) or whose text is of
    another page or step than the picture's (WO-126). A file that isn't there is left out of the result, so it's never
    compared."""
    cuts = {}
    for name in CUT_FILES:
        path = Path(directory) / name
        if not path.is_file():
            continue
        found = set()
        for line in path.read_text(encoding="utf-8-sig", errors="replace").splitlines():
            if not line.strip():
                continue
            columns = [column.strip() for column in line.split("\t")]
            picture, text = columns[0], columns[1] if len(columns) > 1 else ""
            if name == TRIMMED_FILE and len(columns) > 2 and columns[2] == "expected":
                continue
            if name == CLIPPED_FILE and len(columns) > 2 and (wholly_outside(columns[2]) or out_of_scope(picture, columns)):
                continue
            found.add((picture, text))
        cuts[name] = found
    return cuts


def read_allow(path=TRIM_ALLOW):
    """The cuts the gate lets through (`trim-allow.txt`): (picture pattern, text pattern, reason) triples. Blank lines
    and lines starting with `#` are skipped. A line without all three, tab-separated, is an error: every allowed cut
    says why."""
    allowed = []
    path = Path(path)
    if not path.is_file():
        return allowed
    for number, line in enumerate(path.read_text(encoding="utf-8").splitlines(), 1):
        if not line.strip() or line.lstrip().startswith("#"):
            continue
        columns = [column.strip() for column in line.split("\t")]
        if len(columns) != 3 or not all(columns):
            raise ValueError(f"{path.name}:{number}: want picture, text and reason, tab-separated: {line!r}")
        allowed.append(tuple(columns))
    return allowed


def is_allowed(picture, text, allowed):
    return any(fnmatch.fnmatchcase(picture, picture_pattern) and fnmatch.fnmatchcase(text, text_pattern)
               for picture_pattern, text_pattern, _ in allowed)


def baseline_names(picture):
    """`picture` and, where it's named after a page an earlier version had (BASELINE_RENAMES), the same name after each page
    that page's rows went to: `default-en-ai.png` is also `default-en-settings-ai.png`."""
    stem, dot, suffix = picture.rpartition(".")
    parts = (stem if dot else picture).split("-")
    names = [[]]
    for part in parts:
        options = (part,) + tuple(p for p in BASELINE_RENAMES.get(part, ()) if p != part)
        names = [name + [option] for name in names for option in options]
    return {"-".join(name) + (dot + suffix if dot else "") for name in names}


def new_cut_errors(directory, baseline, allowed=None):
    """The cuts in a scenario's `directory` that `allowed` (default: trim-allow.txt) doesn't let through, one error
    each:
    - `squeezed.txt` and `clipped.txt` (WO-127): every line, baseline or not;
    - `trimmed.txt` and `wordbreaks.txt` (WO-91): a line its `baseline` folder (the same scenario in the previous run)
      didn't have. Nothing when there's no baseline, or for a file the baseline doesn't have: the first run passes."""
    allowed = read_allow() if allowed is None else allowed
    has_baseline = baseline is not None and Path(baseline).is_dir()
    before = ({name: {(renamed, text) for picture, text in cuts for renamed in baseline_names(picture)}
               for name, cuts in unexpected_cuts(baseline).items()} if has_baseline else {})
    errors = []
    for name, cuts in unexpected_cuts(directory).items():
        what = WHAT[name]
        if name in STRICT_FILES:
            for picture, text in sorted(cuts):
                if not is_allowed(picture, text, allowed):
                    errors.append(f"{picture}: text {what} ({name}: every line needs a trim-allow.txt line with a "
                                  f"reason, baseline or not): {text}")
            continue
        if name not in before:
            continue
        for picture, text in sorted(cuts - before[name]):
            if not is_allowed(picture, text, allowed):
                errors.append(f"{picture}: new text {what} ({name}; allow it in trim-allow.txt with a reason if "
                              f"meant): {text}")
    return errors


def stale_allowances(cuts, allowed=None):
    """WO-127: the `allowed` lines (default: trim-allow.txt) that let none of `cuts` through, (picture, text) pairs from
    every scenario of a run, in the file's order: stale, to be deleted once neither app's run has their line."""
    allowed = read_allow() if allowed is None else allowed
    cuts = list(cuts)
    return [line for line in allowed
            if not any(fnmatch.fnmatchcase(picture, line[0]) and fnmatch.fnmatchcase(text, line[1])
                       for picture, text in cuts)]


# The ink check (WO-127): a text drawn in a clear brush fits perfectly, so no fit audit sees it (3.18.0's Windows
# hud-answer-long.png had no answer in any scenario). For the pictures whose text must be seen, a band of the picture,
# in fractions of its width and height (left, top, right, bottom), must have ink: at least INK_SHARE of its pixels
# differ from the band's median grey by INK_CONTRAST or more. The bands leave out the scroll bar at the HUD's right.
INK_BANDS = {
    "hud-answer-long.png": ("the answer, between the question row and the buttons", (0.05, 0.20, 0.85, 0.78)),
    "hud-answer.png": ("the answer", (0.05, 0.40, 0.85, 0.70)),
}
INK_SHARE = 0.005
INK_CONTRAST = 60
# WO-176: the same, for texts that move with the page: (what it is, how its text starts) for each picture. The app writes
# where every text of these pictures is drawn (TEXT_RECTS_FILE: FitProbe.swift's rectPictures, TrimAudit.cs' RectPictures);
# each one in the picture that starts so must have ink in its rectangle, and there must be one.
TEXT_RECTS_FILE = "textrects.txt"
SAMPLE_INSTRUCTION = "Turn what I said into a reply email"
INK_TEXTS = {
    "modes-own-en.png": (("the instruction", SAMPLE_INSTRUCTION),),
    # WO-156: a mode with the selected text as its context (WO-152) and the clean-up's model (WO-161).
    "modes-custom-mode-context-en.png": (("the instruction", SAMPLE_INSTRUCTION),
                                        ("the Context row's value", "Selected text"),
                                        ("the Model row's value", "Same as clean-up")),
    # WO-146: History's detail on the record redone twice, the newest of its two earlier versions.
    "history-redone-en.png": (("the first earlier version", "Tell Sam the launch moved to Thursday, and ask whether"),),
}
# How far past the picture's edge a rectangle may reach, in points or DIPs, and still be in the picture: rounding.
RECT_SLACK = 1

# The panel's side rule (WO-176): this many columns (points or DIPs, at the picture's scale) just inside each side...
PANEL_SIDE = 8
# ...must be one colour in each row of pixels: their greys at most this far apart.
PANEL_SIDE_CONTRAST = 10
# But not the outermost ones: Windows 11 (the arm64 runner) draws a window's own frame there, 2 wide, and a
# line of light inside it.
PANEL_FRAME = 3
PANEL_WIDTH = 340  # PanelMetrics.width, PopoverWindow.WidthDips: tells the picture's scale
PANEL_HEIGHT_TOLERANCE = 1  # points (WO-182)

# The onboarding's frame (WO-183): how far apart the four steps' titles may start, in points of the 640-wide window
# (4.5: each step has its own height, so not in shares of it; the window grows and shrinks from its top edge), and where
# a title's left edge may be (4.3: titles start at the steps' left side, 44 of 640, or after step 1's tile; nothing
# hugging the window's edge).
ONBOARDING_WIDTH = 640
ONBOARDING_TITLE_TOLERANCE = 2
ONBOARDING_TITLE_LEFT = (0.04, 0.2)

# The number box (WO-184): Maximum recording's number and its unit in this picture, where textrects.txt has them (Windows:
# WinUI's field sets its text from its top, macOS' is a text field of the sheet's own)...
NUMBER_BOX = ("default-en-settings-recording.png", "20", "min")
# ...stand on one baseline within this many points or DIPs. Neither has a letter under its baseline.
NUMBER_BOX_TOLERANCE = 1
# An empty field's prompt (WO-223): its contrast to the field, WCAG's. `sheet.secondary` is 5.3:1 on the control fill in Light
# and 5.9:1 in Dark; something typed is over 9:1.
PROMPT_MIN, PROMPT_MAX = 4.5, 6.5
PROMPT_MARK = "prompt"
# A "?" beside a title (WO-223): one was 1.4:1.
HELP_MIN = 3
HELP_MARK = "help"
# ...but not in a picture of something open over the page (a sheet, a menu, the model picker): it covers and dims the page's "?"s,
# which the page's own pictures show.
HELP_COVERED = ("general-sync-kept-*.png", "modes-mode-model-picker-*.png", "modes-new-*.png")
# Texts drawn on one line (WO-223): the pictures, what's in the text, and the most points or DIPs its rectangle is tall. A
# caption's line is 14 (macOS) or 16 (Windows), a row title's 17 or 20: between one line of it and two.
ONE_LINE = (
    ("popover-*.png", "→", 22),
    ("popover-en-modes.png", "Förmliche E-Mail-Antwort", 30),
    ("modes-custom-modes-full-en.png", "Förmliche E-Mail-Antwort", 30),
)
# Settings rows laid out taller than their text needs (WO-184, Windows): `<picture>\t<row>\t<DIPs>`, empty when none is.
TALL_ROWS_FILE = "rows.txt"


def ink_share(path, band):
    """WO-127: the share of `band`'s pixels (fractions: left, top, right, bottom) in the picture at `path` whose grey is
    INK_CONTRAST or more from the band's median grey."""
    image = grey(path)
    width, height = image.size
    left, top, right, bottom = band
    box = (round(left * width), round(top * height), round(right * width), round(bottom * height))
    histogram = image.crop(box).histogram()
    total = sum(histogram)
    if not total:
        return 0.0
    seen, median = 0, 0
    for value, count in enumerate(histogram):
        seen += count
        if seen * 2 >= total:
            median = value
            break
    inked = sum(count for value, count in enumerate(histogram) if abs(value - median) >= INK_CONTRAST)
    return inked / total


def one_line_results(directory):
    """WO-223: [(picture, text, height, limit)] of each ONE_LINE text in `textrects.txt`, in points or DIPs; the height is
    None where the app wrote the picture's texts and that one isn't among them."""
    path = Path(directory) / TEXT_RECTS_FILE
    texts = {}
    if path.is_file():
        for line in path.read_text(encoding="utf-8-sig", errors="replace").splitlines():
            columns = line.split("\t")
            try:
                texts.setdefault(columns[0], []).append((columns[1].strip(), float(columns[5]) - float(columns[3])))
            except (ValueError, IndexError):
                continue
    results = []
    for pattern, part, limit in ONE_LINE:
        for picture in fnmatch.filter(texts, pattern):
            found = [(picture, text, height, limit) for text, height in texts[picture] if part in text]
            results += found or [(picture, part, None, limit)]
    return results


def one_line_errors(directory):
    """WO-223: one error for each ONE_LINE text that takes two lines, or that isn't where it should be."""
    return [f"{picture}: “{text}” " + ("isn't in the picture: its words changed (ONE_LINE)" if height is None
                                       else f"is {height:.0f} tall, over {limit}: on two lines, with room for one")
            for picture, text, height, limit in one_line_results(directory) if height is None or height > limit]


def read_text_rects(directory, mark=None):
    """`textrects.txt` (WO-176) as {picture: [(text, (left, top, right, bottom))]}, the rectangle in fractions of the
    picture's size. {} when the file isn't there; a line that doesn't parse, or a rectangle that isn't wholly in the
    picture (a text scrolled out of it), is left out. `mark`: only those with it in the ninth column
    (PROMPT_MARK, HELP_MARK)."""
    path = Path(directory) / TEXT_RECTS_FILE
    rects = {}
    if not path.is_file():
        return rects
    for line in path.read_text(encoding="utf-8-sig", errors="replace").splitlines():
        columns = line.split("\t")
        if mark and columns[8:9] != [mark]:
            continue
        try:
            picture, text = columns[0], columns[1].strip()
            left, top, right, bottom, width, height = (float(column) for column in columns[2:8])
        except (ValueError, IndexError):
            continue
        if width <= 0 or height <= 0 or right <= left or bottom <= top:
            continue
        if min(left, top) < -RECT_SLACK or right > width + RECT_SLACK or bottom > height + RECT_SLACK:
            continue
        band = (max(left, 0) / width, max(top, 0) / height, min(right / width, 1), min(bottom / height, 1))
        rects.setdefault(picture, []).append((text, band))
    return rects


def ink_results(directory):
    """WO-127, WO-176: [(picture, what, share)] for each INK_BANDS picture in `directory`, then each text of an INK_TEXTS
    one, in the tables' order. The share is the smallest where a text is drawn more than once, None for a text the app
    found nowhere in the picture. A picture that's missing or doesn't decode is left out (the inventory check reports
    it)."""
    results = []
    for picture, (what, band) in INK_BANDS.items():
        path = Path(directory) / picture
        if not path.is_file():
            continue
        try:
            results.append((picture, what, ink_share(path, band)))
        except (OSError, ValueError, SyntaxError):
            continue
    rects = read_text_rects(directory)
    for picture, texts in INK_TEXTS.items():
        path = Path(directory) / picture
        if not path.is_file():
            continue
        for what, start in texts:
            try:
                shares = [ink_share(path, band) for text, band in rects.get(picture, []) if text.startswith(start)]
            except (OSError, ValueError, SyntaxError):
                break
            results.append((picture, f"{what} (“{start}…”)", min(shares) if shares else None))
    return results


def luminance(colour):
    """WCAG's relative luminance of (red, green, blue), 0 to 255 each."""
    red, green, blue = (c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4 for c in (v / 255 for v in colour))
    return 0.2126 * red + 0.7152 * green + 0.0722 * blue


def contrast(one, other):
    """WCAG's contrast of two colours, 1 to 21."""
    low, high = sorted((luminance(one), luminance(other)))
    return (high + 0.05) / (low + 0.05)


def drawn_contrast(image, band):
    """The contrast of a text in `band` of `image` (RGB): of its strongest ink to what it stands on, the band's commonest
    colour. A letter's edges are lighter than its stems, so the strongest is the text's own colour; a colour of a pixel or
    two (the caret's end, a neighbour) doesn't count."""
    width, height = image.size
    left, top, right, bottom = band
    part = image.crop((round(left * width), round(top * height), round(right * width), round(bottom * height)))
    colours = part.getcolors(max(1, part.width * part.height)) or []
    if not colours:
        return 1.0
    ground = max(colours)[1]
    return max((contrast(colour, ground) for count, colour in colours if count >= 3), default=1.0)


def contrast_results(directory, mark=PROMPT_MARK):
    """WO-223: [(picture, text, contrast)] for each prompt, or "?", `textrects.txt` has in a picture of `directory`;
    no "?" of a HELP_COVERED one."""
    results = []
    for picture, texts in read_text_rects(directory, mark).items():
        if mark == HELP_MARK and any(fnmatch.fnmatch(picture, pattern) for pattern in HELP_COVERED):
            continue
        try:
            with Image.open(Path(directory) / picture) as opened:
                image = opened.convert("RGB")
        except (OSError, ValueError, SyntaxError):
            continue  # the inventory check reports it
        results += [(picture, text, drawn_contrast(image, band)) for text, band in texts]
    return results


def prompt_errors(directory):
    """WO-223: one error for each prompt as dark as something typed, or too faint to read."""
    # A sign by itself ("$") may have no pixel all its own colour at 1x, so it's only never too dark.
    return [f"{picture}: the empty field's “{text}” is {value:.1f}:1 to its field, not {PROMPT_MIN} to {PROMPT_MAX}: "
            + ("as dark as something typed" if value > PROMPT_MAX else "too faint to read, or not drawn")
            for picture, text, value in contrast_results(directory)
            if value > PROMPT_MAX or (value < PROMPT_MIN and sum(map(str.isalnum, text)) > 1)]


def help_errors(directory):
    """WO-223: one error for each "?" too faint to see."""
    return [f"{picture}: the “{text}” is {value:.1f}:1 to what it stands on, under {HELP_MIN}"
            for picture, text, value in contrast_results(directory, HELP_MARK) if value < HELP_MIN]


def is_blank(share):
    """Whether an ink_results share is a failure: under INK_SHARE, or a text that wasn't found."""
    return share is None or share < INK_SHARE


def ink_errors(directory):
    """WO-127, WO-176: one error for each blank band and each blank or missing text in `directory` (`--ink-gate`)."""
    errors = []
    for picture, what, share in ink_results(directory):
        if share is None:
            errors.append(f"{picture}: {what} isn't in the picture ({TEXT_RECTS_FILE} has no text that starts so): not "
                          "drawn, scrolled out of it, or its words changed (INK_TEXTS)")
        elif is_blank(share):
            errors.append(f"{picture}: {what} is blank (ink in {share:.2%} of its place, under {INK_SHARE:.1%}): a text "
                          "drawn in a clear brush, painted over, or not drawn")
    return errors


def panel_side_problem(path):
    """WO-176: what's wrong with the sides of the panel's picture at `path`, or None. In each row of pixels the
    PANEL_SIDE columns just inside a side, less a window's own frame (PANEL_FRAME), must be one colour (greys at most
    PANEL_SIDE_CONTRAST apart): content pushed past a side (3.21.0's macOS panel, 26 to 36 pt to the right) or a scroll
    bar isn't. The panel keeps its content further in than that."""
    image = grey(path)
    width, height = image.size
    scale = max(1, round(width / PANEL_WIDTH))
    frame, columns = PANEL_FRAME * scale, (PANEL_SIDE - PANEL_FRAME) * scale
    for side, left in (("left", frame), ("right", width - frame - columns)):
        strip = image.crop((left, 0, left + columns, height)).tobytes()
        for row in range(height):
            greys = strip[row * columns:(row + 1) * columns]
            if (apart := max(greys) - min(greys)) > PANEL_SIDE_CONTRAST:
                return (f"the panel's {side} side isn't one colour from row {row} (greys {apart} apart in its {columns} "
                        "columns): content cut off by the side, or a scroll bar")
    return None


def panel_height_errors(sizes, language, live=False):
    """The panel's height in every state (WO-182): the same as at rest, within PANEL_HEIGHT_TOLERANCE points. `sizes`: the
    decoded pictures' (width, height) by name; a missing one is left to `check`."""
    rest = f"popover-{language}.png"
    if live or rest not in sizes:
        return []
    width, height = sizes[rest]
    allowed = PANEL_HEIGHT_TOLERANCE * max(1, width / PANEL_WIDTH)
    errors = []
    for state in ("recording", "processing"):
        name = f"popover-{language}-{state}.png"
        if name in sizes and abs(sizes[name][1] - height) > allowed:
            errors.append(f"{name}: {sizes[name][1]} px tall, but {rest} is {height}: the panel moves when a dictation starts")
    return errors


def onboarding_title_errors(directory, language):
    """The onboarding's titles start at one height (WO-183): in `textrects.txt`, the topmost text of each of
    `onboarding-<lang>-2…4` whose left edge is in ONBOARDING_TITLE_LEFT (4.3: the titles are left-aligned; step 1 has
    the app's tile before it) within ONBOARDING_TITLE_TOLERANCE of the first step's. A step without one isn't compared."""
    rects = read_text_rects(directory)
    sizes = text_rect_sizes(directory)
    low, high = ONBOARDING_TITLE_LEFT
    first, errors = None, []
    # 4.3: step 1 is the welcome, the name beside the app's tile; the steps after it share one title height.
    for step in range(2, 5):
        name = f"onboarding-{language}-{step}.png"
        tops = [top for _, (left, top, _, _) in rects.get(name, []) if low <= left <= high]
        if not tops or name not in sizes:
            continue
        width, height = sizes[name]
        # From the top, in points of a window ONBOARDING_WIDTH wide (Windows' rectangles are in pixels).
        top = min(tops) * height * ONBOARDING_WIDTH / width
        first = top if first is None else first
        if abs(top - first) > ONBOARDING_TITLE_TOLERANCE:
            errors.append(f"{name}: its title starts {top:.0f} pt from the top, the first step's {first:.0f} pt")
    return errors


def text_rect_sizes(directory):
    """{picture: (width, height)} as `textrects.txt` gives each picture's size, the units its rectangles are in."""
    path = Path(directory) / TEXT_RECTS_FILE
    sizes = {}
    if not path.is_file():
        return sizes
    for line in path.read_text(encoding="utf-8-sig", errors="replace").splitlines():
        columns = line.split("\t")
        try:
            width, height = float(columns[6]), float(columns[7])
        except (ValueError, IndexError):
            continue
        if width > 0 and height > 0:
            sizes.setdefault(columns[0], (width, height))
    return sizes


def ink_bottom(path, band):
    """The row of pixels the text in `band` (fractions: left, top, right, bottom) stands on in the picture at `path`: the
    lowest with a pixel at least half as far from the band's median grey as its farthest one, so a round digit's
    antialiased overshoot isn't one. None where nothing is drawn."""
    image = grey(path)
    width, height = image.size
    left, top, right, bottom = (round(value * size) for value, size in zip(band, (width, height, width, height)))
    crop = image.crop((left, top, right, bottom))
    if crop.width < 1 or crop.height < 1:
        return None
    middle = ImageStat.Stat(crop).median[0]
    rows = [max(abs(crop.getpixel((x, y)) - middle) for x in range(crop.width)) for y in range(crop.height)]
    if max(rows) < INK_CONTRAST:
        return None
    return top + max(y for y, contrast in enumerate(rows) if contrast >= max(rows) / 2)


def number_box_errors(directory):
    """Maximum recording's number and unit on one line (WO-184): NUMBER_BOX's two texts end within NUMBER_BOX_TOLERANCE of
    each other. A run without the picture or the rectangles isn't checked."""
    picture, number, unit = NUMBER_BOX
    path = Path(directory) / picture
    bands = dict(reversed(read_text_rects(directory).get(picture, [])))
    if number not in bands or unit not in bands or not path.is_file():
        return []
    with Image.open(path) as image:
        scale = max(1, round(image.width / OPENING_WIDTH * 4) / 4)
    ends = [ink_bottom(path, bands[text]) for text in (number, unit)]
    if None in ends or abs(ends[0] - ends[1]) <= NUMBER_BOX_TOLERANCE * scale:
        return []
    return [f"{picture}: the number box's {number!r} stands on row {ends[0]} and its unit {unit!r} on row {ends[1]}"]


def tall_row_errors(directory):
    """Settings rows with an empty line under their text (WO-184), as `rows.txt` lists them; none without the file."""
    path = Path(directory) / TALL_ROWS_FILE
    if not path.is_file():
        return []
    lines = [line.split("\t") for line in path.read_text(encoding="utf-8-sig", errors="replace").splitlines() if line.strip()]
    return [f"{line[0]}: the row {line[1]!r} is {line[2]} DIPs taller than its text" for line in lines if len(line) == 3]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    parser.add_argument("--lang", required=True)
    parser.add_argument("--live", action="store_true", help="a macOS --live run: also popover-live.png")
    parser.add_argument("--platform", choices=("macos", "windows"), help="the app's platform (default: this one)")
    parser.add_argument("--used", action="store_true", help="en-light-used: also History on a long dictation")
    parser.add_argument("--baseline", type=Path,
                        help="the same scenario's folder in the previous run: a new unexpected cut fails (WO-91)")
    parser.add_argument("--ink-gate", action="store_true",
                        help="fail when a picture whose text must be seen has a blank band, or a named "
                             "text that is blank or missing (WO-127, WO-176)")
    args = parser.parse_args()
    errors = check(args.directory, args.lang, args.live, args.platform, args.used)
    if args.baseline:
        errors += new_cut_errors(args.directory, args.baseline)
    if args.ink_gate:
        errors += ink_errors(args.directory)
    if errors:
        parser.exit(1, "UI smoke test failed:\n" + "\n".join(errors) + "\n")
    print(f"Validated all {len(expected_files(args.lang, args.live, args.used))} UI images in {args.directory}")


if __name__ == "__main__":
    main()
