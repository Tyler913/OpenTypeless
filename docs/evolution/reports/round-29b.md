# Round 29, batch B: a mode's page shows what it does, and starters say what they make

Orders WO-201 and WO-202 of round 29, on `claude/round-29b`. No version bump.

Swift isn't built on this machine: the macOS code and its tests are reviewed by hand only, and CI is their first compile.
The Windows app is type-checked, not run. The new layout was judged from a drawn mock and measured text widths (Inter, not
the apps' own faces); no picture of either app has been seen.

## WO-201: what you say, what you get

- Every mode's page starts with one component (`ModeSampleView`): what's said, quiet, beside three amber voice bars; what
  comes out, larger, at the crimson caret; a thin line between them. They're the logo's marks.
- Dictate shows the strength's example, Ask a question and its answer, Edit selection the selected text, the request and the
  result, Translate one sentence in two languages. A mode of one's own shows its first complete example, else its last trial
  while the page is open, else its starter's sample, else nothing.
- How a mode is used is one line under it. The rest of the help is behind the "?" beside "What it does".
- Ask, Edit selection and Translate have the clean-up model's row with "AI providers ›".
- When an example or a trial changes a mode's own sample, the page scrolls by the difference, so the hands stay put.

| Acceptance | Result |
|---|---|
| `mode-sample-cases.json` (new: which languages, which sample, how much of it) | pass on Windows, written for macOS |
| At most 140 high | 138 by the sizes in the code, at the longest (one line said, three got); not measured in a picture |
| Samples in every language of the app | in `strings.json` |
| No sentence twice on a page | see below |
| Pictures | `narrow-de-keys-ask` added in both apps and both lists; not seen yet |

Differs from the order:

- **Translate into the app's own language** would show the same sentence twice, so what's said is then in English, or in
  Spanish when that language is English.
- **The trial has a sentence of its own** when there's no dictation to start from: it was the strengths' example, which stands
  on the same page. A mode's own first example does stand twice, at the top and in its Examples fold.
- Dictate has no line on how it's used; it had none.

## WO-202: starters and Duplicate

- Each starter has a line of its own in the chooser and in the rows; the whole instruction is in the tooltip.
- **Duplicate** is in a mode's context menu and in VoiceOver's actions: a copy right after it, with everything but the key.
  Apps that run the mode stay with the original, since an app runs one mode. A copy of "Email reply 2" is "Email reply 3"
  while "Email reply" is there. With six modes it's off, with the reason under it.
- On Windows it's in the row's menu only, which the menu key opens, as Move up and Move down are; there's no separate
  Narrator action.
- "Meeting notes" has a part for what was discussed and not decided. The new wording wasn't run against a model. Modes made
  before keep their text.

| Acceptance | Result |
|---|---|
| Lines at most 40 characters in English | test on Windows; the macOS test checks all nine languages |
| One line at the chooser's width | by measured widths; the lines are no longer marked as meant to be cut, so CI fails one that is |
| 11 new cases in `mode-list-cases.json` (the copy's name and place) | pass on Windows, written for macOS |

## Pictures

- `en-light-used` has one more, `narrow-de-keys-ask.png`. The other scenarios' counts are unchanged.
- `keys-custom-mode-context-en` has an example now, so a mode's own sample is pictured. `keys-mode-examples-en` is scrolled
  460 down instead of 300, past the sample.

## For the merge

- `Settings.swift` and `AppSettings.cs` (batch A's) have one new method each, `duplicateCustomMode`, beside the one that moves
  a mode.
- `TryIt` has a callback, and `SettingsWindow.swift`'s `PageScroll` has `shift(by:)`.
- `TranslationsJSON.swift` is generated: run `python3 i18n/check.py` after the merge.

## Checks

| Check | Result |
|---|---|
| `python3 i18n/check.py` | 1,260 strings, 0 problems |
| `dotnet test` | 913 passed, 13 skipped, 0 failed |
| Windows app type-check | no errors |
| `test_design_tokens.py` | 38 pass |
| `scripts/ci` tests | 193 pass |
