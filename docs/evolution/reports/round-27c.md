# Round 27, batch C: WO-191, WO-192, WO-193

*2026-12-23, on `claude/round-27c`. Nothing here was seen running: the Swift compiles on CI only, Windows was type-checked
on Linux, and every picture named is 3.22.0's.*

## WO-191: Windows draws four things wrong

- **The ring.** In the pictures `hud-finishing` at 0.6 runs from 9 o'clock on Windows and from 12 on macOS, so the ellipse
  already starts at the top: the quarter turn is gone (`ProgressArc`). `hud-working` and `hud-finishing` change on Windows.
- **A long History text** keeps a 24 px fade above the docked bar, and its last line clears it at the end. macOS' clearance
  in the docked pane is the same.
- **Trimmed texts** beside an icon, a dot or a "?" sit in `TextRow` (an Auto and a star column): History's file name, the
  sidebar's status, the page titles, the stat captions. `test_trimmed_text_is_not_in_a_horizontal_stack` finds a new one.
- **One warning notice** (`WarningNotice`): the panel's, now also Home's and the onboarding's missing key.
- **History's Changes / Raw transcript** is the settings pages' `SegmentedChoice`.

## WO-192: quiet text you can read

The secondary colour itself was too light in places, so moving texts from tertiary to it wasn't enough: macOS' own
`.secondary` measures 3.95:1 on white in the pictures, and `sheet.secondary` was 4.05:1 on the sidebar's chip.

- `sheet.secondary` is `#626262` / dark `#A9A9A9` (was `#6B6B6B` / `#9A9A9A`) on both apps. Every sheet page's quiet text
  gets a shade stronger.
- macOS' Home, sidebar, panel, Scratchpad, onboarding, kept versions and shared blocks name that colour.
- Off tertiary: Recent's time and length, "Click to copy", the panel's figures while a dictation is under way, an app's ID,
  the file sheet's line, the Fn hint, the sidebar's "Dictation", and the struck words of the Before samples. Two warnings
  in the file sheet were system orange and are the amber text colour now.
- Tests: `test_quiet_text_reads_on_every_ground` (12 grounds, both modes, WinUI's own colour, the capsule's),
  `test_tertiary_is_for_decoration_and_placeholders`, `test_macos_quiet_text_is_the_tokens`.

| Text | Before | Now, computed |
|---|---|---|
| Home Recent's time (macOS, light) | 1.88:1 | 6.1:1 |
| "Click to copy" (macOS, light / dark) | 1.88 / 2.27:1 | 6.1 / over 6:1 |
| "Click to copy" (Windows, light) | 3.28:1 | about 6:1 |
| "Dictation" in the sidebar (macOS) | 1.87:1 | 5.3:1 |
| The sidebar's selection, the lowest ground in light | 3.97:1 | 4.55:1 |

Not covered: words in the system's green or red ("Copied", "It works!", "Remove", an error).

## WO-193: the small list

- **Chevrons.** Windows' fold rows stood a button's padding in; they end at the card's edge now, and the rows' chevrons in
  Apps and AI providers have the same size as the others. On macOS, Apps' chevron and "Speech to text ›" stand in the same
  16 pt box as the rest. "Remove" in Windows' app row ends at the edge too.
- **French.** 31 texts had a straight apostrophe; `i18n/check.py` reports one now. The settings search didn't find a ’ typed
  as ', so it folds the two (a shared case holds it).
- **Onboarding.** Skip and Continue are both 44 in, and the try step has one way on. "Skip" left `strings.json`.
- **Windows' Home.** "Open Scratchpad" lines up with the text beside it, narrow, and with the bars under it, wide.
- **macOS' sidebar at 540.** The last page ended about 28 under the chip's top in the live picture. When the sidebar has
  under 548 to itself, rows are 32 instead of 36 and the name's row 40 instead of 52: 48 less. The normal height is
  untouched. That it's enough is worked out from the pictures: check `narrow-en-home.png` in the live run.
- **The panel.** Header, status, what needs fixing, Recent, the four actions, your modes, Clean-up, spend, commands. I kept
  what needs fixing over Recent, because dictation doesn't work without it. At most three modes on every screen, then "All
  modes ›" (it went by the screen's height, "+ N more"). The panel's height still doesn't depend on the state.

### Windows' panel opens at its height (added by the coordinator)

`Open` shows the window cloaked (DWM), activates it, lays its content out at once, places it for that height and uncloaks it.
A panel that has been open before is laid out before it's shown. The layout is the one that ran a moment later anyway, and
neither the focus nor the tab order is touched.
**How sure:** fairly, not certain. That templates are applied by a layout in the live window follows from WO-175's finding,
and a refused cloak only means today's behaviour. I couldn't check on Windows that the first opening's content is live right
after `Activate`; if it isn't, the old second placing still runs. `app.log` tells: one "placed for" line per opening is right.

## Pictures

One new picture in both apps, English and off screen: `popover-en-modes.png`, the panel with six modes. The off-screen
English count goes from 88 to 89. All `popover-*`, `onboarding-*`, `narrow-*` (macOS' sidebar) and most sheet pages change a
little.

## Found in files of batches A and B, not touched

- `ShortcutPage.cs`, `ModelPicker.*`, `ModeEditor.*` and `TryIt.*` take the new secondary colour by themselves.
- `StylePage.swift` about 1110: a caption in system orange, about 2.2:1 on white. `Brand.voice` is the readable amber.
- `ShortcutPage.*` about Ask's "Not set": WO-188 has it.
- New tests that read all files may fail on A's or B's code once merged: a tertiary text, a trimmed text in a horizontal
  StackPanel, a straight apostrophe in a new French text.

## Checks

- `dotnet test` on `TypelessCore.Tests`: 872 passed, 0 failed, 10 skipped (the performance tests, which skip themselves).
- `scripts/ci` unittests: 184 passed. `test_design_tokens.py` ran again after its last change: 38 passed.
- `i18n/check.py`, twice: 1191 strings, 7 languages, 0 problems.
- Windows app type-check: 0 errors.
- `git diff --stat 37c3fe74` over `Prompts.*` and `AudioRecorder*`: empty.
- Swift: read through only.
