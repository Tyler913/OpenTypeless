# Round 27, batch B: WO-188, WO-189, WO-190

Branch `claude/round-27b` on 337fb6aa. Swift is reviewed by reading only (CI builds it); the Windows app was type-checked, not run. No picture was looked at: CI draws them.

## WO-188 New mode offers the examples, and modes can be reordered

- **New mode** opens a chooser on its row: Blank mode, then the examples with a line each. One whose name is taken says "Added" and is off. Nothing is made until one is picked. With no mode yet the examples stay on the page as rows and New mode opens a blank one directly.
- **A blank mode** opens with "My mode" selected and an empty instruction. It is kept (saved, synced, listed) once it has an instruction. Left without one it goes: silently if untouched, with Undo if its name, key or app was set.
- **Move up / Move down** in a mode's context menu (VoiceOver: actions on its ›). The order is the saved array's, and the panel, Apps, History's menu and sync follow it. Key slots no longer decide any order.
- **Ask's key** ends where the other rows' controls end.
- No drag: the rows aren't a platform list, so it isn't cheap.

## WO-189 A model picker that helps you choose

- A row: tick, maker's mark (`ModelLogo`; its room stays when there's none), short name, and "$0.25 · $1.50" at the end. The tooltip and VoiceOver / Narrator have the whole ID and the price in full.
- When two models in the list share a short name (SiliconFlow's `Pro/…`), their rows say the whole ID. This wasn't in the order; two equal rows at different prices would be worse than long ones.
- A price shows only when both numbers are known; otherwise nothing. What the numbers are of stands once, at the end of the first heading ("In · Out / 1M tokens").
- **Used lately** over **Other models**: the last three of this provider's models among the newest 500 dictations' clean-ups, modes' own included, backups that stepped in left out.
- **Limit:** history keeps the model but not the provider, so an ID that two providers share counts for both.
- The search covers all sections, by name and ID, words in any order. The speech step's picker has neither prices nor Used lately.
- Rows, marks and prices are made as rows come on screen. What the headings need is worked out once, on the UI thread, as the picker opens.
- The picker is 400 wide (it was 360).

## WO-190 Word lists that stay quick, and one count

- **Windows `BoundedList`:** `Add` no longer goes over every row, so N rows cost N. New `Set` takes all rows at once and keeps each that shows the same, so a removal takes out one row. `Show` says which are in sight; a segment or a keystroke does only that.
- **Past 60 rows** rows are made as they come near the view. macOS: `LazyVStack`. Windows: a light holder of about the row's height per word, filled within one list's height of the view and at the list's end. I chose this over `ItemsRepeater` because the fades, the cut, the scrolled place and focus after a removal keep working on the same tree. Rows once made stay. With a screen reader listening, Windows makes the rest too, 20 at a time when idle.
- **Per keystroke, by reading:** one search of the words, then which rows show. If nothing matches, one more search picks the message. macOS no longer works out the rows, pairs and segment counts while you type. Each word's text is folded once, when its row is made.
- **One count:** the line under the list says the number All says, with "1 not in use" under it when the vocabulary lacks some. On a line of its own because title and buttons share a narrow row in German.
- **A learned word the vocabulary lost** comes back when corrected again; one removed with ✕ stays forgotten until typed or imported (`WordList.learn`, shared cases). A word that ✕ took out of the vocabulary only, before WO-179, can't be told from one a cleanup removed, so it comes back too.

### Budgets (Windows core, Release, this Linux machine; the macOS twins have not run)

| Case | ms | Budget |
|---|---|---|
| Rows of 1,000 words (when words change) | 2.0 | 40 |
| A keystroke's search of 1,000 words | 0.09 | 8 |
| A segment of 1,000 words | 0.03 | 8 |
| Picker opening on 500 models | 0.24 | 8 |
| Picker keystroke, 500 models | 1.0 | 16 |

These measure the core. The time WinUI and SwiftUI take to draw was not measured.

## Checks

| Check | Result |
|---|---|
| `i18n/check.py` (second run) | 1202 strings, 7 languages, 0 problems |
| `test_design_tokens.py` | 32 tests OK |
| `dotnet test` (TypelessCore.Tests) | 881 passed, 0 failed, 12 skipped (opt-in: performance budgets, on demand) |
| `scripts/ci` unittest discover | 180 tests OK |
| Windows app type-check | 0 errors, 4 warnings, none in lines of this batch |
| `git diff --stat 37c3fe74` on Prompts.swift, Prompts.cs, AudioRecorder.swift, AudioRecorder.cs | empty |

## Pictures

- **New:** `keys-new-mode-en.png`, in en-light-used only, on both apps (used-only set 13 to 14). `expected_files("en")` is unchanged.
- **Will change:** Keys & modes pictures (Ask's key, New mode's row, no tiles), `keys-mode-model-picker-en.png`, and `crowded-*-words*` (61 rows, so they draw the lazy path; the count reads 61 with "1 not in use").

## For the merge and CI

- **Batch A's files:** one argument in `ModeEditor.swift` (`provider:`) and two calls in `ModeEditor.cs` (`Open(…, provider)`). Nothing else of A's.
- `PanelModeList.rows` ignores `slots` now, and `testdata/app-profile-cases.json` changed with it.
- **Most likely to need a second look on CI:** the lazy word list in the crowded pictures on both apps, and the WO-83 focus line in `window-sizes.txt`, whose code path is new.

## Not done

- Drag to reorder (optional in the order).
- Nothing was tried in a running app: keyboard, VoiceOver and Narrator in the lazy list are by reading only.
