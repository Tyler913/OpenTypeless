# Round 9b judge: Home (PR #92, "Ember Stage") vs 2.14.1

Pictures: `shots/pr-92/{macos,windows}/<scenario>/{settings,narrow,wide}-*-home.png` against `shots/main/...`. I looked at en-light,
en-light-used, en-dark, de-light, de-dark, fr-dark, zh-light, and macOS en-light-live and en-light-used-live, at the default,
narrow and wide sizes, and zoomed in with crops. There is no `bottom-*-home` picture. On Windows no picture reaches the
Modes row or the Activity card, because the wide Windows picture is only 1028 × 779. So I could not judge those two
blocks on Windows (see T1). I changed no code.

## Scores

| | 2.14.1 | PR #92 | Verdict |
|---|---:|---:|---|
| Home, macOS | 6.5 | **7.0** | Better. The stage band gives the page a face: a 56 pt rounded hero with small units, the caret and the 30-day bars. Recent comes up to the 3rd block, so the default shows 3.5 rows (was 2). Recent's dividers are now inset on both sides and its line breaks read " · ". French now shows "176 482" and "1,5×". At wide the page fills the 1000 px window with no dead area below. What holds it back: the tiles go 2 × 2 at the default size, the Mode tiles truncate in de and fr, the four Mode glyphs don't match each other, the off switches are faint, the dark stage tint is muddy, and the heatmap stops short of the card's edge. |
| Home, Windows | 6.0 | **6.5** | Better, with the same structure as macOS. The default now shows 1.5 Recent rows (was 0). But the narrow size has a broken chart, the checklist's progress ring has no track and reads as a spinner, the first-run checklist stacks under the intro even where macOS sets it beside the intro (zh), the key cap still reads "Droite Alt" / "Rechts Alt", and the stage gradient shows diagonal 8-bit banding. |

8+ is not reached on either platform. **KEEP and polish.** The structure (stage, tiles, Recent, Modes, Activity) is right, and every
setting and figure is still there. The remaining defects are local, and the biggest gains come from density at the default size and from finish.

## Must-fixes (visual defects)

1. **Windows narrow: the 30-day bars collapse to hairlines.** Platform: Windows. Pictures: `windows/en-light-used/narrow-en-home.png`
   and `de-dark/narrow-de-home.png`. The chart is about 120 px wide and each bar is about 1 px.
   Cause: in `HomePage.cs` `InUseStage().Fit` (about line 510), narrow sets `chart.Width = double.NaN` with `HorizontalAlignment.Left`.
   The `Canvas` has no desired width, so the control shrinks to the width of its "Last 30 days" label.
   Change: always set `chart.Width = Math.Min(TrendChart.ColumnWidth, width)`. Keep it Left-aligned in narrow.
2. **The Mode tiles truncate in de and fr even at the wide size.** Platforms: both. Pictures: `macos/de-dark/wide-de-home.png`
   ("Auswahl bearb…", "Meinen Stil lern…", "Während Sie sprec…") and `fr-dark/wide-fr-home.png` ("Modifier la séle…", "D'après ce que vou…").
   Code: `Components.swift` `ModeTile` and `Components.cs` `ModeTile` (both `lineLimit(1)` / `MaxLines = 1`).
   Change: let the caption wrap to 2 lines (`lineLimit(2)` / `MaxLines = 2`, `TextWrapping.WrapWholeWords`), keep the title on 1 line,
   and keep `minHeight` 72. Also shorten the de/fr titles in `i18n/strings.json`: "Auswahl bearbeiten" → "Auswahl ändern",
   "Meinen Stil lernen" → "Stil lernen", "Modifier la sélection" → "Modifier", "Apprendre mon style" → "Mon style".
   Those strings are shared with Components (WO-37 owner).
3. **The four Mode glyphs don't match.** Platform: macOS. Picture: `macos/en-light/wide-en-home.png` (zoomed).
   `translate` is a filled two-bubble glyph about 32 pt wide that spills past its 24 pt frame, while `text.cursor`, `text.bubble` and
   `wand.and.stars` are thin outline glyphs of about 18 pt. In dark, Live preview's graphite hue reads as disabled.
   Code: `Components.swift` `HomeMode.symbol` and `ModeTile`'s `Image`.
   Change: use the outline set at one size, `.symbolVariant(.none)`, `.frame(width: 24, height: 24)` with
   `.imageScale(.medium)`. Replace `translate` with `character.bubble`. Windows uses one Fluent outline set already.
4. **The off switches are almost invisible.** Platform: macOS. Picture: `macos/en-light/wide-en-home.png`. The off track is
   #E1E1E2 on white, about 1.3:1. Four of them sit side by side, so the row looks disabled.
   Code: `DesignSystem.swift:57` `Brand.switchOff` (light 0.14).
   Change: raise light to 0.24 and dark to 0.28, or add a 1 pt `cardBorder` stroke to the off capsule in `InkSwitchStyle` (about line 981).
   This is a token change (WO-37 owner) and it helps every page.
5. **The heatmap doesn't reach the card's trailing edge.** Platform: macOS. Pictures: `macos/en-light-used/wide-en-home.png` and
   `en-dark/wide-en-home.png`. The left inset is 48 but the right gap is about 70. In `HomePage.swift` `ActivityHeatmap.Metrics`,
   the 53 weeks × 13 pt are rounded down, which leaves about 50 pt over.
   Change: drop `.rounded(.down)` on `fitting` so the cell is 13.96, capped at 14. Or spread the leftover into `gap`.
   Also put the Less/More legend in the header's trailing slot, as §4.2 asks, instead of under the grid.
6. **Windows key names are in the wrong order: "Droite Alt", "Rechts Alt".** Platform: Windows. Pictures:
   `windows/fr-dark/wide-fr-home.png` and `de-dark/narrow-de-home.png`, on the key cap and the sidebar chip.
   The Shortcut page was fixed (`ShortcutPage.Face`), but `Input/Hotkey.cs:121-130` `DisplayName` still prefixes "Right ".
   Change: build the name with one localized pattern per side ("Alt droite" / "Alt rechts" / "右 Alt"), e.g. a new key
   `"{key} (right)"` or a per-language order flag, so Home, the chip and the panel all agree.
7. **"0,22 $US" renders with "US" as a small grey unit.** Platforms: both. Picture: `fr-dark/*-fr-home.png`, the This month tile.
   Code: `FigureRuns.split` (`Components.swift` about line 230; `Components.cs:201`).
   Change: count a run of 1–3 capital letters that touches a currency symbol as part of the number run.
8. **The Windows checklist ring reads as a spinner.** Platform: Windows. Pictures: `windows/en-light/settings-en-home.png` and
   `zh-light/settings-zh-home.png`. The `ProgressRing` has no track and is clipped to a half arc.
   Code: `Components.cs:728` `SetupChecklist`.
   Change: add `Background = Ui.Brush("ControlStrongStrokeColorDisabledBrush")` (or the tile fill) so the full track shows, as on macOS.
   Also give "Fix" the same small subtle style on both platforms: Windows has a 32 px bordered button, macOS a 20 pt chip.
9. **The Windows first-run checklist stacks where macOS sets it side by side.** Picture: `windows/zh-light/settings-zh-home.png`
   against `macos/zh-light/...`. Windows uses a fixed threshold (`FirstRunStage.Fit`, about line 587:
   `width >= NarrowWidth - 2*FeaturePadding`), while macOS uses `ViewThatFits`.
   Change: measure the intro as `InUseStage.Fit` does (`left.DesiredSize.Width + XL + 300 <= width`).
   On both platforms, cap the intro's line at 300 and let it wrap (drop the `.fixedSize(horizontal: true…)` on `intro`,
   `HomePage.swift` about line 345). Then en and de fit side by side at the default size too, which saves about 110 px and brings Try-it up.
10. **The stage tint is muddy.** Platform: dark, and banded on Windows. Pictures: `*/en-dark/settings-en-home.png` show an olive-brown
    wash over #2A2A2D. In `windows/en-light-used/settings-en-home.png` the band's fade shows diagonal steps (pixels step 1/255 every
    about 6 px). Code: `StageBand` (`HomePage.swift` about line 197) and `HomePage.cs` `StageBand` (about line 363).
    Change: in Dark, use a radial glow from the top-leading corner (`RadialGradient`, end radius at about 45 % of the width) at 12 %, instead of a linear wash over grey.
    On Windows add a mid stop at 40 % opacity at x=0.3 so the ramp is shorter and steeper, with less banding.
11. **"Modes" is an orphan caption.** Platforms: both. It is a grey 11 pt label outside any card, while Recent and Activity have
    headline titles inside their cards (`ModesRow`, `HomePage.swift` about line 525; `ModesRow()` in `HomePage.cs` about line 761).
    Change: use the same `headline` title as the other sections (13/14 semibold, primary), 8 above the tiles.
12. **Small items.**
    - The first-run checklist lost the provider's name: 2.14.1 said "No API key for OpenRouter", now it says "Add an API key".
      Fix: pass `issue.text` as the row's tooltip, or as the title when it is blocking (`checklist()`, `HomePage.swift:109`).
    - The This month tile has no clue that it opens anything. Fix: add a trailing `chevron.down` in the caption.
    - macOS live `wide-*` came out 677 px tall instead of 1000, and History did the same, so this is a capture/minimum-height issue
      (summary.md), not Home's layout.

## Design changes that lift the score most

- **D1. One compact stat strip below 760 instead of 2 × 2 tiles (both platforms).** At the default size the 2 × 2 grid costs 240 px
  for four numbers, and each tile is two-thirds empty. Draw one card with four columns (label, 28 pt figure, trend) as 2.14.1 did,
  with hairline separators. Keep separate tiles only at ≥ 760.
  - Gain: about 120 px. The default then shows 5 Recent rows on macOS and about 3.5 on Windows (now 3.5 / 1.5).
  - Where: `TileGrid` / `StatTiles` in `HomePage.swift` (lines 375–475) and `TileGrid` / `StatTiles` in `HomePage.cs` (lines 634–720).
  - The Mode tiles can stay 2 × 2, or become a 4 × 1 "compact" row (56, `ModeTile.CompactHeight` exists already).
- **D2. Fill the stage band's middle at wide sizes.** At 1600 the band holds the hero at the left, the bars at the right and about 420 px
  of nothing between them. Two options:
  - widen the bars to fill the space (`TrendChart.width` = band width − hero − 32, cap 560), so 30 days read as a real chart; or
  - put today's figures there ("433 words today · 6 dictations") in `title3`.
  In narrow, stretch the bars to the band's width instead of 320 left-aligned.
- **D3. Make Recent the daily surface.** Put the target app's icon at each row's leading edge (16 pt, from `DictationRecord.app`),
  and hover actions (Copy, Open in History). Show 5 rows, or 8 at wide. This was the round-9 "feed-first" idea, and it is not built yet.
  It is the step that would take Home from "a nice dashboard" to something used daily (8+).
- **D4 (cheap).** Start the heatmap at the first active month when there is less than a year of data, with at least 26 weeks.
  In the samples, January to May are a wall of grey.

## Settings and figures check (vs 2.14.1)

Nothing is missing. Present: hotkey line, Open Scratchpad, Time saved with its "?", 30-day bars, words/today (month as tooltip),
speed/ratio, dictations/streak/longest, heatmap (bubbles, today ring, legend), Recent with History ›, setup issues with Fix,
Try it, the three tips, unpriced notice with Set prices. Spend's today, split, all time, help text and Set prices now live in the
This month popover/flyout (`SpendDetails`, both platforms): reachable, one click deeper. Limit bar on the tile. One regression:
the provider's name in the first-run API-key step (must-fix 12).

## Verdict

**KEEP and polish.** Order: must-fixes 1, 2, 6, 9 (broken/truncated) → D1 (density) → 3, 4, 5, 8, 10 (finish) → D2, D3.
Expected after that: macOS 7.5–8, Windows 7–7.5. **T1 (snapshots, WO-42):** add `bottom-en-home.png` on both platforms and a
Windows wide picture ≥ 1280 wide; today the Windows Modes row, Activity card and 4-across tiles are never seen.
