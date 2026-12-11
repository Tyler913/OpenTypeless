# WO-22 review: find any setting, and land on it

**Verdict: ACCEPT.** Reviewed at `cf95c69` (`git diff origin/main..HEAD`, base `d182b7b` = 2.12.0), from the code and
CI 48892889535's pictures (PR #88, green on both architectures of both apps). Nothing is must-fix. Four should-fix items,
none of which breaks a user path today; they go into round 6.

Local checks at `cf95c69`: `python3 i18n/check.py` (771 strings, 0 problems), `python3 -m unittest discover -s
scripts/ci -p 'test_*.py'` (86 OK, including `test_settings_index.py` and the snapshot checks). No toolchain here for
`swift test` / `dotnet test`; CI ran both. No change to `HUD.swift`, `HudWindow.cs`, `AudioRecorder` or
`SessionController.swift` lines 150–900; every `hud-*.png` is pixel-identical to `pr-87`'s in all scenarios on both
platforms.

## Acceptance, item by item

| # | Item | Result | Evidence |
|---|---|---|---|
| 1 | Index, search, fixture, check; `selection.soft` | **Done** | `SettingsIndex.swift` / `.cs`: 92 entries in the same order (About's four added by the orchestrator in `cf95c69`, rule 9). The same rank (row prefix 0, word 1, section 2, extra word 3, page 4), NFKD with marks removed, CJK anywhere, Latin at a word start, at most 8. `testdata/settings-search-cases.json` has 33 cases, read by both suites. `test_settings_index.py` checks order, the `L(…)` pairs in each platform's UI, and the platform-only rows. `Brand.selection` / `Brand.Selection` are equal and required. The inline fill in `SidebarSelection` is gone. |
| 2 | No page file changed but the named hunks; `SetupIssues.Current` unchanged | **Done** | Only `SetupIssue` and Fix in `HomePage.*` and the focus hook in `HistoryPage.*`. The page files' diffs are WO-24's. |
| 3 | `show(page:)` / `Show(page)` and Fix land; a sidebar click doesn't | **Done** | macOS `SettingsWindow.swift:654` (`issueAnchor`), `HomePage.swift:38-41`. `SettingsNavigation.page`'s `didSet` drops a landing on another page, so a click never lands. Windows `SettingsWindow.xaml.cs` `Show(page, landsOnIssue)` → `Land`; `HomePage.cs:263-268`, `:934`. |
| 4 | ⌘1…⌘8 View menu, Ctrl+1…8, ⌘F / Ctrl+F, the macOS title follows the page | **Done** | `AppDelegate.swift` View menu with `landsOnIssue: false`, and Edit › Find… sent to the key window's delegate. `SettingsWindow.xaml.cs:314-323` and the Ctrl+F accelerator on the content. `updateTitle()` runs on `$page` and on defaults changes. |
| 5 | Highlight and scroll behind reduced motion; held in snapshots | **Done** | `SettingsNavigation.land` (`:90`), `PageScaffold.scroll`, `LandingHighlight.Fade` (`DesignSystem.cs`). |
| 6 | `search-*` pictures | **Done** | See below. |
| 7 | `landed-*` pictures | **Done, but weakly proven** | The row is in the middle third on both platforms. See should-fix 1. |
| 8 | Empty field at the top; eight pages at the minimum | **Done** | All `settings-*` and `narrow-*` pictures. |

## Must-fix

None.

## Should-fix

1. **The `landed-*` picture can't tell a landing from a scroll to the end.**
   - The target (Updates › Diagnostics) sits about 70 pt above the page's end since WO-24 put About after it, so
     centring is clamped. On macOS, `landed-*` equals `bottom-*-general` pixel for pixel except the highlight (diff box
     `245,380–936,418` in `en-light`, `en-dark`, `de-light` and `de-dark`). That is also exactly what the fallback in
     `UISnapshots.swift:241` (`captureLanded`: "from the page's end") would draw.
   - Windows logs "scrolled to 1548 of 1562 DIP": a real scroll, 14 DIP short of the end.
   - Whether `ScrollViewReader` or `LandingProbe` reaches a row inside a grouped `Form` on macOS is therefore not
     shown by any picture.
   - Fix:
     - Land the picture on a mid-page row, for example While recording › Sounds.
     - In `check_snapshots.py:301` (`landed_errors`), also require `landed-*` to differ from `bottom-*-general`.
2. **The landed row is rebuilt when a landing starts or ends** (`DesignSystem.swift:689`, `LandingTarget.body`).
   - `if let landing { content… .id(scrollID) } else { content }` gives the row a new identity when it becomes or
     stops being the target. Its subtree is rebuilt and its `@State` is lost: the hover state, an open `TextField`'s
     editing, a `ShortcutRecorder` mid-recording.
   - With a search from the same page, this happens under the user's pointer.
   - Fix: keep one branch. Apply the background and probe unconditionally with opacity 0, and set `.id` on every row by
     a stable value, or use `.id(landing == nil ? nil : scrollID)` on an always-present wrapper.
3. **VoiceOver isn't told which result ↓ / ↑ selected** (`SettingsWindow.swift:151`, `move(by:)`). Only the
   `.isSelected` trait changes, on a row VoiceOver isn't on. Windows gets this from the `AutoSuggestBox`.
   - Fix: announce the selected result's title and path after a move, as `announce` already does for counts.
4. **The macOS query is drawn fainter than the placeholder in `search-*`.**
   - "Mic" measures luminance 189 in `macos/en-light/search-en.png`. The placeholder "Search" in `landed-en.png`
     measures 128, and the live sidebar's placeholder measures 111.
   - This is probably the off-screen `NSSearchField` drawing inactive, but no live picture shows a typed query.
   - Fix: add `search-en.png` to the `--live` run, or check on a Mac. If it's real, the typed text needs `labelColor`.

## Nice

- `SettingsWindow.swift:170` (`announceResults`) announces at high priority on every keystroke, so VoiceOver's echo
  of each typed letter is cut off. Debounce about 300 ms. Windows (`SettingsWindow.xaml.cs:182`) does the same with
  `ImportantMostRecent`, which is milder.
- Windows `Land` (`SettingsWindow.xaml.cs:153`) and Ctrl+1…8 (`:319`) on the page already shown go through
  `Navigate` → `ShowPage`, which builds a new page. Its scroll position is lost before the landing scrolls again.
  Reuse the page when it's already the one shown.
- Windows `LandNow` (`SettingsPage.cs:181`, `:187`) focuses the row's control and then announces "Section, Row", so
  Narrator says the row twice. macOS doesn't move the focus. One of the two should change; parity favours the
  Windows behaviour, with the announcement dropped when focus moved.
- Windows `CardRow`'s highlight bleed (`DesignSystem.cs:777`, `-16,-10,-16,-10`) leaves a one-pixel notch at the card's
  bottom-right corner (`windows/en-light/landed-en.png`, about 905,371, enlarged).
- macOS `SetupIssue` (`HomePage.swift:146`) always anchors a speech issue to the provider's card. Windows
  (`HomePage.cs:934`) anchors on-device speech to Models › Speech model. If macOS can report a not-ready on-device
  engine, mirror it.
- `QueryIcon = Ui.Icon(Glyphs.Search, 12)` (`SettingsWindow.xaml.cs:31`) is a raw size. Use `IconSize.Small`.

## By the pictures (CI 48892889535)

- **`macos/en-light/search-en.png`, `windows/en-light/search-en.png`.** "Mic" gives 5 results on both, in the same
  order: Microphone (General › Permissions), Test microphone, Keep microphone ready, the Microphone section, Input
  device. Each has its path, and nothing is clipped.
  - macOS shows them in the sidebar in place of the pages, the first on the soft selection.
  - Windows shows them in the `AutoSuggestBox`'s popup (drawn in by `GetOpenPopupsForXamlRoot`). The popup is only
    the pane's width, so "Keep microphone ready" wraps to two lines.
- **`macos/zh-dark/search-zh.png`, `windows/zh-dark/search-zh.png`.** "麦克" gives four results on both, CJK matched
  inside titles (测试麦克风, 预热麦克风).
- **`macos/de-dark/search-de.png`, `windows/de-dark/search-de.png`.** "Mik" gives four results, the same on both.
  Windows wraps "Allgemein › / Berechtigungen".
- **`*/en-light/landed-en.png`, `*/en-dark/landed-en.png`, `*/de-light/landed-de.png`.** Diagnostics is in the middle
  third (macOS y≈399 of 660, Windows y≈342 of 651), with the soft fill edge to edge on the row, readable in both themes.
  - Windows dark fill measures about #4A4A4A on #2B2B2B.
  - On macOS the pinned title "General" sits over a hard cut of "Open at login" (pre-existing; visual notes #2).
  - On Windows the search box is focused in `landed-*`. This is the capture order (`CaptureSearch` runs first), not
    the app.
- **`macos/fr-light/narrow-fr-shortcut.png`, `windows/de-light/narrow-de-style.png`.** The field is at the top
  ("Rechercher", "Einstellung suchen") and all eight pages are visible at the minimum.
- **`macos/en-light-live/settings-en-general.png`.** The real Liquid Glass sidebar with the native search field under
  the name, and the soft selection on General.
