# WO-18 review: History, Scratchpad, the Windows provider row

**Verdict: REVISE (one defect, macOS only).** Reviewed at merge `d250971` (`30ac456`, `8e0923e`, `47f5514`), CI
green at `95e3513` (macOS run 47615884286, Windows run 47615886346). Everything in the order passes on the pictures
except one thing: **on macOS the first-run History page's captures are 1000–2664 pt tall** instead of 540 / 660 /
1000. CI passed only because `check_snapshots.py` checks widths, not heights.

## R1: the macOS empty History inflates its height (must fix)

All 22 off-screen first-run History captures on both macOS architectures have the wrong height; 2.9.0 had none:

| Scenario | narrow (expect 540) | default (expect 660) | wide (expect 1000) |
|---|---:|---:|---:|
| en-light | 2056 | 2056 | 2056 |
| de-light | 2608 | 2608 | 2608 |
| fr-light | 2664 | 2664 | 2664 |
| zh-light | 1000 | 1000 | (1000, right by chance) |

Example: `snapshots-macos-arm64/de-light/narrow-de-history.png` is 860 × 2608, with the empty state centred around
y ≈ 1300 in a blank page. The seeded (dark) History pages, the live `en-light-live` capture (960 × 660) and every
Windows picture are the right size.

**Cause.** The new `emptyState` ends in `.fixedSize(horizontal: false, vertical: true).frame(maxWidth: 420)`. The
frame lets the stack go as narrow as it is offered, and `fixedSize` makes its height the text's ideal height at that
width, so SwiftUI reports a *minimum* height of the two lines wrapped a word or so per line. The height grows with the
language's text length (zh < en < de < fr), which fits. The snapshot host is an `NSHostingView` with the default
`sizingOptions`, which turn that minimum into the window's minimum content size, so `setContentSize` can't make the
window smaller. The real Settings window sets `sizingOptions = []` on its hosting controllers, which is why the live
capture looks right. But the view still claims a minimum height of about 2000 pt, which the pictures (the acceptance
record) show and which any host that honours SwiftUI's minimum will obey.

**Fix asked.**
1. Drop the `.fixedSize(horizontal: false, vertical: true)`. The empty state already sits in a
   `.frame(maxWidth: .infinity, maxHeight: .infinity)` and the texts wrap at 420 without it. If clipping shows up in
   `narrow-*`, give the stack a real lower width (`.frame(minWidth: 280, maxWidth: 420)`) rather than fixing its size.
2. Add a height check to `scripts/ci/check_snapshots.py`: every macOS `narrow-*` / `settings-*` / `wide-*` picture is
   540 / 660 / 1000 × scale (± 2 px), so a page that pushes its window open fails CI. Windows can keep its width-only
   rule (its window frame varies).

**Acceptance for the revision:** CI green with the new check; all `*-history.png` at their expected heights on both
macOS architectures; `en-light/settings-en-history.png` shows the same empty state as `en-light-live` today.

## Everything else: pass

| # | Check | Result |
|---|---|---|
| 1 | Windows provider tiles in one row, macOS order, last tile within 2 px of the key card | **Pass in all 16 step-2 pictures.** The new `TileRow : NonVirtualizingLayout` floors widths to physical pixels and gives the remainder to the last tiles; tiles span x 44–579, the key card's exact edges, at every language and theme. Finding 2 (the 2.9.0 regression) is closed. |
| 2 | History empty state: 40 pt symbol, `title2` title, the two lines, "Transcribe File…" button; storage and export hidden while empty | **Pass** on Windows (`win/en-light/settings-en-history.png`) and in the macOS live capture. Reuses the existing "Transcribe File…" string. |
| 3 | Toolbar order: Transcribe, export, storage (storage as a quiet borderless status) | **Pass** in the seeded pictures on both platforms. |
| 4 | Diff gap, display only | **Pass.** `gapAfter` / `GapAfter` insert an unstruck space after a removed run only when neither side has whitespace: "let's Let's" in `en-dark-live`. Copy and stored text are unchanged. |
| 5 | Scratchpad: strict, reading 15 with 6 pt line spacing, soft selection | **Pass.** 0 `.system(size:)` left; editor 15 on both platforms; the selected row is 226 light / 58 dark, like the sidebar. Rows stay reachable by keyboard (`.focusable()`, `.onMoveCommand`). |
| 6 | Dark onboarding wash 5 % over 180, no brown | **Pass.** macOS (41,37,30), Windows (43,39,32): R − B 11 on both, against (50,43,30) in 2.9.0. |
| 7 | Onboarding fields take the Home field look | **Pass.** |
| 8 | Strict tokens, 8 translations, prompts untouched | **Pass.** |

## Minor (optional, with the revision)

- **M1.** The gap rule also puts a space after a removed run between two CJK characters, where Chinese and Japanese
  use none. That is what my spec said; skipping the space when both neighbours are CJK would be better.
- **M2.** The Scratchpad's selected title is `Brand.ink`, a shade lighter than the other rows' `.primary` in dark.
  Barely visible; leave it or use `.primary`.

## Scores

Given now: E6 6.5 → 7.25 (the Windows row is whole again and the dark wash is warm, not brown) and I3 7.75 → 8.0
(same tile order and reading size on both platforms). Σ +1.125 + 0.75 = +1.875.
Held for R1: E7 6.25 → 7.0 (+0.75). History's empty state is the E7 change, and on macOS its pictures are wrong.
