# WO-21: Nothing waits on the UI thread

*Judge, 2026-12-11. Round 4, batch 1 (in parallel with WO-19 and WO-20). Main dimensions: A1 Core loop reliability
(9.25 at the round-4 baseline), I1 Architecture & maintainability (6.5), I3 Cross-platform parity (8.0, 8.25 after
WO-20), J3 Observability & diagnostics (6.5). One Worker, both platforms. Audit: `../research/audit-round4.md`,
findings 7, 8 and 10, and "Performance and threading".*

## Why

1. **On macOS every key on the Mac waits while delivery asks the target app about itself.** The hotkey's event tap runs
   on the main run loop (`Hotkey.swift:314-316`). Delivery then makes synchronous Accessibility calls on the main
   actor: `FocusProbe.focusedTarget()` (budget 0.5 s, `FocusProbe.swift:31-70`) at `SessionController.swift:1491`,
   `textAroundCursor()` (0.3 s, `:104-119`) through `fitToCursor` at `:1598`, `isCursorStill(at:)` (0.15 s, `:123`)
   inside `TextInserter`'s synchronous `stillFits` closure at `:1510` (`TextInserter.swift:53, 73`), and the same
   probes in `deliverEdit` (`:1271`), Paste last dictation (`:1797`) and Undo last insertion (`:1902`). With an app
   that answers slowly (a busy Electron app, a hung browser tab), up to ≈ 0.95 s per dictation in which keystrokes
   anywhere stall, the capsule freezes, and macOS may disable the tap (`Hotkey.swift:351-370` re-enables it
   afterwards). Windows awaits the same probes off its UI thread (`Session/SessionController.cs:1630-1658, 2007`).
   DESIGN.md:228 says the undo read is off the main thread; on macOS it isn't.
2. **Both apps write History and the usage ledger on the UI thread**, several times per dictation: macOS
   `History.swift:247-253` (pretty-printed JSON, atomic) and `UsageStore.swift:27, 52, 63`; Windows
   `Services/History.cs:311-323` and `Services/UsageStore.cs:35, 67, 82`. Windows' own settings store records that a
   write "took from a few to a few hundred milliseconds (antivirus scans the new file)" and moved its writes off the
   UI thread for that reason (`Services/AppSettings.cs:1203-1232`); History and the ledger never followed.
3. **macOS settings import reads the chosen file on the main thread with no size limit** (`SettingsFile.swift:138`);
   Windows reads off the UI thread and treats a file over 20,000,000 bytes as unreadable (`UI/Pages/GeneralPage.cs:344`).
4. **When the app does hitch, nothing records it.** `app.log` (WO-12) has the session's steps but no line that says the
   UI thread was blocked, so a report of "typing lagged" can't be checked.

## What "done" looks like

1. **macOS FocusProbe off the main thread** (`FocusProbe.swift`, `TextInserter.swift`, the call sites in
   `SessionController.swift`).
   - `FocusProbe` gains async forms of `focusedTarget()`, `textAroundCursor(before:after:)` and `isCursorStill(at:)`
     that run the existing synchronous code on one serial `DispatchQueue` ("OpenTypeless.FocusProbe", user-initiated),
     resume on the caller's actor, and **give up at budget + 0.1 s** with the same "don't know" answer the synchronous
     form gives on a timeout (`.unknown` / nil / true as each does today). **The budgets don't change** (0.5 / 0.3 /
     0.15 s). A late answer after the deadline is dropped, never applied.
   - `TextInserter.insert`'s `stillFits` becomes `() async -> Bool` (and `insert` async where it has to be); the
     clipboard dance around it is unchanged and still on the main actor.
   - Every call site listed above `await`s; the synchronous forms are removed or marked `@available(*, deprecated)`
     with no callers left. `CaretLocator`, `CursorContextReader` and `SelectedText` are already off the main thread:
     leave them.
   - **Only these call sites** in `SessionController.swift` (all after line 1200). Nothing near lines 150–900, and
     nothing in `AudioRecorder` / `Microphones` / the warm-microphone path: PR #85 owns them.
2. **History and the ledger written off the UI thread, both platforms.**
   - A small **`WriteQueue`** in TypelessCore on both (`macos/Sources/TypelessCore/WriteQueue.swift`,
     `windows/src/TypelessCore/WriteQueue.cs`): one serial background worker; `enqueue(path, bytes)` keeps only the
     newest pending bytes per path (latest wins); `cancel(prefix)` drops pending writes under a folder; `flush()`
     writes what's pending and returns when done (bounded wait, 2 s); every write atomic (temp file + replace) as now.
     The bytes are encoded on the caller's thread (a snapshot of the record), so the worker never touches app state.
   - History's `save` and the ledger's `save` go through it. **History's `delete` cancels the record's pending write
     before removing its folder**, so a write can never bring a deleted dictation back; pruning the same.
   - Loading at launch stays as it is (it runs before the UI, once).
   - **Flushed at quit**: macOS `applicationWillTerminate` **after** `controller.stopForQuit()` (which saves the
     interrupted record) and before `AppLog.quit()`; Windows where `_settings.Flush()` runs (`App.xaml.cs:206`), on
     `ProcessExit`, and on `WM_ENDSESSION` (`UI/TrayIcon.cs:155-156`, before `AppLog.Quit`).
   - Unit tests in both cores: latest wins (three enqueues to one path, one write with the last bytes); `cancel` drops a
     pending write; `flush` writes everything; a failing write is logged and doesn't stop the queue. Same cases on both.
3. **macOS settings import off the main thread, with Windows' 20 MB limit** (`SettingsFile.swift`): read and parse in
   a detached task, treat a file over 20,000,000 bytes as unreadable with the existing "couldn't read" message, as Windows does, and apply on the main actor.
4. **A stall line in `app.log`, both platforms** (new `StallWatch.swift`, `Services/StallWatch.cs`).
   - A background timer pings the UI thread every 100 ms; if the ping hasn't run after **250 ms**, it measures how
     long the thread stayed blocked and writes `[perf] main thread blocked 612 ms` (Windows: `UI thread`) through
     `AppLog`, at most **one line per 10 s** (the rest counted into the next line: "…, 3 more since").
   - Never includes dictated text, window titles or app names; off when the snapshots run; started after launch
     finishes so the launch itself isn't reported. Copy diagnostics stays as it is (it already includes the log tail).
5. **DESIGN.md**: §Delivery (the probes are awaited off the main thread on both, with their budgets), the Undo last
   insertion sentence (true on both now), a short §Persistence note (History and ledger writes queued, flushed at
   quit), §Diagnostics (the stall line, its threshold and rate).

## Files owned

- macOS: `FocusProbe.swift`, `TextInserter.swift`, `SessionController.swift` (**only** the call sites at about 1271,
  1491, 1510, 1598, 1797, 1902 and the functions that must become `async` to reach them; nothing in lines 150–900),
  `History.swift`, `UsageStore.swift`, `SettingsFile.swift`, `AppDelegate.swift` (the quit flush and starting
  `StallWatch`), new `StallWatch.swift`; `TypelessCore/WriteQueue.swift` and its test file.
- Windows: `Services/History.cs`, `Services/UsageStore.cs`, new `Services/StallWatch.cs`, `App.xaml.cs` (flush and
  start), `UI/TrayIcon.cs` (the one `WM_ENDSESSION` line); `TypelessCore/WriteQueue.cs` and its tests in
  `windows/tests/TypelessCore.Tests`.
- `docs/DESIGN.md`: §Delivery, the undo sentence (`:228`), §Persistence, §Diagnostics.
- `i18n/strings.json`: append only (no new strings expected).
- **Not**: `AudioRecorder.swift`, `Microphones.swift`, `WarmMicrophoneBackoff.swift`, `Session/SessionController.cs`
  (it already awaits), every UI page file (WO-19, WO-20), `DesignSystem.*`, `Glyphs.cs`, the snapshot scripts,
  `HUD.swift`, `HudWindow.cs`.

## Plan

1. `git merge --ff-only` the round-4 branch the orchestrator names. Read this order, the audit's finding 7, and the
   threading notes in DESIGN.md §Delivery and §Text around the cursor. Read PR #85's diff (`git fetch origin
   fix/airpods-warm-mic-lag`) so you know which hunks to stay away from.
2. `WriteQueue` with its tests in both cores first (pure, testable here only through reading; .NET and Swift tests run
   in CI). Then History and ledger on both, the quit flushes, then macOS import, then FocusProbe (the riskiest, with
   Swift concurrency), then StallWatch on both. Commit after each platform.
3. Checks: `python3 i18n/check.py`; `python3 scripts/ci/test_design_tokens.py`; the `scripts/ci` tests; `swift test`
   and `dotnet test` where they exist (CI runs both); prompts' SHA-256 unchanged. **Never run the app or
   `build-app.sh`.**
4. Report: `docs/evolution/reports/WO-21-report.md`: each probe call site before and after, the worst-case main-thread
   time per dictation before (≈ 0.95 s) and after (target: no Accessibility call on the main thread at delivery), the
   order of operations at quit, and a **compile-risks** list per platform (actor isolation of the `stillFits`
   closure, `Sendable` captures of AX elements, `async` reaching `@objc` or `NSEvent` callbacks, a `Task` left
   running at quit).

## Acceptance

1. Both builds and both core test suites green in CI; `WriteQueue` tests exist with the same four cases on both.
2. `grep -n "FocusProbe\.\(focusedTarget\|textAroundCursor\|isCursorStill\)("` in `SessionController.swift`: every hit
   preceded by `await`; no synchronous probe left callable from the main actor; budgets unchanged in `FocusProbe.swift`.
3. No `write(to:` / `WriteAllBytes` / `ledger.save` for History or the ledger outside `WriteQueue`'s worker; `delete`
   cancels before removing; flushes at quit on both and on `WM_ENDSESSION`.
4. macOS import: no `Data(contentsOf:)` on the main actor; the 20,000,000-byte limit matches Windows'.
5. StallWatch on both: threshold 250 ms, one line per 10 s, no text, off in snapshots; the log line's format the same on
   both apart from "main" / "UI".
6. No change in lines 150–900 of `SessionController.swift` or in `AudioRecorder.swift` (checked with `git diff`).

## Expected score moves

A1 9.25 → **9.5** (B5 closed: no keystroke waits on another app at delivery). I1 6.5 → **6.75** (one tested write path
on both instead of four inline ones). I3 8.25 → **8.5** (the probes and the import behave the same on both). J3 6.5 →
**6.75** (a stall is visible in the log on both). Σ +2.5 + 1.0 + 0.75 + 0.75 = **+5.0**.
