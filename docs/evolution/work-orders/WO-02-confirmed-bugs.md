# WO-02: Fix the confirmed bugs (paste last, retry, accounting, stuck session, updater, History IDs)

**Size:** M · **Platforms:** macOS + Windows (core and app) · **Depends on:** nothing · **Parallel with:** WO-01, WO-03

## Goal

Paste last dictation never pastes a transcribed file, and pastes what was actually inserted. Esc never loses the cost
of requests already made. A Windows session can't get stuck in Processing. A failed update never leaves the user with
no app. macOS History IDs are the same in every locale. Retry can't crash the Windows app or freeze either UI on a
long recording.

## Why

- **A1 Reliability (8.5)**, **H2 Security/robustness (5.0)**, **I2 Tests (7.0)**.
- Every item below I verified at file:line myself (`scorecard.md` §Confirmed bugs). Each is a wrong-result or
  crash/stuck bug in the parts users touch daily.

## Spec

### B1 + B2: Paste last dictation (core + both controllers)

**Core (both platforms, identical behaviour):**
- `windows/src/TypelessCore/Shortcuts.cs`: `LastDictation.Entry` gets a new last parameter, `bool IsFile = false`.
- `macos/Sources/TypelessCore/Shortcuts.swift`: `LastDictation.Entry` gets `public var isFile: Bool`, init parameter
  `isFile: Bool = false`, last.
- `Choose` / `choose` skips any entry with `IsFile` / `isFile` (finished or failed) exactly as it skips commands,
  *before* looking at its kind. Update the doc comments: "…and transcribed files (`FileTranscriber` owns those)".

**Shared fixture:** a new file `testdata/last-dictation-cases.json`. It holds a `_comment`, then `cases: [{ name,
entries: [{kind, hasText, hasAudio, isCommand, isFile}], expected }]`, where `expected` is `{"paste": i}`,
`{"retry": i}` or `"nothing"`, and `kind` is one of `inProgress | finished | failed | cancelled`. At least these
10 cases:
1. The newest finished with text → paste 0.
2. The newest finished file, then a finished dictation → paste 1.
3. The newest failed file with audio, then a finished dictation → paste 1.
4. The newest failed dictation with audio → retry 0.
5. The newest failed with no audio, then a finished one → paste 1.
6. A command, then a finished one → paste 1.
7. Cancelled, then in progress, then finished → paste 2.
8. Only files → nothing.
9. Empty → nothing.
10. Finished with no text, then a failed one with audio → retry 1.

Read it from the existing `ShortcutsTests.cs` and `ShortcutsTests.swift`; find the files with
`grep -rl LastDictation windows/tests macos/Tests`. Use the same helper the other fixture tests use to locate
`testdata/`. Keep the existing per-platform cases.

**Controllers:**
- `windows/src/OpenTypeless/Session/SessionController.cs`, `PasteLast` (about line 1841):
  - the entry gets `IsFile: r.IsFile`;
  - `HasText` is computed from `r.OutputText` (not `FinalText`);
  - the pasted text is `records[paste.Index].OutputText`.
- `macos/Sources/OpenTypeless/SessionController.swift`, `pasteLast` (about line 1688): the same, with
  `isFile: $0.isFile`, `outputText`.
- Both `Retry` / `retry`: as the first guard after the state check, a file returns with a log note
  (`Note("retry → a transcribed file: left to FileTranscriber")` / `note(...)`) and no HUD. No UI path should get
  there any more; this is defence in depth.

### B3: Count every request, whatever ends the run (both controllers)

1. **One `Account` per run.** Add a private set of the record IDs accounted in the current run:
   `HashSet<string> _accountedRuns` / `Set<String>`. Clear it when a new run starts (recording start, retry start).
   `Account(...)` returns immediately if the record's ID is already in it, and inserts it otherwise.
2. **`Cancel` / `cancel` while processing** (the `else if _record is { } record` branch): before `Reset()`, if
   `_pipeline` exists, call
   `Account(record, pipeline, null, TakeDiscardedPolishes(), _contextSent)` / the Swift equivalent. That covers the
   speech-to-text requests already answered and the clean-ups started ahead of time and dropped. It must run *before*
   the record is saved with status `Cancelled`, so the record keeps its cost.
3. **Cancel while recording** deletes the record. The requests the pipeline already made (chunks transcribed while
   speaking, a speculative tail) were still billed, so their usage must reach the usage ledger (`usage.json`) even
   though the History record is gone.
   - Read how `Account` writes the ledger.
   - If it needs a live record, pass the record before deleting it, or split out a `RecordUsage(pipeline,
     discarded)` that writes only the ledger.
   - The same applies to the "deleted meanwhile" branch of `KeepCancelledRecording` (`.cs` about line 559, Swift
     about 514).
4. **`_discardedPolishes.Clear()`** at the next recording start (`.cs:631`, Swift about 586) stays. It is now safe,
   because the cancel accounted them first.
5. **Streamed clean-up usage on cancel.** If the clean-up's streamed usage is reachable at cancel time (a
   `PolishLedger` is already passed for translations), pass it for plain clean-ups too and include it. If that turns
   out to need more than about 30 lines per platform, leave it and say so in the report: steps 1–4 are the
   requirement.
6. Mirror every change on both platforms and keep the order of operations the same.

### B4: No stuck Processing on Windows

In `SessionController.cs`:
- Wrap the whole body of `FinishRecording`'s local `Run()` (about line 900) and `Retry`'s `RunRetry()` (about line 1965)
  in `try { … } catch (Exception error) { FailRun(record, error); }`.
- Do the same for the async body behind "Paste last dictation", if it is fire-and-forget too.

Add `private void FailRun(DictationRecord? record, Exception error)`:
1. If `ApiException.From(error).IsCancelled` → return (a cancel is not a failure).
2. Log with `AppLog.Debug("session", "run failed: " + error)` and `Note(...)`.
3. If the record is still in History: `Status = Failed`, `Error = error.Message`, `_history.Update(record)`, each in
   its own try/catch so a failing save can't stop step 4.
4. `LastError = error.Message`.
5. `Finish(new HudPhase.Error(L("转写失败，可在托盘菜单重试", "Failed — retry from the tray menu")), 4)`. That is an
   existing string: no new translation.

`Finish` → `Reset()` must always run, so `State` returns to Idle. macOS: Swift's `Task {}` has no unobserved-exception
crash. Check that the equivalent Swift paths can't leave `state == .processing` after a thrown error inside
`process`. If one can, apply the same pattern; otherwise write "not applicable" with the reason in the report.

### B7: The Windows updater always leaves a running app

In `windows/src/OpenTypeless/Services/UpdateInstaller.cs`:
- **`WaitForExit` fails (30 s).** Try `process.Kill()`, then wait 10 s more. If it is still running, return 1 and start
  nothing: the old app is still up, so the user still has one.
- **Relaunch.** Pick the folder to start from:
  1. `target` if `target\OpenTypeless.exe` exists;
  2. otherwise `target + ".old"` if its exe exists (the backup the restore couldn't move back);
  3. otherwise none.

  Wrap `Process.Start` in `try/catch(Exception)` with an `AppLog.Debug` line. Return 0 if a process started, 3 if
  none could be started.

### B8: macOS History IDs in every locale

In `macos/Sources/OpenTypeless/History.swift:207-209`, the formatter gets:
- `locale = Locale(identifier: "en_US_POSIX")`;
- `calendar = Calendar(identifier: .gregorian)`;
- `timeZone = .current`. Local time, as today; Windows uses `DateTimeOffset.Now` with the invariant culture.

Make the formatter a `static let`.

### B9: Retry reads and decodes the recording off the UI thread, and can't crash

**Windows `Retry` (about line 1902):**
- Keep the synchronous guards (state, `IsCommand`, `IsFile`, setup issue).
- Move `File.ReadAllBytes` + `Wav.DecodeSamples` into `RunRetry` as `await Task.Run(...)`, catching **every**
  exception. A failure shows the existing "The recording for this entry is gone" error and resets the session.
- Feed the samples to `pipeline.Append` in blocks of 30 s (16 kHz × 30) with `await Task.Yield()` between blocks, so a
  60-minute recording doesn't block the UI thread in one call.
- The 300 ms "let the menu close" delay stays first.

**macOS `retry` (about line 1764):** the same restructuring:
- read and decode with `Task.detached { try? Data(contentsOf:) … WAV.decodeSamples }` and `await` it;
- the error path is unchanged;
- append in 30 s blocks with `await Task.yield()` between them.

### A3: Docs drift

In `docs/DESIGN.md` §Home page and usage accounting, the sentence that says the hedge's losing request "isn't counted"
(line 252) changes to say it is counted with estimated usage, as `HedgedPolish` does. One sentence.

## Constraints

- `Prompts.swift` / `Prompts.cs` untouched.
- No new user-facing strings (reuse the existing ones named above). If you truly need one, add all eight translations
  and run `python3 i18n/check.py`.
- Behaviour must be identical on both platforms wherever both have the code path.
- Don't touch UI files (`HUD.swift`, `HudWindow.cs`, pages).

## Acceptance criteria

1. `dotnet test windows/tests/TypelessCore.Tests` passes with **more than 523** tests, including every case in
   `testdata/last-dictation-cases.json`.
2. `python3 i18n/check.py` reports 0 problems.
3. CI is green on macOS (the Swift tests read the same fixture) and Windows.
4. Grep and read checks:
   - `PasteLast` / `pasteLast` use `OutputText` / `outputText` for both `HasText` and the pasted text;
   - `IsFile` / `isFile` is passed to `LastDictation.Entry` on both platforms;
   - `Cancel` / `cancel` calls `Account` in the processing branch;
   - `Account` is idempotent per run;
   - `FailRun` exists and wraps `Run` and `RunRetry`;
   - `UpdateInstaller` never calls `Process.Start` outside a try, and has the `.old` fallback;
   - the History formatter has `en_US_POSIX`;
   - no `File.ReadAllBytes` of a recording on the UI thread in `Retry`.
5. The report gives, for each bug, the exact lines changed on each platform and what was intentionally *not* done,
   with the reason.

## Expected score change

- A1 8.5 → 9.0
- I2 7.0 → 7.5 (a new shared fixture)
- H2 5.0 → 5.0 (robustness, not security)

## Files owned

- `windows/src/TypelessCore/Shortcuts.cs`
- `macos/Sources/TypelessCore/Shortcuts.swift`
- `testdata/last-dictation-cases.json` (new)
- the `ShortcutsTests` files on both platforms
- `windows/src/OpenTypeless/Session/SessionController.cs`
- `macos/Sources/OpenTypeless/SessionController.swift`
- `macos/Sources/OpenTypeless/History.swift`
- `windows/src/OpenTypeless/Services/UpdateInstaller.cs`
- `docs/DESIGN.md` (the A3 sentence only)
