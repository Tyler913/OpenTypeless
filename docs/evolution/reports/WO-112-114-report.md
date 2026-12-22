# WO-112 – WO-114 report: batch B of round 19 (3.16.1)

*Worker, 2026-12-22. Worktree `/home/user/wt-r19-b`, branch `claude/r19-b`, from `45e358fd` (judge 16b).
Commits: `71d9b8d4` (WO-112), `d1c5170b` + `5796f9d0` + `61a2a3eb` (WO-113), `746850ef` (WO-114), then this report.
No version bump, no PR. Swift can't be built here; the Swift was read line by line, not compiled.*

## WO-112 — Onboarding's last line wraps, centred; its link is an accent link

| File | Change |
|---|---|
| `macos/…/Onboarding.swift` | `moreModes` is a private `CenteredFlow: Layout` (rows centred, `Space.s` across, `Space.xs` between rows) of four pieces: "More: Ask", "· Translate", "· Edit selection —", and the link. Each piece is `fixedSize` and one accessibility element, so a line breaks between pieces, never inside "Edit selection". The link is `.buttonStyle(.link)` (the accent, underline on hover), its " ›" joined with a no-break space, and it wraps centred if it alone is wider than the window. The done step pads `Space.l` (was 44) and its gesture cards sit `Space.s` apart (was `Space.m`) so their texts keep ≥ 160 pt (the new squeezed check). |
| `windows/…/UI/OnboardingWindow.cs` | The same, with a new `CenteredFlow : Panel` (Measure/Arrange by rows, centred). The link is a `HyperlinkButton` with the default accent text ramp (the `Brand.InkBrush` overrides are gone), underline on `PointerEntered`, off on `PointerExited` / `PointerCaptureLost`; its label a wrapping centred `TextBlock` with the no-break space before ›. `Onboarding.LargeKey` also splits side-after-key names ("Alt rechts" → "Alt" over "rechts"), and an overload with a width function splits at the first space when the text is wider than the large keycap less `2 × Space.S`; `HeldKey` uses it with `TextFit.Width` in `Title3`. Done step padding and gesture spacing as on macOS. |

## WO-113 — Cuts the probes missed, and a CI check for them

| File | Change |
|---|---|
| `macos/…/SettingsWindow.swift` | `SidebarMetrics.width` is measured: the widest page name in every supported UI language (system font) plus the row's chrome, clamped to 232…280; the detail's minimum is `860 − width`. `SettingsPage.title(in:)` reads a name in a given language. Sidebar rows are probed (`fitProbe`). |
| `macos/…/TypelessCore/Localization.swift`, `windows/…/TypelessCore/Localization.cs` | French joins a number to a following `% ‰ € $ £ ¥` with a no-break space when a translation is filled (the capsule's "soit 80 / % de votre plafond"). macOS also gets `inLanguage(_:_:)` (a `@TaskLocal` language that plain `L(…)` calls honour), so the sidebar can be measured in every language while `i18n/check.py` still sees two-literal `L()` calls. Tests: `FrenchJoinsANumberToItsPercentSign` (C#, passes) / `frenchJoinsANumberToItsPercentSign` (Swift). |
| both `HomePage`s | The stat figures (`StatFigure`: a SwiftUI `ViewThatFits`; a WinUI panel) show "1,234 words" on one line, or the number over its unit when the column is too narrow, instead of cutting the unit. Only for a number followed by a single unit word. |
| `macos/…/FitProbe.swift` | A fourth hidden copy measures the text on one line; each probed text's global frame is recorded (`onGeometryChange`, reset with the probe's state). `audit(picture:width:)` writes `squeezed.txt` (wrapped to ≥ 3 lines in a frame under 160 pt) and `clipped.txt` (a one-line, un-ellipsised text narrower than its one-line width + 1, or a frame out past 0…width), skipping `expected` texts. |
| `macos/…/UISnapshots.swift` | The snapshot sidebar uses `SidebarMetrics.width` (was 220, three places); each picture calls `FitProbe.audit`. |
| `windows/…/UI/UISnapshots.cs` | The trimmed-text walk also writes `squeezed.txt` (≥ 3 lines in a block under 160 px; lines from the block's height and line height) and `clipped.txt` (a `TextBlock` with no trimming whose ideal one-line width — run by run for inline blocks — exceeds its width + 1, or whose bounds leave the window horizontally; text boxes skipped, sideways-scrolling `ScrollViewer`s respected). `TrimAudit.cs` was not needed. |
| `scripts/ci/check_snapshots.py` | The cut gate also compares `squeezed.txt` and `clipped.txt`; a baseline without them counts as empty (so every squeezed or clipped text is new on the first run with this check). |
| `scripts/ci/run_snapshots.py` | "Squeezed text" and "Clipped text" sections in the summary; an off-screen scenario that drew its pictures without the files fails. |
| `scripts/ci/trim_baseline.py` | Keeps the two new files in the trimmed baseline. |
| `scripts/ci/test_checks.py` | New tests: a new squeezed line fails (and a baseline without the file is empty), a new clipped line fails, the baseline keeps the files, the summary lists them and requires them. The scenario fixture writes empty files. |
| `scripts/ci/trim-allow.txt` | The Keys & modes pictures (`default-*-keys`, `narrow-*-keys`, `wide-*-keys`, `settings-*-keys`, `bottom-*-keys`, `shortcut-ask-set-*`), any text, reason naming WO-110 — remove these six lines when WO-110 merges. |
| `docs/DESIGN.md`, `docs/evolution/LOOP-LOG.md` | A DESIGN bullet on lines beside controls and the squeezed/clipped checks; the WO-106 log line says six across was withdrawn. |

## WO-114 — History reads at the minimum size

| File | Change |
|---|---|
| `HistoryKinds.swift` / `HistoryKinds.cs` | `HistoryPaneLayout.panes(width:wide:)`: the usual list (320, 36 % down to 240; 340 wide). Where the detail would be under 360, the list is 220 (`compact`); still under 360, one at a time. Shared cases in `testdata/history-kind-cases.json` (`panes`), tested on both (C# passes). |
| `macos/…/HistoryPage.swift` | `HistoryPanes` takes the list width from the rule, from the panes' measured width (it starts at 10 000, so the page opens two-pane until it's measured). One at a time: the list, or the selected dictation alone with "‹ History" at its top-left; a row click or Return shows the detail, the button, Esc or ⌘[ the list. Snapshots open with the detail shown. In compact panes the action bar is docked under the text, not floating over it (`HistoryDetail(docked:)`). |
| `windows/…/UI/Pages/HistoryPage.cs` | The same: `ApplyPanes` on `SizeChanged`, `_back` "‹ History" button, tap or Enter → detail, Esc / GoBack / Alt+Left → list, the bar in row 3 when compact. Builds. |

## Checks

- `python3 i18n/check.py` (twice): 1057 strings, 7 languages, 0 problems. No strings added.
- `python3 scripts/ci/test_design_tokens.py`: OK (32 tests).
- `scripts/ci` unittest discover: 135 tests, OK.
- `dotnet test windows/tests/TypelessCore.Tests`: 746 passed, 9 skipped, 0 failed.
- `dotnet build … -t:Compile`: succeeded, 0 errors.

## Deviations and things to know

- Files outside the order's list: `run_snapshots.py` and `trim_baseline.py` (the summary and the baseline need the new files), both `Localization` files and their tests (the French figure joining, and `inLanguage` for the sidebar), `HistoryKinds` and its cases (named in WO-114 itself).
- `trim-allow.txt` allows more than the order's `default-{de,fr}-keys` / `narrow-*-keys`: the judge's evidence shows English default and wide Keys squeezed too. All six lines name WO-110.
- Home's Recent has no landing on a History record in either app (a click copies; "History ›" opens the page), so WO-114's third acceptance line has nothing to keep; nothing changed there.
- Risks: the squeezed/clipped gate treats a baseline without the files as empty, so the first CI run may flag pictures nobody foresaw (Windows' bounds test is the likeliest to be noisy); macOS pictures shift because the sidebar width is now measured (≥ 232, was 220 in snapshots); the macOS History one-at-a-time mode relies on `onGeometryChange` settling before the capture; the Swift (`CenteredFlow`, `StatFigure`, `@TaskLocal`, History panes) is uncompiled here.
