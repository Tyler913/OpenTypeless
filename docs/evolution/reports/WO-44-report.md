# WO-44 report: Home, round 9b fixes

*Worker, 2026-12-14. Branch `claude/wo-44`, from `4d27125` (round-9b reviews). Review:
`docs/evolution/reviews/round-9b-judge-home.md`. Both platforms. No Swift or .NET toolchain here, so nothing was built:
CI is the first build. `python3 i18n/check.py` (827 strings, 0 problems), `python3 scripts/ci/test_design_tokens.py`
(30 tests) and `(cd scripts/ci && python3 -m unittest discover -p 'test_*.py')` (104 tests) pass.*

Files changed: macOS `HomePage.swift`, `Components.swift` (`ModeTile` only); Windows `UI/Pages/HomePage.cs`,
`UI/Components.cs` (`ModeTile` only), `Input/Hotkey.cs`; `i18n/strings.json` (two keys appended) and the regenerated
`TranslationsJSON.swift`. No settings row title changed, so the settings index and its test cases are untouched.

## 1. Must-fixes done

| # | Fix | macOS | Windows |
|---|---|---|---|
| 1 | Narrow 30-day bars collapsed to 1 px | (was fine) chart now `maxWidth: 560` under the figure | `InUseStage.Fit` always sets a width: beside the figure `min(560, room)`, under it `min(560, band width)`, Left |
| 2 | Mode captions cut in de/fr | `ModeTile` caption `lineLimit(2)`, title one line, 8 pt vertical padding, min height 72 kept | `ModeTile` caption `MaxLines = 2`, `WrapWholeWords`; the body is now a Grid (glyph Auto, words Star), because a horizontal StackPanel gave the caption infinite width and it could never wrap |
| 3 | Mode glyphs don't match | `ModeTile` image: `.symbolVariant(.none)`, `.imageScale(.medium)`, a 24 × 24 frame; Home passes `character.bubble` for Translate (see §3) | one Fluent outline set already |
| 5 | Heatmap short of the card's edge; legend under the grid | `Metrics`: the cell is no longer rounded down (13.96, cap 14). The legend (`ActivityLegend`, 11 pt squares) is the Activity card's header trailing slot; the "?" moves into the grid's empty top-left corner (an overlay outside the VoiceOver element, so the keyboard still reaches it) | `MetricsFor` without `Math.Floor`; `ActivityHeatmap.Legend(theme)` in the `SectionCard` trailing slot; the "?" at the grid's top-left in the content Grid; the footer row is gone and `MinHeight` is the month row plus seven rows |
| 6 | "Droite Alt" / "Rechts Alt" | — (see §3) | `Hotkey.ModifierName` builds the name with one pattern per side, `L($"右 {key}", $"Right {key}")` / `Left {key}`: fr "Alt droite", de "Alt rechts", es "Alt derecha", ru "Правый Alt", zh "右 Alt" (unchanged). New `Hotkey.ModifierParts(keyCode)` gives (key, isRight) for callers that draw the side apart |
| 9 | First-run checklist stacked on Windows | the intro's line wraps at 300 (`.frame(width: 300)` beside the checklist, full width when stacked); `ViewThatFits` then sets both side by side wherever the hotkey line and 300 fit | `FirstRunStage.Fit` measures the intro with its line capped at 300: side by side when `intro + 32 + 300 <= width`; the line's cap is lifted when stacked |
| 10 | Muddy dark tint, Windows banding | Dark: `RadialGradient` from the top-leading corner, 12 %, end radius 45 % of the width. Light: a 40 % stop halfway (kept in step with Windows) | Dark: `RadialGradientBrush` from (0,0), 12 %, `RadiusX` 0.45 and `RadiusY` kept round on `SizeChanged`. Light: a 40 % stop at offset 0.5 |
| 11 | "Modes" an orphan caption | `headline`, primary, 8 above the tiles | `TextRole.Headline`, primary, 8 above |
| 12 | Checklist lost the provider's name | the key step's title is the issue text while it blocks ("No API key for OpenRouter") | same |
| 12 | This month gives no clue it opens | a `chevron.down` at the tile's top-right (on the label's line), after the label in the strip | `ChevronRight` turned 90°, same places |

## 2. Design changes done

- **D1, stat strip under 760 (both).** Under `PageFrame.narrow` / `NarrowWidth` the four tiles become one card with four
  columns (label, `stat` figure, trend, the limit bar) between inset hairlines, at least 104 tall; ≥ 760 keeps the
  tiles. The figures and tooltips are shared between the two forms; This month's column is the same button with the
  same popover/flyout. macOS picks by `onGeometryChange` width, Windows swaps the host's child on `SizeChanged`.
  Expected gain about 120 px at the default size. The mode tiles stay two by two under 760.
- **D2, bars fill the band (both).** Beside the figure the chart takes the room left, 320–560, against the trailing edge;
  bars up to 16 wide (was 10). Narrow: as wide as the band up to 560, from the left.
- Not done: **D3** (app icons and hover actions in Recent: needs an app-icon lookup on both platforms, too risky without
  a build), **D4** (start the heatmap at the first active month: fewer weeks would leave the grid short of the edge
  again, against must-fix 5).

## 3. Changes needed in files I don't own (exact)

1. **Must-fix 2, shorter titles** (`i18n/strings.json`, existing values, not append): "Edit selection" de "Auswahl
   ändern", fr "Modifier"; "Learn my style" de "Stil lernen", fr "Mon style". Then `python3 i18n/check.py`.
2. **Must-fix 3, Translate glyph** (`Components.swift` `HomeMode.symbol`): `case .translate: return "character.bubble"`.
   Then drop `ModesRow.symbol(_:)` in `HomePage.swift` and pass `mode.symbol` again. The menu-bar panel
   (`MenuPopover.swift:128`) uses `HomeMode.translate.symbol` and still shows the filled glyph until then.
   Also: Live preview's graphite hue reads as disabled in Dark (`PageHue` for `.general`), WO-37's to judge.
3. **Must-fix 4, off switches** (`DesignSystem.swift:57`, and `DesignSystem.cs` for token parity): `switch.off`
   `lightOpacity: 0.24, darkOpacity: 0.28`; or a 1 pt `cardBorder` stroke on the off capsule in `InkSwitchStyle`.
4. **Must-fix 7, "0,22 $US"** (`FigureRuns.isNumeric` in `Components.swift` and `IsNumeric` in `Components.cs`): treat a run
   of 1–3 ASCII capitals as number when it touches a currency symbol (the character before the run, or after it, is a
   currency symbol, scanning across the run). Sketch (C#): `if (char.IsAsciiLetterUpper(c)) { int a = i, b = i; while (a > 0 && char.IsAsciiLetterUpper(text[a - 1])) a--; while (b + 1 < text.Length && char.IsAsciiLetterUpper(text[b + 1])) b++; if (b - a < 3 && ((a > 0 && IsCurrency(text[a - 1])) || (b + 1 < text.Length && IsCurrency(text[b + 1])))) return true; }`; the same in Swift with `Character.isASCII && isUppercase`.
5. **Must-fix 8, Windows checklist ring** (`Components.cs` `SetupChecklist`, about line 728): give the `ProgressRing` a
   track, `Background = Palette.Theme("ControlStrongStrokeColorDisabledBrush")` (or the tile fill), as macOS draws it; and
   give "Fix" the small subtle style on both (Windows today a 32 px bordered button, macOS a 20 pt chip).
6. **Must-fix 6 on macOS and the onboarding key** (consistency with the Windows change):
   - `macos/Sources/OpenTypeless/Hotkey.swift:96` `modifierName`: build `right`/`left` names as
     `L("右\(symbol)", "Right \(symbol)")` / `L("左\(symbol)", "Left \(symbol)")` (keys "Right {0}" / "Left {0}" now
     exist with every translation), so French reads "⌘ droite" as Windows reads "Alt droite".
   - The onboarding's large key splits the side off by prefix, which only matches English and Chinese after this
     change: Windows `OnboardingWindow.LargeKey` (line 107) and macOS `Onboarding.largeKey` (line 81). In other
     languages the key face shows "Alt droite" whole with no side line; correct but not as designed. Better: build
     the face from the hotkey itself, as `ShortcutPage.Face` does, e.g. on Windows
     `Hotkey.ModifierParts(key.KeyCode) is { } p ? (p.Key, p.Right ? L("右", "Right") : L("左", "Left")) : …`.
   - The keys "Left " / "Right " stay in use (onboarding prefix matching, macOS `Hotkey.swift`), so they are not removed.
7. **T1 (WO-42):** a `bottom-en-home.png` on both platforms and a Windows wide picture ≥ 1280: the Windows Modes row,
   the Activity card with its new header legend, and the strip/tiles switch are still never pictured.

## 4. Build risks

- **Windows `RadialGradientBrush`** (`Microsoft.UI.Xaml.Media`): not used elsewhere in the repo. I rely on WinAppSDK's
  `Center`, `GradientOrigin`, `RadiusX`, `RadiusY` and the read-only `GradientStops` collection (`.Add`). If CI rejects
  it, fall back to the Light branch's `LinearGradientBrush` in Dark.
- **Windows local functions** in `StatTiles` (`SpendButton`, `LimitAccessory`, `Tiles`, `Strip`, `Lay`): names chosen
  not to shadow any enclosing local (CS0136).
- **Swift generic statics:** `StageBand` is generic, so its new constants are computed (`static var { }`), not stored.
- **SwiftUI layout:** `StatTiles` switches form on `onGeometryChange` (as `AppsPage` does), starting from the wide
  form; one frame may show tiles before the strip at a narrow width. `ModeTile`'s caption uses
  `fixedSize(horizontal: false, vertical: true)` inside the tile's 72 pt minimum.
- The heatmap's cells are now fractional (13.96): squares sit on sub-pixel positions on both platforms.
