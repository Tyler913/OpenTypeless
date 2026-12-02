# Engineering audit: OpenTypeless 2.7.1

Engineering Scout, 2026-12-02. Commit `a5a3a58` plus the evolution protocol. I read the two `SessionController`s
line by line, side by side. I also read History, Settings and Credentials, `ApiClient`, `TextInserter`, `FocusProbe`,
`EditWatcher`, both updaters, the hotkey hook, `LastDictation` and `HistoryPruning`, the docs, CI, packaging and the
shared `testdata/`. For the rest of the core I checked the constants on each platform against each other with a
script.

Baseline on Linux: `dotnet test windows/tests/TypelessCore.Tests --nologo` gives **523 passed, 6 skipped, 0 failed**
(the skipped tests are the performance budgets, which run separately). `python3 i18n/check.py` reports 669 strings and
0 problems. Swift and WinUI were not built here.

Confidence labels: **confirmed** means I followed the code path end to end, and the failure scenario is described.
**likely** means the code path is clear but I did not run it. **speculative** means it needs a measurement.

---

## 1. Summary

**Verdict: unusually strong engineering for a vibe-coded project, with risk concentrated in two 2,000-line
controllers that nothing tests.**

Strengths:

- **Pure core, shared cases.** The pure logic sits in `TypelessCore` on both platforms. 20 shared JSON fixtures pin its
  behaviour, and the byte-identical prompts are checked by SHA-256. About 490 tests per platform, core line coverage
  around 87–90% (per TESTING-AUDIT), and a locale matrix (de-DE, tr-TR, zh-CN) on .NET.
- **Real reliability work.** Chunking at pauses, per-chunk retries, hedged speech-to-text and clean-up, a speculative
  tail, offline fallback, and every recording kept so it can be retried. Records still in the `recording` or
  `processing` state at launch become failed and retryable.
- **Careful system integration.**
  - Windows pastes through delayed-render clipboard detection, so it knows whether a paste landed.
  - The Windows keyboard hook runs on its own high-priority thread.
  - UI Automation reads on Windows happen off the UI thread.
  - Fixed-format dates use the invariant culture, and files are written atomically.
- **Good CI.** It renders snapshots on 4 runners, runs a packaged dictation end to end against a fake provider, and
  fails closed.
- **Unusually thorough docs.** DESIGN.md explains nearly every constant and why it was chosen.

Biggest risks:

1. **The session orchestration after release is untested and duplicated.** Transcription result handling, clean-up,
   translation fallback, delivery and accounting come to about 1,000 lines on each platform, in
   `SessionController.swift` and `SessionController.cs`, with no shared cases and no tests. Every confirmed bug below
   lives there: Paste last dictation pasting files, costs lost on Esc, and a session that can get stuck processing.
2. **Main-thread work in the macOS app.** The Accessibility focus probe, the cursor read and the edit-watcher reads run
   synchronously on the main thread, which is also where the hotkey's `CGEventTap` runs. Windows already does all of
   these asynchronously.
3. **Trust and distribution.**
   - Windows updates are checked only against the SHA-256 that GitHub publishes next to the file: there is no
     signature.
   - Neither app is notarized or Authenticode-signed, so users hit Gatekeeper's `xattr` step and SmartScreen's "Run
     anyway".
   - macOS keys are stored in a plaintext file (mode 0600).
   - The macOS app needs macOS 26 or later.
4. **Weak diagnostics.**
   - Windows has no persisted log by default.
   - An exception in a `DispatcherQueue` callback ends the WinUI process (0xC000027B) with no record. The code says so
     itself: `Program.cs:71`.
   - No crash reporting on either platform, and no "copy diagnostics" button.
5. **Very high change velocity.** 347 commits in 7 weeks. Docs already lag the UI: the README screenshots date from
   2026-11-07, before the 11-10 and 11-11 redesigns.

---

## 2. Findings

Severity: critical / high / medium / low. Effort: S (≤½ day), M (1–3 days), L (a week or more).

| ID | Area | Sev | Confidence | Location | Description | Suggested fix | Effort |
|---|---|---|---|---|---|---|---|
| B1 | Bug: Paste last dictation | **high** | confirmed | `windows/src/TypelessCore/Shortcuts.cs:126,143-151`; `macos/Sources/TypelessCore/Shortcuts.swift:112,141-147`; `SessionController.cs:1841-1856`; `SessionController.swift:1688-1705`; `SessionController.cs:1902`, `.swift:1755` (Retry has no file guard) | `LastDictation.Entry` doesn't know whether a record is a transcribed file, so the newest History record wins even when it's a file. Details below. | Add `IsFile` to `LastDictation.Entry`, skip files in `Choose`, refuse `IsFile` in `SessionController.Retry`, and add shared cases. | S |
| B2 | Bug: Paste last dictation | medium | confirmed | `SessionController.cs:1856`, `SessionController.swift:1705` | Paste last dictation pastes `FinalText`, but every other surface uses `OutputText`, the text after snippet expansion: Home and the menu-bar panel (`HomePage.cs:314`, `PopoverWindow.cs:451`, `MenuPopover.swift:213`) and History's Copy. Details below. | Use `OutputText` / `outputText`. | S |
| B3 | Bug: accounting | medium | confirmed | `SessionController.cs:960-988` (cancelled → `return`), `1130-1142` (`billed.Count == 0 → return`), `1974-2004` (Cancel never accounts), `559` (deleted meanwhile → return before Account), `631` (`_discardedPolishes.Clear()`); Swift `925`, `1063-1071`, `1813-1836`, `514`, `586` | Esc while processing never calls `Account`. Details below. Same on both platforms. | Make accounting part of every exit path, with a per-run `accounted` flag, and account the pipeline and discarded clean-ups when the run is cancelled. Better still, move the run into the core (W7) with shared cases. | S–M |
| B4 | Robustness | medium | likely | `SessionController.cs:898-912` (`_ = Run()`), `1963-1971` (`_ = RunRetry()`), `979-988` (the catch block itself calls `Account` and `_history.Update`) | Fire-and-forget tasks with no last-resort handler. Details below. | Wrap `Run` / `RunRetry` in try/catch so that any unexpected exception marks the record failed, calls `Finish(Error)` and logs. Add a watchdog: Processing with no progress for N minutes becomes Abort. | S |
| B5 | macOS main thread | medium | likely | `macos/Sources/OpenTypeless/SessionController.swift:1424,1435,1707,1213`; `FocusProbe.swift:29-58` (no time budget, walks up to 12 ancestors), `188-198`; `Hotkey.swift:310,339` (taps on the main run loop) | The macOS delivery probes run synchronously on the main thread, where the hotkey's event tap lives. Details below. | Run the probes on a serial background queue and `await` them, as Windows does. Give `focusedTarget` the same `Budget` as `textAroundCursor` (0.3 s in all). | M |
| B6 | macOS main thread | low–medium | likely | `macos/Sources/OpenTypeless/EditWatcher.swift:147-148, 217-245, 247-253` | For 2 minutes after every paste, `poll()` re-reads the whole field through Accessibility (up to 50,000 characters) twice a second and on every key press, on the main thread. Long documents get typing lag. Windows does the same reads off-thread (`EditWatcher.cs:402-404`). | Move the reads to a background queue, as on Windows. Debounce the reads triggered by key presses. | M |
| B7 | Windows updater | low–medium | confirmed | `windows/src/OpenTypeless/Services/UpdateInstaller.cs:27,39-43,55-66,73-89` | If the old process hasn't exited within 30 s, the installer returns 1 and never restarts the app; the user is left with no running app. If restoring the backup fails 20 times, `Process.Start(target\OpenTypeless.exe)` throws on a folder that's gone, and only `.old` is left. | Always try to relaunch whatever is installed (or `.old`, if the target is missing). Log to a file. Wait longer for exit, or kill the process. | S |
| B8 | macOS History IDs | low | confirmed | `macos/Sources/OpenTypeless/History.swift:207-209` | The fixed-format `DateFormatter` has no `en_US_POSIX` locale (Apple QA1480). With a Buddhist or Japanese calendar, or Arabic-Indic digits, IDs and folder names come out as "25691202-…" or in non-ASCII digits. Windows uses `InvariantCulture` (`History.cs:283`), and `SafeFile.swift:18` and `Exports.swift:45` set the locale correctly. | Set `locale = en_US_POSIX`, `calendar = .gregorian` and `timeZone` explicitly. | S |
| B9 | Windows Retry | low | confirmed | `SessionController.cs:1917-1922` | `File.ReadAllBytes` of up to 115 MB (60 min) runs on the UI thread, and only `IOException` is caught. An `UnauthorizedAccessException` (antivirus lock, ACL) escapes the click handler and can end the process. The whole recording is then chunked synchronously on the UI thread (`pipeline.Append(samples)`, line 1969). macOS uses `try?` (`SessionController.swift:1767`). | Catch every exception. Read and decode on the thread pool, and feed the samples in blocks. | S |
| P1 | Latency | medium | speculative | `TextInserter.swift:72`, `TextInserter.cs:85` | A fixed 60 ms `pause` before ⌘V or Ctrl+V on every paste. It's on the critical path between "text ready" and "text visible". | Measure the outcomes with 0, 20 and 60 ms (a delivery outcome is already in `session.json`). Keep the smallest delay that doesn't raise `failed` / `notPasted`. | S |
| P2 | Latency | low–medium | speculative | `SessionController.swift:836-840` (always 100 ms), `SessionController.cs:894` (warm only) | The release tail is a fixed 100 ms sleep. On macOS it applies even with a cold microphone. | Stop once a buffer whose timestamp is at or after the release time has been delivered (AVAudioTime / QPC), with 100 ms as the cap. | M |
| P3 | Startup | medium | likely | `windows/scripts/build.ps1:33`; `OpenTypeless.csproj` (no `PublishReadyToRun`) | The app is self-contained .NET 10 and WinUI without ReadyToRun, so cold start JITs everything. | Add `-p:PublishReadyToRun=true`, and measure with `windows/scripts/perf.ps1`. | S |
| P4 | Startup / memory | low–medium | likely | `History.swift:245-263`, `History.cs:325-357`; `HistoryPruning.swift` (with 1 year or Forever retention, text records are never capped) | At launch every `session.json` is decoded synchronously on the main thread. With long retention that means thousands of folders, which slows startup more and more. The History page and Home also scan the whole list. | Keep an index file (`history-index.json`), or load lazily in the background and publish when done. | M |
| P5 | Paste path | low | likely | `TextInserter.cs:271-306, 422-431` | `ClipboardSnapshot.Take` copies up to 64 MB on the UI thread before every paste, and `Open()` `Thread.Sleep`s up to 150 ms. Formats beyond 64 MB are silently dropped from the restored clipboard. | Snapshot lazily, only while the clipboard isn't text. Note the cap in the UI; use an async retry loop. | S |
| A1 | Architecture | high (maintainability) | confirmed | `SessionController.cs` (2,116 lines, 30+ fields), `SessionController.swift` (1,918 lines); `docs/DESIGN.md:211` | Everything after the recording ends is duplicated on each platform and untested: `Process`, `PolishAndDeliver`, `EditSelection`, `Deliver`, `Account`, `Retry` and `Cancel`. B1–B4 all live there. | See W7: a `DictationRun` in the core, with `testdata/processing-cases.json`. | L (incremental) |
| A2 | Architecture | medium | confirmed | `AppSettings.cs` (1,260 lines), `SettingsPages.swift` (2,038), `HistoryPage.cs` (1,101) | More god objects. Settings getters re-parse JSON on every access (`AppSettings.cs` around line 50: "Profiles are read from the store on every access"), and `Suits()` calls them inside the paste predicates. | Cache the parsed values and invalidate them on set. Split the pages into views. | M |
| A3 | Docs drift | low | confirmed | `docs/DESIGN.md:252` vs `HedgedPolish.cs:24-27,125-136` and `SessionController.cs:1750` | DESIGN says the hedge's losing request "isn't counted", but the code counts its estimated usage, which is correct. Also `Settings.swift:631-632` gives "every update has a new signature" as the reason for not using the keychain, but releases are now signed with a stable certificate (`macos.yml:84-86`). | Fix the docs and the comment. | S |
| S1 | Security: updates | medium | confirmed | `windows/src/OpenTypeless/Services/Updater.cs:19-20, 238-249, 305-321` | The Windows update's only check is the zip's SHA-256 against the `digest` from the same GitHub API (one origin), plus the file's version. Anyone who can publish a release (a stolen token, or a compromised Actions run with `contents: write`) gets code execution on every Windows install. macOS at least pins the signing certificate (`Updater.swift:307-330`). | Sign release zips with an Ed25519 key, for example minisign, with the private key in a separate secret or offline. Embed the public key in `UpdateCheck` on both platforms, and verify the `.minisig` asset before unpacking. Add shared test vectors. | M |
| S2 | Security: keys at rest | low–medium | confirmed | `macos/Sources/OpenTypeless/Settings.swift:630-699` | macOS keeps every provider key in plaintext `credentials.json` (mode 0600, excluded from backups). Any process running as the user can read it, and there's no sandbox. The legacy keychain items are deliberately left in place (`:701-702`). Windows uses Credential Manager (DPAPI). | Use the Keychain now that the release certificate is stable. A designated-requirement ACL survives updates signed by the same certificate. Keep the file only as a fallback for ad-hoc builds. | M |
| S3 | Security: distribution | medium (product) | confirmed | `README.md` (Install), `packaging/README.md` | Not notarized: users need `xattr -dr com.apple.quarantine`, and the app can't go into homebrew/cask. Not Authenticode-signed: SmartScreen's "Run anyway", and WinGet moderators flag unsigned installers. | Notarize (Apple Developer, $99 a year). Sign on Windows with Azure Trusted Signing (about $10 a month). Both plug into existing CI steps. | M |
| S4 | Privacy | low | confirmed | `SessionController.cs:192`, `SessionController.swift:187` (`privacy: .public` on every note); `AppLog.cs` | Learned word pairs (heard → corrected) and profile names are logged as public. The logs are debug-level, so they aren't persisted by default. Transcripts aren't logged, which is good. | Keep text out of logs as policy. Mark user words `.private`. | S |
| S5 | Prompt injection | low | confirmed (by design) | `Prompts.*` (`<context>` / `<selection>` escaping), `SelectionCommand` guards | Context and selection are fenced, and the `<` that would open a tag is neutralised. The residual risk is a model that follows instructions inside the selection, but output only goes back to the same field, never to terminals, and answers go to the clipboard. | Nothing urgent. Keep the polish-guard cases growing. | — |
| D1 | Diagnostics | medium | confirmed | `windows/src/OpenTypeless/Program.cs:68-90`, `App.xaml.cs:38-53`, `AppLog.cs:6-24` | Windows writes a log only with `OPENTYPELESS_DEBUG` set. Exceptions in `DispatcherQueue` callbacks end the process with no trace. There's no crash marker, so the next launch can't say "OpenTypeless quit unexpectedly". On macOS the session notes are `.debug` in the unified log, which a user can't easily export. | Keep a rotating `app.log` with no dictated text (about 1 MB × 2). Write a "last session crashed" marker, and offer **Copy diagnostics** in About (version, OS, settings with keys redacted, the last 200 log lines). | M |
| X1 | Accessibility | medium | confirmed | No `NSAccessibility.post(…announcementRequested)` or UIA `RaiseNotificationEvent` anywhere (grep); HUD: `HUD.swift:543,575`, `HudWindow.cs:448` | The capsule is a non-activating panel. Its state changes are never announced to VoiceOver or Narrator: "Recording", "No speech detected", "Copied — saved to Scratchpad", errors, spending reminders. A screen-reader user only hears the optional sounds. | Post announcements from `HUDController.show` (macOS) and `HudController.Show` (Windows, through `FrameworkElementAutomationPeer.RaiseNotificationEvent`). | S–M |
| X2 | Accessibility / testability | medium | confirmed | 0 `AutomationProperties.AutomationId` and 0 `accessibilityIdentifier` in either app | Nothing stable for UI tests or assistive tech to target. TESTING-AUDIT's proposed XCUITest / FlaUI harness depends on this. | Add identifiers to every interactive control in `DesignSystem` (`CardRow`, `Ui.Button` and the like) from a stable key. | M |
| R1 | Reach | medium (product) | confirmed | `macos/Package.swift:19` (`.macOS("26.0")`) | macOS 26 is the minimum. Apart from SpeechAnalyzer (on-device recognition) and Liquid Glass, the pipeline doesn't need it, so everyone on macOS 14 or 15 is shut out. | Gate the macOS 26 APIs with `if #available`, falling back to `NSVisualEffectView` and no on-device recognition, and lower the target to 14. | L |
| T1 | Docs | low | confirmed | `docs/images/*.png`: all 2026-11-07 vs the Home and look redesign of 2026-11-10/11 (`git log`) | The README and all 8 translated READMEs show the old UI. | See W8: refresh them from the CI snapshots. | S |

### Failure scenarios

**B1: Paste last dictation pastes a transcribed file.** Nothing in `LastDictation` knows a record is a file, so
whichever record is newest in History wins:

- **The file finished.** Paste last dictation pastes the whole transcript of, for example, an hour-long meeting into
  the focused app.
- **The file failed.** Its recording is re-run through the dictation pipeline (`Retry`). That reads the whole file on
  the UI thread, sends it on the dictation's connections, and pastes the result. If **Press Enter after inserting** is
  on globally, the transcript is also sent.

To trigger it: transcribe a meeting recording, then press the Paste last dictation shortcut expecting your last
dictation. This contradicts DESIGN: a file is "never pasted", and "the popover's Retry never offers a file". The
popover does exclude files (`PopoverWindow.cs:396`); `LastDictation` doesn't.

**B2: snippets are lost on Paste last dictation.** Say "my email", which a snippet expands to an address. The address
is pasted. Paste last dictation then pastes the words "my email".

**B3: costs lost on Esc.** Esc while processing goes through `Cancel()`, which never calls `Account`. The processing
task then sees `!IsCurrent` and returns. So none of these reach `usage.json`, the Home spend or the spending limit:

- the speech-to-text requests already answered;
- the clean-up's streamed tokens;
- clean-ups started ahead of time and then discarded.

DESIGN says "every successful speech-to-text request counts". With a monthly limit set, the limit reminder fires late.
Esc during processing is the commonest time to press Esc.

**B4: a session stuck in Processing (Windows).** Any exception thrown in `Run` before `Process`'s try, or inside a
catch block, faults an unobserved task and nothing calls `Reset()`. Examples: `StopCapture` → WASAPI `Stop` on a device
that was just removed, `Sounds.Play`, or a `SafeFile` write. `State` then stays `Processing`, and every hotkey press is
"ignored — still processing the previous dictation" until the app restarts. Nothing recovers.

**B5: macOS main-thread probes.** These run synchronously on the main actor, which is also the main run loop that
hosts the hotkey's `CGEventTap`:

- `FocusProbe.focusedTarget()` in `deliver`, `pasteLast` and `deliverEdit`;
- `fitToCursor` (0.3 s budget);
- `isCursorStill` (0.15 s).

`focusedTarget` has no overall budget. It makes up to about 16 Accessibility calls (role, two "has" checks,
"settable", and up to 12 parent/role pairs), each with a 0.3 s timeout. With a slow or hung app, keys stall system-wide
and the paste is delayed by up to seconds.

---

## 3. Cross-platform drift report

The core is well protected: identical constants (checked with a literal-diff script over every paired core file),
identical retry classification (`Retry.swift:74` = `ApiError.cs:88`), shared cases. Drift lives in the app layer.

| # | Behaviour | macOS | Windows | Impact |
|---|---|---|---|---|
| 1 | Focus and cursor probes at delivery | synchronous on the main actor (`SessionController.swift:1424,1435`) | `await` off-thread (`SessionController.cs:1516-1518`) | B5: macOS can freeze input |
| 2 | Edit-watcher field reads | main thread (`EditWatcher.swift:217`) | thread pool (`EditWatcher.cs:402`) | B6 |
| 3 | Release tail | always 100 ms unless the last pause is covered (`.swift:836`) | only with a warm microphone (`.cs:894`); a cold recorder flushes on `Stop` | about 100 ms more latency on macOS with a cold microphone |
| 4 | Final check before ⌘V / Ctrl+V for an edit | the app's pid only (`.swift:1221-1225`) | window **and title** (tab), plus input count (`.cs:1319-1323`) | Windows is stricter. DESIGN says "the app" (macOS) / "window" (Windows), so it's documented but asymmetric. |
| 5 | Unsupported on-device language | generic "Failed — retry from the menu bar" (`.swift:921-923`) | shows the underlying "doesn't support this language" (`.cs:973-977`) | The macOS user isn't told why it failed |
| 6 | No microphone permission at start | asks for it (`.swift:542-551`) | shows an error with the Settings path (`.cs:594-600`) | platform-appropriate |
| 7 | Speech engine not ready | on-device downloads the model during the dictation and shows its progress (`.swift:638,660-679`) | refuses to start until the model is downloaded (`.cs:585-593`) | different first-run experience. On Windows the first on-device dictation fails. |
| 8 | Delivery outcome `noPermission` | exists (`.swift:1485-1489`) | n/a | fine |
| 9 | Retry decode errors | `try?` covers all (`.swift:1767`) | only `IOException` (`.cs:1922`) | B9 |
| 10 | History ID format | `DateFormatter` in the current locale (`History.swift:207`) | invariant (`History.cs:283`) | B8 |
| 11 | Orphaned session folders | never swept | swept at launch (`History.cs:328-336`) | macOS can leak folders whose `session.json` won't decode, because they're skipped silently at `History.swift:250-253` |
| 12 | Credentials | plaintext 0600 file | Credential Manager | S2 |
| 13 | Update verification | SHA-256, strict code signature, designated requirement pinned to the release certificate | SHA-256 and file version only | S1 |
| 14 | `DictationRecord` semantics | value type (struct, copied implicitly) | reference type; `HistoryStore` stores `Copy()`s (`History.cs:292-300`) | equivalent today. A future Windows edit that forgets `Update()` mutates a detached copy silently. W7 removes this class of bug. |
| 15 | Cursor-context read | callback per pid (`.swift:684-694`) | one read at a time, thread-pool bound (`.cs:711-730`) | documented, fine |

Drift-prone areas with no shared cases: `CorrectionLearner`'s pinyin, which comes from ICU on both platforms but
through different builds (Foundation's ICU vs `icu.dll`, `Transliteration.cs`), and everything in A1.

---

## 4. Test coverage gaps

What has no shared `testdata/` cases (both suites test it, but each with its own cases, so they can drift):

| Logic | Why it matters | Suggested fixture |
|---|---|---|
| **Everything after the recording ends** (A1): transcript, then clean-up or translation fallback, then status, notice and HUD, then delivery, then accounting | All confirmed bugs (B1–B4) are here. No tests on either platform. | `testdata/processing-cases.json` (W7) |
| `LastDictation.Choose` | B1 slipped through. Only per-platform tests exist (`ShortcutsTests.*`). | `testdata/last-dictation-cases.json`, or a section in `session-cases.json` |
| `HistoryPruning.Plan` | Decides what user data is deleted. Per-platform tests only (`HistoryPruningTests.*`). | `testdata/pruning-cases.json` |
| `CorrectionLearner` (sounds-alike, the Chinese widening, digit and capital rules) | Grows the vocabulary that goes into every prompt, and transliteration differs per OS. Per-platform tests only. | `testdata/learning-cases.json` |
| `UpdateCheck` (version parsing, asset choice, digest), plus signature verification once S1 is done | Security-relevant | `testdata/update-cases.json` |
| `ApiError` classification (status → retryable, billing, permanent; error-body parsing; `401 quota_exceeded` → 402) | Retries and when a file stops | `testdata/api-error-cases.json` |
| `VocabularyTransfer` import (BOM, UTF-16, delimiters, headers, caps) | User-facing data import | `testdata/vocabulary-import-cases.json` |
| `TranscriptJoiner`, `SegmentedPolish` part boundaries (`NeedsParts`, the split points) | Affects every long dictation's text | add to `spoken-layout-cases.json`, or a new fixture |
| `HedgedPolish` | Swift has `HedgedPolishTests.swift`. C# has no dedicated file; it's only exercised indirectly through other tests. | port the Swift tests, or a fixture of timing scripts |

Outside the core:

- No tests at all for `SessionController`, `History`, `AppSettings` migrations, `TextInserter`, the updater's install
  path (`UpdateInstaller`), or the delayed-render clipboard protocol. TESTING-AUDIT already proposes injectable
  services and UI harnesses; W7 makes most of this testable on Linux.
- The updater's `--apply-update` swap and rollback could run on the `windows-latest` CI runner against a temp folder
  (`UpdateInstaller.Run` is static and has no UI).

---

## 5. Top 10 engineering work items, ranked by user impact per effort

Every item that touches `TypelessCore` must keep `dotnet test windows/tests/TypelessCore.Tests` green on Linux. Swift
and WinUI are verified by CI.

### W1. Paste last dictation: never a file, always the inserted text (B1, B2). S, high impact

**Change:**

- `LastDictation.Entry` gets `IsFile` / `isFile`, in `windows/src/TypelessCore/Shortcuts.cs:126` and
  `macos/Sources/TypelessCore/Shortcuts.swift:112`. `Choose` skips files, both finished and failed.
- `SessionController.Retry` and `retry` return early for `IsFile`; a file's retry belongs to `FileTranscriber`.
- Both `PasteLast` implementations paste `OutputText` / `outputText`.

**Tests:**

- Add a `lastDictation` section to `testdata/session-cases.json`, or a new `testdata/last-dictation-cases.json` read by
  `ShortcutsTests.cs` and `ShortcutsTests.swift`.
- Cases: the newest is a finished file, and the dictation before it is pasted; the newest is a failed file with audio,
  and it's skipped.

**Verify:** `dotnet test` on Linux, then CI for Swift.

### W2. Count every request, whatever ends the run (B3). S–M, medium impact (spending limit and Home accuracy)

**Change:**

- In both controllers, call `Account(record, pipeline, polished?, discarded + ledger.All, sent)` on the cancellation
  exits of `Process`, `PolishAndDeliver` and `EditSelection`, and in the "deleted meanwhile" branch of
  `KeepCancelledRecording`.
- Add a per-run `accounted` flag so that nothing is counted twice when `Cancel()` and the processing continuation both
  run.
- Keep `_discardedPolishes` per run, so that a cancel doesn't drop them when the next recording starts (`.cs:631`,
  `.swift:586`).
- Pass the `PolishLedger` to plain clean-ups too, not only translations, so a clean-up's streamed usage is known when
  it's cancelled.

**Tests:** the pure part, "what is billed for a run that ends in state X", belongs in W7's fixture. Until then, add a
`PipelineTests` case that cancels after two chunks are answered and asserts that `Usages().Count == 2` is still
readable after `Cancel()`.

### W3. No stuck sessions; persisted diagnostics (B4, D1). S–M, medium impact

**Change:**

- Windows: wrap the bodies of `FinishRecording.Run`, `Retry.RunRetry` and `PasteLastDictation.Run` in
  `try { … } catch (Exception e) { Fail(record, e) }`. `Fail` marks the record failed, saves it, calls
  `Finish(HudPhase.Error)` and writes the error to the log.
- Add a 10-minute watchdog timer while `State == Processing` with no progress milestone.
- Make `AppLog` always write a rotating `app.log` (1 MB × 2, events only, never dictated text).
- Write `running.marker` at launch and delete it on a clean quit. On the next launch, a leftover marker shows "OpenTypeless
  quit unexpectedly" with a **Copy diagnostics** button: version, OS, and the last log lines with keys redacted.
- macOS: use the same marker, and collect `.debug` session notes from `OSLogStore` for Copy diagnostics.

**Verify:** a unit test for the log rotation and redaction helper (put it in `TypelessCore`); a manual fault
injection through an `OPENTYPELESS_FAULT=deliver` environment hook in CI's dictation end-to-end run (`run_dictation.py`).

### W4. Take the macOS Accessibility probes off the main thread (B5, B6, drift rows 1 and 2). M, medium impact (no input stalls)

**Change:**

- Turn `FocusProbe.focusedTarget`, `textAroundCursor`, `isCursorStill` and `EditWatcher`'s `value(of:)` into `async`
  functions that run on a dedicated serial `DispatchQueue` (Accessibility objects aren't thread-bound).
- Give `focusedTarget` the `Budget` type (0.3 s in all) and cap `hasWebAreaAncestor` by the budget.
- `deliver`, `pasteLast` and `deliverEdit` `await` them and re-check `isCurrent(generation)` afterwards, exactly as
  `SessionController.cs:1516-1523` does.
- Debounce EditWatcher reads triggered by key presses to one at a time, at most every 150 ms.

**Verify:** CI macOS build plus the existing end-to-end dictation. Add a temporary timing log line,
`deliver: probes took X ms`, to `perf.sh`.

### W5. Screen-reader announcements and automation IDs (X1, X2). S–M, medium impact (accessibility, and unblocks UI tests)

**Change:**

- macOS: in `HUDController.show(_:)` (`HUD.swift`), post `NSAccessibility.post(element: NSApp, notification:
  .announcementRequested, userInfo: [.announcement: text, .priority: NSAccessibilityPriorityLevel.high.rawValue])` for
  recording, working, copied, error, answer and spending.
- Windows: `HudController.Show` raises `AutomationPeer.RaiseNotificationEvent(AutomationNotificationKind.Other,
  ImportantAll, text, "OpenTypeless.HUD")` on the capsule's peer.
- Reuse the existing localised strings: a pure `HudPhase.announcement` in core, with cases in a small fixture, keeps
  the two apps saying the same thing.
- Add `AutomationProperties.AutomationId` / `.accessibilityIdentifier` in the `DesignSystem` row and button builders,
  derived from the setting key.

**Verify:** CI build; snapshot mode can dump the UI Automation tree (Windows) to check that IDs exist.

### W6. Signed updates (S1), then notarization and Authenticode (S3). M, medium–high impact (security and first-run friction)

**Change:**

- In `release.yml`, sign each zip with minisign (Ed25519) using a `RELEASE_SIGNING_KEY` secret held only by the
  release workflow, and upload `<zip>.minisig`.
- Add `UpdateSignature.Verify(publicKey, zipSha256 or bytes, signature)` to `TypelessCore`:
  - C#: `System.Security.Cryptography` has no Ed25519, so use NSec, or a vetted ~200-line Ed25519 port with test
    vectors from RFC 8032.
  - Swift: CryptoKit's `Curve25519.Signing`.
- Both updaters require it before unpacking. A missing signature makes the update a manual download, as a missing
  digest does today.
- Shared vectors in `testdata/update-cases.json`, including a wrong key, a truncated signature and a flipped byte.
- Then a product decision: Apple notarization (drops the `xattr` step and unlocks homebrew/cask) and Azure Trusted
  Signing (drops SmartScreen, and WinGet moderation goes smoother).

**Verify:** `dotnet test` with the new vectors on Linux; the CI release dry-run.

### W7. Move what happens after the recording into the core (A1). L, done in three steps, each shippable

1. **Pure decisions.** `DictationOutcome.decide(transcript, polishOutcome | translatedOutcome | error, polishEnabled,
   snippets, layout) → (textToInsert, recordPatch{status, polishedText, insertedText, error}, notice, hudPhase)`, and
   `DeliveryOutcome.decide(target, focusMoved, otherSettings, insertOutcome, saveToScratchpad) → (hud, scratchpad,
   timing.delivery)`. Ported line by line. `testdata/processing-cases.json` holds about 40 cases:
   - empty transcript → "No speech detected";
   - every part falls back → polishFailed, `polishedText` null;
   - partial fallback → notice;
   - the translation is unusable, and the clean-up is either fine or failed;
   - a snippet changed the text → `insertedText`;
   - Esc at each await;
   - not pasted → scratchpad, and so on.
2. **Accounting.** `RunAccounting` records every usage source (pipeline, backup, discarded, ledger, the losing hedge)
   and emits exactly one ledger entry per run, whatever ends it (covers W2).
3. **The async run.** `DictationRun` in core takes interfaces for the transcriber (already exists), the polisher
   factory, the deliverer (platform), the record store and the clock. It emits effects like `DictationSession` does.
   The controllers shrink to wiring. C# tests on Linux drive it with fakes.

**Verify:** everything on Linux for C#. Swift runs the same fixture in CI. The existing end-to-end dictation in CI
catches integration regressions.

### W8. README screenshots from CI, never stale again (T1). S, medium impact (first impression)

**Change:**

- `scripts/ci/run_snapshots.py` already renders 17 scenes × light/dark × en/zh per runner.
- Add `scripts/ci/readme_images.py`, which maps snapshot names to `docs/images/{home,history,models,vocabulary,
  menu-bar,recording}.png` and crops or pads them consistently.
- A manual or release-time workflow opens a PR with the refreshed images.
- `check_snapshots.py` warns when `macos/Sources/OpenTypeless/*Page.swift` changed after the last commit touching
  `docs/images/`.

**Verify:** run the script locally against a downloaded artifact.

### W9. Faster Windows cold start, and History off the critical path (P3, P4). S + M, medium impact

**Change:**

- Add `-p:PublishReadyToRun=true` to both `dotnet publish` lines in `windows/scripts/build.ps1`; the zip grows by
  about 30–50%, so check it.
- Have `perf.ps1` (and `perf.sh`) report time from process start to tray icon, and to the first hotkey ready, and record
  it in CI.
- Load History in the background, with a `records` index file, and publish it. Keep the in-progress → failed repair
  synchronous; it only touches folders whose status is in progress.

**Verify:** CI perf numbers before and after; the core `PerformanceTests` get a "load 10,000 records" budget if the
index parsing moves to core.

### W10. Shared fixtures for the drift-prone core (section 4). M, medium impact (prevents the next B1)

**Add:**

- `testdata/last-dictation-cases.json` (if not done in W1)
- `pruning-cases.json`
- `learning-cases.json` (`CorrectionLearner.review`: heard, corrected, learnable or the reason it isn't)
- `api-error-cases.json`
- `vocabulary-import-cases.json`
- `update-cases.json`

Wire each into the existing test classes on both sides. Generate the expected values from the current C#
implementation, review them by hand, then run Swift in CI. Any difference CI finds is a drift bug to fix, not a fixture
to loosen.

**Verify:** `dotnet test` on Linux; Swift in CI.

### Also worth doing (lower in the ranking)

- **P1 / P2:** measure the 60 ms pre-paste delay and the 100 ms release tail. Together they could cut up to about
  150 ms from every dictation.
- **S2:** move the macOS keys to the Keychain.
- **B7, B8, B9:** the small fixes listed in section 2.
- **R1:** a macOS 14 or 15 deployment target, which needs a product decision on Liquid Glass and SpeechAnalyzer.
- **A2:** cache the parsed `AppSettings` values.
