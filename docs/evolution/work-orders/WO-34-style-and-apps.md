# WO-34: Vocabulary & Style and Apps in the new look

*Judge, 2026-12-13. Round 8 (2.14.1), phase B. One Worker, both platforms in step. Starting point:
`claude/evolution-round-8` after WO-32 and WO-33 merged; `SettingsPage.drawsCards` already includes `.style` and `.apps`
(so on macOS these pages now lay out as cards, not a grouped Form: adapt them so they look right).*

Read first: `WO-32-one-look-general-shortcut.md` (the brief, items 1–7) and `../reports/WO-32-report.md` (the component
API: `RowIcon`, `RowMetrics`, `CardRow(icon:)`, `CardSection`, `CardDivider`, `rowButton()`, Windows `CardRow.Glyph`,
`SectionBody`, `Radius.Group`). General and Shortcut (`SettingsPages.swift` `GeneralPage`/`ShortcutPage`,
`Pages/GeneralPage.cs`/`ShortcutPage.cs`) are the reference: make these pages look like them.

## What "done" looks like

- **Vocabulary & Style** (macOS `SettingsPages.swift` `StylePage` block ~1812–end; Windows `Pages/StylePage.cs`):
  - Vocabulary: the chips and the add field in one card that looks designed (chip style consistent with the new card
    look, the import/export buttons as `rowButton()`s on one line), not a loose row.
  - Spelling, Writing style, Snippets, Clean-up preferences: icon rows per the brief; the preferences text editor sits
    in its card with the same inset and corner rules; fewer subtitles (move explanations into the section's "?").
  - Snippets list: rows with icon/trigger + text, consistent with the new rows; the editor sheet/dialog unchanged in
    function.
- **Apps** (macOS `AppsPage.swift`; Windows `Pages/AppsPage.cs`):
  - Each app is a card whose header row has the app monogram/icon as the row tile, its name, a one-line summary, and a
    chevron; the expanded settings rows below follow the brief (icons where meaningful, consistent heights).
  - "Add app" and "Recommended settings" match.
  - The bundle id line and Remove button: quiet, one line, consistent with other cards' footers.
- Every setting kept; search and landing still find every row (check `SettingsIndex` entries for these pages; landing
  into a collapsed app card must still open it). Less text where it doesn't earn its place; remove unused string keys.
- Windows and macOS the same structure, order, labels and icons.

## Files owned

`SettingsPages.swift` (`StylePage` block and its helpers only), `AppsPage.swift`, `Pages/StylePage.cs`,
`Pages/AppsPage.cs`, `i18n/strings.json`, `DESIGN.md` Vocabulary/Apps bullets. Not yours: `DesignSystem.*` (ask in your
report if a shared component needs a change; tiny additive helpers in your own files are fine), other pages.

## Report

`docs/evolution/reports/WO-34-report.md`: before → after per section, every setting's place, build risks.
