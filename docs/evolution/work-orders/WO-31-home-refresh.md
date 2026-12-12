# WO-31: Home that looks finished

*Judge, 2026-12-12. Round 7, from the owner's notes of Dec 12 (item 5): "the main goal is looking better; Home can be
replaced if there's a better idea; keep every core feature." One Worker, both platforms in step. Starting point:
`claude/evolution-round-6` at `f9dab23`. Pictures: `ci-screenshots:pr-88/*/*/{settings,wide,narrow}-en-home.png`.*

## Why

Home works, but it reads as a dashboard of equal boxes: a hero, three stats, Activity heatmap, Spend, Recent. In the
wide picture the content sits in a narrow column with large empty space under it, the Spend card's three money rows
compete with the hero, and "Recent" repeats History with long rows.

## What "done" looks like (a calm refresh, not a new app)

Keep every piece of information and every action that Home has today (hero time saved + 30-day bars, words, speed,
dictations + streak, the activity heatmap, spend today/month/all-time with its split, Recent with the History link,
Open Scratchpad, the setup issues / Fix banner, the "Hold [key] and speak" header). Improve how it sits:

1. **Header:** "Hold [key] and speak" stays the page's first line; the hint under it; Open Scratchpad stays top-right.
2. **Hero:** time saved large, its caption updated for WO-30's rule: "speaking and waiting counted · vs. typing at
   {wpm} wpm" (both languages, `strings.json`). Tooltip/help says the same rule in a sentence. The 30-day bars stay.
3. **Stats row:** the three figures in one quieter row (smaller numerals than the hero, aligned baselines).
4. **Activity + Spend:** Spend becomes compact — one row "This month $0.17", with today and all-time (and the
   speech/clean-up split) as a caption or a hover; heatmap keeps its legend. Equal heights side by side when wide,
   stacked when narrow.
5. **Recent:** 3–5 rows, one line each, time on the right, "History ›" link; same as today but aligned to the grid.
6. Use the width better on wide windows: a max content width that matches the other pages' feel, centred, and nothing
   empty that looks broken.
7. Both platforms the same structure and order. 4-pt grid (`HomePage` is strict). No new colours beyond the design
   tokens; the HUD is not touched. Update `DESIGN.md` Home bullet.

If you see a clearly better Home within these limits (same information, same actions), you may propose it in the
report, but build the refresh above.

## Files owned

- `macos/Sources/OpenTypeless/HomePage.swift`, `windows/src/OpenTypeless/UI/Pages/HomePage.cs`.
- `i18n/strings.json` (append), `DESIGN.md` Home bullet.
- Not yours: `UsageLedger.*` (WO-30 keeps `savedSeconds` names), `SettingsPages.swift`, `ModelsPage.cs`,
  `HistoryPage.*`, `SettingsWindow.*`, `SessionController.*`, HUD.

## Checks

The three local checks. Write `docs/evolution/reports/WO-31-report.md`: what moved where, a list proving every figure
and action is still there on both platforms.
