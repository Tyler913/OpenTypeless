# Handoff: continuing the self-evolution loop

*Updated 2026-12-12 after round 7. Rounds 6 and 7 are merged on `claude/evolution-round-6` (PR #89), built green in CI on
both platforms, judged (Σ 694.625, 6.946; about 6.96 with the must-fixes, which landed in `d8087b9`) and bumped to
**2.14.0**. Next: merge PR #89 into `main`; the owner pushes the `2.14.0` tag.*

## The owner's feedback on 2.14.0 (Dec 13, round 8 input; record only until he says go)

1. **The sidebar flicker is not fixed.** Opening the main window from the menu bar still flickers the whole left
   sidebar (Search, Home, History, …), almost every time. WO-28's cause (the popover's fade and a key-window bounce)
   was wrong or incomplete: find the real cause, with evidence, before changing code.
2. **Home has too much text.** "speaking and waiting counted / vs. typing at {wpm} wpm" doesn't earn its place: the rule
   belongs in the help popover only.
3. **The Spend card leaves a large empty space** under "This month".
4. **Every page still doesn't look good** (General, Shortcut, Vocabulary & Style, Apps, Providers, Models, Home). The
   features are fine; round 8 is about visual quality and UI bugs, with much more effort than small polish. The Judge
   weights looks heavily, and Workers may redo page layouts. Still: Windows and macOS together; no feature or setting
   removed.

## Round 7 in one table (the owner's notes of Dec 12)

| Note | Order | What landed |
|---|---|---|
| Sidebar flickers when the window opens from the menu bar | WO-28 | The panel closes at once and Settings opens on the next run-loop turn, activated and made key once; equal state no longer re-published; `settings-open from=…` log line on both. Needs a person on a Mac to confirm. |
| Models page cluttered | WO-29 | One card per job; provider and model together; price as a caption; backups, offline and the model download folded into groups with a summary; every setting kept and searchable on both. |
| Time saved should count the whole wait | WO-30 | Busy time = recording + wait to delivery, kept per day as `busy`; saved = typing − busy; old days estimated; shared fixture. |
| Transcribe file multi-select | WO-28 | Already worked (pickers and drops); now reports how many dropped files were skipped. |
| Better-looking UI, Home open to a refresh | WO-31 | Calmer Home: quieter stats row, compact Spend, two-line caption for the new rule, stacks when narrow. |

Should-fix items from the review are in `reviews/round-7-review.md` for round 8.

---

## Earlier state (kept for history)

*Updated 2026-12-12 at the pause after 2.13.0, at the owner's request. Round 6 was planned and its three orders were
written, but nothing of round 6 is merged, built or judged.*

Read [README.md](README.md) first (the roles and the loop), then this page.

## Where things stand

**Released:** 2.12.0 (round 4, PR #87) and 2.13.0 (round 5, PR #88) are merged into `main` and tagged by the owner.

| Point | Σ | Score |
|---|---:|---:|
| 2.11.0 baseline (round 4 start) | 665.875 | 6.66 |
| Round 4 final, 2.12.0 | 676.25 | 6.76 |
| Round 5 final, 2.13.0 | 684.75 | 6.85 |
| Round 6 plan (expected, not reached) | 694.375 | 6.94 |

Details are in [scorecard.md](scorecard.md) ("Round 4 final", "Round 5 final", "Round 6 plan") and the reviews in
[reviews/](reviews/).

## Round 6: where it stopped

Plan: branch **`claude/evolution-round-6`** (plan commit `0078123`, then main merged in at `569b0ac`).
Orders and merge rules: [work-orders/INDEX.md](work-orders/INDEX.md), "Round 6".

Each order was done by a worker on its own branch, pushed and **not merged, not built in CI, not judged**:

| WO | Title | Branch, head | Worker's notes |
|---|---|---|---|
| WO-25 | Type and colour (CJK headings on Windows, opaque dark amber ramp, Windows keycap edge, Home strict) | `claude/wo-25`, `fa83e88` | All 3 local checks pass. Risks: a comma-separated FontFamily list set in code, `ContentControlThemeFontFamily` at runtime. |
| WO-26 | Settings frame finished (macOS title hairline, sidebar edges, search text colour, landing focus; Windows one-line results, no rebuild, no notch; live search/landing pictures) | `claude/wo-26`, `42fbaeb` | All 3 local checks pass. Risks: VoiceOver focus on a row container, the popup widening walk, `IsTextTrimmedChanged`. |
| WO-27 | Lists at a glance (shared RecentStamp rule and fixture, keycap room, Windows Scratchpad New Note row, History on the grid, small parity items) | `claude/wo-27`, `9de2ccd` | One planned local failure, `test_spacing_strict_files_are_marked`, until WO-25 and WO-26 are merged. |

Each worker's full report is `docs/evolution/reports/WO-2x-report.md` on its own branch.

## What the next session should do

1. Make a fresh worktree of `claude/evolution-round-6`, merge `claude/wo-25`, then `claude/wo-26`, then `claude/wo-27`
   (last). Run `python3 i18n/check.py`, `python3 scripts/ci/test_design_tokens.py` and
   `(cd scripts/ci && python3 -m unittest discover -p 'test_*.py')`; all must pass after the third merge.
2. Push, open a draft PR into `main`, get CI green on both architectures of both apps. CI pushes the pictures to the
   `ci-screenshots` branch (folder `pr-<n>`); judge from those, never from the workers' reports.
3. A fresh Judge reviews code and pictures, writes `reviews/WO-25..27-review.md` and "# Round 6 final" in the scorecard.
   Fix must-fixes, then decide the version with the owner's rule (bug fixes 2.x.1, bigger changes 2.(x+1).0; the plan
   suggests 2.13.1 because nothing is added or removed, 2.14.0 is also defensible).
4. Merge the PR. The tag push from this environment is refused (HTTP 403), so the owner pushes the tag; release.yml
   then drafts the release for the owner to publish.

## Owner proposals waiting (not ordered)

From the round 6 plan: provider marks instead of letter monograms (a brand decision), `opentypeless://settings/<page>`
links, a self-ticking Getting started checklist on Home, starting a dictation on Windows while the on-device model
downloads, moving the macOS event tap off the main thread once real stall data (`[perf]` lines in app.log) points there.

## Standing constraints

- macOS SwiftUI and Windows WinUI 3 change together and stay in sync.
- The HUD capsule's look is frozen; `hud-*` pictures must stay pixel-identical.
- PR #85 (AirPods warm mic) belongs to another task: don't touch it, `AudioRecorder*`, or SessionController.swift ~150–900.
- No feature is removed to raise a score; new features go to the owner as proposals.
- Commit often and keep these records current.

---

# Earlier handoff (round 2)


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

## Round 8 (2.14.1, Dec 13)

- Flicker: macOS sidebar alternated material and near-black because SwiftUI reset the table's highlight style on each
  update and `.none` makes NSTableView draw an opaque background; the probe now clears the table and scroll view
  backgrounds every time (8e87d70). Needs the owner's check on a Mac: `app.log` shows `sidebar-highlight reset`.
- WO-32: one row/card look (icon tiles, 12 radius cards, hairlines) on General and Shortcut, shared components.
- WO-33: Home says less (one-line header, hero without caption, Spend as three even rows with the month's split bar).
- WO-34 / WO-35: Vocabulary & Style, Apps, Providers, Models moved to the card look on both apps.
- Must-fixes after the pictures: Models' provider pop-up back over its model field (one line squeezed the title and held
  the macOS window past its minimum); macOS title row centred in the scroll content's width; Windows snapshot finds the
  Shortcut links' FoldGroup.
- Left for later: WO-34 asked for a SectionBody divider-inset hook in DesignSystem.cs (snippet editor line at 14/16);
  Home's HomeCard could become the shared Card; History not restyled this round.

## Round 9 (2.15.0, Dec 14–15) "Ember Stage"

- Flicker, second fix (WO-43): the CI burst (`--flicker`) shows no swings on the runner even on 2.14.1, so CI can't
  reproduce the owner's flicker. Theory: macOS 26's Liquid Glass sidebar panel changes material with key state and the
  content under it as the window opens from the menu-bar panel. The sidebar is now an opaque `surface.sidebar` split
  item (legacy mode keeps the glass), on top of the WO-36 activation and highlight fixes. Needs the owner's Mac. If it
  still flickers, next step: custom sidebar rows instead of `List`.
- WO-37 foundation, WO-38..42 redesign of every page on both apps, WO-44..49 fixes after the round-9b judges.
- Judge scores 2.14.1 → 9b → 9c (macOS/Windows) are in reviews/round-9b-judge-*.md and round-9c-judge-*.md; every
  module rose each time (e.g. Models 5.0/4.5 → 6.0/5.0 → 7.5/6.5, General 6.5/6.5 → 7.5/7.0 → 8.0/7.5). HUD pictures
  pixel-identical to main.
- Owner asked to release after 9c without another fix loop. The 9c must-fixes (truncation in de/fr, Windows dark
  sidebar glyphs, macOS Apps picker widths, Models fallbacks chip, seeded History timing for pictures) are the starting
  list for round 10.

## Round 10 (2.15.1): keep the 2.15.0 look, fix the freeze, heatmap up, a real log

- Dec 19: Tyler preferred the 2.15.0 design to every mockup (A–F on the design canvas), so the redesign is dropped.
- Home: the activity grid moved from the page's end to right under the stat tiles (both apps), so it shows without
  scrolling at the default window size.
- Freeze: a live `sample` of a hung 2.15.0 showed the main thread stuck for good in `AVAudioEngine.inputNode` during
  `startRecording` (AVFAudio polling CoreAudio for sub-devices, coreaudiod at 65% CPU, the engine's configuration handler
  waiting on its lock). macOS `AudioRecorder` now does every engine call on its own serial queue with a 4 s start and
  1.5 s stop limit, gives up a stuck queue, and fails the start with a message (the Windows recorder already worked this
  way). PR #85 (warm-mic backoff) is still open and touches the same files; it predates this cause.
- Log: daily `logs/app-YYYY-MM-DD.log` kept 7 days (5 MB a day), a hang watch that writes while the main thread is
  still stuck (2/10/30 s, then every minute) with the step it was in (`AppLog.step`/`during`), a "last responsive"
  heartbeat for the unclean-exit line, and new events: hotkey, paste, network requests, sleep/wake, audio devices,
  microphone open times. macOS event-tap health check every 3 s; Windows hook heals a stuck key-down and re-hooks on
  resume/unlock.
- Not done: the macOS event tap still runs on the main run loop (moving it to its own thread is the next step if lag
  remains).

## Round 11 (2.16.0): quiet-sheet settings pages

- Dec 19: Tyler pushed 2.15.1 and asked for a new round: compare similar apps, and restyle the settings pages after the
  General mockup he liked (option F, `docs/evolution/research/round11-general-liked.png`). Home and the sidebar stay.
- Research: `docs/evolution/research/round11-competitors.md` (Typeless, Typeoff, Wispr Flow, Superwhisper, VoiceInk…).
  Brief: `docs/evolution/research/design-direction-round11.md`.
- Built: `Sheet` tokens on both apps (page, hairline, text, control fill, calm green accent), flat CardSection/CardRow,
  `SheetColumns` (two columns from 860 pt content, About last in one column), `SheetSegmented`, the 24 pt plain title,
  one left edge for every page at every width. Pages: General (two columns), Shortcut (two columns, Common keys row),
  Vocabulary & Style (two columns, strength with before/after sample), Apps (profile rows folding open), Providers
  (rows with inline key, local section), Models (one column, chosen model + More options per step), History (flat list
  grouped by day, one edge).
- Judges: 11a (General 8.5, Models 8.0, Apps 8.0, Shortcut 8.0, Style 7.5, Providers 7.5, History 7.0 on macOS) → fixes →
  11b (General 9.0, Models 8.5, Apps 8.5, Shortcut 8.5, Providers 8.5, Style 8.0, History 7.5). Reviews:
  `docs/evolution/reviews/round-11a-*`, `round-11b-*`. The last five 11b must-fixes are in the release commit.
- Every page is pictured wide off screen now (`wide-*`). Models dropped its `bottom-*` picture (it fits one screen).
- Open for the owner: the default window (960 × 660) shows General in one column; Home keeps its own canvas colour; the
  sidebar's colour glyphs vs the mockup's monochrome ones.

## Round 12 (3.0.0): panels, two columns everywhere, real logos

- Dec 19: Tyler found the 2.16.0 settings window too small-type and machine-made, and asked for a redesign on both
  apps at once (every UI and feature change lands on macOS and Windows together).
- Sheet look: each section is a white rounded panel (`sheet.panel`, `sheet.panelBorder`, radius 12, inset 16) on a
  warmer page; row titles 14 pt (`text.rowTitle`), 28 pt page titles, semibold section labels, 36 × 20 switches,
  28 pt controls.
- Layout: the window opens at 1180 × 760 (clamped to the screen) so General shows two columns; one column is centred
  at 680 pt wide instead of hugging the left edge. Apps (profiles | recommended), Providers (yours + local | add) and
  Models (speech | clean-up, spend limit last) gain two columns. Home puts the stat tiles and the Activity heatmap on
  one row at 1 : 1.618 (stacked under 720 pt; the tiles fold to a 2 × 2 grid under 480 pt).
- About moved from General to the sidebar foot, under the status chip: version line, then GitHub / releases / report
  an issue buttons.
- Logos: `scripts/make_logos.py` turns LobeHub's MIT icons into `macos/Resources/Logos/*.pdf` and
  `windows/.../Assets/Logos/*.png`. Providers show their company's mark; models show their maker's mark from the model
  name (`ModelLogo` in both TypelessCores, cases in `testdata/logo-cases.json`), so "claude-…" served by any provider
  shows Anthropic.
- App icon: the mark on a warm charcoal tile with a top-lit white hairline (`scripts/make_icon.py`), the in-app
  `AppTile` to match.

## 3.0.1: clean-up pass

- Dec 19: Tyler asked for a pass over both apps for redundant code and logic, keeping every feature, plus any bugs found.
- Dead code: a scan for declarations named nowhere else (comments ignored) on both platforms; 30-odd removed (the
  picture picker, StatusPill, round 9's onboarding letter marks, unused UiLines strings, Win32 imports…) and 8 orphaned
  strings. Kept on purpose: the HUD palette (`HudColors`/`HUDColors`) is unused by both capsules now, but
  `test_design_tokens.py` pins it as a required token set ("never fewer"); it's the owner's call to drop it there.
- Legacy paths: macOS `PageScaffold`'s grouped-`Form` branch, `FormScrollProbe` and `inSettingsForm` were unreachable
  since round 11 made every settings page a sheet; round 9's masthead (and Windows' 52 pt `HueTile`) hadn't been drawn
  since then either. The page description it carried is now each title's VoiceOver hint / Narrator help text, on both.
- Duplication: a copy-paste scan (runs of 5+ code lines) found little; the one real copy, the clean-up strength's line,
  help and sample, is now `StrengthText` on each platform (macOS Models struck words now take `Sheet.secondary`, as the
  other three places did).
- Checked and left alone: the cores' constants agree across all 62 Swift/C# file pairs; the CI runs' app logs show no
  hangs or errors; the Windows `async void` handlers already guard their failures.
