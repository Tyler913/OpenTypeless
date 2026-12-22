#!/usr/bin/env python3
"""Fetch the previous run's cut lines for the snapshot gate (WO-91): each scenario's `trimmed.txt` and `wordbreaks.txt`
from the ci-screenshots branch, for one platform, into `<output>/<scenario>/`. run_snapshots.py `--baseline <output>`
then fails a scenario on a cut that its baseline didn't have (check_snapshots.py `new_cut_errors`).

The folder is the base branch's (a pull request's `GITHUB_BASE_REF`), else `main`; `TRIM_BASELINE_FOLDER` overrides
both. The branch holds about a gigabyte of pictures, so only its tree is fetched (`--filter=blob:none`), and git fetches
the few text files it shows. Never fails: with no branch, no folder or no network, it writes nothing and says so, and
the gate passes as on a first run.

    python3 scripts/ci/trim_baseline.py <output> macos|windows
"""
import argparse
import os
from pathlib import Path
import subprocess
import sys

BRANCH = "ci-screenshots"
FILES = ("trimmed.txt", "wordbreaks.txt", "squeezed.txt", "clipped.txt")  # WO-113: the squeezed and clipped lines too
ROOT = Path(__file__).resolve().parents[2]


def git(*arguments):
    return subprocess.run(["git", "-C", str(ROOT), *arguments], capture_output=True, text=True, encoding="utf-8",
                          errors="replace", timeout=300)


def folders():
    """The folders to try, best first: the override, the base branch's, then main's."""
    names = [os.environ.get("TRIM_BASELINE_FOLDER", ""), os.environ.get("GITHUB_BASE_REF", ""), "main"]
    return [name for index, name in enumerate(names) if name and name not in names[:index]]


def wanted(paths, folder, platform):
    """Of the branch's `paths`, the cut files under `<folder>/<platform>/<scenario>/`, as (path, scenario, file name)."""
    prefix = f"{folder}/{platform}/"
    found = []
    for path in paths:
        if not path.startswith(prefix):
            continue
        parts = path[len(prefix):].split("/")
        if len(parts) == 2 and parts[1] in FILES:
            found.append((path, parts[0], parts[1]))
    return found


def fetch(output, platform):
    """Writes the baseline, and returns what happened, in a line."""
    fetched = git("fetch", "-q", "--depth", "1", "--filter=blob:none", "origin", f"refs/heads/{BRANCH}")
    if fetched.returncode != 0:
        return f"no {BRANCH} branch to compare with ({fetched.stderr.strip()[:200]}): the gate passes as on a first run"
    listed = git("ls-tree", "-r", "--name-only", "FETCH_HEAD")
    if listed.returncode != 0:
        return f"couldn't list {BRANCH}: the gate passes as on a first run"
    paths = listed.stdout.splitlines()
    for folder in folders():
        files = wanted(paths, folder, platform)
        if not files:
            continue
        for path, scenario, name in files:
            shown = git("show", f"FETCH_HEAD:{path}")
            if shown.returncode != 0:
                continue
            target = Path(output) / scenario / name
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_text(shown.stdout, encoding="utf-8")
        source = git("show", f"FETCH_HEAD:{folder}/SOURCE.txt").stdout.split("\n", 1)[0].strip()
        return f"compared with {BRANCH}/{folder}/{platform} ({source or 'no SOURCE.txt'}): {len(files)} files"
    return f"no folder of {', '.join(folders())} on {BRANCH} has {platform} cut lines: the gate passes as on a first run"


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("output", type=Path)
    parser.add_argument("platform", choices=("macos", "windows"))
    args = parser.parse_args()
    args.output.mkdir(parents=True, exist_ok=True)
    try:
        line = fetch(args.output, args.platform)
    except (OSError, subprocess.SubprocessError) as error:
        line = f"no baseline ({error}): the gate passes as on a first run"
    print(f"Cut-line baseline: {line}", flush=True)
    (args.output / "SOURCE.txt").write_text(line + "\n", encoding="utf-8")


if __name__ == "__main__":
    sys.exit(main())
