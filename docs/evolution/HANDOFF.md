# Handoff: continuing the self-evolution loop

*Updated 2026-12-05 by the Judge at the close of round 2. Everything is on branch **`claude/evolution-round-2`**
(head `840a796`). Nothing from round 2 is on `main` yet.*

Read [README.md](README.md) first (the roles and the loop), then this page.

## Where things stand

**Score: 6.57 / 10**, shown as 6.6 ([scorecard.md](scorecard.md), "Round 2 final"). The history so far:

| Point | Score |
|---|---:|
| Round 0 | 5.8 |
| Round 1 final | 6.375 |
| Round 2 baseline, re-scored for window sizes | 6.349 |
| Round 2 final | 6.571 |

Round 2's orders are WO-11 to WO-15 ([work-orders/INDEX.md](work-orders/INDEX.md)). All are accepted and merged.

| WO | Title | Verdict | Review |
|---|---|---|---|
| WO-11 | Every page at every window size | Accepted after one revision (`a8f151b`) | [reviews/WO-11-review.md](reviews/WO-11-review.md) |
| WO-12 | Local log, unclean-exit marker, Copy diagnostics | Accepted (fix `ab5269c`) | [reviews/WO-12-review.md](reviews/WO-12-review.md) |
| WO-13 | Settings pages pass (chips, strict tokens, numeric parity) | Accepted; processing-colour follow-up applied in `daf4a92` | [reviews/WO-13-review.md](reviews/WO-13-review.md) |
| WO-14 | Accessibility follow-ups, History on tokens, panel states | Accepted after one revision (`f1791c4`) | [reviews/WO-14-review.md](reviews/WO-14-review.md) |
| WO-15 | README pictures from CI, FAQ | Accepted | [reviews/WO-15-review.md](reviews/WO-15-review.md) |

**Last CI.** On `f1791c4`, macOS 47522732052 and Windows 47522734191 are green; the Windows run needed a second attempt.
`840a796` changes only `scripts/ci/fake_provider.py`: it stops a shutdown-time traceback from failing an arm64
dictation that has passed.

**One follow-up is still open.** In `windows/src/OpenTypeless/UI/OnboardingWindow.cs:471`, drop the `Math.Floor`, so the
provider tiles fill their row exactly. They are 4 px short now. Run Windows CI once with this change.

## What round 3 should start with

The candidate list is in [work-orders/INDEX.md](work-orders/INDEX.md), "Round 3 candidates". In order:

1. **Merge round 2 into `main`** through a pull request. Run CI on it and cut a release, so that users get round 2.
2. **The Judge re-scores at the release.** Then it writes round 3's orders, at most 6, in batches of at most 3, each
   owning its own files.
3. **Start with:**
   - B5/B6: move the macOS Accessibility probes off the main thread (A1).
   - The snapshot gaps:
     - a scrolled General capture, so the Diagnostics row and footer can be seen;
     - CJK terms in the zh vocabulary sample;
     - a wide Vocabulary capture.
   - The Windows on-device first run (G1).
4. `opentypeless://` links and a dictation CLI (D1). Each needs the owner's view on what may be triggered from outside,
   and Windows needs the protocol registered in the installer.

## Owner actions (not work orders)

1. **WinGet.** Give `WINGET_TOKEN` the `workflow` scope and re-run the publish job.
2. **Notarisation, Windows signing and signed updates** (an offline Ed25519 key). G2, with weight 6, is the largest gain
   left on the board.
3. **The Keychain decision (H2).** Should macOS keys move back into the Keychain now that the release certificate is
   stable? Doing so costs one password prompt at migration, and every ad hoc build would prompt.
4. **One sitting with VoiceOver and Narrator.** Use the strings in `reports/WO-14-report.md`, "What a person should
   hear". F2 can't go above 6 without it.
5. **One live look at window sizes.** Drag the Settings window from its minimum to full screen on each platform.
6. **The launch (K1):** a post, a listing, a demo video.

## Commands

```bash
B=claude/evolution-round-2
# Start a build of the branch (each workflow renders every UI page to PNG, at three sizes, and uploads them)
gh api -X POST repos/Tyler913/OpenTypeless/actions/workflows/macos.yml/dispatches -f ref=$B
gh api -X POST repos/Tyler913/OpenTypeless/actions/workflows/windows.yml/dispatches -f ref=$B
gh api "repos/Tyler913/OpenTypeless/actions/runs?branch=$B&per_page=4" \
  --jq '.workflow_runs[] | [.id,.name,.status,.conclusion,.head_sha[0:7]] | @tsv'
# Snapshots of a run, into a fresh folder
gh run download <run-id> -n snapshots-macos-arm64 -D <dir>/mac
gh run download <run-id> -n snapshots-windows-x64 -D <dir>/win
# README pictures from those two folders (deterministic; see docs/DEVELOPMENT.md)
python3 scripts/readme_images.py <dir>/mac <dir>/win docs/images
# Local checks (Swift on a Mac; .NET only on Linux or in CI)
(cd macos && swift build && swift test)
python3 i18n/check.py
python3 scripts/ci/test_design_tokens.py
(cd scripts/ci && python3 -m unittest discover -p 'test_*.py')
dotnet test windows/tests/TypelessCore.Tests --nologo
```

## Lessons from rounds 1 and 2

- **Judge the windows at every size.** A check written for one window size passed a layout fault the owner found in
  minutes; WO-11 fixed the suite, not just the fault. Pixel measurements against fixed targets (edges, gaps, colours)
  caught both round-2 revisions. Write such targets into the orders.
- **Watch for Windows lightweight styling.** Resources set on a control don't reach a template's non-`FrameworkElement`
  parts, such as an `ItemsRepeater` layout. Put them in `App.xaml`.
- **Batches of disjoint files made merges trivial.** The one shared file, `strings.json`, merges as the union. Never
  hand-merge `TranslationsJSON.swift`; regenerate it with `check.py`.
- **Ask Workers to name their compile risks.** With no .NET on the Mac, Windows is verified by CI only, and Workers'
  "compile risks" lists made the review faster.
- **Budget the usage.** One Judge kept alive across a round, two or three Workers at a time, fits a Pro plan's
  allowance. A macOS build takes 25–40 minutes: start one per batch.
- **Workers should commit after each platform.** Worktrees made by the Agent tool may start from `main`, so Workers
  must run `git merge --ff-only claude/evolution-round-2` first.
