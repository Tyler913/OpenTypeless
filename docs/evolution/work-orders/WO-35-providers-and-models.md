# WO-35: Providers and Models in the new look

*Judge, 2026-12-13. Round 8 (2.14.1), phase B, in parallel with WO-34. One Worker, both platforms in step. Starting
point: `claude/evolution-round-8` after WO-32 and WO-33; `SettingsPage.drawsCards` already includes `.providers` and
`.models` (macOS now lays them out as cards: adapt them).*

Read first: `WO-32-one-look-general-shortcut.md` (the brief) and `../reports/WO-32-report.md` (component API, and its
"Side effects": Models' `FoldGroup` rows sit 4 px off the new text inset on Windows; Providers' add row keeps the old
padding). General and Shortcut are the reference pages.

## What "done" looks like

- **Providers** (macOS `SettingsPages.swift` `ProvidersPage` block ~881–1185; Windows `Pages/ProvidersPage.cs`):
  - The configured provider card: monogram tile as the row tile (same size and radius as `RowIcon`), name + "Used for
    …", then API key / Base URL fields aligned on one label column, the env-variable note as a quiet caption, and the
    actions (Get an API key, Remove, Test) on one footer line with `rowButton()`s.
  - The lists of providers to add: icon-tile rows, one "Add" button style, consistent heights; the group headers follow
    the section rhythm.
- **Models** (macOS `ModelsPage` block ~1186–1811 of `SettingsPages.swift`; Windows `Pages/ModelsPage.cs`):
  - WO-29's structure stays (cards per job, folded backups with summaries); restyle to the brief: icon tiles on the top
    rows (Engine, Model, Spoken language, Clean up with AI, Host, Fallbacks, Spending), fold rows on the text inset
    (fix the 4 px), the provider picker + model field row tidy on one baseline, price captions quiet.
- Every setting kept; search and landing still find every row (including inside closed folds). Less text where it
  doesn't earn its place; remove unused string keys. Same structure, labels and icons on both platforms.

## Files owned

`SettingsPages.swift` (`ProvidersPage` and `ModelsPage` blocks and their helpers only), `Pages/ProvidersPage.cs`,
`Pages/ModelsPage.cs`, `i18n/strings.json`, `DESIGN.md` Providers/Models bullets. Not yours: `DesignSystem.*` (tiny
additive helpers in your own files are fine), other pages.

## Report

`docs/evolution/reports/WO-35-report.md`: before → after per section, every setting's place, build risks.
