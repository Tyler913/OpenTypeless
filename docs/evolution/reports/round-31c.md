# Round 31, batch C: the settings window is as quick as its budgets

Order WO-215, on `claude/round-31c`. No version bump, no new strings, no new pictures.

**Nothing here has been timed or seen running.** WinUI and Swift don't run on this machine. The Windows app is type-checked;
CI is the first to run its new list, and the first to compile the Swift. Whether the targets are met, only the next run says.

## What took the time (Windows x64, 3.24.0's `ui.json`)

The file has each run's total only, so the parts below are worked out from the runs and the code. From now on the run tells
the parts itself.

| | Median | p95 | What it was |
|---|---:|---:|---|
| Words opens | 471 ms | 691 ms | Spread, and slower run by run. About 60 ms is the 30 rows made; most of the rest is a holder and a hairline for each of the 1,000 rows |
| A keystroke | 62 ms | 488 ms | Seven or eight runs of ten: 22 to 68 ms, about 10 ms and 2 ms more for each row newly made (8 to 28 of them). The others: 112, 307 and 488 ms |
| Settings opens | 113 ms | 478 ms | One run of ten |
| History opens | 121 ms | 443 ms | Two runs of ten (255 and 442 ms) |

- **Rows, then:** the ones made at a keystroke, and the 1,000 holders at an opening.
- **The outliers** don't follow the rows made. The likeliest cause is a garbage collection of the Words pages just left: in run 10
  Words opened in 200 ms, its quickest, and the keystroke after it took 488. That's an inference; the next run says it outright.
- **Settings and History** are within their targets in the median, so nothing was changed in them. If the inference is right,
  their p95 falls with Words' garbage. If it doesn't, the parts say where to look.
- **First use of a control** isn't it: each number has a warm-up run before it.
- **Found on the way:** Style's page built every word's row too, for nothing, and Words built Style's fields. Each builds its own now.

## What changed on Windows

- **Only the rows near the view exist.** The list keeps the others' room without an element for them. At Words' opening that's
  about 14 rows, where it was 30 rows and 1,000 holders.
- **Rows are re-used.** A keystroke puts other words into the rows that are there. Which row takes which item is
  `TypelessCore/ListRows`, with 16 tests.
- **The rest comes when nothing else is to do**, a few at a time: a list's height past each edge, and the last few for Shift+Tab.
- **With a screen reader** every row is made, as before, and a word's star (or its ✕) says "12 of 1,000".
- **The row with the keyboard in it** keeps its item.
- **In a snapshot run** the rows are made at once, before a picture is taken.
- **Where:** Words, the snippets, the apps and More providers. An app's row isn't re-used, only made late. Your own providers'
  rows are all made at once still: they're no more than the providers the app knows, and hold their open state.
- The filter stays on the UI thread. It's one pass over 1,000 texts folded beforehand.

## macOS

- **Why there were no numbers.** The app wasn't the active one on the runner, so its window waited for a fallback on the main
  queue. The measuring stopped the run loop each time just before that queue got its turn, so the window never came.
- **Now** it does as the `*-live` pictures do: it becomes active with a window of its own first, and takes events as the app
  does. If the runner still doesn't let it be active, an opening has up to 250 ms of waiting in it, and a note says in how many
  runs. If it fails again, the message says whether the app was active and the window there.
- **The same costs, read in the code.** A long list already made only the rows near the view, and Words' texts were folded once.
  Two things were left: the snippets', apps' and providers' searches folded every text at each keystroke, and a long list was
  drawn a second time after a keystroke for heights that hadn't changed. Both are gone.

## The measurements

- `ui.json` has each run's parts on Windows (making the page, its layout, the frame, the time a collection stopped it), and the
  summary's notes tell them.
- The fences in `measure-budgets.json` are untouched, off for both.

## Checks

| | |
|---|---|
| `i18n/check.py`, twice | 1289 strings, 0 problems |
| `test_design_tokens.py` | 40 passed |
| Windows core tests | 981 passed, 15 skipped (the timing ones, as always without `OPENTYPELESS_PERF`) |
| The new timing test, with it on | Passed |
| Windows app, type-check | 0 errors |
| `scripts/ci` tests | 211 passed |

`Prompts.*` and `AudioRecorder*` are untouched.

## To look at on CI

- The Swift compile: `UIMeasure.swift` and `BoundedList` in `DesignSystem.swift`.
- The pictures of Words, Snippets, Apps and Providers, the `crowded-en-*` ones first: they should be as they were.
- By hand on Windows, which no test does: Tab and Shift+Tab through a long list, dragging its scroll bar, a star put on and
  taken off, ✕ and Undo, and Narrator.
