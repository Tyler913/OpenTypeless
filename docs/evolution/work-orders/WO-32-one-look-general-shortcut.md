# WO-32: One finished look for every settings page, shown first on General and Shortcut

*Judge, 2026-12-13. Round 8 (2.14.1), phase A. From the owner's feedback on 2.14.0: "every page (General, Shortcut,
Vocabulary & Style, Apps, Providers, Models, Home) doesn't look good; the features are fine; UI is where to push very
hard". One Worker, both platforms in step. Starting point: `claude/evolution-round-8`. Pictures of today:
`/home/claude/shots/pr-89/{macos,windows}/<variant>/settings-en-*.png` (and `bottom-`, `narrow-`).*

## Why

Look at General, Shortcut, Apps, Providers in the pictures. Every page is the same flat stack: a small bold section
label, a grey slab, rows of plain text with a control at the far right, thin dividers, then the next slab. Nothing
leads the eye; rows on macOS have no icon (Windows rows have one, so the two apps also differ); explanations under
nearly every row add grey text; the content runs the full width of a wide window. It reads as a form, not a designed
app.

## The look (the brief every round-8 Worker follows; you build the shared parts)

Reference: macOS 26 System Settings, Windows 11 Settings, Raycast and Linear's settings. Practical, calm, native.

1. **A leading icon on every settings row, on both platforms.** A monochrome symbol (SF Symbol on macOS, the Fluent
   glyph the Windows row already has) in a small rounded tile (about 28 pt, radius 7, a soft neutral fill such as
   the selection token or a new `tile` token; symbol in secondary ink). Same icon meaning on both apps. Add a shared
   `RowIcon` (macOS) and the matching tile in Windows' `CardRow`/`SettingsCard` path so every page can use it with one
   argument. Rows without a meaningful icon (e.g. inside a fold) may omit it, consistently on both.
2. **Rows that breathe.** Minimum row height ~52 pt with a subtitle, ~44 without; title in body weight, subtitle in
   caption secondary; divider inset to the text's leading edge (not under the icon); controls vertically centred.
3. **Cards with an edge.** Radius 12, a hairline border (separator colour at low opacity) and a surface one step off
   the window background, in Light and Dark. Same on Windows (its `CardRow` borders/corners), so the two match.
4. **Section headers with rhythm.** Larger gap above a section (24) than between its title and its card (8);
   headline weight, primary or secondary ink by the platform's habit; the "?" help stays.
5. **A content column.** A max content width (about 680–720 pt/px) centred in the page area on wide windows, the same
   on both apps; narrow windows unchanged.
6. **Less text.** A row's subtitle stays only when it tells the user something the title can't; otherwise move it into
   the section's "?" help (keep the information, in `strings.json`). Remove now-unused string keys (check.py fails on
   unused keys).
7. **Buttons** in rows ("Record shortcut", "Add", "Test") share one size and style per platform.

Build these in the shared components so pages pick them up, then apply them fully to **General** and **Shortcut** on
both platforms, which become the reference pages the phase-B Workers copy. Keep every component's existing API working
(other pages and the landing/search code call them); add new parameters with defaults.

Every setting stays, and stays findable by search and landing. Windows and macOS change together. The HUD capsule is
not touched (`HUDColors`, `HUD.swift`, `HudWindow.cs`).

## Files owned

- macOS: `DesignSystem.swift` (Card, CardSection, SectionTitle, CardRow, CardDivider, RowSwitch, new RowIcon, tokens);
  `SettingsWindow.swift` only `PageScaffold` and its helpers (~566–800: content width, header spacing);
  `SettingsPages.swift` only `GeneralPage` (~11–520) and `ShortcutPage` (~520–880).
- Windows: `UI/DesignSystem.cs` (CardRow, section headers, tokens), `UI/SettingsPage.cs` (scaffold, content width),
  `Pages/GeneralPage.cs`, `Pages/ShortcutPage.cs`.
- `scripts/ci/test_design_tokens.py` and the design-token files if you add a token; `i18n/strings.json`; `DESIGN.md`
  (Design tokens, Cards and rows, Settings pages bullets).
- Not yours: `HomePage.*` (WO-33), other pages' blocks, `HistoryPage.*`, `SettingsWindow.swift` outside PageScaffold
  (the sidebar has a fresh flicker fix: don't touch `SettingsSidebar`, `SystemSelectionHidden`, the controller).

## Report

`docs/evolution/reports/WO-32-report.md`: the components' new API (so phase B can use it), before → after for each
General and Shortcut row (icon, title, subtitle kept or moved to help), and build risks.
