# WO-119 … WO-122: batch B of round 20 (report)

*Worker, 2026-12-22. Branch `claude/r20-b`, from `claude/judge-17a` @ `e45f0a07`. One commit per order (plus a one-line
fix to WO-119's), pushed once. Swift wasn't built (no Swift toolchain on Linux): every Swift line was re-read for
explicit `self` in closures, types and SwiftUI API names. The WinUI app was compiled (`-t:Compile`). The evidence below
comes from 3.17.0's CI artifacts (run 51042306925, `snapshots-windows-x64`, `snapshots-macos-arm64`), measured in the
pictures. The new pictures come from this branch's CI run.*

## Checks (local, Linux)

| Check | Result |
|---|---|
| `python3 i18n/check.py` (twice) | 1053 strings, 7 languages, 0 problems. `TranslationsJSON.swift` regenerated for the new key |
| `python3 scripts/ci/test_design_tokens.py` | 32 tests OK |
| `scripts/ci` unittests | 136 tests OK |
| `dotnet test windows/tests/TypelessCore.Tests` | 752 passed, 9 skipped, 0 failed |
| WinUI compile | Build succeeded. Its 4 warnings were all there before this branch (CS0108 ×3, CS8602 in `SessionController`) |
| `git diff --stat origin/main --` Prompts.swift, Prompts.cs, AudioRecorder.swift, Audio/AudioRecorder.cs | empty |

`scripts/ci/trim-allow.txt` is not edited (batch A's file). **At the merge, delete its three `onboarding-fr-4.png`
lines.**

## WO-119: Windows onboarding (`OnboardingWindow.cs`)

**The link.** The app's `App.xaml` sets `AccentTextFillColorPrimaryBrush` and its ramp to ink (#232326 light,
#F4F4F6 dark). So "use AccentTextFillColorPrimaryBrush" alone would still draw ink. `LinkColours` builds that ramp
the way WinUI's default dictionaries do, from the system's own accent (`UISettings.GetColorValue`). In light: rest
Dark2, pointer over Dark3, pressed Dark1. In dark: Light3, Light3, Light2. It sets the ramp as per-theme
`ThemeDictionaries` on the link, so a theme change takes effect. If the accent has no colour in it (channels less than
24 apart), the ramp falls back to Windows' default blue: #004275 rest in light, #A6D8FF in dark. In high contrast the
template's system colours stay. The underline under the pointer is as before. The key step's ink "Create one at …"
link (its ↗ glyph) is unchanged.
*Expected sample* on a runner with Windows' default accent: light ≈ RGB 0,66,117, dark ≈ RGB 166,216,255, against
the ink RGB 35,35,38 before. The CI picture will confirm it.

**The gesture lines.** I measured the 3.17.0 picture (`windows/fr-light/onboarding-fr-4.png`). The cards are 190 wide
and the text already wraps at about 166, the card less 12 a side. `squeezed.txt`'s 140/146/155 are each text's widest
line: a stretched WinUI `TextBlock` reports its text's width as `ActualWidth`, not its slot's. "Maintenez le raccourci"
+ " pendant" needs about 169, so French took 4 lines at 166. Doing exactly what the order says would change nothing.
So two changes:
- `GestureCard`: the name and the line get an explicit `Width` of the card's width less its border and `Space.M` a
  side, set in the card's `SizeChanged` (the card's width comes from its grid column, so this can't loop). They wrap
  there and are centred across it, and the probe now sees the column (≥ 160), not the widest line.
- The step's side padding goes from `Space.L` to `Space.S`. Windows' client area is 624 against macOS' 640, so the
  cards go from 192 to about 197, the same as macOS', and the text from 166 to about 171. By the pixel measurements,
  French's first line takes 3 lines from about 169.

The step's height doesn't change (the panel is top-aligned in its scroller). Cards with 3 lines instead of 4 are
shorter, and the space under them takes the difference. The "More" line gets 16 more room. In en/de/zh it's already
one line, so only the widths change there.

## WO-120: Apps names a spoken language in the UI language (both `AppsPage`s)

- `languageName` / `LanguageName` (the summary, a closed pop-up's value, "Default (…)") use WO-111's table
  (`TranslationLanguage.localizedName()`): "英语", "Englisch", "anglais". The spoken language codes are the same as
  the table's, except Chinese. That table has "Simplified Chinese", the written form, so the spoken language is a new
  string `L("中文", "Chinese")`, translated (ja 中国語, ko 중국어, es chino, pt chinês, ru китайский, fr chinois,
  de Chinesisch).
- `nativeLanguageName` / `NativeLanguageName` keep the native names for the pop-up's list.
- macOS: `SheetPopUp` already has a separate `value:`, so only the list's items changed.
- Windows: a `ComboBox` shows its selected item when closed. Its items are now `ComboBoxItem`s whose text is the UI
  language's name when closed and the native name while the list is open (`DropDownOpened` / `DropDownClosed`).
  After the swap back, the selection is set again under a guard, so the closed box picks up the new text without
  saving anything. `SelectionChanged` ignores the guard's −1 and the re-set.
- Expected: `default-zh-apps.png` reads "整理：标准 · 英语 · 自定义整理偏好", and `default-de-apps.png` reads "Englisch".
- There are no page tests to add cases to: the AppsPages are in the app targets, which no test project reaches. The
  names come from the table that `testdata/translation-name-cases.json` already covers.

## WO-121: Windows details

**AI providers' gap** (`AIProvidersPage.cs`). The cause is a bug, not a spacing value. The spend line's
`ContentControl` started out Visible, and `RefreshSpend` returns early when the text is unchanged (null == null). So
with no spend, an empty but visible child took the body's 24 of spacing. That put the banner 48 under the title
instead of `Sheet.TitleBottom` (24). Measured in 3.17.0: title bottom y≈75, banner top y=127. The control now starts
Collapsed. With a spend line, nothing changes: the line sits `TitleBottom` under the title, and the banner follows at
the body's 24. Expected: the banner top is about 24 under the title's bottom, well within 44 of its baseline (y≈63).

**The number box** (`GeneralPage.cs`, Maximum recording only). The width comes from `MinutesWidth()`: the field's
padding (8), "999", the unit's margins (2 × 4), the widest unit of the 9 languages ("分钟", "min", "分", "분", "мин",
"Min."), the stepper (16) and the right padding (4). Each is measured with `TextFit` in the row title's font, rounded
up to the 4-px grid, plus 4. Expected: about 92, against 140 before. Typing speed's field keeps its 140, which
"Wörter/Min." needs. So the minutes box is no wider than the typing-speed box in every language. The unit list copies
strings.json's "min", which the app can't read: `Translations` is internal to TypelessCore. If that translation
changes, this list must change too.

## WO-122: Scratchpad and HUD

**Scratchpad.** Measured in 3.17.0, "Call Sam back about the contract." is about 210 wide on macOS (headline 13
semibold) and about 221 on Windows (Segoe 14 semibold). The rows' text columns are about 199 (macOS) and 216
(Windows). So it doesn't fit on either. macOS' "Call Sam back about / the contract." isn't a narrow wrap either. AppKit
moved "the" down so that "contract." wouldn't stand alone on the last line. The list is now 256 wide on both apps
(`ScratchpadMetrics.sidebar`, Windows `ListWidth`), so the text columns are about 215 and 232. The title still wraps at
the row's width less its padding, two lines at most, then "…". macOS' `contentMinSize` follows: sidebar + 360, so 616
(600 before). Windows' minimum width (600) leaves the editor 344.
*Risk:* the macOS snapshot's fallback path (`UISnapshots.swift:213`, batch C's file) still lays the sidebar out at
220. 3.17.0's picture came from the real window, so the fallback isn't in use.

**The long answer's fade.** The answer is in `AskCard.swift` / `AskCard.cs`, not in `HUD.swift` / `HudWindow.cs`
(`hud-answer-long.png` is the Ask card). So those two files changed, which the order's file list doesn't name. No other
batch lists them.
- macOS: the scroll view gets a mask, 12 (`Space.m`) of gradient at each edge that fades. The edges come from the
  geometry that `onScrollGeometryChange` already reads: top while `offset > 1`, bottom while it isn't at the end.
- Windows: XAML has no opacity mask. The answer's own brush is a `LinearGradientBrush` in the text's coordinates
  (`Absolute`), with stops at the viewport's edges. It is set again on each `ViewChanged`, including intermediate ones,
  so it moves with the scroll, and on the scroller's and the text's `SizeChanged`. The plain colour, or the secondary
  one while a follow-up is heard, is read from the text (`Plain()`, then its `SolidColorBrush`) once it's in the
  window. It's read again on a theme change and when listening starts or ends (`Recolor`).
- Expected: `hud-answer-long.png` (scrolled to the end) fades at the top and not at the bottom. `hud-answer.png` (it
  fits) has no fade.

**Windows "Finishing…"** (`HudWindow.cs`). The notice is a capsule of its own, 28 tall and 8 from the capsule.
It sits above the capsule, or below when the capsule hangs from its top (the preview's side). The window is 44 + 8 + 28
= 80 tall (the existing `MaxHeightDips`). Its region is the union of the capsule's 44-tall round rect, on its anchored
side, and the notice's, centred, with the gap cut away (`CombineRgn`, a local P/Invoke in `HudWindow.cs`). The window
grows away from its anchored edge, so the capsule and its buttons stay where they were.

**The finishing ring** is drawn in the level bars' colour on both apps: the primary text colour, as `LevelColor()` /
`Color.primary.opacity(0.9)`. Before, it was the ink accent. It stays 2 wide. The working ring (■) is unchanged.

**Risk to the acceptance picture.** `CaptureHud` (`UISnapshots.cs`, batch C's file) draws the window's whole client
area as one rounded rectangle filled with the backdrop's shade, with the content on top. It doesn't know the window
region. So `hud-finishing.png` will show one 80-tall rounded shape with the notice's text above the controls. It won't
show the 44-tall capsule with a gap and a separate notice, as the screen does. In the picture, the controls are 44 tall
and sit at the shape's anchored edge. To have the picture show the gap, `CaptureHud` must cut to the window's region
(`GetWindowRgn`) or use the layout's two parts. That change is in a file batch B can't touch.

## Files

`windows/src/OpenTypeless/UI/OnboardingWindow.cs`, `macos/Sources/OpenTypeless/AppsPage.swift`,
`windows/src/OpenTypeless/UI/Pages/AppsPage.cs`, `windows/src/OpenTypeless/UI/Pages/AIProvidersPage.cs`,
`windows/src/OpenTypeless/UI/Pages/GeneralPage.cs`, `macos/Sources/OpenTypeless/ScratchpadWindow.swift`,
`windows/src/OpenTypeless/UI/ScratchpadWindow.cs`, `macos/Sources/OpenTypeless/HUD.swift`,
`windows/src/OpenTypeless/UI/HudWindow.cs`, `macos/Sources/OpenTypeless/AskCard.swift` (not in the order's list),
`windows/src/OpenTypeless/UI/AskCard.cs` (not in the order's list), `i18n/strings.json` (+1 key "Chinese"),
`macos/Sources/TypelessCore/TranslationsJSON.swift` (regenerated).
