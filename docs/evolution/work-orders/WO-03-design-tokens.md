# WO-03: Design tokens and visual identity ("Ink & Ember"), the foundation

**Size:** L · **Platforms:** macOS + Windows + CI · **Depends on:** nothing (parallel with WO-01, WO-02) · **Blocks:**
WO-04, WO-05, WO-06, WO-07, WO-08

## Goal

One small, named set of design tokens per platform, with **identical values on both** and a test that keeps them
identical:
- colour roles;
- six text styles;
- spacing, radii and motion;
- solid keycaps;
- the brand mark as a reusable view.

The app accent becomes the brand's neutral **ink**. The logo's **amber** owns the voice and its **crimson** owns the
caret. Later work orders build every surface from these tokens instead of choosing sizes and colours file by file.

## Why

- **E1 Visual identity & design system: 3.0** (the lowest design score).
  - macOS has 161 `.system(size:)` calls in 40 size/weight combinations; Windows has 75 explicit sizes in 19 values,
    including 9.5–10.5 px.
  - `Theme` has three tokens (`DesignSystem.swift:6-26`).
  - The brand colours exist only in `Logo` (`DesignSystem.swift:37-38`, `DesignSystem.cs:117-118`).
  - Everything else is system blue or orange (`HomePage.swift:578-587`, `MenuPopover.swift:51-62`,
    `Onboarding.swift:150-155`).
  - The retired violet survives on Windows (`DesignSystem.cs:43-51`).
- **E3 Settings pages: 5.5.** A 20 pt macOS page title, 10 pt under the top (`SettingsWindow.swift:154-171`).
- **F1: 6.5.** A duplicate "Setup needed" pill in the sidebar (`SettingsWindow.swift:126-134`,
  `SettingsWindow.xaml:46`).
- **F2: 3.5.** Text below 11 pt / 12 px; no Reduce Motion handling anywhere.
- **Snapshot fidelity.** Glass keycaps vanish off-screen (`mac/*/settings-*-home.png` reads "Hold ␣ and speak").

The design direction is the Design Scout's "Ink & Ember" (`research/ui-audit.md` §4). I accept it with the values below.
Where this file and the audit differ, **this file wins**.

## Token tables (canonical)

### Colour roles

| Token | Light | Dark | Used for |
|---|---|---|---|
| `ink` | `#2C2C30` | `#E6E6EA` | The app accent: selection, switches, prominent buttons, focus, step dots, brand-neutral icons |
| `onInk` | `#FFFFFF` | `#141416` | Text and glyphs on `ink` fills |
| `voice` | `#A86400` | `#FFB020` | Amber *text and icons* on the page background (4.7:1 on white) |
| `voiceFill` | `#FFA000` | `#FFB020` | Amber *fills*: heatmap, level bars, the recording state, the onboarding wash |
| `caret` | `#D41239` | `#FF4D6A` | Crimson: "text lands here", the processing ring, the Home hero rule |
| `warning` | `#A87E00` | `#FFD60A` | The setup-warning dot and the triangle tint where the system symbol isn't multicolor (3.7:1 on white: enough for a non-text indicator) |

- Errors and destructive actions stay the system red: `.red` / `SystemFillColorCriticalBrush`.
- Success stays the system green, used sparingly.
- Orange is **retired** as the warning colour so it can't be confused with amber.
- System blue is no longer used decoratively anywhere. Keep it only where the platform's own informational InfoBar or
  banner uses it.

### HUD colours (fixed: the same in light and dark mode)

| Token | Value | Used for |
|---|---|---|
| `hud.fill` | `#18181B`, opacity 0.94 (macOS) / opaque (Windows) | The capsule and the preview pill |
| `hud.stroke` | `#FFFFFF`, opacity 0.10 | A hairline round the capsule (macOS) |
| `hud.text` | `#FFFFFF`, opacity 0.92 | Notice text, glyphs, the preview, ■ |
| `hud.textSecondary` | `#FFFFFF`, opacity 0.60 | Secondary glyphs (copied, scratchpad) |
| `hud.control` | `#FFFFFF`, opacity 0.14 | The ✕ circle, the ■ circle's base, the mode badge |
| `hud.voice` | `#FFB020` | Waveform bars, the learned glyph, the glow's top |
| `hud.caret` | `#FF3B5C` | The ↑ circle fill, the working ring, the glow's bottom |
| `hud.warning` | `#FFD60A` | Error triangle, spending warning |
| `hud.danger` | `#FF453A` | Spending limit reached |

### Text styles: these six, plus one reading size; nothing else

| Token | macOS | Windows | Use |
|---|---|---|---|
| `display` | 40 pt, semibold, SF Pro **Rounded**, tracking −0.5 | 40 px semibold, `Segoe UI Variable Display` | One hero figure per screen; the onboarding title |
| `title` | 26 pt bold | 28 px semibold, `Segoe UI Variable Display` | Page titles, the Home headline, onboarding step titles |
| `title2` | 20 pt semibold | 20 px semibold | Secondary figures, the History detail heading |
| `headline` | 13 pt semibold | 14 px semibold | Section titles, row titles that need weight, buttons in cards |
| `body` | 13 pt regular | 14 px regular | Rows, list text, popover text |
| `caption` | 11 pt regular | 12 px regular | Sublines, timestamps, legends, footers |
| `reading` | 15 pt regular, line spacing 6 | 15 px, `LineHeight` 22 | Long text people *read*: the History detail, the Scratchpad editor |

- `numeric: true` makes any style use tabular digits (`.monospacedDigit()` / `FontFeatures` not needed on Windows:
  Segoe UI Variable's digits are tabular by default). On macOS `numeric: true` also switches `title2` and `display` to
  the Rounded design.
- Colour is separate from style. Callers add `.foregroundStyle(.secondary)` / `Ui.Secondary`.
- Mapping old sizes to tokens (for this and the later work orders):
  - 9–11.5 → `caption`;
  - 12–12.5 → `caption` if secondary, else `body`;
  - 13–14 → `body` (`headline` if semibold or bold);
  - 15–16 → `body`, or `reading` for editors;
  - 17–22 → `title2`;
  - 24–32 → `title`;
  - 36–40 → `display`.
- **SF Symbol and Fluent icon sizes are not text.** Size them with an `IconSize` token: `small` 11, `regular` 13,
  `medium` 16, `large` 20, `hero` 24 (pt / px).

### Spacing, radii, motion

- **Space:** `xs` 4, `s` 8, `m` 12, `l` 16, `xl` 24, `xxl` 32, `xxxl` 48.
- **Radius, macOS:** `control` 6, `keycap` 7, `banner` 12, `card` 14 (`Theme.cardRadius` stays 14).
- **Radius, Windows:** `ControlCornerRadius` 4 and `OverlayCornerRadius` 8 as now; `keycap` 5.
- **Motion:**

  | Token | macOS | Windows |
  |---|---|---|
  | `quick` | `.easeOut(duration: 0.12)` | 83 ms |
  | `standard` | `.spring(response: 0.3, dampingFraction: 0.86)` | 167 ms decelerate |
  | `emphasized` | `.spring(response: 0.42, dampingFraction: 0.72)` | 333 ms, `CubicBezier(0.1, 0.9, 0.2, 1)` |

- **`Motion.reduced`:** `NSWorkspace.shared.accessibilityDisplayShouldReduceMotion` (macOS) / `!new
  UISettings().AnimationsEnabled` (Windows). When true, callers use no spring (an instant or a 0.12 s fade) and skip
  decorative motion (the glow, the bars rising).

## Spec, file by file

### 1. `macos/Sources/OpenTypeless/DesignSystem.swift`

1. **Colour helpers.** Add `extension Color { init(hex: UInt32, opacity: Double = 1) }` and a dynamic
   `static func dynamic(light: UInt32, dark: UInt32) -> Color`, built on `NSColor(name:dynamicProvider:)` like
   `Theme.cardFill`.
2. **`enum Brand`** with `ink`, `onInk`, `voice`, `voiceFill`, `caret`, `warning`, from the table. Each definition is
   **one line** ending in a comment `// token: <name>`, with both hex literals written as `0xRRGGBB` on that line, for
   example:

   ```swift
   static let ink = Color.dynamic(light: 0x2C2C30, dark: 0xE6E6EA) // token: ink
   ```
3. **`enum HUDColors`** with the HUD tokens, one line each:

   ```swift
   static let fill = Color(hex: 0x18181B, opacity: 0.94) // token: hud.fill
   ```

   `HUD.swift` doesn't use them yet; that's WO-04.
4. `Logo.voiceColor` / `caretColor` stay (the icon artwork).
5. **Text styles.** `enum TextStyle { case display, title, title2, headline, body, caption, reading }` with
   `func font(numeric: Bool = false) -> Font`, and `extension View { func textStyle(_ style: TextStyle, numeric: Bool =
   false) -> some View }`. `reading` also applies `.lineSpacing(6)`. `numeric` applies `.monospacedDigit()`, and for
   `display` / `title2` the `.rounded` design.
6. **`enum IconSize`**, **`enum Space`**, **`enum Radius`**, **`enum Motion`** (with `static var reduced: Bool`), per
   the tables.
7. **Migrate the components in this file** to the tokens:
   - `SectionTitle` (outside a form: `headline`, secondary colour);
   - `CardSection` footer → `caption`;
   - `CardRow` title → `body`, subtitle → `caption`;
   - `HelpTip` popover text → `body`, its "?" glyph → `IconSize.small`;
   - `StatusPill` → `caption` plus `.fontWeight(.medium)`. A weight variant is allowed; a size isn't;
   - `Banner` → `body`;
   - `IconBadge` → `IconSize`.

   `LevelMeter` keeps its gradient.
8. **`Banner` restyle.**
   - Neutral fill `Color.primary.opacity(0.05)`, border `Color.primary.opacity(0.08)`, radius `Radius.banner` (12).
   - The symbol carries the colour, with `.symbolRenderingMode(.multicolor)` when the symbol is
     `exclamationmark.triangle.fill` (the system yellow triangle).
   - Text `body`.
   - The in-form branch is unchanged.
9. **`KeyCap` / `KeyCaps`: solid keys, no glass.** Remove `.glassEffect` and `GlassEffectContainer`. A key is a
   `RoundedRectangle(cornerRadius: Radius.keycap, style: .continuous)`:

   | | Light | Dark |
   |---|---|---|
   | Face | `#FFFFFF` | `#3A3A3E` |
   | Border | 1 pt black at 12 % | 1 pt white at 10 % |
   | Lip (shape offset y + 1.5 pt behind the face) | black at 18 % | black at 45 % |

   - Text: semibold Rounded, large 17 pt / small 12 pt. These are keycap glyph sizes; mark them
     `// token-exempt: keycap glyph`.
   - Padding and minimum sizes as now.
   - Write the keycap colours as `// token: keycap.face` / `keycap.border` / `keycap.lip` lines, so the parity test
     covers them.
10. **`VoiceBars`: the brand mark as a view.** `struct VoiceBars: View { var size: CGFloat; var barColor: Color =
    Brand.ink; var caretColor: Color = Brand.ink; var animated = false }`. It draws `Logo.bars` and `Logo.caret` with
    `LogoStroke` in a `size × size` frame.
    - `animated: true` plays once on appear: the three bars scale from 0.3 to 1 in height (anchor centre), staggered
      60 ms, with `Motion.emphasized`; then the caret's opacity goes 1 → 0.15 → 1 over 0.5 s.
    - With `Motion.reduced`, it draws the final state at once.
    - Used later by WO-05, WO-06 and WO-07.
11. **`AppTile`** stays.

Mark the file `// design-tokens: strict` (see §7) and tag the token definitions themselves
`// token-exempt: definition`.

### 2. `windows/src/OpenTypeless/UI/DesignSystem.cs`

1. **`public static class Brand`** with the same roles, one line each:

   ```csharp
   public static readonly (uint Light, uint Dark) Ink = (0x2C2C30, 0xE6E6EA); // token: ink
   ```

   - Helpers: `public static Color Of((uint Light, uint Dark) role, ElementTheme theme)` and
     `public static SolidColorBrush Brush(...)`.
   - Theme-following brushes as resources (see §3): `Brand.Theme("BrandInkBrush")` is a thin wrapper over
     `Palette.Theme`.
2. **`public static class HudColors`**, with the same format as Swift, opacity as the second value:

   ```csharp
   public static readonly (uint Rgb, double Opacity) Fill = (0x18181B, 1.0); // token: hud.fill
   ```

   - **Exception:** on Windows `hud.fill` is opaque (a region-cut window can't be translucent). The parity test
     compares `hud.fill`'s RGB only.
3. **`public enum TextRole { Display, Title, Title2, Headline, Body, Caption, Reading }`** with
   `Ui.Text(string text, TextRole role, Brush? foreground = null, bool wrap = false)` and `Ui.Style(TextBlock,
   TextRole)`.
   - They set `FontSize`, `FontWeight`, and for Display and Title `FontFamily = new FontFamily("Segoe UI Variable
     Display")`; Windows 10 falls back to Segoe UI by itself.
   - For Reading they set `LineHeight = 22` and `LineStackingStrategy = BlockLineHeight`.
   - Keep the old `Ui.Text(string, double size, …)` overload for files not migrated yet. Don't mark it obsolete: there
     are no warnings-as-errors, but don't add noise either.
4. **`IconSize`**, **`Space`**, **`Motion`** (`Quick`, `Standard`, `Emphasized` as `TimeSpan`, `Reduced` as above).
5. **Migrate the components in this file:**
   - `CardSection` title → Headline;
   - `CardRow` title → Body, subtitle → Caption;
   - `HelpTip` body → Body;
   - `StatusPill` → Caption, semibold;
   - `Banner` → neutral fill: `ControlFillColorSecondaryBrush` background, `CardStrokeColorDefaultBrush` border,
     radius 8, the tinted glyph carrying the state;
   - `KeyCaps` → the same keycap values as macOS. `BorderThickness = (1,1,1,2)`: the thicker bottom edge is the lip,
     in the lip colour. Radius 5; text semibold 17/12, `token-exempt: keycap glyph`.
6. **`VoiceBars : UserControl`** (`TileSize`, `BarBrush`, `CaretBrush`, `Animated`), with the same geometry and
   animation as macOS. Use the compositor: a scale-Y animation from 0.3 on each bar's visual, centre-anchored, delayed
   0/60/120 ms, 333 ms, the emphasized bezier; then an opacity keyframe animation on the caret. With `Motion.Reduced`,
   no animation.
7. **`Palette.BrandStart`, `BrandEnd` and `Brand()` stay for now**: `OnboardingWindow.cs` still uses them, and WO-07
   deletes them. Add a comment: `// Retired: deleted by WO-07 once the onboarding no longer uses it.`

Mark the file `// design-tokens: strict`, as on macOS.

### 3. The app accent = ink

**Windows, `windows/src/OpenTypeless/App.xaml`:**
- Add `ResourceDictionary.ThemeDictionaries` with `Light` and `Dark`. **Not** `HighContrast`: high contrast keeps the
  system's colours.
- Each holds:
  - the Brand brushes `BrandInkBrush`, `BrandOnInkBrush`, `BrandVoiceBrush`, `BrandVoiceFillBrush`,
    `BrandCaretBrush`, `BrandWarningBrush`, as `SolidColorBrush` with that theme's value;
  - the accent override.
- The accent ramp WinUI's accent brushes read:

  | Resource | Light | Dark |
  |---|---|---|
  | `SystemAccentColor` | `#2C2C30` | `#E6E6EA` |
  | `SystemAccentColorDark1` | `#2C2C30` | `#2C2C30` |
  | `SystemAccentColorDark2` | `#232326` | `#232326` |
  | `SystemAccentColorDark3` | `#18181A` | `#18181A` |
  | `SystemAccentColorLight1` | `#B8B8BF` | `#B8B8BF` |
  | `SystemAccentColorLight2` | `#E6E6EA` | `#E6E6EA` |
  | `SystemAccentColorLight3` | `#F4F4F6` | `#F4F4F6` |

  In light, WinUI's `AccentFillColorDefaultBrush` reads `Dark1`; in dark it reads `Light2`.
- If you prefer to inject these from code (a `Brand.Register(Resources)` called in `App()` after
  `InitializeComponent()`), that's fine. The parity test must then read the values from `DesignSystem.cs`. Either way,
  **one source** per platform.
- **Links must stay recognisable** once accent text turns near-black. Where a `HyperlinkButton` has no
  `OpenInNew`-style glyph beside it, the report lists it (WO-05 to WO-07 fix their own).

**macOS:**
- Add `macos/Resources/Assets.xcassets/` with `Contents.json` and `AccentColor.colorset/Contents.json`: universal,
  with light `#2C2C30` and dark `#E6E6EA` (a `luminosity: dark` appearance).
- In `macos/scripts/build-app.sh`, compile it into the staged bundle with `xcrun actool`. The minimum is:

  ```
  --compile "$STAGED/Contents/Resources" --platform macosx --minimum-deployment-target 26.0 \
  --output-partial-info-plist <tmp> --accent-color AccentColor
  ```

  Add `<key>NSAccentColorName</key><string>AccentColor</string>` to the Info.plist heredoc.
- If `xcrun actool` is missing (a Command-Line-Tools-only machine), print a warning and continue without the catalog:
  the app then uses the system accent, exactly as today.
- This is the native mechanism. The app accent shows when the user's accent is "Multicolor" (the default), and a user
  who chose Purple still gets Purple.
- **No `.tint()` overrides on the hosting roots.**

### 4. Page titles and the sidebar

**`macos/Sources/OpenTypeless/SettingsWindow.swift`:**
- `PageScaffold.header`: `.textStyle(.title)`.
- Top padding `Space.xl` (24) instead of 10 (both branches; Home's 14 too).
- Horizontal padding `Space.xxl` (32) instead of 30.
- The non-form `VStack` spacing `Space.xl`.
- **Sidebar.** Remove the bottom "Setup needed" `StatusPill` (lines 126-134). Instead, a page row that has a setup
  issue shows a 7 pt `Brand.warning` dot at its trailing edge:
  - an `HStack { Label(...); Spacer(); Circle()... }`;
  - pages from `SetupIssue.current(settings:permissions:).map(\.page)`. `SetupIssue` lives in `HomePage.swift`: read
    it, don't move it;
  - the dot has `.accessibilityLabel(L("需要处理", "Needs attention"))`, a new string with all translations;
  - `.listItemTint(.monochrome)` on the sidebar's labels (Mail and Finder style).
- The sidebar brand row: `Text("OpenTypeless")` → `.textStyle(.headline)`.

**`windows/src/OpenTypeless/UI/SettingsWindow.xaml` + `.xaml.cs`:**
- Remove `ReadyPill` (xaml:46, cs:195).
- The `NavigationViewItem` for each page with a setup issue gets
  `InfoBadge = new InfoBadge { Style = (Style)Application.Current.Resources["AttentionDotInfoBadgeStyle"], Background =
  Brand warning brush }`, with the same accessible name. Read `SetupIssues.Current` (it lives in `Pages/HomePage.cs`;
  don't move it).
- Refresh it where the pill refreshed.

**`windows/src/OpenTypeless/UI/SettingsPage.cs`:** the page title → `TextRole.Title`, and nothing else.

### 5. Money for summaries (core, both platforms)

- `UsageFormat.spend(_ usd: Double) -> String` / `UsageFormat.Spend(double)` for *aggregate* amounts (Home's spend
  card, the popover's month figure, limit captions):
  - `"$0"` for ≤ 0;
  - `"<$0.01"` for 0 < usd < 0.005;
  - otherwise two decimals with thousands grouping, always in the invariant (en-US) format, as `money` already is.
    `cents = (usd * 100 + 1e-7)` rounded half away from zero.
- Cases: 0.175 → `$0.18`; 3.1 → `$3.10`; 1234.5 → `$1,234.50`; 0.004 → `<$0.01`; 0.005 → `$0.01`; 0 → `$0`;
  −1 → `$0`; 0.999 → `$1.00`.
- `money` stays unchanged: per-dictation costs in History keep their precision.
- Put the cases in a new `"spend"` array in `testdata/usage-cases.json` (`[{ "usd": …, "text": … }]`). Read it in
  `UsageTests.cs` and `UsageTests.swift`.
- **Don't** change the call sites: WO-05 and WO-06 switch Home and the popover to it.

### 6. `docs/DESIGN.md` §UI

1. Replace the sentence in "Less on the page" that starts "Colour means state…" with the colour-role rule: "Colour
   means state, and the brand owns two states: amber is the voice (recording), crimson is the caret (text landing);
   ink is everything at rest, and is the app accent. Warnings are the system yellow triangle on a neutral banner,
   errors the system red. No tinted tiles, gradients or capsule tags."
2. Add a bullet **Design tokens** that summarises the tables above in about six lines, and names the parity test and
   the lint.
3. **Split** the long bullet that starts `- **Home** opens on…` into three bullets with the same text: `- **Home** …`,
   `- **The menu-bar panel** …`, `- **The onboarding** …`. WO-05, WO-06 and WO-07 can then each edit their own line.
4. Update the "Settings window" bullet for the sidebar dot.

### 7. `scripts/ci/test_design_tokens.py` (new; discovered by `quality.yml`'s `test_*.py`)

1. **Parity.**
   - Parse every line containing `// token: <name>` in `macos/Sources/OpenTypeless/DesignSystem.swift` and
     `windows/src/OpenTypeless/UI/DesignSystem.cs`: the hex literals (`0x[0-9A-Fa-f]{6}`) and an optional opacity.
   - If you put the Windows values in `App.xaml`, also parse `<Color x:Key="Brand…">` / `<SolidColorBrush
     x:Key="Brand…Brush" Color="#…">` under each theme dictionary.
   - Assert that the same token names exist on both platforms with equal values, except `hud.fill`'s opacity.
   - Assert that `macos/Resources/Assets.xcassets/AccentColor.colorset/Contents.json` equals `ink`, and that the
     Windows accent ramp's `SystemAccentColorDark1` (light theme) / `SystemAccentColorLight2` (dark theme) equal
     `ink`.
2. **Lint.** For every `.swift` file under `macos/Sources/OpenTypeless/` and every `.cs` under
   `windows/src/OpenTypeless/` that contains `design-tokens: strict`, fail on a line that has no `token-exempt` and
   matches:
   - Swift `\.system\(size:`;
   - C# `FontSize\s*=\s*\d` or `Ui\.Text\([^;]*?,\s*\d+(\.\d+)?\s*[,)]`.

   The failure message lists file:line.
3. **Floor.** In strict files, no `token-exempt` line may use a size below 11 (Swift) / 12 (C#), except
   `token-exempt: icon`.
4. Unit tests with small inline samples for the parser and the lint, so the check itself is tested.

## Constraints

- Prompts untouched.
- Every new string (here only "Needs attention") with all eight translations; `python3 i18n/check.py` passes.
- **Platform parity.** Every token exists on both platforms with the same value, enforced by the test.
- No feature removed: the setup status moves from a pill to a dot and the Home/panel banners; it doesn't disappear.
- Don't edit the surface files owned by WO-04 to WO-08 (`HUD.swift`, `HudWindow.cs`, `HomePage.*`, `MenuPopover.swift`,
  `PopoverWindow.cs`, `Onboarding*.swift/cs`, `HistoryPage.*`). They pick up the new components and the accent
  automatically. Their own raw sizes are migrated by their own work orders.
- macOS code can't be compiled here: keep Swift simple (no new macros, no new availability annotations, Swift 5 mode).

## Acceptance criteria

1. `python -m unittest discover -s scripts/ci -p 'test_*.py'` passes (with `test_design_tokens.py`).
2. `dotnet test windows/tests/TypelessCore.Tests` passes, with the new `spend` cases (more than 523 + 8).
3. `python3 i18n/check.py` reports 0 problems.
4. CI is green on both platforms. `build-app.sh` logs that the asset catalog compiled.
   `OpenTypeless.app/Contents/Resources/Assets.car` exists, and `Info.plist` has `NSAccentColorName` (add these two
   checks to the "Check the packages" step only if WO-01 has merged; otherwise list them in the report and I check by
   hand from the artifact).
5. Snapshots (both platforms, all scenarios):
   - `mac/*/settings-*-home.png`, `onboarding-*-3.png`, `popover-*.png`: the keycap is a **visible solid key** in the
     off-screen render.
   - `*/settings-*-*.png`: no "Setup needed" pill in the sidebar. In `*/en-light/`, a yellow dot on the Providers row.
   - `mac/*/settings-*-general.png`: the page title is visibly larger (26 pt) with more air above it than in the
     baseline.
   - `win/*`: switches and the Shortcut preset's selected button are ink (near-black in light, near-white in dark),
     not blue.
6. `DESIGN.md` has the three split bullets and the Design tokens bullet.
7. **The report includes:** the final token code for both platforms; the list of `HyperlinkButton`s without an icon;
   whether `controlActiveState` / the live macOS run showed the ink accent; screenshots referenced by artifact path.

## Expected score change

- E1 3.0 → 5.0 (to 5.5 after WO-04 to WO-07 apply it)
- E3 5.5 → 6.0
- I3 7.0 → 7.5 (the token parity test)
- F1 6.5 → 6.5 (the duplicate pill gone, but the popover duplicate stays until WO-06)

## Files owned

- `macos/Sources/OpenTypeless/DesignSystem.swift`
- `windows/src/OpenTypeless/UI/DesignSystem.cs`
- `windows/src/OpenTypeless/App.xaml` (and `App.xaml.cs` only for `Brand.Register`, if used)
- `macos/Resources/Assets.xcassets/**` (new)
- `macos/scripts/build-app.sh`
- `macos/Sources/OpenTypeless/SettingsWindow.swift`
- `windows/src/OpenTypeless/UI/SettingsWindow.xaml`
- `windows/src/OpenTypeless/UI/SettingsWindow.xaml.cs`
- `windows/src/OpenTypeless/UI/SettingsPage.cs`
- `macos/Sources/TypelessCore/Usage.swift`
- `windows/src/TypelessCore/Usage.cs`
- `testdata/usage-cases.json`
- `UsageTests.cs` / `UsageTests.swift`
- `scripts/ci/test_design_tokens.py` (new)
- `docs/DESIGN.md` §UI
- `i18n/strings.json` (+ the regenerated `TranslationsJSON.swift`)
