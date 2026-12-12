# WO-25 report: Type and colour that hold up

Branch `claude/wo-25`, from round 6's head `569b0ac` (2.13.0 plus the round-6 plan). Neither the Swift nor the .NET
toolchain is available here, so neither build nor `dotnet test` was run: CI is the first build of this work.

## What

### 1. One weight per heading in Chinese, Japanese and Korean (Windows)

**`windows/src/TypelessCore/UiFonts.cs` (new).** A pure function of the UI language and the role:

- `UiFontRole` (Display, Title, Title2, Headline, Body, Caption, Reading: the app's `TextRole`, by name);
- `UiFontWeight` (Normal, SemiBold, Bold);
- `UiFont(string? Family, UiFontWeight Weight)`. A null family leaves the text block's own (WinUI's default face);
- `UiFonts.For(language, role)`, `UiFonts.CjkFace(language)`, `UiFonts.ControlFamily(language)` and `IsHeading(role)`.

| Language | Role | Family | Weight |
|---|---|---|---|
| zh | Display, Title | `Segoe UI Variable Display, Microsoft YaHei UI` | Bold |
| zh | Title2, Headline | `Segoe UI Variable Text, Microsoft YaHei UI` | Bold |
| zh | Body, Caption, Reading | `Segoe UI Variable Text, Microsoft YaHei UI` | Normal |
| ja | as zh, with `Yu Gothic UI` | | Bold / Normal |
| ko | as zh, with `Malgun Gothic` | | Bold / Normal |
| en, de, fr, es, pt, ru | Display, Title | `Segoe UI Variable Display` (as before) | SemiBold |
| en, de, fr, es, pt, ru | Title2, Headline | not set (as before) | SemiBold |
| en, de, fr, es, pt, ru | Body, Caption, Reading | not set (as before) | Normal |
| zh / ja / ko | controls (`ContentControlThemeFontFamily`) | `Segoe UI Variable Text, <CJK>` | (the control's own) |
| Latin languages | controls | WinUI's own resource, untouched | |

**`windows/tests/TypelessCore.Tests/UiFontsTests.cs` (new).** It checks:

- every role in zh, ja and ko, and the controls' family;
- every role in en, de, fr, ru and System, unchanged from before;
- no CJK heading is SemiBold, and no CJK text role is heavier than Normal;
- every family, in every supported language, starts with the Segoe face.

**`UI/DesignSystem.cs`, `Ui.Style`.** The weight and face lines are now one call, `StyleFont(block, role)`, a new public
method next to it. `StyleFont` takes both from `UiFonts.For(Localization.Resolved, role)`:

- it maps `UiFontWeight` to `FontWeights.Bold`, `SemiBold` or `Normal`;
- it sets `FontFamily` only when the family isn't null.

So a Latin language gets exactly the old assignments.

**The controls' theme face.** `StyleFont` calls `FollowLanguage(language)` (private, next to it):

- When the language differs from the last one seen, it sets `Application.Current.Resources["ContentControlThemeFontFamily"]`
  to `new FontFamily(UiFonts.ControlFamily(language))` for zh, ja and ko.
- When a Latin language comes after a CJK one, it removes the key again. It never touches the resource while every
  language seen has been Latin, so English, German and French see WinUI's own resource as before.
- It is wrapped in `try`/`catch`: if setting the resource failed, the controls would keep WinUI's face, and the text
  roles still name theirs.

`App.xaml` is not edited. A static resource there can't follow the language, and setting it for every language would
change the Latin controls.

**`KeyCaps`.** The key's label takes `Ui.StyleFont(label, TextRole.Headline)` instead of a bare `FontWeights.SemiBold`.
English is unchanged (SemiBold, no family). "右 Alt" is now Bold YaHei UI with Segoe for the Latin.

**The language switch at runtime.** Every page is built through `Ui.Text` / `Ui.Style`, so the first text styled in the
new language sets the controls' face before anything built in that language is shown.

- **Settings window.** The path is `SettingsWindow.OnSettingsChanged` (`UI/SettingsWindow.xaml.cs`):
  `Localization.Resolved != _language` → `BuildNavigation()`, `PageHost.Content = null`, `Navigate(page)`. New navigation
  items and the new page's controls get their templates at the next layout pass. By then the rebuilt page's text has
  set the resource.
- **Scratchpad.** `ScratchpadWindow.Show` calls `Build()` when `_language != Localization.Resolved`.
- **Panel.** The panel's state key includes `Localization.Resolved` (`PopoverWindow.cs:227`), so it rebuilds.
- **What stays.** A control built once in XAML keeps the face it got until the app restarts: the settings window's
  `AutoSuggestBox` and `TitleBar`. Its placeholder is Normal weight, which didn't mix in `pr-88`.

**Why Bold, and what it does to Latin in the same line.** The order asks for Bold in CJK. Bold is a weight that Microsoft
YaHei UI, Yu Gothic UI and Malgun Gothic all have. A text block has one weight, so the Latin in a CJK heading ("Alt" in
按住 右 Alt 说话, "API Key" in a provider title) is drawn in Segoe UI Variable at Bold (700) instead of SemiBold
(600). It keeps its face. Acceptance 5 says that Latin "is unchanged". The face is, but the weight is one step heavier,
and the pictures should be read with that in mind. English, German and French headings are unchanged.

### 2. The heat ramp

**Tokens.** They are in both `Brand` blocks: `Brand.heat1…3` in `DesignSystem.swift` and `Brand.Heat1…3` in
`UI/DesignSystem.cs`. Each line ends `// token: heat.N`, so `compare_tokens` holds them equal.

| Token | Light | Dark | Dark hue | Dark HSV sat. | on macOS card #2E2E2E | on Windows card #2B2B2B | above the level before |
|---|---|---|---|---|---|---|---|
| `heat.1` | `#FADEAE` | `#A75C0D` | 30.8° | 0.92 | 2.70:1 | 2.82:1 | — |
| `heat.2` | `#FBCC7C` | `#C07613` | 34.3° | 0.90 | 3.78:1 | 3.94:1 | 1.40:1 |
| `heat.3` | `#FEB63E` | `#DB931A` | 37.6° | 0.88 | 5.30:1 | 5.53:1 | 1.40:1 |
| `voiceFill` (level 4) | `#FFA000` | `#FFB020` | 39.2° | 0.87 | | | 1.40:1 |

**Dark.** The levels are spaced evenly in contrast, 1.40:1 apart, from ember (redder and darker at level 1) up to
`voiceFill`. Level 3 stays 1.40:1 under `voiceFill`, so today and the busiest days still stand out.

**Light.** Each value is the midpoint of what the old opacity gave on the two light cards (macOS #F7F7F7, Windows
#FBFBFB, measured in `pr-88/*/en-light-used/settings-en-home.png`). It is within 2 per channel of both:

| Token | macOS before → after | Windows before → after |
|---|---|---|
| `heat.1` | `#F8DCAC` → `#FADEAE` (+2) | `#FCE0B0` → `#FADEAE` (−2) |
| `heat.2` | `#FACB7B` → `#FBCC7C` (+1) | `#FDCE7E` → `#FBCC7C` (−2) |
| `heat.3` | `#FDB63E` → `#FEB63E` (+1, 0, 0) | `#FEB73F` → `#FEB63E` (0, −1, −1) |

**Where they're used.**

- macOS `HomePage.swift`:
  - `ActivityHeatmap.shade(_:)` gives levels 1–3 `Brand.heat1…3`. The legend draws `shade(0…4)`, so it follows.
  - `TrendChart.fill` gives past days `Brand.heat2` and today `Brand.voiceFill`.
  - Empty days are unchanged.
- Windows `Pages/HomePage.cs`:
  - `ActivityHeatmap.Shade(level, theme, highContrast)` takes the theme now. Levels 1–3 are
    `Brand.Brush(Brand.HeatN, theme)`.
  - `Render` computes `Brand.ThemeOf(this)` and `Brand.HighContrast` once, for the grid and the legend.
  - `TrendChart.Render` does the same and draws past days with `Shade(2, …)` and today with `Shade(4, …)`. The latter is
    exactly the old `Faded(Brand.VoiceFillBrush, 1)`.
  - In high contrast, where the Brand brushes give way to the system's, the levels stay the old faded system colour.
  - Both controls already render again on `ActualThemeChanged`.

**The test.** `scripts/ci/test_design_tokens.py`:

- `REQUIRED_TOKENS` gains `heat.1`, `heat.2` and `heat.3`.
- New helpers: `hsv`, `blend` and `dark_heat_problems`, with `HEAT_LEVELS`, `DARK_CARDS`, `LIGHT_CARDS` and
  `HEAT_OPACITIES`. Item 6 of the module docstring describes them.
- `RepositoryTokens.test_heat_ramp_stays_amber_in_the_dark` reads the Dark values from `DesignSystem.swift` (equal on
  Windows by parity) and checks:
  - the levels are opaque;
  - hue 30–42°;
  - saturation ≥ 0.85;
  - level 1 ≥ 1.8:1 on both dark cards;
  - each level, `voiceFill` last, ≥ 1.3:1 above and brighter than the one before.
- `RepositoryTokens.test_heat_ramp_looks_as_before_in_light` checks each Light value against `voiceFill` at 30 / 50 /
  75 % on both light cards, within 2 per channel. This is the order's "Light looks the same", held in code too. It goes
  one test beyond the order's "the new dark-ramp test" and touches nothing else in the file.
- `Parser.test_dark_heat_ramp_rules` covers two things:
  - The old opacity-blended ramp (`blend` gives #6D552A, #966F27, #CB9024, within 1 of CI's measured #6C552A…) fails.
    `dark_heat_problems` reports:
    ```
    heat.1 #6D552A: saturation 0.61 under 0.85 (it reads as brown)
    heat.2 #966F27: saturation 0.74 under 0.85 (it reads as brown)
    heat.3 #CB9024: saturation 0.82 under 0.85 (it reads as brown)
    ```
  - Each rule fails on its own: a red hue, a level 1 too dark for the card, a flat step, and a level 3 too close to
    `voiceFill`.

### 3. A keycap edge in the dark (Windows)

**The fault.** The order's two cases were "drawn but too faint" and "dropped by the `Border`". This is the second.
WinUI's `Border` draws its background inside the border by default (`BackgroundSizing.InnerBorderEdge`). So the face's
hairline, white at 10 %, lay on the lip's black at 45 % over the module:

- #323232 × 0.55 → #1C1C1C, + white 10 % → **#323232**, which is the module's own grey (CI measured #333333, 1.01:1).

macOS strokes the hairline over the face.

**The fix**, in `KeyCaps.Render` (`UI/DesignSystem.cs`). In Dark, and not in high contrast, the face is
`BackgroundSizing = OuterBorderEdge`. The face then reaches under its hairline, and the edge is #3A3A3E with white at
10 %, **#4E4E51**:

| Behind the key | Edge | Contrast |
|---|---|---|
| The panel's module, #323232 | #4E4E51 | 1.55:1 |
| The Windows card, #2B2B2B | #4E4E51 | 1.71:1 |
| macOS, #282828 | #4E4E52 | 1.78:1 |

Every row meets the order's target of at least 1.25:1.

**The token is unchanged** (`keycap.border` dark stays white at 0.10). The edge is now drawn where macOS draws it, so
raising the shared opacity wasn't needed, and the macOS hairline in `macos/en-dark/popover-en.png` doesn't change at
all.

**Light keeps `InnerBorderEdge`.** There the lip under the hairline is what gives the key its darker edge in
`pr-88/windows/en-light/popover-en.png`, and Light reads well.

### 4. Home on the grid, and marked

- `macos/Sources/OpenTypeless/HomePage.swift` and `windows/src/OpenTypeless/UI/Pages/HomePage.cs` say
  `// design-spacing: strict (…)`, under their `design-tokens` line. `lint_spacing` finds nothing in either.
  `SPACING_STRICT_FILES` is untouched (WO-27's).
- `HomePage.swift:264`, the try-it field's focus halo, `.padding(-3)`. **Exempt:** `spacing-exempt: the halo's 3 pt
  stroke, just outside the field`. It matches the same halo in `Onboarding.swift` and `SettingsPages.swift` and the
  `Radius.control + 3` corner it's drawn with. (The order's ":264 `spacing: -3`" is this line.)
- `HomePage.swift:774`, `LimitBar`, `VStack(spacing: 3)` → `spacing: Space.xs`. **Moved** to the grid, 1 pt, the
  progress bar over its caption. Windows' `LimitBar` already uses `Space.XS`.
- Windows `HomePage.cs`: nothing was off the grid. The 3 px gaps of the heatmap and the chart are named constants
  (`Gap`), which the lint reads as tokens, as before.

### 5. DESIGN.md

Three bullets, each edited in place on its own line:

- **Heatmap** (`:271`): the levels by name (`heat.1`–`heat.3`, then `voiceFill`), the legend, and the 30-day bars.
- **Design tokens** (`:311`): the `heat.*` ramp and its Dark rule, the key cap's hairline on the face in Dark, and the
  check script's ramp rules.
- **Localization** (`:324`): one sentence on CJK faces and Bold headings on Windows.

## Checks

- `python3 i18n/check.py`: 771 strings, 7 languages, 0 problems. No user-visible string was added.
- `python3 scripts/ci/test_design_tokens.py`: 27 tests, OK.
- `(cd scripts/ci && python3 -m unittest discover -p 'test_*.py')`: 93 tests, OK.
- All three ran before each of the five code and doc commits.
- Not run here: `dotnet test windows/tests/TypelessCore.Tests` and `swift test` (no toolchain).
- No prompts file was touched, so `Prompts.swift` / `Prompts.cs` and their SHA-256 are unchanged.
- **Files changed**: only the order's own.
  - `macos/Sources/OpenTypeless/DesignSystem.swift`: `enum Brand` only.
  - `macos/Sources/OpenTypeless/HomePage.swift`: the marker, the halo line, the `TrendChart` comment and `fill`,
    `LimitBar`'s spacing, `ActivityHeatmap.shade`. `SetupIssue` is untouched.
  - `windows/src/OpenTypeless/UI/DesignSystem.cs`: `Brand`, `Ui.Style` (with `StyleFont`, `FontRoleOf` and
    `FollowLanguage` beside it) and `KeyCaps`.
  - `windows/src/OpenTypeless/UI/Pages/HomePage.cs`: the marker, `ActivityHeatmap.Render`'s two `Shade` calls and its
    theme, `Shade`, `TrendChart`'s comment, theme and fill. `SetupIssues` is untouched.
  - `windows/src/TypelessCore/UiFonts.cs` and `windows/tests/TypelessCore.Tests/UiFontsTests.cs` (new).
  - `scripts/ci/test_design_tokens.py`: `REQUIRED_TOKENS`, the ramp helpers and tests, docstring item 6.
  - `docs/DESIGN.md`: the three bullets.
- **Not touched**:
  - HUD, `HudColors`, `HUDColors`, `AudioRecorder*`, `SessionController.swift`;
  - `App.xaml`;
  - WO-26's and WO-27's files.

## Compile risks

**Windows**

1. **A comma-separated `FontFamily` in code.** `new FontFamily("Segoe UI Variable Display, Microsoft YaHei UI")`. The
   constructor takes the same source string as XAML's `FontFamily="A, B"`, where commas give the fallback order. It
   compiles in any case, since it is a string. If the string weren't parsed as a list, the text would fall back as
   before, a picture fault rather than a build fault.
2. **Setting `ContentControlThemeFontFamily` after the resources load.**
   - `Application.Current.Resources[key] = new FontFamily(…)` and `resources.Remove(key)` use `ResourceDictionary`'s
     `IDictionary<object, object>` indexer and `Remove(object)`. Both compile.
   - At run time, the app-level key wins over `XamlControlsResources`' for every control whose template is applied
     afterwards. A control already templated keeps its face (see the language switch).
   - Any exception from the dictionary is caught. `Remove` is only called after this code set the key.
3. **A `FontWeight` that a fallback face lacks.** CJK headings are `FontWeights.Bold`. Microsoft YaHei UI, Yu Gothic UI
   and Malgun Gothic all have a Bold face, and Segoe UI Variable is variable up to 700. No CJK role asks for SemiBold.
   The Caption-plus-SemiBold texts in `PopoverWindow` and `HistoryPage` are outside this order, and now name YaHei UI
   through `Ui.Style`, so DirectWrite matches 600 to YaHei UI's Bold face for every character (one face, not a mix).
4. **`BackgroundSizing`.** `Microsoft.UI.Xaml.Controls.Border.BackgroundSizing` and the
   `Microsoft.UI.Xaml.Controls.BackgroundSizing` enum (`InnerBorderEdge`, `OuterBorderEdge`) are WinUI 3 API. The enum
   is written fully qualified, because `KeyCaps` is a `Control`, which has a `BackgroundSizing` property of its own.
5. **Names.**
   - `TypelessCore.UiFonts`, `TypelessCore.UiFontRole`, `TypelessCore.UiFontWeight` and `TypelessCore.AppLanguage?` are
     written fully qualified in `DesignSystem.cs`, which has no `using TypelessCore;`. `PopoverWindow.cs` already
     writes `TypelessCore.Localization.Resolved` the same way.
   - The new type names collide with nothing in either project.
6. **`ActivityHeatmap.Shade`'s signature changed** (`int` → `int, ElementTheme, bool`). Its only callers are in
   `HomePage.cs`, and all three are updated.
   - `TrendChart`'s `Fill` ternary mixes `SolidColorBrush` (`Faded`) and `Brush` (`Shade`). C# takes `Brush`, which
     converts implicitly.
   - The `Shade` switch arms are `SolidColorBrush`, target-typed to `Brush`.
7. **`UiFontsTests`** uses xUnit `Theory` / `InlineData` with `AppLanguage` values and collection expressions, as the
   other tests do. `UiFont` is a `readonly record struct`, so `Assert.Equal` compares by value.

**macOS**

1. **`Color.dynamic` for the new tokens.** `Brand.heat1…3` are `Color.dynamic(light:dark:)` with `UInt32` literals,
   the same overload as every other Brand token. `HomePage.swift` reads them as `Brand.heat1`.
2. `LimitBar`'s `spacing: Space.xs` is a `CGFloat` token, the same as the rest of the file.
3. Nothing else changed shape.

## APIs I wasn't sure of

- **When a runtime change to `ContentControlThemeFontFamily` reaches a control.** I'm confident that it reaches controls
  templated after the change, and that it doesn't re-template existing ones. That is why the order relies on the
  language-change rebuild. If CI's zh pictures show navigation items still mixing, the fallback is to rebuild the
  `NavigationView` on a language change. That is `SettingsWindow.xaml.cs`, WO-26's file, so it would be a follow-up.
- **DirectWrite's weight matching inside an explicit family list** (600 → YaHei UI Bold). This is from the documented
  nearest-weight rule, not measured. It only matters for the SemiBold texts outside the order (item 3 above).

## Parity

- The `heat.*` tokens are equal on both platforms (`compare_tokens`), used in the same three places (heatmap, legend,
  past days' bars), with today and level 4 `voiceFill` on both.
- **Fonts: Windows only, by design.** macOS's system font falls back to PingFang SC / Hiragino / Apple SD Gothic Neo,
  which have every weight (`macos/zh-light/*`), so `UiFonts` has no Swift counterpart. That is why it lives in
  TypelessCore without a twin and has no shared testdata.
- **Keycap.** In Dark both platforms now draw the hairline on the face (#4E4E5x). In Light, Windows keeps its hairline
  over the lip (a darker edge than macOS's #E0E0E0), as before. Neither token changed.
- **Home rhythm.** Both Home files are strict. Both `LimitBar`s use the 4-pt gap.

## Proposals (not done)

1. **`Ui.Text`'s raw-size overload** (`Ui.Text(text, size, weight)`, for files not yet on `TextRole`) doesn't name a CJK
   face. A file still on it with a heavy weight could mix in Chinese. The next step is to move the remaining callers to
   roles, or have that overload call `UiFonts` too.
2. **`StatusPill`** (`UI/DesignSystem.cs`, outside this order's blocks) and three Caption-plus-SemiBold labels in
   `PopoverWindow.cs` and `HistoryPage.cs` set `FontWeights.SemiBold` after `Ui.Style`. A `TextRole.CaptionStrong`
   (or a `weight:` argument on `Ui.Text`) that goes through `UiFonts` would make them Bold in CJK explicitly instead
   of by DirectWrite's matching.
3. **Rebuild the settings window's `AutoSuggestBox`** (or set its `FontFamily`) on a language change, so that the
   search box follows a runtime switch to CJK without a restart (`SettingsWindow.xaml.cs`, WO-26's this round).
4. **A CI picture of a ja and a ko page on Windows**, to check Yu Gothic UI and Malgun Gothic Bold, which no scenario
   shows today.
5. **Light keycap parity.** Draw the Windows hairline on the face in Light too, as macOS does. It would be a visible
   change, so I left Light alone.
