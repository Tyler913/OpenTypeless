# WO-22: Find any setting, and land on it

*Judge, 2026-12-11. Round 5 (in parallel with WO-23 and WO-24). Main dimensions: F1 Information architecture & copy
(7.25 at the round-4 final), F2 Accessibility (5.75), E3 Settings pages (7.75), I2 Test coverage (8.75). One Worker, both
platforms. Research: `../research/reference-apps-round4.md`, Top 10 items 1, 2, 5 and 8.*

## Why

1. **A setting can only be found by knowing which page it's on.** About 90 rows on 8 pages, General alone several
   screens long. Every reference app scored above 8 in the scout's study has a settings search that lists *settings*,
   not pages, and opens the page on the row: System Settings, Windows 11 Settings, Raycast (0.59), Windows Terminal
   (1.25), PowerToys.
2. **Fix opens a page, not the fix.** Home's and the panel's **Fix** and the launch flow open General or Providers at the
   top (`HomePage.swift:38` sets `navigation.page`; `HomePage.cs:263` calls `Navigate(page)`;
   `AppDelegate.swift:121-145` calls `show(page:)`), and the user hunts for the permission or the key on a long page.
3. **Nothing in the settings window answers the keyboard.** There is no way to switch pages from the keyboard
   (`AppDelegate.setUpMainMenu()` has only the app and Edit menus, `AppDelegate.swift:188-221`; Windows has no
   accelerators on the `NavigationViewItem`s, `SettingsWindow.xaml.cs:159-180`), and no ⌘F / Ctrl+F.
4. **The macOS window is always called "OpenTypeless"** (`SettingsWindow.swift:374`), so the Window menu, ⌘\`, Mission
   Control and VoiceOver's window name never say which page is open. HIG *Settings*: "Update the window's title to
   reflect the currently visible pane."

## What "done" looks like

### 1. One index of the settings, shared and checked

- `macos/Sources/TypelessCore/SettingsIndex.swift` and `windows/src/TypelessCore/SettingsIndex.cs` (new): one entry per page, per section and per
  row that has a fixed title: its page (the raw value, `general`), its section's title and its row's title as the
  `L("中文", "English")` pairs the pages use, a few extra words people search by (in English and Chinese: `mic`,
  `hotkey`, `api key`, `price`, `startup`, `beep`, `dark`…), and which platforms it's on (`both`, `macOS`,
  `windows`: macOS' Accessibility row is Windows' "Keyboard & paste"; "Press Return after inserting" is "Press Enter…").
  Rows whose title is built at run time ("OpenTypeless 2.12.0", "What's new in …", provider cards, app profiles,
  snippets) are found through their **section**. **One entry per line**, in the same order in both files, in a form a
  regular expression can read (the check's docstring states it).
- `search(query, language) -> [Result]` in both cores, the same algorithm: case-, accent- and width-insensitive;
  matches the current UI language's titles (other languages through the translation table, as `L` does) **and**
  English, so an English word works in any UI language; a CJK query matches anywhere in a title, a Latin one at the
  start of a word. Ranked: row title starts with the query, a word of a row title does, a section title, an extra
  word, a page title; ties in index order; at most 8.
- `testdata/settings-search-cases.json` (new), read by both core suites (`SettingsIndexTests.swift`,
  `SettingsIndexTests.cs`): at least 24 cases in en, zh, de, fr and ja, each a query, the UI language, the platform
  where it matters, the expected first result and the expected count (or a minimum). Include: a prefix (`mic`), a word
  inside a title (`clipboard`), a CJK substring (`剪贴`), an accented query without its accent (`resume` for a French
  title with `é`), an English query in the German UI, an extra word (`hotkey` → Dictation shortcut), a page (`apps`),
  a platform-only row, nothing found.
- `scripts/ci/test_settings_index.py` (new; CI runs every `scripts/ci/test_*.py`): (a) both index files list the same
  entries in the same order; (b) every entry's section and row pair occurs as `L("…", "…")` (C# also `L($"…", $"…")`)
  in that platform's UI sources (`macos/Sources/OpenTypeless/*.swift`; `windows/src/OpenTypeless/UI/**/*.cs`), so the
  index can't drift from the pages; (c) a platform-only entry occurs on its platform alone; (d) unit tests of the
  check's own parsing, as `test_design_tokens.py` has.

### 2. A search field where each platform's Settings app has it

- **macOS:** at the top of the sidebar, under the app's name, a native search field (`NSSearchField` through a
  representable, regular size, placeholder **"Search"**), as System Settings has it. While it holds text, the sidebar's
  three groups are replaced by the results: each a row with the page's symbol, the row's title in `body` and
  "Page › Section" in `caption` secondary; "No settings match “…”" when there are none. ↓ moves into the results,
  Return opens the selected one, Esc clears the field and gives the list back. The query and the results live on
  `SettingsNavigation` (the off-screen snapshots build the sidebar from it), and clear when the window closes or a result
  is chosen.
- **Windows:** `Nav.AutoSuggestBox` (where Windows 11 Settings puts it), set from `SettingsWindow.xaml.cs`, placeholder
  **"Find a setting"** (Windows 11 Settings' words), `QueryIcon` Search; suggestions are the same results, each the row's
  title over "Page › Section"; `SuggestionChosen` / `QuerySubmitted` open it. (WO-24 moves the app's name into the native
  title bar; the box is then the pane's first thing. This order doesn't touch `SettingsWindow.xaml`.)
- **⌘F / Ctrl+F** focuses the search field, except on History, where it focuses History's own search box (one hunk in
  each `HistoryPage`: a focus request, nothing else). macOS: an **Find…** item (⌘F) in the Edit menu. Windows: a
  `KeyboardAccelerator` on the window's content.
- Screen readers: the field's name is its placeholder; after each change of the results, VoiceOver and Narrator hear
  "{n} settings found" (or the empty line) once (`NSAccessibility` announcement; UIA notification, as the capsule
  announces).

### 3. Landing on the row

- Choosing a result opens its page, scrolls its row (or section) to the middle and **highlights** it: the row's fill is
  the soft selection for `Motion.feedback` (1.5 s), then fades out over `Motion.standard`; with Reduce Motion / animation
  effects off it shows for the same 1.5 s and goes without fading. In the UI snapshots it stays.
- The soft selection becomes a token: **`selection.soft`**, ink at 8 % in Light, white at 16 % in Dark, in
  `DesignSystem.swift` (`Brand.selection`, `// token: selection.soft`) and `UI/DesignSystem.cs` (the same line form),
  added to `REQUIRED_TOKENS` in `test_design_tokens.py`. The macOS sidebar's `SidebarSelection` uses it instead of its
  inline colour (`SettingsWindow.swift`, `SidebarSelection.fill`).
- How the row is found, **without editing any page file**:
  - macOS: `CardSection` puts its title in the environment; `CardRow` and `CardSection` take an anchor from the page,
    the section's title and the row's title (all as shown, so the index's `L(…)` gives the same strings), and draw the
    highlight when `SettingsNavigation`'s landing target is theirs. `PageScaffold` wraps its content in a
    `ScrollViewReader` and scrolls to the target with `anchor: .center` once the page has appeared. If `scrollTo` doesn't
    reach rows inside the grouped `Form` (name it as a risk), scroll the page's `NSScrollView` to the row's frame instead,
    as `UISnapshots.pageScrollView` already finds it.
  - Windows: `PageBase` (`UI/SettingsPage.cs`) gets `Land(section, row)`: it walks its tree for the `CardSection` whose
    `Title` matches and the `CardRow` in it whose `Title` matches, calls `StartBringIntoView(new BringIntoViewOptions {
    VerticalAlignmentRatio = 0.5, AnimationDesired = !Motion.Reduced })`, animates the row's card background through
    the token's brush, and gives keyboard focus to the row's trailing control when it is a `Control`.
  - After landing, VoiceOver and Narrator hear "Section, Row" once.
- **Fix lands on the fix.** `SetupIssue` (macOS, `HomePage.swift`) gains an `anchor` with a default value, so the
  panel's and other existing uses compile unchanged; `SetupIssues` (Windows, `HomePage.cs`) gains a method
  `Anchor(settings, page)` beside `Current`, whose signature doesn't change (the panel deconstructs it). The anchors:
  microphone permission → General › Permissions › Microphone; Accessibility (macOS) → its row; a missing key → the
  provider's card section on Providers, or with on-device speech the model row on Models.
  `SettingsWindowController.show(page:)` and `SettingsWindow.Show(page)` land on the first current issue's anchor on
  that page, when there is one; Home's Fix calls the same landing (`HomePage.swift:38`, `HomePage.cs:263`). So the
  panel's Fix (it calls `show(page:)`) and the launch flow land too, with no change to `MenuPopover.swift`,
  `PopoverWindow.cs` or `AppDelegate`'s launch code. A click in the sidebar never lands.

### 4. Keyboard and window name

- **Pages from the keyboard**, in sidebar order: Home 1, History 2, General 3, Shortcut 4, Vocabulary & Style 5, Apps 6,
  Providers 7, Models 8. macOS: a **View** menu in `setUpMainMenu()` with one item per page (⌘1…⌘8), which opens the
  settings window on that page if it's closed. Windows: a `KeyboardAccelerator` (Ctrl+1…Ctrl+8) on each
  `NavigationViewItem`, shown in its tooltip (`KeyboardAcceleratorPlacementMode.Auto`).
- **macOS window title = the page's title**, set on every page change and after a language change (it stays hidden; the
  Window menu, ⌘\`, Mission Control and VoiceOver read it). Windows keeps "OpenTypeless" (its convention). Both already
  reopen on the last page within a run (`show(page: nil)` keeps `navigation.page`; `Show(null)` navigates to `_page`):
  keep it so, and say so in DESIGN.md.

### 5. CI sees it

- `UISnapshots.swift` and `UISnapshots.cs` write two more pictures per **off-screen** scenario (not `--live`), at the
  default size:
  - `search-<lang>.png`: General behind, the field holding the current language's title of the **Microphone** section
    cut to its first 3 characters (2 in zh, ja, ko: `Mic`, `Mik`, `Mic`, `麦克`), the results showing. On Windows the
    suggestion list is the `AutoSuggestBox`'s own popup, which `RenderTargetBitmap` doesn't draw with the window: draw
    it in (render the child of each popup from `VisualTreeHelper.GetOpenPopupsForXamlRoot` at its offset), or the
    picture has no results.
  - `landed-<lang>.png`: General landed on **Updates › Diagnostics** (far down the page; WO-24 puts About after it), the highlight held.
- `check_snapshots.py`: both in `inventory()` (contact sheets follow); `landed-*` must differ from
  `settings-<lang>-general.png` by at least `BOTTOM_DIFFERENCE` (a capture that didn't scroll fails); on macOS both are
  660 tall (`MAC_HEIGHTS`). `test_checks.py` covers both rules. Fix WO-19's note 4 while there: the job summary counts
  pictures per scenario from that scenario's own language (`run_snapshots.py:245`).
- `DEVELOPMENT.md`: the CI paragraph names the two pictures.

### 6. DESIGN.md

The **Settings window** bullet (search, results, landing and its highlight, Fix landing, ⌘1…⌘8 / Ctrl+1…8, ⌘F, the
window title, the last page kept) and the **Design tokens** bullet (`selection.soft`). Nothing else in DESIGN.md.

## Files owned

- TypelessCore: `macos/Sources/TypelessCore/SettingsIndex.swift`, `windows/src/TypelessCore/SettingsIndex.cs` (new); `macos/Tests/TypelessCoreTests/SettingsIndexTests.swift`,
  `windows/tests/TypelessCore.Tests/SettingsIndexTests.cs` (new); `testdata/settings-search-cases.json` (new).
- macOS: `SettingsWindow.swift`; `DesignSystem.swift` (**only** `enum Brand`'s new token and `CardSection` / `CardRow`,
  plus new helper types placed directly after `CardRow`'s extension); `HomePage.swift` (**only** `SetupIssue` and the
  Fix button at `:38`); `HistoryPage.swift` (**only** the search field's focus request); `AppDelegate.swift` (**only**
  inside `// MARK: - Main menu`: `setUpMainMenu()` and new action methods placed before `openSettingsAction`);
  `UISnapshots.swift`.
- Windows: `UI/SettingsWindow.xaml.cs` (**not** the constructor's three title-bar lines 33–35, `ExtendsContentIntoTitleBar`
  to `AppWindow.SetIcon`, which are WO-24's; constructor additions go after `BuildNavigation();`); `UI/SettingsPage.cs`;
  `UI/DesignSystem.cs` (the token, `CardSection`, `SectionBody`, `CardRow`); `UI/Pages/HomePage.cs` (**only**
  `SetupIssues` and the Fix button at `:262-263`); `UI/Pages/HistoryPage.cs` (**only** the focus request);
  `UI/UISnapshots.cs`.
- `scripts/ci/check_snapshots.py`, `run_snapshots.py`, `test_checks.py`, `test_settings_index.py` (new);
  `scripts/ci/test_design_tokens.py` (**only** the `REQUIRED_TOKENS` set).
- `docs/DESIGN.md` (the two bullets above), `docs/DEVELOPMENT.md` (the CI paragraph), `i18n/strings.json` (append).
- **Not**: `SettingsPages.swift`, `UI/Pages/GeneralPage.cs` and the other page files (WO-24); `UI/SettingsWindow.xaml`
  (WO-24); `MenuPopover.swift`, `UI/PopoverWindow.cs`, `UI/TrayIcon.cs`, `App.xaml.cs`, `enum Logo`, `AppDelegate`'s
  status item (WO-23); `HUD.swift`, `HudWindow.cs` (frozen); `SessionController.swift` lines 150–900 and `AudioRecorder`
  (PR #85); `App.xaml`.

## Plan

1. Start from `claude/evolution-round-5` as the orchestrator names it. Read this order and the scout's items 1, 2, 5, 8.
2. The core first (index, search, fixture, both test suites, the Python check), then macOS, then Windows, then the
   snapshots. Commit after each platform.
3. Checks: `python3 i18n/check.py`; `python3 -m unittest discover -s scripts/ci -p 'test_*.py'`; `dotnet test
   windows/tests/TypelessCore.Tests` where .NET exists; the prompts' SHA-256 unchanged. **Never run the app or
   `build-app.sh`.**
4. Report: `docs/evolution/reports/WO-22-report.md`: the number of entries per page and platform, the fixture's cases,
   how the landing finds a row on each platform, and a **compile-risks** list per platform (at least: `ScrollViewReader`
   with a grouped `Form`; `.id` on rows inside a `Form`; `NSSearchField` in a `List` row of a Liquid Glass sidebar;
   `NavigationView.AutoSuggestBox` from code; `StartBringIntoView` options; `GetOpenPopupsForXamlRoot` in the snapshot).

## Acceptance

From code and checks:

1. Both builds green, both core suites green with `SettingsIndexTests` running the same fixture; `test_settings_index.py`
   passes and its parsing is unit-tested; `i18n/check.py` 0 problems; `selection.soft` defined on both with equal
   values and required by `test_design_tokens.py`; no inline soft-selection colour left in `SettingsWindow.swift`.
2. No page file changed (`git diff --stat` shows none of `SettingsPages.swift`, `AppsPage.*`, `Pages/*Page.cs` but the
   HomePage and HistoryPage hunks named above); `SetupIssues.Current`'s signature unchanged.
3. `show(page:)` / `Show(page)` and Home's Fix land; a sidebar click doesn't (read the code paths).
4. ⌘1…⌘8 in a View menu, Ctrl+1…8 on the items, ⌘F / Ctrl+F bound; the macOS window title follows the page.
5. Highlight and scroll behind `Motion.reduced` / `Motion.Reduced`; held in snapshots.

From CI's pictures (`ci-screenshots` branch, `pr-<n>/macos/…` and `pr-<n>/windows/…`):

6. `macos/en-light/search-en.png`, `windows/en-light/search-en.png`, `macos/zh-dark/search-zh.png`,
   `windows/zh-dark/search-zh.png`, `macos/de-dark/search-de.png`, `windows/de-dark/search-de.png`: the query in the field,
   at least three results, the first a Microphone row or section, each result with its "Page › Section" line, nothing
   clipped.
7. `landed-en.png` in `en-light` and `en-dark`, both platforms: General scrolled so the Diagnostics row is in the middle
   third, its highlight visible edge to edge on the row (not on the page), readable in both themes; `landed-de.png` in
   `de-light` the same.
8. Every `settings-*.png` and `narrow-*.png`: the empty field at the top of the sidebar (macOS) or pane (Windows), and
   the sidebar's eight pages still all visible at the minimum size (`narrow-*`).

## Expected score moves

F1 7.25 → **7.75** (a row is three keystrokes away from anywhere; Fix opens on the fix; the window names its page).
F2 5.75 → **6.0** (pages and search from the keyboard, discoverable in a menu and tooltips; results and landings
announced; the cap without the owner's VoiceOver and Narrator pass). E3 7.75 → **8.0** (the settings window has the
leaders' way-finding, in each platform's own place). I2 8.75 → **9.0** (a shared search fixture, a check that the index
matches the pages, and two pictures with a scroll check). Σ +2.0 + 1.0 + 0.5 + 0.75 = **+4.25**.
