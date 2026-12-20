# WO-93 report (branch `claude/wo-93`)

*Worker, 2026-12-20. From `../work-orders/round-16.md` (WO-93) and `../reviews/round-15a-judge.md` (SF-2, SF-3,
SF-10). The cores are tested on Linux. Swift can't build here, so CI is the evidence for macOS. The Windows app's C# was
type-checked on Linux with the real `OpenTypeless.csproj` (`-t:Compile`, XAML compiler stubbed, a scratch targets file
in /tmp that isn't committed): 0 errors. Not touched: `Prompts.swift` / `Prompts.cs`, `AudioRecorder*`,
`readme_images.py`, the HUD, and WO-94's files (snippet expansion, `StylePage`s, `SessionController`s).*

## What changed

**Core (`CleanupDiff.swift` / `CleanupDiff.cs`, both suites)**
- `stepTarget(items, current:, delta:, shown:)` / `StepTarget` decides where Previous / Next and `[` / `]` go:
  - From the block at hand, it goes to the changed block before or after, and stops at both ends.
  - With nothing at hand, Next goes to the first changed block. Previous goes to the last changed block **among the
    shown ones** (SF-10), so `[` no longer opens every changed block.
- `changedShown(items, goingTo:, from:)` / `ChangedShown`: when a go lands past the shown blocks, the next 40 open, as
  Show more does. Before, exactly up to the target opened.
- `changedPosition(items, of:)` / `ChangedPosition` gives the bar's "2" in "2 of 5".
- `nearestChanged(items, frames:, viewport:, atEnd:)` / `NearestChanged` picks the block at hand while scrolling:
  - Of the changed blocks on screen, it picks the one nearest the middle of the detail. A tie goes to the earlier one.
  - When the detail is scrolled to its end, it picks the last one on screen. The last block can't reach the middle
    there, and this is what makes `history-long-end` read "5 of 5".
- New `testdata/diff-navigation-cases.json` has 3 cases and 40 checks, run by the new `DiffNavigationTests`
  (Swift and C#). The checks cover:
  - each step at both ends, `[` with 4 of 7 blocks shown, and nothing changed;
  - 100 changed blocks with 40 shown, where `[` goes to the 40th;
  - the 41st block opening 40 more;
  - nearest blocks: across the middle, a tie, at the end, nothing on screen, and only changed blocks counted.

**macOS (`HistoryPage.swift`)**
- New `ChangeNavigation` (an `ObservableObject`, one per detail) keeps the place:
  - `count` is set while a long comparison shows. `current` is the block gone to last, or the nearest block while
    scrolling. `step` is the comparison's Previous / Next.
  - After a go, scrolling is ignored for 0.6 s (0.1 s with Reduce Motion or in snapshots), so the go's own scroll
    doesn't move it.
- The block frames for this:
  - Each changed block reports its frame in the detail scroll view's named coordinate space (`onGeometryChange`).
  - The scroll view reports its height and whether it's at its end (`onScrollGeometryChange`).
  - The frames are stored unpublished. Only a change of `current` redraws, and only the bar, because
    `LongCleanupChanges` holds the object without observing it.
- The floating action bar starts with `ChangeNavigationItems` while a long comparison shows:
  - ‹, "2 of 5" ("– of 5" before any), ›, then a divider before Copy.
  - Each arrow is off at its end. Tooltips: "Previous change ([)" / "Next change (])".
  - VoiceOver hears "Changed paragraph 2 of 5", or "5 changed paragraphs" before any.
  - Copy and Re-transcribe's `ViewThatFits` gets the room that's left.
- The summary line is alone at the top and wraps. Its Previous · Next are gone.

**Windows (`HistoryPage.cs`)**
- The same `ChangeNavigation` as a nested class:
  - It watches the detail's `ScrollViewer` (`ViewChanged`, `SizeChanged`) and measures the shown changed `Border`s
    with `TransformToVisual`.
  - `End` only clears for its own owner, because a rebuilt view's Loaded can come before the old one's Unloaded.
- The bar gets ‹ "2 of 5" › and a divider. The arrows are Segoe Fluent glyphs (E76B / E76C), because the app's icon
  font has no left chevron.
- The room for labels now counts the new items. The size handler's code moved into `FitBar()`, which also runs when
  the place changes.
- SF-3: the summary is a wrapping `TextBlock` on its own. The horizontal `StackPanel` with the buttons is gone.

**Strings**
- 3 new keys, each with 8 translations: "Changed paragraph {0} of {1}", "{0} changed paragraphs" and "1 changed
  paragraph".
- These are reused: "{0} of {1}", "Previous", "Next", "Previous change ([)" and "Next change (])".
- `TranslationsJSON.swift` is regenerated.

**Pictures**
- `history-long-end-en.png` (both apps) now shows the bar with "5 of 5", and Next off.
- New `narrow-de-history-long.png`, taken in the en-light-used run on both apps (macOS
  `captureHistoryLongNarrow`, Windows `CaptureHistoryLongNarrow`), after `history-deleted`:
  - The app is switched to German, put back afterwards.
  - The window is at its minimum, on the long dictation.
  - A new `historySummary` / `HistorySummary` flag scrolls the comparison's summary to the top.
- `check_snapshots.py` expects the new picture and holds it to `narrow-en-history`'s size. `test_checks.py` covers
  both (order, set, wrong size).

## Tests
- `dotnet test windows/tests/TypelessCore.Tests --nologo`: 705 passed, 9 skipped, 0 failed.
- `python3 i18n/check.py`: 997 strings, 0 problems.
- `python3 scripts/ci/test_design_tokens.py`: OK.
- `(cd scripts/ci && python3 -m unittest discover -p 'test_*.py')`: 128 tests OK.
- Windows app C# type-check, as above: build succeeded.

## Risks
- **"5 of 5" in the macOS end picture** depends on `onScrollGeometryChange` / `onGeometryChange` firing after the
  snapshot tool scrolls the clip view (`setBoundsOrigin`). If they don't fire, the bar shows the place from before the
  scroll, or "– of 5".
- **The count is in changed blocks.** A paragraph of more than 8 sentences can make more than one changed block. The
  bar then counts blocks, which is what Previous / Next step through. In the sample, 5 blocks are the 5 paragraphs.
- **New cut lines.** The new German picture has no baseline, so the WO-91 gate doesn't compare it on this run. The
  History list's previews are already tagged expected in every other History picture. At the minimum, the bar drops to
  icons, as before.
- **Untested by hand**: scrolling with a trackpad or wheel, the 0.6 s pause after a go, and `[` / `]` in a real
  window.

## Expected effect
History +0.25 on both apps, as the order says.
