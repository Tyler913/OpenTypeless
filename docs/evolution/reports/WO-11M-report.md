# WO-11 Part M report: macOS and the shared snapshot scripts

*Worker, 2026-12-05. Branch `wo-11m`, from `claude/evolution-round-2` (`da9adb2`). The app was not run (no
`--snapshot-ui`, no `build-app.sh`): everything visual is for CI to show.*

## What changed

| File | Lines | Change |
|---|---|---|
| `macos/Sources/OpenTypeless/UISnapshots.swift` | 66-76, 276-318 | One hosting view per Settings page goes through `settingsWide` 1600 × 1000, `settingsDefault` 960 × 660, `settingsMinimum` 860 × 540 in one window, captured after each resize (`save(_:sizes:)`, a nil URL = laid out only). `wide-*` for Home and History, `narrow-*` for all eight pages. The `--live` path is unchanged (one real window per page). Replaces `306b88c`'s `shrinkingFrom:`. |
| `scripts/ci/check_snapshots.py` | 31-71, 102-172 | The shared inventory (`settings_pictures`: default, then narrow, then wide, right after each page); width checks (`narrow_range`, `wide_minimum`, `size_errors`); `--platform`. |
| `scripts/ci/run_snapshots.py` | 24-35, 220-223 | `fr` in `LANGUAGES` (fr-light, fr-dark); timeout comment; the summary names the sizes. |
| `scripts/ci/test_checks.py` | 33-70, 89-178, 330-341 | Pictures at their real widths (`picture`); new tests for the inventory order and the width rules on both platforms (Windows numbers from the Part W Worker); the macOS app's sizes and names; counts derived from the inventory. |
| `macos/Sources/TypelessCore/WindowLayout.swift` (new) | all | The shared rules as pure functions: `historyListWidth`, `readingWidth` 680, `scratchpadColumn` 720, `centringInset`, `fieldWidth`. |
| `macos/Tests/TypelessCoreTests/WindowLayoutTests.swift` (new) | all | Their tests at the minimum, default and wide widths. |
| `macos/Sources/OpenTypeless/HistoryPage.swift` | 47-62, 283-301, 386-389, 413, 464-465, 538-540 | R4 `ListDetailLayout`; R5 header, scroll content and actions capped at 680. |
| `macos/Sources/OpenTypeless/ScratchpadWindow.swift` | 390-396, 426-446 | R6: the text view's inset follows its width (`centreColumn`, on `frameDidChangeNotification`). |
| `macos/Sources/OpenTypeless/SettingsPages.swift` | 899-922, 1495-1500, 1809-1814 | R8: `FieldRow` label column; model ID and other-language fields via `containerRelativeFrame` + `WindowLayout.fieldWidth`. Nothing in `UpdatesSection`. |
| `macos/Sources/OpenTypeless/HomePage.swift` | 500-540 | R3: `SpendLine` with `ViewThatFits`; amounts never below 0.8. |
| `docs/DESIGN.md` | §UI, "Window sizes" bullet | The three sizes and R3-R6, R8. |
| `docs/DEVELOPMENT.md` | §Continuous integration | French, the narrow and wide pictures, the width rules, `window-sizes.txt`. |

## The snapshot contract (shared with Part W)

Per language, in `inventory()` order, for each page in `home, general, shortcut, providers, models, style, apps,
history`: `settings-{lang}-{page}.png`, `narrow-{lang}-{page}.png`, then for `home` and `history` only
`wide-{lang}-{page}.png`. 32 pictures per off-screen scenario (was 22): 8 + 8 + 2 Settings, 4 onboarding, popover,
scratchpad, 8 HUD. The macOS `--live` run keeps its old 23 (no `narrow-*`/`wide-*`, plus `popover-live.png`); tested in
`test_live_inventory_is_the_off_screen_one_at_one_size_plus_the_real_panel`.

Widths, with the scale read from the page's `settings-*` picture (width / 960, to the nearest quarter):

| | macOS | Windows |
|---|---|---|
| `narrow-*` | 860 × scale ± 2 px | (860 − 24) × scale to 860 × scale + 2 (the PNG is inside the window frame, about 844 at 100 %) |
| `wide-*` | ≥ 1600 × scale − 2 | ≥ 1000 × scale (the runner's screen may clamp it) |

`window-sizes.txt` in a Windows scenario folder is ignored (only `*.png` are inventoried); tested.

## Each R row

| R | Status | Where / how |
|---|---|---|
| R1 heatmap | snapshot only, as ordered | Every Home picture now follows wide → default → minimum in one window. |
| R3 Spend at 640 | fixed | `HomePage.swift:500-540`. Label and amount on one line when both fit whole, else the amount under the label (`ViewThatFits`). Checked in an off-screen SwiftUI probe (not the app): at a 187 pt card "Diesen Monat", "В этом месяце", "Depuis le début" stack, "Today" stays on one line. Amount `minimumScaleFactor` 0.6 → 0.8. No stacking of Spend under Activity was needed. |
| R4 History list | fixed | `HistoryPage.swift:283-301`, a `Layout` (no `GeometryReader`): list = clamp(32 % of the card, 240, 340), 1 pt hairline, detail the rest. |
| R5 reading width | fixed | `HistoryPage.swift:389, 413, 464-465, 538-540`: header, text/Changes/Raw/banners and the action row each end within 680 of the pane's leading edge, **padding included** (text ends ≤ 664 from the edge). |
| R6 Scratchpad | fixed | `ScratchpadWindow.swift:390-396, 426-446`: inset = max(14, (width − 720) / 2), so the text container is at most 720 and centred; the scroll view (and its scroll bar) stays pane-wide. |
| R8 fields | fixed | Model ID: 270 at the default page width (739) and wider, minus every point the page loses below it, down to 180; other language 180 → 140 (`WindowLayout.fieldWidth`). Provider labels: a `ZStack` of both labels (hidden) sizes the column to the widest in the current language, never under 92, `lineLimit(1)` + `fixedSize` so none is cut. |
| R12 onboarding fr/ru | verify in CI | No change; `onboarding-fr-*` now produced. ru is not a CI scenario (only en, zh, de, fr). |
| R13 every page at the minimum | verify in CI | `narrow-{en,zh,de,fr}-*`. |
| R2, R7, R9-R11 | not applicable | Windows only. |

## Acceptance criteria (Part M's share)

1. Local: `swift build` OK; `swift test` 499 tests in 57 suites passed (incl. `WindowLayoutTests`);
   `scripts/ci` unit tests 62 OK; `test_design_tokens.py` 16 OK; `i18n/check.py` 0 problems (no new strings). Prompts
   untouched. CI itself: for the orchestrator.
2. R1: every Home picture is taken after the shrink, on both platforms' rules.
4. R3: see above; the amount's floor is 0.8 in code.
5. R4/R5: list 240 at the minimum and default (the card is about 560 / 675 pt), 340 wide; text within 680.
6. R6: code and `WindowLayoutTests.scratchpadTextColumnIsCentredAndCappedAt720`.
7. R8/R13: in CI pictures.
9. Parity: the numbers are in one place on macOS (`WindowLayout`); Part W implements the same numbers in C#.

## Deviations and why

- **Report path**: `WO-11M-report.md`, as the orchestrator asked, not a "Part M section" of `WO-11-report.md`.
- **New files outside the owned list**: `TypelessCore/WindowLayout.swift` and its test, for acceptance 6's "unit-sized
  test" (the app target has no test target). Pure functions, no UI.
- **Windows width rules** differ from WO-11's "minimum × scale ± 2": Part W measured that the Windows PNG is the area
  inside the window frame (≈ 844 for an 860 window), so the orchestrator asked for 836-862 × scale and wide ≥ 1000 ×
  scale. macOS keeps the strict rule.
- **R8 mechanism**: `containerRelativeFrame`, keyed to the page's width, rather than a min/max frame. In an off-screen
  probe of a grouped `Form` (not the app), a `minWidth: 180, maxWidth: 270` field stayed at 270 at a 639 pt page and
  the title wrapped instead (HStack's split), while the container was the form, 739 → 639. If the container were ever
  the window instead, the field just stays 270 (today's behaviour), never narrower than 180.
- **`FieldRow` label** moved from a raw 12 pt medium to the `caption` token (the style guide's mapping for 12 pt
  secondary): 1 pt smaller and regular weight. The note under the API key (`padding(.leading, 100)`, outside my lines)
  still lines up while the column is 92.
- **History's 680 includes the 16 pt padding.** Part W was described as "the History detail, header included, at 680":
  if Windows caps the content inside its padding, Windows text ends 16 px further right; worth a side-by-side look.
- The test checking the apps' snapshot code (`test_inventory_matches_both_apps`) checks the macOS sizes and names only;
  add `UISnapshots.cs` once Part W is merged.

## What only CI can verify

All pictures: R1 (last heatmap column within 16 px of the card's edge at all three sizes), R3 stacking in de/fr/zh at
`narrow-*-home`, R4 list 240/340, R5 line ends in `wide-*-history`, R8/R13 nothing clipped in `narrow-{en,zh,de,fr}-*`,
R12 `onboarding-fr-*`. Also that `cacheDisplay` off screen picks up the resized layout of the Form-based pages (the
Home grid already did after `306b88c`), and the snapshot step's time with 8 scenarios × 32 pictures (estimated
+10-20 s per macOS scenario, well under the 120 s per-scenario and 15 min step limits).

## Risks

- `ViewThatFits` in `SpendLine` builds the label and amount twice; harmless, but VoiceOver reads only the chosen one.
- `containerRelativeFrame` inside a grouped `Form`: the probe matched the app's structure (`Form` capped at 760), but
  the real page may differ; the failure mode is "270 always", today's behaviour.
- The macOS live run never sees the narrow/wide sizes (by design: it keeps its set).
- On a developer's Mac, two `SnapshotProcessChecks` tests fail when `TMPDIR` is a `/var` symlink (pre-existing on
  `da9adb2`, unrelated); they pass with a realpath `TMPDIR` and on CI.
