# Round 30, batch C: what you wait for has a budget

Order WO-208, on `claude/round-30c`. No version bump, no new strings, no new pictures.

Swift isn't built on this machine: CI is its first compile. The Windows app and its CLI are type-checked, not run. `hud-*`, the
prompts and AudioRecorder are untouched.

## What was slow in the code, and is fixed

| Where | Before | Now |
|---|---|---|
| Release → request, both | The other apps' sound was restored and the recording's file flushed to disk and closed before the last chunk was cut | The last chunk is cut and sent the moment the audio is in (`TranscriptionPipeline.endRecording`). On Windows with a cold microphone the record and the capsule came first too |
| The file, both | The main thread waited for the disk | The header is right at once; the flush and the close are on another thread (`closeLater`). A recording that's thrown away or cancelled is still closed on the spot |
| The 100 ms the microphone stays open, both | Started after the record was saved and the capsule drawn, so their time came on top | Counted from the release. It is as long as before, never shorter |
| Words, a keystroke (Windows) | Asked WinUI for the visibility and height of all 1,000 rows | Only rows that change are touched; a height is asked for once |
| Snippets, on Words' page (Windows) | Every row built, however many | Past 60, made as they come near the view, as the words are and as macOS does. Up to 60 nothing changes |

Read and left alone:

- **Last token → paste:** the pairs, the snippets and the hand-over are fast (below). What follows isn't in the budget: the question to
  the app in front about its focus, and a fixed 60 ms between the clipboard and ⌘V / Ctrl+V. I didn't shorten that: other apps may need it.
- **Apps** on Windows builds every row. It has a row for each app you gave settings, so 60 is out of reach.
- **History** makes only the rows on screen on both, and indexes off the main thread.

## Measured here (Linux, .NET core only)

| | Median | p95 | Budget |
|---|---:|---:|---:|
| Release → request, 1.3 s recordings, 30 runs | 1.2 ms | 2.4 ms | 30 ms |
| Last token → text, the same runs | 1.6 ms | 4.5 ms | 50 ms |
| Release → request, 21 s recordings, 6 runs | 2.7 ms | 3.8 ms | 30 ms |
| Last token → text, the same runs | 2.2 ms | 3.2 ms | 50 ms |

With 1,000 words, 200 of them pairs, and 50 snippets. This is `DictationBench` with the fake provider, as CI runs it.

- Closing the file of a five-minute recording: 11 ms (16 at most) before, 0.08 ms (3.2 at most) now.
- A release after five minutes, chunk and file together: 0.8 ms, budget 8 ms (a new case in both `PerformanceTests`).
- 1,000 words: their rows 3.0 ms, a keystroke's search 0.13 ms, without drawing.

**Only CI can tell:** the six numbers on macOS and Windows, among them everything about real windows. `--measure-ui` hasn't run
anywhere yet.

## In CI

- One step after the packaged dictation, on macOS arm64 and Windows x64, not for release tags. Intel isn't measured.
- `run_measurements.py` runs `--measure-dictation` (30) and `--measure-ui` (10 each after one to warm up; 1,000 words, 5,000
  dictations). The table is in the job's summary; every number is in the artifact `measurements-*`.
- **Time:** about a minute and a half, estimated from the recordings and pauses, not timed. The two runs are stopped after 90 and
  75 s, the step after 4 minutes. If a run hung past that, the step would fail the job.
- **Report only:** every `measured` in `measure-budgets.json` is `null`, so a slow number says "over target" and passes. A run that
  crashes or gives no numbers is an error annotation and a ❌ in the table, and passes too.
- **To turn the fence on,** write the table's Fenced values into `measured`. Then 25 % (at least 5 ms) over them fails the job. The
  dictation is fenced on its p95, the windows on their median: of ten openings the slowest is the runner's doing.

**Found while reading it again:** History keeps dictations a month by default, so the app would have deleted 4,794 of the 5,000 at
launch and the windows would have given no numbers. The run now sets History to keep everything, and a test holds that.

## What the numbers leave out

The microphone, its 100 ms, the capsule and the paste. The keystroke on Windows is the filter and the layout, without the drawing.
An opening on macOS can include up to 250 ms of waiting to become the active app; the table says how many did.

## Checks

| Check | Result |
|---|---|
| `dotnet test` (core) | 933 passed, 0 failed, 14 skipped (the opt-in performance cases) |
| Performance cases, Release | 13 passed |
| `scripts/ci` unittests | 208 passed, 13 of them for the measuring |
| `i18n/check.py`, twice | 0 problems |
| `test_design_tokens.py` | 40 passed |
| Windows app and CLI, type-check | 0 errors |

## For the merge

- `finishRecording` / `FinishRecording` and `stopCapture` / `StopCapture` changed on both. Batch B decides the mode near there: a
  release must still end the recording first, and the mode must be known by the time the text is in.
- `macos.yml`: a step and an artifact were added; the job limit's line is untouched.
