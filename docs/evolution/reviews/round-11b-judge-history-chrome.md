# Round 11b judge: History, and the app as a set (Home, sidebar, search, landing, HUD, light vs dark)

*Strict UI judge, 2026-12-19. New build `/home/claude/r11b/pr-95/` (commit 3176c9b), round 11a `/home/claude/r11shots/pr-95/`,
2.15.0 baseline `/home/claude/shots/pr-92/`. Read with `round-11a-judge-history-chrome.md` and the 9c reviews. I looked at
History in en-light-used (+ live), en-dark (+ live), de-dark, fr-dark, zh-dark and the empty scenarios at the default,
`narrow-*` and `wide-*` sizes, plus `search-*`, `landed-*`, Home, Models (live, for the segmented control) and the HUD. I
diffed against pr-92 and 11a with PIL and measured title edges, hairline runs and canvas colours. No code changed.*

## Scores (2.15.0 → 11a → 11b)

| Module | macOS Looks | macOS Usability | Windows Looks | Windows Usability |
|---|---|---|---|---|
| History | 7.0 → 7.0 → **7.5** | 7.0 → 6.5 → **7.5** | 6.5 → 7.0 → **7.5** | 6.5 → 6.5 → **7.5** |
| App as a set (Home + sidebar + sheets) | 7.5 → 7.0 → **7.5** | 7.5 → 7.5 → **7.5** | 6.5 → 6.5 → **7.0** | 7.0 → 7.0 → **7.0** |
| Search results / landing | 7.5 → 8.0 → **8.0** | 8.0 → 8.0 → **8.0** | 7.0 → 7.5 → **7.5** | 7.5 → 7.5 → **7.5** |
| HUD | pass (unchanged) | unchanged | pass (unchanged) | unchanged |

History is now clearly better than 2.15.0 on both platforms. The footer reads whole, the date never cuts, the list sits on
the title's edge, the segmented control is neutral, and the seeded Details finally fill the detail column. What keeps it
under 8 is one new visual defect that the Details made visible (the floating bar sits on top of Details rows at the
default size) and the decimal separator in de/fr.

## 11a must-fixes: status

| # | 11a must-fix | Status | Evidence |
|---|---|---|---|
| 1 | Footer truncated | **Fixed, both** | "6 dictations · 90 KB … 1 month ⌄" (`macos/en-light-used-live/settings-en-history.png`, `narrow-en-history.png`); Windows "6 dictations · 67 KB … 1 month" and "6 Diktate · 67 KB  Aufnahmen: 1 Monat" (`windows/de-dark/narrow-de-history.png`); zh "6 条听写 · 90 KB  录音保存 1 个月". The wide size shows "Recordings: 1 month". |
| 2 | macOS narrow date cut | **Fixed** | "Dec 19 · 11:36 AM" (`macos/en-light-used-live/narrow-en-history.png`). Windows fits the whole date at the minimum size, so it keeps it. |
| 3 | Green filled segmented control | **Fixed** | Neutral raised segment in History (`macos/en-dark-live/settings-en-history.png`, light-live too) and in Models' clean-up control (`macos/en-dark-live/settings-en-models.png`). |
| 4 | Three left edges in the list | **Fixed on the left** | macOS: search field, day-label hairlines, row hairlines and the footer hairline all start at x = 261 (live 273), the title's edge; the selected fill runs 253–491, 8 past each side. Windows: everything at 273, fill 265–521. A small right-edge mismatch is left on macOS (nice-to-have N1). |
| 5 | macOS wide History ≠ sheet column | **Fixed** | Title at x = 456 in `wide-en-history.png`, the same as General, Models, Shortcut, Providers (455–456, glyph bearing only). |
| 6a | Details never drawn (seed `timing`) | **Fixed** | Details shows "Went to … Context" on both platforms. |
| 6b | List preview not Home's `recentLine` | **Fixed** | "A few things for the release: · Update the changelog · Tag the bui…" on both. |
| 6c | Windows: no fade at the detail's foot | **Fixed** | "Context" fades into the page (`windows/en-light-used/settings-en-history.png`); the list also fades at its foot on both platforms (11a nice-to-have, done). |
| 6d | Empty History: two Transcribe File… | **Fixed** | One button, in the empty state only (`macos/zh-light/settings-zh-history.png`, `windows/fr-light/narrow-fr-history.png`). |

## Verification of the frozen parts

- **HUD: pass.** 154 of 168 `hud-*.png` are pixel-identical to pr-92. The other 14 are all `hud-working.png`: the three animated dots on macOS (a 19 × 4 px box) and 1 px on Windows.
- **Home: pass.** `HomePage.swift` / `HomePage.cs` have no commit after 2.15.1 (`9e16e93`). Against 11a, Home differs only in sample numbers and dates (relative to the run time) and in the Try-it-here box's focus ring in `macos/en-light/wide-en-home.png` and `zh-light` (a capture-timing state, not code).
- **Sidebar: pass.** The sidebar strip (macOS x < 220, Windows x < 226) is identical to pr-92 in 356 of 360 comparable pictures. The 4 that differ are the Home row's selection shade in `macos/en-light/wide-en-home.png` (key-window state), one pixel in `en-light-live`, and the page's own edge at x = 225 in `windows/*/settings-en-style.png` (as in 11a).

## History

### What works
- **One edge, every page, every size.** The title is at x = 261–262 at the default and minimum sizes and 455–456 at wide on macOS for History and all six sheets; 273–275 on Windows (Windows wide is clamped to 1028, so the column doesn't centre there). Moving between History and General no longer jumps.
- **The list.** Text first, then "11:36 AM · 12s" in secondary grey; quiet day labels; hairlines in the sheet's tokens (232 on 251 light, 38 on 21 dark); the selection fill reaches 8 past the hairlines like the landing highlight. The foot fades the last entry instead of cutting it mid-line.
- **The detail.** With Details drawn, the column now has a clear order (date and facts, text, what clean-up changed, Details), and the key–value list is quiet and aligned (values at x ≈ 648 on macOS, 645 on Windows). zh, de and fr labels fit ("Bereinigungsmodell", "Wörter entfernt: 4", "Mots supprimés : 4").
- **Neutral segmented control** on macOS. Windows keeps its SelectorBar with a short underline; both are now quiet.
- **Light and dark** are equally good on both platforms; dark matches the mockup's #151515 / #262626.

### MUST-FIX

1. **Both platforms: the floating action bar covers Details rows at the default size, and the labels beside it are cut at full contrast.**
   - macOS shows "Clean-u" and "Conte" sticking out on the left of the bar (`macos/en-light-used-live/settings-en-history.png`, `en-dark-live/settings-en-history.png`).
   - Windows shows "Clear" / "Clear" on the left and the value split around the bar (`windows/en-light-used/settings-en-history.png`; `windows/de-dark/settings-de-history.png` reads "Bereinigungsmo [bar] -flash"; `windows/fr-dark` "Netto… / Modè…").
   - At the minimum size the bar sits on the clean-up comparison box instead ("team." beside it, `windows/en-light-used/narrow-en-history.png`, `macos/en-light-used-live/narrow-en-history.png`).
   - This is newly visible because the Details now draw; it is the first thing you see on every selected dictation at the default window size. The content does clear the bar at the end of the scroll (`barClearance` = 64), so nothing is unreachable; it just looks broken at rest.
   - *Cause:* the fade covers only the last 24 pt (`fade`), which is under the bar; the band beside the bar (16 below + the bar's ~40) shows text at full opacity.
   - *Code:* macOS `HistoryDetail` body, the `.mask` and `.overlay(alignment: .bottom)` (`HistoryPage.swift` ~L683–710, `fade` L580, `barClearance` L578). Windows `DetailFade` (`HistoryPage.cs` L46) and the fade under the bar (~L1553–1574).
   - *Fix:* make the fade cover the bar's whole band: the text fades over the 64 pt above the detail's bottom (from about the bar's top edge down to clear), so nothing shows at full contrast beside the bar. Keep `barClearance` so the last row still scrolls clear of it. Same height on both platforms.

2. **de/fr: Details write seconds with a dot** — "1.4 s", "0.9 s", "0.5 s (erstes Token 0.2 s)" (`macos/de-dark/settings-de-history.png`, `windows/fr-dark/settings-fr-history.png`), on the same screen as "0,0006 $" / "0,0006 $US".
   - *Code:* macOS `HistoryDetails.seconds` uses `String(format: "%.1f", …)` (`HistoryPage.swift` ~L1452); Windows `HistoryDetails.Seconds` uses `CultureInfo.InvariantCulture` (`HistoryPage.cs` ~L2030).
   - *Fix:* format with the same locale the price uses (the app's UI language), one fraction digit, on both platforms. If the doc comment's "timing summary" formats seconds the same way elsewhere, fix it there too.

### Nice-to-have
- **N1 (macOS): the list rows end 17 pt short of the search field and the foot when the list scrolls.** Default: rows' hairlines 261–483, search field and foot hairline 261–500 (live 273–495 against 273–512); at wide, where nothing scrolls, all three end at 774. That is the legacy scroller's reserve. End the search field and the foot on the same right edge as the rows, or let the rows run under an overlay scroller. Windows is 273–512 for all of them.
- **Parity:** Windows de/fr show "09:44", macOS "9:50" (the platforms' own short-time patterns); the Changes / Raw transcript control is a SelectorBar on Windows and a segmented pill on macOS. Both are quiet now; one `SheetSegmented` look (11a) would close it.
- **Retention isn't reachable while History is empty** (the foot is hidden). Same in 2.15.0, so not a regression; a "Keep recordings" row in General › Preferences, or the foot shown with "No dictations yet", would let someone set "Don't keep recordings" before their first dictation.
- Carried from 11a: the detail's date is ~20 pt bold right under the 24 pt page title (17 pt semibold would let the title lead).

### Settings reachability (History)
Everything is visible: search; Export ⌄; Transcribe File…; retention (foot menu, "Keep recordings" as title and tooltip); count and size; play; duration, words, cost; What clean-up changed (Changes / Raw transcript); Details; Copy, Re-transcribe, ⋯, Delete (red in live and Windows). The macOS off-screen pictures still draw the bar without its glass and Delete (harness gap, as in 11a).

## The app as a set

- **Left edge.** History and the six sheets now share one title edge on each platform at every size (above). Home is the one exception, by the freeze: its cards start at x = 251 (default) and 429 (wide) on macOS against the sheets' 261 / 455, and at 269 on Windows against 273.
- **Canvas.** Unchanged from 11a: Home on 243 / #1C1C1E (macOS) and the Windows frame colour (243 / #202020), every other page on 251 / #151515. Home stays the one surfaced dashboard page; that seam is the most visible one left in the app.
- **Sidebar colour.** Unchanged: the macOS coloured icon tiles are still the loudest colour on the quiet sheets.
- **Windows dark frame** (#202020 title bar and nav around a #151515 well) still reads as a sunken page rather than the mockup's single surface.
- **Search (`search-*`).** Unchanged and fine on both. "Microphone" still appears twice (the Permissions row and the Microphone section).
- **Landing (`landed-*`).** Fine on both; the soft highlight reaches 8 past the row ends. 11a's parity note is fixed: both platforms now order "Import… Export…", and the number fields match ("20 min", "100 wpm" with a small stepper inside).
- **Light vs dark.** Equal quality on both platforms; nothing washed out in light.

Owner decisions, not blockers (unchanged from 11a): Home on the sheet's page colour (and the Windows content layer), aligning Home's cards to the sheet edge, a monochrome sidebar glyph set, the Windows dark frame colour.

## Must-fix summary
1. Floating bar over Details at the default size: labels cut at full contrast beside it. Extend the detail's fade over the bar's band, both platforms.
2. de/fr seconds in Details use "." instead of the locale's decimal separator, both platforms.
