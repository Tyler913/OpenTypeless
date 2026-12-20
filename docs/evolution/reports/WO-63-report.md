# WO-63 report: titles never break inside a word, Home tiles, and the round 13b should-fixes

*Worker, 2026-12-20, branch `claude/wo-63`, from `3baa3674` (judge 13b). No version bump: the orchestrator does it.*

The round 13b judge's MUST-FIX 1, 2 and 4, a CI report for words broken inside a line, and SHOULD-FIX 1, 2, 4, 5, 7
and 9, on both apps. Swift and WinUI can't be built here. The code mirrors patterns already in the repository, and CI is
the build.

## What changed

### MF-1: a row's control goes under its title instead of breaking the title (both apps)

- **Shared rule:** `TypelessCore/RowFit` (Swift and C#), with `testdata/row-fit-cases.json` read by both test suites.
  - `words` lists the runs a line never breaks inside. It splits at white space (not at a no-break space, so "0,14 $"
    stays one run), after `-`, `/`, `‐` and `–`, and around each CJK or Hangul character.
  - `widestWord` returns the run with the most characters.
  - `titleNeed(title, word)` = `min(title, max(word, 120))`: a short title asks for all of itself, a long one for its
    widest word and at least 120.
  - `stacks(width, lead, trailing, need)` is true when the row's width, less the lead and less the control plus its
    gap, leaves less than that. It never stacks without a control or with an unknown or infinite width.
  - `breaksWord(word, lineWidth)` has 1 DIP/pt of slack for rounding.
- **Windows:** `CardRow` (`UI/DesignSystem.cs`) now overrides `MeasureOverride`.
  - It measures the trailing control at infinite width and measures the title and its widest word in the title's font
    with a new `TextFit` helper: an off-tree `TextBlock` probe, UI thread only, with an estimate if it returns 0. The
    result is cached per title, size and weight, and 24 is added for the "?".
  - When `RowFit.Stacks` says so, the control moves to a second grid row (new `Star`/`Auto` row definitions) in
    columns 1–2. It is left-aligned, with `Space.S` above and no leading margin. Otherwise it stays where it was.
  - The grid's first row is `Star`, so a one-row layout centres vertically as before.
- **macOS:** `CardRow` (`DesignSystem.swift`) now lays out with a new `RowLayout: Layout`, both the sheet and the card
  variant.
  - Its subviews are two hidden, accessibility-hidden probes (the title on one line, and its widest word, in the
    title's text style), the text column, and the control wrapped in `HStack(spacing: 0)`, so a multi-view trailing
    stays one subview.
  - Side by side, the text sits at the leading edge and the control at the trailing edge, both centred, as the old
    `HStack` + `Spacer` did. The control gets its ideal width. Only a row with `growsTrailing: true` (the Base URL) is
    offered what the title leaves.
  - Stacked, the control sits under the text at the leading edge, `Space.s` apart.
- Affected rows include Shortcut › Send key and Models › Clean up with AI (de/fr/zh, default and wide), and any other
  row in the same spot.

### MF-2: Home mode tile titles (both apps)

- The title may take two lines. macOS: `lineLimit(2)` + `fixedSize(vertical)`. Windows: `MaxLines = 2`,
  `TextWrapping.Wrap`, keeping the trimming.
- `TileGrid` takes a `minCell` and goes two by two when four across would make a tile narrower than that. macOS:
  `ModeTile.minWidth(titles:)`, measured with `NSFont` at the headline size. Windows: `ModeTile.MinWidth`, measured with
  `TextFit`.
- `minCell` is the tile's chrome (insets, glyph, the two gaps, the switch: 26 pt mini on macOS, the 40 px track on
  Windows) plus, for the widest title, the larger of its widest word and 0.55 × its full width. The stat tiles pass no
  `minCell` and behave as before.
- Not done: Windows' "compact switch". Its On/Off room is already taken back by `AlignSwitchEdge`, and shrinking the
  track would need a template change. The two-line title plus the floor covers the cut.

### MF-4: Windows fr narrow spend caption

- `StatColumn`'s trend line gets `MaxLines = opens ? 3 : 2`, so only the spend column gets a third line. macOS mirrors
  it (`lineLimit(opens ? 3 : 2)`).

### CI: words broken inside a line (report only)

- The Windows snapshot audit (`UISnapshots.AuditTrimmed`) checks every visible wrapped `TextBlock` of plain text. If a
  word from `RowFit.Words`, measured in the block's font, is wider than the block, it records
  `<picture>\t<text>\t<word>` in a new `wordbreaks.txt` beside `trimmed.txt`.
- `run_snapshots.py` reads it (`read_word_breaks`) and adds a **"Broken inside a word (Windows, report only)"** section
  to the summary. A missing file is reported, never failed.
- The new test `test_windows_word_breaks_are_reported_only` is in `scripts/ci/test_checks.py`.
- It is report only on purpose. The off-tree probe measure is untested on a real WinUI run, and a block's `ActualWidth`
  under layout rounding may give false positives. Once one CI run shows the list is clean and correct, it can be made to
  fail (for example on any `default-*`/`wide-*` entry).
- macOS has no equivalent: its snapshot code has no visual-tree walk.

### Should-fixes

- **SF-1 Base URL:**
  - Windows: `FieldEnd` takes a maximum and a reserve. The address uses `ColumnWidth.Address = 360` and
    `AddressReserve = 110`, through `ColumnWidth.FollowRow(…, maximum, reserve)`.
  - macOS: the address row is `frame(minWidth: 210, idealWidth: 210, maxWidth: ColumnWidth.address = 360)` with
    `growsTrailing: true`, so it takes the row's free width.
  - The key field is unchanged.
- **SF-2 Get started:** each step takes two lines with 4 above and below (macOS `lineLimit(2)`; Windows `MaxLines = 2`,
  `WrapWholeWords`).
- **SF-4 Provider captions:** two lines. macOS: the provider row, On-device and the add list's rows. Windows:
  `RowGrid`'s line.
- **SF-5 "Check now":** twice `Sheet.ControlGap` off its switch. macOS: a trailing padding on the link. Windows: the
  link's right margin goes from −4 to `ControlGap − 4`.
- **SF-7 Spending:** pinned under Clean-up in the right column on both apps (no longer a balanced `last` section). In one
  column it still comes after Clean-up. `docs/DESIGN.md` says so, and also describes the row stacking.
- **SF-9 macOS Style:** a new `RemoveGlyph` (the vocabulary's small semibold ✕) for vocabulary terms, learned terms and
  snippets. The filled ⊗ is gone.

Not done: SF-3, 6, 8, 10, 11, 12 (not in this order).

## Tests

- `python3 i18n/check.py`: 873 strings, 0 problems. No new user-facing strings.
- `python3 scripts/ci/test_design_tokens.py`: 32 OK.
- `(cd scripts/ci && python3 -m unittest discover -p 'test_*.py')`: 114 OK, including the new word-break summary test.
- `dotnet test windows/tests/TypelessCore.Tests`: 630 passed, 9 skipped, including the new `RowFitTests`.
- New Swift tests: `macos/Tests/TypelessCoreTests/RowFitTests.swift` (shared cases; CI runs them).

## Build risks (Swift/WinUI unbuilt here)

- **macOS `RowLayout`:** a custom `Layout` with 4 subviews, two of them `.hidden()` probes placed at `.zero`. If SwiftUI
  ever flattened the text `VStack` or the `HStack` trailing differently, the `count == 4` guard would draw nothing; I
  don't expect that. `CardRow` gains a defaulted `growsTrailing` before `trailing` in its memberwise init. Every call
  site omits it except the Base URL row.
- **Windows `CardRow.MeasureOverride`:** it changes the trailing presenter's grid row and column during measure, before
  `base.MeasureOverride` measures the grid. That is legal, and the decision doesn't depend on the layout it produces,
  so it can't oscillate. `TextFit` measures an off-tree `TextBlock`, with a fallback if that returns 0.
- **Windows `ModeTile.MinWidth`** uses LINQ over `HomeModes.All`, through `mode.Title()`.
- **Pictures to check in CI:**
  - `windows/{en,de,fr,zh}-*/default-*-shortcut.png` and `*-models.png`: the segments under the title, the card no
    longer 270 tall in fr.
  - `macos/fr-light/default-fr-models.png`.
  - `*/default-*-home.png`: two-line mode titles. In fr at 1180 the tiles may go two by two if the floor isn't met.
  - `*/default-*-providers.png`: the Base URL whole.
  - The new "Broken inside a word" summary section.
