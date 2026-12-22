# Round 22, batch A report: WO-137, WO-138, WO-139

Branch `claude/round-22a`, based on `f307cf90` (judge 18a, round-22 orders). Batch A of `../work-orders/round-22.md`:
Keys & modes' instruction box, onboarding's last step, Home's Activity card. Nothing is pushed, and the version isn't bumped
(the merge makes it 3.20.0).

Swift can't be built here, so **CI is the first compile of every Swift change**. The Windows app was type-checked on Linux
with the stub targets (`-t:Compile`, 0 errors). `git diff --stat origin/main -- macos/Sources/TypelessCore/Prompts.swift
windows/src/TypelessCore/Prompts.cs macos/Sources/OpenTypeless/AudioRecorder.swift
windows/src/OpenTypeless/Audio/AudioRecorder.cs` prints nothing. No new string: "Your modes" was already in
`i18n/strings.json`, in every language.

## WO-137: the instruction box fits its instruction (`5ad8f822`, `dd5a0ef0`)

- **macOS:** `NoteEditor` takes `fitLines: ClosedRange<Int>?`. When it's set, `EditorHeight` (`DesignSystem.swift`) sizes
  the editor from a hidden `Text` of the same text and style. That text sits at the field's width, inset by the field's
  padding plus the text view's 5-pt line fragment padding, with `Space.xs` to spare under the last line. It's at least 4
  lines (an empty text with `lineLimit(4, reservesSpace: true)`) and at most 12 (`lineLimit(12)`). The editor is laid
  over that text, so the height comes from the same layout pass as the text: no state, and no wait in a snapshot. A
  text ending in a return counts its empty last line. Past 12 lines the editor scrolls, and WO-133's fade still shows.
  `CustomModeText.editorLines` is now the range `4...12`, and the old count of returns is gone.
- **Windows:** the box has no fixed `Height` any more. It has `MinHeight` / `MaxHeight` for 4 / 12 lines of 20 px, plus
  `Padding = Space.S` on all sides (so `Space.S` under the last line) and its 1-px edge. With `TextWrapping.Wrap` it grows
  with its text, and its own `ScrollViewer` takes over past 12 lines. The fade is the new `EditorFade.Around(box)`
  (`DesignSystem.cs`): two 12-px rectangles inside the box's edge, with its corners, running from the box's fill to clear.
  The fill is `Sheet.ControlFill`, or `ControlFillHover` under the pointer while the box isn't focused. Each rectangle
  shows only while the text runs past that edge. The fades read the box's own `ScrollViewer` (found once it's loaded) on
  every scroll, resize, text change, focus change and theme change, and never take a hit. There are none in high
  contrast. The order is still `AcceptsReturn` → `TextWrapping` → `Text` (the guard test passes).
- **The Style editors** are unchanged. Their `NoteEditor` calls don't pass `fitLines`.
- **Expected in `keys-custom-mode-edit-en.png`:** the sample is 4 paragraphs, about 7–8 lines at the box's width, so the
  box should be about 7–8 lines tall with all of it in view and no fade. **The y values of the box and of its last line
  have to be read from this batch's CI pictures.** Nothing here can render them.
- **Ink band:** the box only grows downward from where it started, and the band `(0.28, 0.66, 0.57, 0.79)` covers its
  first lines, so it should still have ink. If the landed scroll puts the box elsewhere, the merge moves the band in
  `check_snapshots.py`, which is C's file. A doesn't touch it.
- **layout.txt:** `default-en-keys.png` is taken with every fold closed, so its columns don't change.

## WO-138: onboarding's last step names your modes and closes its gap (`ad4ed954`, `c894b356`)

- **The More line** gets a fourth piece, "· ✦ Your modes —". The sparkles are in the Keys hue, and the name is a link
  (macOS `.link`; on Windows a `HyperlinkButton` in the system link colour, as WO-119 set up for the line's last link).
  The link closes the guide and lands on Keys & modes › Your modes with the panel tile's anchor: `SettingsAnchor(page:
  .keys, section: HomeMode.sectionTitle, row: "Your modes")` through `.openSettings` with `row` on macOS, and
  `RequestSettingsLanding("keys", HomeModes.SectionTitle, "Your modes")` on Windows. "Set them up in Keys & modes ›"
  stays. The "—" moved from Edit selection to Your modes.
- The piece is one `CenteredFlow` item on both apps, so a long language wraps between whole items, never inside one.
- **Centred:** macOS sets `.defaultScrollAnchor(.center, for: .alignment)` on the step's scroll view for the done step
  only (`nil`, the default, for the others). Windows sets the done step's panel to `VerticalAlignment.Center` inside its
  `ScrollViewer`. A step taller than the room still starts at its top and scrolls. The other steps don't change.
- **Expected:** the room left over (about 120 px, from the judge's ~140-px hole less the footer's own gap) splits evenly
  above and below, so both gaps end up near 80–90 px, well within 40 px of each other. **The measured gaps (dots → title,
  More line → button) have to be read from `onboarding-{en,de,fr,zh}-4.png` on CI.**

## WO-139: Home's Activity card fills its height (`256e8f39`)

- **Shared:** `RowFit.activityGrid(width:height:monthRow:)` / `RowFit.ActivityGrid` take the grid's width (weekday labels
  included) and height (month row included; 0 means "no height to go by").
  - The weeks come from the width as before: `clamp(⌊(W + 3) / 14⌋, 4, 53)`.
  - The square is `min(fitWidth, fitHeight)`, clamped to 11…16. It used to be capped at 14 and set from the width only.
  - `activityIdealHeight` is the height the grid asks for on its own: the width's square, at most 14. Stacked under the
    figures (no height to go by), the grid is exactly as in 3.19.0, and a grid drawn small once can't stay small. Beside
    the figures it never makes the row taller than before. The figures' height can still give it up to 16.
- **macOS:** `ActivityHeatmap` measures the height it's given:
  `.frame(minHeight: ideal, idealHeight: ideal, maxHeight: .infinity, alignment: .top)` with `onGeometryChange`. The grid
  is at the top of that frame. `HomePage` drops the centring `frame(maxHeight: .infinity)` and adds `Space.xs` on top, so
  the month row is `Space.s + Space.xs = Space.m` under the header row.
- **Windows:** `ActivityHeatmap` stretches in the card's row, with a top margin of `Space.XS` (under the header's
  `Space.S`). Its content is top-aligned. `MeasureOverride` reports the ideal height. `MetricsFor(width, height)` redraws
  when either changes. The month row counts as 20 px (a 16-px Caption line, the 3-px gap and 1 px to spare).
- **Cases:** `testdata/row-fit-cases.json` › `activityGrid`, 12 cases. They cover the width deciding, the height
  deciding, the 16 cap, the 11 floor, stacked (the ideal height gives back the width's square), narrow and too narrow,
  and Windows' month row. Both `RowFitTests` read them.
- **Expected:** at the default size the width decides (about 37 weeks of about 11.4 pt), so the squares stay the same size
  and the ~50-px band moves under the grid. The month row's top is about 12 px under the title row's bottom, inside the
  allowed `Space.M + 4`. At wide (53 weeks) the squares may grow past 14 where the card's height allows it. The weeks
  never change, so `wide-en-home` and `narrow-en-home` show as many weeks as in 3.19.0. **The y values have to be read
  from `default-{de,en}-home.png` on CI.**
- `docs/DESIGN.md`'s heatmap sentence now gives the new rule.

## What was run (Linux)

| Check | Result |
|---|---|
| `python3 i18n/check.py` (twice) | 1111 strings, 7 languages, 0 problems (both runs; TranslationsJSON unchanged) |
| `python3 scripts/ci/test_design_tokens.py` | 32 tests OK |
| `(cd scripts/ci && python3 -m unittest discover -p 'test_*.py')` | 144 tests OK (256 s) |
| `dotnet test windows/tests/TypelessCore.Tests --nologo` | 772 passed, 9 skipped, 0 failed (`RowFitTests`: 4 passed, `ActivityGrid` among them) |
| Windows type-check (`-t:Compile`, stub targets) | 0 errors |

## Not done, and risks for CI

- No picture was rendered. Every pixel value the orders ask for has to come from this batch's CI run.
- **Swift compiles first on CI.** These are the APIs used for the first time here:
  - `defaultScrollAnchor(_:for: .alignment)` (macOS 15);
  - `lineLimit(_:reservesSpace:)` in `EditorHeight`;
  - `NoteEditor`'s new memberwise parameter `fitLines` (after `fadesEdges`).
- The macOS instruction box assumes `Text` and the `TextEditor` wrap the same at the same width. If the text view wraps a
  line later than `Text`, the box is a line short and the last line fades. The `Space.xs` slack covers part of a line,
  not a whole one.
- Windows' box assumes a 20-px line for 14-px text. The box grows with its content either way. Only the 4- and 12-line
  bounds depend on that number.
- If `keys-custom-mode-edit-en.png`'s box moved out of the ink band, the merge moves the band (C owns
  `check_snapshots.py` this round).
