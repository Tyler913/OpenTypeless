#!/usr/bin/env python3
"""Fail closed: required jobs must succeed; only path-filtered jobs may be skipped.

One exception, the owner's choice (Dec 22, 2026): the macOS arm64 build may be missing when GitHub never gave it a
runner ("The job was not acquired by Runner…", the job cancelled after 15 minutes with no step run) and it's the only
thing missing. The Intel job builds and tests the same code, and checks the performance budgets with 2.5 times the limits
(WO-176); the run's summary says that only it ran. An arm64 job that ran and failed, or was cancelled by hand
or by a newer push, still fails the gate, and so does anything GitHub's API doesn't answer. Release tags don't come
through here: release.yml needs both Macs. Nor has a pull request's quick run the exception: it has no Intel Mac.
"""
import json
import os
import subprocess

ARM64 = ("macOS / Test (arm64)", "macOS / Build (arm64)")
INTEL = ("macOS / Test (x64)", "macOS / Build (x64)")
NO_RUNNER = "The job was not acquired by Runner"
ONLY_INTEL = ("GitHub had no arm64 Mac for this run, so its build and live pictures were not checked, and performance only "
              "on the Intel Mac, with limits 2.5 times the real budgets. Everything else passed, the Intel Mac included.")


def failures(needs):
    errors = []
    for name in ("changes", "quality"):
        if needs.get(name, {}).get("result") != "success":
            errors.append(f"{name} did not succeed")
    outputs = needs.get("changes", {}).get("outputs", {})
    for job, platform in (("macos", "macos"), ("windows", "windows"), ("pipeline", "windows")):
        selected = outputs.get(platform)
        result = needs.get(job, {}).get("result")
        if selected not in ("true", "false"):
            errors.append(f"missing or invalid change detection for {platform}")
        elif selected == "true" and result != "success":
            errors.append(f"required {job} result is {result}")
        elif selected == "false" and result not in ("success", "skipped"):
            errors.append(f"{job} result is {result}")
    return errors


def only_macos_failed(needs):
    """Whether the macOS build, which had to run, is all that keeps the gate shut."""
    # "abandoned" is what `needs` says of a build whose job no runner took (run 51197357557).
    if needs.get("macos", {}).get("result") not in ("abandoned", "cancelled", "failure"):
        return False
    if needs.get("changes", {}).get("outputs", {}).get("macos") != "true":
        return False
    return not failures({**needs, "macos": {**needs["macos"], "result": "success"}})


def arm64_got_no_runner(jobs, annotations):
    """Whether the run's `jobs` (GitHub's API) lack only the arm64 Mac, and only because no runner took it: each of its jobs
    passed or never started, and the Intel Mac's all passed. `annotations(job)` gives the messages GitHub left on a job."""
    macs = {job["name"]: job for job in jobs if job["name"].startswith("macOS / ")}
    if set(macs) != {*ARM64, *INTEL} or any(macs[name]["conclusion"] != "success" for name in INTEL):
        return False
    missing = [macs[name] for name in ARM64 if macs[name]["conclusion"] != "success"]
    return bool(missing) and all(never_started(job, annotations) for job in missing)


def never_started(job, annotations):
    """Whether GitHub gave up on finding `job` a runner."""
    if job["status"] != "completed" or job["conclusion"] not in ("cancelled", "failure"):
        return False
    if job.get("steps") or job.get("runner_name"):
        return False
    return any(NO_RUNNER in message for message in annotations(job))


def api(path):
    done = subprocess.run(["gh", "api", path], check=True, capture_output=True, text=True, timeout=60)
    return json.loads(done.stdout)


def main():
    needs = json.loads(os.environ["CI_NEEDS"])
    errors = failures(needs)
    if errors and only_macos_failed(needs):
        repo, run = os.environ["GITHUB_REPOSITORY"], os.environ["GITHUB_RUN_ID"]
        try:
            jobs = api(f"repos/{repo}/actions/runs/{run}/jobs?filter=latest&per_page=100")["jobs"]
            missing = arm64_got_no_runner(jobs, lambda job: [
                note.get("message") or "" for note in api(f"repos/{repo}/check-runs/{job['id']}/annotations")])
        except (subprocess.SubprocessError, OSError, ValueError, KeyError, TypeError) as error:
            print(f"Couldn't ask GitHub why macOS didn't finish: {error}")
            missing = False
        if missing:
            print(f"::warning title=No macOS arm64 runner::{ONLY_INTEL}")
            if summary := os.environ.get("GITHUB_STEP_SUMMARY"):
                with open(summary, "a", encoding="utf-8") as file:
                    file.write(f"### Only the Intel Mac ran\n\n{ONLY_INTEL}\n")
            return
    if errors:
        raise SystemExit("CI gate failed:\n" + "\n".join(errors))
    print("All required checks succeeded; only unneeded platform builds were skipped.")


if __name__ == "__main__":
    main()
