# Round 26, batch C report: WO-182 to WO-185 (branch `claude/round-26c`)

*Worker, 2026-12-23. From `../work-orders/round-26.md`. The C# Core and the CI scripts are tested on Linux, and the
Windows app is type-checked there. Swift and WinUI don't build or run here, so CI is the first compile of the Swift and
the first run of the pictures. No new picture has been seen yet.*

## WO-182: the panel holds still

- The hold card lays out every line it can show, unseen, so its height is the same at rest, recording and processing.
  Today's figures stay, dimmed during a dictation. `check_snapshots.py` compares the three pictures (tolerance 1).
- The hint is never scaled. It takes a second line and breaks after "·" (`ListLine.onTwoLines`, cases in
  `list-line-cases.json`).
- Ask, Edit selection, Translate and Live preview stand two by two. Clean-up is a row with four segments, bound to the
  setting Style changes. The test of that reads the source of both apps, since neither app has a test target for its views.
- "New mode ›" stands in for "Your modes · 0". On macOS Translate has the outline bubble of Keys & modes everywhere.

## WO-183: the onboarding

- Step 1 shows the Standard sample: kept words in the primary colour, dropped ones tertiary and struck, on both apps.
- All four titles start at one height, with 44 at each side. `onboarding_title_errors` compares them (tolerance 2).
- Step 4 is one card with three rows.
- Step 3 without a key shows the same notice on both apps, with Add a key and, where the model is ready, Try on this
  Mac / PC. That dictates once on the device and changes no setting (`SpeechSetup.engine`, tested in both cores). A missing
  permission comes first. New picture `onboarding-en-3-permission`.

## WO-184: General and Recording & text

- Updates opens on the version, how it stands and one button. Check automatically is a row of its own. Diagnostics lost its
  Version row.
- Permissions is one closed row while both are allowed. A landing on either opens it.
- Other audio says only what the current choice does (`OtherAudio.line` in both cores).
- Windows: a row's height is measured with its text's real width, and a number stands on its unit's baseline. CI checks
  both: `rows.txt`, and the ink in the Maximum recording box.
- Different from the order:
  - The folded row reads "Microphone · Accessibility ✓ All allowed ›", as the section above it already says Permissions.
  - The version's status is the line under "OpenTypeless 3.22.0", not beside it.
  - The number and its unit share a baseline rather than a centre line.

## WO-185: the Scratchpad

- Day groups (`ScratchpadDay`) and the search (`ScratchpadSearch`) are in both cores, with 17 and 14 shared cases: midnight,
  a week, three other time zones, clock changes, accents, full width, Chinese, a third line.
- The search field shows from eight notes on, or with ⌘F / Ctrl+F. Esc clears it, then goes back to the note. ↓ and Return
  go into the list. A match far into its line is shown from just before it. When the title already shows the match, the
  row keeps the note's second line.
- "Edited 23:57 · 128 words". A note without words shows no length.
- Windows: New note is over the list with a pencil on a sheet. The glyph (`compose`) was added to the app's icon font with
  `make-icon-font.py`; without it, the script gives the previous font byte for byte.
- Windows: the editor is behind `NoteEditor.cs`, still a plain `TextBox`. A `RichEditBox` could set lines 24 apart as
  macOS does, but it was taken out at the merge: it changes typing, undo, paste and input methods in the one place people
  write by hand, and nobody could try it here. Windows' lines stay about 20 apart.
- Windows: the list keeps its rows and touches only those that change.
- New picture `scratchpad-search-en` on both apps, with twelve notes.

500 notes, slowest of four searches: 9.4 ms on this machine in a debug build of the C# core, and the limit is 16
(`FiveHundredNotesFilterWithinAFrame`, a Timing test). macOS has the same check among its performance budgets
(`searchingFiveHundredNotes`), which has not run yet.

## Checks run

| Check | Result |
|---|---|
| `python3 i18n/check.py`, second run | 1170 strings, 7 languages, 0 problems |
| `python3 scripts/ci/test_design_tokens.py` | 32 passed |
| `dotnet test windows/tests/TypelessCore.Tests` | 852 passed, 10 skipped (performance budgets), 0 failed |
| Windows app type-check | 0 errors, 4 warnings that were there before |
| `scripts/ci` unit tests | 176 passed (a first run found the two apps' lists of measured pictures apart; fixed in `FitProbe.swift`) |

`git diff --stat 37c3fe74 -- macos/Sources/TypelessCore/Prompts.swift windows/src/TypelessCore/Prompts.cs
macos/Sources/OpenTypeless/AudioRecorder.swift windows/src/OpenTypeless/Audio/AudioRecorder.cs`:

```
```

(empty)

## To check by hand, on Windows

In the Scratchpad's editor: dictating at the cursor and over a selection, one Ctrl+Z for a dictation, pasting from Word or a
browser, an input method (Chinese), emoji, dark mode. These can't be tested here, and the pictures don't show them.

## For the merge

Files touched outside this batch's list:

- Both `SessionController`s (the try on the device), `OnDeviceSpeech.swift`, `OnDevice.cs`.
- `HomePage.swift`, `HistoryPage.swift`, `Components.swift` (Translate's glyph).
- `FitProbe.swift`, `TrimAudit.cs` (both lists of measured pictures must stay the same).
- `ListLine` and `OtherAudio` in both cores, `PerformanceTests.swift`, `Glyphs.cs`, `FluentIcons.ttf`, `make-icon-font.py`.
  If another batch added an icon too, run the script again rather than merge the font.
- `test_checks.py`: this batch's two pictures are in `batch_c`, apart from the count of 85.
- `TranslationsJSON.swift` is generated: run `i18n/check.py` after merging `strings.json`.
