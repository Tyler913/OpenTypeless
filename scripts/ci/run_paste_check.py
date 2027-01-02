#!/usr/bin/env python3
"""Paste into another app's window with the packaged Windows app, with and without a clipboard monitor running.

    run_paste_check.py <OpenTypeless.exe> <output dir> [--tell-only]

The app tells a paste that landed from one that didn't by who read the clipboard (TextInserter, PasteReads). A monitor that
reads every new entry used to hide the paste: the text went in, and the app still said "Copied" (fixed in 4.9.1). Each
scenario opens a window (paste_target.ps1), starts a monitor or none (clipboard_monitor.py), and has the app paste a few
times (--check-paste). --tell-only prints what happened and fails nothing.
"""
import argparse
import json
import os
from pathlib import Path
import subprocess
import sys
import time

HERE = Path(__file__).resolve().parent
TITLE = "OpenTypeless paste target"
TIMEOUT_SECONDS = 60
# (the monitor, or None; what the window in front holds)
SCENARIOS = [(None, "text"), ("window", "text"), ("unnamed", "text"), ("rewrite", "text"), (None, "button"), ("window", "button")]


def name(monitor, target):
    return f"{monitor or 'no'} monitor, {'a text box' if target == 'text' else 'nothing to type in'}"


def problems(monitor, target, runs, landed, reads):
    """Everything wrong with a scenario: its runs as the app told them, the text box's text, what the monitor read."""
    errors = [] if runs else ["no pastes"]
    if monitor and not any(reads):
        errors.append("the monitor never read the clipboard")
    for number, run in enumerate(runs, 1):
        said = []
        if not run["in_front"]:
            said.append("the window wasn't in front")
        expected = "Pasted" if target == "text" else "NotPasted"
        if (run["text"] in landed) != (target == "text"):
            said.append("the text didn't go in" if target == "text" else "the text went in")
        if run["outcome"] != expected:
            said.append(f"told as {run['outcome']}, not {expected}")
        # A monitor that writes its own entry has the last word on the clipboard.
        kept = run["before"] if target == "text" else run["text"]
        if monitor != "rewrite" and run["after"] != kept:
            said.append(f"the clipboard holds {run['after']!r}, not {kept!r}")
        if monitor == "window" and target == "text" and run["text"] in reads:
            said.append("the monitor got the text")
        errors += [f"paste {number}: {what}" for what in said]
    return errors


def stop(process):
    if process and process.poll() is None:
        process.kill()
        process.wait(10)


def scenario(executable, output, monitor, target):
    """Runs one; returns the app's runs, the text box's text and the monitor's reads."""
    folder = output / f"{monitor or 'none'}-{target}"
    folder.mkdir(parents=True, exist_ok=True)
    text, read, report = folder / "target.txt", folder / "monitor.txt", folder / "paste.json"
    for file in (text, read, report):
        file.unlink(missing_ok=True)
    window = watching = None
    try:
        window = subprocess.Popen(["powershell.exe", "-NoProfile", "-STA", "-ExecutionPolicy", "Bypass", "-File", str(HERE / "paste_target.ps1"),
                                   "-Title", TITLE, "-File", str(text), "-Kind", target])
        if monitor:
            watching = subprocess.Popen([sys.executable, str(HERE / "clipboard_monitor.py"), monitor, str(read)])
            deadline = time.monotonic() + 15
            while not read.exists() and time.monotonic() < deadline:
                time.sleep(0.1)
        env = dict(os.environ, OPENTYPELESS_DATA_DIR=str(folder / "data"), OPENTYPELESS_DEBUG="1")
        result = subprocess.run([str(executable), "--check-paste", str(report), TITLE], env=env, timeout=TIMEOUT_SECONDS, check=False)
        if result.returncode or not report.exists():
            told = Path(f"{report}.error.txt")
            raise RuntimeError(told.read_text(encoding="utf-8") if told.exists() else f"the app ended with {result.returncode}")
    finally:
        stop(watching)
        stop(window)
    return (json.loads(report.read_text(encoding="utf-8")), text.read_text(encoding="utf-8-sig") if text.exists() else "",
            [json.loads(line) for line in read.read_text(encoding="utf-8").splitlines()] if read.exists() else [])


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("executable", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--tell-only", action="store_true")
    args = parser.parse_args()
    # The runner's console is cp1252, and the texts are partly Chinese.
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    failed = False
    for monitor, target in SCENARIOS:
        try:
            try:
                runs, landed, reads = scenario(args.executable.resolve(strict=True), args.output, monitor, target)
            except RuntimeError as error:
                # Another window kept the front (the runner's terminal, now and then): nothing was pasted yet, so nothing was
                # found out. Once more, with a new window.
                if f'no window "{TITLE}" in front' not in str(error):
                    raise
                print(f"  once more: {str(error).splitlines()[0]}", flush=True)
                runs, landed, reads = scenario(args.executable.resolve(strict=True), args.output, monitor, target)
            errors = problems(monitor, target, runs, landed, reads)
            for run in runs:
                print(f"  {run['outcome']} in {run['milliseconds']} ms, text in: {run['text'] in landed}, clipboard after: {run['after']!r}")
            print(f"  the monitor read {reads}")
        except (RuntimeError, subprocess.TimeoutExpired) as error:
            errors = [str(error)]
        print(f"{'FAIL' if errors else 'ok'}: {name(monitor, target)}", flush=True)
        for error in errors:
            print(f"  {error}")
            if not args.tell_only:
                print(f"::error title=Paste ({name(monitor, target)})::{error.splitlines()[0]}")
        for log in sorted((args.output / f"{monitor or 'none'}-{target}" / "data").rglob("*.log")):
            print("".join(f"    {line}\n" for line in log.read_text(encoding="utf-8", errors="replace").splitlines()
                          if "[insert]" in line or "[paste]" in line), end="", flush=True)
        failed = failed or bool(errors)
    return 1 if failed and not args.tell_only else 0


if __name__ == "__main__":
    sys.exit(main())
