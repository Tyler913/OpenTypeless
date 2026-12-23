# Round 31, batch B: a clean-up's extra line, and spaces next to Japanese and Chinese

Orders WO-213 and WO-214, on `claude/round-31b`. No version bump, no new strings, no new pictures.

Swift isn't built on this machine: CI is its first compile. Nothing was tried against a live model.

## The bench

| | Before | After |
|---|---|---|
| The 64 recordings there were | 58 right, 19 edits a thousand characters | 63 right, 0 |
| With 20 new ones (84) | 62 right, 100 | 83 right, 0 |

"0" is rounded down: the one left is ja "数字が抜けた", whose text is right and whose fault isn't told.

## WO-213: a clean-up's extra line

- **`CleanupAnswer`**, in both cores, runs on a clean-up's finished answer right after `Prompts.*`' tidying, which is untouched.
  A dictation in one part, each part of a long one, a clean-up started early, a hedge's backup and a file all pass there, and
  the guards see the text without the line: a short dictation isn't refused for it any more.
- **A first line comes off** when all of this is true:
  1. It stands alone, with the text after it.
  2. Every word of it is one such a line is made of, in the nine languages. "Here is the text for Dana:" and "Here are the 3
     versions:" stay.
  3. None of its telling words, nothing that names or hands over a text, in any language, was said more often than it stands in
     the text after it. So "um the text is ready" loses the line, and "here's the text, the text is ready" keeps it.
- A fence or a "---" that came with the line goes with it.
- **One pair of quotation marks** round the whole comes off, unless the speaker said "quote" or the like, or the transcript has
  any quotation mark. `ModeAnswerCheck`'s quotation marks, fence, search and phrases are used; the lists of words are new, since
  its own only look at how a line starts.
- **79 shared cases** (`testdata/cleanup-answer-cases.json`): 38 come off, 41 stay. Each answer is also tried with a speaker who
  said that very answer, and stays whole. By hand, every single word of the lines was put before what was said: only
  little words ("is", "the", "of") left the line off.

**What the preview shows.** Nothing of the clean-up: its streaming answer is shown nowhere, on neither platform. It only moves the
capsule's bar, by its length. The live preview is the on-device recognition while recording. So nothing can flicker, and the
partial answers were left as they are.

**Left as it is, on purpose**

- A line and the text on one line ("Here is the cleaned text: the draft…"), as the order has it.
- "Sure, here is…" when "sure" was said too: the model may have dropped it for its own.
- A translation's extra line: the order is the clean-up's. The same check would fit it, if it turns up.
- The prompt evaluation (`PolishEvaluation`) shows the line still, so a prompt that causes it is seen.

## WO-214: the bench's other three

**One place** decides whether a space goes between a Chinese or Japanese character and a Latin word or number:
`TranscriptJoiner.SpacedFromLatin`. Snippets, "heard → written" words, joined parts, line breaks the speech service put in, and
the text fitted to the cursor all ask it.

- **Japanese gets none:** "Claudeにまとめてもらう", "予約はsam@example.comに". A text is Japanese when it has kana and no character
  that only Chinese writes (这, 们, 吗…). `snippet-cases.json` held "が KA" as a by-product of a case about combined characters; it's
  "がKA" now.
- **Chinese keeps its space** in words, snippets and at the cursor: "让 Claude 写". New there: a Chinese sentence with a Japanese
  word in it stays Chinese at the cursor too, where any kana took the space away.
- **Chinese followed by English, without clean-up**, now gets the space too: "这个页面是用 SwiftUI 写的". The only test that held the
  other way was "用 SwiftUI写界面", from the first port, with no reason given, and it had a space on one side only. The clean-up
  prompt, snippets, words and the cursor already agreed on a space.
- **The fifth** (ja, a missing 14 with 三時半 said): left, since the check is loose on purpose.

**Also found and mended**, each with a recording

| Was | Is |
|---|---|
| `Dana said"yes" at once` | `Dana said "yes" at once` |
| `issue#12` | `issue #12` |
| `the draft ( the second one)` | `the draft (the second one)` |
| "用⏎SwiftUI" with a spoken line break: "用SwiftUI" | "用 SwiftUI" |

**Not told apart:** Japanese in kanji alone ("東京都" next to "Claude") looks like Chinese and gets a space. A part that starts with
"@" still gets none: it may be an address cut in two.

## Checks

- `dotnet test`: 953 passed, 0 failed, 14 skipped (the opt-in ones), and the same under `de_DE`. Windows type-check: 0 errors.
- `i18n/check.py`: 1278 strings, 0 problems. `test_design_tokens.py`: 40 pass. `scripts/ci` unittests: 209 pass.
- `Prompts.*`, `AudioRecorder*` and `hud-*` untouched.

## To look at on CI and when merging

- **Swift's first compile** of `CleanupAnswer.swift` and `CleanupAnswerTests.swift`, and small changes in `TranscriptJoiner`, `Snippets`,
  `InsertionJoiner`, `SpokenLayout`, `SegmentedPolish`, `ModeAnswerCheck` and `PolishClient`.
- `EarlyPolishTests` (in `$timed`) has one more test, with a line before every part's answer.
- No file of the app itself changed, so batch A should meet this one only in `docs/DESIGN.md`.
