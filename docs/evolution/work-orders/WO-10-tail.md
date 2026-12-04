# WO-10: The tail fix. Ink where the app means ink, one Windows layout fix, and the docs

**Size:** S (mechanical; the orchestrator can do it) · **Platforms:** macOS + Windows · **Depends on:** WO-07, WO-08,
WO-09 (all merged) · **Before:** the 2.8.0 release (recommended, not required)

## Why
- WO-09 made the macOS system accent `#757579` in dark mode. App code that still draws in the system accent turns mid
  grey there.
- In the HUD, the "learned" and "answer" glyphs already have, against the owner's "keep the capsule's look": in
  `2a41118` `en-dark/hud-learned.png` the glyph is `#757579`, where it was `#E6E6EA`.
- Windows' German onboarding step 2 overflows. This is WO-07 finding O6.
- The docs still call ink "the app accent".

## Exact edits

1. **`macos/Sources/OpenTypeless/HUD.swift`**
   - Lines 511 and 515: `tint: .tint` → `tint: Brand.ink`. `NoticeRow` is generic over `ShapeStyle`, so a `Color`
     works.
   - Comment at line 434: "tinted with the accent colour" → "tinted with ink".
   - Comment at line 766: "a small pill in the accent colour" → "a small pill in ink".
2. **`macos/Sources/OpenTypeless/HistoryPage.swift`**: replace every `Color.accentColor` with `Brand.ink`, keeping each
   opacity. These are lines 69, 70, 72 (the drop target's border, fill and label) and 332 (the selected row's fill at
   0.16).
3. **`macos/Sources/OpenTypeless/SettingsPages.swift:658`**: `Color.accentColor` → `Brand.ink` (the shortcut
   recorder's dashed border).
4. **`macos/Sources/OpenTypeless/DesignSystem.swift`**
   - Lines 39–41 (`Brand`'s doc comment): "Ink is everything at rest, and is the app accent (the asset catalog's
     `AccentColor` holds the same value)" → "Ink is everything at rest. The macOS system accent is
     `systemAccent` (`accent.system`): ink in Light mode, a mid grey in Dark mode".
   - Line 43 (`ink`'s comment): "The app accent: selection, …" → "Everything at rest: the app's own selection, fills,
     focus, step dots and brand-neutral icons. On Windows it is also the system accent."
   - Comments only. No token value changes.
5. **`docs/DESIGN.md`**
   - "Less on the page":
     - "ink is everything at rest, and is the app accent" → "ink is everything at rest (on Windows it is also the
       accent; on macOS the system accent is `accent.system`, ink in Light mode and `#757579` in Dark)";
     - "(the onboarding's in the accent colour)" → "(the onboarding's in ink)".
   - HUD bullet:
     - "Liquid Glass tinted with the accent colour" → "Liquid Glass tinted with ink";
     - "a ↑ (an accent circle)" → "a ↑ (an ink circle)".
6. **`windows/src/OpenTypeless/UI/OnboardingWindow.cs`, `ProviderStep()`** (line 427):
   - `StepPanel(Space.XL)` → `StepPanel(Space.L)`, the spacing the other Windows steps use.
   - Put the step's panel in a `ScrollViewer` (`VerticalScrollBarVisibility = Auto`,
     `HorizontalScrollBarVisibility = Disabled`), so that no language can ever clip it. Apply this in `ProviderStep`
     only, or in the step host for every step if that is simpler.
7. **Optional, cosmetic:** the macOS sidebar header tile sits about 10 pt right of the row icons, because
   `listRowInsets` is only partly honoured (WO-09 K3). Reduce the header's leading padding in `SettingsSidebar.header`
   until the tile's left edge lines up with the row icons, within 2 pt. Check it in both off-screen and live
   pictures. Skip this if it can't be verified in this run.

## Acceptance
1. `grep -rn "accentColor\|tint: \.tint" macos/Sources/OpenTypeless` prints nothing.
2. On macOS, `en-dark/hud-learned.png` is identical to the `a868013` run: the glyph is `#E6E6EA` again. Every other
   HUD picture is unchanged.
3. In `snapshots-windows-{x64,arm64}/de-light/onboarding-de-2.png`, the whole model card **and** the "Du kannst sie
   jederzeit…" caption sit above the footer. en and zh are unchanged or better.
4. CI is green. `test_design_tokens.py` and `i18n/check.py` pass, with no strings changed.

## Files owned
The lines above in `HUD.swift`, `HistoryPage.swift`, `SettingsPages.swift`, `DesignSystem.swift`, `docs/DESIGN.md`
and `OnboardingWindow.cs`, plus `SettingsWindow.swift` for item 7 only.

## Score
No new points. It closes WO-07's O6, so WO-07 can be accepted (E6 7.0, G1 +0.5, I3 +0.5, E1 +0.5, about +0.085
overall). It also keeps the owner's capsule look.
