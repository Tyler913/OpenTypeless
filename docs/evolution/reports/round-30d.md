# Round 30, batch D: empty places say what comes, and round 29 read again

Orders WO-212 and WO-210, on `claude/round-30d`, a commit each. No version bump. Four new strings in all seven languages.

Swift isn't built on this machine, so round 29's Swift and this batch's were checked by reading only: CI is their first
compile. The Windows app is type-checked, not run. No picture was taken, so the heights below are worked out.

## WO-212: round 29 read again

- **As the compiler:** every changed Swift line against its real declaration. No certain error found. Two expressions could have
  run into the type checker's time limit and are split: the dictionary in `AppSettings.syncSnapshot()` (with two `?? []` in it) and
  the sum in the panel's `shortTranslationCaption`. Left alone, in batch C's file: the double `??` inside `Double(...)` in
  `BoundedList.body`, a small risk of the same kind.
- **As a reviewer, both sides:** a mode deleted on one side while the other edits it, the star's focus, Duplicate at six modes, the
  sample on all five pages, the examples' rule. Then Windows' handlers on closed pages and lists rebuilt during an update.
  Read and found right; nothing to fix.
- **README:** all nine say that modes sync, in the Sync folder line.

## WO-210: empty places say what comes

| Place | Before | Now |
|---|---|---|
| Onboarding, step 3 without a key | A notice with Add a key, then nothing | Under the notice, a card headed "Example": what you say, what you get (the clean-up's own sample, as on the modes' pages) |
| Home, from the tenth dictation | – | "Teach a mode", a row with ✕ between the figures and Recent |
| Words with no words | "No terms yet" | The same, and "The words you add, and those learned from your corrections, are listed here." |
| Home before the first dictation, History with none, Snippets with none | Say what comes, and the key | Unchanged |

- **One way to add the key:** the notice's button. "Try on this Mac / PC" stays beside it where the device's recognition is ready:
  it adds no key, and no feature goes.
- **When the row shows** is `TeachMode` in both `TypelessCore`s (7 shared cases in `testdata/teach-mode-cases.json`): ten dictations,
  no mode of one's own, no notice on Home (a missing key or permission, unpriced requests). Opening it, ✕, or making or deleting
  a mode anywhere ends it for good (`teachModeSettled`, kept on this computer, not synced).
- Someone long in use without a mode sees it once after the update: they are past ten.
- The Learned and Replacements segments still say "No words here yet" when one is empty: the page itself isn't empty then.

## Pictures

- New, in `en-light-used` only, both apps: `default-en-home-teach.png`, `narrow-de-home-teach.png`. That scenario has two more;
  every other scenario's count is as it was.
- Changed: `onboarding-*-3` where there's no key. Every other Home picture is as before: the row is drawn only for its own two.

## Checks

- `dotnet test`: 929 passed, 0 failed, 13 skipped (the opt-in ones). Windows type-check: 0 errors.
- `i18n/check.py`: 1271 strings, 0 problems. `test_design_tokens.py`: 40 pass. `scripts/ci` unittests: 196 pass.
- `hud-*`, `Prompts.*` and `AudioRecorder*` untouched.

## To look at on CI

- `onboarding-de-3` and `onboarding-fr-3`: the example should end above the footer (about 190 of 277 pt free on macOS). With the
  permission rows as well the step scrolls, as it did.
- `narrow-de-home-teach`: scrolled by 460, which should put the row in the upper half.
