# WO-21 review: Nothing waits on the UI thread

**Verdict: ACCEPT PENDING CI**, with one should-fix that I'd like in the same CI round (finding 1: a one-line
check). Reviewed at `e83d050` (`git diff fdefac7..e83d050`), from the diff and the code around it. There is no
toolchain here, so the compile verdict comes from reading. This order had the round's riskiest concurrency code, and I
found nothing that should fail under the package's settings (`Package.swift`: tools 6.0, `.swiftLanguageMode(.v5)`; .NET
10, nullable on, no warnings-as-errors). The verdict stands only if PR #87's macOS build, `swift test` (with the new
`WriteQueueTests`), the Windows build and `dotnet test` are all green.

Local checks at `e83d050`: `i18n/check.py` (0 problems), `test_design_tokens.py` (19 OK), `scripts/ci` tests (69 OK).
`git diff fdefac7..e83d050 -U0 -- macos/Sources/OpenTypeless/SessionController.swift`: every hunk starts at line 1265
or later (1265, 1270, 1491, 1503, 1510, 1597, 1795, 1797, 1894, 1898, 1901, and 2057, which is WO-19's string). Nothing
is in 150–900. `AudioRecorder.swift`, `Microphones.swift` and `WarmMicrophoneBackoff.swift` aren't in the diff.

## Acceptance, item by item

| # | Item | Result | Evidence |
|---|---|---|---|
| 1 | Both builds and core suites green; `WriteQueue` tests with the same four cases on both | **Tests present and equivalent; CI to confirm** | `macos/Tests/TypelessCoreTests/WriteQueueTests.swift` and `windows/tests/TypelessCore.Tests/WriteQueueTests.cs`, each with these cases: newest bytes win (gated first write, three enqueues, one write of "third"); `cancel` drops what waits under a folder and not under a sibling whose name only starts the same; `flush` writes everything (and leaves no temporary files); a failing write is reported and the queue goes on. Each also has a fifth case, the ledger saved through the queue. Windows' flush case also checks that a missing record folder is made, which matches what each platform's writer did before (finding 3). |
| 2 | Every probe call in `SessionController.swift` awaited; no synchronous probe reachable; budgets unchanged | **Done** | The callers at `:1270` (edit), `:1497` (deliver), `:1521` (`stillFits`), `:1609` (`fitToCursor`), `:1810` (paste last) and `:1921` (undo) all use `await`. The synchronous bodies are now `private` (`readFocusedTarget`, `readTextAroundCursor`, `readIsCursorStill`), and so is `isWebBased`, which had no other caller. The budgets are 0.5 / 0.3 / 0.15 (`FocusProbe.swift:38-40`). `offMain` (`:177-199`) runs the work on one serial `.userInitiated` queue (`:35`), resumes once through a locked `Once`, and gives up at budget + 0.1 s with `.unknown` / nil / false. `false` is the synchronous form's answer for "couldn't tell", and the order's "true" was my slip. The worker was right to keep `false`, which pastes the plain text. On the main actor only `AXIsProcessTrusted`, `IsSecureEventInputEnabled` and `frontmostApplication` remain, all local and cheap. After each await the deliver, paste-last and undo paths re-check that their work is still current. |
| 3 | No History or ledger write outside `WriteQueue`; `delete` cancels first; flushed at quit on both and on `WM_ENDSESSION` | **Done** | macOS `History.swift:183-188` (`AppDataWrites`), `save` enqueues (`:265`), `delete` and pruning cancel before `removeItem`. `UsageStore` uses `ledger.save(to:through:)` ×3. `applicationWillTerminate` does `stopForQuit` → `files.stopForQuit` → `flush` → … → `AppLog.quit()`. Windows `History.cs:241-247`, `:318`, `:331`, `:395`; `UsageStore` ×3; `App.xaml.cs:215` (Quit, after `_settings.Flush()`), `:119` (`ProcessExit`), `TrayIcon.cs:157` (`WM_ENDSESSION`, before `AppLog.Quit`). The remaining direct writes are `PriceStore`'s cache (macOS `UsageStore.swift:135`, Windows `UsageStore.cs:176`): not History or the ledger, and not ordered. The CLI binaries don't use `HistoryStore` or `UsageStore`, so they lose nothing by having no flush. |
| 4 | macOS import off the main actor with Windows' limit | **Done** | `SettingsFile.swift:36` (`20_000_000`, checked on the file's size and again on the data), `:158` (`Task.detached` read and parse, applied back on the main actor). A file that's too big reads as "That isn't an OpenTypeless settings file.", as on Windows (`GeneralPage.cs:344-353`). |
| 5 | StallWatch on both: 250 ms, one line per 10 s, no text, off in snapshots, same format | **Done** | macOS `StallWatch.swift:17-19, 57-82`; Windows `StallWatch.cs`. The pings run every 100 ms, one at a time. A ping counts as a stall when it runs ≥ 250 ms late. At most one line per 10 s, with ", N more since". The pings start 3 s after `start`. macOS skips `--snapshot-ui`; Windows skips `Program.SnapshotDirectory`. Both stop first at quit and at `WM_ENDSESSION`. The line is `main thread blocked N ms` / `UI thread blocked N ms`. Only numbers are logged. |
| 6 | No change in 150–900 or `AudioRecorder` | **Done** | See above. |

**Threading, read closely.**
- **`WriteQueue` on both.** One lock guards `order`, `pending`, `inFlight` and `draining`:
  - A drain is started only when none is running. An enqueue that arrives during a drain's last check is picked up by
    the same loop.
  - `cancel` drops matching paths and waits (≤ 2 s) only for a matching write in flight. The condition is broadcast
    whenever a write ends.
  - `flush` waits for an empty queue with nothing in flight.
  - The worker never calls back into the main or UI thread, so `flush` on the main thread at quit can't deadlock.
  - The Windows writer adds `Flush(flushToDisk: true)` before the rename. That is new and stronger than before, and it
    is bounded by the same 2 s at quit.
- **The probes.** Each probe's timer starts when it is asked for, but its `Budget` starts only when its work runs on the
  serial queue. A late call still finishing there can therefore make the next probe give up at once, with "can't tell".
  That still pastes and leaves the text on the clipboard, and DESIGN.md §Delivery says so. Acceptable.
- **`StallWatch.stop()` on macOS** does `queue.sync` from the main thread. The queue only ever reaches the main thread
  with `async`, so there is no deadlock.

## Findings

1. **Should fix: macOS Undo last insertion doesn't re-check the front app after its awaited read.**
   - What happens: `takeBackInsertion` reads `front` (`SessionController.swift:1916`), then awaits the text read for up
     to 0.4 s (`:1921`), then re-checks only `state` and `lastInsertion` (`:1924`). It then passes the stale `front` to
     `InsertionUndo.check` and presses ⌘Z in whatever is in front now.
   - When it bites: the field can't be read and no key was typed (for example, a click on another app while the read
     waits). Then ⌘Z goes to an app the check never looked at.
   - Windows does it right: it re-reads the foreground window after the await and gives up if it changed
     (`SessionController.Automation.cs:104-105`).
   - Fix: add `NSWorkspace.shared.frontmostApplication?.processIdentifier == front` to the `guard` at `:1924` (same note).
     This was the one way the old synchronous code was safer, and it is also a parity gap.
2. **Note: a stall line after sleep on Windows.**
   - What happens: a ping sent just before the PC suspends runs after resume. If `Stopwatch` (QPC) counts across sleep on
     that machine, the result is a single "UI thread blocked 1800000 ms" line. Whether it does varies with the hardware
     and Windows version, and I can't settle that by reading.
   - macOS's `systemUptime` stops while asleep, so macOS isn't affected.
   - Cheap guard: stop the watch on `PBT_APMSUSPEND` and start it again on resume (`TrayIcon.cs` already sees both), or
     drop readings over 60 s. Not blocking: it only adds a misleading log line.
3. **Note: a missing folder is handled differently.** The Windows writer creates a record's folder if it's gone; macOS'
   `.atomic` write fails, is logged as `[storage] couldn't write session.json`, and the queue goes on. Each platform
   behaves as it did before this order. Since `delete` cancels before removing, the difference only shows if something
   else removes a folder. Leave it.
4. **Note: the paste-last trailing closure is fragile.** `TextInserter.insert(text, restoreClipboard:) { … }` at
   `:1819` (and the edit path at `:1281`) still binds to `shouldPaste`: forward-scan matching takes the first closure parameter, and that is the
   synchronous one. It is correct today, but giving it a label (`shouldPaste:`) would stop a future parameter reorder
   from silently making it `stillFits`.
5. **Note: cancel can block a delete.** `cancel(under:)` can hold `HistoryStore.delete` on the main thread for up to
   2 s when that very record's write is in flight. It's rare, short and the right trade (no resurrected folder).

**Compile risks in the report, checked:**
- The `stillFits` closure is non-escaping, non-`Sendable` and formed on the main actor; it mutates a captured `var`
  across an `await` and is awaited by a `@MainActor` function. There's no isolation crossing, so language mode 5
  accepts it.
- The `@Sendable` work closures capture only `FrontApp` (`Sendable`), `Int`s and `Surroundings` (`@unchecked Sendable`).
- `@MainActor init` on a private `Sendable` struct, called from a `@MainActor` static func: fine.
- `offMain<T: Sendable>` infers `T == Surroundings?` from the return type.
- `NSLock.withLock` (macOS 13+) with implicit `self` in a non-escaping closure: fine. `NSCondition.wait(until:)`: fine.
- `private static var webBasedCache` is now touched off the main thread. That's a warning at most in mode 5, and it is
  touched only on the serial queue.
- `Task.detached` returns the file-private `ImportedPlan` (`@unchecked Sendable`).
- .NET:
  - `Task.Run(Drain)` resolves to the `Action` overload.
  - `Stopwatch.GetElapsedTime(long[, long])` is in .NET 7+; this targets .NET 10.
  - The target-typed `new(onFailure: …)` binds to the constructor's named parameter.
  - `Services.StallWatch` / `Services.AppDataWrites` resolve from `OpenTypeless.UI`.
  - The `ProcessExit` expression lambda discards its `bool`.

I see nothing that should fail to compile.

## What a revision must do

1. Finding 1: re-check the frontmost app after the awaited read in `takeBackInsertion`, and give up with a note if it
   changed, as Windows does.
2. Optional: finding 2 (stop and start StallWatch around sleep on Windows) and finding 4 (label the paste-last closure).

## Scores on acceptance

| Dimension | Weight | Now | On acceptance | Why |
|---|---:|---:|---:|---|
| A1 Core loop reliability | 10 | 9.25 | **9.5** | B5 closed. At delivery no Accessibility call runs on the main thread, where the event tap lives, so a slow app can no longer hold every key on the Mac. The budgets are the same and each path re-checks that it is still current after the wait. |
| I1 Architecture & maintainability | 4 | 6.5 | **6.75** | One tested write path on both platforms instead of four inline writes, with a delete that can't be undone by a late write. |
| I3 Cross-platform parity | 3 | 8.25 (after WO-20) | **8.5 with finding 1 fixed; 8.25 without** | The probes and the import now behave alike on both. The undo front-app re-check is the one place where macOS still does less than Windows. |
| J3 Observability & diagnostics | 3 | 6.5 | **6.75** | A stall is now a line in `app.log` on both, rate-limited and text-free, with failed writes logged by kind. |

Σ +2.5 (A1) + 1.0 (I1) + 0.75 (I3, with finding 1) + 0.75 (J3) = **+5.0** (+4.25 if finding 1 isn't fixed).

---

## Final, by the pictures (CI 48875746168)

*Judge, 2026-12-11. PR #87 at `ab2bac0`.*

**Verdict: ACCEPT.** The condition was green builds and green core suites, and CI run 48875746168 is green on macOS
arm64/x64 and Windows x64/arm64, `swift test` and `dotnet test` included (with `WriteQueueTests`). The should-fix item
landed in `5952c64`: `takeBackInsertion` now also checks that the front app is the same one before ⌘Z
(`SessionController.swift:1925-1926`), as Windows does.

This order has no visual surface. The pictures confirm only what it must not change, and it didn't:
- The capsule's 16 HUD pictures per platform are as in round 3.
- The panel, History and Home render the same data as before the write queue.
- No `--snapshot-ui` picture shows a StallWatch artefact.

The optional notes (stop StallWatch around Windows sleep; label the paste-last closure) carry over to the next round.

**Scores (as reviewed, with finding 1 fixed):**
- A1 9.25 → **9.5**
- I1 6.5 → **6.75**
- J3 6.5 → **6.75**
- I3: this order's probe and import parity is real. The round's I3 is set in the scorecard at 8.25, because the
  pictures show new visual drift; see WO-20's final findings and WO-19's R1.
