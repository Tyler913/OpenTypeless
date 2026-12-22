# WO-95 report: the part race is billed, capped, and off the main thread

Branch `claude/wo-95`, based on judge 15b (`4b4144c0`, 3.13.2). Batch A, version impact: **patch** (3.13.3, with WO-96/97).
Swift and WinUI were not built here: CI builds them. The C# app was type-checked on Linux with the stub XAML targets
(as in WO-94). `Prompts.swift`/`Prompts.cs`, `AudioRecorder*`, `scripts/readme_images.py`, `AskCard*`, `HistoryPage*` and
the Ask path of the `SessionController`s are untouched.

## What changed

**Core (both twins): `RaceBilling` (new `RaceBilling.swift` / `RaceBilling.cs`)**
- `maxParallelAlone = 4`. `RaceSlots` is a lock-guarded counter (take/release/peak), one per `runParts` call, so the cap
  is per dictation.
- `RaceEntry` is one part's second request. `start()` takes a slot and marks the request sent, but only while the part
  hasn't closed it. `finish(answer)` records the answer and gives the slot back. `close()` says what became of it:
  `notSent` / `inFlight` / `answered` / `failed`. Once closed, nothing more is sent, and an answer that comes back late
  isn't recorded, because the estimate already covers it. So each request is billed once.
- `billed(second, usedAlone)` → `none` / `used` / `answer` / `estimate`. This is the rule the race applies.
- `estimatedInputTokens(messages)` is the existing estimate rule: one token per CJK character, one per 4 other
  characters, plus 4 per message. `cancelled(part, route)` uses it to bill a cancelled request: its prompt's tokens
  (surrounding nil), 0 output, `estimated: true`, priced with the route's model and provider.
- `tally(parts)` → (extra, estimated). This feeds the timing summary.

**`SegmentedPolish.runParts` / `RunParts`**
- `async let` (Swift) and the fire-and-forget `Task.Run` (C#) are replaced by an explicit task plus a `RaceEntry`.
  - The second request still goes out `aloneDelay` (0.1 s) later, but only if it gets a slot.
  - When the first answer is used, the entry is closed and the task cancelled without waiting. What's left is billed:
    `Part.raced` / `Raced` if an answer came back, `Part.racedCancelled` / `RacedCancelled` (from the new
    `estimateAlone` parameter) if it was still out.
  - If the first answer leaned on its neighbours and the part never got a slot, the part is asked on its own afterwards
    (`again`/`Again`), as in 3.12.1. Those after-the-fact requests aren't capped, as the WO wants; they're the old path.
  - If the first request failed and no second one was sent, the first one's error stands, as in 3.12.1.
- `run`/`Run` pass `estimateAlone: RaceBilling.cancelled(part, primary)`. Local models still never race.
- `SegmentedPolishResult.answers` now includes `raced`. The new `billed` / `Billed` list (a `BilledRequest` record of
  model, provider and usage) holds every answer, every hedge-cancelled request and every race estimate.

**Billing (app)**
- `charge`/`Charge` (dictation, which feeds Spend, Home's "This month" and the limit via `UsageStore.record`) and
  `chargeRedo`/`ChargeRedo` now iterate `billed` and don't rebuild the list by hand.
- `noteTiming`/`NoteTiming` store `polishExtraRequests` and `polishExtraEstimated` in the timing.
  - The summary adds "extra requests: N", or "extra requests: N (cost ≈)" when some were estimated.
  - These are two new strings with all 7 translations. They're in `History.swift`/`History.cs` (the `Timing.summary`),
    not in `HistoryPage`.

**EarlyPolish off the main/UI thread**
- `EarlyPolish.update(settled:primary:backup:number:)` / `Update(..., number)` builds keys on the caller's thread. Under
  the lock, it drops a transcript numbered at or below the newest one applied.
- macOS `settledChanged` works out the routes on the main thread. It then sends the key-building and update to a serial
  `DispatchQueue` (`earlyPolishQueue`), numbered by `settledCount`.
- Windows `SettledChanged` chains `ContinueWith` on `TaskScheduler.Default` (serial), numbered by `_settledCount`.
- The UI side still decides whether to send (state, spend, routes). Only the costly part moved.

## Tests
- `testdata/race-billing-cases.json` covers billed, slots, estimates and tally, plus the run parameters (10 parts, 1 s,
  limit 4, under 2.2 s). `RaceBillingTests` reads it on both platforms (Swift `RaceBillingTests.swift`, C#
  `RaceBillingTests.cs`):
  - shared cases for billed, slots, estimates and tally;
  - `tenPartsRaceAtMostFourAtOnce` (used and leaning). The fake provider counts the raced requests (no surrounding, no
    stream). Assertions: peak ≤ 4, sent ≤ 4, total < 2.2 s, no fallbacks, every sent race billed, and the ledger tokens
    equal the answers plus the estimates;
  - `unusedSecondAnswerIsBilledOnce`;
  - `fastFirstAnswerSendsNothingMore`.
- `EarlyPolishTests.olderTranscriptDoesNotOvertakeANewerOne` (both).
- Existing timing tests are unchanged and pass: `aPartAskedAgainWaitsForOneRequestNotTwo` (3 parts, under the cap) and
  `LongDictationLandsSooner`.
- Checks run:
  - `dotnet test windows/tests/TypelessCore.Tests`: 732 passed, 9 skipped;
  - `i18n/check.py`: 0 problems (`TranslationsJSON.swift` regenerated);
  - `test_design_tokens.py`: OK;
  - `scripts/ci` unittests: OK;
  - the C# app compile (stub targets): succeeded.

## Risks
- The Swift side hasn't been compiled. Watch the new local funcs in `runParts` (`again` before `afterwards`, `settle`,
  `aloneAnswer`), the `try?` flattening on `aloneAnswer()`, and `RaceEntry`'s `NSLock.withLock`.
- The 2.2 s bound in `tenPartsRaceAtMostFourAtOnce` follows the WO. On the Intel runner the leaning variant needs about
  2.0 s, so the margin is thin. If it flakes, loosen the bound in the shared case, not the cap.
- In `leaning`, parts without a slot send their after-the-fact request while up to 4 race requests are still out, so
  for about 0.1 s the provider can have more than 4 second requests. That's the 3.12.1 path the WO keeps.
- A whole-dictation cancel (Esc) still throws from `runParts` without its estimates. That's unchanged and outside this
  WO.
- Eval: WO-102's `polish-long.json --segmented` re-run should confirm p50 ≤ 1.1 s.
