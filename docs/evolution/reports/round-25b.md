# Round 25 batch B report: Keys & modes, the mode editor, the model picker and Home (WO-169 to WO-172)

*Branch `claude/round-25b`. It isn't pushed, and the version isn't bumped. Swift wasn't compiled here, so CI is the first
compile of every Swift line below. The Windows app was type-checked on Linux with the stub targets. No picture was taken:
every position and height below is arithmetic from round 19b's pictures and the code's own sizes, marked "estimated". CI's
pictures decide.*

## Commits

| Commit | What |
|---|---|
| `9e420231` | WO-172: Home's Activity fills its card |
| `60c3bff2` | WO-171: one model picker for AI models and for a mode |
| `ed5d139b` | WO-170: a mode's editor takes the page's place; `ModeApps` in both cores |
| `051750d6` | WO-169: the page itself, and the files the three orders share (strings, `ShortcutPage`, `UISnapshots`, picture lists) |

The first two of the last three don't stand alone: their strings, and the page that opens the editor, are in the last one.

## WO-169: Keys & modes

- **Left:** Dictation shortcut, with How it works as its foot (it keeps its anchor); Finish and send; More shortcuts, always
  here (`staysInLeftColumn` / `StaysInLeftColumn`).
- **Right:** one Modes card. Ask, Edit selection, Translate; the heading "Your modes · 3 of 6"; a row for each own mode, with
  "In Mail, Outlook" under it only when an app runs it; then New mode and the examples.
- **The examples:** rows with no mode, small tiles in two columns with one to five, and none with six. New mode makes a blank
  one.
- **One column:** Dictation shortcut, Modes, Finish and send, More shortcuts.
- **Common keys** is there once. Ask's ready-made keys, Record and Clear are in the menu of its key.
- **Live preview** is in Recording & text › While recording. The Learn my style link is gone; the setting is on Style, as
  before. Home's tiles, the panel, old links and search land on both. Home's Live preview tile takes that page's hue.

| Acceptance | Value |
|---|---|
| y of New mode, three sample modes, macOS, English | about 411 (estimated; before: about 735) |
| Column heights, left | 548 in English, about 590 in French and German (estimated) |
| Column heights, right | 582 with no modes, 527 to 551 with three, 534 to 538 with six (estimated) |
| Taller over shorter column | at most about 1.12 (estimated; the limit is 1.3) |
| Old addresses and searches | in `settings-page-cases.json` and `settings-search-cases.json`; pass on Windows' core |
| `trimmed`, `squeezed`, `clipped`, `wordbreaks` | only CI can say |

There was no reordering of modes, so there's none now.

## WO-170: the mode editor

- It's shown in the page's place with "‹ Keys & modes" at the top. Left: Name and the instruction. Right: On, Key, Runs in,
  Context, Model, Delete. In a narrow window the sides stack, the instruction first. It's saved as it's typed.
- **Back:** Esc, the platform's Back keys (⌘[; Alt+Left and the Back key) and a mouse's back button. Esc still ends a shortcut
  that's being recorded first.
- **Runs in** follows `ModeApps` (both cores, 8 shared cases in `mode-apps-cases.json`: none, one, eight apps, an app that
  runs another mode, a deleted app, and more). The profiles' file format didn't change.

| Where the focus goes | macOS | Windows |
|---|---|---|
| Open an existing mode | "‹ Keys & modes" | the back button |
| New mode, or an example | the Name field | the Name box, its text selected |
| Back | the mode's row is landed on, its › focused | the same |
| After Delete | New mode's row; VoiceOver hears the removal | New mode's ›; Narrator hears it; Ctrl+Z restores it |

That's what the code asks for. It wasn't tried in a running app.

## WO-171: the model picker

- `ModelPicker` on both apps is AI providers' picker, moved. That page passes the same choices as before, so
  `default-<lang>-ai.png` should look the same.
- In the editor the first row is "Same as clean-up" with the clean-up's model under it. The row's value is short, with the
  whole ID on a second line, and is cut only at its end, where the gate sees it.
- The list is fetched when the picker opens and kept until Settings closes. No key is logged or shown.
- `keys-mode-model-picker-en.png` shows 60 made-up models. A popover isn't part of a page's picture, so the picker is drawn
  in the page, beside its row.
- When the model is another provider's, one sentence under the row says so. It can't show until batch A is merged (below).

## WO-172: Home's Activity

The height now chooses the square, from 11 to 18, then the weeks fit the width.

| Grid (`row-fit-cases.json`) | Before | Now |
|---|---|---|
| 560 × 170, months 16 | 37 weeks at 11.35 | 25 at 18.24 |
| 540 × 170, months 20 | 36 at 11.19 | 24 at 18.29 |
| 1000 × 300 | 53 at 15.32 | 46 at 18.11 |
| 1400 × 400 | 53 at 16 | 53 at 22.87 |

The space under the grid, worked out from the size of the grid's box in round 19b's pictures (the order asks for 24 at most):

| Picture | macOS | Windows |
|---|--:|--:|
| `default-en-home` | about 5 | about 1 |
| `default-de-home` | about 5, if its box is as tall as English's | about 1, on the same condition |
| `wide-en-home` | a few points | not worked out |

**This isn't the measurement the order asked for.** It needs new pictures, so it's to be read from CI's.

## Checks

| Check | Result |
|---|---|
| `i18n/check.py`, twice | 1,152 strings, 7 languages, 0 problems |
| `test_design_tokens.py` | 32 tests, OK |
| `test_settings_index.py` | 12 tests, OK |
| `dotnet test`, all | 821 passed, 0 failed, 10 skipped (the timing tests, off by default) |
| Windows app type-check | 0 errors, the 4 warnings from before |
| `scripts/ci` unit tests, all | 164 tests, OK (271 s) |
| `git diff --stat bdcef674` on both `Prompts` and both `AudioRecorder` files | empty |

## Not done

- No Swift compile, no new pictures, and neither app was run.
- `docs/DESIGN.md` still describes the old page: the column rule (Modes on the left with Live preview and Learn my style, How
  it works on the right), Home's "Live preview on its row in Keys & modes", and Home's link to How it works. The file is
  batch A's.

## For the merge

**With A.** The text merges without a conflict. Its tests pass on the merged tree (835 passed), and the Windows app
type-checks there with these two changes:
1. `ModeEditor.cs`: delete `ModeModels`, write `CustomModes.` for `ModeModels.`, and `mode.ModelProvider` for
   `ModeModels.ProviderOf(mode)`.
2. `ModeEditor.swift`: delete the two extensions under "The merge with round 25's batch A deletes this extension". **They must
   go, or the Mac app may not compile**, or may keep the old rule. Nothing else changes there.

If `ModeModels` stays, Windows compiles but ignores WO-166's rule in the editor.

**With C.**
- `scripts/ci/check_snapshots.py` conflicts in two places. In the list, keep both comments and `APPS_CLOSED_PICTURE`. In
  `INK_BANDS`, take C's side: its `INK_TEXTS` finds the same texts wherever they are, and replaces my bands.
- C's `INK_TEXTS` wants the sample instruction, "Selected text" and "Same as clean-up" in the editor's pictures. All three
  are there, drawn by `NoteEditor`, `SheetPopUp` and a `.fitProbe`.
- `test_checks.py` merges by itself. One change there is outside my block: the test of the landing in the middle of Recording
  now asks for at least six rows before Input device, because Live preview makes its 14 rows 15.

**Both.** Run `python3 i18n/check.py` twice after the merge, for `TranslationsJSON.swift`.
