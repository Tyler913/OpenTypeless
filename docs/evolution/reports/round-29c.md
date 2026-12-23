# Round 29, batch C: examples keep your sign-off, and the small list

Orders WO-203 and WO-204, on `claude/round-29c`, a commit each. No version bump. Three new strings in all seven languages.

Swift isn't built on this machine: CI is its first compile. The Windows app is type-checked, not run. The heights below are
worked out from the code and 3.23.0's pictures, not measured in new ones.

## WO-203: examples keep your greeting and your sign-off

- **The rule** (one text in `ModeExamples.swift` and `.cs`, held whole by `mode-examples-cases.json` › `prompt`) now has: "How the
  speaker greets and signs off there, their own name included, is part of the form: keep it, though it isn't in this
  transcript. Take nothing else from them: never put any other name, fact or number of an example into the result, such as
  the name of someone it greets". "Though it isn't in this transcript" is there because an earlier rule says to add no name that
  isn't spoken. Without examples the request is unchanged: the SHA-256 case still passes. What a model does with it wasn't measured.
- **A half-filled example** says under it "Not used until “What I want” is filled in too.", naming the empty field
  (`ModeExamples.missing`, 7 shared cases; a field holding only one of our tags counts as empty, since it isn't sent).
- **"Add your name ›"** stands for "About me ›" while there is neither a name nor a sign-off (`AboutMe.signs`, 5 shared cases). The
  order says "while About me is empty"; with only "What you do" filled the sign-off still lacks a name, so that counts too.
- `keys-mode-examples-en`: the second example now has one field filled, so the picture shows the line.

## WO-204: the small list

| Item | Result |
|---|---|
| macOS prompts | All 12 `prompt:` say `Sheet.secondary` themselves; `test_design_tokens.py` finds one that doesn't (and is tested on five samples). By the tokens that is 5.3:1, the target was at most 6.5:1 |
| About me's fields | The two one-line fields start 5 pt further in, on the sign-off's line. Windows' were aligned already |
| Prices | "$1.50", "$3.00", "$15.00", "$0.10". Under a dollar a third digit stays ("$0.825"), and under ten cents nothing changes ("$0.006") |
| Where `UsageFormat.rate` is drawn | The model picker's rows and tooltips, the clean-up model's line under AI providers, a host's price in the host list, and History's estimate for a file (per minute, so usually unchanged) |
| Picker's scroll position (Windows) | A price change now refills the rows on screen; only the first heading, which comes with the first price, is put in or replaced. Typing and new models still draw the list anew. macOS keeps its rows by identity |
| Trial's cost (Windows) | "$0.0004" in `keys-mode-try-en`, `narrow-de-keys-mode-try` and the dictate pages, as on macOS |
| "Older versions kept" | Done is as wide as its text and at the right. The rows' buttons already were |

**The Translate tile.** The text has 100 DIP and "Right Alt + Shift → English" needs about 145, so it can't fit in any language. The
tile says the most that fits (`TranslationTarget.panelCaption`, 8 shared cases, measured in the tile's own font): the whole chord,
else "+ Shift → English", else "→ Portugiesisch", else "+ Shift → ZH". The tooltip and Narrator have all of it. macOS uses the same,
which changes German there ("+ ⇧ → Englisch", two lines before); English and French fit whole.

**The panel's height, three modes.** Yes, 40 can go without losing a row:

| | macOS | Windows |
|---|---|---|
| "In Mail: Email reply" was a line of its own that repeated the marked row's name. The title's line now ends in "● Runs in Mail", the key to that row's dot | about 18 | about 20 |
| The header is as tall as its button (40 → 32) | 8 | 8 |
| Tiles with one-line texts are 48 tall, not 52 | 8 | – |
| The band's own spacing (8, not 12, above and below) | 8 | – |
| Translate on one line | – | about 16 |
| **Expected** | **693 → about 651** | **744 → about 700** |

When the mode the app runs is past the three rows, the old line stays, since no row shows it.

## Checks

- `dotnet test`: 917 passed, 0 failed, 13 skipped (the opt-in ones). Windows type-check: 0 errors.
- `i18n/check.py`: 1234 strings, 0 problems. `test_design_tokens.py`: 40 pass. `scripts/ci` unittests: 195 pass.
- No new pictures; the lists are as they were. `hud-*`, `Prompts.*` and `AudioRecorder*` untouched.

## To look at on CI

- `default-*-style` and `narrow-de-ai` (macOS): that SwiftUI takes a prompt's own colour. The code is right by its interface, but
  nothing here could draw it.
- `popover-*`: the heights, and the legend's text beside the title in French and German.
- `general-sync-kept-en` (Windows): Done's width is set on the dialog's own button once it's loaded.

## For the merge

- One-line edits in the other batches' files, for the prompts: `StylePage.swift` (two), `ShortcutPage.swift` (one). A new `prompt:`
  from another batch must end in `.foregroundStyle(Sheet.secondary)`, or the token test fails.
- `docs/DESIGN.md`: "A mode's examples" is one line of Markdown. Its last sentence (modes aren't in the sync folder) is batch A's
  to change, so that line may conflict: keep both edits.
- A mode's own page (batch B) should show the first *complete* example: `keys-mode-examples-en` has one complete and one half.
