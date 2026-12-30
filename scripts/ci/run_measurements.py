#!/usr/bin/env python3
"""Time what the user waits for in the packaged app, and hold it to its budgets (WO-208).

    run_measurements.py <macos | windows> <app executable> <output dir> [--cli OpenTypeless.Cli.exe]

Three runs of the release build that ships. Nothing leaves the runner and no API key is spent.

- `--measure-dictation` (the macOS binary, or Windows' OpenTypeless.Cli.exe): RUNS dictations of 1.3 s of synthetic
  speech through the app's own pipeline (DictationBench), against the local fake provider. From letting go of the key to
  the request with the last of the audio, all of it at the provider; from the press that ends a hands-free dictation, held
  for 100 ms, to the same (WO-221); and from the provider's last token to the text that is handed to the paste. The app
  stamps the press, the release and the text, the provider the request and the token, by the same clock
  of the same machine. Not in it: the microphone, the 100 ms it's left open after the release, the capsule, the paste.
- `--measure-ui` (the app itself, UIMeasure): its settings window with 1,000 words and 5,000 dictations: opening Settings,
  Words and History, and a keystroke in Words' find field. Ten times each after one to warm up.
- `--measure-idle` (the app itself, launched as usual, IdleMeasure): how long from the process's start until it's ready
  for the hotkey and its memory then, then the CPU time (and on macOS the wakeups) over 60 s in the background with no
  window and 60 s with Settings open on Home. Told, without a budget.

`--soak` runs another measurement instead, in its own CI step (it takes minutes): `--measure-soak`, the app itself
dictating SOAK_RUNS times in a row through its own session, recorder, history and capsule, a press and a release of
the key apart, the microphone replaced by a recording (OPENTYPELESS_TEST_AUDIO) and the fake provider dropping a few
requests on purpose (SOAK_FAULTS). The memory every ten dictations and its slope per hundred; how each dictation ended
(none may stay recording or processing); the CPU and the memory's peak during one long recording; a dictation whose
microphone goes away. All of it told, as notes: nothing in it fails the job.

The table goes to the job's summary; `measurements.json` in the output folder has every number. The budgets are in
measure-budgets.json. A number over its target is only told. The fence, 25 % over what the runners were measured to take,
is off for a platform's metric while the file has null there, and then a run that crashed or gave no numbers is an error
annotation and a ❌ in the table, but doesn't fail the job either. With a number there, both fail it.
"""
import argparse
from datetime import datetime, timedelta, timezone
import json
import math
import os
from pathlib import Path
import random
import statistics
import subprocess
import sys
import tempfile

import dictation_audio
import fake_provider
import run_dictation

PLATFORMS = ("macos", "windows")
BUDGETS = Path(__file__).with_name("measure-budgets.json")
RUNS = 30
UI_RUNS = 10
WORDS = 1000
DICTATIONS = 5000
# Together with the seeding they keep the step under the three minutes it may add to a job, a hang included.
DICTATION_TIMEOUT = 90
UI_TIMEOUT = 180
# The launch, then 60 s in the background and 60 s with Settings open, each after 15 s to settle.
IDLE_TIMEOUT = 240
# The fence: this much over what was measured, and never so little that the clock and a busy runner decide.
FENCE = 1.25
FENCE_LEAST_MS = 5
# The recording: two words, let go of right after the last (no pause, so nothing is sent ahead of time). 1.3 seconds.
SPOKEN = dictation_audio.script(2)
LEAD_SECONDS = 0.2

# (key, what it is, how many, what the fence holds). The targets are for the 95th percentile. Of ten openings that's the
# slowest one, which a busy runner decides, so the fence holds their median.
METRICS = (
    ("release_to_request", "Release → the last audio's request sent", RUNS, "p95"),
    ("press_to_request", "Press that ends it hands-free, held 100 ms → that request sent", RUNS, "p95"),
    ("last_token_to_text", "Last token → text handed to the paste", RUNS, "p95"),
    ("settings_open", "Settings opens", UI_RUNS, "median"),
    ("words_open", "Words opens (1,000 words)", UI_RUNS, "median"),
    ("words_keystroke", "A keystroke in Words' find field", UI_RUNS, "median"),
    ("history_open", "History opens (5,000 dictations)", UI_RUNS, "median"),
)
# Told, without a budget.
INFORMATION = (
    ("transcript_to_clean_up", "Transcript in → clean-up request sent"),
    ("first_open", "The first opening of Settings, its window made"),
    ("launch", "Launch: the process started → ready for the hotkey"),
)


def percentile(values, share):
    """The nearest-rank percentile: the smallest value that `share` of them don't exceed."""
    ordered = sorted(values)
    return ordered[max(0, math.ceil(share * len(ordered)) - 1)]


def summarize(values):
    return {"median": statistics.median(values), "p95": percentile(values, 0.95), "max": max(values), "count": len(values)}


def limit(measured):
    """What the fence lets a metric take whose runners were measured to take `measured`."""
    return max(measured * FENCE, measured + FENCE_LEAST_MS)


# MARK: The dictation

def join(lines, log):
    """The waits of each dictation, in ms: the app's stamps (`lines`) with the provider's (`log`). Anything that doesn't fit
    together raises ValueError: a number that may be of another request is worse than none."""
    times = {"release_to_request": [], "press_to_request": [], "last_token_to_text": [], "transcript_to_clean_up": []}
    said = " ".join(SPOKEN)
    for number, line in enumerate(lines, 1):
        released, ready = line["released"], line["ready"]
        speech = [e for e in log if "answered" in e and released <= e["time"] <= ready]
        clean_up = [e for e in log if "last_token" in e and released <= e["last_token"] <= ready]
        if len(speech) != 1 or not clean_up:
            raise ValueError(f"dictation {number}: {len(speech)} transcription and {len(clean_up)} clean-up requests between "
                             f"its release and its text, instead of one of each (or the two clocks don't agree)")
        if line["raw"].split() != SPOKEN or line["text"] != fake_provider.polished(line["raw"]):
            raise ValueError(f"dictation {number}: said “{said}”, got “{line['raw']}”, cleaned up “{line['text']}”")
        times["release_to_request"].append((speech[0]["time"] - released) * 1000)
        times["press_to_request"].append((speech[0]["time"] - line["pressed"]) * 1000)
        times["last_token_to_text"].append((ready - clean_up[-1]["last_token"]) * 1000)
        times["transcript_to_clean_up"].append((clean_up[0]["time"] - speech[0]["answered"]) * 1000)
    return times


def run(arguments, env, timeout, output, name):
    """Runs one measurement, keeping what it said in the output folder. Its standard output; RuntimeError when it failed."""
    try:
        result = subprocess.run(arguments, env=env, capture_output=True, timeout=timeout, encoding="utf-8",
                                errors="replace", check=False)
        code, stdout, stderr = result.returncode, result.stdout, result.stderr
    except subprocess.TimeoutExpired as expired:
        code = f"nothing after {timeout} s"
        stdout, stderr = ((s.decode("utf-8", "replace") if isinstance(s, bytes) else s or "")
                          for s in (expired.stdout, expired.stderr))
    (output / f"{name}.stdout.txt").write_text(stdout, encoding="utf-8")
    (output / f"{name}.stderr.txt").write_text(stderr, encoding="utf-8")
    if code != 0:
        last = stderr.strip().splitlines()[-1:] or ["it said nothing"]
        raise RuntimeError(f"the app ended with {code}: {last[0]}")
    return stdout


def measure_dictation(executable, output, data):
    audio = output / "measure.wav"
    dictation_audio.write(audio, SPOKEN, LEAD_SECONDS, tail=0)
    with fake_provider.Server(measuring=True) as server:
        arguments, env = run_dictation.command(executable, audio, run_dictation.settings(server.base_url), data)
        # The same settings, another command.
        arguments = [arguments[0], "--measure-dictation", str(audio), "--runs", str(RUNS), *arguments[4:]]
        stdout = run(arguments, env, DICTATION_TIMEOUT, output, "dictation")
        log = list(server.log)
    (output / "dictation-requests.json").write_text(json.dumps(log, ensure_ascii=False, indent=1), encoding="utf-8")
    lines = [json.loads(line) for line in stdout.splitlines() if line.startswith("{")]
    if len(lines) != RUNS:
        raise ValueError(f"{len(lines)} dictations told of instead of {RUNS}")
    return join(lines, log), []


# MARK: The windows

def vocabulary(count=WORDS):
    """`count` different made-up names, the same on every run."""
    dice = random.Random(208)
    parts = ("al", "be", "cor", "dan", "el", "fi", "gor", "ha", "is", "jo", "kel", "lu", "mar", "no", "or", "pe", "qua", "ri",
             "sol", "ta", "ul", "ver", "wi", "xan", "yo", "zed")
    words = {}
    while len(words) < count:
        words["".join(dice.choice(parts) for _ in range(dice.randint(2, 4))).capitalize()] = None
    return list(words)


def seed(data, count=DICTATIONS, now=None):
    """`count` dictations over two years, in the format both apps read (see run_snapshots.seed_sample_data), and the usage
    they add up to."""
    now = now or datetime.now(timezone.utc)
    dice = random.Random(208)
    said = ("Let's move the launch review to Friday at 3, and invite the design team.",
            "我想在设置页加一个 toggle，用户可以在 light mode 和 dark mode 之间切换，默认跟随 system。",
            "Weekly sync notes. The onboarding flow is done, the billing migration is on track, and the search rewrite needs "
            "one more week.",
            "Thanks, that works for me.")
    days = {}
    for index in range(count):
        date = now - timedelta(minutes=30 + index * 210)
        record = date.strftime("%Y%m%d-%H%M%S") + "-measure"
        text, seconds = dice.choice(said), dice.randint(3, 60)
        folder = data / "Sessions" / record
        folder.mkdir(parents=True)
        (folder / "session.json").write_text(json.dumps({
            "id": record, "date": date.strftime("%Y-%m-%dT%H:%M:%SZ"), "duration": seconds, "status": "done",
            "rawText": "Um, " + text, "polishedText": text, "chunkTexts": {}, "cost": 0.0006, "counted": True,
        }, ensure_ascii=False), encoding="utf-8")
        day = days.setdefault(date.strftime("%Y-%m-%d"), {"words": 0, "dictations": 0, "seconds": 0, "sttCost": 0.0,
                                                          "polishCost": 0.0, "unpriced": 0})
        for key, value in (("words", 15), ("dictations", 1), ("seconds", seconds), ("sttCost", 0.0004), ("polishCost", 0.0002)):
            day[key] = round(day[key] + value, 6)
    (data / "usage.json").write_text(json.dumps({"version": 1, "days": days}), encoding="utf-8")


def ui_settings():
    """The user's settings the windows are measured with. History keeps everything: by default a dictation past the newest
    200 goes after a month, and the app would open with 206 of the 5,000."""
    # Whatever a page may ask its provider goes nowhere.
    return {"vocabulary": ", ".join(vocabulary()), "historyRetention": "forever", "didShowOnboarding": True,
            "baseURLs": {"openrouter": "http://127.0.0.1:9/api/v1"}}


def measure_ui(executable, output, data):
    return read_ui(launch(executable, output, data, "--measure-ui", "ui", UI_TIMEOUT))


def measure_idle(executable, output, data):
    return read_idle(launch(executable, output, data, "--measure-idle", "idle", IDLE_TIMEOUT))


def launch(executable, output, data, flag, name, timeout):
    """Runs the app with `flag` on 1,000 words and 5,000 dictations; the report it wrote (`name`.json, kept)."""
    seed(data)
    file = output / f"{name}.json"
    file.unlink(missing_ok=True)
    values = ui_settings()
    arguments = [str(executable), flag, str(file)]
    env = dict(os.environ, OPENTYPELESS_DATA_DIR=str(data), OPENTYPELESS_SUPPORT_DIR=str(data),
               OPENROUTER_API_KEY=fake_provider.API_KEY)
    if executable.suffix.lower() == ".exe":
        (data / "settings.json").write_text(json.dumps(values), encoding="utf-8")
    else:
        for key, value in values.items():
            arguments += [f"-{key}", run_dictation.plist(value)]
    try:
        run(arguments, env, timeout, output, name)
    except RuntimeError as error:
        # The Windows app has no console: what went wrong is in a file.
        told = Path(f"{file}.error.txt")
        if told.exists():
            raise RuntimeError(f"{error} — {told.read_text(encoding='utf-8').splitlines()[0]}") from error
        raise
    return json.loads(file.read_text(encoding="utf-8"))


def read_idle(report):
    """The launch's time, as a number told without a budget, and what the idle app cost, as notes. macOS gives the memory
    as one number and its wakeups too; Windows the working set and the private bytes, and no wakeups."""
    if report["history"] != DICTATIONS:
        raise ValueError(f"the app had {report['history']} dictations, not {DICTATIONS}")
    times, notes = {}, []
    if "launch_ms" in report:
        times["launch"] = [report["launch_ms"]]
        memory = report.get("launch_memory")
        notes.append(f"Launch: ready for the hotkey {report['launch_ms']:.0f} ms after the process started"
                     + (f", memory {told_memory(memory)}." if memory is not None else "."))
    for key, name in (("background", "in the background, no window"), ("settings_open", "with Settings open on Home")):
        if stretch := report.get(key):
            notes.append(idle_note(name, stretch))
    return times, notes


def told_memory(value):
    if isinstance(value, dict):
        return f"{value['working_set']:.1f} MB working set, {value['private']:.1f} MB private"
    return f"{value:.1f} MB"


def idle_note(name, stretch):
    """`Idle 60 s in the background, no window: 0.120 s of CPU (0.20 %), 310 wakeups (5.2/s), 12 out of idle; memory 41.0 MB.`"""
    seconds = stretch["seconds"]
    line = f"Idle {seconds:.0f} s {name}: {stretch['cpu_seconds']:.3f} s of CPU ({100 * stretch['cpu_seconds'] / seconds:.2f} %)"
    if "interrupt_wakeups" in stretch:
        line += (f", {stretch['interrupt_wakeups']:.0f} wakeups ({stretch['interrupt_wakeups'] / seconds:.1f}/s), "
                 f"{stretch['idle_wakeups']:.0f} out of idle")
    memory = stretch["memory"] if "memory" in stretch else {"working_set": stretch["working_set"], "private": stretch["private"]}
    return line + f"; memory {told_memory(memory)}."


def read_ui(report):
    """The numbers in the app's report, and what to know about them; ValueError when they aren't of what was asked."""
    if (report["words"], report["history"]) != (WORDS, DICTATIONS):
        raise ValueError(f"the app had {report['words']} words and {report['history']} dictations, not {WORDS} and {DICTATIONS}")
    times = {}
    for key, _, count, _ in METRICS:
        if key not in report:
            continue
        if len(report[key]) != count:
            raise ValueError(f"{key}: {len(report[key])} times instead of {count}")
        times[key] = report[key]
    times["first_open"] = [report["first_open"]]
    notes = []
    if report.get("inactive"):
        notes.append(f"{report['inactive']} opening(s) of Settings waited for an activation that macOS didn't give "
                     "(250 ms at most, WO-36): a runner without anyone at it.")
    # WO-216, macOS: told, without a budget yet; the order's target is 100 ms.
    if switches := report.get("mode_switch"):
        notes.append(f"Another mode chosen in Modes: {statistics.median(switches):.1f} ms, at most {max(switches):.1f} ms.")
    if memory := report.get("memory"):
        notes.append(memory_note(memory, report.get("reopen_after_release")))
        if report.get("window_freed") is False:
            notes.append("The released settings window was not freed: something still holds it.")
    if report.get("without_frame"):
        notes.append(f"{report['without_frame']} time(s) no frame came within a second; those numbers are the layout's alone.")
    notes += [parts_of(name, report["parts"][key]) for key, name, *_ in METRICS if report.get("parts", {}).get(key)]
    # WO-216: told, without a budget yet. The order's target is 100 ms.
    if switches := report.get("parts", {}).get("mode_switch"):
        notes.append(f"{parts_of('Another mode chosen in Modes', switches)} In all {statistics.median(run['Total'] for run in switches):.1f} ms.")
    return times, notes


def memory_note(memory, reopen=None):
    """The app's memory with 5,000 dictations: before Settings opens, open, closed and kept, and once the closed window is
    released. macOS gives one number per moment (the physical footprint, as Activity Monitor), Windows two (the working
    set, as Task Manager, and the private bytes)."""
    told = told_memory
    moments = (("idle", "no window yet"), ("open", "Settings open"), ("closed", "closed, kept"), ("released", "released"))
    line = "Memory: " + "; ".join(f"{name} {told(memory[key])}" for key, name in moments if key in memory) + "."
    if reopen is not None:
        line += f" Settings built again after its release in {reopen:.0f} ms."
    return line


def parts_of(name, runs):
    """What a window's times are made of (WO-215), told by the Windows app: the median of each part, the slowest run's, and
    what the garbage collector had of them."""
    def median(part):
        return statistics.median(run[part] for run in runs)
    slowest = max(runs, key=lambda run: run["Total"])
    return (f"{name}: building {median('Build'):.1f} ms, layout {median('Layout'):.1f} ms, the frame {median('Frame'):.1f} ms "
            f"(medians). The slowest: {slowest['Build']:.1f}, {slowest['Layout']:.1f} and {slowest['Frame']:.1f} ms, "
            f"{slowest['Paused']:.1f} ms of it garbage collection. A full collection in "
            f"{sum(run['Full'] > 0 for run in runs)} of {len(runs)}.")


# MARK: The soak

SOAK_RUNS = 100
# Six minutes or so on a runner: 101 dictations of about three seconds each, then the long recording.
SOAK_TIMEOUT = 600
# Which requests the fake provider hangs up on (counted from 1, the warm-up's included): transcriptions without an
# answer, clean-ups after their first token.
SOAK_FAULTS = {"transcription": {12, 47, 83}, "completion": {25, 60, 95}}
# About 40 seconds of speech, for the CPU and memory while recording.
RECORDING_WORDS = 54
# A line steeper than this many MB per hundred dictations is pointed out.
SOAK_SLOPE_NOTE = 5.0


def soak_settings(base_url):
    values = run_dictation.settings(base_url)
    values.update({"didShowOnboarding": True, "playSounds": False, "historyRetention": "forever"})
    return values


def measure_soak(executable, output, data):
    """Runs the soak; its report (soak.json, kept) and the notes it makes."""
    short, long = output / "soak.wav", output / "soak-recording.wav"
    dictation_audio.write(short, SPOKEN, LEAD_SECONDS, tail=0)
    dictation_audio.write(long, dictation_audio.script(RECORDING_WORDS))
    file = output / "soak.json"
    file.unlink(missing_ok=True)
    with fake_provider.Server(measuring=True, faults=SOAK_FAULTS) as server:
        arguments, env = run_dictation.command(executable, short, soak_settings(server.base_url), data)
        arguments = [arguments[0], "--measure-soak", str(file), "--soak-runs", str(SOAK_RUNS),
                     "--recording-audio", str(long), *arguments[4:]]
        env["OPENTYPELESS_TEST_AUDIO"] = str(short)
        try:
            run(arguments, env, SOAK_TIMEOUT, output, "soak")
        except RuntimeError as error:
            told = Path(f"{file}.error.txt")
            if told.exists():
                raise RuntimeError(f"{error} — {told.read_text(encoding='utf-8').splitlines()[0]}") from error
            raise
        finally:
            (output / "soak-requests.json").write_text(json.dumps(list(server.log), ensure_ascii=False, indent=1),
                                                       encoding="utf-8")
    return read_soak(json.loads(file.read_text(encoding="utf-8")))


def slope(points, key):
    """The least-squares line through (dictations, `key`): MB per hundred dictations."""
    xs = [point["dictations"] for point in points]
    ys = [point[key] for point in points]
    mean_x, mean_y = statistics.fmean(xs), statistics.fmean(ys)
    spread = sum((x - mean_x) ** 2 for x in xs)
    return 100 * sum((x - mean_x) * (y - mean_y) for x, y in zip(xs, ys)) / spread if spread else 0.0


def ended_badly(outcome):
    """What's wrong with how a dictation ended, or None: stuck, no record, or a record left recording or processing."""
    if not outcome.get("ended"):
        return f"still {outcome.get('state', '?').lower()} a minute after the key was let go of"
    if outcome.get("status") is None:
        return "no record in History"
    if outcome["status"].lower() in ("recording", "processing"):
        return f"its record left {outcome['status'].lower()}"
    return None


def read_soak(report):
    """The soak's notes: the memory's line, how the dictations ended, the long recording and the lost microphone."""
    notes = []
    points = report["memory"]
    # macOS gives the physical footprint (`memory`), Windows the private bytes and the working set.
    keys = [(key, name) for key, name in (("memory", "footprint"), ("private", "private"), ("working_set", "working set"))
            if all(key in point for point in points)]
    if len(points) >= 2:
        lines = [f"{name} {points[0][key]:.1f} → {points[-1][key]:.1f} MB, {slope(points, key):+.1f} MB per 100"
                 for key, name in keys]
        steep = [name for key, name in keys if slope(points, key) > SOAK_SLOPE_NOTE]
        mark = f"⚠️ steeper than {SOAK_SLOPE_NOTE:g} MB per 100 ({', '.join(steep)})" if steep else "✅ flat"
        notes.append(f"Soak, {report['runs']} dictations of {report['audio_seconds']:.1f} s in a row "
                     f"({report['seconds']:.0f} s) after one to warm up, memory every ten: {'; '.join(lines)}. {mark}.")
    if collected := report.get("collected"):
        notes.append("After a full collection at the end: " + ", ".join(
            f"{name} {collected[key]:.1f} MB" for key, name in (*keys, ("managed_heap", "managed heap")) if key in collected) + ".")
    outcomes = report["outcomes"]
    statuses = {}
    for outcome in outcomes:
        statuses[outcome.get("status") or "none"] = statuses.get(outcome.get("status") or "none", 0) + 1
    bad = [(outcome["number"], problem) for outcome in outcomes if (problem := ended_badly(outcome))]
    errors = sorted({outcome["error"] for outcome in outcomes if outcome.get("error")})
    faults = sum(len(numbers) for numbers in SOAK_FAULTS.values())
    line = (f"Soak outcomes with {faults} requests dropped on purpose: "
            + ", ".join(f"{count} {status.lower()}" for status, count in sorted(statuses.items())) + ".")
    line += (" ❌ " + "; ".join(f"dictation {number}: {problem}" for number, problem in bad[:5]) + "."
             if bad else " ✅ every one ended, with a record.")
    if errors:
        line += " Errors told: " + "; ".join(f"“{error}”" for error in errors[:4]) + "."
    notes.append(line)
    if recording := report.get("recording"):
        problem = ended_badly(recording | {"number": 0})
        notes.append(f"While recording {recording['seconds']:.0f} s: CPU {recording['process_cpu_percent']:.1f} % of one core "
                     f"for the app ({recording['cores']} cores), {recording['ui_thread_cpu_percent']:.1f} % on the UI thread "
                     f"(the capsule), {recording['capture_thread_cpu_percent']:.1f} % on the capture thread; memory at most "
                     + told_memory({"working_set": recording["peak_working_set"], "private": recording["peak_private"]}
                                   if "peak_private" in recording else recording["peak_memory"])
                     + (f". ❌ It {problem}." if problem else "."))
    if lost := report.get("microphone_lost"):
        problem = ended_badly(lost)
        notes.append("The microphone gone a second into a dictation: "
                     + (f"❌ {problem}." if problem else
                        f"✅ it ended {lost['status'].lower()}" + (f", “{lost['error']}”" if lost.get("error") else "")
                        + (f", with “{lost['text']}”" if lost.get("text") else ", with no text") + "."))
    return {}, notes


def soak_report(platform, notes, problems, output):
    """The soak's own section of the job's summary. It fails nothing."""
    lines = [f"### Many dictations in a row ({platform})", ""]
    lines += [f"- ❌ {problem}" for problem in problems]
    lines += [f"- {note}" for note in notes]
    text = "\n".join(lines) + "\n"
    (output / "summary.md").write_text(text, encoding="utf-8")
    (output / "measurements.json").write_text(json.dumps({"platform": platform, "problems": problems, "notes": notes},
                                                         ensure_ascii=False, indent=1), encoding="utf-8")
    print(text)
    for problem in problems:
        print(f"::warning title=Soak ({platform})::{problem}".replace("\n", " "))
    if summary := os.environ.get("GITHUB_STEP_SUMMARY"):
        with open(summary, "a", encoding="utf-8") as file:
            file.write(text + "\n")


# MARK: The report

def judge(platform, times, budgets):
    """(rows of the table, what fails the job, what's only told) for the numbers there are."""
    rows, failed, told = [], [], []
    for key, name, _, statistic in METRICS:
        budget = budgets[key]
        measured = budget["measured"][platform]
        fence = "off" if measured is None else f"{limit(measured):.0f} ms ({statistic})"
        if not times.get(key):
            (told if measured is None else failed).append(f"{name}: no numbers")
            rows.append((name, "—", "—", f"{budget['target']} ms", "—", fence, "❌ no numbers"))
            continue
        numbers = summarize(times[key])
        verdict = "✅" if numbers["p95"] <= budget["target"] else "⚠️ over target"
        if measured is not None and numbers[statistic] > limit(measured):
            verdict = "❌ slower than it was"
            failed.append(f"{name}: {statistic} {numbers[statistic]:.1f} ms, was {measured:g} ms and may take {limit(measured):.0f} ms")
        rows.append((name, f"{numbers['median']:.1f} ms", f"{numbers['p95']:.1f} ms", f"{budget['target']} ms",
                     f"{statistic} {numbers[statistic]:.1f} ms", fence, verdict))
    for key, name in INFORMATION:
        if times.get(key):
            numbers = summarize(times[key])
            rows.append((name, f"{numbers['median']:.1f} ms", f"{numbers['p95']:.1f} ms", "—", "—", "—", "for information"))
    return rows, failed, told


def table(platform, rows, failed, told, notes):
    lines = [f"### What you wait for ({platform}, WO-208)", "",
             "| | Median | 95th percentile | Target (p95) | Fenced | Fence | |", "|---|---:|---:|---:|---:|---:|---|"]
    lines += ["| " + " | ".join(row) + " |" for row in rows]
    lines += ["", f"The first three over {RUNS} dictations against the local fake provider, the others over {UI_RUNS} each, "
                  "after one to warm up. A fence that's off fails nothing (scripts/ci/measure-budgets.json)."]
    lines += [f"- ❌ {problem}" for problem in failed + told]
    lines += [f"- {note}" for note in notes]
    return "\n".join(lines) + "\n"


def measure(steps):
    """The numbers of every step that gave some; what the others died of is among the problems."""
    times, notes, problems = {}, [], []
    for name, step in steps:
        try:
            numbers, remarks = step()
            times.update(numbers)
            notes += remarks
        except Exception as error:  # whatever it was, the other measurement goes on and the job says so
            problems.append(f"{name}: {error or type(error).__name__}")
    return times, notes, problems


def report(platform, times, notes, problems, budgets, output):
    """Writes the table and the numbers. True when nothing fails the job."""
    rows, failed, told = judge(platform, times, budgets)
    if problems:
        told = []  # what they died of says why there are no numbers
    text = table(platform, rows, failed, problems + told, notes)
    (output / "summary.md").write_text(text, encoding="utf-8")
    (output / "measurements.json").write_text(json.dumps({
        "platform": platform, "problems": problems + told, "failed": failed, "notes": notes, "milliseconds": times,
        "summary": {key: summarize(values) for key, values in times.items() if values},
    }, ensure_ascii=False, indent=1), encoding="utf-8")
    print(text)
    for problem in failed + problems + told:
        # On the run's page, whether the job fails or not.
        print(f"::error title=Measurements ({platform})::{problem}".replace("\n", " "))
    if summary := os.environ.get("GITHUB_STEP_SUMMARY"):
        with open(summary, "a", encoding="utf-8") as file:
            file.write(text + "\n")
    return not failed


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("platform", choices=PLATFORMS)
    parser.add_argument("executable", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--cli", type=Path, help="what runs --measure-dictation, when it isn't the app itself")
    parser.add_argument("--soak", action="store_true", help="the soak instead (--measure-soak); told only")
    args = parser.parse_args()
    # Windows runners write to a pipe in the ANSI code page, which has no Chinese.
    for stream in (sys.stdout, sys.stderr):
        stream.reconfigure(encoding="utf-8", errors="replace")
    output = args.output.resolve()
    output.mkdir(parents=True, exist_ok=True)
    if args.soak:
        with tempfile.TemporaryDirectory(prefix="opentypeless-soak-", ignore_cleanup_errors=True) as folder:
            _, notes, problems = measure((
                ("The soak", lambda: measure_soak(args.executable.resolve(strict=True), output, Path(folder) / "soak")),))
        soak_report(args.platform, notes, problems, output)
        return
    budgets = json.loads(BUDGETS.read_text(encoding="utf-8"))
    # Thousands of files, so not in the output folder, which is uploaded.
    with tempfile.TemporaryDirectory(prefix="opentypeless-measure-", ignore_cleanup_errors=True) as folder:
        data = Path(folder)
        times, notes, problems = measure((
            ("The dictation", lambda: measure_dictation((args.cli or args.executable).resolve(strict=True), output, data / "dictation")),
            ("The windows", lambda: measure_ui(args.executable.resolve(strict=True), output, data / "windows")),
            ("The idle app", lambda: measure_idle(args.executable.resolve(strict=True), output, data / "idle")),
        ))
    if not report(args.platform, times, notes, problems, budgets, output):
        raise SystemExit(1)


if __name__ == "__main__":
    main()
