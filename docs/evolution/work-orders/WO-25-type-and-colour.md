# WO-25: Type and colour that hold up: Chinese headings in one weight, an amber ramp that stays amber in the dark

*Judge, 2026-12-11. Round 6 (in parallel with WO-26 and WO-27). Main dimensions: E1 Visual identity & design system
(7.0 at the round-5 final), E2 Home (7.75), J2 Localization (7.75). One Worker, both platforms. Research:
`../research/visual-notes-round5.md` items 1, 6 and 10 (the keycap's dark edge); `../reviews/WO-23-review.md` (Nice,
the keycap). Starting point: `claude/evolution-round-6` at `a6f8364` (2.13.0).*

## Why

1. **Every Chinese Windows heading mixes weights, character by character.** In `windows/zh-light/settings-zh-history.png`
   the page title 历史记录 draws 史 heavy and 历, 记, 录 light; the empty state's 还没有听写记录 does the same. On Home
   (`windows/zh-light/narrow-zh-home.png`) 按住 is heavy and 说话 light, and the cards' 按住说话 and 在这里试试 mix too.
   This is on every page title, card heading and button with a heading role, so every Chinese Windows user sees it
   all the time. It was round 4's item 4 and round 5's item 1. The cause is in one place:
   - `Ui.Style` (`UI/DesignSystem.cs:318-339`) gives Display, Title, Title2 and Headline `FontWeights.SemiBold`, and
     Display and Title the family `"Segoe UI Variable Display"` with no CJK font after it.
   - Segoe UI Variable has no Han glyphs. Each character then falls back on its own, and Microsoft YaHei UI has no
     SemiBold (it has Light, Regular and Bold), so neighbouring characters land on different faces or weights.
   - macOS has no such fault. The system font falls back to PingFang SC, which has every weight (`macos/zh-light/*`).
2. **Dark mode's amber goes brown.** The heatmap's low levels and the 30-day bars are `voiceFill` at 30, 50 and 75 %
   opacity over the card (`HomePage.swift:574` and `:1056-1062`; `HomePage.cs` `ActivityHeatmap.Shade` `:1328-1335` and
   the bars). Measured in `macos/en-dark/settings-en-home.png` on the #2E2E2E card:
   - level 1 is #6C552A (HSV saturation 0.61, value 0.42);
   - level 2 and every bar but today's are #966F27 (0.74, 0.59);
   - level 3 is #CB9024.

   Blending amber into grey takes out its saturation, and dark, desaturated orange is brown. It was round 4's item 9 and
   is one of the two reasons E1 didn't get its last quarter point in round 5. Light mode reads well and doesn't need to
   change.
3. **The Windows keycap has no edge in the dark.** In `windows/en-dark/popover-en.png` the keycap's face is #3A3A3E on the
   #323232 module, and its edge measures #333333 (`KeyCapColors.Border` dark is white at 10 %). macOS draws an edge of
   #4E4E52 on #282828 there. On Home's hero (`windows/en-dark/settings-en-home.png`) the key reads as a grey blot.
4. **Home is nearly on the grid already** (two values on macOS, `HomePage.swift:264` `spacing: -3` and `:774` `3`; none on
   Windows), but neither Home file is marked `design-spacing: strict`. WO-24 left Home for a later round. Marking it now
   costs little and keeps it there.

## What "done" looks like

### 1. One weight per heading in Chinese, Japanese and Korean on Windows

- For an app language of zh, ja or ko, every text role names a CJK face after the Segoe face, in one place:
  - Display and Title: `"Segoe UI Variable Display, <CJK>"`.
  - The other roles: `"Segoe UI Variable Text, <CJK>"`, so Latin text keeps its look.
  - `<CJK>` is Microsoft YaHei UI for zh, Yu Gothic UI for ja and Malgun Gothic for ko. These are the faces Windows
    itself uses for those UI languages.
- The heading roles (Display, Title, Title2, Headline) use a weight the CJK face has: **Bold** for zh, ja and ko, where
  SemiBold would be synthesised or split. Latin languages keep SemiBold.
- Controls the app doesn't style through `Ui.Style` should follow too, if a picture shows they mix: the navigation
  items, the `AutoSuggestBox`, the `TitleBar`, buttons. The way to do this is the theme's `ContentControlThemeFontFamily`
  resource, set from code when the language is set, or in `App.xaml`, which this order may edit.
- The choice of family and weight per language and role is a small pure function, so it can be tested on Linux:
  `windows/src/TypelessCore/UiFonts.cs` (new) and a test in `TypelessCore.Tests`. `Ui.Style` calls it. macOS needs no
  counterpart: it uses the system font.
- **The language switch at runtime.** A page built after a switch to Chinese uses the CJK family; a page already shown
  is rebuilt by the existing language-change path. Check this, and name the path in the report.
- Nothing changes in English, German or French: the families above begin with the same Segoe faces, and the weight is
  only changed for CJK.

### 2. An amber ramp that stays amber in the dark

- Three new colour tokens for the in-between levels, opaque (no opacity over the card), in both `Brand` blocks and
  compared by `test_design_tokens.py` as every token is:
  - `heat.1`, `heat.2`, `heat.3`, each with a Light and a Dark value.
  - Level 4 and today's bar stay `voiceFill`. Level 0 stays the neutral it is.
- **Light values:** the colours the current 30 / 50 / 75 % give on the light card, made opaque, so Light looks the same
  (±2 per channel in `en-light-used/settings-en-home.png`).
- **Dark values** must meet all of these:
  - hue between 30° and 42°;
  - HSV saturation ≥ 0.85;
  - level 1 at least 1.8:1 against the dark card (#2E2E2E on macOS, #2B2B2B on Windows);
  - each level at least 1.3:1 above the one before it;
  - level 3 below `voiceFill`, so today and the busiest days still stand out.

  A ramp that deepens toward ember (redder and darker at level 1) and brightens toward `voiceFill` reads as intended, not
  as mud: the brand is "Ink & Ember". Pick the values, and give their contrasts in the report.
- **Where the ramp is used:**
  - The heatmap's `shade(level)` (macOS) and `ActivityHeatmap.Shade` (Windows).
  - The legend's swatches ("Less … More").
  - The 30-day bars: past days take `heat.2`, today `voiceFill`. Empty days keep their neutral.
- A test in `test_design_tokens.py` checks the dark rules above on the token values, from the files, so the ramp can't
  drift back.

### 3. A keycap edge in the dark

- `KeyCapColors.Border`'s dark value (token `keycap.border`) becomes visible on a dark module. The target is the edge
  pixel at least 1.25:1 against the module behind it, as macOS's #4E4E52 on #282828 is.
- Windows must actually draw the border. If the value is already drawn and only too faint, raise the opacity (about
  0.18–0.22). If the `Border` element drops it, fix that.
- The token is shared, so macOS takes the same value. Check that its edge in `macos/en-dark/popover-en.png` doesn't
  become heavier than a hairline.

### 4. Home on the grid, and marked

- `HomePage.swift:264` and `:774`: move each to the grid, or mark it `spacing-exempt: <reason>` if it is optical (the
  `-3` may be a text-baseline pull-up). Mark `HomePage.swift` and `Pages/HomePage.cs` `design-spacing: strict`.
- Don't add the two files to `SPACING_STRICT_FILES`. WO-27 owns that list and adds them when it merges (last).

### 5. DESIGN.md

- **Design tokens** bullet (`:311`): the `heat.*` ramp and the rule it follows in Dark.
- **Heatmap** bullet (`:271`): the levels' colours by name.
- **Localization** bullet (`:324`): one sentence on CJK faces and weights on Windows.
- Nothing else in DESIGN.md.

## Files owned

- macOS:
  - `DesignSystem.swift`, **only** `enum Brand` and `enum KeyCapColors`.
  - `HomePage.swift`, **only** the 30-day bars' `fill`, the heatmap's `shade` and legend, the two spacing lines and the
    strict marker. **Not** `SetupIssue` (`:136-165`), which is WO-26's.
- Windows:
  - `UI/DesignSystem.cs`, **only** `Brand`, `KeyCapColors`, `Ui.Style` (`:318-339`) and `KeyCaps` (if the border needs
    it).
  - `App.xaml`, the theme font resource only, if used.
  - `UI/Pages/HomePage.cs`, **only** `ActivityHeatmap.Shade`, the legend, the 30-day bars' fill and the strict marker.
    **Not** `SetupIssues`.
- TypelessCore: `windows/src/TypelessCore/UiFonts.cs` (new) and its test (new file).
- `scripts/ci/test_design_tokens.py`: **only** `REQUIRED_TOKENS` (the three `heat.*`) and the new dark-ramp test. Not
  `lint_spacing` or `SPACING_STRICT_FILES`.
- `docs/DESIGN.md`, the three bullets above.
- **Not:**
  - `HUD.swift`, `HudWindow.cs` or `HudColors`: the capsule's look is frozen.
  - `SessionController.swift` lines 150–900, `AudioRecorder`.
  - Any file WO-26 or WO-27 owns.

## Plan

1. Branch from `claude/evolution-round-6`. Read this order and `visual-notes-round5.md` items 1, 6 and 10.
2. Windows fonts first: `UiFonts` and its test, then `Ui.Style`, then the theme resource if the pictures need it.
3. Then the ramp: the tokens and their test, then macOS, then Windows. Then the keycap and Home's spacing.
4. Commit after each platform.
5. Checks:
   - `python3 i18n/check.py`;
   - `python3 -m unittest discover -s scripts/ci -p 'test_*.py'`;
   - `dotnet test windows/tests/TypelessCore.Tests` where .NET exists;
   - the prompts' SHA-256 unchanged.

   **Never run the app or `build-app.sh`.**
6. Report: `docs/evolution/reports/WO-25-report.md`. It gives:
   - the font table (language × role → family, weight);
   - the ramp's values with their contrasts and saturation;
   - the keycap value;
   - the two Home spacing decisions;
   - a **compile-risks** list per platform. At least: a comma-separated `FontFamily` in code; setting
     `ContentControlThemeFontFamily` after the resources load; a `FontWeight` that a fallback face lacks;
     `Color.dynamic` for the new tokens.

## Acceptance

From code and checks:

1. Both builds are green, and all checks pass.
2. The `heat.*` tokens are equal on both platforms. The dark-ramp test passes on the values and fails on today's
   (opacity-blended) ones; show this in the report.
3. `UiFonts` has a test for zh, ja, ko and en per role. `Ui.Style` takes its family and weight from it.
4. Both `HomePage` files are marked strict and pass `lint_spacing`. No file outside the list above changed.

From CI's pictures (`ci-screenshots` branch, `pr-<n>/{macos,windows}/<scenario>/<file>`), side by side with `pr-88/`:

5. `windows/zh-light/settings-zh-history.png`, `windows/zh-dark/settings-zh-providers.png`,
   `windows/zh-light/narrow-zh-home.png`: every CJK heading is drawn in one weight. That covers 历史记录, 还没有听写记录,
   按住 … 说话, 按住说话 and 在这里试试. Latin text in the same lines (Alt, Esc, API Key) is unchanged.
6. `windows/en-light/settings-en-history.png`, `windows/de-light/narrow-de-style.png`: unchanged against `pr-88`, apart
   from pixels that WO-26 or WO-27 changed.
7. `macos/en-dark/settings-en-home.png`, `windows/en-dark/settings-en-home.png`, `windows/de-dark/narrow-de-home.png`:
   - every amber heatmap level and every bar samples at hue 30–42° and saturation ≥ 0.85;
   - level 1 is at least 1.8:1 against the card;
   - the four levels are told apart in the legend.

   `*/en-light-used/settings-en-home.png` is within ±2 per channel of `pr-88`'s at the same cells.
8. `windows/en-dark/popover-en.png` and `windows/en-dark/settings-en-home.png`: the keycap's edge is at least 1.25:1
   against what's behind it. On macOS it is still a hairline.
9. Every `hud-*.png` is pixel-identical to `pr-88`'s.

## Expected score moves

- **E1 7.0 → 7.5.** The two faults that held E1 in round 5 go: amber in the dark, and the type ramp in Chinese on
  Windows. The ramp becomes a named part of the system.
- **E2 7.75 → 8.0.** Home's chart and heatmap read as amber in the dark; Home's hero reads as one line in Chinese.
- **J2 7.75 → 8.0.** Chinese (and Japanese and Korean) Windows headings look as a native app's do.

Σ 3 × 0.5 + 2.5 × 0.25 + 2 × 0.25 = **+2.625**.
