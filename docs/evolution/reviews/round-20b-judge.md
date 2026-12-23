# Round 20b judge: 3.22.0 (working notes, not final)

Notes so far, from the pictures:
- Windows, `narrow-de-history-long`: the last line over the action bar is cut in half, with no fade. The macOS picture stops on a line.
- Windows, `scratchpad-search-en`: "Would move the launch to" loses "spring." without an ellipsis (`ScratchpadWindow.cs:681`).
- Windows chevrons: a fold's row ("More options", "Clean-up and layout") has its chevron 9 px left of a provider's or an app's row.
- Keys & modes: the six example chips stay on show with modes of your own, "Email reply" included when it exists already.
- Panel: 744 tall on Windows and 693 on macOS with three modes. Recent is last. Tiles for a mode that's off don't say so.
- Onboarding: Skip ends 40 from the left edge, Continue 28 from the right, the content 44.
- macOS placeholders look dark only off screen. The live pictures have them grey, so it isn't a flaw.
