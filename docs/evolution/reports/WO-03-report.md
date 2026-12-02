# WO-03 report: design tokens and visual identity ("Ink & Ember")

*Worker, 2026-12-02. Branch `worktree-agent-a3d1a578cff86a584`, based on `claude/sleepy-hawking-y2phfy` (739b57f).*

## Summary

Both platforms now have one token set with identical values, enforced by a new CI test:
- the colour roles `ink`, `onInk`, `voice`, `voiceFill`, `caret` and `warning`;
- the HUD colours and the keycap colours;
- six text styles plus the reading size, and `IconSize`;
- `Space`, `Radius` and `Motion`, with a Reduce Motion flag;
- the brand mark as a reusable `VoiceBars` view.

On both platforms the app accent is now ink:
- **macOS:** an asset catalog `AccentColor`, compiled by `build-app.sh` with `actool`, plus `NSAccentColorName` in Info.plist.
- **Windows:** `App.xaml` theme dictionaries re-key the `SystemAccentColor` ramp and the accent brushes.

Keycaps are solid keys instead of glass. The sidebar's "Setup needed" pill is gone: each page with a setup issue now
gets a warning dot. macOS page titles use the 26 pt `title` style and sit 24 pt from the top instead of 10. The core
has `UsageFormat.spend` / `Spend`, which writes summed amounts in cents; 8 shared cases test it on both platforms.
`DESIGN.md` §UI has the colour-role rule, a **Design tokens** bullet, and the Home / menu-bar panel / onboarding
bullets split into three.

I only edited files that WO-03 owns. No surface file of WO-04 to WO-08 was touched.

## The token API

| Concept | macOS (`macos/Sources/OpenTypeless/DesignSystem.swift`) | Windows (`windows/src/OpenTypeless/UI/DesignSystem.cs`) |
|---|---|---|
| Colour roles | `Brand.ink`, `.onInk`, `.voice`, `.voiceFill`, `.caret`, `.warning` (dynamic `Color`s) | `Brand.Ink`, `OnInk`, `Voice`, `VoiceFill`, `Caret`, `Warning` (`(uint Light, uint Dark)`). Use them through `Brand.Of(role, theme)` / `Brand.Brush(role, theme)`, or as theme-following brushes `Brand.InkBrush`, `OnInkBrush`, `VoiceBrush`, `VoiceFillBrush`, `CaretBrush`, `WarningBrush` (= `Brand.Theme("Brand…Brush")`, from App.xaml) |
| Colour helpers | `Color(hex: 0xRRGGBB, opacity:)`, `Color.dynamic(light:dark:lightOpacity:darkOpacity:)`, `NSColor.fromHex(_:alpha:)` | `Brand.Rgb(0xRRGGBB, opacity)`, `Brand.ThemeOf(element)`, `Brand.HighContrast` |
| HUD colours (fixed) | `HUDColors.fill`, `stroke`, `text`, `textSecondary`, `control`, `voice`, `caret`, `warning`, `danger` | `HudColors.Fill` … `Danger` (`(uint Rgb, double Opacity)`), `HudColors.Of(t)` / `Brush(t)` |
| Keycap colours | `KeyCapColors.face`, `border`, `lip` | `KeyCapColors.Face`, `Border`, `Lip`, `KeyCapColors.Brush(t, theme)` |
| Text styles | `enum TextStyle { display, title, title2, headline, body, caption, reading }`; `view.textStyle(.headline, numeric:)`; `TextStyle.x.font(numeric:)` | `enum TextRole { Display, Title, Title2, Headline, Body, Caption, Reading }`; `Ui.Text(text, TextRole.Headline, foreground, wrap)`; `Ui.Style(block, role)` |
| Sizes | display 40 sb Rounded (tracking −0.5), title 26 bold, title2 20 sb, headline 13 sb, body 13, caption 11, reading 15 (line spacing 6) | Display 40 sb, Title 28 sb (both Segoe UI Variable Display), Title2 20 sb, Headline 14 sb, Body 14, Caption 12, Reading 15 (LineHeight 22) |
| Icons | `IconSize.small` 11, `regular` 13, `medium` 16, `large` 20, `hero` 24; `.font(.icon(IconSize.medium, weight:))` | `IconSize.Small` … `Hero` (same values); `Ui.Icon(glyph, IconSize.Medium)` |
| Spacing | `Space.xs` 4, `s` 8, `m` 12, `l` 16, `xl` 24, `xxl` 32, `xxxl` 48 | `Space.XS` … `XXXL` (same) |
| Radii | `Radius.control` 6, `keycap` 7, `banner` 12, `card` 14 | `Radius.Control` 4, `Overlay` 8, `Keycap` 5 |
| Motion | `Motion.quick` / `standard` / `emphasized` (`Animation`s), `Motion.reduced` (NSWorkspace) | `Motion.Quick` 83 ms, `Standard` 167 ms, `Emphasized` 333 ms + `EmphasizedEasing` (0.1, 0.9, 0.2, 1), `Motion.Reduced` (`!UISettings.AnimationsEnabled`) |
| Brand mark | `VoiceBars(size:barColor:caretColor:animated:)` | `VoiceBars { TileSize, BarBrush, CaretBrush, Animated }` |
| Summed money | `UsageFormat.spend(_:)` | `UsageFormat.Spend(double)` |

The token values are exactly those in the work order's tables. Every colour-token line ends in
`// token: <name>`, for example:

```swift
static let ink = Color.dynamic(light: 0x2C2C30, dark: 0xE6E6EA) // token: ink
static let fill = Color(hex: 0x18181B, opacity: 0.94) // token: hud.fill
static let border = Color.dynamic(light: 0x000000, dark: 0xFFFFFF, lightOpacity: 0.12, darkOpacity: 0.10) // token: keycap.border
```
```csharp
public static readonly (uint Light, uint Dark) Ink = (0x2C2C30, 0xE6E6EA); // token: ink
public static readonly (uint Rgb, double Opacity) Fill = (0x18181B, 1.0); // token: hud.fill
public static readonly (uint Light, double LightOpacity, uint Dark, double DarkOpacity) Border = (0x000000, 0.12, 0xFFFFFF, 0.10); // token: keycap.border
```

The full token code is the first ~200 lines of each `DesignSystem` file (`git diff 739b57f -- <file>`).

**The one-source rule on Windows.** The token values live in `DesignSystem.cs`. `App.xaml` repeats the Brand
colours and the accent ramp as XAML theme resources: XAML theme dictionaries have to hold literal values to follow
the theme, and controls only pick up the accent from XAML resources. `test_design_tokens.py` checks that every
`Brand…Brush`, `SystemAccentColor`, `SystemAccentColorDark1` (Light), `SystemAccentColorLight2` (Dark) and
`AccentFillColorDefaultBrush` in App.xaml equals the `DesignSystem.cs` value, so the two can't drift apart.

## Changes, file by file

- **`macos/Sources/OpenTypeless/DesignSystem.swift`**
  - New: the `design-tokens: strict` header, the colour helpers, `Brand`, `HUDColors` (not used yet, that's
    WO-04), `KeyCapColors`, `TextStyle` with `.textStyle()`, `IconSize` with `Font.icon`, `Space`, `Radius`,
    `Motion` and `VoiceBars`.
  - `VoiceBars` animation: the bars scale 0.3 → 1, staggered 60 ms, with `Motion.emphasized`; then the caret fades
    1 → 0.15 → 1 in 0.25 s + 0.25 s, driven by a `Task`. With `Motion.reduced` it draws the final state at once.
  - Migrated components:
    - `SectionTitle` → headline, secondary;
    - `CardSection` footer → caption;
    - `CardRow` → body / caption;
    - `HelpTip` → body text, `IconSize.small` glyph, `Motion.quick`;
    - `StatusPill` → caption with medium weight;
    - `Banner` → body, `Radius.banner`, neutral fill (primary at 5 %) and border (primary at 8 %); the triangle is
      `.multicolor` (system yellow); the in-form branch is unchanged apart from `IconSize.medium` (16, as before);
    - `IconBadge` → `IconSize.medium` (or `regular` below 24 pt).
  - `KeyCap` / `KeyCaps`: no glass and no `GlassEffectContainer`. A solid `RoundedRectangle(Radius.keycap)` with the
    face, a 1 pt border, and the lip as a copy of the shape offset 1.5 pt down behind the face. The glyph is
    17 / 12 pt, `token-exempt: keycap glyph`.
  - `LevelMeter` and `AppTile` are unchanged.
- **`macos/Sources/OpenTypeless/SettingsWindow.swift`** (also marked strict)
  - The `PageScaffold` title is `.textStyle(.title)` (26 pt bold, header trait), with a minimum height of 34.
  - Top padding is `Space.xl` in both branches (was 10; Home 14). Horizontal padding is `Space.xxl` (was 30), and
    the width limits grow to match (+64).
  - Non-form stack spacing is `Space.xl`, bottom padding `Space.xxl`.
  - Sidebar: the bottom `StatusPill` is gone. Each row is now an `HStack { Label; Spacer; dot }`. The dot is a 7 pt
    `Circle` in `Brand.warning`, with the accessibility label "Needs attention", shown on the pages in
    `Set(SetupIssue.current(...).map(\.page))`. Rows have `.listItemTint(.monochrome)`.
  - The brand row uses `.textStyle(.headline)`.
- **`macos/Resources/Assets.xcassets/`** (new): `Contents.json` and `AccentColor.colorset`, universal light
  `#2C2C30` and dark (`luminosity: dark`) `#E6E6EA`. SwiftPM ignores this folder: it is outside every target.
- **`macos/scripts/build-app.sh`**
  - After copying the icon, if `xcrun --find actool` works, it runs `xcrun actool … --compile
    "$STAGED/Contents/Resources" --platform macosx --minimum-deployment-target 26.0 --output-partial-info-plist
    <staging>/asset-catalog-info.plist --accent-color AccentColor Resources/Assets.xcassets`. It checks that
    `Assets.car` exists, logs `▸ Compiled the asset catalog: Contents/Resources/Assets.car, accent colour
    AccentColor`, and adds `NSAccentColorName` to the Info.plist heredoc.
  - If `actool` is missing, it prints a warning and the app keeps the system accent. If `actool` fails, it prints a
    warning (a `::warning::` annotation in Actions) and does the same.
- **`windows/src/OpenTypeless/UI/DesignSystem.cs`** (marked strict)
  - New: `Brand` (roles, `Of`, `Brush`, `Rgb`, `Theme`, the six `…Brush` properties, `ThemeOf`, `HighContrast`),
    `HudColors`, `KeyCapColors`, `TextRole`, `IconSize`, `Space`, `Radius`, `Motion` and
    `Ui.Text(string, TextRole, …)` / `Ui.Style`. The old `Ui.Text(string, double, …)` stays and isn't marked
    obsolete.
  - `Palette.Resource` now also tries the indexer, which searches the theme dictionaries, when `TryGetValue` misses.
    A missing key, such as the Brand brushes in high contrast, falls back.
  - `VoiceBars : UserControl` uses compositor `Scale.Y` animations: from 0.3, centre-anchored, delayed
    0 / 60 / 120 ms, 333 ms, on the emphasized bezier. A caret opacity keyframe animation (1 → 0.15 → 1, 500 ms)
    follows. There is no animation with `Motion.Reduced`.
  - Migrated components:
    - `CardSection` → Headline / Caption;
    - `CardRow` → Body / Caption, `IconSize.Large`;
    - `HelpTip` → Body, `IconSize.Regular`;
    - `StatusPill` → Caption semibold;
    - `Banner` → Body, `ControlFillColorSecondaryBrush` / `CardStrokeColorDefaultBrush`, radius 8, and the glyph
      carries the state (`Tint.Orange` → `Brand.WarningBrush`);
    - `NoticeBar` icon → `IconSize.Medium`.
  - `KeyCaps`: the face and border are in a `Border` (radius 5, 1 px border), inside an outer `Border` in the lip
    colour with 1.5 px bottom padding (the lip). It redraws on `Loaded` and `ActualThemeChanged`, and uses system
    brushes in high contrast.
  - `Palette.BrandStart` has the comment `// Retired: deleted by WO-07 once the onboarding no longer uses it.`
- **`windows/src/OpenTypeless/App.xaml`**: `ThemeDictionaries` `Light` and `Dark`, with no HighContrast
  dictionary. Each holds:
  - the six `Brand…Brush` brushes;
  - the seven-colour `SystemAccentColor` ramp from the work order's table;
  - overrides of `AccentFillColorDefault/Secondary/TertiaryBrush`, `AccentTextFillColorPrimary/Secondary/TertiaryBrush`
    and `TextOnAccentFillColorPrimaryBrush`, with the same values WinUI derives from the ramp. These are a safety
    net in case a control resolves the brush rather than the ramp colour.
- **`windows/src/OpenTypeless/UI/SettingsWindow.xaml` / `.xaml.cs`**
  - `ReadyPill` and the `PaneFooter` are removed. The pane header's `TextBlock` uses `BodyStrongTextBlockStyle`, the
    Headline role.
  - `UpdateReadyPill` is replaced by `UpdateSetupBadges()`, called in the same four places. It reads
    `SetupIssues.Current(_settings)` and gives each affected `NavigationViewItem` an `InfoBadge`: the
    `AttentionDotInfoBadgeStyle` when that resource exists, `Background = Brand.WarningBrush`, and the
    `AutomationProperties.Name` "Needs attention". The item's `ItemStatus` says the same, so Narrator reads it.
  - Nav icons use `IconSize.Medium`.
- **`windows/src/OpenTypeless/UI/SettingsPage.cs`**: the page title is `Ui.Text(page.Title(), TextRole.Title)`, and
  the file is marked strict.
- **`macos/Sources/TypelessCore/Usage.swift` / `windows/src/TypelessCore/Usage.cs`**: `spend` / `Spend`.
  - "$0" for ≤ 0 (and NaN), "<$0.01" below 0.005, otherwise cents rounded half away from zero after
    `usd * 100 + 1e-7`, with grouping, in the invariant format.
  - `money` / `Money` are unchanged. No call sites were changed: that is WO-05 and WO-06.
- **`testdata/usage-cases.json`**: a new `"spend"` array with the 8 cases from the work order.
- **`windows/tests/…/UsageTests.cs`**:
  - `[Theory] SpendMatchesSharedCases`, which runs the 8 cases as 8 tests;
  - `SpendRoundsToCentsWhereMoneyKeepsPrecision`.
- **`macos/Tests/…/UsageTests.swift`**: `spendMatchesSharedCases`, which runs the 8 shared cases and checks that
  `money` keeps its precision.
- **`scripts/ci/test_design_tokens.py`** (new; found by `quality.yml`'s `test_*.py` discovery)
  - Parity: the token names and values match, the `hud.fill` opacity exception applies, and all 18 required tokens
    exist on both platforms. The App.xaml Brand brushes and accent ramp equal the tokens, and `AccentColor.colorset`
    equals ink.
  - The strict lint, with `file:line` messages.
  - The 11 / 12 floor, except for `token-exempt: icon`.
  - 8 unit tests of the parser, the lint and the floor on inline samples.
- **`i18n/strings.json`**: "Needs attention" (需要处理) in all languages, appended. `TranslationsJSON.swift` is
  regenerated.
- **`docs/DESIGN.md` §UI**:
  - the Settings-window bullet describes the sidebar dot (replacing the pill);
  - the "Colour means state…" sentence is replaced by the colour-role rule, keeping its other facts as the next
    sentence;
  - a new **Design tokens** bullet;
  - the Home / menu-bar panel / onboarding bullet is split into three bullets, with the text unchanged.

## Acceptance criteria

1. **`python -m unittest discover -s scripts/ci -p 'test_*.py'`: met.** 46 tests OK (33 before, plus 13 new).
2. **`dotnet test`: met.** 532 passed, 6 skipped (523 before, plus 8 spend cases and 1 fact), which is more than
   523 + 8.
3. **`python3 i18n/check.py`: met.** 670 strings, 0 problems.
4. **CI green: only CI can tell.**
   - Swift can't compile here, so Swift CI is the main risk.
   - For the Windows code, I compiled every `.cs` file in `windows/src/OpenTypeless` with the real Windows App
     SDK 1.8 references on Linux (a scratch project with `EnableWindowsTargeting`, stubbing only the XAML-generated
     fields). The C# compiled with 0 errors. Only the Windows-only MakePri step failed, as expected. The XAML
     compiler can't run here; both XAML files parse as XML.
   - WO-01 hasn't merged into this branch, so I did not add the `Assets.car` / `NSAccentColorName` checks to "Check
     the packages". Please check them by hand from the macOS build:
     - the log line `▸ Compiled the asset catalog`;
     - `OpenTypeless.app/Contents/Resources/Assets.car`;
     - `NSAccentColorName` in `Contents/Info.plist`.
5. **Snapshots: only CI can tell.** What to compare is below.
6. **DESIGN.md: met.** It has the three split bullets and the Design tokens bullet.
7. **Report contents.**
   - The token code is above.
   - **`HyperlinkButton`s without an icon: none.** All three have a glyph:
     - `OnboardingWindow.cs:496` (OpenInNew);
     - `Pages/HomePage.cs:245` (ChevronRight);
     - `Pages/ProvidersPage.cs:302` (OpenInNew).
   - **Live macOS run / `controlActiveState`: not verified.** There is no Mac here. The snapshots are the first
     evidence of whether the ink accent applies off-screen.

## What only CI can verify: snapshots to compare

The baseline is `scratchpad/baseline/{mac,win}/<scenario>/`; the new run uses the same paths.

| Compare | Should show |
|---|---|
| `mac/*/settings-*-home.png` (e.g. `mac/en-light/settings-en-home.png`, which read "Hold ␣ and speak") | The keycap in the headline is a **visible solid key**: a white face with a hairline and a darker lip in light mode, and a `#3A3A3E` face in dark mode. The page starts 24 pt under the top instead of 14. The warning banner has a neutral grey fill (not orange) with a **yellow** triangle. |
| `mac/*/onboarding-*-3.png`, `mac/*/popover-*.png` | Solid keycaps instead of empty or blank glass. |
| `*/settings-*-*.png`, every page, both platforms | **No "Setup needed" pill** at the bottom of the sidebar. In `*/en-light/`, a small yellow/olive dot at the end of the **Providers** row: macOS `#A87E00`, a 7 pt dot; Windows an attention-dot `InfoBadge`. On macOS, sidebar icons are monochrome and the selection is graphite rather than blue (if the accent applies off-screen). |
| `mac/*/settings-*-general.png` (and the other settings pages) | A visibly larger page title (26 pt bold, was 20) with more air above it (24 pt, was 10). Switches are **ink** (near-black in light, near-white in dark) if the asset catalog's accent applies to the off-screen render. |
| `win/*/settings-*-general.png`, `win/*/settings-*-shortcut.png` | Switches that are on, and the selected Shortcut preset button (`AccentButtonStyle`), are **ink**: about `#2C2C30` in light and `#E6E6EA` in dark, **not blue** (the baseline was `#0067C0`). Sample with PIL: R ≈ G ≈ B. The page title is now in Segoe UI Variable Display (28 px semibold, about the same size). |
| `win/*/settings-*-home.png`, `win/*/popover-*.png`, `win/*/onboarding-*-3.png` | Solid keycaps with a 1.5 px darker lip under each key. |
| `win/*/onboarding-*.png`, `*/hud-*.png` | Little change is expected: those surfaces belong to WO-04 and WO-07. Accent-coloured parts (Windows onboarding chips and AccentButtons, the Windows HUD ring through `Tint.Accent`, the Home heatmap through the accent) turn ink instead of blue. That is the accent "picked up automatically", as the work order expects. |
| `*/zh-*/`, `*/de-*/` settings pages | Titles at 26 pt don't clip (they are single words or short phrases). The "Needs attention" text is only an accessibility label, so nothing visible changes length. |

## Risks

- **Swift compile, the main risk.**
  - APIs used: `NSColor(name:dynamicProvider:)`, `Color(.sRGB, red:green:blue:opacity:)`, `View.tracking`,
    `.lineSpacing`, `Font.monospacedDigit()`, `Font.weight(_:)`, `.symbolRenderingMode(SymbolRenderingMode?)`,
    `.listItemTint(.monochrome)`, `.accessibilityAddTraits(.isHeader)`, `.background { }`, `Animation.delay`, and
    `NSWorkspace.accessibilityDisplayShouldReduceMotion`. All are available on macOS 13 or earlier.
  - I checked the new type names (`Brand`, `TextStyle`, `Space`, `Radius`, `Motion`, `IconSize`, `HUDColors`,
    `KeyCapColors`, `VoiceBars`) for collisions in the module. There are none, and a module type shadows any SDK
    type of the same name.
  - `TextStyleModifier` is a `private` modifier behind an internal `some View`. The file already does this with
    `RowPadding`.
- **`actool` in CI.** The flags match the work order. If `actool` rejected them, the build stays green but shows a
  `::warning::` and has no `Assets.car`; the snapshots would then show the system accent on macOS.
- **The WinUI accent override.** If WinUI kept the system accent for some control, the Windows snapshots would show
  blue there. I override both the ramp colours and the accent brushes to make that unlikely.
- **`Tint.Accent` now resolves on Windows.** Through the `Palette.Resource` indexer fallback, it most likely
  resolves to ink, where `TryGetValue` may have fallen back to a hard-coded blue before. Accent-tinted parts of
  surfaces I don't own (the HUD ring, the heatmap, the popover's idle icon) will be ink rather than blue. This is
  intended ("System blue is no longer used decoratively").
- **macOS sidebar row as an `HStack`.** It should keep the sidebar's label styling. If the dot pushed the label,
  `Spacer(minLength: 0)` keeps it at the trailing edge.
- **Line-height changes on Windows.** `HelpTip`, `Banner` and `StatusPill` text are now 14 / 14 / 12 px (were
  12.5 / 12.5 / 11.5), so they are slightly larger. `Banner` isn't used on Windows today.

## Expected score effect

As the work order estimates:
- E1 3.0 → 5.0. The tokens, the parity test and the lint exist, and the components and settings chrome use them.
  The remaining raw sizes in surface files are migrated by WO-04 to WO-08.
- E3 5.5 → 6.0. The title size and air on macOS, and the ink switches and preset on Windows.
- I3 7.0 → 7.5. The token parity test.
- F1 stays at 6.5. The duplicate sidebar pill is gone; the popover's pill stays until WO-06.
- F2 gets a small gain. Text in the shared components is no smaller than 11 pt / 12 px, there is a `Motion.reduced`
  API, and the sidebar dot is announced.
