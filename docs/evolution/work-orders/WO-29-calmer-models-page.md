# WO-29: A calmer Models page: the same settings, fewer rows on screen

*Judge, 2026-12-12. Round 7, from the owner's notes of Dec 12 (item 2): "Models is always cluttered, too many options.
Simplify how it looks, but not one feature may go; many settings are there for speed." One Worker, both platforms in
step. Starting point: `claude/evolution-round-6` at `f9dab23`. Pictures: `ci-screenshots:pr-88/{macos,windows}/*/
{settings,bottom,narrow}-en-models.png`.*

## Why

Today both pages are one long run of equal rows:

- **Speech to text:** Engine (Provider / On-device), Provider, Model (field + list), Price ("As billed"), Spoken
  language, Backup speech-to-text toggle, Backup provider, Backup model ID, Price, Use on-device recognition when
  offline, Speech model download.
- **Clean-up:** Clean up with AI (level), Provider, Model, Host, Price, Backup model toggle, Backup provider, Backup
  model ID, Host, Price.
- **Spending:** Monthly spending limit.

Every row has the same weight, so the two choices that matter (which model listens, which model cleans up) drown in
plumbing (hosts, prices, backups).

## What "done" looks like

Every setting stays and stays settable; the page shows less at once.

1. **One card per job, with its main choice on top.**
   - Speech to text card: Engine; then provider and model **together** (provider picker and model field in one row or
     a two-line row); the price becomes a **caption under the model** ("As billed", "In $0.825 · Out $4.12 / 1M
     tokens"), not its own row; Spoken language.
   - Clean-up card: the level ("Clean up with AI"); provider and model together; Host and price as caption/secondary
     row under the model. When clean-up is Off, its provider/model/backup rows hide (they keep their values).
2. **Backups and fallbacks fold into one group per card**, closed by default unless on:
   - "Backup when slow or failing" — header row with the toggle; opening it (or turning it on) shows backup provider,
     backup model ID, host and price as caption. For speech, the "Use on-device recognition when offline" toggle and
     the speech-model download live in this group too (label it so: "Fallbacks").
   - macOS: `DisclosureGroup` or a header row with a chevron, in the existing card style; Windows: `SettingsExpander`
     (CommunityToolkit) or the existing `CardRow` pattern with an expander — use what the codebase already has.
   - The group's header shows a one-line summary when closed ("On · deepseek/deepseek-v4.1-flash" / "Off").
3. **Spending** stays its own card at the bottom, unchanged in behaviour.
4. **Search still lands on every row.** `SettingsIndex` (Swift and C#) entries and landing ids keep working: landing on
   a row inside a closed group opens that group first, then highlights the row. Add the group headers to the index.
5. **Narrow window** still fits (check `narrow-en-models` pictures when CI runs).
6. Both platforms show the same structure, same order, same labels (strings via `strings.json`, append; reuse existing
   strings wherever the label is unchanged).
7. On the 4-pt grid; no new colours; follow `DESIGN.md` card and row rules. Update `DESIGN.md`'s Models bullet.

## Files owned

- macOS: `SettingsPages.swift` **only** the `ModelsPage` block and its helpers (`struct ModelsPage` at ~1186 to the end
  of `ModelMenu`, ~1811); `SettingsWindow.swift`/`DesignSystem.swift` only if `SettingsIndex` lives there (the Models
  entries only) — check where; landing helpers only if a closed group needs opening.
- Windows: `Pages/ModelsPage.cs`; `SettingsIndex` C# entries for Models only.
- `i18n/strings.json` (append), `DESIGN.md` Models bullet.
- Not yours: other pages in `SettingsPages.swift` (General ~11–520, Shortcut, Providers ~881–1185, Style ~1812+),
  `HomePage.*`, `HistoryPage.*`, `UsageLedger.*`, `SessionController.*`, HUD.

## Checks

The three local checks; mark `ModelsPage` spacing strict if it isn't. Commit in steps (structure, backups group,
landing, Windows parity). Write `docs/evolution/reports/WO-29-report.md` with a row-by-row table "setting → where it
is now" for both platforms, so the Judge can tick that nothing was lost.
