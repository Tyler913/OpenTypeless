# Round 25, batch C report: WO-173 to WO-176 (branch `claude/round-25c`)

*Worker, 2026-12-23. From `../work-orders/round-25.md`. The C# Core and the CI scripts are tested on Linux, and the
Windows app is type-checked there. Swift and WinUI don't build or run here, so CI is the first compile of the Swift and
the first run of the pictures. Nothing below marked "estimated" has been seen in a picture.*

## WO-173: an app's settings fit in one look

- An open app shows Mode, Spoken language, Press Return (Enter) and Clean-up preferences, then one closed line,
  "Clean-up and layout ›", with its values in words. A click anywhere on the line opens the same rows as before.
- The line starts open when one of its rows has its own value and no mode is set. The rule and the words are in both
  cores (`cleanUpLine`, `CleanUpLineOf`), with cases in `testdata/app-profile-cases.json`.
- The preferences field is one line and grows to four.
- Search: "layout" and "strength" land on Apps, open the app and its line. `settings-search-cases.json` has both.
- New picture `apps-closed-en.png` on both apps, in en-light-used.

| Height of an open app, default size | Before (from pr-123) | After |
|---|--:|--:|
| macOS | 443 | about 336 (estimated from the row heights) |
| Windows | about 454 | about 343 (estimated, with the app's own row) |

The limit is "about 330", so please check it on `apps-mode-en.png`. The other languages have no picture of an open app.

## WO-174: History shows what changed first

- The order is: the text, what clean-up changed (or the raw transcript), Before snippets, "Earlier versions · 2 · last
  10:52", the details.
- The comparison's open or closed state is remembered on this computer: `historyChangesOpen` in the user defaults on
  macOS, and `AppSettings.HistoryChangesOpen` on Windows. It isn't in the settings file and has no switch. It starts open.
- The versions start closed every time. Only the `history-redone` picture opens them.
- After "Use this version" the page is at its top, with the text in sight.
- The comparison is worked out only while it's open, off the main thread, after the selection has stayed 120 ms. On
  Windows its blocks were still built on the UI thread; they aren't any more.
- **Times.** The text's time on the page couldn't be measured here. The comparison itself was: ten made-up dictations of
  4,400 to 6,200 characters took 15 to 29 ms each in C# Release on this machine, none of it on the UI thread.

## WO-175: Windows' panel is as tall as its content

- **The finding.** The short panel was 637 tall and the others 724. The difference, 87, is three rows of 29: exactly
  Recent's three rows measured at 0, with the gaps between them still there. The log has one render for that opening. That
  fits the order's inference (the rows had no templates yet at the second measure) and nothing else I found, but it isn't
  proven: no Windows here.
- The panel listens to its body's and its footer's `SizeChanged` while it's open and places itself again, until the same
  height comes twice. The rule is `PanelFit` in the Windows core, with 7 tests: it settles, it can't loop, and it's
  never taller than the work area.
- The edge at the tray stays still when it grows.
- `window-sizes.txt` in the snapshots gets a line for each opening: `popover-<lang>[-name]: content X DIP, placed Y DIP`.
  Check there that the two are equal.

## WO-176: the gate, and Intel

**The panel's sides.** As ordered: 8 columns inside each side, max − min grey ≤ 10 in every row of pixels, in every
`popover-*.png` that isn't live. On pr-123 it flags **21 of 72**: the 20 shifted macOS panels (left side, from row 26) and
Windows' `en-light-used/popover-en.png` (right side, from row 1). This round's pictures don't exist yet; CI makes them,
and the expected count is 0.
*Its limit:* a solid block that covers all 8 columns is one colour and passes. Text, icons and rounded corners don't.

**Rows by their text.** The apps write `textrects.txt`: each text of the `keys-custom-mode-edit-`,
`keys-custom-mode-context-` and `history-redone-` pictures with its rectangle (`FitProbe.rectPictures`,
`TrimAudit.RectPictures`; a test keeps the two lists equal). The check looks in it for the mode's instruction, "Selected
text", "Same as clean-up" and the first earlier version. Blank or not found fails with `--ink-gate`, which both workflows
use. The HUD's bands are unchanged.

*Proof*, on pr-123's `keys-custom-mode-context-en.png`. Its app wrote no rectangles, so I measured them by hand:

| Ink in the rectangle | macOS | Windows |
|---|--:|--:|
| Instruction, as drawn | 16.5 % | 12.9 % |
| "Selected text", as drawn | 13.9 % | 9.7 % |
| "Same as clean-up", as drawn | 11.9 % | 15.7 % |
| "Selected text", painted over | 0.00 %: fails | 0.00 %: fails |
| "Selected text", not in the file | fails | fails |

That the apps write the right rectangles is unproven until CI runs.

**Intel measures.** The x64 job now runs `perf.sh` with `OPENTYPELESS_PERF_SCALE=2.5`. The table's heading says "limits x
2.5", and a note says that only the Apple silicon run checks the real budgets. arm64 is unchanged, and so are release
tags, which skip it. When only Intel ran, `check_gate.py` says so in its warning and on the summary page. Its rule for a
missing runner is untouched.

*Added time: estimated at 3 to 4 minutes*, about 2 to 3 for the release build and 1 for the measuring. No Intel
timing exists, so read it from the first run ("release build: … s" and the step's time). It may be slightly over the "about 3
minutes" asked for. The step stops at 10 minutes, and the job's 35 didn't change.

**Live pictures stay on arm64.** The history gives no technical reason (`--live` came with WO-01), but there is a real one:
time. In run 51197357557, the Intel run pr-123's pictures come from, the nine off-screen scenarios took from 23:42:27 to
23:51:43, so nearly 10 of the step's 15 minutes. Three live scenarios would add about 4 (estimated), or 3 for one that hangs.
A slow runner would then lose the required step, or the job at its 35 minutes, over pictures that are only best effort. The
reason is written in `macos.yml`.

**`RedoVersions.display`: 16 ms** on Windows (was 5), and the same case is now in macOS' suite. In C# Release it took 1.2 ms
here.

## Checks

| Check | Result |
|---|---|
| `i18n/check.py`, twice | 1,144 strings, 7 languages, 0 problems |
| `test_design_tokens.py` | 32 tests, OK |
| `dotnet test`, all | 828 passed, 0 failed, 10 skipped (the timing tests, which are off by default) |
| `DrawingThreeLongVersions` in Release, timing on | passed |
| Windows app type-check | 0 errors, the 4 warnings from before |
| `scripts/ci` unit tests, all | 171 tests, OK (284 s) |
| `zsh -n perf.sh`; a dry run with a stand-in `swift` | OK; the table, the note, the flags and the exit code are right |
| `git diff --stat bdcef674` on both `Prompts` and both `AudioRecorder` files | empty |

## Not done

- No live pictures on Intel (above).
- No Swift compile, no new pictures, no measured Intel time, and no selection times in the running apps.

## For the merge with A and B

- **Files outside C's list:** `Services/AppSettings.cs` (A's; one new property before `PressEnterAfterInsert`),
  `SettingsIndex.*` and `settings-search-cases.json` (B's; Apps' two rows), `DesignSystem.swift` (one line on
  `SheetPopUp`), `StylePage.swift` (one line on `NoteEditor`), and one sentence in `docs/DEVELOPMENT.md`.
- **B's mode editor must keep three texts readable by the gate** in `keys-custom-mode-context-en.png`: the sample
  instruction ("Turn what I said into a reply email…"), "Selected text" and "Same as clean-up". On macOS a value is found
  when it has `.fitProbe` or `.textRect`, or is drawn by `SheetPopUp` or `NoteEditor`; on Windows, any `TextBlock` or
  `TextBox`. If B changes the words, change `INK_TEXTS` in `check_snapshots.py`. A row scrolled out of the picture fails.
- Regenerate `TranslationsJSON.swift` with `python3 i18n/check.py`.
