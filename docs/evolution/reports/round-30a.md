# Round 30, batch A: a mode's answer is looked at, and quality has a number

Orders WO-205 and WO-206, on `claude/round-30a`. No version bump. Five new strings in all seven languages.

Swift isn't built on this machine: CI is its first compile. The Windows app is type-checked, not run. Nothing was tried
against a live model.

## WO-205: a mode's answer is looked at before it goes in

- **The check** is `ModeAnswerCheck` with `SpokenNumbers`, in both cores, held by `testdata/mode-answer-cases.json`: 145 answers in
  en, zh, de and fr, 24 wrappings and 74 instructions.
- **What comes off:** one code fence or one pair of quotation marks round the whole answer, and our own tags. They stay when the
  instruction, the app's preferences or an example asks for them, or when they were said.
- **What is told**, the first one found: "Check: the model may have declined", "… something is left to fill in", "… a number is
  missing", "… a starred word is missing", "… it starts with an extra line". The text goes in as it is.
- **Where:** in a dictation and after Redo in the capsule's notice (3 s, once the text is in and "Copied" is over), in Try it
  under the result, in History as a quiet line. `history.json` has the kind (`modeFault`), and so has the log; never the text.
- A mode whose answer is empty once the wrappers are off counts as failed, so the ordinary clean-up goes in instead.
- 60 more tricky answers were tried by hand. They gave two wrong alarms, both mended and added as cases.

**Beyond the order**

- `PolishClient` ran a mode's answer through the clean-up's tidying, which took a code fence off even when the mode asked for
  one. A mode's answer now comes as the model wrote it, trimmed, and only the new check decides.
- Redo in a mode is checked too, since it's the same answer by another way.
- When a fault and "the backup answered" fall together, only the fault is said; the backup's line waits for the next dictation.

## WO-206: quality has a number

64 made-up recordings in nine languages; 58 come out exactly right, and all of them are 19 edits a thousand characters off.

| | Exactly right | Edits a thousand characters |
|---|---|---|
| en | 20 of 22 | 31 |
| zh | 13 of 15 | 48 |
| ja | 3 of 5 | 9 |
| ko | 4 of 4 | 0 |
| es | 4 of 4 | 0 |
| pt | 3 of 3 | 0 |
| ru | 3 of 3 | 0 |
| fr | 4 of 4 | 0 |
| de | 4 of 4 | 0 |
| **all** | **58 of 64** | **19** |

Most recordings were written to show one step each, so the number says whether our steps got worse, not how good a dictation is.

- `QualityTests` on both sides runs the same files and must come to `testdata/quality/baseline.json` exactly. A better result
  fails too, until it's renewed: `QUALITY_RENEW=1 dotnet test windows/tests/TypelessCore.Tests --filter QualityTests`.
- The table goes to `$GITHUB_STEP_SUMMARY` from the tests themselves; no workflow changed. It shows once for each platform.

**Two bugs of our steps, mended on both sides**

- Two parts were joined without a space before an opening mark: "Está listo.¿Lo mandamos?". The same for ¡ ( [ “ „ «.
- Text put before a comma kept its full stop: "on Friday., if that suits you". It's dropped before any such mark now.

`LatencyTests` waited for scripted answers joined as "[1][2]"; by the first fix they join as "[1] [2]", so that text was changed
in the test on both sides. What it checks is the same.

**Six left in, counted as wrong**

| Recording | Why |
|---|---|
| en "a line before the clean-up", zh "整理前加了一句" | "Here is the cleaned text:" gets into the text. WO-205 isn't for clean-up, and the clean-up's tidying is in `Prompts.*`, which stays as it is |
| en "quotation marks round the clean-up" | The same reason |
| zh "中文后面接英文" | Without clean-up, a Chinese and an English part are joined without a space. Existing tests hold this |
| ja "単語の直し" | A replaced word gets a space next to kana: "Claude に" where "Claudeに" is wanted. `snippet-cases.json` holds the space and `InsertionJoiner` puts none, so it needs a decision |
| ja "数字が抜けた" | A missing 14 isn't told, because 三時半 was said too. The check is loose on purpose |

The first two rows are worth an order: they are the likeliest to be met in real use.

## How WO-102 can use this format

A recording doesn't care who wrote `cleanup` or `mode.answer`. A live run would:

1. take each recording's `parts`, vocabulary and instruction, and send the request the app would send;
2. write the streamed pieces it gets, as they come, into `cleanup` (or `mode.answer`), with `cut` when the limit ended it;
3. save that beside these files, a folder a model, with `text` left as it is, and score it with the same `Steps` and `Score`.

A live answer rarely matches `text` letter for letter, so the distance says more there than "exactly right". Only `parts` that
aren't about a bad answer make sense: recordings such as "a line before the clean-up" are about one scripted answer. A live
run's baseline has to be its own, never this one, and the key stays out of the files.

## Checks

- `dotnet test`: 934 passed, 0 failed, 13 skipped (the opt-in ones). Windows type-check: 0 errors.
- `i18n/check.py`: 1272 strings, 0 problems. `test_design_tokens.py`: 40 pass. `scripts/ci` unittests: 195 pass.
- No new pictures: the new lines under Try it's result and in History have none. `hud-*`, `Prompts.*` and `AudioRecorder*` untouched.

## To look at on CI and when merging

- **Swift's first compile** of about 1,600 new lines in the core (`ModeAnswerCheck`, `SpokenNumbers`), and `QualityTests`, which
  streams a made-up answer and runs in `$timed`. If both sides differ, the failure names the recording and what came out.
- `SessionController.*`: a few lines where a mode's answer is finished, in Redo and in `trial`; batch B edits the same files.
- `i18n/strings.json`: keep both sides' strings, then run `python3 i18n/check.py`, which writes `TranslationsJSON.swift` anew.
- `$timed` in `macos/scripts/test.sh` has one more suite.
- A later change to joining, guards, words, snippets or spacing that changes a result here has to renew the baseline.
