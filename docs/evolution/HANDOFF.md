# Handoff: continuing the self-evolution loop

*Written 2026-12-03 by the orchestrator of the first session, which stopped to save its usage allowance. Everything
below is on branch `claude/sleepy-hawking-y2phfy`; nothing is on `main` and no pull request exists.*

Read [README.md](README.md) first (the roles and the loop), then this page.

## Where things stand

Baseline score **5.8 / 10** ([scorecard.md](scorecard.md)). Round 1 has eight work orders
([work-orders/INDEX.md](work-orders/INDEX.md)).

| WO | Title | State | Evidence |
|---|---|---|---|
| WO-01 | Truthful UI snapshots | **Accepted** | [reviews/WO-01-review.md](reviews/WO-01-review.md) |
| WO-02 | Confirmed bugs (paste last, Esc accounting, stuck runs, retry, updater, History IDs) | Revised once; **accept pending CI**. CI has since passed: needs the Judge's final word | [reviews/WO-02-review.md](reviews/WO-02-review.md) |
| WO-03 | Design tokens, "Ink & Ember" identity | Code review passed; **accept pending snapshots**. CI has since passed: needs the Judge's snapshot checks | [reviews/WO-03-review.md](reviews/WO-03-review.md) ("Pending snapshots") |
| WO-04 | HUD capsule, announcements, Reduce Motion | **Not started** (no code yet) | [work-orders/WO-04-hud-capsule.md](work-orders/WO-04-hud-capsule.md) |
| WO-05 | Home | **Not started** | [work-orders/WO-05-home.md](work-orders/WO-05-home.md) |
| WO-06 | Menu-bar panel / tray flyout | **Not started** | [work-orders/WO-06-menu-bar-panel.md](work-orders/WO-06-menu-bar-panel.md) |
| WO-07 | Onboarding | **Not started** | [work-orders/WO-07-onboarding.md](work-orders/WO-07-onboarding.md) |
| WO-08 | "What clean-up changed" in History | **Not started** | [work-orders/WO-08-cleanup-diff.md](work-orders/WO-08-cleanup-diff.md) |

All of WO-01, WO-02 (with its revision) and WO-03 are merged into the branch.

**CI for the merged phase A** (head `3728125`, started by hand with `workflow_dispatch`):

- macOS build: green on arm64 and x64. "Test run with 490 tests in 55 suites passed"; the log has
  "▸ Compiled the asset catalog: Contents/Resources/Assets.car, accent colour AccentColor".
- Windows build: green on x64 and arm64.
- Run IDs: macOS `46980646493`, Windows `46980651579`. The baseline (main before this work): CI run `43755408384`.
- On Linux: `dotnet test windows/tests/TypelessCore.Tests` 535 passed / 6 skipped (523 at the start);
  `python3 i18n/check.py` 0 problems; `scripts/ci` unit tests and `scripts/ci/test_design_tokens.py` pass.

## What to do next

1. **Judge: final verdicts on WO-02 and WO-03.** Download the snapshots of runs `46980646493` / `46980651579` (and
   the baseline `43755408384`, and WO-01's own runs `46977727298` / `46977731857`), run the blocking checks listed in
   WO-03's review, and confirm WO-02's CI conditions. Update both reviews and the scorecard's score history.
2. **Phase B: WO-04 to WO-08**, in parallel or a couple at a time, each in its own git worktree from the branch head.
   Every phase-B Worker must read the **"Binding note for phase B: nothing white on the accent"** in
   [reviews/WO-03-review.md](reviews/WO-03-review.md): dark-mode ink is near-white, so white glyphs on the accent
   vanish, and the Judge will reject any order that leaves one of its own rows unfixed.
3. Merge each Worker's branch, run the Linux checks, push, dispatch the macOS and Windows workflows on the branch,
   download the snapshots, and hand the report, diff and PNGs to the Judge. REVISE goes back to the same Worker.
4. When round 1 is done, the Judge re-scores everything and writes round 2's work orders (it already noted
   follow-ups in the reviews), and the loop goes on.

## Commands

```bash
# Start a build of the branch (each workflow renders every UI page to PNG and uploads it as an artifact)
gh api -X POST repos/Tyler913/OpenTypeless/actions/workflows/macos.yml/dispatches -f ref=claude/sleepy-hawking-y2phfy
gh api -X POST repos/Tyler913/OpenTypeless/actions/workflows/windows.yml/dispatches -f ref=claude/sleepy-hawking-y2phfy

# See how they're doing
gh api 'repos/Tyler913/OpenTypeless/actions/runs?branch=claude/sleepy-hawking-y2phfy&per_page=4' \
  --jq '.workflow_runs[] | [.id,.name,.status,.conclusion,.head_sha[0:7]] | @tsv'

# Download a run's snapshot artifacts (snapshots-macos-arm64 also has en-*-live on-screen captures and contact sheets)
RUN=46980646493; OUT=snapshots-$RUN; mkdir -p $OUT
gh api "repos/Tyler913/OpenTypeless/actions/runs/$RUN/artifacts" --jq '.artifacts[] | select(.name|test("snapshots")) | [.id,.name] | @tsv' |
  while read id name; do gh api repos/Tyler913/OpenTypeless/actions/artifacts/$id/zip > $OUT/$name.zip && unzip -q -o $OUT/$name.zip -d $OUT/$name; done

# Local checks (Linux has .NET; Swift and WinUI only build in CI)
dotnet test windows/tests/TypelessCore.Tests --nologo
python3 i18n/check.py
(cd scripts/ci && python3 -m unittest discover -p 'test_*.py')
python3 scripts/ci/test_design_tokens.py
```

## Prompt to start a new orchestrator session

Paste this into a new Claude Code session on this repository:

> Continue the self-evolution experiment in this repository. Check out `claude/sleepy-hawking-y2phfy`, read
> `docs/evolution/README.md` and `docs/evolution/HANDOFF.md`, and pick up from "What to do next". You are the
> orchestrator: use sub-agents for the roles. One Judge agent, kept alive across the round via messages, does the
> final verdicts on WO-02 and WO-03 and then reviews each phase-B work order. Worker agents implement WO-04 to WO-08,
> each in its own git worktree. Worker prompts must tell them to: read their work order, INDEX.md, WO-03's report and
> review (the binding note); stay inside their owned files; use the WO-03 tokens; add all 8 translations for new
> strings; run the Linux checks; write `docs/evolution/reports/WO-NN-report.md`; and commit early. You merge, push,
> start the macOS and Windows workflows, download the snapshot artifacts for the Judge, and send REVISE findings back
> to the same Worker. A red CI build is a rejected work order. Commit the agents' documents as they arrive.

## Lessons from the first session

- Each Worker or the Judge reads a lot (100–450k tokens per run). Six Opus agents in parallel used up a Pro plan's
  5-hour allowance within one phase. On a smaller plan, run two Workers at a time.
- Worktrees made by the Agent tool may start from `main`: have Workers run
  `git merge --ff-only claude/sleepy-hawking-y2phfy` first.
- Uncommitted work in a worktree can be lost when the session restarts: Workers should commit after each platform.
- A macOS build takes 25–40 minutes; start it once per batch of merges, not per commit, and cancel a superseded run.
- Pushing to this branch needs write access to the repository; without it, fork the repository and work on the fork.
