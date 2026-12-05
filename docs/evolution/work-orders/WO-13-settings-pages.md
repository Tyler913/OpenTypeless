# WO-13: The settings pages pass (vocabulary chips, tokens everywhere, colour for state only)

*Judge, 2026-12-05. Round 2, batch 2 (after WO-11 and WO-12 are merged; in parallel with WO-14). Main dimensions: E3
Settings pages (6.25, or 6.5 after WO-11), E1 Identity (6.0). One Worker, both platforms.*

## Why

Round 1 gave the settings pages tokens through their scaffolding only (WO-03), and the page-by-page pass was left for
round 2 (scorecard E3, INDEX "Round-2 candidates"). What is still wrong, verified now:
- **Raw sizes**: macOS still has **84** `.system(size:)` calls (161 at baseline), 16 of them at 11.5 pt, one 10.5 and
  one 9: 33 in `SettingsPages.swift`, 11 in `AppsPage.swift`, 24 in `HistoryPage.swift`, 8 in
  `ScratchpadWindow.swift`. The six Windows settings pages have 17 raw sizes (Apps 6, Providers 5, Style 3, Shortcut 2,
  Models 1; 11, 11.5, 12.5 and 13.5 px among them), History 10, Scratchpad 3. Neither file set is `design-tokens: strict`.
- **Vocabulary is a bare text area** on both platforms (`settings-*-style.png`: "Claude, OpenRouter, SwiftUI, GitHub,
  Typeless" in a box). Every competitor with a dictionary (Wispr, Superwhisper, VoiceInk) shows words as items.
- **Colour that isn't state**: the Fn emoji-picker note is a blue globe banner (`SettingsPages.swift:562`,
  `color: .blue`); a status colour is `.blue` (`SettingsPages.swift:2029`); the Providers page's "Get an API key" link
  is system blue (`SettingsPages.swift:825`; WO-07 review, round-2 note).
- **The sidebar logo** sits about 10 pt right of the row icons (WO-09 review K3; WO-10 skipped its optional item 7).
- **Numeric token parity** isn't tested: only colours are (WO-03 review, "Gap").
- **Windows Apps page has no app icons**; macOS shows each app's icon (`AppsPage.swift:192`). Parity drift.

## What "done" looks like

1. **Vocabulary as chips**, both platforms (Style page, "Vocabulary" section; macOS `SettingsPages.swift:1561-…`,
   Windows `StylePage.cs`): each term a removable chip (ink outline, Caption/Body role, a ✕ with an accessible name
   "Remove <term>"), wrapping in rows; an add field at the end that takes Return and also splits a pasted comma, 、 or
   newline list; Import / Export stay as they are. The stored value and its format do not change (the vocabulary
   string the prompts and `VocabularyHints` read). Learned terms (`LearnedTermRow`) keep their own list.
   - macOS: a `Layout` for the wrapping rows, in `DesignSystem.swift` as a reusable `ChipFlow` (one allowed addition to
     that file). Windows: an `ItemsRepeater` with a `UniformGridLayout`-free flow, or a small custom `Panel` in
     `DesignSystem.cs`.
2. **Every settings page strict**: add `// design-tokens: strict` to `SettingsPages.swift`, `AppsPage.swift` and the six
   Windows settings pages (`GeneralPage`, `ShortcutPage`, `ProvidersPage`, `ModelsPage`, `StylePage`, `AppsPage`), and
   fix every raw size to a `TextStyle` / `TextRole`. Keycaps and icons keep their `token-exempt` / icon exception.
   Nothing under 11 pt / 12 px.
3. **Colour for state only**: the globe banner becomes the neutral info banner (ink symbol); `:2029` uses the voice /
   ink roles WO-03 defined for recording / processing; links on the Providers page use ink (as `Onboarding.swift:388`
   already does). After this, `grep -n "\.blue\b\|Color.blue\|systemBlue" macos/Sources/OpenTypeless/{SettingsPages,AppsPage}.swift`
   is empty, and the Windows pages use no `AccentFill*` brush outside native controls.
4. **Sidebar logo** lined up with the row icons on macOS (the tile's leading edge at the icons' leading edge, ±1 pt in
   `en-light-live`), and its Windows counterpart checked (`SettingsWindow.xaml` `PaneHeader` margin `16,0,16,12`).
5. **Numeric parity test** in `scripts/ci/test_design_tokens.py`: `Space`, `IconSize`, `Radius`, the text-style sizes
   and the motion durations are read from both `DesignSystem` files and must be equal (extend the `// token:` scheme).
6. **Windows app icons** on the Apps page rows: the executable's icon (from the process path or the shell, 28 px),
   loaded off the UI thread and cached, with the generic app glyph as the fallback; snapshots use the sample profiles'
   fallback glyph (no lookups in snapshot mode, as macOS does with `UISnapshots.active`).

## Files owned

`macos/Sources/OpenTypeless/SettingsPages.swift`, `AppsPage.swift`, `SettingsWindow.swift` (sidebar header only),
`DesignSystem.swift` (the `ChipFlow` addition only); `windows/src/OpenTypeless/UI/Pages/{General,Shortcut,Providers,
Models,Style,Apps}Page.cs`, `DesignSystem.cs` (the chip panel only), `SettingsWindow.xaml` (`PaneHeader` only);
`scripts/ci/test_design_tokens.py`; `docs/DESIGN.md` §UI (chips, one line); `i18n/strings.json` (append).
**Not** `HistoryPage.*`, `HomePage.*`, `Onboarding*`, `UISnapshots.*` (WO-14 and WO-11 own them).

## Plan

1. `git merge --ff-only claude/evolution-round-2` (with WO-11 and WO-12 merged). Read this order, WO-03's review
   (tokens, the binding note: nothing white on the accent), WO-11's report (the R7/R8 changes you now build on).
2. Strict marking and raw sizes first (mechanical, both platforms), then colours, then chips, then icons, then the
   parity test.
3. Checks: `cd macos && swift build && swift test`; `python3 scripts/ci/test_design_tokens.py`; `python3 i18n/check.py`;
   `scripts/ci` tests; `dotnet test` where you have .NET. **Never run the app or `build-app.sh`.**
4. Report: `docs/evolution/reports/WO-13-report.md`, including the before/after raw-size counts per file.

## Acceptance (the Judge checks)

1. CI green; the token lint passes with the eight new strict files; the numeric parity test exists and passes.
2. `grep -c "\.system(size:" macos/Sources/OpenTypeless/{SettingsPages,AppsPage}.swift` is 0 apart from
   `token-exempt` lines, each with a reason; the same for raw sizes in the six Windows pages.
3. `settings-*-style.png` and `narrow-*-style.png` (all languages, both platforms): the vocabulary as wrapped chips,
   nothing clipped, the add field visible; zh terms render as chips too.
4. No system-blue pixel (B > 200, R < 80, 90 < G < 150) in any `settings-*-{shortcut,providers,style,apps,general,models}`
   picture on either platform.
5. `en-light-live` (macOS): the logo tile's left edge within 1 pt of the row icons' left edge.
6. Windows `settings-*-apps.png`: every row has an icon (the fallback glyph in CI), the same layout as macOS.
7. Parity: the chip look and behaviour compared side by side.

## Expected score moves

E3 6.5 → 7.25 (chips, tokens, state colour, the sidebar). E1 6.0 → 6.5 (no raw sizes left in the settings pages,
numeric parity enforced). I3 stays 8.0 (app icons close a drift row; the HUD is still the platforms' biggest
difference). About **+0.03** overall.
