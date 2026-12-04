# WO-02 review: the confirmed bugs

*Judge, 2026-12-02. Reviewed commit `0934f94` (merged at `0d29f85`), against `work-orders/WO-02-confirmed-bugs.md` and the
report `reports/WO-02-report.md`. I read the whole diff (11 files, +967/−108) and the code around each change. Linux:
`dotnet test` 525 passed, 6 skipped (the coordinator's run after the merge). The macOS and Windows CI build has not run yet.*

## Verdict: REVISE

The work is careful and mostly right. Every root cause I confirmed is addressed on both platforms, in the same order, and
the deviations from my spec are improvements (judged below). I found three small defects. The change introduced two of
them. The third is a gap in my own spec for B7 that the Worker followed faithfully. Each fix is a few lines in files the
Worker already owns. CI has not run yet, so fixing them now costs one build, not two.

## Required fixes

1. **Esc can count the same run twice. Stop clearing the run set when a recording starts.**
   - Today `_accountedRuns.Clear()` (`SessionController.cs:649`) / `accountedRuns = []` (`SessionController.swift:599`)
     runs whenever a recording starts.
   - The double count happens like this:
     1. Esc during processing: `Cancel` counts run R.
     2. The user starts a new recording before R's processing has reached its own `Account`. That processing is still
        winding down a cancelled insert, paste or stream.
     3. The set is cleared, and R's late `Account` counts R a second time on `usage.json`, Home and the spend limit.
   - Record IDs are new for every recording, so nothing needs clearing at recording start. **Change:**
     - delete the clear at recording start, on both platforms;
     - at retry start (`.cs:2063` / `.swift:1856`), replace the full clear with removing only the retried record's ID:
       `_accountedRuns.Remove(saved.Id)` / `accountedRuns.remove(saved.id)`;
     - update the field's doc comment.
   - The set then grows by one short string per dictation per app launch, which doesn't matter.
2. **A retry's pipeline must not speculate.** Feeding the retry in 30-second blocks (my spec) has a side effect.
   - `TranscriptionPipeline.Append` runs `UpdateSpeculation()` after every block (`TranscriptionPipeline.cs:233–246, 525–561`
     / `.swift:274–290, 493–`). Any block that happens to end 0.3 s or more after the last speech starts a speculative tail
     request.
   - The next block brings speech, so `DropSpeculation()` cancels that request again.
   - On an hour-long retry that is dozens of requests started and cancelled. They take semaphore slots from real chunks,
     and when chunks are reused nothing holds them back. Before this change, retry appended once, so this never happened
     partway through a recording.
   - A retry gains nothing from speculation, because `Finish` follows straight away. **Change:**
     - add a `bool speculate = true` / `speculate: Bool = true` parameter to `MakePipeline` / `makePipeline`, giving
       `speculate: !forFile && speculate`;
     - pass `false` from `RunRetry` / `retry`.
   - Chunk boundaries are already independent of how the audio is fed (`Chunker.cs:78–80`), so nothing else changes.
3. **B7 (a gap in my spec): after a failed install, start the backup before a target that may be half-copied.**
   - `Install`'s catch runs `Directory.Delete(target)` outside `Retry`. If that throws (a file locked by the same
     antivirus that broke the copy), the move back never runs.
   - `target` is then left as a partial copy. `CopyDirectory` copies the root files first, so the copy includes
     `OpenTypeless.exe`.
   - `Relaunch` sees that exe and starts the broken copy, while the intact app sits in `target.old`.
   - **Change:** have `Run` note whether `Install` threw. When it did, `Relaunch` tries `target + ".old"` first, if its
     exe exists. After a successful install it keeps today's order, because `.old` then holds the old version.
   - Add a line to the summary comment.

All three must be mirrored on both platforms where both have the code path (fix 3 is Windows only). No new strings.
Update the report's B3, B9 and B7 sections and the Risks list to match. The "second, rarer race" in Risks goes away.

## The deviations and the items not done

| # | What the Worker did differently | Ruling |
|---|---|---|
| 1 | Transcribed files are exempt from the once-per-run guard. | **Accepted.** `FileTranscriber` calls `Account` once per file run, and on Windows off the UI thread. The `!record.IsFile &&` check comes first, so that thread never touches the `HashSet`. |
| 2 | A private `Charge` replaces my suggested `RecordUsage` for work outside the run (`KeepCancelledRecording`, all three branches). | **Accepted.** The spec offered either. `Charge` also stops a retry started meanwhile from having its own accounting skipped. |
| 3 | `PolishLedger` now also gets plain clean-ups and edits, and `Cancel` counts `TakeBilledPolishes()` rather than `TakeDiscardedPolishes()`. | **Accepted, and necessary.** I traced it. With a guard alone, Esc during `Deliver` would make `Cancel` count first without `polished`, and the guard would then skip the continuation's `Account` (`.cs:1264` / Swift equivalent), the one call that has it. That loses money counted today. The normal path still passes only `polished` (the ledger is read only by `Cancel`, `FailRun` and the translation-cancel branch), so nothing is double-counted. |
| 4 | B4 step 1 checks whether the run is still current instead of `IsCancelled`, and adds `FailIfUnfinished` / `failIfUnfinished` after `Process` on both platforms. | **Accepted, and better than my spec.** `ApiException.From` maps every `OperationCanceledException` (an `HttpClient` timeout too) to `Cancelled`, and `Process`'s catch returns on it while the run is current (`.cs:1056`, `.swift` catch). My rule would have kept that stuck state. Esc always cancels the token or the task, so checking currency covers "a cancel is not a failure". I checked every terminal path of `Process`, `PolishAndDeliver`, `EditSelection`, `Deliver` and `DeliverEdit` on both platforms: each ends with `Finish`/`Reset` or returns because the run is no longer current. So `FailIfUnfinished` can't fire on a run that succeeded. |
| 5 | B8 uses `timeZone = .autoupdatingCurrent`, not `.current`. | **Accepted.** The formatter is now a `static let`, and `.current` would freeze the zone at launch. |
| 6 | B9: the record is set to Processing and saved only after the read succeeds. | **Accepted.** A failed read, or Esc during the read, leaves History untouched. Before, it left a stale "processing" entry. |
| — | Not done: the streamed usage of a clean-up still in flight at Esc. | **Accepted.** Spec step 5 allowed it, and it was already uncounted before this change. Carried to round 2. |
| — | Not done: `FailRun` for Paste last dictation's body (it got a logging `catch` instead). | **Accepted.** No run starts there. A `Finish`/`Reset` could break a dictation started in the meantime, and "Failed — retry" would be the wrong message for a paste. |

## Each bug against its root cause

- **B1 ✔.**
  - Core:
    - `Choose`/`choose` skips `IsCommand || IsFile` before looking at the kind;
    - the new last parameters default to false, so every existing caller compiles unchanged;
    - the doc comments are updated.
  - Both controllers pass `IsFile`.
  - `Retry`/`retry` refuse a file right after the state check, with the log line the spec names and no HUD.
  - The fixture has 12 cases (my 10 plus 2). The Worker's mutation test (dropping `|| entry.IsFile` fails 2 tests) shows
    the fixture actually covers the fix.
  - The Swift test finds `testdata/` 4 levels up from `#filePath`, like `LocalizationTests`.
- **B2 ✔.** `OutputText`/`outputText` is used for both `HasText` and the pasted text, on both platforms.
- **B3 ✔, apart from fix 1.**
  - The order is the same on both platforms: count, then save as cancelled; or count, then delete.
  - On macOS the record is a value type, so a skipped `account` copies the cost already stored. That is correct, and
    Windows doesn't need it because the record object is shared.
  - `UsageStore.Record` → `CountIfFinished` adds no words for a cancelled or still-recording record, so counting before
    the delete is safe.
- **B4 ✔.**
  - `Run` and `RunRetry` are fully wrapped.
  - `FailRun`'s steps each have their own `try`, and it ends in `Finish`.
  - It only marks the record failed if the record is still in History, so it won't re-create a deleted entry.
  - It uses the existing string.
  - On macOS `process` is non-throwing (the compiler enforces it), and `failIfUnfinished` covers the one hole that
    remains there.
- **B7 ✔, apart from fix 3.**
  - Kill after 30 s, then 10 s more.
  - If it is still running, nothing is replaced and nothing is started.
  - `Process.Start` appears only inside `Relaunch`'s try.
  - The exit codes are 0, 1, 2 and 3 (3 is new, and nothing reads it).
  - A copy started from `.old` runs with `InstallDirectory = …\X.old`. Its launch `CleanUp` then looks for `X.old.old`,
    which is harmless.
- **B8 ✔.** `en_US_POSIX`, Gregorian, and a static formatter.
- **B9 ✔, apart from fix 2.**
  - The read and decode run off the UI thread, and every exception is caught.
  - The "gone" error resets the session.
  - Blocks of `SampleRate × 30` with a yield and a currency check between them, on both platforms.
  - The 300 ms delay is still first.
  - Moving `_keptInBackground.Remove` to after the read is fine. A background transcription that finishes during the read
    writes its text, and the retry then overwrites it, as before.
- **A3 ✔.** It matches `HedgedPolish.cs:23–27, 118–132`: the loser is cancelled when the other streams first, and its
  usage is estimated from the prompt and its streamed text.
- **Constraints ✔.** No prompt changed, no new string, no UI file, nothing outside the files owned.

## Parity, line by line

The fields, the guard, `Charge`, `TakeBilledPolishes`, the ledger hooks (clean-up, edit), the `Cancel` branches,
`KeepCancelledRecording`'s three branches, `Reset`, the retry structure and `failIfUnfinished` correspond one-to-one.

Two differences, both justified:
- Windows has the exception last resort (`FailRun`). Swift can't throw out of `process`.
- macOS also checks the run is still current *before* the read, because `Task.sleep` swallows cancellation through
  `try?`. Windows gets the same check from `Task.Delay` throwing.

macOS writes the "couldn't read" note for a deleted entry too. That is a log line only.

## Known risks I accept (carried to round 2, not required now)

- **A one-turn window on Esc.**
  - If Esc is handled after the clean-up task completed but before its `await` resumed, that answer's cost is lost. Before
    this change it was counted.
  - Fixing it properly means adding the answer to the ledger when the task completes, rather than when the `await`
    resumes. On macOS that touches how a speculative polish is adopted.
  - It belongs with the `DictationRun` extraction (W7). The exposure is a fraction of a cent per hit.
- **Streamed usage of a clean-up still in flight at Esc.** Not counted, unchanged from before.
- **A slow failure message.** A retry whose recording can't be read shows the working capsule for 300 ms plus the read
  before the error.
- **`WaitForExit`'s general `catch`.** If `Kill` throws for a reason other than `InvalidOperationException`, it returns
  "still running" without checking `HasExited`. That is the safe direction, because nothing gets replaced.

## What CI must confirm (on the revised commit)

**macOS (`macos.yml`):**
1. The app target builds in Swift 5 mode. In particular:
   - `Task.detached(priority:) { () -> [Int16]? in … }.value` inside the `@MainActor` task;
   - `guard let samples, …`;
   - `private static let retryBlockSamples` and `idFormatter`;
   - `if var run = stored ?? record`;
   - the new `makePipeline(speculate:)` parameter.
2. The `TypelessCoreTests` count rises by exactly 2 over the last green macOS run, and
   `ShortcutsTests.lastDictationMatchesSharedCases` and `aTranscribedFileIsNeverPastedOrRetried` appear as passed in the
   log. If the fixture isn't found, the `try` throws and the test fails rather than being skipped.
3. The UI snapshot job is green. The PNGs should be identical to WO-01's run, since no UI file changed.

**Windows (`windows.yml`):**
4. The WinUI app builds. In particular:
   - `Task.Run(() => Wav.DecodeSamples(File.ReadAllBytes(…)))` inferred as `Task<short[]?>`;
   - `samples.AsSpan(start, n)` passed to `Append(ReadOnlySpan<short>)`;
   - definite assignment of `process` in `WaitForExit`;
   - nullable flow for `samples` after the early return;
   - the new `MakePipeline(speculate:)` parameter and the `Relaunch` signature.
5. `dotnet test` on Windows: 525 passed, 6 skipped.
6. The snapshot job is green, with no visual change.

**Both (`quality.yml`):**
7. The `i18n/check.py` job and the prompt SHA check pass, with no string or prompt changes.

Things CI can't test here: the app-layer paths (Esc accounting, `FailRun`, the updater). They have no test harness on
either platform, so I accept them on reading. W7 would make them testable.

## Re-score when accepted

| Dimension | Before | After | Why |
|---|---:|---:|---|
| A1 Reliability | 8.5 | **9.0** | Every confirmed wrong-result, crash and stuck path in the order is closed on both platforms, including the Windows Processing hang and the updater leaving no app. It isn't higher because Esc accounting still has a one-turn window and in-flight streams aren't counted. |
| I2 Tests | 7.0 | 7.0 | Its share of the planned 7.5 is the shared fixture (12 cases, proven by mutation). I'll award the step once WO-01 and WO-08 land, as the scorecard plans. |
| H2 Security | 5.0 | 5.0 | Robustness, not security, as the work order said. |

On acceptance the overall goes from 5.825 to 5.875, which rounds from **5.8** to **5.9**. I will add the row to the
scorecard's history when the verdict becomes ACCEPT.

---

## Revision 1 (commit `4143de4`, merged at `3728125`): ACCEPT-PENDING-CI

I checked each of my three required fixes against the code, not the report.

1. **Esc can't count a run twice: fixed on both platforms.**
   - The clear at recording start is gone.
   - Only three places now touch the set:
     - `Account`'s `Add` / `insert` (`.cs:1835` / `.swift:1655`);
     - the removal of the retried record's own ID at retry start (`.cs:2071` / `.swift:1862`);
     - the declaration.
   - The doc comments say why the set is never emptied.
   - The race is closed. A late `Account` from a cancelled run now always finds its ID.
2. **A retry no longer speculates: fixed on both platforms.**
   - `MakePipeline` / `makePipeline` take `speculate = true`. Both constructions (on-device and provider) pass
     `!forFile && speculate`.
   - Only the retry passes `false` (`.cs:2131` / `.swift:1910`).
   - The other callers are unchanged: recording (`.cs:645` / `.swift:591`) still speculates, and `FileTranscriber`
     (`forFile: true`) still doesn't.
   - **Bonus:** a core test in both suites, `WithoutSpeculationABlockEndingInAPauseSendsNothingAhead`.
     - It mirrors `SpeakingAgainDropsTheSpeculation`, fed in two blocks the way a retry is.
     - It checks that nothing is sent during the pause, then exactly one request carrying all the audio, no speculative
       tail and no announcement.
     - The Worker's mutation check (it fails with `speculate: true`) shows the test is meaningful.
   - **Ruling on the files:** it lives in the `LatencyTests` files, outside the owned list. That is accepted: the change
     is test-only, it sits next to the speculation tests whose mock it shares, and the Swift suite is
     `@Suite(.serialized)` like its neighbours.
3. **The updater starts the backup before a half-copied folder: fixed.**
   - `InstallProgress.MovedAside` is set right after the move to `.old`, and `MovedBack` right after a successful move
     back. The backup goes first only when `MovedAside && !MovedBack`.
   - That covers the case I raised: the catch's `Directory.Delete(target)` throws, `MovedBack` stays false, and `.old`
     is started first.
   - It also covers a move back that failed after its retries.
   - The Worker's narrowing is right and better than my wording. If `Install` throws before moving anything (a stale
     `.old` that couldn't be deleted), `target` is the intact current app and `.old` is older. Starting `.old` first
     there would be wrong.

No regressions found. No strings or prompts changed. The parity is line for line: fixes 1 and 2 are mirrored, and fix 3
is Windows only. Linux: `dotnet test` gives 535 passed, 6 skipped (534 after the WO-03 merge plus the new test).

### What CI must confirm (head `3728125`)

1. macOS builds the app, including the new `makePipeline(…, speculate:)` label and every item in the first round's
   list.
2. macOS `TypelessCoreTests`: **+3** over the last green run before WO-02, and WO-03's own additions come on top. These
   three must appear as passed:
   - `ShortcutsTests.lastDictationMatchesSharedCases`;
   - `ShortcutsTests.aTranscribedFileIsNeverPastedOrRetried`;
   - `PipelineTests.withoutSpeculationABlockEndingInAPauseSendsNothingAhead`.
3. The WinUI app builds (`SessionController.cs`, `UpdateInstaller.cs`), and Windows `dotnet test` gives 535 passed,
   6 skipped.
4. The snapshot jobs are green. WO-02 changes no UI, so any picture change on this head is WO-03's.

When those are green the verdict becomes **ACCEPT**: A1 8.5 → 9.0, and the overall goes from 5.825 to 5.875
(about 5.9).

## Final verdict: ACCEPT (CI for head `3728125`, WO-01 + WO-02 rev1 + WO-03)

Every condition above is met:

1. The macOS build is green on arm64 and x64.
2. The core tests pass on both: "Test run with 490 tests in 55 suites passed". The new tests pass, among them the
   three this review named.
3. The WinUI build and the Windows tests are green on x64 and arm64.
4. The snapshot jobs are green. Every picture change on this head is WO-03's, and `WO-03-review.md` judges those.

Re-score: **A1 8.5 → 9.0**. The weighted overall goes from 5.825 to 5.875, which rounds to 5.9.
