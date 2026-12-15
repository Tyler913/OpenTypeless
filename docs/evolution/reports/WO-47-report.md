# WO-47 report: Vocabulary & Style, and Apps (round 9b fixes)

Branch `claude/wo-47`. Review: `docs/evolution/reviews/round-9b-judge-style-apps.md`. Files changed: macOS
`StylePage.swift`, `AppsPage.swift`; Windows `UI/Pages/StylePage.cs`, `UI/Pages/AppsPage.cs`; `i18n/strings.json` (7 keys
added at the end, 2 removed that the change left unused) and the regenerated `TranslationsJSON.swift`. No settings row
title changed, so the SettingsIndex files and `testdata/settings-search-cases.json` are as they were. Every setting is
still there on both platforms.

## Vocabulary & Style

| Must-fix | macOS | Windows |
|---|---|---|
| 1. Empty block | `NoteEditor` takes `collapsedHeight` (64 while empty and unfocused, 120 with focus or text). New placeholder "Your own rules for clean-up, one per line". Under it, `InstructionExamples`: three chips ("+ Never use bullet lists", "+ Keep my casual tone", "+ Keep technical terms lowercase"). Each adds its line, and a chip whose text is already in the field is hidden. | The same. `Editor(…, collapsedHeight: 64)` switches its height on GotFocus, LostFocus and TextChanged. `InstructionExamples(TextBox)` is a `ChipPanel` of 28-tall tile-filled buttons. |
| 2. Translation header | `Chord(keys:)` with no result, then an arrow and the target in `headline` primary. The header is at 0.5 opacity while the mode is off. New subtitle: "Hold the dictation shortcut and press {0} too to translate that dictation". | The same: a `StackPanel` of `Chord(keys)`, `Glyphs.ArrowRight` and a Headline `TextBlock`. `_translationHeader.Opacity` follows the mode. Same subtitle. |
| 3. Glyph column | Translation mode uses `character.bubble`, Language uses `textformat.abc`, and Learn my writing style uses `signature`. | Not needed (Fluent glyphs already fit the column). |
| 4. Add a term box | Already a dashed capsule; it is now 28 tall to match. | Rebuilt as a 28-tall dashed capsule (`CardStrokeColorDefaultBrush`, solid ink while focused) holding `Glyphs.Add` and a bare `TextBox`. The TextBox has a transparent background and no border brushes, so no accent line shows. `ChipHeight` changed from 32 to 28. |
| 5. Import/Export glyphs | (n/a) | Import uses `Glyphs.Download` (arrow onto a line). Export uses `Glyphs.OpenInNew` (box with arrow out, Segoe "Share"'s shape). The Segoe code points E896/E72D aren't in the bundled font, as `Glyphs.Undo` showed. |
| 6. Icon-label gaps | Both labels are `HStack(spacing: Space.xs) { Image; Text }`. | Both are `Spacing = Space.XS`. |

Design change 2, done in part:
- Snippets are now rows of the form "trigger chip → expansion" (one line, cut at the end), with Edit and Delete, on both platforms.
- The examples as chips are done (fix 1).
- Not done: the Translation switch on the chord's line. The "Translation mode" row has to stay a `CardRow` so that settings search lands on it.

Design change 3 is not done. It would move Add a term into the hero head and put Import/Export in a "⋯" menu. It conflicts with must-fix 4, which keeps the field as the next chip, and it would move the Import help and the Export "Exported" feedback into a menu.

## Apps

| Must-fix | macOS | Windows |
|---|---|---|
| 1–2. Ragged and clipped pickers, plus design change 1 | The open card is rebuilt as §4.7 asks, with 20 padding. Clean up with AI, Press Return and Spoken language are `LabelledField`s: a caption-secondary label over the picker, two columns, each picker `.frame(maxWidth: 280, alignment: .leading)`. Layout is `LayoutChips`: "Default (…)" plus four chips with glyphs, the chosen one in ink. Then the note (96 tall) and the footer. | The same structure. The pickers are `Picker()`: left-aligned, as wide as the column up to 280 (set on the field's SizeChanged), with an `ItemTemplate` `TextBlock` using `CharacterEllipsis`, loaded with `XamlReader`. Layout is a row of `ToggleButton` chips (28 tall, radius 14, checked = accent). |
| 3. Card tied to its tile | 8 between the tile row and its card. A 12×6 caret in `cardFill` with `cardBorder` sides sits on the card's top edge at the open tile's centre, computed from the grid width. The open tile has its `Monogram.hue` at 8 % as a fill and a 1-pt hue ring. | The detail's margin is `Space.S - Space.L` (8 in a 16 grid). The caret is a `Polygon`/`Polyline` placed by `AppGrid.PlaceCaret` on size changes. The tile's tint and 1-px hue ring are the same; high contrast keeps the 2-px ink ring. |
| 4. Note placeholder | "e.g. “Use a more formal tone”" in the page's `NoteEditor`. | The same, as `PlaceholderText`. |
| 5. Add tile alone on a row | When the add tile would start a new row, it becomes a 44-tall dashed row across the grid. | The same, in `AppGrid.Lay`: column span all, `MinHeight` 44. |
| 6. Recommended lists | Subtitle "Slack, WeChat, QQ +11" (the first 3 plus a count). The full list is in `.help`. | The same, with a `ToolTipService` tooltip. |
| 7. Real icons | `AppIcons.icon` now looks icons up in `--live` runs. It checks `CommandLine.arguments.contains("--live")`, so no `UISnapshots.*` member was touched. The lookup stays off the main thread, so a slow LaunchServices only leaves the monogram showing. | Windows has no live run. See "Not mine" below. |
| 8. Masthead glyph | (n/a) | Not mine: see below. |

## Not mine: changes for other owners

- **Windows masthead and sidebar glyph for Apps** (`SettingsPage.Apps.Glyph()` / `PageHue.Glyph`): draw `Glyphs.AllApps` filled, with `Icons.Glyph(Glyphs.AllApps, size, filled: true)` or `Ui.Icon(…, filled: true)` at the masthead, so it matches macOS' `square.grid.2x2.fill`.
- **Windows real icons (WO-42 / `UISnapshots.cs`)**: Windows snapshots are all off-screen, so `AppIcons.Icon` returns null under `UISnapshots.Active`. Two ways to change that:
  - Add a live mode with an `IsLive` flag that `AppIcons.Icon` can read as `UISnapshots.Active && !UISnapshots.IsLive`.
  - Or accept a sample whose executable is always present: for example `notepad.exe` or `explorer.exe` in `SampleAppProfiles` in place of `olk.exe`, plus `wt.exe` as the review asks, and allow the lookup for those.

## Build risks (no toolchain here)

- **macOS:**
  - `ChipFlow { ForEach … }` inside `InstructionExamples` and `LayoutChips`. This is the same call form as `VocabularyChips`.
  - `@ViewBuilder var control: Control` in `LabelledField`, a memberwise init with a trailing closure. `CardRow` uses the same pattern.
  - `.accessibilityAddTraits(chosen ? .isSelected : [])`.
  - New SF Symbols: `signature`, `character.bubble`, `textformat.abc`, `text.alignleft`, `envelope`. All exist since macOS 11.
- **Windows:**
  - `XamlReader.Load` of a `DataTemplate` with `{Binding}`. `HistoryPage` loads a template the same way, but without a binding.
  - `new PointCollection { new Windows.Foundation.Point(…) }` for the caret. This is the first `Polygon`/`Polyline` in the app.
  - `ToggleButton` from `Controls.Primitives`, which is already imported.
  - The negative top margin on the open card (`Space.S - Space.L`).
- **Visual risk:**
  - On Windows, the card fill is translucent, so the card's top hairline may still show faintly under the caret's base.
  - On macOS, pickers don't stretch: they keep their natural width from the label's left edge, which is the intended labelled-field look.
