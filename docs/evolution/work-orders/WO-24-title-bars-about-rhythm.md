# WO-24: The frame and the rhythm: native title bars, About, spacing on the grid

*Judge, 2026-12-11. Round 5 (in parallel with WO-22 and WO-23). Main dimensions: E3 Settings pages (7.75 at the round-4
final; 8.0 if WO-22 is accepted), E1 Brand & visual identity (6.75; 7.0 after WO-23), I1 Code health (6.75), E7 History &
Scratchpad (7.0), F1 Information architecture & copy (7.25; 7.75 after WO-22). One Worker, both platforms. Research:
`../research/reference-apps-round4.md`, Top 10 items 7 and 9; `../research/audit-round4.md` finding 11 (deferred in
round 4).*

## Why

1. **The Windows windows draw their own title bars.** Settings has an empty 32 px `Grid` named `TitleBarArea`
   (`SettingsWindow.xaml:20`) and says the app's name in the navigation pane's header instead (`:38-44`); the Scratchpad
   builds the same empty 32 px grid in code (`ScratchpadWindow.cs:141-156`) and repeats "Scratchpad" as a heading in its
   sidebar. WinAppSDK 1.7 added the native `TitleBar` control (icon, title, the system's height, padding and caption
   button insets, the drag regions and the inactive state done for you); Windows 11's Settings, Notepad, Terminal, Dev
   Home and PowerToys use it. The csproj is on 1.8.
2. **There is no About.** Nothing in the app says where it comes from, what licence it has, or where to report a
   problem. macOS utilities put this in the app menu's About panel; settings-window apps (Windows Settings, PowerToys,
   Raycast, Ice) put an **About** section last. OpenTypeless' General already ends with Updates (version, What's new,
   Diagnostics), so About belongs right after it on both.
3. **Spacing is off the grid.** `Space` has the 4-pt scale on both platforms (`DesignSystem.swift:173-180`,
   `DesignSystem.cs:157-163`), yet the pages are written in raw 5s, 6s, 7s, 9s, 10s and 14s: of the padding and spacing
   literals in the settings pages, onboarding and the Scratchpad, about 60 on macOS (`SettingsPages.swift` 26,
   `Onboarding.swift` 22, `ScratchpadWindow.swift` 7, `AppsPage.swift` 5) and about 100 on Windows (`StylePage.cs` 32,
   `OnboardingWindow.cs` 18, `ScratchpadWindow.cs` 16, `AppsPage.cs` 10, `ShortcutPage.cs` 9, `ProvidersPage.cs` 6,
   `ModelsPage.cs` 4, `GeneralPage.cs` 2) are off it. The round-4 audit found this (finding 11) and deferred it. The fonts
   already have a lint (`design-tokens: strict`); spacing has none, so it drifts back with every order.

## What "done" looks like

### 1. Native title bars on Windows

- **Settings:** `SettingsWindow.xaml`'s `TitleBarArea` becomes a `TitleBar` (same name, so `SetTitleBar(TitleBarArea)`
  in the constructor still works) with the app icon and the title **OpenTypeless**. The `NavigationView.PaneHeader` (the
  tile and the name, `:38-44`) goes: the name is said once, in the title bar, as Windows 11 Settings does. Its row height
  follows the control (32 if the control keeps the app's 32 px row with standard caption buttons; otherwise 48 with
  `AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall`, which only the constructor's three title-bar
  lines may set). The pane's first item is then WO-22's search box; check the pane in the picture with and without it.
- **Scratchpad:** `ScratchpadWindow.Build()`'s hand-made grid becomes a `TitleBar` with the icon and the title
  **Scratchpad** (the window's `Title`, already `L("草稿本", "Scratchpad")`), passed to `SetTitleBar`. The sidebar's
  "Scratchpad" heading goes; **New note** (and Ctrl+N) stays where it is, at the top of the sidebar.
- Both: the title dims when the window is inactive (the control does this); Narrator reads the window's name once.
- macOS keeps its unified toolbar and hidden title (WO-22 sets the settings window's title to the page).

### 2. About, last on General

- A last section, **About**, after Updates on both platforms, three rows, each with an icon-only open button
  (macOS `arrow.up.right.square`, Windows `Glyphs.OpenInNew`) whose accessible name is the row's action ("Open the
  project page", "Open all releases", "Report an issue"), and a tooltip with the same words:
  - **Project page**: subtitle "Open source, MIT licence" (the repository).
  - **All releases**: subtitle "Every version and what changed" (the releases page; the Updates section keeps its
    "What's new in …" row for the current version).
  - **Report an issue**: subtitle "Copy diagnostics first, under Updates" (the new-issue page).
- The URLs live in one place per platform: `macos/Sources/TypelessCore/ProjectLinks.swift` and
  `windows/src/TypelessCore/ProjectLinks.cs` (new): `repository`, `releases`, `newIssue`, built from
  `https://github.com/Tyler913/OpenTypeless`. Both core suites check them against `testdata/project-links.json` (new).
  Nothing else is changed to read them (the API client's referer stays as it is).
- Every new title, subtitle and accessible name is an `L("中文", "English")` pair with its seven other languages (ja, ko, es, pt, ru, fr, de) in
  `i18n/strings.json`.
- **Index entries for WO-22:** list in the report, one per line in the index's form, the About section and its three
  rows, so the orchestrator adds them to `SettingsIndex` when merging (WO-22's `test_settings_index.py` would otherwise
  not know them, and its check only fails for index entries without a page string, not the other way round).

### 3. Spacing on the grid, and a lint that keeps it there

- `scripts/ci/test_design_tokens.py` gets `lint_spacing(text, swift, where)` and its tests, beside `lint`: in a file
  marked **`design-spacing: strict`**, a line without `spacing-exempt: <reason>` may not give a padding, spacing or
  margin literal other than 0, 1, 2 or a multiple of 4. Read: Swift `.padding(N)`, `.padding(.edge, N)`,
  `.padding(EdgeInsets(…))`, `spacing: N`; C# `Spacing = N`, `RowSpacing` / `ColumnSpacing = N`, `new Thickness(…)` in
  `Padding` and `Margin`, and the XAML attributes `Padding`, `Margin`, `Spacing`. Tokens (`Space.m`, `Space.M`) and
  expressions pass. A test asserts that at least the files below are marked, as the font lint asserts two.
- Apply it and mark these files: macOS `SettingsPages.swift`, `AppsPage.swift`, `Onboarding.swift`,
  `ScratchpadWindow.swift`; Windows `Pages/GeneralPage.cs`, `Pages/ShortcutPage.cs`, `Pages/ProvidersPage.cs`,
  `Pages/ModelsPage.cs`, `Pages/StylePage.cs`, `Pages/AppsPage.cs`, `OnboardingWindow.cs`, `ScratchpadWindow.cs`,
  `SettingsWindow.xaml`.
- Each off-grid value moves to the nearest step that keeps the look: 5, 6 → 4 or 8; 7, 9, 10 → 8 or 12; 14 → 12 or 16;
  18 → 16 or 20; 28 → 24 or 32. Prefer a `Space` token where one fits. Keep a value only where it's optical or
  structural (a 1-pt hairline inset, centring under a symbol, a system control's own metric), with `spacing-exempt:` and
  the reason. Widths, heights and radii are out of scope. **Report every change**, old → new, per file.
- WO-19's note 3: the Windows `AddRow` raw 10/62 becomes `CardRow`'s own padding and height where it's in a file above.

### 4. DESIGN.md

Three new bullets in §UI, after **Window sizes** and before **Home**: **Rhythm** (the 4-pt grid and the spacing lint, what
may be exempt), **Title bars** (Windows' native `TitleBar` in Settings and the Scratchpad; macOS' unified toolbar), and
**About** (the section, its rows, `ProjectLinks`). Nothing else in DESIGN.md.

## Files owned

- macOS: `SettingsPages.swift`, `AppsPage.swift`, `Onboarding.swift`, `ScratchpadWindow.swift`.
- Windows: `UI/SettingsWindow.xaml`; `UI/SettingsWindow.xaml.cs` (**only** the constructor's three title-bar lines
  33–35, `ExtendsContentIntoTitleBar` to `AppWindow.SetIcon`); `UI/Pages/GeneralPage.cs`, `ShortcutPage.cs`,
  `ProvidersPage.cs`, `ModelsPage.cs`, `StylePage.cs`, `AppsPage.cs`; `UI/OnboardingWindow.cs`; `UI/ScratchpadWindow.cs`.
- TypelessCore: `macos/Sources/TypelessCore/ProjectLinks.swift`, `windows/src/TypelessCore/ProjectLinks.cs` (new); one
  test in each core suite (new files); `testdata/project-links.json` (new).
- `scripts/ci/test_design_tokens.py` (**only** the new `lint_spacing`, its tests, and the strict-files test; not
  `REQUIRED_TOKENS`, which is WO-22's).
- `docs/DESIGN.md` (the three new bullets); `i18n/strings.json` (append).
- **Not**: `HomePage.*`, `HistoryPage.*` (WO-22 owns their hunks; their spacing is left for a later round);
  `MenuPopover.swift`, `PopoverWindow.cs` (WO-23 marks and cleans them); `DesignSystem.swift`, `UI/DesignSystem.cs`,
  `App.xaml` (WO-22 and WO-23; if `TitleBar` needs a style, set it on the element); `UISnapshots.*`, `scripts/ci/*` other
  than `test_design_tokens.py` (WO-22); `HUD.swift`, `HudWindow.cs` (frozen); `SessionController.swift` lines 150–900 and
  `AudioRecorder` (PR #85).

## Plan

1. Start from `claude/evolution-round-5` as the orchestrator names it. Read this order, the scout's items 7 and 9, and
   audit finding 11.
2. The lint and its tests first (so every later change is checked), then macOS (About, spacing), then Windows (title
   bars, About, spacing). Commit after each platform.
3. Checks: `python3 i18n/check.py`; `python3 -m unittest discover -s scripts/ci -p 'test_*.py'`; `dotnet test
   windows/tests/TypelessCore.Tests` where .NET exists; the prompts' SHA-256 unchanged. **Never run the app or
   `build-app.sh`.**
4. Report: `docs/evolution/reports/WO-24-report.md`: the spacing table (file, line, old → new, or exempt and why), the
   title bar's height and why, the About rows' index entries for WO-22, and a **compile-risks** list per platform (at
   least: `TitleBar` in XAML under WinAppSDK 1.8 and its namespace; `IconSource` from an `.ico`; `SetTitleBar` with a
   control rather than a `Grid`; the PaneHeader's removal and `NavigationView`'s pane layout; `EdgeInsets` changes inside
   a grouped `Form`).

## Acceptance

From code and checks:

1. Both builds green; all checks pass, including `lint_spacing` over every file marked strict (after the merge, that
   includes WO-23's two); its tests show it flags `.padding(7)`, `spacing: 10`, `new Thickness(14, 9, 14, 9)` and
   `Margin="0,6,0,0"` and passes tokens, 0/1/2 and exempt lines.
2. `SettingsWindow.xaml` has a `TitleBar` named `TitleBarArea` and no `PaneHeader`; `ScratchpadWindow.cs` passes a
   `TitleBar` to `SetTitleBar`, and its sidebar has no "Scratchpad" heading but still has New note.
3. About is General's last section on both, three rows, the URLs only in `ProjectLinks`, each button with its own
   accessible name; every new string in all nine languages.
4. The report lists every spacing change; no file outside the list above changed.

From CI's pictures (`ci-screenshots` branch, `pr-<n>/macos/…` and `pr-<n>/windows/…`):

5. `en-light/bottom-en-general.png` and `de-dark/bottom-de-general.png` on both platforms: About is the last section, its
   three rows aligned with the rows above, the open buttons at the trailing edge, nothing clipped in German.
6. `windows/en-light/settings-en-home.png`, `windows/en-dark/settings-en-general.png` and
   `windows/zh-light/settings-zh-home.png`: the title bar shows the icon and "OpenTypeless" on the left, the caption
   buttons on the right, the pane starts with the search box (or the first page if WO-22 isn't merged), no app name
   repeated in the pane.
7. `windows/en-light/scratchpad-en.png` and `windows/en-dark/scratchpad-en.png`: the title bar reads "Scratchpad"; the
   sidebar starts with New note.
8. No regression against round 4's pictures (`pr-87`) at the tightest sizes: `narrow-de-style.png`,
   `narrow-fr-shortcut.png`, `onboarding-de-2.png`, `onboarding-en-1.png` on both platforms: no text clipped, no control
   pushed out, rows still aligned to one leading edge.

## Expected score moves

E3 8.0 → **8.25** (one rhythm across the pages; About where settings-window apps put it). E1 7.0 → **7.25** (the Windows
windows look made for Windows 11; the name said once). I1 6.75 → **7.0** (a lint for spacing, as the fonts have, and
about 160 raw values gone). E7 7.0 → **7.25** (the Scratchpad's native title bar, no repeated heading). F1 7.75 →
**8.0** (where the app comes from, its licence and where to report a problem, all findable). Σ 2 × 0.25 + 3 × 0.25 + 4 ×
0.25 + 1 × 0.25 + 4 × 0.25 = **+3.5**.
