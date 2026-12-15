# WO-49 report: menu-bar panel / tray flyout, onboarding, window chrome, identity

Review: `docs/evolution/reviews/round-9b-judge-panel-onboarding-chrome.md`. Branch `claude/wo-49`.

## What changed, by must-fix (both platforms unless noted)

| # | Fix | macOS | Windows |
|---|---|---|---|
| 1 | Onboarding watermark | Removed from `Stage` (the wash stays). No size or place cleared the centred 520-pt column, so this takes the review's last option. | `_watermark` removed from the root and `RenderWash`. |
| 2 | Dark primary button looked disabled | New `InkButtonStyle` (DesignSystem.swift): ink fill, `onInk` text, so it is dark in Light and light in Dark, at least 120 wide, 40 % when disabled. The four onboarding footer buttons use it in place of `.borderedProminent`. `accent.system` is unchanged, because AppKit draws white on it (checkboxes, default buttons) and #A9A9AE would carry white at only 2.3:1. | Already a light accent button in Dark. Nothing to change. |
| 3 | Stray title-bar hairline | `SidebarToolbar` returns `[.sidebarTrackingSeparator]` only under `OPENTYPELESS_SETTINGS_OPEN=legacy`, and `[]` otherwise. The value is read in the toolbar class itself, because `SettingsOpenTrace` is `@MainActor`. | n/a |
| 4 | Mode tiles: "on" invisible in Light, glyphs dim in Dark | On: ink at 10 % (14 % on hover) inside a 1.5-pt ink ring. The glyph is `HueGlyph.color(page)`. | On: ink at 10 % inside a 2-px ink ring, with padding that gives the pixel back. The ring and fill hold on hover and press (`ButtonBackgroundPointerOver`/`Pressed`, `ButtonBorderBrush*`). The glyph is `Hue.Glyph(rgb, theme)`. High contrast keeps the system brushes. |
| 4/B | Dark hue ramp | New tokens `hue.<page>.dark` (7) in `HueGlyph`, plus `HueGlyph.dark(_:)` / `color(_:)` | The same tokens in `Hue.*Dark`, plus `Hue.Lifted` / `Hue.Glyph` |
| 5 | de/fr titles truncate | The title can take 2 lines with `fixedSize(vertical)`. The tile is at least 52 and grows, each row as tall as its taller tile. The caption stays on 1 line. | `MaxLines = 2` with wrap. The tile stretches to its grid row. |
| 6 | Light sidebar too grey | `surface.sidebar` light 0xE9E9EC → 0xEEEEF1 | n/a (macOS-only token) |
| 7 | Mark circle invisible in Light | (already visible) | `ControlAltFillColorTertiaryBrush` (falls back to `ControlFillColorTertiaryBrush`) with a 1-px `CardStrokeColorDefaultBrush` border |
| 8 | Undo used the Enter glyph | (arrow.uturn.backward already) | A drawn u-turn arrow, `UndoArrow()`: a 16 × 16 Path with 1.5-px round strokes in the text colour. The bundled font has no undo arrow (see below). |
| 9 | Hand cursor on the Tap card; Esc's heavier lip | The overlay is dropped. "Tap once" is the key inside a 2-pt ink ring at 30 % (`LargeKey(tapped:)`). Esc is now `LargeKey(caps: ["esc"])`. | `HeldKey.Tapped` draws the same ring (ink 30 %, system text colour in high contrast). Esc is now `new HeldKey(["Esc"])`, the same component as the two Alt caps. |
| 10 | 16-px unwashed band | The cause was the watermark. It stood 16 px past the window's top edge, so `RenderTargetBitmap` drew a taller picture (628 against a 611 content height) with an unwashed strip. With the watermark gone, the picture is the content. `_wash` already spans all four rows, the 40-px title bar included. | |
| 11 | Setup banner differs by platform | `Banner` with `Brand.warning` at 12 % behind it, and Fix as `InkButtonStyle(prominent: false, large: false)`: ink text in an ink hairline | `SetupNotice`: a warning glyph, the text (wrapping), and Fix in its own trailing column on one line, on `Brand.Warning` at 12 % with the card's hairline. It replaces the InfoBar for setup issues only. The failed and update notices keep `NoticeBar`. |
| 12 | Small issues | Paste last uses the outline `clipboard`. "→ English" is named in the app's language (`languageName`, 9 new strings). The header pill is removed (the hold card says the state, and "Recording" is in `Brand.voice` there). | The header gear is `IconSize.Large`. The same `LanguageName`. The header pill is removed, with an amber "Recording" headline. |

Tests: `scripts/ci/test_design_tokens.py` now requires `hue.*.dark` on both platforms. Each lifted hue must stay within 5° of its page hue, be lighter than it, reach ≥ 4.5:1 on the macOS and Windows dark cards and ≥ 3:1 on an on tile (ink at 10 % over #2A2A2D). The Light sidebar must be a single step under the canvas (≤ 1.06:1, darker in both modes). i18n: 9 language names appended, and TranslationsJSON.swift regenerated.

## Not done, and changes needed in files I don't own

- **Bundled Undo glyph (must-fix 8, the proper fix).** In `windows/scripts/make-icon-font.py`, add `("ArrowUndo", "arrow_undo")` to `ICONS` and run it. That regenerates `Glyphs.cs` and `FluentIcons.ttf`. Then, in `PopoverWindow.cs` `Band()`, replace `BandCommand("", …, content: UndoArrow())` with `BandCommand(Glyphs.ArrowUndo, …)` and delete `UndoArrow()`.
- **Windows nav glyphs in Dark (must-fix 4).** In `windows/src/OpenTypeless/UI/Components.cs`, `PageHue.Brush(page)` should become theme-aware: `Brand.HighContrast ? … : new SolidColorBrush(Brand.Rgb(Hue.Glyph(Rgb(page) ?? Brand.Ink.Light, theme)))`, with a `theme` parameter. Then `SettingsWindow.xaml.cs` lines 294–295 and 459 should pass `Brand.ThemeOf(icon)` and re-run on `ActualThemeChanged`. The HomePage ModeTile (WO-44) should do the same on both platforms (macOS: `HueGlyph.color(page)` in place of `PageHue.color(page)` for glyphs).
- **Providers attention dot (12).** macOS sidebar in `SettingsWindow.swift` (outside the `SidebarToolbar` items): 8 pt `Color.orange` in place of the 6 pt mustard. Windows `SettingsWindow.xaml.cs`: an `InfoBadge` (attention style, with an icon) in place of the 4 px dot.
- **Other `.borderedProminent` buttons in Dark** (`GeneralPage.swift:315`, `HistoryPage.swift:140`, `StylePage.swift:681`) still take the grey `accent.system`. Each can use `.buttonStyle(InkButtonStyle(large: false))`.
- DESIGN.md / design-direction-round9.md still describe the onboarding watermark. They need a line saying it is gone (round 9b).

## Build risks (no toolchain here)

- Swift: `InkButtonStyle` (a ButtonStyle with an inner View that reads `@Environment(\.isEnabled)`, the same pattern as `HoverButtonStyle`); `HueGlyph.dark` switches on `UInt32` against `Hue.*` constants (expression patterns); `.frame(minWidth: large ? 120 : nil)`; `Image(systemName: "clipboard")` (SF Symbols 4, macOS 13+; the app targets 26). `SidebarToolbar.items` is a non-isolated `static let` of `[NSToolbarItem.Identifier]`.
- C#: `ControlAltFillColorTertiaryBrush` is read through `Palette.Resource` with a fallback. The resource keys `ButtonBackgroundPointerOver`/`Pressed` and `ButtonBorderBrushPointerOver`/`Pressed` are WinUI's own. `PathFigure`/`LineSegment`/`ArcSegment`/`PenLineJoin` are in `Microsoft.UI.Xaml.Media`. `new HeldKey(["Esc"])` is a collection expression into `IReadOnlyList<string>` (C# 12). The `is not { } rgb` pattern sits inside `||` in a conditional.
