# WO-45 report: History and Scratchpad (round 9 phase C)

*Worker, 2026-12-14. Branch `claude/wo-45`, from `4d27125`. Review: `docs/evolution/reviews/round-9b-judge-history-scratchpad.md`.
Both platforms. No Swift or .NET toolchain here, so nothing was built: CI is the first build. `python3 i18n/check.py`
(839 strings, 0 problems, run twice), `python3 scripts/ci/test_design_tokens.py` (30 tests) and `(cd scripts/ci &&
python3 -m unittest discover -p 'test_*.py')` (104 tests) pass.*

Files changed: macOS `HistoryPage.swift`, `ScratchpadWindow.swift`, `FloatingActionBar` in `Components.swift`; Windows
`UI/Pages/HistoryPage.cs`, `UI/ScratchpadWindow.cs`, `UI/RedoMenu.cs`, `FloatingActionBar` in `UI/Components.cs`;
`i18n/strings.json` (16 keys appended, 2 removed) and the regenerated `TranslationsJSON.swift`.

## Must-fixes

| # | Fix | macOS | Windows |
|---|---|---|---|
| 1 | Text bleeding through the bar | `FloatingActionBar` is one `.glassEffect(.regular, in: .capsule)` round an HStack of quiet buttons (own `ItemStyle`: no fill until hover, 32 min side, dimmed when off, Delete in red as on Windows); `.menuStyle(.button)` so menus draw as its buttons. The text `ScrollView` is masked with a 24 pt fade at its foot. | (n/a) |
| 2 | Date cut off | Day (`.abbreviated`) and time as two texts; the time `fixedSize`, only the day truncates. | Day from the long date pattern without the weekday, month abbreviated (the tray panel's `DayMonthYearPattern`, copied as a private helper), then the `"t"` time; the day's `MaxWidth` is what the time leaves, so only the day trims. |
| 3 | Recording split button clipped | Gone with change A. | Gone with change A; the bar's `MaxWidth` is the pane less 16 each side and the label choice uses the room that leaves. |
| 4 | Inserted word unreadable in Dark | (fine already) | `TextHighlighter.Foreground` set to the theme's primary text (white / black at 89.4 %, by `Brand.ThemeOf`), swapped with the tint on `ActualThemeChanged`. |
| 5 | Stretched bar, doubled frames | Centred, 16 above the card (was 8). | Centred (`HorizontalAlignment.Center`), margin bottom `Space.L`; every button made quiet by the new `FloatingActionBar.Quiet` (transparent fill and border, also disabled; 40 % when off). |
| 6 | Default size lost labels | Change A: Copy and Re-transcribe labelled when they fit, else all icons (two tiers, `ViewThatFits`). | Same two tiers, chosen from measured widths (with "Copy" and "Copied") against the room. |
| 7 | Storage shown twice | Head says "6 dictations" only (`HistoryPage.countLine`); footer's "Recordings: 1 month" is now a plain menu label in caption secondary with a small tertiary chevron (the borderless menu drew it in the text colour). | Head says "6 dictations" only (`CountLine`); the footer was already caption secondary. |
| 8 | New note stranded | Toolbar `[.flexibleSpace, newNote, .sidebarTrackingSeparator, .flexibleSpace, copy, delete]`: New note at the sidebar's trailing edge. | (n/a: New Note is in the editor header) |
| 9 | No dictation hint on macOS | Already there: `ScratchpadDetail` overlays "Hold {key} to dictate" at the cursor inset when the note is empty, as Windows' `PlaceholderText` does. The judged picture shows a note with text, so neither platform shows it. No change. | (same) |
| 10 | Raw list markers in previews | `ScratchpadDays.withoutListMarker`: a leading `-`, `*`, `•` or 1–3 digits with `.`/`)`, only when a space follows ("-5 °C", "3.5 hours" kept). | `ScratchpadWindow.WithoutListMarker`, the same rule. |
| 11 | Windows editor runs into the edges | (n/a) | The editor pane is `Card.Make(…)` (radius 12, stroke all round) with margin 16 right and bottom. |
| 12 | CI harness pictures | Not mine (WO-42). The new macOS bar no longer depends on glass buttons, so its buttons should draw in the non-live pictures too (only the capsule's glass may be missing there). | |

## Design changes

- **A. One More menu (both).** The bar is Copy, Re-transcribe (or Cancel), More (⋯), divider, Delete. More holds Clean up
  again ›, Translate into ›, a divider, Show recording in Finder / File Explorer, Save recording…; its icon turns to a
  check for a moment after a save. macOS: `RedoSubmenus` (nested `Menu`s, the same choices as `RedoMenuItems`);
  `RedoMenu` is now an `enum` with `applies(to:)` only (the menu-bar panel still uses it and `RedoMenuItems`). Windows:
  `RedoMenu.Items` (already submenus) in a `MenuFlyout` on a plain `Button` with Segoe Fluent's "More" glyph (U+E712,
  the app's icon font has none); `RedoMenu.Button` and `RowAction.Wrap` removed. The Redo button's tooltip
  ("Cleans up or translates the transcript again (one clean-up request) and copies the result") and "Redo clean-up"
  went with it and were removed from `strings.json`.
- **B. Details (both).** Under the text (and its disclosures) a "Details" caption heading and two columns of caption
  pairs: Went to (Pasted at the cursor / Typed into the Scratchpad / Copied (no text field) / Not pasted, on the
  clipboard), Ready after, Transcription (+ backup segments), Clean-up (+ first token), Clean-up model (+ backup),
  Context (text around the cursor). `HistoryDetails` on both, same rows and order; only rows with data show. The
  timing `HelpTip` beside the chips is gone (all of it is in Details). Profile and Recommended stay chips (not
  repeated). The app a dictation went to isn't recorded, so it can't be shown.
- **C. Scratchpad titles.** Already as C asks (first line once as the title; date alone for a one-line note); with
  must-fix 10 the preview line is clean.

## Build risks (symbols I couldn't compile)

- macOS: `ButtonStyleConfiguration.role`, `@Environment(\.isEnabled)` in a private nested style inside the generic
  `FloatingActionBar<Content>`; `.menuStyle(.button)` / `.menuIndicator(.hidden)` applied from the container;
  `.mask { … }`; SwiftUI `Grid`/`GridRow` (first use in this codebase); `let` inside a ViewBuilder `else` branch.
- Windows: `TextHighlighter.Foreground`; `Button.Flyout` with a `MenuFlyout`; `FontIcon` with Segoe's default font;
  `internal sealed record` nested in an `internal static class` at the bottom of `HistoryPage.cs`.
- Behaviour to check in the pictures: macOS menus in the bar take `ItemStyle` (if `.menuStyle(.button)` doesn't pass
  the style through, More would draw as a default bordered button); the Windows label choice now measures from the
  card's width (`layout.SizeChanged`) since the bar is sized to its content.

## Not done / for others

- `PageHue.historySubtitle` (macOS `Components.swift` ~L68) and `PageHue.HistorySubtitle` (Windows `UI/Components.cs`
  ~L81) are now unused; I don't own them. Whoever does can delete both (its key "{0} dictations · {1}" then goes
  unused and should leave `strings.json`).
- Retention still can't be set while History is empty (as in 2.14.1).
- Must-fix 12 (harness) is WO-42's.
