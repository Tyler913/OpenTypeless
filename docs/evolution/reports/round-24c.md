# Round 24, batch C report: WO-160 (branch `claude/round-24c`)

*Worker, 2026-12-22. From `../work-orders/round-24.md`. The Core changes are tested on Linux. Swift and WinUI don't
build here, so CI will be the first compile of the Swift and the first run of the pictures. `Prompts.*`, `AudioRecorder*`
and the `hud-*` pictures aren't touched, and the version isn't bumped. Only batch C's files changed, plus
`i18n/strings.json`, which gets two keys added at the end, and its generated twin `TranslationsJSON.swift`.*

## WO-160: the panel knows the app in front from launch, its list fits the screen, and the mode running here is marked

- **The launch line** is at `macos/Sources/OpenTypeless/AppDelegate.swift:35`, in `applicationDidFinishLaunching` after
  `setUpStatusItem()`:
  `_ = PanelFrontApp.shared // WO-160: …`
  Nothing else in `AppDelegate` changes. `PanelFrontApp.shared` is a lazy static, so this line starts its observer at
  launch. Windows already reads the app in front at each opening (`PopoverWindow.Open`, `:173`), so it needs no change.
- **Core: `PanelModeList.shown(count:screenHeight:) -> (rows, more)`** is at `AppProfiles.swift:390` and
  `AppProfiles.cs:411`:
  - at 900 or more (`fullHeight`), every row shows;
  - from 800 (`middleHeight`), 4 show;
  - below 800, 3 show;
  - it never shows more than `count` (a negative count is treated as 0), and `more = count − rows`.
- **Shared cases:** `testdata/app-profile-cases.json` › `panelShown` (`:329`), 18 cases:
  - counts 0, 3 and 6 at heights 700, 800, 899, 900 and 1440;
  - 5 at 800;
  - 6 at 1080 (the height the snapshots use);
  - 4 at 799.5.
- **Tests:** `AppProfileTests.panelShownFollowsSharedCases` (Swift, `:163`) and `PanelShownFollowsSharedCases` (C#,
  `:169`) check `rows`, `more`, and that `rows + more == count`.
- **The screen read:**
  - macOS: `PanelScreen.visibleHeight()` (`MenuPopover.swift:583-592`) returns `screen.visibleFrame.height` (`:590`).
    The screen is the one holding the status item's `NSStatusBarWindow`, falling back to `NSScreen.main`, then to 900.
  - Windows: `ScreenHeightDips()` (`PopoverWindow.cs:290-297`) runs
    `var (work, _, scale) = WindowHelpers.MonitorAt(center);` (`:294`). The center is the tray anchor's, the same one
    `Place` uses. The result is `(work.Bottom − work.Top) / scale`, falling back to 900.
  - Both return 1080 in the snapshots, so the pictures show all 3 sample modes.
  - On Windows, the panel's `RenderKey` includes the number of rows shown, so a change of monitor re-renders the panel.
- **"+ N more":**
  - It's a row after the shown rows (macOS `moreButton`, `MenuPopover.swift:668`; Windows `PopoverWindow.cs:777`).
  - It's a caption in secondary text, at the rows' text edge.
  - A click lands on Keys & modes › Modes › Your modes (the title's anchor), with the tooltip "Set in Keys & modes".
  - The text is `L("还有 N 个", "+ N more")`, with N in `LocalNumbers`.
- **The dot:**
  - It marks the row of the mode the front line names, matched by mode ID through the same `AppProfile.frontMode`
    value the line comes from.
  - It's a filled circle, 6 pt / 6 DIP, in Keys & modes' glyph hue (macOS `HueGlyph.color(.keys)`, `:702`; Windows the
    tile's `hue` brush, `:749`).
  - It sits in the row's existing glyph column (`RowMetrics.iconSide` / the 16-wide grid column), so it adds no height,
    and the name keeps its x position. With no front line, there's no dot.
  - The marked row's accessibility value / ItemStatus is "Runs in Mail, ⌘1", and its tooltip is "Email reply · Runs in
    Mail".
- **Strings:** "+ {0} more" and "Runs in {0}" are in all 7 languages, in `i18n/strings.json` and in
  `TranslationsJSON.swift`.

### This session's review

The earlier worker made 3 commits: `ace44709` (Core, the cases and the tests), `f472ca0b` (the launch line) and
`10e44cc0` (both panels and the strings). I read them against the order and checked these points:

- the memberwise argument order of `YourModesList`, its only caller;
- that `HueGlyph.color(_:)`, `RowMetrics.iconSide` and `AppProfile.FrontModeLine` exist with the types used;
- explicit `self.` in the closures;
- no local name is declared twice;
- that `_anchor` is set before `Render` in `Open`;
- that the Ellipse is a new element on each row, with no shared parent.

I found nothing missing or wrong and changed no code. This commit adds only this report.

## Checks (Linux)

- `python3 i18n/check.py`, run twice: `1133 strings, 7 languages, 0 problems` both times, and no file changed.
- `python3 scripts/ci/test_design_tokens.py`: 32 tests OK.
- `(cd scripts/ci && python3 -m unittest discover -p 'test_*.py')`: 162 tests OK.
- `dotnet test windows/tests/TypelessCore.Tests --nologo`: Passed 807, Skipped 9, Failed 0.
- The Windows type-check: Build succeeded. There's no warning in `PopoverWindow.cs` or `AppProfiles.cs`. The 4
  warnings it prints are older ones in `SessionController.cs`, `Components.cs`, `OnboardingWindow.cs` and
  `AppsPage.cs`.

## CI risks

- **The Swift compile is unverified.** The new pieces are:
  - `PanelScreen`, a `@MainActor` enum used from the view's body;
  - `front.map(Self.frontLine)`, a static function passed as a value;
  - a `ZStack` holding an `if`.
  All are plain Swift 5 mode, but CI is their first compile.
- **`NSStatusBarWindow`** is matched by class name. If it's missing, the main screen is used, which only affects a
  multi-display setup.
- **`popover-*.png`:** the dot is new ink on Email reply's row, so the seeded pictures change as the order expects. The
  name text keeps its x position: the old leading padding of `iconSide + Space.s` is now the glyph column plus the
  `Space.s` gap. "+ N more" doesn't show in the pictures, because 3 modes fit at 1080. No new squeezed / clipped /
  trimmed line is expected in de or fr.
