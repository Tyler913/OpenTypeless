# Round 26, batch A: a mode's editor loses nothing, and "Try it"

Orders WO-177 and WO-178 of round 26, on `claude/round-26a`, one commit per order. No version bump.

Swift isn't built on this machine: the macOS code and its tests are reviewed by hand only, and CI is their first compile.
The Windows app is type-checked, not run. No picture was looked at, so what follows about layout comes from the code.

## WO-177: a mode's editor, and the backup after a break

- **Each field is kept by itself** (`CustomModes.edited`). One that isn't valid says why under it, the mode keeps its old
  value, and what was typed waits in memory (`ModeDrafts`) for the app's run. Leaving says once, in the list's foot, what
  was kept.
- A click on Keys & modes in the sidebar goes back from the editor. "Another app…" opens Apps' own chooser (`AppChooser`).
  The model picker ticks "Same as clean-up" whenever the clean-up's model is the one that runs. Windows counts characters
  as macOS does.
- **A mode's own model that breaks off after its first token** now hands over to the backup: its text goes, the backup's
  shows from its start, and both are billed, the broken one at the estimate. A race is as before.
- `ModelsPage.swift`: only the word `nonisolated`, as ordered.

| Acceptance (fake server or shared cases) | Result on Windows |
|---|---|
| Own model breaks after two tokens, with a backup | the backup's text only; asked `own`, `backup`; both billed |
| The same without a backup | asked twice, then the error |
| Stopped while the backup is out | both requests billed |
| `editing` and `characterCounts` in `custom-mode-cases.json` | pass |

Where it differs from what one might expect:

- The name's reason stands under the Name row, not beside the field.
- `UndoFoot.*` changed too (the foot can say a line with no Undo). It wasn't in the batch's list.
- If the own model breaks off, the backup then fails, and a second attempt answers, the first attempt's broken request
  isn't billed, as for failed rounds before.

## WO-178: Try it

- **One component** (`TryIt`), last under a mode's instruction and, by one line in each `StylePage`, last in AI clean-up. A
  field with the last dictation as it was said, Try it / Stop, the result at reading size, and
  "gemini-3.1-flash-lite · 1.2 s".
- `SessionController.trial` / `Try` runs `customAnswer` or `polish` with the global settings. It writes no record, copies
  nothing, shows no capsule and logs nothing. `Trial.run` in the cores counts the requests once however the trial ends.
- Changing the text, the instruction, the model, the strength, the preferences or the learned style greys the result and
  says "Changed since — try again".
- Esc stops a trial before it closes the editor; leaving the page, or closing the window, stops it too.

| Acceptance | Result |
|---|---|
| `try-sample-cases.json`: a file, a question, an edit, too long, only failed, none | pass on Windows, written for macOS |
| Cut at 2,000 characters, emoji whole | pass on Windows, written for macOS |
| A trial's cost: answered, by the backup, failed, stopped | counted once each; nothing for refused requests |
| No record, clipboard left alone | checked by reading the source (`test_a_trial_goes_nowhere_but_its_page`) |
| `keys-mode-try-en`, `style-try-en`, `narrow-de-keys-mode-try` | in both apps and the lists; not seen yet |

Where the order and the code differ:

- **The "adds no record, leaves the clipboard" test reads the source.** Neither test suite can load the app's own code, only
  the cores, so nothing runs the real session.
- **There is no "History off".** "Don't keep recordings" still lists the newest 200 texts, so a trial starts with the last
  of them. The shared case is "no records", which gives the sample sentence.
- With the strength Off nothing is asked: the text comes back as said, the line says "As said", and no key is needed.
- Snippets aren't put in, because their variables may read the clipboard.
- A result with some parts left as spoken adds "Partly without clean-up".
- The trial has no entry in the settings search.

## Checks

| Check | Result |
|---|---|
| `dotnet test windows/tests/TypelessCore.Tests` | 853 passed, 10 skipped (performance, as before), 0 failed |
| Windows app type-check | no errors, the 4 warnings from before |
| `i18n/check.py`, twice | 1,167 strings, 7 languages, 0 problems on the second run |
| `test_design_tokens.py` | 32 passed |
| `scripts/ci`, all | 173 passed |
| `git diff --stat 37c3fe74` on both Prompts and both AudioRecorder files | empty |

The six new strings of WO-178 and the three of WO-177 are my translations; no native speaker has read them.

## For CI and the merge

- First compile of `TryIt.swift`, `TrySample.swift` and the changes to `ModeEditor`, `UndoFoot`, `HedgedPolish`.
- Style and every mode's editor are taller, so their existing pictures change. Style may no longer fit one screen at 960 × 660
  (a comment in `check_snapshots.py` says it does; batch C owns that line).
- The scroll of 420 to the trial in `narrow-de-keys-mode-try` is an estimate. Look at that picture first.
- `test_checks.py` counts English pictures: 85 became 87 here. Another batch that adds pictures changes the same number.
- `strings.json` is appended to at its end; run `i18n/check.py` after the merge to regenerate `TranslationsJSON.swift`.
