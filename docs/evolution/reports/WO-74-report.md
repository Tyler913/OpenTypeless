# WO-74 report: cleaning up long dictations while still recording

Branch `claude/wo-74`. The C# core and tests ran on Linux. The Swift and WinUI code is written to match but was not built here.

## What changed

1. **The split stays put as the transcript grows** (`SegmentedPolish.PartsAndBreaks` / `partsAndBreaks(of:)`). The old split
   aimed every part at `total / ceil(total / 300)` words. That target moved each time the speaker said more, so a part
   said minutes earlier could still change shape at release, and no early answer would ever have matched. Now every part
   but the last two is filled to about 300 words from the start (same rule: stop where that lands closer to the target).
   Only the last two parts are balanced against each other, with the old algorithm, including the "short leftover merges"
   rule. A transcript in two parts is split exactly as before. A longer one gets parts of about 300 words plus two balanced
   ones at the end, instead of all parts equal. No prompt change: `Prompts.swift` and `Prompts.cs` are untouched.
2. **`SegmentedPolish.SettledParts` / `settledParts`.** Given the transcript so far, it returns the parts that are already
   final, each with its `before`/`after` excerpts. It drops the last piece (the sentence may continue), the open part (it
   may grow) and the part before it (it may end up in the balanced pair). What remains is exactly what the split at release
   produces at those positions, whatever is said next.
3. **`PartRequest`.** This is the one request a part sends: both routes with `Surrounding` set, plus the hedge and retry
   policy that `SegmentedPolish.Run` used to build inline. `Key` is each route's provider id, base URL and the full JSON
   body from `PolishBody(..., includeOptional: true)`, joined. The body holds the system prompt (vocabulary, misheard
   hints, instructions, layout, strength, example language), the user message (part, cursor context, before/after) and
   the model, host and reasoning settings. Equal keys therefore mean byte-identical requests. Swift sorts the JSON keys so
   its key is deterministic.
4. **`EarlyPolish` (new, both cores).**
   - `Update(settled, primary, backup)` sends every settled part that has not been sent yet.
   - An entry whose key no longer matches becomes *stale*. If it is still out it is cancelled. If it already answered, the
     answer is kept so it can be billed.
   - Once the stale count reaches `Allowance(maxParts) = 1 + ⌊parts × 0.25⌋`, nothing more is sent, and the stop is logged
     once.
   - `Take(key)` hands an exact match to the release clean-up.
   - `Drop()` cancels everything still out (including a taken request when Esc lands mid-release). It returns the answers
     nobody took as a `SegmentedPolishResult`, so `Charge` bills them like the existing discarded speculative clean-ups.
   - `Allowed(seconds, spend)` is false under 60 s, and false at or above the spend warning (80 % of the limit) or past
     the limit.
   - Every send and drop is logged (counts only, never text).
5. **`SegmentedPolish.Run(..., early:)`.** Each part builds its `PartRequest`. If `early.Take(key)` returns a task, the part
   awaits it. If that task failed or was cancelled, the part sends its own request, as before. `EarlyParts` counts the
   parts answered from early requests. The relayout pass is unchanged and still runs after release.
6. **Pipeline hook.** `TranscriptionPipeline.OnSettled` (C# property) / `onSettled(_:)` (Swift) is told the joined
   transcript of chunks 0…k while recording, each time it grows. Calls are numbered so a newer transcript is never
   followed by an older one, the same pattern as `onSpeculation`.
7. **SessionControllers.** About 60 lines each:
   - The `OnSettled` handler calls `SettledChanged`. It acts only for a clean-up (not a translation or an edit), when
     clean-up is on, once the cursor-text read is finished, when `EarlyPolish.Allowed` passes and when a clean-up provider
     is set up. It lays the settled text out with `SpokenLayout` and builds the routes with the same `PolishRoutes(...)`
     helper that release uses (extracted from `Polish`).
   - Release passes `_earlyPolish` into `Polish`.
   - `DropEarlyPolish()` is called from `TakeDiscardedPolishes()` (end of run, error paths, Esc through
     `TakeBilledPolishes`, kept-cancelled recordings) and from `Reset()`.
   - `AudioRecorder*` files are untouched.
8. **History.** `DictationTiming.PolishPartsEarly` / `PolishParts` (`polishPartsEarly` / `polishParts`). The Clean-up row
   now reads e.g. "1.8 s (first token 0.4 s) · 6 of 9 parts started early", and the timing summary says the same. There
   are two new strings with all 8 translations, and `TranslationsJSON.swift` was regenerated.

## Measurements (C#, `EarlyPolishTests.LongDictationLandsSooner`, two runs)

Setup:
- **Fixture:** 2,922 characters of Chinese (four sentence kinds: 。 ！ ？ … and closing quotes), split into 9 parts.
- **Fake provider:** answers each clean-up request after 1.5 s.
- **Replay:** the speech arrives two sentences at a time, every 0.15 s, about 80× faster than real speech.

| Provider | Release → text, clean-up only at release | With early parts | Parts sent early | Thrown away |
| --- | --- | --- | --- | --- |
| answers 3 requests at a time | 4.52 s / 4.58 s | **1.79 s / 1.80 s** | 6 of 9 | 0 |
| answers any number at once | 1.51 s / 1.52 s | 1.52 s / 1.51 s | 6 of 9 | 0 |

The win depends on the provider:
- **Provider that limits concurrent requests** (the case the work order described): the wait drops from about
  ⌈parts / concurrency⌉ × latency to about one request.
- **Provider that runs every part at once at a fixed latency:** the app already sends all parts at once, so there is
  nothing to gain, and the test asserts no regression.
- **Real providers:** the gain there is the slow tail. Release waits on 3 requests instead of 9. With a 10 % chance per
  request of being slow, the chance that release waits on a slow one drops from 1 − 0.9⁹ ≈ 61 % to 1 − 0.9³ ≈ 27 %. This
  is a calculation; I did not measure it.
- **Under 60 s:** nothing is sent early. In practice nothing is sent until about three parts (≈ 700–900 Chinese
  characters) have been said.

**Golden test.** In both timing cases and in all nine reuse cases, the text with early parts equals the text of a clean-up
that started at release (`Assert.Equal(atRelease.Text, result.Text)` and `fresh.Text == result.Text`).

## Tests

- New file `testdata/early-polish-cases.json`, shared by both apps:
  - `allowed`: 6 cases (59.9 s, no limit, under, near and past the limit, and limit 0).
  - `allowance`: 5 cases.
  - `settled`: 7 cases. Chinese full stops cut mid-sentence; a transcript ending right after 。; ！？…, quotes and 3.5;
    a quote closing after 。; an unpunctuated Chinese run-on; English with "1,000" and "3.5"; and too little said yet.
    For each case the test checks, at three later lengths of the transcript, that every settled part and its before/after
    excerpts equal the part release makes at the same position.
  - `reuse`: 9 cases. No change, vocabulary, cursor context, model, strength, the part's own text, the start of the next
    part, a backup added: all re-sent. A change in the next part *past* this part's excerpt: still reused.
- `EarlyPolishTests.cs` / `EarlyPolishTests.swift` cover:
  - the shared cases;
  - the part-size invariants (100–400 words, text unchanged);
  - the reuse/golden test;
  - the waste cap (churn on the last part: exactly `Allowance` requests thrown away, then a stop; a mass change sends
    nothing more);
  - Esc (`Drop` cancels every request still out, and later updates send nothing);
  - a failed early request is re-sent at release;
  - the timing replay above.
- Existing tests: `PartsAreCleanedInParallelAndChecked` (C# and Swift) now marks sentence 15 as the summarised one instead
  of sentence 11, because sentence 11 now falls in the first ~300-word part. No other test changed.
- Results:
  - `dotnet test windows/tests/TypelessCore.Tests`: 676 passed, 9 skipped, 0 failed.
  - `python3 i18n/check.py`: 0 problems.
  - `python3 scripts/ci/test_design_tokens.py`: OK.
  - `scripts/ci` unittest: 118 OK.

## Spend

- An early request is the release request, so it adds no cost when it is used.
- Waste comes only from an input changing mid-recording: settings edited, switching to translation, OpenRouter model info
  refreshed. In that case the answers already back are billed through the existing discarded-clean-up path, and requests
  still out are cancelled. Their partial cost is not estimated, the same as for the existing speculative clean-up.
- After `Allowance` stale requests, nothing more is sent. So for a dictation whose inputs change once, the extra cost is
  bounded by the parts sent before the change plus at most `Allowance − 1`.
- A late cursor-text read can't cause waste, because nothing is sent until that read is finished.
- Nothing is sent near or past the spend limit.

## Risks

- **The split changed for every long transcript, files included.** Parts are now ~300 words plus two balanced ones at
  the end, instead of all ~250–300. The size bounds are unchanged and tested. The eval for long-dictation quality was not
  re-run.
- **Swift and WinUI are unbuilt.** The Swift is written to the CI lessons (explicit `self.` in closures, no shadowed
  names). Things to watch in CI:
  - the tuple typealias `Piece` used in a generic `fill<S: Sequence>`;
  - `withTaskCancellationHandler` around `ahead.value`;
  - the URLProtocol fake with a capacity gate in `EarlyPolishTests.swift`.
- **The timing tests take ~15 s each** in C#, two cases, because of the real-time replay. The Swift twins take about the
  same.
- **Key equality is strict.** A provider-info refresh mid-recording (OpenRouter `ModelInfo`) or a vocabulary edit throws
  the early work away, by design.
