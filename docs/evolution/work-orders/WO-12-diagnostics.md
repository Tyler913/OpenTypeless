# WO-12: A local log, an "it quit unexpectedly" marker, and Copy diagnostics

*Judge, 2026-12-05. Round 2, batch 1 (in parallel with WO-11 M and W). Main dimension: J3 Observability (4.5). One
Worker, both platforms.*

## Why

J3 hasn't moved since round 0. When something goes wrong a user can't tell us anything useful:
- Windows writes no log unless `OPENTYPELESS_DEBUG` is set (`windows/src/OpenTypeless/Services/AppLog.cs:12-14`), and
  an exception in a `DispatcherQueue` callback ends the process with `0xC000027B` and no trace unless that variable was
  set before the crash (`Program.cs:68-90`).
- macOS logs to the unified log only (`Logger(subsystem: "local.opentypeless.app", …)`), mostly at `.debug`, which a
  user can't find or send.
- Neither app knows it crashed last time, and neither has a "Copy diagnostics" action.

Competitors are no better (round-0 scorecard), so a careful version is a real lead, **as long as it keeps H1 (8.0)**:
nothing dictated, no key, no clipboard, no window title ever reaches the log or the report.

## What "done" looks like

1. **`app.log`, always on, on both platforms**, in the app's data folder (`AppPaths.support` on both):
   - One line per event: `2026-12-05T16:42:07.123Z [category] message`.
   - Rotates at 1 MB to `app.1.log` (one old file kept). Writes are off the UI thread and never throw.
   - What is logged (info level): launch (version, OS, architecture), session start / stop / cancel with the
     dictation's ID, durations and byte counts, the provider and model names, HTTP status codes and error *kinds*,
     retries and hedge winners, paste outcome (pasted / copied / Scratchpad), update checks, permission changes,
     unhandled exceptions with type, HResult and stack. Debug level (today's `AppLog.Debug`) still needs
     `OPENTYPELESS_DEBUG`.
   - What is **never** logged: dictated or cleaned text, vocabulary, snippets, clipboard, selected text, cursor
     context, window titles, file names of transcribed files, API keys, request or response bodies, URLs with a query.
2. **The unclean-exit marker.** A `running` file is written at launch and removed on a normal quit. If it is there at
   the next launch, the app records "quit unexpectedly" with the marker's time (and, on Windows, the last unhandled
   exception if `Application.UnhandledException` or `AppDomain.UnhandledException` saw one; on macOS, the newest
   `~/Library/Logs/DiagnosticReports/OpenTypeless-*.ips` file *name*, not its contents). This shows as the Updates
   section's footer ("OpenTypeless quit unexpectedly on 4 Dec, 16:42") until the user copies diagnostics or 7 days
   pass. No dialog, no pop-up.
3. **Copy diagnostics**, a row in the General page's Updates section on both platforms (macOS `UpdatesSection`,
   `SettingsPages.swift:231-299`; Windows `_updates`, `GeneralPage.cs:296-340`): a button that puts a plain-text
   report on the clipboard, and a second, quieter "Show log" button that reveals `app.log` in Finder / Explorer. The
   capsule says "Copied" (the existing `.copied` phase) after the copy.
4. **The report** is built by a pure function in `TypelessCore`, the same on both platforms, from a struct the app
   fills in: app version and build, OS and version, architecture, UI language, speech engine, STT and clean-up
   provider and model names, whether a key is set for each (yes/no, never the key), permission states, the hotkey's
   name, the unclean-exit record, the last 20 dictations' status, durations, timings and error kinds (no text), and the
   last 200 lines of `app.log`. A redaction pass runs over the whole text and masks anything that looks like a key
   (`sk-…`, `gsk_…`, long base64 or hex runs, `Bearer …`).
5. **Docs**: a §Diagnostics subsection in `docs/DESIGN.md` (what is logged, what never is, rotation, the marker); one
   sentence in `README.md` §Privacy is WO-15's (batch 3), so write the sentence in your report for it to use.

## Files owned

- New: `macos/Sources/TypelessCore/Diagnostics.swift`, `windows/src/TypelessCore/Diagnostics.cs`,
  `testdata/diagnostics-cases.json`, the two `DiagnosticsTests` files; `macos/Sources/OpenTypeless/AppLog.swift`
  (the file logger; existing `Logger` calls may forward to it).
- `windows/src/OpenTypeless/Services/AppLog.cs`, `Program.cs` (the marker; keep `LogExceptionsWhenDebugging`),
  `App.xaml.cs` (`UnhandledException`), `macos/Sources/OpenTypeless/AppDelegate.swift` (launch / terminate).
- **Log calls only** (one-line additions at state transitions, no logic change) in both `SessionController`s,
  `Updater.{swift,cs}`, and the provider HTTP error paths. List every added line in the report.
- `SettingsPages.swift` lines 231-299 (`UpdatesSection`) and `GeneralPage.cs` `_updates` (`:296-340`) only.
- `docs/DESIGN.md` (new §Diagnostics), `i18n/strings.json` (append).

WO-11 runs at the same time and must not touch those General-page lines; you must not touch anything else in
`SettingsPages.swift` or `GeneralPage.cs`.

## Plan

1. `git merge --ff-only claude/evolution-round-2`. Read this order, `code-audit.md` (J3 / D1 rows), `AppLog.cs`,
   `Program.cs`, `App.xaml.cs`.
2. Core first: `Diagnostics.Report(input) -> String` and `Diagnostics.Redact(String) -> String` on both platforms, with
   `testdata/diagnostics-cases.json` (at least: a full report; keys of each provider's shape masked; a text-free
   session list; an empty log; the unclean-exit line present and absent). The two implementations must produce
   byte-identical output for every case.
3. The loggers, the marker, the log call sites.
4. The Updates rows and footer, with the 8 translations of every new string.
5. Checks: `cd macos && swift build && swift test`; `dotnet test windows/tests/TypelessCore.Tests` where you have .NET
   (say so if you don't); `python3 i18n/check.py`; `python3 scripts/ci/test_design_tokens.py`; the `scripts/ci` tests.
   **Never run the app or `build-app.sh`.**
6. A privacy self-check in the report: `git grep -n` for every log call you added, each shown with the values it
   formats, and why none is user text.
7. Report: `docs/evolution/reports/WO-12-report.md`.

## Acceptance (the Judge checks)

1. CI green on both platforms; the new fixture passes on both (the Swift tests in the macOS workflow, `dotnet test` on
   Linux); `i18n/check.py` 0 problems; prompts unchanged.
2. **Privacy, by reading every added log call**: no argument can carry dictated text, vocabulary, clipboard, selection,
   cursor context, window titles, file names or keys. One violation is a REVISE.
3. `app.log` is written without `OPENTYPELESS_DEBUG`, rotates at 1 MB, and a failing write is swallowed (code).
4. The marker is created at launch and removed on quit on both platforms, including the Windows tray "Quit" and the
   macOS menu "Quit"; a launch that finds it records the event once (code).
5. The report's redaction catches every key shape in the fixture; the report has no text of any dictation.
6. In the CI pictures (`settings-*-general.png`, scrolled region permitting, or `narrow-*-general.png` from WO-11
   when both are merged): the Updates section shows "Copy diagnostics" and "Show log" rows that follow the round-1
   copy rules (one line per row, the "?" on hover) and use tokens only.

## Expected score moves

J3 4.5 → 6.5. (A 7+ would need a crash reporter that captures native crashes with symbolicated stacks, which is not
worth the privacy cost here.) H1 stays 8.0 if acceptance 2 holds. About **+0.06** overall.
