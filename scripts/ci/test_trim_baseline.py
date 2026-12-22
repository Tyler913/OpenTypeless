"""WO-140: the ci-screenshots baseline survives a missing platform.

- The screenshots job (`.github/workflows/ci.yml`, step "Push the pictures") replaces only the platforms the run has
  pictures of, and SOURCE.txt names each platform's commit and run. The step's own script runs here against a local
  repository standing in for GitHub.
- trim_baseline.py falls back to the newest `pr-*` folder with the platform's cut lines when the base branch's folder
  has none, and its line names the folder and the commit.
"""
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest
from unittest.mock import patch

import trim_baseline

ROOT = Path(__file__).resolve().parents[2]
WORKFLOW = ROOT / ".github" / "workflows" / "ci.yml"
HAS_BASH = shutil.which("bash") is not None and shutil.which("git") is not None


def step_script(name="Push the pictures"):
    """The `run: |` script of the workflow step called `name`, dedented."""
    lines = WORKFLOW.read_text(encoding="utf-8").splitlines()
    start = next(index for index, line in enumerate(lines) if line.strip() == f"- name: {name}")
    run = next(index for index in range(start + 1, len(lines)) if lines[index].strip() == "run: |")
    indent = len(lines[run]) - len(lines[run].lstrip()) + 2
    script = []
    for line in lines[run + 1:]:
        if line.strip() and len(line) - len(line.lstrip()) < indent:
            break
        script.append(line[indent:])
    return "\n".join(script) + "\n"


def git(directory, *arguments, env=None):
    result = subprocess.run(["git", "-C", str(directory), *arguments], capture_output=True, text=True, env=env)
    if result.returncode != 0:
        raise AssertionError(f"git {' '.join(arguments)}: {result.stderr}")
    return result.stdout


def quiet_env(**extra):
    """git without the user's config, with a fixed identity."""
    env = {key: value for key, value in os.environ.items() if not key.startswith("GIT_")}
    env.update(GIT_CONFIG_GLOBAL=os.devnull, GIT_CONFIG_NOSYSTEM="1", GIT_AUTHOR_NAME="t", GIT_AUTHOR_EMAIL="t@t",
               GIT_COMMITTER_NAME="t", GIT_COMMITTER_EMAIL="t@t")
    env.update(extra)
    return env


def write_tree(directory, files):
    for path, text in files.items():
        target = Path(directory) / path
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_text(text, encoding="utf-8")


def make_branch(origin, files, env):
    """A repository at `origin` whose ci-screenshots branch holds `files` (path → text)."""
    work = Path(str(origin) + "-work")
    subprocess.run(["git", "init", "-q", str(work)], check=True, env=env)
    write_tree(work, files)
    git(work, "checkout", "-q", "-b", "ci-screenshots", env=env)
    git(work, "add", "-A", env=env)
    git(work, "commit", "-q", "-m", "pictures", env=env)
    subprocess.run(["git", "clone", "-q", "--bare", str(work), str(origin)], check=True, env=env)


def branch_files(origin, env):
    """The ci-screenshots branch of `origin`, as path → text."""
    paths = git(origin, "ls-tree", "-r", "--name-only", "ci-screenshots", env=env).splitlines()
    return {path: git(origin, "show", f"ci-screenshots:{path}", env=env) for path in paths}


@unittest.skipUnless(HAS_BASH, "needs bash and git")
class PushThePicturesChecks(unittest.TestCase):
    """The screenshots job's "Push the pictures" step, run against a local repository."""

    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.base = Path(self.temp.name)
        self.origin = self.base / "origin.git"

    def push(self, shots, folder="main", sha="newsha", run="222"):
        """Runs the step with `shots` (path → text under shots/) and returns the branch it pushed."""
        job = self.base / "job"
        job.mkdir()
        write_tree(job / "shots", shots)
        env = quiet_env(GH_TOKEN="token", REPO="owner/repo", FOLDER=folder, SHA=sha, GITHUB_RUN_ID=run,
                        GIT_CONFIG_COUNT="1", GIT_CONFIG_KEY_0=f"url.{self.origin.as_uri()}.insteadOf",
                        GIT_CONFIG_VALUE_0="https://github.com/owner/repo.git")
        result = subprocess.run(["bash", "-c", step_script()], cwd=job, capture_output=True, text=True, env=env)
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        self.output = result.stdout
        return branch_files(self.origin, quiet_env())

    def test_a_run_without_macos_pictures_keeps_mains_macos_folder(self):
        make_branch(self.origin, {
            "main/SOURCE.txt": "commit oldsha\nrun 111\ntime 100\n",
            "main/macos/en-light/trimmed.txt": "old macos\n",
            "main/windows/en-light/trimmed.txt": "old windows\n",
            "main/windows/en-light/gone.txt": "a file the new run doesn't have\n",
        }, quiet_env())
        files = self.push({"windows/en-light/trimmed.txt": "new windows\n"})
        self.assertEqual(files["main/macos/en-light/trimmed.txt"], "old macos\n")
        self.assertEqual(files["main/windows/en-light/trimmed.txt"], "new windows\n")
        self.assertNotIn("main/windows/en-light/gone.txt", files)
        source = files["main/SOURCE.txt"].splitlines()
        self.assertEqual(source[:2], ["commit newsha", "run 222"])
        self.assertTrue(source[2].startswith("time "))
        now = source[2][5:]
        # A folder written before WO-140 has no platform lines: the kept platform takes the folder's commit, run and
        # (WO-151) time; the replaced one this run's.
        self.assertEqual(source[3:], ["macos oldsha 111 100", f"windows newsha 222 {now}"])
        self.assertIn("Kept main/macos (oldsha 111)", self.output)

    def test_a_kept_platform_keeps_its_own_line(self):
        make_branch(self.origin, {
            "main/SOURCE.txt": "commit midsha\nrun 150\ntime 200\nmacos oldsha 111\nwindows midsha 150\n",
            "main/macos/en-light/trimmed.txt": "old macos\n",
            "main/windows/en-light/trimmed.txt": "mid windows\n",
        }, quiet_env())
        files = self.push({"windows/en-light/trimmed.txt": "new windows\n"})
        source = files["main/SOURCE.txt"].splitlines()
        # A platform line written before WO-151 has no time: it takes the folder's old one, not this run's.
        self.assertEqual(source[3:], ["macos oldsha 111 200", f"windows newsha 222 {source[2][5:]}"])
        self.assertEqual(files["main/macos/en-light/trimmed.txt"], "old macos\n")

    def test_a_kept_platform_keeps_its_own_time(self):
        # WO-151: the folder's time is this run's, but the kept platform's line keeps the time its pictures were made.
        make_branch(self.origin, {
            "main/SOURCE.txt": "commit midsha\nrun 150\ntime 300\nmacos oldsha 111 120\nwindows midsha 150 300\n",
            "main/macos/en-light/trimmed.txt": "old macos\n",
            "main/windows/en-light/trimmed.txt": "mid windows\n",
        }, quiet_env())
        files = self.push({"windows/en-light/trimmed.txt": "new windows\n"})
        source = files["main/SOURCE.txt"].splitlines()
        now = source[2][5:]
        self.assertNotEqual(now, "120")
        self.assertEqual(source[3:], ["macos oldsha 111 120", f"windows newsha 222 {now}"])
        self.assertIn("Kept main/macos (oldsha 111)", self.output)
        self.assertEqual(trim_baseline.platform_time(files["main/SOURCE.txt"], "macos"), 120)

    def test_a_run_with_both_platforms_replaces_both(self):
        make_branch(self.origin, {
            "main/SOURCE.txt": "commit oldsha\nrun 111\ntime 100\n",
            "main/macos/en-light/trimmed.txt": "old macos\n",
            "main/macos/en-light/stale.txt": "stale\n",
            "main/windows/en-light/trimmed.txt": "old windows\n",
            "pr-7/SOURCE.txt": "commit prsha\nrun 7\ntime 50\n",
            "pr-7/macos/en-light/trimmed.txt": "pr macos\n",
        }, quiet_env())
        files = self.push({"macos/en-light/trimmed.txt": "new macos\n", "windows/en-light/trimmed.txt": "new windows\n"})
        self.assertEqual(files["main/macos/en-light/trimmed.txt"], "new macos\n")
        self.assertNotIn("main/macos/en-light/stale.txt", files)
        source = files["main/SOURCE.txt"].splitlines()
        now = source[2][5:]
        self.assertEqual(source[3:], [f"macos newsha 222 {now}", f"windows newsha 222 {now}"])
        self.assertEqual(files["pr-7/macos/en-light/trimmed.txt"], "pr macos\n")  # other folders untouched

    def test_a_new_folder_with_one_platform_has_only_that_platform(self):
        make_branch(self.origin, {"main/SOURCE.txt": "commit oldsha\nrun 111\ntime 100\n",
                                  "main/windows/en-light/trimmed.txt": "old windows\n"}, quiet_env())
        files = self.push({"macos/en-light/trimmed.txt": "pr macos\n"}, folder="pr-9")
        self.assertEqual(files["pr-9/macos/en-light/trimmed.txt"], "pr macos\n")
        self.assertFalse(any(path.startswith("pr-9/windows/") for path in files))
        source = files["pr-9/SOURCE.txt"].splitlines()
        self.assertEqual(source[3:], [f"macos newsha 222 {source[2][5:]}"])
        self.assertEqual(files["main/windows/en-light/trimmed.txt"], "old windows\n")


@unittest.skipUnless(HAS_BASH, "needs git")
class TrimBaselineFallbackChecks(unittest.TestCase):
    """trim_baseline.fetch against a local ci-screenshots branch."""

    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.base = Path(self.temp.name)
        self.env = quiet_env()
        self.patches = [patch.dict("os.environ", self.env, clear=True)]
        for item in self.patches:
            item.start()
            self.addCleanup(item.stop)

    def checkout(self, files, **environment):
        """A clone whose origin's ci-screenshots branch holds `files`; trim_baseline runs in it."""
        origin = self.base / "origin.git"
        make_branch(origin, files, self.env)
        clone = self.base / "clone"
        subprocess.run(["git", "clone", "-q", str(origin), str(clone)], check=True, env=self.env)
        patcher = patch.object(trim_baseline, "ROOT", clone)
        patcher.start()
        self.addCleanup(patcher.stop)
        os.environ.update({"GITHUB_BASE_REF": "", "TRIM_BASELINE_FOLDER": "", "GITHUB_REF": ""}, **environment)
        self.output = self.base / "out"
        self.output.mkdir()

    def test_the_base_folder_is_used_when_it_has_the_platform(self):
        self.checkout({
            "main/SOURCE.txt": "commit newsha\nrun 222\ntime 300\nmacos oldsha 111\nwindows newsha 222\n",
            "main/macos/en-light/trimmed.txt": "main macos\n",
            "pr-122/SOURCE.txt": "commit prsha\nrun 5\ntime 400\n",
            "pr-122/macos/en-light/trimmed.txt": "pr macos\n",
        }, GITHUB_BASE_REF="main")
        line = trim_baseline.fetch(self.output, "macos")
        self.assertEqual(line, "compared with ci-screenshots/main/macos (commit oldsha, run 111): 1 files")
        self.assertEqual((self.output / "en-light" / "trimmed.txt").read_text(encoding="utf-8"), "main macos\n")

    def test_a_base_folder_without_the_platform_falls_back_to_the_newest_pull_request(self):
        self.checkout({
            "main/SOURCE.txt": "commit mainsha\nrun 1\ntime 500\n",
            "main/windows/en-light/trimmed.txt": "main windows\n",
            "pr-121/SOURCE.txt": "commit oldpr\nrun 2\ntime 100\n",
            "pr-121/macos/en-light/trimmed.txt": "older pr\n",
            "pr-122/SOURCE.txt": "commit 9b1dff2f\nrun 51136368051\ntime 200\n",
            "pr-122/macos/en-light/trimmed.txt": "newer pr\n",
            "pr-122/macos/de-dark/wordbreaks.txt": "a break\n",
            "pr-130/SOURCE.txt": "commit windowsonly\nrun 3\ntime 900\n",
            "pr-130/windows/en-light/trimmed.txt": "no macos here\n",
        }, GITHUB_BASE_REF="main")
        line = trim_baseline.fetch(self.output, "macos")
        self.assertEqual(line, "compared with ci-screenshots/pr-122/macos (commit 9b1dff2f, run 51136368051), main "
                               "had none: 2 files")
        self.assertEqual((self.output / "en-light" / "trimmed.txt").read_text(encoding="utf-8"), "newer pr\n")
        self.assertEqual((self.output / "de-dark" / "wordbreaks.txt").read_text(encoding="utf-8"), "a break\n")

    def test_the_fallback_goes_by_the_platforms_own_time(self):
        # WO-151: pr-130's folder is newer (a later Windows run), but its macOS pictures were kept from an older run;
        # pr-122's macOS pictures are the newest, so they're the baseline.
        self.checkout({
            "main/SOURCE.txt": "commit mainsha\nrun 1\ntime 500\n",
            "main/windows/en-light/trimmed.txt": "main windows\n",
            "pr-122/SOURCE.txt": "commit newmac\nrun 7\ntime 300\nmacos newmac 7 300\nwindows newmac 7 300\n",
            "pr-122/macos/en-light/trimmed.txt": "newer macos\n",
            "pr-130/SOURCE.txt": "commit winsha\nrun 9\ntime 900\nmacos oldmac 3 100\nwindows winsha 9 900\n",
            "pr-130/macos/en-light/trimmed.txt": "older macos\n",
        }, GITHUB_BASE_REF="main")
        line = trim_baseline.fetch(self.output, "macos")
        self.assertEqual(line, "compared with ci-screenshots/pr-122/macos (commit newmac, run 7), main had none: 1 files")
        self.assertEqual((self.output / "en-light" / "trimmed.txt").read_text(encoding="utf-8"), "newer macos\n")

    def test_the_runs_own_pull_request_is_never_its_baseline(self):
        self.checkout({
            "main/SOURCE.txt": "commit mainsha\nrun 1\ntime 500\n",
            "main/windows/en-light/trimmed.txt": "main windows\n",
            "pr-121/SOURCE.txt": "commit oldpr\nrun 2\ntime 100\nmacos oldpr 2\n",
            "pr-121/macos/en-light/trimmed.txt": "older pr\n",
            "pr-140/SOURCE.txt": "commit ownsha\nrun 4\ntime 800\n",
            "pr-140/macos/en-light/trimmed.txt": "own pr\n",
        }, GITHUB_BASE_REF="main", GITHUB_REF="refs/pull/140/merge")
        line = trim_baseline.fetch(self.output, "macos")
        self.assertEqual(line, "compared with ci-screenshots/pr-121/macos (commit oldpr, run 2), main had none: 1 files")

    def test_no_folder_at_all_passes_as_on_a_first_run(self):
        self.checkout({
            "main/SOURCE.txt": "commit mainsha\nrun 1\ntime 500\n",
            "main/windows/en-light/trimmed.txt": "main windows\n",
        }, GITHUB_BASE_REF="main")
        line = trim_baseline.fetch(self.output, "macos")
        self.assertIn("the gate passes as on a first run", line)
        self.assertEqual(list(self.output.iterdir()), [])


class TrimBaselineUnitChecks(unittest.TestCase):
    def test_own_folder_comes_from_a_pull_requests_ref(self):
        with patch.dict("os.environ", {"GITHUB_REF": "refs/pull/122/merge"}):
            self.assertEqual(trim_baseline.own_folder(), "pr-122")
        with patch.dict("os.environ", {"GITHUB_REF": "refs/heads/main"}):
            self.assertIsNone(trim_baseline.own_folder())

    def test_source_line_prefers_the_platforms_own_line(self):
        text = "commit new\nrun 2\ntime 9\nmacos old 1\nwindows new 2\n"
        self.assertEqual(trim_baseline.source_line(text, "macos"), "commit old, run 1")
        self.assertEqual(trim_baseline.source_line("commit a\nrun 1\ntime 3\n", "macos"), "commit a, run 1")
        self.assertEqual(trim_baseline.source_line("commit a\n", "macos"), "commit a")
        self.assertEqual(trim_baseline.source_line("", "macos"), "no SOURCE.txt")

    def test_newest_goes_by_source_time(self):
        sources = {"pr-9": "time 300\n", "pr-10": "time 200\n", "pr-11": "no time\n"}
        self.assertEqual(trim_baseline.newest(["pr-9", "pr-10", "pr-11"], sources), "pr-9")
        self.assertEqual(trim_baseline.newest(["pr-9", "pr-10", "pr-11"], sources, "macos"), "pr-9")
        self.assertIsNone(trim_baseline.newest([], sources))

    def test_newest_prefers_the_platforms_own_time(self):
        # WO-151: the folder that's newer overall loses to the one whose platform is newer.
        sources = {"pr-1": "time 900\nmacos a 1 100\nwindows b 2 900\n", "pr-2": "time 400\nmacos c 3 400\n"}
        self.assertEqual(trim_baseline.newest(["pr-1", "pr-2"], sources, "macos"), "pr-2")
        self.assertEqual(trim_baseline.newest(["pr-1", "pr-2"], sources, "windows"), "pr-1")
        self.assertEqual(trim_baseline.newest(["pr-1", "pr-2"], sources), "pr-1")  # by the folder's time alone

    def test_platform_time_reads_every_format(self):
        # WO-151's line, WO-140's line without a time, a folder from before WO-140, and nothing.
        self.assertEqual(trim_baseline.platform_time("time 9\nmacos a 1 5\n", "macos"), 5)
        self.assertEqual(trim_baseline.platform_time("time 9\nmacos a 1\n", "macos"), 9)
        self.assertEqual(trim_baseline.platform_time("commit a\nrun 1\ntime 9\n", "macos"), 9)
        self.assertEqual(trim_baseline.platform_time("time 9\nmacos a 1 later\n", "macos"), 9)
        self.assertEqual(trim_baseline.platform_time("", "macos"), 0)
        # The summary still names the platform's commit and run, whatever follows them.
        self.assertEqual(trim_baseline.source_line("time 9\nmacos a 1 5\n", "macos"), "commit a, run 1")

    def test_pull_request_folders_need_the_platforms_cut_lines(self):
        paths = ["pr-1/macos/en/trimmed.txt", "pr-1/macos/en/a.png", "pr-2/windows/en/trimmed.txt",
                 "pr-3/macos/en/clipped.txt", "main/macos/en/trimmed.txt", "pr-4/macos/en/x.png"]
        self.assertEqual(trim_baseline.pull_request_folders(paths, "macos", "pr-3"), ["pr-1"])


if __name__ == "__main__":
    unittest.main()
