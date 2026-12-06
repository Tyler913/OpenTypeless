# WO-18 review: History, Scratchpad, the Windows provider row

**Verdict: ACCEPT (revision 1).** Final verdict at `444abbe` (PR #84, version 2.10.0), revision commit `d0288e8`
(`git diff da933d0 444abbe`; `db6c780` in that range is only the version bump). PR CI run 47618995207 is green,
including the new macOS height check. R1 is fixed and both optional notes are done; see "Revision 1" at the end.

The first review, kept below, was at merge `d250971` (`30ac456`, `8e0923e`, `47f5514`), CI green at `95e3513`
(macOS run 47615884286, Windows run 47615886346). Everything passed on the pictures except one thing: **on macOS the
first-run History page's captures were 1000–2664 pt tall** instead of 540 / 660 / 1000. CI passed only because
`check_snapshots.py` checked widths, not heights.

## R1: the macOS empty History inflates its height (fixed in revision 1)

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

Given at the first review: E6 6.5 → 7.25 (the Windows row is whole again and the dark wash is warm, not brown) and I3 7.75 → 8.0
(same tile order and reading size on both platforms). Σ +1.125 + 0.75 = +1.875.
Held for R1: E7 6.25 → 7.0 (+0.75). History's empty state is the E7 change, and on macOS its pictures are wrong.

Given at revision 1: E7 6.25 → 7.0 (+0.75). History's first run now has a title, its action and no "Zero KB", at the
right size on every platform.

## Revision 1 (`d0288e8`, merged in `444abbe`)

| Item | Result |
|---|---|
| R1 fix | **Pass.** `emptyState` ends in `.frame(minWidth: 280, maxWidth: 420)`; the `fixedSize` is gone. I measured all 340 macOS `settings-*` / `narrow-*` / `wide-*` pictures in the PR #84 artifacts (both architectures): every one is 960 × 660, 860 × 540 or 1600 × 1000, 0 off. On a contact sheet `en-light/settings-en-history.png`, `de-light/narrow-de-history.png` (the longest text, wrapped in two lines, not clipped) and `en-light-live/settings-en-history.png` show the same centred empty state. |
| Height check | **Pass.** `height_errors` in `check_snapshots.py` holds macOS Settings pictures to 660 / 540 / 1000 × scale (± 2 px), read against the page's own default-size scale; Windows is left out (its frame and work area vary), as asked. `test_a_mac_page_that_pushes_its_window_taller_fails` covers it. I ran the CI suite locally (`unittest discover -s scripts/ci -p 'test_*.py'`): 66 tests OK. The process tests now write quarter-scale pictures to stay fast; that only touches test fixtures. |
| M1, CJK gap | **Pass.** Both platforms skip the space when the scalars on both sides are Han, kana, CJK punctuation (U+3000–303F) or full-width forms (U+FF00–FFEF), reusing `WordCount`'s CJK test. Hangul isn't in that set, so Korean, which spaces its words, keeps the gap. Windows decodes runes, so a surrogate pair (Extension B) is read whole. DESIGN.md says the same. |
| M2, Scratchpad title | **Pass.** The selected title is `.primary` like the other rows; DESIGN.md now says "in the text colour". |
| Rest of WO-18 | **Unchanged and still passing.** The revision doesn't touch the onboarding, the toolbar or the Scratchpad layout; the version bump (`build-app.sh`, `Directory.Build.props`) reads 2.10.0 on both platforms. |

**Not a defect:** with History empty, "Transcribe File…" appears in the toolbar and in the empty state. That is what
the order asked for (the toolbar keeps its action; the empty state gets one) and matches macOS's own empty pages.

