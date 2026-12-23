#!/usr/bin/env python3
"""Fetch the previous run's cut lines for the snapshot gate (WO-91): each scenario's `trimmed.txt` and `wordbreaks.txt`
from the ci-screenshots branch, for one platform, into `<output>/<scenario>/`. run_snapshots.py `--baseline <output>`
then fails a scenario on a cut that its baseline didn't have (check_snapshots.py `new_cut_errors`).

The folder is the base branch's (a pull request's `GITHUB_BASE_REF`), else `main`; `TRIM_BASELINE_FOLDER` overrides
both. When none of them has a folder for the platform (a main run whose macOS job got no runner, before WO-140 kept
the last one), the newest `pr-*` folder that has one stands in, by the platform's own time in its SOURCE.txt (WO-151:
`macos <commit> <run> <time>`; the folder's `time` when the line has none), and the line says so
("compared with ci-screenshots/pr-122/macos (commit …), main had none", WO-140). The run's own pull request's folder
never does: it would hide a cut that an earlier push of the same pull request made.

The branch holds about a gigabyte of pictures, so only its tree is fetched (`--filter=blob:none`), and git fetches the
few text files it shows. Never fails: with no branch, no folder or no network, it writes nothing and says so, and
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


def own_folder():
    """The ci-screenshots folder of the run's own pull request (`refs/pull/<n>/merge` → `pr-<n>`), or None."""
    parts = os.environ.get("GITHUB_REF", "").split("/")
    if len(parts) >= 3 and parts[:2] == ["refs", "pull"] and parts[2].isdigit():
        return f"pr-{parts[2]}"
    return None


def source_time(text):
    """A SOURCE.txt's `time` (seconds since 1970), 0 when it has none."""
    for line in text.splitlines():
        if line.startswith("time "):
            try:
                return int(line[5:].strip())
            except ValueError:
                return 0
    return 0


def platform_time(text, platform):
    """When a SOURCE.txt's platform folder was made (WO-151): the time on its own line (`macos <commit> <run> <time>`),
    else the folder's `time` (a line written before WO-151, or a folder written before WO-140), else 0."""
    for line in text.splitlines():
        words = line.split()
        if words and words[0] == platform:
            if len(words) >= 4 and words[3].isdigit():
                return int(words[3])
            break
    return source_time(text)


def source_line(text, platform):
    """What a SOURCE.txt says about the platform's folder, as "commit …, run …": its own line (`macos <commit> <run>`,
    WO-140), else the folder's `commit` and `run` lines (a folder written before WO-140), else "no SOURCE.txt"."""
    commit = run = None
    for line in text.splitlines():
        words = line.split()
        if len(words) >= 2 and words[0] == platform:
            return f"commit {words[1]}" + (f", run {words[2]}" if len(words) > 2 else "")
        if len(words) == 2 and words[0] == "commit" and commit is None:
            commit = words[1]
        if len(words) == 2 and words[0] == "run" and run is None:
            run = words[1]
    if commit is None:
        return "no SOURCE.txt"
    return f"commit {commit}" + (f", run {run}" if run else "")


def pull_request_folders(paths, platform, skip):
    """The `pr-*` folders of the branch's `paths` that have the platform's cut lines, but not `skip`."""
    found = []
    for path in paths:
        name = path.split("/", 1)[0]
        if name.startswith("pr-") and name != skip and name not in found and wanted([path], name, platform):
            found.append(name)
    return found


def newest(candidates, sources, platform=None):
    """Of the folders, the one whose SOURCE.txt (`sources[folder]`) has the latest time for the platform (its own line's,
    WO-151, else the folder's; the folder's alone without a platform); ties go to the higher name."""
    if not candidates:
        return None

    def when(folder):
        text = sources.get(folder, "")
        return platform_time(text, platform) if platform else source_time(text)

    return max(candidates, key=lambda folder: (when(folder), folder))


def fetch(output, platform):
    """Writes the baseline, and returns what happened, in a line."""
    fetched = git("fetch", "-q", "--depth", "1", "--filter=blob:none", "origin", f"refs/heads/{BRANCH}")
    if fetched.returncode != 0:
        return f"no {BRANCH} branch to compare with ({fetched.stderr.strip()[:200]}): the gate passes as on a first run"
    listed = git("ls-tree", "-r", "--name-only", "FETCH_HEAD")
    if listed.returncode != 0:
        return f"couldn't list {BRANCH}: the gate passes as on a first run"
    paths = listed.stdout.splitlines()

    def source(folder):
        shown = git("show", f"FETCH_HEAD:{folder}/SOURCE.txt")
        return shown.stdout if shown.returncode == 0 else ""

    def write(folder):
        files = wanted(paths, folder, platform)
        for path, scenario, name in files:
            shown = git("show", f"FETCH_HEAD:{path}")
            if shown.returncode != 0:
                continue
            target = Path(output) / scenario / name
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_text(shown.stdout, encoding="utf-8")
        return len(files)

    tried = folders()
    for folder in tried:
        if not wanted(paths, folder, platform):
            continue
        count = write(folder)
        return f"compared with {BRANCH}/{folder}/{platform} ({source_line(source(folder), platform)}): {count} files"
    candidates = [folder for folder in pull_request_folders(paths, platform, own_folder()) if folder not in tried]
    fallback = newest(candidates, {folder: source(folder) for folder in candidates}, platform)
    if fallback:
        count = write(fallback)
        return (f"compared with {BRANCH}/{fallback}/{platform} ({source_line(source(fallback), platform)}), "
                f"{', '.join(tried)} had none: {count} files")
    return (f"no folder of {', '.join(tried)} or any pull request on {BRANCH} has {platform} cut lines: the gate "
            "passes as on a first run")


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
