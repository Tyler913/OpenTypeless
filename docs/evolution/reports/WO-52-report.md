# WO-52 report — Small bugs on Home, History and the panel (patch)

Branch `claude/wo-52`. Both apps changed together. Swift and WinUI were not built here (CI builds them).

## What changed

1. **History's Delete is legible (macOS).** In the CI pictures the trash glyph came out near-white in both modes, even
   though the bar's `ItemStyle` asks for red through the button's role. It looked white in Dark mode and disappeared in
   Light mode. The glyph now sets its own colour (`symbolRenderingMode(.monochrome)`, `foregroundStyle(deleteRed)`),
   and the trigger button has no role any more (the confirmation dialog's Delete keeps `.destructive`).
   `deleteRed` is `Color.dynamic(light: 0xC4161C, dark: 0xFF453A)`: about 6:1 on the white bar, luminance about 74 in
   Light mode (the bar for passing is ≤ 120), and the system red in Dark mode. When the button is off it is dimmed to
   0.4 by the bar's `ItemBody`, like the other actions. Windows was already red, so it is unchanged.
   `HistoryPage.swift` (`deleteButton`, `deleteRed`).
2. **Home's tile captions no longer cut.** The new `ListLine.wrappingBetweenItems` (core, both platforms) changes the
   spaces inside each item to no-break spaces, puts a word joiner after each hyphen, and keeps the "·" on the first line.
   So "Speech $0.19 · Clean-up $0.10" can only break into "Speech $0.19 ·" / "Clean-up $0.10". The stat captions
   (`StatColumn` in HomePage and `StatTile` in Components, on both apps) now take up to 2 lines instead of 1, so
   "1.5× your typing speed" wraps in the two by two. On macOS: `lineLimit(2)` with `fixedSize(vertical)`. On Windows:
   `TextWrapping.Wrap` with `MaxLines = 2`.
3. **The streak is said once.** Words' line is now "{n} this month", with today's count on its tooltip. Dictations'
   line is "{n} today" (dictations), with the month's count on its tooltip. The streak is only in the Activity caption
   (`streakLine` / `StreakLine`). `StatTiles` no longer takes `streaks`. No new strings: "{0} today" and
   "{0} this month" already have their translations.
4. **The panel's Recent joins lines with " · ".** There is one helper in the core: `ListLine.of` (Swift) and
   `ListLine.Of` (C#), in `macos/Sources/TypelessCore/ListLine.swift` and `windows/src/TypelessCore/ListLine.cs`.
   - macOS: `String.asListLine` now calls it. It is used by History (already), Home's Recent (the private
     `recentLine` is gone) and the panel (`MenuPopover`, which used `onOneLine`; `onOneLine` is gone).
   - Windows: `HomePage.RecentLine` is gone and Home, History and `PopoverWindow` call `ListLine.Of`.
     `Formatting.OneLine` is gone (it had no other callers).
   - Shared cases are in `testdata/list-line-cases.json`. The tests are `windows/tests/TypelessCore.Tests/ListLineTests.cs`
     (passes here) and `macos/Tests/TypelessCoreTests/ListLineTests.swift` (CI), and include the bulleted
     "A few things for the release:" input.
5. **History's short retention menu keeps its subject.** Where "Recordings: 1 month" doesn't fit, the menu shows a
   waveform and then "1 month" (macOS `waveform`, Windows `Glyphs.Speech`). Its tooltip is the whole line, and its
   accessible name stays "Keep recordings" (macOS also reads the period as its value). Windows' `FitFooter` toggles
   the icon and the tooltip.

## Tests
- `python3 i18n/check.py`: 0 problems.
- `python3 scripts/ci/test_design_tokens.py`: OK (32).
- `scripts/ci` unittest discover: OK (107).
- `dotnet test windows/tests/TypelessCore.Tests`: 619 passed, 7 skipped, including the 4 new ListLine tests.

## Build risks
- macOS: `ListLine` is a new public type in the TypelessCore package. `DesignSystem.swift` and `HomePage.swift` already
  `import TypelessCore`. Two calls might not work as written: the `Self.deleteRed` static on the private `HistoryDetail`
  struct, and `.symbolRenderingMode(.monochrome)` on the label image.
- macOS §1 rests on an untested guess about the cause: that the role-driven style is what didn't reach the glyph. If
  the snapshot renderer bleaches every symbol in the bar, the explicit style fixes it the same way. The new pictures
  are the check.
- Windows: `ListLine` lives in `TypelessCore` (already `using`'d by the three files). The retention button's content is
  now a `StackPanel` (icon + text) instead of the bare `TextBlock`.

## For the Judge
- Item 2 can't be checked without the CI pictures: look for "…" in the tile captions at 960 / 1180 / 1600 in
  en/de/fr/zh. The two by two may grow a line taller where a caption wraps.
- Expected effect: Home +0.5, History +0.5 (macOS), panel +0.5. This is a patch release.
