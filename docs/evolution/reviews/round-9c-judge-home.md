# Round 9c judge: Home (commit 58f8f2c, after WO-44) vs round 9b and 2.14.1

Pictures: `shots/pr-92/{macos,windows}/<scenario>/{settings,narrow,wide}-*-home.png` against `shots/main/...`: en-light, en-dark,
en-light-used, de-light/dark, fr-light/dark, zh-light/dark, and macOS en-light-live, en-dark-live, en-light-used-live, with zoomed
crops (stage band contrast-stretched for banding). Still no `bottom-*-home`, and Windows `wide-*` is still 1028 × 779, so the
Windows Activity card and 4-across tiles are never seen (T1 not done). macOS live `wide-*` is still 677 px tall (capture issue).
No code changed.

## Scores

| | 2.14.1 | 9b | 9c | Verdict |
|---|---:|---:|---:|---|
| Home, macOS | 6.5 | 7.0 | **7.5** | Better. The stat strip (D1) works: the default now shows the band, one tidy 4-column strip and all 5 Recent rows (2.14.1: 2, 9b: 3.5). Bars fill the band at wide (D2), the heatmap reaches the card's edge with the legend in its header, the Mode glyphs are one outline set, "Modes" is a real section title, the dark glow is calmer. Held back by: de/fr Mode titles still cut, captions cut in the strip in every language, faint off switches, "$US" as a grey unit, the first-run checklist stacking at the default size (and now in zh too, a regression), and Mode titles that don't line up across the row. |
| Home, Windows | 6.0 | 6.5 | **7.0** | Better. Narrow bars fixed and full width, "Alt droite"/"Alt rechts" fixed, banding gone, zh first-run side by side, strip gives 4.5 Recent rows at the default (2.14.1: 0). Held back by: the checklist ring still a trackless half arc, a 32 px bordered Fix that truncates the zh row, fr/de default pushing the bars under the hero (Windows-only, long key names), 0 Recent rows at narrow, and the same strip truncation and "$US". |

8+ not reached. **KEEP and polish.** Structure is right on both platforms; what is left is local finish plus D3.

## Round-9b must-fixes: status

| # | 9b must-fix | Status |
|---|---|---|
| 1 | Windows narrow bars 1 px | **Done** (`windows/en-light-used/narrow-en-home.png`: full band width) |
| 2 | Mode captions/titles cut in de/fr | **Partly.** Captions wrap to 2 lines; titles still cut: `macos/de-dark/wide-de-home.png` "Auswahl bearb…", "Meinen Stil lern…"; `macos/fr-light/wide-fr-home.png` "Modifier la séle…", "Apprendre mon…". Short strings (WO-44 §3.1) never applied |
| 3 | Mode glyphs mismatched | **Done** on Home (`character.bubble` via `ModesRow.symbol`); `HomeMode.symbol` (Components.swift:431) still `translate`, so the panel keeps the filled glyph |
| 4 | Off switches invisible | **Not done** (`DesignSystem.swift:57` still 0.14/0.20) |
| 5 | Heatmap short of edge, legend | **Done** |
| 6 | Windows key order | **Done** on Windows; macOS `Hotkey.swift:96` not aligned (WO-44 §3.6) |
| 7 | "0,22 $US" small grey | **Not done** (`macos/fr-dark/settings-fr-home.png`, `windows/fr-dark/settings-fr-home.png`) |
| 8 | Windows ring = spinner, Fix style | **Not done** (`windows/en-light/settings-en-home.png`: half arc, 32 px bordered Fix) |
| 9 | Windows checklist stacks | **Partly.** Windows zh now side by side; but en/de/fr default stack on both platforms, and macOS zh **regressed** to stacked (see M3) |
| 10 | Muddy dark tint, banding | **Done** (dark corner ≈ #39332C fading to #2A2A2D; Windows light ramp smooth) |
| 11 | "Modes" orphan caption | **Done** |
| 12 | Provider name; This month clue | **Done**, but the name now truncates in fr/zh (M4) |
| D1 / D2 | Strip under 760 / bars fill band | **Done** / **Done** (Windows only partly, M5) |
| D3 / D4 | Recent as daily surface / heatmap start | **Not done** |

## Must-fixes (visual defects)

1. **Mode titles still truncate in de/fr (both).** Pictures above. Apply the strings (`i18n/strings.json`): "Edit selection" de
   "Auswahl ändern", fr "Modifier"; "Learn my style" de "Stil lernen", fr "Mon style". Also let the title take 2 lines when the
   caption is 1 line (`Components.swift` `ModeTile` ~line 370 `lineLimit(1)` → `lineLimit(2)` with `minimumScaleFactor(0.9)`;
   `Components.cs` `ModeTile` title `MaxLines = 2`).
2. **Mode titles don't line up across the row (both, visible on macOS).** `macos/de-dark/wide-de-home.png`, `fr-light/wide-fr-home.png`:
   tiles with a 2-line caption move their title up 7 px against 1-line tiles ("Übersetzen" y≈686 vs "Live-Vorschau" y≈679).
   `ModeTile` centres the text block (`HStack` ~line 359). Change: `HStack(alignment: .top)` for the words with the glyph and
   switch centred on the title line, or reserve 2 caption lines (`.lineLimit(2, reservesSpace: true)`); Windows: text Grid
   `VerticalAlignment.Top` with the tile's fixed 72 min height.
3. **First-run checklist stacks at the default size; macOS zh regressed.** `macos/en-light/settings-en-home.png`,
   `macos/zh-light/settings-zh-home.png` (9b: side by side), `windows/en-light/settings-en-home.png`. Card inner width at the
   default is 616; the side-by-side form needs 300 (intro, forced by `.frame(width: 300)` even when the hotkey line is 170) + 32
   + 300 = 632. Change (`HomePage.swift` `FirstRunStage` ~line 386, `HomePage.cs` `FirstRunStage`/`ChecklistWidth`):
   `checklistWidth` 280, spacing `Space.l` (16), and on macOS `.frame(maxWidth: lineWidth)` instead of `width:` so a short
   line doesn't reserve 300. 300+16+280 = 596 fits; saves ~110 px and lifts Try it to where 2.14.1 had it.
4. **Checklist's key row truncates the provider name (both).** `macos/fr-light/wide-fr-home.png` "Aucune clé API pour Open…",
   `windows/zh-light/settings-zh-home.png` "…的 API K…". Let the blocking row's title wrap to 2 lines (`SetupChecklist` title
   `MaxLines = 2`/`lineLimit(2)`, Components) and give Fix the small subtle chip on Windows (24 px, no border) as on macOS.
5. **Windows fr/de default: bars drop under the hero.** `windows/fr-dark/settings-fr-home.png` (macOS same size: beside). The
   hotkey line ("Maintenez [Alt droite] et parlez") is in `left`, so `room` = 598 − 294 − 32 < 320. Change (`HomePage.cs`
   `InUseStage` ~line 505, and `HomePage.swift` in-use stage for parity): put the hotkey line in a header row spanning both
   columns with Open Scratchpad at its trailing end; measure only the hero for `room`; and lower the minimum to 240. Saves
   ~110 px and 2 Recent rows in fr/de.
6. **Stat-strip captions truncate in every language (both).** `macos/en-light-used/settings-en-home.png` "Speech $0.16 · Clean-u…",
   `de-dark` "1,5× so schnell wie Tip…", narrow en "1.5× your typing s…". `StatColumn` (`HomePage.swift` ~line 595) and the
   Windows strip: `lineLimit(2)` / `MaxLines = 2` for the trend line, and in This month show only the dominant part
   ("Speech $0.16") in the strip, the full split in the popover it opens.
7. **Off switches (macOS) and "$US" (both)** — still the token/FigureRuns changes from WO-44 §3.3 and §3.4, exactly as written there.
8. **Windows checklist ring** — WO-44 §3.5: `ProgressRing.Background` track (`Components.cs` ~line 772).
9. **Windows narrow shows no Recent row.** `windows/en-light-used/narrow-en-home.png`: band 285 px tall. Under narrow, put the bars
   to the right of the hero at 50 % width (hero is ~180) instead of a full row under it, or cap their height at 48.

## Design changes that lift the score most

- **D3 (unchanged, biggest lift).** Recent as the daily surface: 16 pt app icon leading each row, hover Copy / Open in History,
  8 rows at wide. Without it Home stays "a good dashboard" (~7.5); with it, 8+ on macOS.
- **Wide first-run fills nothing below the Modes row** (`macos/en-light/wide-en-home.png`: ~330 px empty). Show the empty Activity
  card there as 2.14.1 did ("Each day you dictate fills a square"), or move the three tips beside Try it at ≥ 760.
- **T1 (WO-42).** `bottom-en-home.png` both platforms and a Windows wide ≥ 1280: the Windows Activity card, its header legend and
  the 4-across tiles are still unjudged after two rounds.

## Settings and figures check (vs 2.14.1)

Nothing missing. Present: hotkey line, Open Scratchpad, Time saved with "?", 30-day bars, words/today, speed/ratio,
dictations/streak, longest streak (Activity header), heatmap (today ring, legend, "?" on hover), Recent with History ›, setup
issues with Fix and the provider's name, Try it, three tips, Spend (today, split, all time, Set prices) in the This month
popover/flyout, Modes with their switches and shortcuts. The first-run page no longer shows the empty Activity card (a choice, not a
lost setting).

## Verdict

**KEEP and polish.** Order: M3, M5 (each saves ~110 px) → M1, M2, M4, M6 (truncation/alignment) → M7, M8 (owner tokens) → D3.
Expected after that: macOS 8, Windows 7.5.
