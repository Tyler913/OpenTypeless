# WO-02 report: the confirmed bugs (B1–B4, B7–B9, A3)

*Worker, 2026-12-02. Branch `worktree-agent-a196192eb508f0f5d`, based on `claude/sleepy-hawking-y2phfy` (739b57f).*

## Summary

Every bug in the work order is fixed on both platforms where both have the code path, with the same order of
operations. Paste last dictation now skips transcribed files and pastes what was inserted (`OutputText`), decided by a
core function both suites test against one new shared fixture (12 cases). Esc counts every request already made, once
per run. A Windows run can't leave the session stuck in Processing. A retry reads and decodes its recording off the UI
thread, can't crash on an unreadable file, and feeds the pipeline in 30-second blocks. The Windows updater always leaves a
running app. macOS History IDs are ASCII Gregorian in every locale. DESIGN's hedge sentence matches the code.

No prompt changed, no new user-facing string, no UI file touched, nothing outside "Files owned".

## Changes, file by file

| File | What | Why |
|---|---|---|
| `windows/src/TypelessCore/Shortcuts.cs` | `LastDictation.Entry` gets a last parameter `bool IsFile = false` (l.126–131); `Choose` skips `IsCommand \|\| IsFile` before looking at the kind (l.153); doc comments updated. | B1 |
| `macos/Sources/TypelessCore/Shortcuts.swift` | `Entry.isFile`, init parameter `isFile: Bool = false` last (l.120–131); `choose` iterates `where !entry.isCommand && !entry.isFile` (l.146); doc comments. | B1 |
| `testdata/last-dictation-cases.json` (new) | `_comment` + 12 cases: the 10 the work order lists, plus "an older failure doesn't stand in the way of a newer dictation" and "a failed edit of a selection is never retried". | Shared fixture |
| `windows/tests/TypelessCore.Tests/ShortcutsTests.cs` | `LastDictationMatchesSharedCases` reads the fixture with the same `[CallerFilePath]` helper as the other fixture tests and asserts every case (with the case name in the message); `ATranscribedFileIsNeverPastedOrRetried`. Existing per-platform cases kept. | Tests |
| `macos/Tests/TypelessCoreTests/ShortcutsTests.swift` | The same two tests in swift-testing, fixture located with the `#filePath` helper the other suites use. | Tests |
| `windows/src/OpenTypeless/Session/SessionController.cs` | B1, B2, B3, B4, B9 (details below). | |
| `macos/Sources/OpenTypeless/SessionController.swift` | B1, B2, B3, B9, and the one B4 safeguard that applies on macOS (details below). | |
| `macos/Sources/OpenTypeless/History.swift` | `private static let idFormatter` with `en_US_POSIX`, `.gregorian`, `.autoupdatingCurrent` (l.206–216); `create()` uses it (l.219). | B8 |
| `windows/src/OpenTypeless/Services/UpdateInstaller.cs` | `WaitForExit` kills after 30 s and waits 10 s more (l.85–121); `Relaunch` tries `target`, then `target.old` (the backup first after an install that failed with the old folder moved aside and not put back, see Revision 1), each `Process.Start` in a try/catch with an `AppLog` line; `Run` returns 0 / 1 / 3. | B7 |
| `docs/DESIGN.md` | One sentence in §Home page and usage accounting, Cost (l.252). | A3 |

## The bugs

### B1: Paste last dictation picked a transcribed file

- **Root cause.** `LastDictation.Entry` had no notion of a file, so the newest History record won even when it was a
  file: a finished one was pasted whole, a failed one re-sent through the dictation pipeline. `Retry` had no file guard.
- **Fix.**
  - Core, both platforms: `IsFile` / `isFile`, skipped in `Choose` / `choose` exactly like commands.
  - Controllers pass it:
    - `SessionController.cs:1971` `IsFile: r.IsFile`;
    - `SessionController.swift:1765` `isFile: $0.isFile`.
  - `Retry` / `retry` now start with a file guard after the state check, with the log note and no HUD:
    - `SessionController.cs:2033–2041`;
    - `SessionController.swift:1830–1837`.
- **Proof.** `LastDictationMatchesSharedCases` (C# and Swift), cases 2, 3 and 8, and `ATranscribedFileIsNeverPastedOrRetried`.
  I reverted the skip in `Shortcuts.cs` and ran the suite. The fixture test failed with
  `a finished file is passed over for the dictation before it: expected Paste { Index = 1 }, got Paste { Index = 0 }`,
  and so did the second test. With the skip restored, both pass.

### B2: Paste last pasted `FinalText`, losing snippet expansions

- **Root cause.** `PasteLast` computed `HasText` and the pasted text from `FinalText`. Every other surface (Home, the
  panel, History's Copy) uses `OutputText = InsertedText ?? FinalText`.
- **Fix.** Both `HasText` and the pasted text use `OutputText` / `outputText`:
  - `SessionController.cs:1967` and `1980`;
  - `SessionController.swift:1761` and `1776`.
- **Proof.** Grep and read only. `OutputText` is a property of the app-layer `DictationRecord`, which the core test
  projects can't reference. The fixture's `hasText` is documented as "the text that was inserted (outputText)".

### B3: Esc lost the cost of requests already made

- **Root cause.**
  - `Cancel` / `cancel` never called `Account`.
  - The processing continuation then saw `!IsCurrent` and returned before accounting.
  - Cancel while recording deleted the record with no accounting.
  - `KeepCancelledRecording`'s "deleted meanwhile" branch returned before accounting.
- **Fix (both platforms, same order).**
  1. **Once per run.** `_accountedRuns: HashSet<string>` / `accountedRuns: Set<String>`.
     - Declared at `.cs:170` / `.swift:166`.
     - Never emptied (Revision 1): a recording's record ID is new, and retry start removes only the retried record's
       ID (`_accountedRuns.Remove(saved.Id)` / `accountedRuns.remove(saved.id)`).
     - `Account` / `account` returns at once if the record's ID is already in the set (`.cs:1829` / `.swift:1651`),
       after noting the context.
     - Transcribed files are exempt: `FileTranscriber` (not owned by this order) calls `Account` once per file run, off
       the UI thread on Windows, and a second retry of the same file with no dictation in between must still count.
  2. **The unguarded body.** It moves into a private `Charge` / `charge` (`.cs:1842` / `.swift:1663`).
     `KeepCancelledRecording` uses it in all three branches (`.cs:567,573,580` / `.swift:518,523,530`) because its
     background work runs outside the run under way. Through the guarded `Account`, a retry of the same record started
     meanwhile would have had its own accounting skipped.
  3. **The run's ledger.** `_polishLedger` / `polishLedger` holds the run's clean-up, translation or edit answers as
     they come in.
     - It is the existing translation `PolishLedger`, now also given plain clean-ups (`ledger.Add(outcome)`,
       `.cs:1191` / `.swift:1087`) and edits (`.cs:1286,1314` / `.swift:1171,1195`).
     - It is cleared in `Reset` (`.cs:2244` / `.swift:2003`).
     - `TakeBilledPolishes()` (`.cs:1562` / `.swift:1435`) returns the discarded clean-ups done ahead of time plus that
       ledger.
  4. **Cancel while processing.** It calls `Account(record, pipeline, null, TakeBilledPolishes(), _contextSent)` before
     the record is saved as `Cancelled` (`.cs:2175` / `.swift:1947`). The record keeps its cost.
  5. **Cancel while recording.** It calls the same `Account` before `_history.Delete` (`.cs:2157` / `.swift:1932`), so the
     cost reaches `usage.json` even though the entry goes.
  6. **"Deleted meanwhile" in `KeepCancelledRecording`.** It charges before returning (`.cs:570–575` / `.swift:521–525`).
  7. **`_discardedPolishes.Clear()` at recording start** stays, with a comment saying why it is now safe.
- **Why the ledger is needed, not only the guard.** With a guard alone, Esc during delivery would have *lost* money that
  is counted today. `Cancel` would count first without the finished clean-up (`polished`, a local of `PolishAndDeliver`),
  and the guard would then skip the continuation's `Account`, which has it. Recording the clean-up answer in the run's
  ledger lets `Cancel` count it. The same holds for a translation set aside (already in the ledger) and for an edit.
- **Swift-specific.** `DictationRecord` is a struct on macOS, so the continuation saves its own copy after `cancel` saved
  its copy. When the guard skips, `account` copies the cost from the stored record (`.swift:1654–1655`), or the
  continuation's `history.update` would overwrite the cost `cancel` saved. Windows shares one record object between
  `_record` and the continuation, so the cost is already on it.
- **Step 5 of the spec (streamed usage).**
  - Done for answers that came back: plain clean-up and edit results now go through the ledger.
  - **Not done:** the streamed usage of a clean-up still in flight when Esc lands. The ledger only holds finished
    answers, and an estimate of a cancelled stream would mean changing core polish code (what `HedgedPolish` does with
    `EstimatedPolishUsage`), which is well beyond 30 lines per platform and outside this order's files.
- **Proof.** Read checks only. This is app-layer code with no test harness on either platform; W7's `DictationRun`
  extraction would make it testable.

### B4: a Windows session could stay in Processing

- **Root cause.** `_ = Run()` and `_ = RunRetry()` were fire-and-forget. An exception before `Process`'s try (for
  example `StopCapture`, `PlaySound`) or inside one of its catch blocks (`Account`, `_history.Update`) faulted an
  unobserved task, and `Reset()` never ran.
- **Fix.**
  - `Run` (`.cs:916–938`) and `RunRetry` (`.cs:2072–2140`) are wrapped in
    `try { … } catch (Exception error) { FailRun(record, error, generation, processing.Token); }`.
  - `FailRun` (`.cs:958–996`) works through these steps:
    1. Logs `AppLog.Debug("session", "run failed: " + error)`. That is what `Note` writes, so it is one line, not two.
    2. Returns if the run is no longer current. Esc cancels the run's token, so this covers "a cancel is not a failure".
       It also stops `FailRun` from resetting a newer dictation that started meanwhile.
    3. Stops capture if it is still on, in its own try.
    4. Counts the run, guarded, in its own try.
    5. Marks the record `Failed` with `Error = error.Message` and saves it, only if it is still in History
       (`HistoryStore.Update` would otherwise re-create a deleted entry), in its own try.
    6. Sets `LastError`.
    7. Calls `Finish(Error("Failed — retry from the tray menu"), 4)`. This is an existing string.
  - `FailIfUnfinished` (`.cs:946–950`) runs after `Process` returns. Every path through `Process` ends the run (`Finish`
    or `Reset`, which bump the generation) or finds it cancelled. A run still current at that point would sit in
    Processing for good. That happens today when a "cancelled" error reaches `Process`'s catch while the user didn't
    press Esc: `ApiException.From` maps every `OperationCanceledException`, an `HttpClient` timeout included, to
    `Cancelled`. Such a run now goes through `FailRun`.
- **Deviation from step 1 of the spec.** The spec says "if `IsCancelled` → return". Implemented that way, a
  cancelled-classified error while the run is still current (a timeout, not Esc) would return and leave the very stuck
  state B4 is about. The current-ness check does what the spec intends for a real cancel, because Esc always cancels the
  token.
- **"Paste last dictation"'s fire-and-forget body** (`.cs:1945–1950`).
  - Changed: it gets a `catch` that logs.
  - Not changed: it does not call `FailRun`. No dictation run is started there, so there's no Processing state to undo.
    `EndPasteLast` already runs in `finally`, and a `Retry` it starts has its own last resort. A `Finish`/`Reset` from
    there could break a new dictation the user started meanwhile, and the capsule's "Failed — retry" text would be wrong
    for a paste.
- **macOS.** `process` and everything it calls are non-throwing. Every `try` is inside do/catch or `try?`, and Swift
  can't propagate an error out of a non-throwing function, so the exception path is **not applicable**. The macOS
  equivalent of the "still current after `process`" hole does exist: `catch` returns on `.cancelled` while current. So
  `failIfUnfinished` (`.swift:874–891`), the same steps as Windows' `FailRun`, runs after `process` in both
  `finishRecording`'s task (`.swift:863`) and `retry`'s (`.swift:1917`). It uses the existing "Failed — retry from the
  menu bar" string.
- **Proof.** Read checks only. Not testable on Linux.

### B7: the Windows updater could leave the user with no app

- **Root cause.**
  - `if (!WaitForExit(pid)) return 1;` started nothing.
  - After 20 failed restore attempts, `Process.Start(target\OpenTypeless.exe)` threw outside any try on a folder that
    was gone, leaving only `.old`.
- **Fix.**
  - `WaitForExit` waits 30 s, then `Kill()`s and waits 10 s more. If the process is still running, `Run` returns 1 and
    starts nothing, so the old app is still up.
  - `Relaunch` tries `target`, then `target + ".old"`, each only if its exe exists, with `Process.Start` in
    `try/catch(Exception)` and an `AppLog.Debug("update", …)` line. After an install that failed with the old folder
    moved aside and never moved back, it tries `.old` first (Revision 1).
  - `Run` returns 0 when a copy started and 3 when none could. `Process.Start` now appears only inside that try
    (`UpdateInstaller.cs:57`).
- **Proof.** Read checks only. WinUI app code, and it needs a real process to test.

### B8: macOS History IDs depended on the locale

- **Root cause.** The fixed-format `DateFormatter` used the user's locale and calendar (QA1480): Buddhist years,
  Arabic-Indic digits.
- **Fix.** A `static let` formatter with `en_US_POSIX`, `.gregorian` and `timeZone = .autoupdatingCurrent`.
  - The spec says `.current`. Because the formatter is now made once, `.current` would freeze the zone at launch. The
    old code made a new formatter per record and so followed zone changes, and `.autoupdatingCurrent` keeps that: local
    time, as today and as Windows does with `DateTimeOffset.Now`.
- **Proof.** Read check. `History.swift` is in the app target, which has no tests.

### B9: Retry read and decoded on the UI thread and could crash

- **Root cause (Windows).**
  - `File.ReadAllBytes` of up to about 115 MB ran on the UI thread, inside a click handler, and only `IOException` was
    caught.
  - `pipeline.Append(samples)` chunked the whole recording in one call.
  - macOS read synchronously on the main actor.
- **Fix (both platforms, same structure).**
  - **What stays synchronous:**
    - the guards: state, `IsFile`, `IsCommand`, setup, and `HasAudio`, which is a cheap `File.Exists` and keeps today's
      no-audio behaviour;
    - then the run's settings, `_session.Retrying`, and the "working" HUD.
  - **`RunRetry` (`.cs:2072–2140`) / `retry`'s task (`.swift:1862–1918`):**
    1. The 300 ms delay first.
    2. Read and decode with `await Task.Run(…)` catching **every** exception (`.cs:2083–2092`), or
       `await Task.detached { try? Data(contentsOf:) … WAV.decodeSamples }.value` (`.swift:1871–1874`).
    3. If the run is no longer current, return.
    4. On failure, or if the entry was deleted meanwhile: `Finish(Error("The recording for this entry is gone"), 3)`,
       which resets the session.
    5. Otherwise the record is set up and saved as before.
    6. Samples are appended in blocks of `AudioFormat.SampleRate * 30`, with `await Task.Yield()` / `await Task.yield()`
       and a current-ness check between blocks (`.cs:2124–2133`, `.swift:1904–1914`).
    7. Then `Process`.
  - **Order changed on purpose.** The record is set to Processing and saved only *after* the read succeeds. If the read
    fails, or Esc lands during the read, History is left exactly as it was. Before, a failed read after the state change
    would have left a "processing" entry.
- **Proof.** Read checks only.

### A3: docs drift

`DESIGN.md:252` now says the losing request of a hedged clean-up is cancelled once the other wins, and is counted, with
its usage estimated from the prompt and the text it had sent. That is what `HedgedPolish` does
(`HedgedPolish.cs:23–27,125–132`). One sentence, nothing else in DESIGN.md.

## Acceptance criteria

1. **Met.** `dotnet test windows/tests/TypelessCore.Tests`: **525 passed**, 6 skipped (baseline 523). The fixture test
   runs every case in `testdata/last-dictation-cases.json`. It is one `[Fact]` looping over the cases with the case name
   in each assertion, as the other fixture tests do.
2. **Met.** `python3 i18n/check.py`: 669 strings, 0 problems. No string was added.
3. **Only CI can tell.** CI on macOS (the Swift tests read the same fixture) and Windows.
4. **Grep checks:**
   - `PasteLast` / `pasteLast` use `OutputText` / `outputText` for `HasText` and the text. ✔
   - `IsFile` / `isFile` is passed to `LastDictation.Entry` on both platforms. ✔
   - `Cancel` / `cancel` calls `Account` in the processing branch. ✔
   - `Account` is idempotent per run. ✔ (files exempt, explained above)
   - `FailRun` exists and wraps `Run` and `RunRetry`. ✔
   - `UpdateInstaller` calls `Process.Start` only inside a try, and has the `.old` fallback. ✔
   - The History formatter has `en_US_POSIX`. ✔
   - `Retry` does no `File.ReadAllBytes` on the UI thread. ✔
5. **Met.** The lines and what was deliberately not done are given per bug above. In short, not done:
   - streamed usage of an in-flight clean-up on Esc;
   - `FailRun` for paste-last's body;
   - accounting on quit (`StopForQuit` leaves the run for the next launch, unchanged);
   - the accidental-tap path (under 0.3 s, nothing sent).

## Test results (this container)

```
dotnet test windows/tests/TypelessCore.Tests --nologo
  Passed!  - Failed: 0, Passed: 525, Skipped: 6, Total: 531
python3 i18n/check.py
  669 strings, 7 languages, 0 problems
python3 -m unittest discover -s scripts/ci -p 'test_*.py'
  Ran 33 tests ... OK
git diff -- Prompts.swift Prompts.cs     -> empty (prompts unchanged)
Roslyn syntax parse of the two changed WinUI files (SessionController.cs, UpdateInstaller.cs) -> no diagnostics
Mutation check: removing "|| entry.IsFile" from Choose -> 2 ShortcutsTests fail; restored -> pass
```

## What only CI can verify

- The Swift build. Swift 5 language mode (`Package.swift`), so this isn't strict-concurrency Swift 6. Points to watch:
  - `Task.detached { … }.value` returning `[Int16]?`;
  - `private static let` formatter and block size on `@MainActor` classes;
  - `guard let samples` shorthand;
  - `#require` with a comment.
- The Swift tests `lastDictationMatchesSharedCases` and `aTranscribedFileIsNeverPastedOrRetried`.
- The WinUI build. Semantics beyond syntax: the `Task.Run` overload returning `short[]?`, `Span` to `ReadOnlySpan`, the
  definite assignment in `WaitForExit`.

## Risks

- **A narrow race on Esc.** On both platforms the run's ledger is filled when the clean-up's `await` resumes on the UI
  thread. If Esc is handled after the clean-up task completed but before that continuation runs, `Cancel` counts
  without it and the continuation's `Account` is then skipped. That one answer's cost is lost. Today the continuation
  would have counted it. It is a window of one UI-thread turn, and translations are not affected (they add to the
  ledger on completion).
- **Retry timing.** Retry now marks the record "processing" in History about 300 ms later than before (after the
  read), and a retry whose recording can't be read shows the working capsule briefly before the error.
- **Chunking assumption.** 30-second blocks rely on `TranscriptionPipeline.Append` cutting chunks the same way however
  the samples are fed. The Judge confirmed this (`Chunker.cs:78–80`), and the existing block-size chunker test pins it.
  Since Revision 1, a retry's pipeline doesn't speculate, so its blocks start no tail requests either.
- **The kill in the updater.** `WaitForExit` kills a copy that hasn't exited within 30 s. That copy is hung by then,
  since it launched the installer and is quitting.

## Expected score effect

- **A1 Reliability:** 8.5 → 9.0. Every confirmed wrong-result, crash and stuck path in the order is closed on both
  platforms.
- **I2 Tests:** 7.0 → 7.5, from a new shared fixture read by both suites. Most of this order is app-layer code that
  still has no harness (W7).
- **H2:** unchanged (5.0).

## Revision 1

*After `reviews/WO-02-review.md` (REVISE). The branch is fast-forwarded to `claude/sleepy-hawking-y2phfy` at d1f849f,
which includes WO-01, WO-03 and the review.*

### 1. Esc could count the same run twice

- **The defect.** The run set was emptied at every recording start. A run cancelled by Esc whose processing reached its
  own `Account` only after the next recording had started was counted a second time.
- **The fix, on both platforms.**
  - The clear at recording start is gone (it was next to `_discardedPolishes.Clear()` / `discardedPolishes = []`).
  - Retry start removes only the retried record's ID:
    - `_accountedRuns.Remove(saved.Id)` (`SessionController.cs:2071`);
    - `accountedRuns.remove(saved.id)` (`SessionController.swift:1862`).
  - The field's doc comment now says the set is never emptied, and why.
- **What's left.** `.Add` / `.insert` in `Account` (`.cs:1835`, `.swift:1655`) and these two removals are the only
  places that touch the set. The set grows by one short ID per dictation for as long as the app runs.
- **Tested.** Read check only. This is app-layer code with no harness. The "second, rarer race" is gone from Risks.

### 2. A retry's pipeline no longer speculates

- **The defect.** Feeding a retry in 30-second blocks ran `UpdateSpeculation()` after each block. Any block that ended
  in a pause started a speculative tail request, which the next block then cancelled.
- **The fix, on both platforms.**
  - `MakePipeline` gets `bool speculate = true` (`SessionController.cs:796`), and `makePipeline` gets
    `speculate: Bool = true` (`SessionController.swift:739`). Both pipeline constructions in each (on-device and
    provider) now pass `speculate: !forFile && speculate`.
  - The doc comments say why a retry turns it off.
  - The retry passes `speculate: false` (`.cs:2131`, `.swift:1910`).
  - Recording and file transcription keep their behaviour: recording still speculates, and a file still doesn't.
- **Tested in the core, both suites.** The new test is `WithoutSpeculationABlockEndingInAPauseSendsNothingAhead`
  (`windows/tests/TypelessCore.Tests/LatencyTests.cs:243`) / `withoutSpeculationABlockEndingInAPauseSendsNothingAhead`
  (`macos/Tests/TypelessCoreTests/LatencyTests.swift:208`).
  - It is the mirror of `SpeakingAgainDropsTheSpeculation` with `speculate: false`, fed like a retry: one block of 2 s
    of speech and 0.5 s of pause, a 700 ms wait, then a block of 1 s of speech.
  - It checks that no request was sent during the wait, and no speculation was announced.
  - It also checks that exactly one request went out, carrying all the speech, and that `TailWasSpeculative` is false.
  - **Mutation check.** With `speculate: true` in that test, it fails (`Assert.Empty() Failure: Collection was not
    empty`). Restored, it passes.
  - The test files are outside this order's file list. The review asked for a core test where feasible, and the speculation
    tests live in `LatencyTests`, which shares `MockOpenRouter` with them.
  - For CI: the macOS `TypelessCoreTests` count now rises by 3, not 2. They are the two `ShortcutsTests` plus this one.

### 3. Updater: start the backup before a half-copied install folder

- **The defect.** When the copy failed and `Install`'s clean-up (`Directory.Delete(target)`) threw, the move back never
  ran. `target` could then be a partial copy that already has `OpenTypeless.exe`, and `Relaunch` started that copy
  rather than the intact one in `target.old`.
- **The fix, Windows only** (macOS has no installer). In `UpdateInstaller.cs`:
  - `Install` records its progress in a small `InstallProgress` (`l.53–60`): `MovedAside` is set right after the move
    to `.old` (`l.146`), and `MovedBack` right after a successful move back (`l.161`).
  - When `Install` throws, `Run` sets `backupFirst = MovedAside && !MovedBack` (`l.47`).
  - `Relaunch(target, backupFirst)` (`l.66–69`) then tries `target.old` first, if its exe exists.
  - After a successful install, or a failed one that put the old folder back or never moved it, the order stays
    `target`, then `.old`.
  - The class summary has one more sentence.
- **Why the condition is narrower than "`Install` threw".**
  - If `Install` failed before moving anything (for example, deleting a stale `.old` left by an earlier update threw),
    `target` holds the intact current app and `.old` holds an older one.
  - Starting `.old` first there would launch the older version from the wrong folder.
- **Tested.** A Roslyn syntax parse of `UpdateInstaller.cs` and `SessionController.cs` is clean. The paths need real
  processes and folders, and this is WinUI app code, so there is no automated test.

### Checks after the revision

```
dotnet test windows/tests/TypelessCore.Tests --nologo
  Passed! - Failed: 0, Passed: 535, Skipped: 6, Total: 541   (534 after the merge + 1 new)
python3 i18n/check.py                                 670 strings, 7 languages, 0 problems
python3 -m unittest discover -s scripts/ci -p 'test_*.py'   OK
python3 scripts/ci/test_design_tokens.py                    OK
Prompts.swift / Prompts.cs                                  unchanged
```

No new user-facing strings. The changed files are the two `SessionController`s, `UpdateInstaller.cs` and the two
`LatencyTests` files, plus this report.
