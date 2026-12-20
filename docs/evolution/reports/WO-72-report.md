# WO-72 report: live wide windows sized to the screen, wider fit probes, expected trims listed apart

Branch `claude/wo-72`, based on `8626bf74` (3.5.0). Version impact: **patch** (CI and snapshot tooling only; no
user-facing behaviour or string changes).

## What changed

| Item | Change | Files |
|---|---|---|
| Live wide size | A `--live` run fits the real Settings window's `wide-*` / `narrow-*` sizes to the visible frame of its screen (`UISnapshots.fittedToScreen`): `min(1600, visible width)` × `min(1000, visible height)`, minus the window's chrome, in whole points. Before, AppKit clamped a 1000 pt window to the CI screen's 677 pt anyway. | `macos/…/UISnapshots.swift` |
| `window-sizes.txt` (macOS live) | Each resized live picture logs one line, as the Windows run does: `wide-zh-home.png: asked 1600 × 677 pt (1600 × 1000 fitted to the screen's visible frame W × H pt); content W × H pt`. It's rewritten after each line, so a run that stops halfway still leaves it. | `macos/…/UISnapshots.swift` |
| Checker | `check_snapshots.asked_sizes` reads the macOS lines (`… .png: asked W × H pt`; Windows' `DIP` lines don't match). `height_errors` checks a logged picture against the size asked, not `MAC_HEIGHTS`. `size_errors` lowers the `wide-*` width minimum to the width asked. The message now says which way it's wrong (`height_message`): shorter → "the window is shorter than it was sized (a live window is held to the screen's visible frame; see window-sizes.txt)", taller → "a view's minimum height pushed the window taller than it was sized". | `scripts/ci/check_snapshots.py` |
| macOS probes | `.fitProbe(text, style, expected:)`: `style` may be `nil` (the text's inherited font, for the HUD), and `expected: true` writes the `trimmed.txt` line with a third column `expected` and skips the word-break report for it. New probes: Home's Recent rows (expected), the panel's Recent rows (expected), History's list rows (expected when the record has text; an error or "(no text)" is a real trim), Scratchpad note titles (real) and their preview line (expected), the HUD's notice rows and the "No sound from …" line (real), and the HUD's live preview (expected). The Scratchpad picture is taken with the window server (`captureScratchpadWindow`), so it now resets the probe before the window is made and audits after the capture. | `macos/…/FitProbe.swift`, `HomePage.swift`, `MenuPopover.swift`, `HistoryPage.swift`, `ScratchpadWindow.swift`, `HUD.swift`, `UISnapshots.swift` |
| Windows expected trims | New `TrimAudit`: an attached `bool` property (`TrimAudit.Expected(block)` / `IsExpected`). Marked: Home's and the panel's Recent row text, History's row preview (when the record has text), the Scratchpad note's preview line, the HUD's live preview. `AuditTrimmed` writes those lines with `\texpected`. | new `windows/…/UI/TrimAudit.cs`, `UISnapshots.cs`, `Pages/HomePage.cs`, `PopoverWindow.cs`, `Pages/HistoryPage.cs`, `ScratchpadWindow.cs`, `HudWindow.cs` |
| Summary | `read_trimmed` returns `(picture, text, expected)`. `trimmed_report` (both apps) shows per scenario "**s**: N trimmed, M expected", then "Trimmed (unexpected): N" with up to 40 lines, then "Trimmed (expected: dictation previews): M" with 3 examples and "… and K more in `s/trimmed.txt`". | `scripts/ci/run_snapshots.py` |

WO-69/70/78's code in HistoryPage, Scratchpad and UndoFoot is unchanged apart from the one modifier / mark per row.
WO-76's files (Settings, GeneralPage, SettingsTransfer) and `scripts/readme_images.py` aren't touched.

## Tests

- `test_a_live_wide_window_is_held_to_the_size_it_was_asked_for`: a 677 px `wide-en-home` without the log fails as
  "677 px tall, not 1000 … shorter than it was sized" (no "taller"); with the log asking 1600 × 677 it passes; 700 px
  against 677 says "pushed the window taller"; a 1440 pt asked width is the minimum then; Windows' DIP lines are
  ignored on macOS and the file is ignored on Windows.
- `test_expected_trims_are_listed_apart` (both apps): one real trim and 30 tagged previews give "1 trimmed, 30
  expected", the real one under "Trimmed (unexpected)", 3 previews shown and "… and 27 more".
- The existing Windows/macOS trimmed tests are updated to the new count line.
- `python3 i18n/check.py` (0 problems), `python3 scripts/ci/test_design_tokens.py` (OK), `scripts/ci` unittest
  discover, `dotnet test windows/tests/TypelessCore.Tests` (674 passed, 9 skipped).

## Build risks (Swift and WinUI are built by CI only)

- Swift: existing `.fitProbe(x, .body)` calls now pass to a `TextStyle?` parameter (implicit member through
  Optional). `FitProbeModifier.styled` is a `@ViewBuilder` if/else.
- WinUI: `DependencyProperty.RegisterAttached` with a static C# owner type (the CommunityToolkit pattern).
- The live wide pictures now depend on the runner's visible frame: if AppKit still clamps differently (for example
  by the title bar), the check reports "shorter than it was sized" against the logged size, which is the honest
  message.

## Expected effect

No "pushed the window taller" for the live wide pictures; `summary.md` separates real trims from dictation previews
on both apps, and the macOS report now covers the Recent rows, History, the Scratchpad and the HUD.
