# WO-12 review: local log, unclean-exit marker, Copy diagnostics

**Verdict: ACCEPT.** Reviewed at merge `3844709` plus fix `ab5269c`. CI is green on both platforms:

- macOS run 47503884470: 508 tests, including `DiagnosticsTests`.
- Windows run 47503886267: x64 and arm64 builds, and `dotnet test`.

The fix moves `Report`, `CopyReport` and `ShowLog` into `windows/src/OpenTypeless/Services/AppLog.Report.cs`, a partial
class. `OpenTypeless.Cli` links `AppLog.cs`, which has no dependency on History, Permissions or the clipboard, so the
command-line tool builds again without stubs. That is the right split.

## Privacy (acceptance 2 and 5): passes

I read every `AppLog.info` / `AppLog.Info` call on both platforms, which is 19 on macOS and 16 on Windows:

- `SessionController.swift:499-1942`, `Updater.swift:124-136`, `AppDelegate.swift:84-87`, `AppLog.swift:88-101, 201`.
- `SessionController.cs:543-2168`, `Updater.cs:165-181`, `AppLog.cs`, `AppLog.Report.cs`.

Every argument is one of the following, and none takes text the user said, typed, selected or copied:

- record ID, duration, provider `rawValue`, model name, segment count, timings, version or OS;
- `kind(of:)`/`Kind()`, which give `http NNN`, `timeout` or `offline (…)` and never the error message;
- `Diagnostics.errorKind`, which gives `http NNN` or `error`;
- a literal delivery reason;
- `TextInserter.Outcome`, an enum with no payload on either platform;
- a permission boolean.

| Can it reach `app.log` or the report? | How it is kept out |
|---|---|
| Dictated or edited text, vocabulary, context | `Diagnostics.Input` and `Dictation` have no text field, and the allow-list test fails on any new field. `failure.underlying` and `partialText` are reduced to `errorKind` (`SessionController.swift:961`, `.cs:1054`). |
| Clipboard or selection | Never passed. `copyReport` *writes* the clipboard and reads nothing. |
| Keys | The report has `key set: yes/no` only (`AppLog.swift:160,164`, `AppLog.Report.cs`). Six redaction rules run on every log line and on the whole report (`Diagnostics.swift:49-68`): `sk-`, `gsk_`, `xai-`, `csk-`, `fw_`, `pk_/rk_`, `nvapi-`, `AIza`, Bearer, `key=`/`"x-api-key":`, 32+ hex, 32+ mixed base64. The 21 shared cases include a key pasted into a model field, and negatives for UUIDs, HResults and model names. |
| Window titles, app IDs | The front app's ID appears only in `note(…)`, the `Logger` at debug level (`SessionController.swift:286, 1495`), and never in `app.log`. |
| File names | macOS keeps only the name of its own `OpenTypeless-*.ips` and never reads the file (`AppLog.swift:115-126`). Windows `Crash` logs the type, HResult and stack, deliberately without `Message` (`AppLog.cs:166-171`). The report replaces the home folder with `~`. |
| Windows `AppLog.Debug("unhandled: " + e.Exception)` (`App.xaml.cs:40`) | This carries the message, but `Debug` writes to the debugger and to `debug.log` only when `OPENTYPELESS_DEBUG` is set. This is the existing opt-in, unchanged. |

**Acceptance 3 and 4:** both pass on reading the code.

- `app.log` is always on and rotates at 1 MB into `app.1.log`. Writes are best-effort and swallow errors. The macOS file is 0600.
- The marker is written in `launched()` / `Program.Main` after the single-instance mutex.
- It is removed in `applicationWillTerminate` (macOS) and in `App.Quit` plus `WM_ENDSESSION` (Windows). The `WM_ENDSESSION` handling is a one-line addition to `TrayIcon.cs:155`, outside the files this order lists, and it is justified.
- A crash is recorded once: the marker is copied to `unclean-exit` and then overwritten.

## Pictures (acceptance 6): not checkable, code passes

The Updates section is below the fold in every General capture on both platforms, so no picture shows it. That holds at
both sizes:

| Platform | Default | Narrow |
|---|---|---|
| macOS | 960×660 | 860×540 |
| Windows | 944×651 | 844×531 |

From the code, both platforms have the same layout:

- One `CardRow` titled "Diagnostics", with the "?" help line, and on the right **Show log** (quiet) and **Copy diagnostics** (small).
- There are no raw sizes or colours.
- The footer adds "OpenTypeless quit unexpectedly: <stamp>" under the manual-install reason.

Deviation 1, one row with two buttons instead of two rows that repeat their button labels, is accepted. The de/fr labels
("Protokoll zeigen", "Diagnose kopieren", "Copier le diagnostic") fit in about 550 px of content width.

## Notes (non-blocking)

1. **Carry-over:** the first order that next owns `scripts/ci/run_snapshots.py` should add a scrolled-to-bottom General
   capture, so that the Diagnostics row and the footer can be seen.
2. `errorKind` reads any standalone 4xx or 5xx number in a stored message as `http NNN`. This is cosmetic.
3. Permission changes are logged on macOS only (deviation 4); the report has the microphone state on both platforms.
4. The README sentence proposed for WO-15 is accurate (two files of 1 MB each) and can be used as written.

## Score moves

| Dimension | Before | After | Weight | Weighted change |
|---|---:|---:|---:|---:|
| J3 | 4.5 | 6.5 | 3 | +6.0 |

H1 stays at 8.0, because privacy holds. The weighted sum goes from 641.125 to 647.125, so the overall goes from
**6.411 to 6.471**.
