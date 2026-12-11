# WO-22 report: Find any setting, and land on it

## What

- **A settings index, shared** (`macos/Sources/TypelessCore/SettingsIndex.swift`, `windows/src/TypelessCore/SettingsIndex.cs`):
  88 entries, one per line (`page(…)`, `section(…)`, `row(…)` / `Page(…)`, `Section(…)`, `Row(…)`), the same on both
  and in the same order. 81 are on both platforms, 4 on macOS only (Accessibility, Press Return after inserting, the
  speech Engine, Use on-device recognition when offline in macOS wording) and 3 on Windows only (Keyboard & paste,
  Press Enter after inserting, its on-device-when-offline row). That makes **85 entries on macOS** (Home 1, History 1, General
  30, Shortcut 10, Vocabulary & Style 14, Apps 3, Providers 1, Models 25) and **84 on Windows** (the same, Models 24).
  `search(query, language, platform)` ignores case, accents and width (NFKD, marks dropped, lower case). It matches the
  current language and English, CJK anywhere and other scripts at the start of a word. Results are ranked: row title
  starts with the query, then a row word, then a section, then an extra word, then a page. Ties keep index order, and
  there are at most 8.
- **Tests**: `testdata/settings-search-cases.json` (33 cases, from a Python reference implementation: full-width,
  accents, de/fr/zh/ja/ko, platform-only rows, no match, blank, a one-letter query that fills all 8), run by
  `SettingsIndexTests.swift` and `SettingsIndexTests.cs` with titles, paths and normalisation. There's also
  `scripts/ci/test_settings_index.py`, which checks:
  - that both indexes hold the same entries in the same order;
  - that every title occurs as an `L(…)` pair in that platform's UI sources;
  - that a platform-only title occurs only on its platform;
  - the parser, through unit tests.
- **macOS** (`SettingsWindow.swift`):
  - An `NSSearchField` ("Search") sits under the app's name in the sidebar. While it holds text, its results replace
    the groups. Each result shows the page symbol, the title, and "Page › Section" in the caption style, secondary
    colour. With no match it shows "No settings match “…”".
  - ↓/↑/Return/Esc work in the field. The query lives on `SettingsNavigation.search` and is cleared when the window
    closes or a result is chosen. VoiceOver announces the result count.
  - `SettingsNavigation.land(on:)` opens the page. `PageScaffold`'s `ScrollViewReader` scrolls to the row's or section's
    `.id`, and `LandingTarget` lights it with `Brand.selection` for `Motion.feedback`, then fades it over
    `Motion.standard` (no fade under Reduce Motion; held in snapshots). It announces "Section, Row".
  - `SetupIssue.anchor`: Fix and `show(page:)` land on the fix.
  - Menus: Edit › Find… (⌘F, History's own box on History), and View ⌘1…⌘8 (`AppDelegate`).
  - The window title is the page name.
- **Windows**:
  - `Nav.AutoSuggestBox` ("Find a setting") is set up in `SettingsWindow.xaml.cs`. Its suggestions show the title over
    "Page › Section". `QuerySubmitted` (Enter or a click) opens a result; with nothing chosen, Enter opens the best match.
    Narrator gets the count through a UIA notification.
  - `PageBase.Land(section, row)` walks the visual tree for the `CardSection` and `CardRow` with those titles. A
    provider's card is found by its heading text instead. It focuses the row's control, calls `StartBringIntoView`
    (VerticalAlignmentRatio 0.5) and lights the row with `LandingHighlight`, the token brush behind the row inside its
    card. It announces "Section, Row".
  - `SetupIssues.Anchor(settings, page)`: Home's Fix and `Show(page)` land on the fix.
  - Accelerators: Ctrl+F, and Ctrl+1…8 on each `NavigationViewItem` with `KeyboardAcceleratorPlacementMode.Auto`.
- **Token** `selection.soft`, in both DesignSystem files and in `REQUIRED_TOKENS`. macOS `SidebarSelection` now uses it.
- **Snapshots**: `search-<lang>.png` and `landed-<lang>.png` on both platforms, added to `inventory()`.
  `landed-*` must differ from General's first screen by `BOTTOM_DIFFERENCE`, and both pictures are 660 tall on macOS.
  The job summary now counts each scenario's pictures from that scenario's own language (WO-19 note 4).
- **Docs**: in DESIGN.md, the Settings window and Design tokens bullets; in DEVELOPMENT.md, the CI paragraph. Seven
  strings were added to `strings.json` with all translations.

## How tested

Passing: `python3 i18n/check.py` (0 problems), `python3 scripts/ci/test_design_tokens.py`, and `cd scripts/ci &&
python3 -m unittest discover -p 'test_*.py'` (81 tests). No Swift or .NET toolchain was available here, so the Swift and
C# code was checked by reading it against existing usage in the repo; CI builds and runs it.

## Expected effect

Any setting is a few keystrokes away on both platforms. Fix goes straight to the switch or button that fixes the issue,
not to the top of a long page.

## Not done / limits

- macOS ProviderCard lives in `SettingsPages.swift`, which this order doesn't own. A missing-key landing on macOS
  scrolls to the card through its `ForEach` id (`provider.id`) but doesn't light it.
- A row the page isn't showing at the moment (for example one that appears only when a switch is on) can't be landed
  on. Windows lands on its section instead. macOS lights nothing but still opens the page.
- The Windows `ProviderCard` is found by its heading text and scrolled to and focused, but not lit.

## Compile risks

1. `ScrollViewReader` around a grouped `Form`: `scrollTo` by id may not reach rows that the form's table hasn't
   realised yet. `LandingProbe`, an `NSView` that centres itself in its `enclosingScrollView`, backs it up, and the
   snapshot also falls back to scrolling to the end.
2. `.id(...)` applied conditionally (through a `ViewModifier`) to a `Form` row's title and to a `SectionTitle` inside a
   `Section` header: this could change row identity, or SwiftUI might ignore it in a header.
3. `NSSearchField` as an `NSViewRepresentable` list row (`.listRowInsets(EdgeInsets())`, `.selectionDisabled()`) in
   the Liquid Glass sidebar: the field may take the sidebar's tint or row height oddly. The delegate's
   `control(_:textView:doCommandBy:)` is assumed to receive moveDown, insertNewline and cancelOperation.
4. `NavigationView.AutoSuggestBox` assigned from code after `InitializeComponent`. The suggestion items are `Grid`
   views (with `UpdateTextOnSelect = false`), not data.
5. `StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0.5, AnimationDesired = … })`: called right
   after `Focus(Programmatic)`, which brings the control into view too; the later call is expected to win.
6. `VisualTreeHelper.GetOpenPopupsForXamlRoot` in `UISnapshots.Capture(popups: true)`, with each popup's child
   rendered by `RenderTargetBitmap`. The suggestions' acrylic may render flat, and `IsSuggestionListOpen = true` on a
   box with programmatic focus is assumed to open the popup.
7. Others:
   - `NSAccessibility.post(element:notification:userInfo:)` is the same call `HUD.swift` makes.
   - The Combine `merge(with:)` of `$page` and `UserDefaults.didChangeNotification` drives the window title.
   - The `LandingHighlight` `Storyboard` animates `Opacity`.
   - The Edit › Find… menu item has a nil target, so it relies on the responder chain reaching the window's delegate.
   - `Windows.System.VirtualKey` is written out in full on purpose: importing `Windows.System` would make
     `DispatcherQueue*` ambiguous.

## How landing finds the row

- **macOS**: `CardSection` and `CardRow` read the landing from the environment (`settingsLanding`, plus
  `landingSection` from the enclosing section). A row lights up when its own title and its section's title match the
  anchor; a section title lights up when the anchor has no row. The view that lights up takes a fixed `.id`, which
  `PageScaffold` scrolls to.
- **Windows**: `PageBase.LandNow` takes the first visible `CardSection` whose `Title` is the section, then the first
  shown `CardRow` in it whose `Title` is the row. If neither exists, it falls back to the first `TextBlock` with the
  section's text and its `UserControl` (the provider card).

## Should-fix follow-up

The four should-fix items in `reviews/WO-22-review.md`, on `claude/evolution-round-5`.

1. **The `landed-*` picture now proves the landing scrolls to the row.**
   - Both platforms land on **Preferences › Language** (`UISnapshots.swift` `captureLanded`, `UISnapshots.cs`
     `CaptureLanded`). It is the 16th of General's 25 macOS rows, with 9 rows and four sections below it, so the page
     has to scroll and centring isn't clamped at the end.
   - macOS no longer falls back to the page's end. When neither `ScrollViewReader` nor the probe has centred the row, it
     steps down half a screen at a time until the row is laid out and its probe centres it. If the probe never centres
     it, it says so in the log.
   - `check_snapshots.py` `landed_errors` also fails `landed-<lang>` when it is within `BOTTOM_DIFFERENCE` (mean grey 2.0)
     of `bottom-<lang>-general`, where the scenario captures that picture (English and German, not live).
   - Tests in `test_checks.py`:
     - a landing that matches the end fails, even with a highlight's worth of difference;
     - nothing is compared when the end is missing, a different size, or not captured;
     - both apps use the same anchor, and it is mid-page by the shared index.
   - `DEVELOPMENT.md` describes the new anchor and the new check.
2. **The landed row keeps its identity.**
   - `LandingTarget` now has one branch. The soft fill is always behind the content, with its opacity following
     `landing?.lit`.
   - The scroll `.id` and the `LandingProbe` go on a view of their own in a second background. That view exists only
     during a landing, so the content's identity never changes, and the row keeps its hover, editing or recording
     state.
   - Windows already keeps the row. `LandingHighlight.Fill` is always in the row's grid and only its `Opacity` changes,
     so it needed no change.
3. **VoiceOver hears ↓ / ↑.**
   - `SettingsSearch.move(by:)` announces the selected result through the existing `announce`
     (`NSAccessibility.post` with `.announcementRequested`, macOS 26 target).
   - The words are "Title, Page › Section", the same as the accessible name of the Windows suggestion. The titles
     are already localized, so there are no new strings.
   - A test in `test_settings_index.py` keeps the two platforms alike.
4. **Faint query in `search-*`: no change.**
   - The macOS field is a plain `NSSearchField` with its default text colour. No `textColor`, `foregroundStyle` or
     `.secondary` reaches it, and the sidebar applies none to the field's row.
   - The capture draws it into a borderless off-screen window that is never key, through `cacheDisplay`. That doesn't
     draw the sidebar's vibrancy, or the active state, as the window server does. The faint text is that artefact,
     not the code.
   - A live picture of a typed query (adding `search-en.png` to the `--live` run) would confirm it. That is left for
     round 6.
