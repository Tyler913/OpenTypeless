# WO-103 and WO-104 report (batch A, 3.15.1)

*Worker, branch `claude/wo-103`. WO-104's History items (the follow-up chip, the footer's "in all") are another
worker's and aren't here. No version bump.*

## WO-103: the sidebar fits, its label is quiet

**Groups** (`SettingsPage.groups`, `SettingsPageInfo.Groups`): `[home, history] · Dictation [keys, recording, words,
style, apps] · [ai, general]`. `groupTitle` / `GroupTitle` answer "Dictation" for group 1 and nil otherwise; the "AI"
and "App" strings had no other use and left `i18n/strings.json`. The page order, and so ⌘/Ctrl+1…9, is unchanged.

**Windows** (`SettingsWindow.xaml.cs`, `SettingsWindow.xaml`):
- `GroupHeader(title)`: a `NavigationViewItemHeader` with its own one-line template (a `ContentPresenter`). The
  stock template binds `Text="{TemplateBinding Content}"` in a hard 40 px grid with a 14 px semibold style (read from
  WinUI 1.8's generic.xaml), so a `TextBlock` content couldn't be shown through it. The label is
  `Ui.Text(title, TextRole.Caption, Ui.Secondary)`, 48 in (the items' text edge: 4 margin + 40 icon column + 4), at
  the foot of a 28 px row, 4 above it. The last group gets the same header with no content, 12 tall: the gap alone.
- Items are 36 px: `NavigationViewItemOnLeftMinHeight` 32 in the NavigationView's resources, plus the item's own 2 px
  above and below.
- The footer is 8 px shorter: the chip's margin 4/4 (was 8/8), the About line 8 from the foot (was 12).
- Worked from 3.15.0's `narrow-en-general.png`: footer top was 447; the new list ends at about 445 and the footer
  starts at about 459 (Home 85, History 157, label 185, Apps 365, gap 377, AI 413, General 449 by item pitch; a
  ±2 px estimate). The CI check below is the real measurement.

**macOS** (`SettingsWindow.swift`):
- The `safeAreaInset` footer stands on `Surface.sidebar` (full width, past the safe area), so a row the list scrolls
  can't be drawn through the chip any more.
- The footer is 8 pt shorter, as on Windows (chip–About 4, foot 8). Estimated from 3.15.0's picture: the last row ends
  about 462, the chip starts about 472.
- The app name is `.fixedSize()` with a `Spacer(minLength: 0)`, so it's never cut to "OpenTypel…".

**CI**:
- Both snapshot tools write `sidebar.txt`, `<picture>\t<lastRowBottom>\t<footerTop>`, for every picture with the
  sidebar in it.
  - On macOS, `SidebarProbe` (an empty `NSView` behind the last page row, behind the last search result, and behind
    the footer, only when `UISnapshots.active`) is found in the hosting view and converted to the picture's
    coordinates in `writeBitmap`.
  - On Windows, `RecordSidebar` in `Capture` measures the last `NavigationViewItem` and the `PaneFooter`.
  - A last row that isn't laid out is written as `none`.
- `check_snapshots.py sidebar_errors` fails any line whose bottom is under the footer's top, any `none`, a missing
  file, or a missing `narrow-<lang>-<page>` line. It doesn't apply to live runs.
- `test_checks.py` has a test for this: passing at equality, a `none`, an overlap, a missing narrow line and a missing
  file, plus both tools writing the file. The fake runs now write `sidebar.txt`.
- `docs/DESIGN.md`'s sidebar paragraph describes all of this.

## WO-104 (minus History)

- **Panel landings:**
  - macOS: `MenuPopoverView.openSettingsAt`, which `AppDelegate` wires to
    `SettingsWindowController.showFromPopover(_:landingOn:closing:)`.
  - Windows: the `PopoverWindow` constructor takes `openSettingsAt`, and `App.ShowSettingsAt` calls the new
    `SettingsWindow.Show(SettingsAnchor, from)`, which lands in the same one step as `Show(page)`.
  - Ask's "Set a key" lands on `HomeMode.anchor(.ask)` / `HomeMode.Ask.Anchor()`, the same anchor as Home's tile, so
    WO-105's move of the Ask row carries over with it.
  - Fix lands on `SetupIssue.anchor` (macOS) / `SetupIssues.Anchor(settings, page)` (Windows). Either one opens the page
    alone if there's no anchor.
- **Search:**
  - **Result titles:** `SettingsIndex.resultTitles` / `ResultTitles` (by entry key) give the permission rows the titles
    "Microphone permission", "Accessibility permission" and "Keyboard & paste permission" (`Result.shownTitle` /
    `ShownTitle`, used by `title`). The row keeps its own title, which is what the landing matches.
  - **Translations:** `i18n/check.py` counts the index's `Title("…", "…")` pairs as calls, and the new strings have
    their eight translations.
  - **Shared cases:** `settings-search-cases.json` cases can name the `title` the first result shows, and both suites
    check it (en "mic", de "Mik", the macOS Accessibility row and the Windows Keyboard & paste row). The UI-language test
    expects "Microphone permission" / "麦克风权限".
  - **macOS result path:** `SettingsSidebar.wrappingPath` makes the page name unbreakable: non-breaking spaces and
    hyphens, and word joiners between CJK letters. There's a no-break space before the "›" and a normal one after it, so
    a line breaks only after " › ". VoiceOver still reads `path`. Windows is unchanged, since it already fits on one
    line.
- **Ask tile:** the caption is "Set a key" with no "›" (`HomeMode.setAKey` / `HomeModes.SetAKey`). The strings.json
  key was renamed in place, and the translations lost their "›".
- **CI folds closed:**
  - On macOS, `LinksSection` starts closed in the snapshots too and follows `SnapshotFolds.shared.open`, which
    `UISnapshots` sets only around the `bottom-*` capture (in `save`'s scrolled-to-end step) and the `links-*` view.
  - On Windows, `ShortcutPage._linksOpen` starts false, and `LinksFold` is exposed. `UISnapshots.OpenFolds` opens it
    for `CaptureScrolledToEnd` and `CaptureLinks` and closes it after.
  - So `default-*` and `layout.txt` measure Keys & modes the way a user first sees it.
- **summary.md intro** (`run_snapshots.py report`):
  - It names the 3.15 pages and says folds are closed (open in `bottom-*` / `links-*`) and the sidebar is checked.
  - It names AI providers for the warning picture, Keys & modes' links, and Words / Apps / AI providers for the crowded
    pictures.
  - It describes the real landing, Recording & text › Microphone › Input device, in both the off-screen and live text.

## Not done, and why

- **README vocabulary.png from `opening-en-words.png`:** this needs `scripts/readme_images.py` (one line:
  `en-dark-live/opening-en-style.png` → `…-words.png`) and the README caption. I was told not to touch that script.
  - An alias picture can't do it: the script reads `opening-en-style.png`, which is Style's own picture, so a Words
    alias under that name would replace it.
  - Left for the orchestrator.
- **DESIGN lines owned by the other workers' pages:** I left these alone to avoid conflicts on one-line paragraphs.
  - The Home paragraph still says Ask shows "Set a key ›".
  - The quiet-sheet paragraph doesn't yet say that `layout.txt` is measured with folds closed.

## Tests (local)

- `python3 i18n/check.py`: 1048 strings, 0 problems.
- `python3 scripts/ci/test_design_tokens.py`: OK.
- `scripts/ci` unittests: 132 tests, OK.
- `dotnet test windows/tests/TypelessCore.Tests`: 742 passed, 9 skipped, 0 failed.
- Windows C# type-check (`-t:Compile` with the stubs): Build succeeded.
- Swift isn't built here; CI builds it.

## Risks

- The fit is estimated, ±a few px, from 3.15.0's pictures. `sidebar.txt` will say for certain.
  - If Windows still overlaps, shrink the label row to 24 or the gap to 8.
  - If macOS overlaps, its section gap is the unknown.
- **macOS probe:** if SwiftUI doesn't realise the General row while it's hidden under the footer, the line says
  `none` and the check fails. That's correct when the pages don't fit.
- **Windows header template:** the custom template drops the stock visual states (`HeaderTextVisible` / `Collapsed`).
  The pane is always open (`Left`, no toggle), so no state is needed there.
- **The new cut gate:** taking out the two labels and shortening the footer changes no text width, so no new cut is
  expected. The search path now never breaks inside a page name, so a long German section name might be cut at two
  lines where it used to wrap mid-name.
- `hud-*` pictures and `Prompts.*` aren't touched.
