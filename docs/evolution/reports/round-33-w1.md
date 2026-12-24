# Round 33, batch W1: WO-216 on Windows (Modes as one view)

Branch `claude/v4-w1`. Nobody could run the app here: it compiles, the core is tested, and every height and width below is
worked out from the tokens, not seen. The first CI pictures are the first time anyone sees it.

## What changed

- **One view.** The list is on the left, the chosen mode's pane on the right (`ShortcutPage`, new `ModesList`, `ModePages`,
  `ModeEditor`). No page opens in Modes' place any more, and nothing has a back button but the narrow window's "‹ Modes".
- **The list.** Dictate, Ask, Edit selection, Translate; "Your modes · 3 / 6" with the speaker's own; New mode; Keys at the
  foot. ↑ ↓ choose, Tab comes in on the chosen row. The own modes are dragged into another order, or moved from their … menu
  or context menu.
- **A pane.** The name with the switch and …, one line of how to use it, the stage, the mode's own part (Dictate's strengths,
  the instruction, Ask's questions), How it runs. One pane is made at a time.
- **Try it in the stage, for all five kinds.** Typed text, "Change a few words", the result where the sample stood. Edit
  selection has a second field for the selected text. Ask starts on a follow-up with the first question and answer over it.
- **Asked lately.** The last four answered questions of History; three examples before the first question, or while History
  keeps nothing.
- **New mode.** The same chooser, as a flyout beside its row, however many modes there are.
- **Landings.** `modes/<…>`, search, Home, the panel and Apps' New mode land on the right entry with it chosen.
- **Measured.** CI's measurements tell how long another mode's pane takes (`mode_switch`), without a budget.

## The README's rows

| Row | Where |
|---|---|
| Dictation shortcut: start, common keys, hold / tap / Esc | Done: Modes › Keys. The emoji-picker hint is macOS' |
| Finish and send: send key, press Enter | Done: Keys |
| More shortcuts | Done: Keys, all of them |
| Modes: the rows with key and state | Done: the list; one that's off says "Off" |
| Order | Done: dragging; the … and the context menu |
| New mode: blank or from an example | Done: the list, the same chooser |
| What it does: the sample | Done: the stage |
| Try it here, Use as example, Copy, line, "Changed since" | Done: in the stage |
| What clean-up changed | Done: Dictate's stage, struck and underlined |
| Dictate: strength | Done: under the stage |
| Edit selection: the selected text | Done: over what's said, a field |
| Translate: into which language | Done: first in How it runs |
| Own mode: name | Done: the title, a click renames |
| Own mode: on, Duplicate, Delete | Done: the switch and … |
| Own mode: instruction | Done: under the stage, as tall as its text |
| Own mode: examples; About me › | Done: at the end of the instruction's line |
| Own mode: key, while you speak, runs in, context, model | Done: How it runs |
| Ask, Edit, Translate, Dictate: key, switch key, model | Done: How it runs |
| Dictate: preferences and style › | Done: How it runs, to Words › You |
| Home: Edit selection's and Translate's switches | The switches are at the modes' names. Taking them off Home is W2's |

## Acceptance

| | Value | How it's known |
|---|---|---|
| Every link lands on its mode | By reading `KeyFor` against every caller and every index entry | Read, not run |
| No back button page | None left in the code | Read |
| Switching under 100 ms | **Not known** | CI's measurement tells it from the next run |
| Ask fills ≥ 70 % of the height at 1180 × 760 | About 720 of 750 with four questions | Worked out |
| Pane at 1180 | A card about 655 wide: the stage side by side (from 600), two columns in How it runs | Worked out |
| Pane at 860 × 540 | One at a time, a card about 590, the stage stacked | Worked out |
| German | The list's keys go short where a name leaves no room; names and lines are cut with "…" and whole in the tooltip | Worked out |

## Not as drawn, on purpose

- Whole chords ("Right Alt + Ctrl") show in the list only where every row of the family has room; else "+ Ctrl", "+ 1".
  The tooltip and Narrator have them whole.
- A mode's "In Mail, Outlook" moved from the row's line to its tooltip: the line now says what the mode does.
- A dragged mode shows a line where it will stand; the others don't make room, as they do on macOS.

## Core written here

- `AskCommand.Run` and `SelectionCommand.Run` take a `RequestMeter? meter`, so a trial's cost counts. macOS' core did the same.
- Everything else (`ModeIcons`, `ModeList.MovedTo`, `AskedLately`, `TrySample.Selection`, `ModeSamples`, their cases and tests)
  is macOS' version from e24f1173, unchanged. Our own drafts of them are gone.

## Pictures

New: `modes-keys-en`, `modes-ask-de`, `modes-keys-de`, `narrow-de-modes-keys`, `narrow-<lang>-modes-list`.

Renamed: `modes-custom-modes-<lang>` → `modes-own-<lang>`; `narrow-<lang>-modes-mode-editor` → `narrow-<lang>-modes-own`;
`modes-mode-try-en` → `modes-try-en`; `narrow-de-modes-mode-try` → `narrow-de-modes-try`; `modes-new-mode-en` → `modes-new-en`.

Gone: `modes-custom-mode-edit-en` (it would be `modes-own-en` again) and `narrow-<lang>-modes-custom-modes` (the list and the
pane are one at a time there).

Kept, with new content: `modes-dictate-en/-de`, `modes-ask-en` (four made-up questions), `modes-edit-en`, `modes-translate-en`,
`narrow-de-modes-dictate`, `narrow-de-modes-ask`, `modes-custom-mode-context-en`, `modes-mode-examples-en`,
`modes-mode-model-picker-en`, `modes-custom-modes-full-en`, `shortcut-ask-set-<lang>` (now on Ask).

Modes is no longer a two-column page in `check_snapshots.py`; it lays itself out, as History does.

## Checks

| Check | Result |
|---|---|
| `python3 i18n/check.py` | 1314 strings, 7 languages, 0 problems |
| `test_design_tokens.py` | 40 passed |
| `dotnet test` (core) | 1001 passed, 15 skipped (the timing ones, skipped before too), 0 failed |
| Windows type-check | No errors; the 4 warnings there were before |
| `scripts/ci` tests | 214 run, **5 fail on this branch alone** (below) |

The five read the macOS sources for the same picture names and layout, which this branch doesn't have:
`test_both_apps_write_the_rectangles_of_the_named_texts`, `test_a_trial_is_pictured_by_both_apps`,
`test_custom_modes_are_pictured_by_both_apps`, `test_inventory_matches_both_apps`,
`test_the_modes_pages_are_pictured_by_both_apps`. Merged with `claude/v4-m1` as it stood (07665b86), in a
scratch folder, `test_checks.py` passes whole (141).

## For the merge

- **M1:** no conflict. The strings, DESIGN.md's Modes paragraphs and the picture lists are the same on both.
- **`i18n/check.py` fails after the merge with M1 until eight strings are deleted** that neither app uses any more: "Back",
  "Hold {0} and ask a question; the answer shows above the capsule.", "New “{0}”", "Opens its page", "Runs this text as a
  dictation would go. …", "What it does", "Your modes · {0} of {1}", "{0} of {1} modes". Each branch alone still needs them
  for the other app. Delete what the check lists once all four are merged: another batch may use one.
- **W2:** conflicts, by file:
  - `Stage.cs`: take this branch's. It has W2's "what's written alone" and `GotTitle` built in, on the stage's eight parts;
    W2's own lines name parts by number (`Children[1]`, `[2]`) and would hide the wrong ones.
  - `SettingsPage.cs`, `Layout`: W2's line without `Modes`, which goes to `PageLayout.Own`.
  - `check_snapshots.py`: W2's `TWO_COLUMN_PAGES` without `"modes"`; `test_checks.py`: name a page still in that list.
  - `ShortcutPage.cs` was the last user of `RowFamily` and `ControlSpread` in `DesignSystem.cs`; both can go after the merge.
- `DESIGN.md` conflicts with M2's and W2's paragraphs on other pages.

## Not done, and what to look at first

- Nothing was run on Windows. Look first at: dragging (a `ListView`'s own drag, with our line), Keys at the list's foot, the
  chooser's place beside its row, and the name's field beside the switch in German.
- The instruction's rectangle in `modes-own-en` and the Context and Model rows in `modes-custom-mode-context-en` must be in the
  picture (`INK_TEXTS`); by the numbers the last row ends about 60 above the edge.
