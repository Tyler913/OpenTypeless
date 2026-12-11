# WO-21 report: Nothing waits on the UI thread

*Worker, 2026-12-11. Branch `claude/wo-21` from `fdefac7` (round-4 baseline). Commits: `eea8c88` (macOS), `40efbbb`
(Windows), `5b0df46` (DESIGN.md, test helper names), and this report. No Swift or .NET toolchain here: nothing was
compiled; CI builds and tests both.*

## What changed, file by file

### Shared core (both platforms, tested)

**`TypelessCore/WriteQueue.swift`, `TypelessCore/WriteQueue.cs`** (new)

- One serial background worker per queue: a serial `DispatchQueue` (`.utility`) on macOS, one `Task.Run` drain at a
  time on Windows (a `_draining` flag under the lock, so there's never a second drain).
- `enqueue(data, to:)` / `Enqueue(path, bytes)`: the caller encodes the bytes on its own thread; the worker only gets a
  path and bytes, never app state. Paths are keyed by their full path (`standardizedFileURL.path`; `GetFullPath`,
  case-insensitive on Windows). A path already waiting keeps its place in line and gets the new bytes (latest wins).
- `cancel(under:)` / `Cancel(folder)`: drops every waiting write under the folder, then **waits for a write already
  under way there** (bounded, 2 s), so the folder can be removed without a write landing after it. A sibling folder
  whose name merely starts the same (`…AB12` vs `…AB123`) isn't matched.
- `flush()` / `Flush()`: waits until nothing is waiting or in flight, at most 2 s; returns whether it got there.
- Each write is atomic as before: macOS `Data.write(.atomic)` (unchanged behaviour); Windows creates the folder if it's
  gone (what `HistoryStore.Save` always did), writes `<file>.tmp`, flushes it to disk, `File.Move(overwrite: true)`.
- A write that throws goes to `onFailure` (path + error) and the drain goes on.
- Synchronisation: `NSCondition` (macOS) / `Monitor.Wait`/`PulseAll` (Windows); the condition is signalled after every
  write and when the drain ends. No callback runs with the lock held, so no deadlock with the caller.

**`UsageLedger.swift`, `UsageLedger.cs`**: one added method each, `save(to:through:)` / `Save(path, queue)`. The
"unreadable, never save over it" flag is private on Windows and `internal` to the core on macOS, so the ledger has to
decide; the bytes are encoded on the caller's thread. Not in the order's file list, but the only way to route the
ledger through the queue without exposing the flag; no other order touches these files.

**Tests** (`macos/Tests/TypelessCoreTests/WriteQueueTests.swift`, `windows/tests/TypelessCore.Tests/WriteQueueTests.cs`),
the same five cases on both:

1. *Latest wins*: a "gate" write blocks the worker; three enqueues to one path; after the gate opens, exactly one write
   with the third bytes.
2. *Cancel*: behind the gate, a record folder's write is cancelled; it never happens, a sibling folder's does.
3. *Flush writes everything*: the real atomic writer, three files (plus, on Windows, a file in a folder that doesn't
   exist yet); all on disk after `flush`, pending count 0, no temporary file left.
4. *A failing write*: reported once, the next file is written, and a later enqueue still goes through.
5. *The ledger through the queue*: the file holds exactly the ledger's JSON.

### macOS

**`FocusProbe.swift`**: the three probes are `@MainActor … async`:

- `focusedTarget()`, `textAroundCursor(before:after:)`, `isCursorStill(at:)` check `AXIsProcessTrusted()` (and, for the
  text read, secure input and the terminal list) on the main actor as before, capture the front app's bundle ID and URL
  there (`FrontApp`), then run the **unchanged** synchronous bodies (now `private readFocusedTarget(front:)`,
  `readTextAroundCursor`, `readIsCursorStill`) on one serial queue, `OpenTypeless.FocusProbe`, `.userInitiated`.
- Budgets unchanged: `focusBudget 0.5`, `surroundingsBudget 0.3`, `stillBudget 0.15`, each per-call timeout still
  `min(0.2, left)`. The caller is given its answer at **budget + 0.1 s** at the latest, through a resume-once
  continuation (the `SelectedText.offMain` pattern); a later answer is dropped.
- The give-up answers are the synchronous forms' timeout answers: `.unknown`, `nil`, `false`. (The order says "true" for
  `isCursorStill`; today's form returns false when it can't tell, which makes the paste use the plain text, as
  DESIGN.md says. I kept false.)
- `NSWorkspace.shared.frontmostApplication` is no longer read off the main thread; `isWebBased` takes the captured
  `FrontApp`, and its cache is only touched on the probe queue. No synchronous probe is callable from outside.
- `Surroundings` is `@unchecked Sendable` (AXUIElement is thread-safe, as `SelectedText.Element` already assumes);
  `Target` is `Sendable`.

**`TextInserter.swift`**: `insert`'s `stillFits` is `() async -> Bool` and awaited right before ⌘V; the clipboard
dance is unchanged and stays on the main actor (`insert` was already `async`).

**`SessionController.swift`**: only the probe call sites, all after line 1200 (`git diff` hunks start at 1265):

| Call site | Before | After |
|---|---|---|
| `deliverEdit` (~1270) | sync `focusedTarget()` inside the `delivery(...)` arguments | `if sameWindow { editable = await … }`; the existing `isCurrent` guard follows |
| `deliver` (~1497) | sync `focusedTarget()` | awaited; then `guard isCurrent(generation)` (Esc can now come in that wait, and the clipboard branch would otherwise call `finish` over a newer dictation) |
| `fitToCursor` (~1609) | sync `textAroundCursor()` | `async`, awaited from `deliver` |
| `stillFits` (~1521) | sync `isCursorStill` inside the closure | `await` inside the now-async closure |
| Paste last dictation (~1810) | sync `focusedTarget()` in a `guard` | awaited, then `guard pasteLastIsCurrent(id)` before the clipboard/HUD |
| Undo last insertion (~1921) | sync `textAroundCursor` in `takeBackInsertion()` | `takeBackInsertion()` is `async`; after the read, `guard state == .idle, lastInsertion == insertion` |

**Worst-case main-thread time per dictation at delivery**: before ≈ 0.5 + 0.3 + 0.15 = **0.95 s** of synchronous
Accessibility calls on the main thread (the event tap's thread). After: **none**; the main actor only checks
`AXIsProcessTrusted()`, `IsSecureEventInputEnabled()` and the front app (all local, as before) and is free while the
probes run. The wall-clock wait is the same (each probe at most its budget + 0.1 s).

**`History.swift`**: `AppDataWrites.queue` (one `WriteQueue`, failures logged as `[storage] couldn't write
session.json (<domain> <code>)`). `save` encodes on the main thread and enqueues. `delete` and pruning's `.remove`
call `cancel(under: record.folder)` before removing the folder. Loading is unchanged (its "interrupted → failed" saves
are queued like any other).

**`UsageStore.swift`**: the three `ledger.save(to:)` calls go through `AppDataWrites.queue`. (`PriceStore`'s price-list
cache write in the same file is not History or the ledger and was left alone.)

**`SettingsFile.swift`**: `SettingsFile.read(_:)` checks the size (`attributesOfItem`) against `maxImportBytes =
20_000_000`, reads and parses; the section starts the security-scoped access on the main actor, awaits
`Task.detached(priority: .userInitiated)` for the read, stops access, and shows the result / sets `pending` on the main
actor. Too big, unreadable or not a settings file all give the existing "That isn't an OpenTypeless settings file."
— the message Windows gives for a file over the limit (its `null` plan). Apply is unchanged, on the main actor.

**`StallWatch.swift`** (new): a `DispatchSourceTimer` on `OpenTypeless.StallWatch` (utility) every 100 ms, first tick
3 s after `start()`; one ping at a time to `DispatchQueue.main`; the ping measures `systemUptime` from send to run.
≥ 250 ms → `AppLog.info("perf", "main thread blocked N ms")`, at most one line per 10 s, skipped stalls counted into the
next line (`, 3 more since`). State lives only on the watch's queue. `stop()` cancels the timer synchronously.

**`AppDelegate.swift`**: `StallWatch.shared.start()` at the end of `applicationDidFinishLaunching` (snapshots never
create the delegate; `start` also refuses under `--snapshot-ui`). Quit order in `applicationWillTerminate`:
`StallWatch.stop()` → `controller.stopForQuit()` → `files.stopForQuit()` → **`AppDataWrites.queue.flush()`** →
`ScratchpadStore.flush()` → `OutputMute.restoreLeftover()` → `AppLog.quit()`.

### Windows

**`Services/History.cs`**: `AppDataWrites.Queue` (failures logged as `[storage] couldn't write session.json
(<Type> 0x<HResult>)`). `Save` serializes on the UI thread and enqueues; `Delete` and pruning's `Remove` call
`Cancel(record.Folder)` before `Directory.Delete`.

**`Services/UsageStore.cs`**: the three saves go through `AppDataWrites.Queue`.

**`Services/StallWatch.cs`** (new): `System.Threading.Timer` (3 s due, 100 ms period); one ping at a time through the
UI `DispatcherQueue.TryEnqueue`; `Stopwatch.GetElapsedTime(sent)` measured as the ping runs; same threshold, rate,
count and wording with `UI thread`. State under a lock; the UI thread only computes the time and queues the log line.

**`App.xaml.cs`**: `ProcessExit += Flush` and `StallWatch.Start(dispatcher)` in the normal launch path (the snapshot
path returns before both). Quit order: `StallWatch.Stop()` → popover → `StopForQuit` → files → tray → windows →
Scratchpad → `_settings.Flush()` → **`AppDataWrites.Queue.Flush()`** → `AppLog.Quit("quit")` → `Exit()`.

**`UI/TrayIcon.cs`**: the `WM_ENDSESSION` line now stops StallWatch and flushes the queue before `AppLog.Quit`.

### `docs/DESIGN.md`

§Delivery (a paragraph: probes awaited off the UI thread on both, their budgets and give-up answers, the currency check
after each), the Undo last insertion sentence (off the main thread on both, 0.3 s; superseded insertions win),
§Persistence ("Writing": the queue, latest wins, cancel before delete, flush at quit on both, load unchanged),
§Diagnostics ("Stalls": the line, 100 ms / 250 ms / 10 s, start delay, snapshots, quit; the storage failure line).

## How I tested

- `python3 i18n/check.py`: 750 strings, 0 problems (no new strings).
- `python3 scripts/ci/test_design_tokens.py`: 19 tests OK.
- `scripts/ci` unit tests: 67 tests OK.
- Prompts untouched (`Prompts.swift` / `Prompts.cs` not in the diff).
- `git diff fdefac7 -- macos/Sources/OpenTypeless/SessionController.swift`: first hunk at line 1265; nothing in 150–900;
  `AudioRecorder`, `Microphones`, `WarmMicrophoneBackoff`, `Session/SessionController.cs`, every UI page, `HUD`,
  `DesignSystem.*`, snapshot scripts untouched. PR #85's hunks (fetched) are all in lines 154–900: no overlap.
- `grep -n "FocusProbe\.\(focusedTarget\|textAroundCursor\|isCursorStill\)("` in `SessionController.swift`: six hits,
  each preceded by `await`.
- No `write(to:` / `WriteAllBytes` / `ledger.save(to:)` / `Ledger.Save(path)` left in History or UsageStore for those
  files.
- The `WriteQueue` tests are written to run in CI (`swift test`, `dotnet test` under four cultures).

## Expected effect

A1 (B5 closed: no keystroke waits on another app at delivery, nor on a History or ledger write), I1 (one tested write
path on both instead of four inline ones), I3 (probes, write path and import limit the same on both), J3 (a stall is
visible in `app.log` on both). The order's Σ +5.0.

## Compile risks

### macOS (Swift 6 compiler, language mode 5, macOS 26 SDK)

1. **`stillFits` isolation**: the closure in `deliver` is an `async`, non-`Sendable`, non-escaping closure formed on the
   main actor and mutating a captured `var fits` across an `await`; `insert` (`@MainActor`) awaits it. Should be
   accepted (no actor crossing), but region-based isolation diagnostics are the likeliest place for a surprise.
2. **`Surroundings: @unchecked Sendable`** holding an `AXUIElement` and `CFRange`, returned from the probe queue and
   captured in a `@Sendable` closure (`readIsCursorStill(at:)`).
3. **`@MainActor init` on a private `Sendable` struct** (`FocusProbe.FrontApp`) nested in a non-isolated enum.
4. **`@MainActor static func … async` in a non-isolated enum** calling a nonisolated `private static func offMain<T: Sendable>`
   with `withCheckedContinuation`; `fallback: nil` inferring `T == Surroundings?`.
5. **`private static var webBasedCache`** (unchanged declaration) now touched off the main thread, on one serial queue:
   a warning at most in language mode 5.
6. **`await` inside a `guard` condition list is avoided**; the only new `await` forms are statements and `if` bodies.
   `takeBackInsertion() async` is awaited as `await self?.takeBackInsertion()` inside the existing `Task`.
7. **`WriteQueue`**: `NSCondition.wait(until:)`, `Dictionary.filter` returning a dictionary, tuple values in a
   dictionary, a default closure argument of a `@Sendable … throws` typealias, `@unchecked Sendable` final class.
8. **`SettingsFile`**: `Task.detached` returning a file-private `@unchecked Sendable` wrapper (`ImportedPlan`) because
   `SettingsTransfer.Plan` holds `[String: Any]`; the `Task { @MainActor in … }` mutating `@State` from a `View` method.
9. **`StallWatch`**: `DispatchSourceTimer.schedule(deadline:repeating: Double, leeway:)`, weak `self` captured twice
   through `DispatchQueue.main.async` into `queue.async`.
10. **Tests**: `NSLock.withLock` in a test helper class, `#expect(queue.flush())` on a `@discardableResult` Bool.
11. **No `Task` left running at quit**: the only new tasks are the Undo one (unchanged) and the import one; the probe
    queue's late work is dropped and dies with the process. `AppDataWrites.queue.flush()` runs on the main thread in
    `applicationWillTerminate`, waiting on a background queue that never waits on main: no deadlock.

### Windows (.NET 10, C# latest, nullable on)

1. **`WriteQueue`**: `Task.Run(Drain)` with a `void` method group (only the `Action` overload fits),
   `Path.TrimEndingDirectorySeparator`, `Monitor.Wait(object, TimeSpan)`, a target-typed `new(onFailure: …)` for the
   `AppDataWrites.Queue` property initializer.
2. **`StallWatch`**: `System.Threading.Timer` (fully qualified), `Stopwatch.GetElapsedTime(long)` /
   `GetElapsedTime(long, long)` (.NET 7+), `DispatcherQueue.TryEnqueue(DispatcherQueueHandler)` with a lambda, `string
   line` definitely assigned after a `lock` with early returns; `Program.SnapshotDirectory` reached from
   `OpenTypeless.Services`.
3. **`ProcessExit += (_, _) => AppDataWrites.Queue.Flush();`**: an expression lambda whose `bool` result is discarded
   for an `EventHandler`.
4. **`TrayIcon`**: `Services.StallWatch` / `Services.AppDataWrites` named from `OpenTypeless.UI`, as `Services.AppLog`
   already is. The CLI project (explicit `Compile Include` list) doesn't compile `History.cs`, `UsageStore.cs`,
   `StallWatch.cs` or `TrayIcon.cs`, so it's unaffected.
5. **Tests**: `Assert.Equal(string[], List<string>)` (the `IEnumerable<T>` overload), `ManualResetEventSlim` gate with a
   10 s timeout, a private nested `Recorder` with tuple list.

## Not done, and why

- **The order's `true` for `isCursorStill`'s give-up answer**: kept `false`, the synchronous form's answer (see above).
- **Copy diagnostics** unchanged, as the order says (it already includes the log tail, so stall lines show there).
- **`PriceStore`'s cache write** (same file as the ledger, on the main actor via its `Task`) not moved: not History or
  the ledger, and not in the order.
