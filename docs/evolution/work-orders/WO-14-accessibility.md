# WO-14: Accessibility follow-ups, History's type, and the panel's live states in CI

*Judge, 2026-12-05. Round 2, batch 2 (after WO-11 and WO-12; in parallel with WO-13). Main dimensions: F2
Accessibility (4.75, or 5.0 after WO-11), E5 Menu-bar panel (6.0), E7 History (5.75, or 6.25 after WO-11). One Worker,
both platforms.*

## Why

Round 1 left these follow-ups in the reviews, and they are the cheapest F2 gains left:
- **Windows onboarding provider tiles are `ToggleButton`s** (`OnboardingWindow.cs:568-607`): Narrator says "toggle
  button, on", and the arrow keys don't move between the five tiles. One-of-five is a selection (WO-07 review, round-2
  note; macOS already uses `.isSelected`).
- **"What clean-up changed" is visual only** (WO-08 review): VoiceOver and Narrator read the Changes text with the
  removed words in it and no sign of what was removed or added.
- **The activity grid is invisible to screen readers**: on macOS its legend is hidden and the squares have no label;
  on Windows the legend is `Raw` (`HomePage.cs:798`) and the squares are unnamed. A screen-reader user gets nothing
  from Home's main chart.
- **History's type**: 24 raw font sizes in `HistoryPage.swift` (11.5 pt among them) and 10 in `HistoryPage.cs`; the
  file isn't strict (WO-08 review: "History files are not strict").
- **The panel's recording and processing states have never been seen in CI** (WO-06 review, (d)): E5 holds back 0.5
  until they are.

## What "done" looks like

1. **Windows provider tiles as a selection.** The same look (card fill, ink ring when chosen, no accent slab), but the
   semantics of a single-choice group: arrow keys move the choice, Tab enters and leaves the group once, and Narrator
   says "OpenRouter, Recommended, selected, 1 of 5". Use `RadioButtons` with a re-templated item, or a `ListView` with
   `SelectionMode.Single` and a horizontal panel; not five `ToggleButton`s. macOS: check that the tiles are one
   group with `.isSelected` and say so (no change expected).
2. **Changes with words for the ear**, both platforms. A pure function in `TypelessCore`
   (`CleanupDiff.spokenSummary` / `SpokenSummary`, extending the WO-08 files, with cases appended to
   `testdata/cleanup-diff-cases.json`) turns a diff into one accessible string: the cleaned text, then
   "Removed: um, Thursday, no, uh. Added: Let's." (translated), capped like the caption. The Changes view gets it as
   its accessible label (macOS `accessibilityLabel` on the combined element; Windows `AutomationProperties.Name`), and
   the strike-through runs stay visual. The caption ("Removed 4 words") stays as it is.
3. **The activity grid as one element with a summary**, both: "Activity, last 22 weeks: 141 dictations on 63 days;
   most on Tuesday" (the numbers from the ledger; a core function with a fixture if it computes anything beyond sums),
   with the squares hidden from the accessibility tree and the hover bubble unchanged. Keyboard users get the same
   summary through the card's "?" if there is no other focusable element.
4. **History strict**: `// design-tokens: strict` on `HistoryPage.swift` and `HistoryPage.cs`; every raw size becomes
   a `TextStyle` / `TextRole`; nothing under 11 pt / 12 px. Keep the reading size WO-08 set.
5. **Panel states in CI**: `popover-{lang}-recording.png` and `popover-{lang}-processing.png`, both platforms, rendered
   with reduced motion forced so they are still frames (amber bars at rest; the crimson ring at a fixed angle). Add the
   names to `inventory()` in `check_snapshots.py` and `test_checks.py`, after `popover-{lang}.png`.

## Files owned

`windows/src/OpenTypeless/UI/OnboardingWindow.cs` (`ProviderTile` and the tile row only); `macos/Sources/TypelessCore/
CleanupDiff.swift`, `windows/src/TypelessCore/CleanupDiff.cs`, `testdata/cleanup-diff-cases.json` (append), the
`CleanupDiffTests` files; `macos/Sources/OpenTypeless/HistoryPage.swift`, `windows/src/OpenTypeless/UI/Pages/
HistoryPage.cs`; `HomePage.swift` and `HomePage.cs` (**only** the `ActivityHeatmap` accessibility lines); `UISnapshots.
{swift,cs}` (the two popover states only); `MenuPopover.swift` / `PopoverWindow.cs` only if a state can't be forced
from outside (a snapshot-only initialiser, no behaviour change); `scripts/ci/check_snapshots.py`, `test_checks.py`;
`i18n/strings.json` (append). **Not** the settings pages (WO-13).

## Plan

1. `git merge --ff-only claude/evolution-round-2` (with WO-11 and WO-12 merged). Read this order, WO-06/07/08's reviews
   and WO-11's report (History's new layout).
2. Core function and fixture (2, and 3 if needed), then the views, then History strict, then the tiles, then the
   snapshots.
3. Checks: `cd macos && swift build && swift test`; `python3 scripts/ci/test_design_tokens.py`; `python3 i18n/check.py`;
   `scripts/ci` tests; `dotnet test` where you have .NET. **Never run the app or `build-app.sh`.**
4. Report: `docs/evolution/reports/WO-14-report.md`, with the exact strings VoiceOver and Narrator should now speak
   for each changed element, so the owner can check them in one sitting.

## Acceptance (the Judge checks)

1. CI green; the cleanup-diff fixture passes on both platforms with identical output; the token lint passes with
   History strict.
2. Code: the Windows tiles expose `SelectionItem` (a `RadioButtons` / `ListView` item), arrow keys move the choice,
   and the look matches `onboarding-*-2.png` before the change (ring, no slab; sampled: no accent-fill pixel).
3. Code: the Changes view's accessible label is the spoken summary; the heatmap is one accessible element with the
   summary and no unlabelled children.
4. Snapshots: `popover-{en,zh,de,fr}-{recording,processing}.png` on both platforms show amber bars and the crimson
   ring as WO-06 specified; x64 and arm64 identical; no system-blue pixel.
5. `settings-*-history.png` unchanged in layout apart from the type tokens (compare with the WO-11 run).

## Expected score moves

F2 5.0 → 5.75 (a selection control, words for the diff and the chart, no sub-11 text in History). E5 6.0 → 6.5 (the
held-back half, once the states are seen). E7 6.25 → 6.5 (History on tokens). About **+0.04** overall. The manual
VoiceOver / Narrator pass (WO-04's, still open) remains the owner's; it decides whether F2 can go above 6.
