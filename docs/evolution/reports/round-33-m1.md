# Round 33, batch M1: WO-216 on macOS (Modes as one view)

Branch `claude/v4-m1`. Written without a Mac: no Swift here was compiled and no picture was looked at. CI does both first.
Heights and widths below are worked out from the tokens.

## What changed

- **One view** (`ShortcutPage.swift`, new `ModesPage.swift`). The list on the left, the chosen mode's pane on the right. No page opens in
  Modes' place, and the code for going back to where a mode was opened from is gone.
- **The list.** Dictate, Ask, Edit selection and Translate, each with a line and its keys; "Your modes · 3 / 6" and the user's own;
  New mode; Keys, always in sight at the foot. A mode of one's own has the icon of the starter it was made from.
- **The order** is dragged, and the others make room; or Move up and Move down in the row's context menu, the pane's … and VoiceOver.
- **A pane.** The name with the switch and …, how it's used in a line, the stage, the mode's own part, How it runs. Only the chosen one is
  built, and the next fades in.
- **Try it in the stage, all five kinds** (`TryIt.swift`, `SessionController.trial`). The result takes the sample's place. Edit selection has a
  field for the selected text. Ask starts on a second question, with the first and its answer over it. What clean-up changed is struck on
  the left and underlined on the right.
- **Asked lately.** The last four answered questions, a click opens the record; before the first question three examples.
- **Narrow windows** show the list or the pane, as History does, with "‹ Modes", Esc and ⌘[.
- **Landings.** `modes/<…>`, search, Home, the panel and ⌘-keys choose the right mode; one on New mode opens its chooser.
- **CI tells how long another mode's pane takes** (`mode_switch`), without a budget.

## Core written here, both sides (W1 took them unchanged)

`ModeIcon`, `ModeList.moved` / `MovedTo`, `AskedLately`, `TrySample.selection` / `Selection`, new samples in `ModeSamples`, and a request meter
for Ask's and Edit selection's trials, so their cost counts.

## The README's rows (Keys & modes → Modes)

| Row | |
|---|---|
| Dictation shortcut: start dictating, common keys, emoji hint, hold / tap / Esc | done: Keys |
| Finish and send: send key, press Return | done: Keys |
| More shortcuts | done: Keys, every action |
| The rows with key and state | done: the list; one that's off says "Off" |
| Order | done: dragging, the … and the context menu |
| New mode: blank or from an example | done: the list, the same chooser beside its row |
| What it does: the sample | done: the stage |
| Try it here, Use as example, Copy, model · time · cost, "Changed since" | done: in the stage |
| What clean-up changed | done: Dictate's stage |
| Dictate: strength | done: under the stage |
| Edit selection: the selected text | done: over what's said |
| Translate: into which language | done: first in How it runs |
| Own mode: name | done: the title, a click renames |
| Own mode: on, Duplicate, Delete | done: the switch and the … |
| Own mode: instruction | done: under the stage, two to twelve lines, then it scrolls |
| Own mode: examples; About me › | done: at the end of the instruction's line |
| Own mode: key, while you speak, runs in, context, model | done: How it runs |
| Ask, Edit selection, Translate, Dictate: key, switch key, model | done: How it runs |
| Dictate: your preferences and style › | done: How it runs, to Words › You |
| Home: Edit selection's and Translate's switches | done here, at the modes' names; Home's own are M2's |

## WO-221: the 70 ms are the runner's

From the ending press to the request, macOS took 172 ms (p95 261), Windows 104 (113). The raw stamps of that CI run
(`measurements-macos-arm64`, run 51473379489) say where they go:

| | Median | p95 |
|---|---|---|
| The key held, which the bench asks to be 100 ms | 163 ms | 249 ms |
| From letting go to the request, our code | 3.0 ms | 15 ms |

- The hold is a sleep in `DictationBench` itself, standing in for the finger. The virtual Mac wakes it late; the quickest took 101 ms. No
  main-thread hop or timer of the app lies between the two stamps.
- So nothing was changed. The bench can't show 130 ms on such a runner. For a fence, count the hold as the 100 ms it stands for.
- Not in the bench: the app's own wait after a release (`tailLeft`, 100 ms) is a sleep too. macOS may let one of that length run up to
  about 10 ms late to save power. It isn't measured.

## Acceptance

| | Value | How it's known |
|---|---|---|
| Every link lands on its mode | every caller and index entry read against `ModePick.of` | read |
| No back button page | none left | read |
| Switching under 100 ms | **not known** | `mode_switch`, next CI run |
| Ask fills ≥ 70 % of the height at 1180 × 760 | about 750 with four questions, 674 (88 %) with the examples | worked out |
| Pane at 1180 | a card about 648 wide, the stage's sides beside each other (from 600), How it runs in two columns | worked out |
| Pane at 960 | both panes, a card about 440, the stage stacked | worked out |
| Pane at 860 × 540 | one at a time, a card about 604 | worked out |
| German, French | names and lines in the list are cut with "…" where there's no room | worked out |

## Pictures (names as on Windows)

New: `modes-keys-en`, `modes-ask-de`, `modes-keys-de`, `narrow-de-modes-keys`, `narrow-<lang>-modes-list`.

Renamed: `modes-custom-modes-<lang>` → `modes-own-<lang>`; `narrow-<lang>-modes-mode-editor` → `narrow-<lang>-modes-own`; `modes-mode-try-en` →
`modes-try-en`; `narrow-de-modes-mode-try` → `narrow-de-modes-try`; `modes-new-mode-en` → `modes-new-en`.

Gone: `modes-custom-mode-edit-en` (`modes-own-en` shows it) and `narrow-<lang>-modes-custom-modes`.

Same name, new content: `modes-dictate-en/-de`, `modes-ask-en`, `modes-edit-en`, `modes-translate-en`, `narrow-de-modes-dictate`,
`narrow-de-modes-ask`, `modes-custom-mode-context-en`, `modes-mode-examples-en`, `modes-mode-model-picker-en`, `modes-custom-modes-full-en`,
`shortcut-ask-set-<lang>` (now on Ask), and every `<size>-<lang>-modes`.

## Checks

| | |
|---|---|
| `i18n/check.py` | 1314 strings, 7 languages, 0 problems |
| `test_design_tokens.py` | 40 passed |
| `dotnet test` (core) | 1001 passed, 15 skipped (the timing ones, as always here), 0 failed |
| `scripts/ci` tests | 214 run, **4 fail on this branch alone** (below) |
| Swift build and tests, pictures, budgets | **not run**: CI only |

The four compare the picture names in both apps' sources, and Windows' new names are on W1's branch:
`test_both_apps_write_the_rectangles_of_the_named_texts`, `test_a_trial_is_pictured_by_both_apps`,
`test_custom_modes_are_pictured_by_both_apps`, `test_the_modes_pages_are_pictured_by_both_apps`. With W1's `windows/` laid over this branch, they
and the rest of their two classes pass.

## For the merge (tried with `git merge-tree`)

- **W1:** no conflict. Then `i18n/check.py` names 8 strings nobody uses any more: remove them.
- **M2:** two conflicts.
  - `SettingsWindow.swift`: only the comment over `Layout`. The code under it is right.
  - `docs/DESIGN.md`: Modes' paragraphs from here, M2's two new ones beside them.
- A card's name in Modes (`ModePaneCard`) stands on the card's edge, as M2's `CardSection` has it. On this branch alone it's 20 left of the
  others.
- `HomeCards.swift`, `ModeStrip.symbol(of:)`: `ModeIcon.of(mode).symbol` instead of "sparkles".
- `SettingsNavigation.land(on:returningTo:)` only calls `land(on:)`. It's there for M2's calls and can go with them.

## Not done, and what to look at first

- The compiler hasn't seen any of it. Largest new code: `ShortcutPage.swift`, `ModesPage.swift`, `ModeEditor.swift`, `TryIt.swift`.
- By hand on a Mac: dragging inside the scrolling list, the chooser's place beside its row, the name's field, Esc while a trial runs.
- `modes-custom-mode-context-en` must show the Context and Model rows (`INK_TEXTS`). By the numbers they end about 50 above the edge.
- `staysInLeftColumn` (`DesignSystem.swift`) and `ModeSamples.lines` have no user left on macOS.
