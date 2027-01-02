#!/usr/bin/env python3
"""Run the packaged native app in isolated rendering scenarios (each language × light/dark), with a hard timeout.

`--live` (the macOS Apple silicon run) also renders en-light, en-dark and en-light-used (light, with the sample data)
through the window server (the app's own `--live`), which shows Liquid Glass as it really looks, a query typed into the
real search field (`search-en.png`), a landing in the real window (`landed-en.png`), and Home and History resized to the
minimum and wide (round 9, WO-42), and every page at the size the window opens at (`opening-*`, the README's
pictures). Every titled window (Settings, onboarding, the Scratchpad) must be
the key window of the active app when it is captured: the app waits for that and stops, naming the window, if it doesn't
happen, and the check wants a red close button in every Settings picture. A window that isn't key fails the run (when
the bare binary's aren't, the scenario is first tried again through LaunchServices, `open`). Every other live failure (no
window server, a capture that fails, a hang) is reported under "Live (best effort)" and doesn't fail the run, since a
runner that can't capture windows mustn't turn CI red.

The Windows app also writes `trimmed.txt` in each scenario (WO-55): every text block whose text is cut off with "…",
as `<picture>\t<text>` (with a third column, `expected`, for a text meant to be cut: a dictation's preview, WO-72;
the summary lists those apart, under "Trimmed (expected: dictation previews)", after "Trimmed (unexpected)"), and `window-sizes.txt`, the sizes the settings window really had. Both are listed under
"Trimmed text (Windows)" in the summary: report only, but a Windows scenario that ends without `trimmed.txt` fails.
It writes `wordbreaks.txt` too (WO-63): every wrapped text a line broke inside a word ("Sen / d / key"), as
`<picture>\t<text>\t<word>`, listed under "Broken inside a word (Windows)".

The macOS app writes both files in its off-screen scenarios too (WO-66, `FitProbe.swift`), for the texts that carry
its probe (settings rows, the panel's modes, Home's mode tiles, their Recent rows, the Apps rows, the Models details,
History's rows, the Scratchpad's notes and the HUD's notices; WO-72 tags the dictation previews `expected` too),
measured by SwiftUI's own layout. A live macOS run writes `window-sizes.txt`: the size each resized window was asked
for, fitted to the screen (WO-72), which check_snapshots.py checks the pictures against. They are
listed under "Trimmed text (macOS)" and "Broken inside a word (macOS)": report only, and a missing file fails nothing.

`--baseline <folder>` (WO-91, both platforms' CI): the previous run's `trimmed.txt` and `wordbreaks.txt`, a folder per
scenario (trim_baseline.py fetches them from the ci-screenshots branch). An off-screen scenario then fails on an
unexpected cut (not tagged `expected`) or a word break that its baseline didn't have, unless scripts/ci/trim-allow.txt
allows it; "New cut lines" in the summary lists them. A scenario with no baseline passes, as on a first run. Without
the option, the two files stay report only.

Both apps also write `squeezed.txt` and `clipped.txt` in every off-screen scenario (WO-113): every wrapped text of 3
lines or more in a block under 160 px / pt wide, and every text clipped without an ellipsis (narrower than its text, or
out past the picture's left or right edge). They're listed under "Squeezed text" and "Clipped text"; an off-screen
scenario that draws its pictures without them fails, and with `--baseline` every line in either that trim-allow.txt
doesn't allow fails, whether the baseline has it or not (WO-127). An allowance that let nothing through in any
scenario is listed as stale under "Allowances".

The ink check (WO-127, WO-176): the texts that must be seen (check_snapshots.py's INK_BANDS and INK_TEXTS: the HUD's
answers; a custom mode's instruction, context and model and a redone record's earlier version, found where the app says
it drew them, `textrects.txt`) are listed under "Ink" with the share of their place that has ink: inked, blank or not
found. Report only; with `--ink-gate` a blank or missing one fails its scenario.

How long each picture took is printed for every scenario and kept in its `picture-times.txt` (WO-197); the summary
lists the slowest under "Time per picture". On Apple silicon an off-screen picture of more than 15 s fails its scenario.

`--flicker` (the macOS Apple silicon run, WO-36) also opens the settings window from the real menu-bar panel in a few
more runs of the app (`--flicker`: FlickerBurst.swift), with the fix and with 2.14.1's behaviour
(`OPENTYPELESS_SETTINGS_OPEN=legacy`), records the sidebar in a burst of frames and reports what flicker_report.py
measures under "Sidebar flicker burst (report only)". It never fails the run.

`--quick` (a pull request, a push to main) runs QUICK's three scenarios only, with every check they have; main's nightly run
runs them all.
"""
import argparse
import contextlib
from datetime import datetime, timedelta, timezone
import json
import os
from pathlib import Path
from platform import machine
import random
import re
import shutil
import subprocess
import sys
import tempfile
import threading
import time
import wave

from PIL import Image, ImageDraw, ImageFont

from check_snapshots import (HELP_MARK, HELP_MIN, INK_SHARE, INK_TEXTS, NOT_KEY, PROMPT_MAX, PROMPT_MIN, check, expected_files, has_bottom, has_crowded,
                             has_history_long, has_links, ink_errors, ink_results, inventory, is_blank, new_cut_errors,
                             contrast_results, one_line_results, read_allow, stale_allowances, unexpected_cuts)
import flicker_report

# German and French too: their long words and phrases are the first to show text that is cut off or doesn't fit (each
# is the longest language for about 190 keys).
LANGUAGES = {"en": "English", "zh": "Chinese", "de": "German", "fr": "French"}
THEMES = ("light", "dark")
# The language of the live scenarios: one is enough to see the glass and the active window.
LIVE_LANGUAGE = "en"
# A scenario takes about 20 s on macOS with the three sizes per page (a live one about 30 s), under a minute on Windows;
# on the Intel runner the ones with the most pages take about 85 s, so 180. en-light-used has twenty pictures more than
# any other and History on a dictation of 3,000 characters: 124 s with 3.21.0, and 180 s didn't do for 3.22.0's 102
# images on a slow Intel runner, so it has its own limit. The nine of them took 12 of the step's 15 minutes there.
# After a hang the rest are skipped, so one hung off-screen and one hung live scenario at this limit, plus the others,
# still end before the workflow step's 15 minutes: the report says which scenario hung instead of the step being killed.
TIMEOUT = 180
USED_TIMEOUT = 270
# macOS: when no picture has come for SLOW_AFTER seconds, what the app is doing is sampled (`slow-<n>.sample.txt` in the
# scenario's folder, at most SLOW_SAMPLES a scenario; report only), so a page that's slow to lay out says why.
SLOW_AFTER = 5
SLOW_SAMPLES = 4
# WO-197: how long one picture may take, laid out, drawn and written: past it an off-screen scenario fails on Apple silicon
# (they take under 3 s there). Report only on the slower Intel and Windows runners and in the live scenarios, which wait
# for the window server. `picture-times.txt` in the scenario's folder has every picture's.
PICTURE_SECONDS = 15
PICTURE_TIMES = "picture-times.txt"
# How many of the slowest pictures the summary lists per scenario.
SLOWEST_SHOWN = 3
# What the app's error says when a live window didn't become key (UISnapshots.notKeyMarker).
APP_NOT_KEY = "[not-key]"
# The flicker bursts (WO-36): (name, theme, 2.14.1's behaviour). Dark first, as the owner sees it; the legacy run beside
# it is the "before". Each opens the window twice from the panel; seeded like the dark scenarios, so Home has data.
FLICKER_RUNS = (("en-dark-flicker", "dark", False), ("en-dark-flicker-legacy", "dark", True),
                ("en-light-flicker", "light", False))
# What makes the app open the window as 2.14.1 did (SettingsOpenTrace.legacy).
FLICKER_LEGACY = ("OPENTYPELESS_SETTINGS_OPEN", "legacy")
# A burst takes about 10 s; after one hang the others are skipped.
FLICKER_TIMEOUT = 60
# The scenario's environment, which `open` has to be given (LaunchServices starts the app with its own).
SCENARIO_VARIABLES = ("OPENTYPELESS_DATA_DIR", "OPENTYPELESS_SUPPORT_DIR", "OPENTYPELESS_DEBUG", "OPENROUTER_API_KEY")

# The seeded (in use) scenarios show the app set up: both apps use OPENROUTER_API_KEY in place of a saved OpenRouter key,
# and never save it. A placeholder, never sent anywhere: nothing the snapshots draw makes a request with it.
PLACEHOLDER_KEY = "sk-or-v1-snapshot-placeholder"
# The one light scenario that is seeded like the dark ones, so the pages in use (Home's figures, trend and heatmap,
# History's two panes, the panel's recent list, the Scratchpad) are seen in light too. English, never live.
LIGHT_USED = "en-light-used"
# Its live twin (round 9, WO-42): the pages in use, History and the Scratchpad among them, through the window server in
# light, where the glass looks most different from the off-screen pictures. The other light live scenario stays the
# first run.
LIGHT_USED_LIVE = f"{LIGHT_USED}-live"

# What the seeded scenarios' Home, History and panel show: a few dictations, the newest with a recording (`write_silence`),
# so History's detail shows Re-transcribe and the recording menu as it does for a dictation made in the app. The other
# light scenarios start from an empty folder, so both the first-run pages and the pages in use are drawn.
# (hours ago, seconds, the text inserted, what was heard when clean-up changed it: None when it didn't)
SAMPLE_DICTATIONS = (
    (0.4, 12, "Let's move the launch to Friday at 3, and post the notes on GitHub.",
     "Um, let's move the launch to Thursday, no, Friday at 3, and, uh, post the notes on get hub."),
    (1.2, 14, "我想在设置页加一个 toggle，用户可以在 light mode 和 dark mode 之间切换，默认跟随 system。",
     "那个，我想在设置页加一个 toggle，嗯，用户可以在 light mode 和 dark mode 之间切换，默认就是跟随 system。"),
    (2.1, 38, "A few things for the release:\n\n- Update the changelog\n- Tag the build\n- Post the notes in the channel",
     None),
    (26.0, 95, "Weekly sync notes. The onboarding flow is done, the billing migration is on track, and the "
               "search rewrite needs one more week.", None),
    (28.5, 23, "Can you refactor the handleSubmit function, pull the validation logic out, and add tests for the empty case?",
     None),
    (33.0, 41, "Thanks for the detailed review. I've addressed the comments on the retry logic and pushed a new commit.",
     None),
)

# A long dictation that clean-up rewrote (round 13b SF-11, WO-64), only in en-light-used, so History's comparison of a
# long one is pictured (`history-long-*`): about 3,000 Chinese characters in 14 paragraphs, said clean but for the
# paragraphs in LONG_CHANGED, where fillers and a self-correction crept in and clean-up took them out (WO-85: the
# comparison shows those paragraphs and folds the rest). Long enough that CleanupDiff goes past its 2M-cell table to
# Hirschberg (WO-50), where the owner saw "Too long to compare" before. (hours ago, seconds)
LONG_DICTATION_AGE = (50.0, 540)
LONG_SENTENCES = (
    ("这周我们主要讨论了发布计划，{f}目标是在月底之前把新版本推到所有用户。",
     "这周我们主要讨论了发布计划，目标是在月底之前把新版本推到所有用户。"),
    ("设计那边已经把设置页的新布局做完了，{f}{c}",
     "设计那边已经把设置页的新布局做完了，下周一交给开发。"),
    ("后端的同步服务还差两个接口，{f}预计周三可以联调，测试同学会同时准备回归用例。",
     "后端的同步服务还差两个接口，预计周三可以联调，测试同学会同时准备回归用例。"),
    ("历史记录的搜索要再快一点，{f}一万条记录的时候每次按键不能超过三十毫秒。",
     "历史记录的搜索要再快一点，一万条记录的时候每次按键不能超过三十毫秒。"),
    ("长文本的对比之前会显示太长无法比较，{f}这次改成分段计算，几千字也能看到改了什么。",
     "长文本的对比之前会显示太长无法比较，这次改成分段计算，几千字也能看到改了什么。"),
    ("另外用户反馈列表太长会把页面撑开，{f}所以所有列表都加了上限和搜索框。",
     "另外用户反馈列表太长会把页面撑开，所以所有列表都加了上限和搜索框。"),
)
LONG_FILLERS = ("嗯，", "那个，", "就是说，", "然后呢，", "呃，", "怎么说呢，")
LONG_CORRECTIONS = ("下周二，不对，下周一交给开发。", "这周五，哦不，下周一交给开发。")
LONG_PARAGRAPHS = 14
# The paragraphs (from 0) clean-up changed: in each, a filler in every third sentence and the self-correction.
LONG_CHANGED = (1, 2, 6, 10, 13)


def long_dictation():
    """(what was heard, what clean-up made of it): LONG_SENTENCES in LONG_PARAGRAPHS paragraphs, about 3,000
    characters once cleaned up, the same on every run. Only the LONG_CHANGED paragraphs differ."""
    raw, cleaned = [], []
    for paragraph in range(LONG_PARAGRAPHS):
        heard, kept = [], []
        changed = paragraph in LONG_CHANGED
        for index, (said, written) in enumerate(LONG_SENTENCES):
            filler = LONG_FILLERS[(paragraph + index) % len(LONG_FILLERS)]
            correction = LONG_CORRECTIONS[paragraph % len(LONG_CORRECTIONS)]
            if changed and (index == 1 or (paragraph + index) % 3 == 0):
                heard.append(said.format(f=filler if (paragraph + index) % 3 == 0 else "", c=correction))
            else:
                heard.append(written)
            kept.append(written)
        raw.append(f"第{paragraph + 1}点" + ("，" if changed else "：") + "".join(heard))
        cleaned.append(f"第{paragraph + 1}点：" + "".join(kept))
    return "\n\n".join(raw), "\n\n".join(cleaned)


# Where the wait after the key was released went (`timing` in session.json, DictationRecord.Timing / DictationTiming),
# by the sample's age in hours, so History's Details list shows (round 9c / 11a judges): in full for the newest, which
# History selects, and shorter for two others. The rest have none, as older dictations don't.
SAMPLE_TIMINGS = {
    0.4: {"delivery": "pasted", "delivered": 1.4, "transcription": 0.9, "polish": 0.5, "polishFirstToken": 0.2,
          "polishModel": "deepseek/deepseek-v4.1-flash", "usedContext": True},
    1.2: {"delivery": "pasted", "delivered": 1.1, "transcription": 0.7, "polish": 0.4},
    2.1: {"delivery": "copied", "delivered": 0.8, "transcription": 0.8},
}

# The newest seeded dictation's recording (`audio.wav` beside its session.json, as both apps keep one): silence, in the
# format both apps record (16 kHz, mono, 16-bit PCM).
RECORDING_SECONDS = 2
RECORDING_RATE = 16_000

# What the Windows app writes beside the pictures (WO-55): every text cut off with "…", one `<picture>\t<text>` a line;
# and the sizes the settings window really had.
TRIMMED = "trimmed.txt"
WINDOW_SIZES = "window-sizes.txt"
# Every wrapped text a line broke inside a word (WO-63), one `<picture>\t<text>\t<word>` a line: report only.
WORD_BREAKS = "wordbreaks.txt"
# WO-113: every wrapped text squeezed into a narrow column, `<picture>\t<text>\t<lines>\t<width>`, and every text
# clipped without an ellipsis, `<picture>\t<text>\t<why>`. Both apps write both in every off-screen scenario.
SQUEEZED = "squeezed.txt"
CLIPPED = "clipped.txt"
# How many trimmed texts the summary lists per scenario; the rest are in the artifact's trimmed.txt.
TRIMMED_SHOWN = 40
# A trimmed.txt line's third column for a text meant to be cut (WO-72: a dictation's preview), listed apart, and how
# many of those the summary shows per scenario.
EXPECTED = "expected"
EXPECTED_SHOWN = 3

# The contact sheets: every image of a scenario at half size, its name under it, a few to a row, on neutral grey.
SHEET_COLUMNS = 4
SHEET_SCALE = 0.5
SHEET_BACKGROUND = (128, 128, 128)
SHEET_GAP = 16
SHEET_LABEL = 12


def write_silence(path, seconds=RECORDING_SECONDS, rate=RECORDING_RATE):
    """A WAV of `seconds` of silence, mono 16-bit PCM at `rate`, as the apps write their recordings."""
    with wave.open(str(path), "wb") as audio:
        audio.setnchannels(1)
        audio.setsampwidth(2)
        audio.setframerate(rate)
        audio.writeframes(b"\0\0" * (seconds * rate))


def seed_sample_data(data, now=None, long=False):
    """Writes half a year of usage and a few dictations into a scenario's data folder, in the format both apps read
    (`usage.json`, and `Sessions/<id>/session.json`: see UsageLedger and DictationRecord), three of them with their
    timing (SAMPLE_TIMINGS), so History shows its Details. The newest dictation also has
    its recording, `audio.wav`: a record has one when that file is there (`hasAudio`, `HasAudio`), nothing in
    session.json says so. `long`: also the long dictation clean-up rewrote (`long_dictation`), older than the rest."""
    now = now or datetime.now().astimezone()
    data.mkdir(parents=True, exist_ok=True)
    dice = random.Random(7)  # the same picture on every run
    days = {}
    for age in range(182):
        day = now - timedelta(days=age)
        # Quieter weekends, and the odd day off; never today, so Home's "today" (the trend's last bar, the figures'
        # "today") has something in it whatever day CI runs on.
        if dice.random() < (0.55 if day.weekday() >= 5 else 0.12) and age > 0:
            continue
        dictations = dice.randint(2, 28)
        words = sum(dice.randint(8, 160) for _ in range(dictations))
        days[day.strftime("%Y-%m-%d")] = {
            "words": words, "dictations": dictations, "seconds": round(words / dice.uniform(2.2, 2.7), 1),
            "sttCost": round(words * 0.000012, 6), "polishCost": round(words * 0.000007, 6), "unpriced": 0,
        }
    (data / "usage.json").write_text(json.dumps({"version": 1, "days": days}, indent=2), encoding="utf-8")
    newest = min(hours for hours, *_ in SAMPLE_DICTATIONS)
    dictations = list(SAMPLE_DICTATIONS)
    if long:
        heard, cleaned = long_dictation()
        dictations.append((*LONG_DICTATION_AGE, cleaned, heard))
    for hours, seconds, text, raw in dictations:
        date = (now - timedelta(hours=hours)).astimezone(timezone.utc)
        record = date.strftime("%Y%m%d-%H%M%S") + "-demo"
        folder = data / "Sessions" / record
        folder.mkdir(parents=True, exist_ok=True)
        session = {
            "id": record, "date": date.strftime("%Y-%m-%dT%H:%M:%SZ"), "duration": seconds, "status": "done",
            "rawText": raw or text, "polishedText": text, "chunkTexts": {}, "cost": round(seconds * 0.00005, 6),
            "counted": True,
        }
        if hours in SAMPLE_TIMINGS:
            session["timing"] = SAMPLE_TIMINGS[hours]
        (folder / "session.json").write_text(json.dumps(session, ensure_ascii=False, indent=2), encoding="utf-8")
        if hours == newest:
            write_silence(folder / "audio.wav")


# What a pull request draws (`--quick`): the first run and the app in use, light and dark, the shortest language and the
# longest, and English's and German's extra pictures. French, the other themes and en-light-used wait for main.
QUICK = ("en-light", "zh-dark", "de-light")


def scenarios(live=False, quick=False):
    """(name, language, theme, seeded, live) for each run: every language × theme (the dark ones seeded with sample
    data, the light ones the first run), then en-light-used (light, seeded), then the live ones when asked for: light
    (the first run), dark (seeded) and en-light-used-live (light, seeded). `quick`: QUICK's only."""
    runs = [(f"{language}-{theme}", language, theme, theme == "dark", False) for language in LANGUAGES for theme in THEMES]
    runs.append((LIGHT_USED, "en", "light", True, False))
    if quick:
        return [run for run in runs if run[0] in QUICK]
    if live:
        runs += [(f"{LIVE_LANGUAGE}-{theme}-live", LIVE_LANGUAGE, theme, theme == "dark", True) for theme in THEMES]
        runs.append((LIGHT_USED_LIVE, LIVE_LANGUAGE, "light", True, True))
    return runs


def scenario_env(data, seeded):
    """The app's environment: its own data folder, and the placeholder key only in the seeded (set-up) scenarios. A key
    in the caller's environment never reaches the others, which show the first run."""
    env = dict(os.environ, OPENTYPELESS_DATA_DIR=str(data), OPENTYPELESS_SUPPORT_DIR=str(data), OPENTYPELESS_DEBUG="1")
    env.pop("OPENROUTER_API_KEY", None)
    if seeded:
        env["OPENROUTER_API_KEY"] = PLACEHOLDER_KEY
    return env


def app_bundle(executable):
    """The .app an executable is in (`X.app/Contents/MacOS/X`), or None for a bare binary."""
    macos = executable.parent
    contents = macos.parent
    if macos.name == "MacOS" and contents.name == "Contents" and contents.parent.suffix == ".app":
        return contents.parent
    return None


def launch_services_command(bundle, arguments, env, directory):
    """Starts the .app through LaunchServices, as the Finder or the Dock would, and waits for it to quit (`open -W`, a
    new instance with `-n`). `open` passes on none of its own environment, so the scenario's variables go with `--env`;
    the app's output goes to two files in the scenario's folder."""
    command = ["open", "-W", "-n",
               "--stdout", str(directory / "launch.stdout.log"), "--stderr", str(directory / "launch.stderr.log")]
    for name in SCENARIO_VARIABLES:
        if name in env:
            command += ["--env", f"{name}={env[name]}"]
    return command + [str(bundle), "--args", *arguments]


def sample_slow_pictures(directory, done):
    """Until `done` is set, looks at the pictures in `directory`: each time none has come for SLOW_AFTER seconds, macOS'
    `sample` writes down where the app's threads are. The app is the process with `directory` among its arguments."""
    count, since, samples = 0, time.monotonic(), 0
    while samples < SLOW_SAMPLES and not done.wait(1):
        written = sum(1 for _ in directory.glob("*.png"))
        if written != count:
            count, since = written, time.monotonic()
        elif time.monotonic() - since >= SLOW_AFTER:
            samples += 1
            try:
                found = subprocess.run(["pgrep", "-f", f"snapshot-ui {directory}"], capture_output=True, text=True,
                                       timeout=10, check=False).stdout.split()
                if found:
                    # As root on a runner (sudo asks nothing there): macOS keeps a hardened app from its own user's tools.
                    root = ["sudo", "-n"] if os.environ.get("GITHUB_ACTIONS") else []
                    subprocess.run([*root, "sample", found[0], "1", "-mayDie", "-file",
                                    str(directory / f"slow-{samples}-after-{written}.sample.txt")],
                                   stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, timeout=30, check=False)
            except (OSError, subprocess.TimeoutExpired):
                return
            since = time.monotonic()


def run_app(command, env, directory, log_name, stop=None, timeout=TIMEOUT):
    """Runs one attempt at a scenario, its output in `log_name`. Returns (errors, hung). `stop` ends an app that a
    timed-out command leaves running (one started through `open`)."""
    with (directory / log_name).open("w", encoding="utf-8") as log:
        done = threading.Event()
        if sys.platform == "darwin":
            threading.Thread(target=sample_slow_pictures, args=(directory, done), daemon=True).start()
        try:
            result = subprocess.run(command, env=env, stdout=log, stderr=subprocess.STDOUT, timeout=timeout, check=False)
            return ([f"app exited with {result.returncode}"] if result.returncode else []), False
        except subprocess.TimeoutExpired:
            if stop:
                stop()
            # The images written so far show which page it was on.
            written = sorted(directory.glob("*.png"), key=lambda path: path.stat().st_mtime)
            return [f"app exceeded {timeout} seconds after {len(written)} images "
                    f"(last written: {written[-1].name if written else 'none'})"], True
        finally:
            done.set()


def picture_times(directory, started):
    """[(picture, seconds)] of a scenario, in the order they were written: the time from the picture before it, by the
    files' own times, which is all that was done for it. The first one's is from `started` (time.time()), so the app's
    launch is in it."""
    written = sorted((path.stat().st_mtime, path.name) for path in directory.glob("*.png"))
    times = []
    for at, name in written:
        times.append((name, max(0.0, at - started)))
        started = at
    return times


def times_gated():
    """Whether a slow picture fails the run: on Apple silicon alone (WO-197)."""
    return sys.platform == "darwin" and machine() == "arm64"


def slow_picture_errors(times, limit=PICTURE_SECONDS):
    """An error for each picture that took more than `limit` seconds, but the first, whose time is mostly the launch."""
    return [f"{name} took {seconds:.1f} s (at most {limit})" for name, seconds in times[1:] if seconds > limit]


def times_report(results, gate):
    """The summary's section on how long the pictures took, from [(scenario, times)]."""
    rule = (f"one of more than {PICTURE_SECONDS} s fails an off-screen scenario" if gate else "report only here")
    lines = ["#### Time per picture", "",
             f"From the picture before it, the slowest {SLOWEST_SHOWN} of each scenario; {rule}. The first one's has the "
             f"app's launch in it and never fails. All of them are in each scenario's `{PICTURE_TIMES}`.", ""]
    for scenario, times in results:
        slowest = sorted(times[1:], key=lambda item: -item[1])[:SLOWEST_SHOWN]
        listed = ", ".join(f"`{name}` {seconds:.1f} s" for name, seconds in slowest) or "none"
        lines.append(f"- **{scenario}**: {len(times)} in {sum(seconds for _, seconds in times):.0f} s; {listed}")
    return "\n".join(lines) + "\n"


def print_crash_tail(scenario, *logs, lines=40):
    """Prints the last `lines` lines of each log (a path, or a list of paths read as one) that exists."""
    for log in logs:
        paths = log if isinstance(log, list) else [log]
        text = "".join(path.read_text(encoding="utf-8", errors="replace") for path in paths if path.is_file())
        if text:
            name = paths[-1].name if paths else "log"
            print(f"{scenario}: the last lines of {name}:", flush=True)
            for line in text.splitlines()[-lines:]:
                print(f"    {line}", flush=True)


# What the debugger does with the app's scenario run again (`run_under_debugger`). Windows' own exceptions (C++, .NET, WinRT)
# pass; every way out of the process says from where, and what nothing handled is analysed.
DEBUGGER_COMMANDS = """\
.symopt+ 0x40
sxn eh
sxn clr
sxn e0434352
sxn 40080201
sxn 40080202
bu ntdll!RtlExitUserProcess ".echo == RtlExitUserProcess; r; kn 50; gc"
bu ntdll!NtTerminateProcess ".echo == NtTerminateProcess; r; kn 50; gc"
g
.echo == stopped
.lastevent
.exr -1
r
kn 100
.echo == the memory it touched
!heap -p -a @$exr_param1
.echo == managed frames
.load {sos}
!clrstack
!analyze -v
q
"""


# The scenario `--page-heap` runs: it makes every kind of window, the capsule's and the panel's included.
PAGE_HEAP = "en-light"


def debugger():
    """The Windows SDK's console debugger for this architecture, or None."""
    folder = Path(os.environ.get("ProgramFiles(x86)", "C:/Program Files (x86)")) / "Windows Kits/10/Debuggers"
    path = folder / ("arm64" if machine().lower() == "arm64" else "x64") / "cdb.exe"
    return path if path.is_file() else None


def managed_debugging(folder):
    """The debugger extension that names .NET's frames, installed with `dotnet-sos` through `folder`: its path, there or not."""
    with contextlib.suppress(OSError, subprocess.TimeoutExpired):
        for command in (["dotnet", "tool", "install", "--tool-path", str(folder), "dotnet-sos"],
                        [str(folder / "dotnet-sos"), "install"]):
            subprocess.run(command, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, timeout=90, check=False)
    return Path.home() / ".dotnet/sos/sos.dll"


def run_under_debugger(scenario, command, env, output, cdb, timeout=540):
    """Runs a scenario whose app ended on its own once more under `cdb`, for the stack it ended from: a native crash as it
    exits leaves no dump on a runner, and no line in any log. For the log alone (`debugger-<scenario>.txt` in `output`, its
    end printed); its pictures and its data are thrown away. Returns the exception it stopped at ("c0000005"), or None.

    Full page heap is on for this run alone: each block of memory has pages of its own, and none once it's freed, so what
    writes to memory that isn't its own stops there and then, not wherever the damage is met later."""
    log = output / f"debugger-{scenario}.txt"
    with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as folder:
        folder = Path(folder)
        pictures, data, script = folder / "pictures", folder / "data", folder / "commands.txt"
        pictures.mkdir()
        if Path(env["OPENTYPELESS_DATA_DIR"]).is_dir():
            shutil.copytree(env["OPENTYPELESS_DATA_DIR"], data)
        script.write_text(DEBUGGER_COMMANDS.format(sos=managed_debugging(folder / "tools")), encoding="ascii", errors="replace")
        symbols = f"srv*{Path(tempfile.gettempdir()) / 'symbols'}*https://msdl.microsoft.com/download/symbols"
        app, flag, _, *rest = command

        def page_heap(*flags):
            subprocess.run([str(Path(cdb).with_name("gflags.exe")), "/p", *flags], stdout=subprocess.DEVNULL,
                           stderr=subprocess.DEVNULL, timeout=30, check=False)

        with log.open("wb") as file:
            try:
                page_heap("/enable", Path(app).name, "/full")
                subprocess.run([str(cdb), "-G", "-y", symbols, "-c", f"$$><{script}", app, flag, str(pictures), *rest],
                               env=dict(env, OPENTYPELESS_DATA_DIR=str(data), OPENTYPELESS_SUPPORT_DIR=str(data)),
                               stdin=subprocess.DEVNULL, stdout=file, stderr=subprocess.STDOUT, timeout=timeout, check=False)
            except (OSError, subprocess.TimeoutExpired) as error:
                file.write(f"\nthe debugger didn't finish: {error}\n".encode())
            finally:
                with contextlib.suppress(OSError, subprocess.TimeoutExpired):
                    page_heap("/disable", Path(app).name)
        written = [path.name for path in sorted(pictures.glob("*.png"), key=lambda path: path.stat().st_mtime)]
    text = log.read_text(encoding="utf-8", errors="replace")
    lines = [line for line in text.splitlines() if line.strip() and not line.startswith("ModLoad:")]
    stopped = re.search(r"^== stopped$.*?ExceptionCode: ([0-9a-f]{8})", text, re.MULTILINE | re.DOTALL)
    print(f"{scenario}: run again under the debugger ({log.name}), {len(written)} pictures drawn, the last ones "
          f"{', '.join(written[-3:]) or 'none'}:", flush=True)
    for line in lines[-320:]:
        print(f"    {line[:240]}", flush=True)
    return stopped.group(1) if stopped else None


def app_not_key(directory, *logs):
    """The lines of the app's output (in the given logs) that say a live window didn't become key."""
    lines = []
    for name in logs:
        path = directory / name
        if path.is_file():
            text = path.read_text(encoding="utf-8", errors="replace")
            lines += [line[line.index(APP_NOT_KEY):].strip() for line in text.splitlines() if APP_NOT_KEY in line]
    return lines


def split_not_key(check_errors):
    """(the check's errors that say a Settings window wasn't key, the others)."""
    key = [error for error in check_errors if f": {NOT_KEY}: " in error]
    return key, [error for error in check_errors if error not in key]


def _label_font():
    try:
        return ImageFont.load_default(size=SHEET_LABEL)
    except TypeError:  # Pillow before 10.1, or without FreeType: the bitmap font
        return ImageFont.load_default()


def write_contact_sheet(directory, language, live, path, used=False):
    """Tiles the scenario's images at half size on grey, in inventory order (anything unexpected after), each with its
    file name under it, at most four to a row. Only for reviewing; returns the path, or None when there's no image.
    `used`: the scenario is en-light-used (its `history-long-*` pictures)."""
    order = inventory(language, live, used)
    present = {p.name: p for p in directory.glob("*.png")}
    names = [name for name in order if name in present] + sorted(set(present) - set(order))
    tiles = []
    for name in names:
        try:
            with Image.open(present[name]) as image:
                image.load()
                tile = image.convert("RGBA")
        except (OSError, ValueError, SyntaxError):
            continue  # the check reports it; the sheet shows the rest
        size = (max(1, round(tile.width * SHEET_SCALE)), max(1, round(tile.height * SHEET_SCALE)))
        tiles.append((name, tile.resize(size, Image.LANCZOS)))
    if not tiles:
        return None
    font = _label_font()
    label_height = SHEET_LABEL + 6
    column = max(max(tile.width for _, tile in tiles), 120)
    rows = [tiles[i:i + SHEET_COLUMNS] for i in range(0, len(tiles), SHEET_COLUMNS)]
    heights = [max(tile.height for _, tile in row) + label_height for row in rows]
    width = SHEET_GAP + min(len(tiles), SHEET_COLUMNS) * (column + SHEET_GAP)
    height = SHEET_GAP + sum(h + SHEET_GAP for h in heights)
    sheet = Image.new("RGB", (width, height), SHEET_BACKGROUND)
    draw = ImageDraw.Draw(sheet)
    top = SHEET_GAP
    for row, row_height in zip(rows, heights):
        for index, (name, tile) in enumerate(row):
            left = SHEET_GAP + index * (column + SHEET_GAP)
            sheet.paste(tile, (left, top), tile)
            draw.text((left, top + tile.height + 3), name, fill=(255, 255, 255), font=font)
        top += row_height + SHEET_GAP
    sheet.save(path)
    return path


def is_windows(executable):
    """Whether `executable` is the Windows app (OpenTypeless.exe), which writes `trimmed.txt`."""
    return executable.suffix.lower() == ".exe"


def read_trimmed(directory):
    """The texts the app found cut off in a scenario (`trimmed.txt`): (picture, text, expected) triples, in its order.
    `expected` (WO-72): the line's third column says `expected`, a text meant to be cut (a dictation's preview). None
    when the file isn't there."""
    path = directory / TRIMMED
    if not path.is_file():
        return None
    entries = []
    for line in path.read_text(encoding="utf-8-sig", errors="replace").splitlines():
        if not line.strip():
            continue
        picture, _, rest = line.partition("\t")
        text, _, kind = rest.partition("\t")
        entries.append((picture.strip(), text.strip(), kind.strip() == EXPECTED))
    return entries


def read_word_breaks(directory):
    """The wrapped texts the Windows app found broken inside a word in a scenario (`wordbreaks.txt`, WO-63):
    (picture, text, word) triples, in its order. None when the file isn't there (an app from before WO-63)."""
    path = directory / WORD_BREAKS
    if not path.is_file():
        return None
    entries = []
    for line in path.read_text(encoding="utf-8-sig", errors="replace").splitlines():
        if not line.strip():
            continue
        picture, _, rest = line.partition("\t")
        text, _, word = rest.partition("\t")
        entries.append((picture.strip(), text.strip(), word.strip()))
    return entries


def word_breaks_report(results, platform="Windows"):
    """The summary's section on titles and lines broken inside a word (WO-63; macOS WO-66), from
    [(scenario, entries or None)]."""
    if platform == "macOS":
        what = ("Every probed `Text` (`FitProbe.swift`) whose widest word is wider than its frame, so a line broke "
                "inside the word, measured by SwiftUI in the text's style")
    else:
        what = ("Every wrapped `TextBlock` with a word wider than the block itself, so a line broke inside the word "
                "(\"Sen / d / key\"), measured in the block's font")
    lines = [f"#### Broken inside a word ({platform}, report only)", "",
             f"{what}, from the app's `{WORD_BREAKS}` (at most {TRIMMED_SHOWN} are shown here per scenario).", ""]
    for scenario, entries in results:
        if entries is None:
            lines.append(f"- **{scenario}**: no `{WORD_BREAKS}`")
            continue
        lines.append(f"- **{scenario}**: {len(entries)} broken")
        for picture, text, word in entries[:TRIMMED_SHOWN]:
            lines.append(f"  - `{picture}`: {text} (“{word}”)")
        if len(entries) > TRIMMED_SHOWN:
            lines.append(f"  - … and {len(entries) - TRIMMED_SHOWN} more in `{scenario}/{WORD_BREAKS}`")
    return "\n".join(lines) + "\n"


def read_audit(directory, name):
    """A scenario's `squeezed.txt` or `clipped.txt` (WO-113): (picture, text, detail) triples, the detail being the rest
    of the line (the lines and width, or why it's clipped). None when the file isn't there."""
    path = directory / name
    if not path.is_file():
        return None
    entries = []
    for line in path.read_text(encoding="utf-8-sig", errors="replace").splitlines():
        if not line.strip():
            continue
        picture, _, rest = line.partition("\t")
        text, _, detail = rest.partition("\t")
        entries.append((picture.strip(), text.strip(), detail.strip().replace("\t", " · ")))
    return entries


def audit_report(results, name, platform="Windows"):
    """The summary's section on squeezed or clipped texts (WO-113), from [(scenario, entries or None)]."""
    if name == SQUEEZED:
        title = "Squeezed text"
        what = ("Every wrapped text of 3 lines or more in a block under 160 px / pt wide: a line squeezed into a narrow "
                "column beside its controls, one word a line")
    else:
        title = "Clipped text"
        what = ("Every text clipped without an ellipsis: one that doesn't wrap and is narrower than its text, or one whose "
                "frame runs out past the picture's left or right edge (button labels, sidebar rows and stat units "
                "included)")
    lines = [f"#### {title} ({platform})", "",
             f"{what}, from the app's `{name}`. A new one fails the run (with `--baseline`) unless "
             f"`scripts/ci/trim-allow.txt` allows it (at most {TRIMMED_SHOWN} are shown here per scenario).", ""]
    for scenario, entries in results:
        if entries is None:
            lines.append(f"- **{scenario}**: no `{name}`")
            continue
        lines.append(f"- **{scenario}**: {len(entries)}")
        for picture, text, detail in entries[:TRIMMED_SHOWN]:
            lines.append(f"  - `{picture}`: {text} ({detail})")
        if len(entries) > TRIMMED_SHOWN:
            lines.append(f"  - … and {len(entries) - TRIMMED_SHOWN} more in `{scenario}/{name}`")
    return "\n".join(lines) + "\n"


def wide_size(directory):
    """The first `wide-*` line of a Windows scenario's `window-sizes.txt` (what the wide window really was), or None."""
    path = directory / WINDOW_SIZES
    if not path.is_file():
        return None
    return next((line.strip() for line in path.read_text(encoding="utf-8-sig", errors="replace").splitlines()
                 if line.startswith("wide-")), None)


def trimmed_report(results, platform="Windows"):
    """The summary's section on cut-off text (WO-55; macOS WO-66), from
    [(scenario, entries or None, wide window line or None)]. Per scenario, the trims nobody meant first, then the
    expected ones (WO-72: dictation previews, which must be cut), counted with a few shown, so dozens of previews don't
    hide a real trim."""
    if platform == "macOS":
        what = ("Every probed `Text` (`FitProbe.swift`: settings rows, the panel's modes, Home's mode tiles, their Recent "
                "rows, the Apps rows, the Models details, History's rows, the Scratchpad's notes, the HUD's notices) "
                "that needs more height than its frame at its width, so it is cut off, in each off-screen picture")
        sizes = ""
    else:
        what = "Every `TextBlock` whose text is cut off with \"…\" (`IsTextTrimmed`) in each picture"
        sizes = f" The wide window's real size is from `{WINDOW_SIZES}`."
    lines = [f"#### Trimmed text ({platform}, report only)", "",
             f"{what}, from the app's `{TRIMMED}` (the whole list is in each scenario's folder of the snapshots "
             f"artifact; at most {TRIMMED_SHOWN} unexpected and {EXPECTED_SHOWN} expected ones are shown here per "
             f"scenario). Expected: the texts tagged `{EXPECTED}`, dictation previews, which are meant to be cut."
             f"{sizes}", ""]
    for scenario, entries, wide in results:
        size = f" — {wide}" if wide else ""
        if entries is None:
            lines.append(f"- **{scenario}**: no `{TRIMMED}`{size}")
            continue
        unexpected = [(picture, text) for picture, text, expected in entries if not expected]
        previews = [(picture, text) for picture, text, expected in entries if expected]
        lines.append(f"- **{scenario}**: {len(unexpected)} trimmed, {len(previews)} expected{size}")
        lines.append(f"  - Trimmed (unexpected): {len(unexpected)}")
        for picture, text in unexpected[:TRIMMED_SHOWN]:
            lines.append(f"    - `{picture}`: {text}")
        if len(unexpected) > TRIMMED_SHOWN:
            lines.append(f"    - … and {len(unexpected) - TRIMMED_SHOWN} more in `{scenario}/{TRIMMED}`")
        lines.append(f"  - Trimmed (expected: dictation previews): {len(previews)}")
        for picture, text in previews[:EXPECTED_SHOWN]:
            lines.append(f"    - `{picture}`: {text}")
        if len(previews) > EXPECTED_SHOWN:
            lines.append(f"    - … and {len(previews) - EXPECTED_SHOWN} more in `{scenario}/{TRIMMED}`")
    return "\n".join(lines) + "\n"


def report(errors, live_errors, live, not_key=(), quick=False):
    # Each scenario's pictures from its own language: English and German also scroll the long pages to their end
    # (WO-19 note 4), so the scenarios don't all write as many.
    normal = [(name, language) for name, language, *_, is_live in scenarios(quick=quick)]
    counts = [len(expected_files(language, used=name == LIGHT_USED)) for name, language in normal]
    each = f"{min(counts)}" if min(counts) == max(counts) else f"{min(counts)}–{max(counts)}"
    text = "### Native UI rendering smoke test\n\n"
    drawn = (f"Quick, as for a pull request: {', '.join(name for name, _ in normal)} (main draws the rest at night)" if quick else
             f"{' + '.join(LANGUAGES.values())} × light + dark, and {LIGHT_USED} (English, light, with the sample "
             "data the dark ones have)")
    text += (f"{drawn}; {len(normal)} scenarios, {each} images each: every Settings "
             "page at the one-column size, at the size the app opens at (1180 × 760, `default-*`), at the minimum "
             "(`narrow-*`) and wide (`wide-*`, on Windows at least 1400 px at 1x), each captured after resizing one "
             "window, with every fold closed as a user first sees it (as `layout.txt` measures the columns), and the "
             "sidebar checked to fit over its foot (`sidebar.txt`); the pages are Home, History, Modes, Words, You, "
             "Apps, General, Recording & text and AI providers; AI providers with clean-up on a provider "
             "that has no key, the pipeline's warning beside a step that is set up (`warning-*`); in English and German "
             "the long pages scrolled to their end too, their folds open (`bottom-*`), each checked to differ from its "
             "first screen; finding a setting, the search with its results (`search-*`) and Recording & text landed on "
             "Microphone › Input device in the middle of the page (`landed-*`, checked to differ from its first screen "
             "and its end); in German and French General's links at the minimum size, the fold open and its header "
             "at the top (`links-*`), checked the same way against the page's `narrow-*` picture; in English Words, Apps "
             "and AI providers wide with far more in their lists than anyone starts with (`crowded-*`), "
             f"so every list is seen bounded; in {LIGHT_USED} History wide on a dictation of about 3,000 characters that "
             "clean-up rewrote, its first screen, its comparison at the end and the comparison after Next "
             "(`history-long-*`), and in German at the minimum, its summary at the top (`narrow-de-history-long`), then a "
             "three-turn Ask conversation and the Questions chip on (`history-conversation`, `history-filter-questions`). "
             "This does not test clicks or compare visual baselines. A contact sheet per scenario "
             "(`contact-<scenario>.png`) is at the root of the snapshots artifact.\n\n")
    text += ("\n".join(f"- {error}" for error in errors) if errors
             else f"All {sum(counts)} images decoded and contained visible content.\n")
    if live:
        live_runs = [name for name, *_, is_live in scenarios(True) if is_live]
        per_live = len(expected_files(LIVE_LANGUAGE, live=True))
        text += "\n\n#### Live (best effort)\n\n"
        text += (f"{', '.join(live_runs)}: captured by the window server, {per_live} images each: real Liquid Glass, and "
                 "every titled window (Settings, onboarding, the Scratchpad) as the key window of the active app. The app "
                 "waits for that before each capture, and every Settings picture must have a red close button. The HUD "
                 "is borderless and never key; `hud-glass.png` is its real Liquid Glass over a fixed busy backdrop, and "
                 "`hud-answer-live.png` the Ask card in its own real panel, never key (WO-90); "
                 "`popover-live.png` is the real panel under a status item; `search-"
                 f"{LIVE_LANGUAGE}.png` is a query typed into the real window's search field while it has the focus, "
                 f"`landed-{LIVE_LANGUAGE}.png` that window landed on Microphone › Input device (checked to differ "
                 "from Recording & text's first screen), and Home and History are also taken from the real window resized to "
                 "its minimum and wide (`narrow-*`, `wide-*`), and every page at the size the window opens at, 1180 × "
                 f"760 (`opening-*`, the README's pictures); {LIGHT_USED_LIVE} has the sample data, so History "
                 "and Home are seen in use in light. The app leaves any of these out, reported missing here, rather "
                 "than capture it in the background. A window that isn't key fails the run; anything else here is reported, not "
                 "required.\n\n")
        if not_key:
            text += "**Not key (fails the run):**\n\n" + "\n".join(f"- {error}" for error in not_key) + "\n\n"
        if live_errors:
            text += "\n".join(f"- {error}" for error in live_errors)
        elif not not_key:
            text += (f"All {per_live * len(live_runs)} images decoded and contained visible content, every titled "
                     "window key.\n")
    return text


def gate_report(baseline, new_cuts):
    """The summary's section on the cut-line gate (WO-91): what it compared with, and the new cuts that failed the run."""
    source = baseline / "SOURCE.txt"
    where = source.read_text(encoding="utf-8").strip() if source.is_file() else f"the folders in {baseline}"
    lines = ["#### New cut lines (WO-91)", "",
             "Each off-screen scenario's unexpected `trimmed.txt` lines and its `wordbreaks.txt` lines, against the "
             f"previous run's: {where}; a new one fails the run unless `scripts/ci/trim-allow.txt` allows it. Every "
             "`squeezed.txt` and `clipped.txt` line fails unless `trim-allow.txt` allows it, whether the baseline has it "
             "or not (WO-127).", ""]
    if not new_cuts:
        lines.append("- none")
    lines += [f"- {cut}" for cut in new_cuts]
    return "\n".join(lines) + "\n"


def allowance_report(stale, platform):
    """The summary's section on trim-allow.txt (WO-127): the allowances that let no line through in this run."""
    lines = [f"#### Allowances ({platform})", "",
             "The lines of `scripts/ci/trim-allow.txt` that matched no unexpected `trimmed.txt`, `wordbreaks.txt`, "
             "`squeezed.txt` or `clipped.txt` line in any off-screen scenario of this run. The file is shared by both "
             "apps: delete a stale line once the other app's summary lists it as stale too.", ""]
    if not stale:
        lines.append("- none stale")
    for picture, text, reason in stale:
        lines.append(f"- stale: `{picture}` `{text}` ({reason})")
    return "\n".join(lines) + "\n"


def prompt_report(results, platform):
    """The summary's section on the empty fields' prompts (WO-223), from [(scenario, [(picture, prompt, contrast)], the same
    of each "?")]: the contrasts drawn, so a report can name the measured value."""
    lines = [f"#### Prompts ({platform})", "",
             f"What an empty field says, its contrast to the field as drawn: {PROMPT_MIN} to {PROMPT_MAX}, or the run fails. The faintest “?” with it: at least {HELP_MIN}.", ""]
    for scenario, entries, helps in results:
        values = {}
        for _, text, value in entries:
            values.setdefault(text, []).append(value)
        lines.append(f"- **{scenario}**: " + (", ".join(
            f"“{text}” {min(found):.1f}" + (f" to {max(found):.1f}" if round(min(found), 1) != round(max(found), 1) else "")
            for text, found in values.items()) or "none")
            + (f"; {len(helps)} “?”, the faintest {min(value for _, _, value in helps):.1f}" if helps else ""))
    return "\n".join(lines) + "\n"


def one_line_report(results, platform):
    """The summary's section on the texts that stand on one line (WO-223), from [(scenario, one_line_results)]: the heights
    drawn, so a report can name the measured value."""
    lines = [f"#### On one line ({platform})", "", "The texts with room for one line, how tall they're drawn and the most "
             "one line is; over it the run fails.", ""]
    for scenario, entries in results:
        found = {}
        for _, text, height, limit in entries:
            found.setdefault((text, limit), set()).add("not found" if height is None else f"{height:.0f}")
        lines.append(f"- **{scenario}**: " + (", ".join(f"“{text}” {' and '.join(sorted(heights))} of {limit}"
                                                        for (text, limit), heights in found.items()) or "none"))
    return "\n".join(lines) + "\n"


def ink_report(results, platform, gate):
    """The summary's section on the ink check (WO-127, WO-176), from [(scenario, [(picture, what, share or None)])]."""
    lines = [f"#### Ink ({platform})", "",
             "The texts that must be seen, and the share of their place with ink (pixels 60 or more from its median "
             f"grey; blank under {INK_SHARE:.1%}). "
             + ("A blank or missing text fails the run (`--ink-gate`)." if gate
                else "Report only here (`--ink-gate` is off)."), ""]
    for scenario, entries in results:
        if not entries:
            lines.append(f"- **{scenario}**: none of the pictures")
            continue
        found = ", ".join(f"`{picture}`" + (f" {what}" if picture in INK_TEXTS else "")
                          + (" not found" if share is None else f" {'blank' if is_blank(share) else 'inked'} ({share:.2%})")
                          for picture, what, share in entries)
        lines.append(f"- **{scenario}**: {found}")
    return "\n".join(lines) + "\n"


def run_flicker(executable, output):
    """The flicker bursts (FLICKER_RUNS): each run of the app writes `<run>/flicker/`, measured by flicker_report.py
    (its strip is `flicker-<run>.png` beside the contact sheets). Returns the summary's section. Report only: a run that
    fails or hangs is a line in it."""
    lines = ["#### Sidebar flicker burst (report only)", "",
             "The settings window opened from the real menu-bar panel (twice: made, then reopened), the sidebar captured "
             "about every 16 ms from 0.25 s before the click to 1.5 s after it; times are from the click. A swing is a "
             f"frame whose mean per-pixel luminance difference from the one before is at least "
             f"{flicker_report.SWING_DIFFERENCE:g} (or whose mean moved {flicker_report.SWING_MEAN:g}); a reversal is a "
             "swing back within a few frames. `-legacy` is 2.14.1's behaviour, for comparison. Frames, `frames.csv`, "
             "`states.csv`, `analysis.csv` and `burst.log` are in `<run>/flicker/`.", ""]
    hung = False
    for scenario, theme, legacy in FLICKER_RUNS:
        if hung:
            lines += [f"**{scenario}**", "- not run after the hang above", ""]
            continue
        print(f"{scenario}: recording…", flush=True)
        directory = output / scenario
        directory.mkdir(parents=True, exist_ok=True)
        data = output / f"{scenario}-data"
        seed_sample_data(data)
        env = scenario_env(data, True)
        if legacy:
            env[FLICKER_LEGACY[0]] = FLICKER_LEGACY[1]
        arguments = ["--snapshot-ui", str(directory), "--lang", LIVE_LANGUAGE, "--" + theme, "--demo", "--flicker"]
        errors, hung = run_app([str(executable), *arguments], env, directory, "process.log", timeout=FLICKER_TIMEOUT)
        folder = directory / "flicker"
        # The app's log is a file a day in logs/ (app-YYYY-MM-DD.log); a run that crosses midnight has two.
        logs = sorted((data / "logs").glob("app-*.log"))
        if logs and folder.is_dir():
            # The app's own lines (settings-open, settings-front, sidebar-highlight reset) beside the frames.
            (folder / "app.log").write_bytes(b"".join(log.read_bytes() for log in logs))
        section = flicker_report.report(scenario, folder, output / f"flicker-{scenario}.png")
        lines += section[:1] + [f"- {error}" for error in errors] + section[1:] + [""]
    return "\n".join(lines) + "\n"


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("executable", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--live", action="store_true",
                        help=f"also render {LIVE_LANGUAGE}-light, {LIVE_LANGUAGE}-dark and {LIGHT_USED_LIVE} with the "
                             "window server (macOS)")
    parser.add_argument("--flicker", action="store_true",
                        help="also record the sidebar as the settings window opens from the menu-bar panel (macOS, WO-36)")
    parser.add_argument("--baseline", type=Path,
                        help="the previous run's cut lines, a folder per scenario (trim_baseline.py): a scenario fails on "
                             "an unexpected cut its baseline didn't have (WO-91), and on any squeezed or clipped line "
                             "trim-allow.txt doesn't allow (WO-127)")
    parser.add_argument("--page-heap", action="store_true",
                        help=f"also run {PAGE_HEAP} once more under the debugger with page heap on (Windows), and fail when "
                             "it touches memory that isn't its own")
    parser.add_argument("--ink-gate", action="store_true",
                        help="fail a scenario whose answer or instruction picture has a blank band, or a named text that is blank or "
                             "missing (WO-127, WO-176)")
    parser.add_argument("--quick", action="store_true",
                        help=f"only {', '.join(QUICK)}, for a pull request; not with --live")
    args = parser.parse_args()
    if args.quick and args.live:
        parser.error("--quick draws no live scenario")
    # Windows' console page can't hold every letter of an app's log: written as "?" rather than ending the run there, with
    # the reason it failed unsaid.
    for stream in (sys.stdout, sys.stderr):
        if hasattr(stream, "reconfigure"):
            stream.reconfigure(errors="replace")
    executable = args.executable.resolve(strict=True)
    output = args.output.resolve()
    output.mkdir(parents=True, exist_ok=True)
    errors = []
    live_errors = []
    not_key = []  # live windows that weren't key: unlike the rest of live_errors, these fail the run
    hung = False
    live_hung = False
    windows = is_windows(executable)
    debugged = False
    page_heap_run = None
    trimmed = []  # (scenario, entries or None, wide window line or None), Windows only (WO-55)
    word_breaks = []  # (scenario, entries or None), Windows only (WO-63)
    mac_trimmed = []  # the same from the macOS off-screen scenarios (WO-66)
    mac_word_breaks = []
    new_cuts = []  # the cut-line gate's failures (WO-91), also in `errors`
    squeezed = []  # (scenario, entries or None), every off-screen scenario, both platforms (WO-113)
    clipped = []
    every_cut = set()  # (picture, text): every off-screen scenario's unexpected cuts, for stale allowances (WO-127)
    times = []  # (scenario, [(picture, seconds)]), every scenario (WO-197)
    one_lines = []  # (scenario, [(picture, text, height, limit)]), every off-screen scenario (WO-223)
    prompts = []  # (scenario, [(picture, prompt, contrast)], the same of each "?"), every off-screen scenario (WO-223)
    inks = []  # (scenario, [(picture, what, share)]), every off-screen scenario (WO-127)
    for scenario, language, theme, seeded, live in scenarios(args.live, args.quick):
        found = live_errors if live else errors
        if hung or (live and live_hung):
            # One hang means the rest hang the same way; the report comes sooner without them.
            found.append(f"{scenario}: not run after the hang above")
            continue
        print(f"{scenario}: rendering…", flush=True)
        directory = output / scenario
        # Never accept screenshots from a previous process/run as evidence of success.
        directory.mkdir()
        data = output / f"{scenario}-data"
        used = scenario == LIGHT_USED
        if seeded:
            seed_sample_data(data, long=used)
        arguments = ["--snapshot-ui", str(directory), "--lang", language, "--" + theme, "--demo"]
        if live:
            arguments.append("--live")
        if has_bottom(language, live):
            # The long pages scrolled to their end too (`bottom-*`).
            arguments.append("--bottom")
        if has_links(language, live):
            # General's links (WO-105) at the minimum size, the disclosure's header at the top (`links-*`).
            arguments.append("--links")
        if has_crowded(language, live):
            # The pages with lists that grow with the user's data, wide with far more in them (`crowded-*`, WO-51).
            arguments.append("--crowded")
        if has_history_long(language, live, used):
            # History wide on the long dictation clean-up rewrote, scrolled to its comparison, and after Next
            # (`history-long-*`).
            arguments.append("--history-long")
        env = scenario_env(data, seeded)
        started = time.time()
        process_errors, timed_out = run_app([str(executable), *arguments], env, directory, "process.log",
                                            timeout=USED_TIMEOUT if used else TIMEOUT)
        check_errors = check(directory, language, live, used=used)
        if live:
            key_errors, check_errors = split_not_key(check_errors)
            key_errors = app_not_key(directory, "process.log") + key_errors
            bundle = app_bundle(executable)
            if key_errors and not timed_out and bundle:
                # A bare binary started from a script may be left in the background; LaunchServices activates the app
                # it starts. A fresh attempt, whose pictures alone count. One that hangs proves nothing, so the first
                # attempt's verdict stands then.
                print(f"{scenario}: a window wasn't key; trying again through LaunchServices", flush=True)
                found.append(f"{scenario}: tried again through LaunchServices (`open`) after: {key_errors[0]}")
                for stale in [*directory.glob("*.png"), directory / "error.txt"]:
                    stale.unlink(missing_ok=True)

                def stop():  # `open -W` timed out: end the app it started, which is still running
                    subprocess.run(["pkill", "-f", str(directory)], check=False)

                first = key_errors
                started = time.time()
                process_errors, timed_out = run_app(launch_services_command(bundle, arguments, env, directory),
                                                    env, directory, "launch.log", stop)
                key_errors, check_errors = split_not_key(check(directory, language, live, used=used))
                key_errors = app_not_key(directory, "launch.stdout.log", "launch.stderr.log") + key_errors
                if timed_out:
                    key_errors = first + key_errors
            not_key.extend(f"{scenario}: {error}" for error in key_errors)
        if timed_out:
            if live:
                live_hung = True
            else:
                hung = True
        found.extend(f"{scenario}: {error}" for error in process_errors + check_errors)
        # WO-197: how long each picture took, in the job's log and beside the pictures.
        took = picture_times(directory, started)
        times.append((scenario, took))
        print(f"{scenario}: {len(took)} pictures, seconds each: "
              + ", ".join(f"{name.removesuffix('.png')} {seconds:.1f}" for name, seconds in took), flush=True)
        (directory / PICTURE_TIMES).write_text("".join(f"{name}\t{seconds:.2f}\n" for name, seconds in took),
                                               encoding="utf-8")
        if times_gated() and not live:
            found.extend(f"{scenario}: {error}" for error in slow_picture_errors(took))
        if process_errors and not timed_out:
            # The app ended on its own (a crash such as 0xC000027B leaves no dump on the runner): the end of what it
            # wrote, here in the job's log, says where. The full logs are in the snapshots artifact.
            print_crash_tail(scenario, directory / "process.log", sorted((data / "logs").glob("app-*.log")))
            # Windows: every exception thrown, caught or not, with its stack (OPENTYPELESS_DEBUG), the last of them the
            # one a DispatcherQueue callback let through.
            print_crash_tail(scenario, data / "debug.log", lines=150)
            # Once a run: a second scenario that ends the same way says nothing more, and each costs a minute or two.
            if windows and not debugged and (cdb := debugger()):
                debugged = True
                run_under_debugger(scenario, [str(executable), *arguments], env, output, cdb)
        if scenario == PAGE_HEAP:
            page_heap_run = ([str(executable), *arguments], env)
        if not live and args.baseline:
            # WO-91: a text cut off or broken inside a word that the previous run's pictures didn't have fails.
            cuts = [f"{scenario}: {error}" for error in new_cut_errors(directory, args.baseline / scenario)]
            new_cuts.extend(cuts)
            found.extend(cuts)
        if not live:
            for cuts in unexpected_cuts(directory).values():
                every_cut.update(cuts)
            # WO-127: the texts that must be seen have ink; a blank or missing one fails only with --ink-gate.
            inks.append((scenario, ink_results(directory)))
            prompts.append((scenario, contrast_results(directory), contrast_results(directory, HELP_MARK)))
            one_lines.append((scenario, one_line_results(directory)))
            if args.ink_gate:
                found.extend(f"{scenario}: {error}" for error in ink_errors(directory))
            # WO-113: both apps write both files in every off-screen scenario, empty when nothing is squeezed or clipped.
            for name, found_lines in ((SQUEEZED, squeezed), (CLIPPED, clipped)):
                entries = read_audit(directory, name)
                found_lines.append((scenario, entries))
                # Required once the app has drawn the scenario's pictures (a run that drew none fails on its inventory).
                if entries is None and not process_errors and any(directory.glob("*.png")):
                    found.append(f"{scenario}: missing {name} (the app writes it, empty when nothing is "
                                 f"{'squeezed' if name == SQUEEZED else 'clipped'})")
        if windows:
            entries = read_trimmed(directory)
            trimmed.append((scenario, entries, wide_size(directory)))
            word_breaks.append((scenario, read_word_breaks(directory)))
            if entries is None and not process_errors:
                found.append(f"{scenario}: missing {TRIMMED} (the Windows app writes it, empty when nothing is cut off)")
        elif not live:
            # WO-66: the macOS off-screen scenarios' probed texts. Report only: an app from before WO-66 writes none.
            mac_trimmed.append((scenario, read_trimmed(directory), None))
            mac_word_breaks.append((scenario, read_word_breaks(directory)))
        # Outside the scenario's folder, so the inventory check never sees it.
        try:
            write_contact_sheet(directory, language, live, output / f"contact-{scenario}.png", used)
        except OSError as error:  # a review aid: never a reason to fail the run
            print(f"{scenario}: no contact sheet ({error})", flush=True)
    if args.page_heap and page_heap_run and not debugged and not hung and (cdb := debugger()):
        # What a run survives by luck: a write to memory that was freed says nothing until something else has it.
        if stopped := run_under_debugger(PAGE_HEAP, *page_heap_run, output, cdb):
            errors.append(f"{PAGE_HEAP}: stopped at {stopped} with page heap on (debugger-{PAGE_HEAP}.txt)")
    text = report(errors, live_errors, args.live, not_key, args.quick)
    text += "\n\n" + times_report(times, times_gated())
    if args.baseline:
        text += "\n\n" + gate_report(args.baseline, new_cuts)
    if windows:
        text += "\n\n" + trimmed_report(trimmed)
        text += "\n\n" + word_breaks_report(word_breaks)
    elif any(entries is not None for _, entries, _ in mac_trimmed):
        text += "\n\n" + trimmed_report(mac_trimmed, platform="macOS")
        text += "\n\n" + word_breaks_report(mac_word_breaks, platform="macOS")
    if squeezed:
        platform = "Windows" if windows else "macOS"
        text += "\n\n" + audit_report(squeezed, SQUEEZED, platform)
        text += "\n\n" + audit_report(clipped, CLIPPED, platform)
        if not args.quick:  # an allowance for a picture that wasn't drawn isn't stale
            text += "\n\n" + allowance_report(stale_allowances(every_cut, read_allow()), platform)
        text += "\n\n" + ink_report(inks, platform, args.ink_gate)
        text += "\n\n" + one_line_report(one_lines, platform)
        if not windows:
            text += "\n\n" + prompt_report(prompts, platform)
    if args.flicker:
        try:
            text += "\n\n" + run_flicker(executable, output)
        except OSError as error:  # report only: never a reason to fail the run
            text += f"\n\n#### Sidebar flicker burst (report only)\n\nNot recorded: {error}\n"
    (output / "summary.md").write_text(text, encoding="utf-8")
    # The trimmed-text list quotes the pictures' text (Chinese, German…), which a Windows console's code page can't
    # always print.
    try:
        print(text, flush=True)
    except UnicodeEncodeError:
        print(text.encode(sys.stdout.encoding or "ascii", errors="replace").decode(sys.stdout.encoding or "ascii"),
              flush=True)
    if summary := os.environ.get("GITHUB_STEP_SUMMARY"):
        with open(summary, "a", encoding="utf-8") as file:
            file.write(text + "\n")
    # The off-screen scenarios decide, and a live window that wasn't key; the rest of the live runs are best effort.
    if errors or not_key:
        raise SystemExit(1)


if __name__ == "__main__":
    main()
