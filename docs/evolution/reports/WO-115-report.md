# WO-115 report: hands-free ends itself after a pause

*Worker, 2026-12-22. Worktree `/home/user/wt-r19-c`, branch `claude/r19-c`, from `45e358f` (Judge 16b, round-19
work orders). Batch C of `docs/evolution/work-orders/round-19.md`. No version bump (3.17.0 is the release's).*

## What it does

Recording & text › While recording › **End hands-free after a pause**: Off · 2 s · 3 s · 5 s, default **Off**. Its line
reads "Stops and inserts when you stop talking". When it's on, a hands-free dictation (a tap on the shortcut, plain or
translated) ends by itself once the speaker has been quiet for the chosen pause, counted from the end of their last
speech. In the last second the capsule's ↑ gets a closing ring and the line above (or below) the capsule says
"Finishing…". Speaking again cancels that. Esc still cancels the whole dictation. The stop is an ordinary one: it goes
through `DictationSession.finishRequested` / `FinishRequested`, like the capsule's ↑ or the longest recording, so
clean-up, insert, the send key and History all happen as for a second tap. The session note is
`stop (silence 3.0 s)`.

Never in hold-to-talk, Ask or Edit selection. The session checks `handsFree` and `mode ∈ {dictation, translate}` each
time the watch reports something. Anything else hides "Finishing…" and ignores the stop.

## The rule (TypelessCore, both apps)

`SilenceStop` (new, `macos/Sources/TypelessCore/SilenceStop.swift`, `windows/src/TypelessCore/SilenceStop.cs`), on
VoiceActivity's 30 ms frames, with `VoiceActivity.threshold` over the last `windowFrames` = 334 frames (about 10 s):

- **Speech** is a run of frames above the threshold, with gaps of up to `gapFrames` = 3 (90 ms) between them. It needs
  at least `speechFrames` = 8 (240 ms) above the threshold, and at least half of the run above it.
  - A breath or music *under* the threshold never counts.
  - A cough or a key click is above the threshold but too short.
  - Typing is too sparse: one click frame in every 4–5.
- **The pause** is counted from the end of the last speech. With no speech yet nothing is counted, so it never stops
  before you've said anything.
- **A frame above the threshold holds the count**: no stop, and "Finishing…" goes. A noise that turns out too short to
  be speech doesn't restart the count, so a cough in the last second delays the stop only while it lasts.
- `stopFrames(after:)`: the first whole frame at or past the pause. 2 s is 67 frames, 3 s is 100, 5 s is 167. It's
  integer arithmetic in milliseconds, so both apps agree exactly.
- `framesLeft(levels:frame:after:)` → frames to go (0 = stop), or nil while nothing is counting.
  `shouldStop(levels:frame:after:)` is `framesLeft == 0`, the order's signature. `finishing(levels:frame:after:)` gives
  the ring's progress, 0…1, over the last `finishingFrames` = 33 frames.
- `choices = [0, 2, 3, 5]`; `choice(_:)` makes any value not offered Off. `title(_:)` gives "Off" / "2 s".

`SilenceWatch` is the live form. It frames incoming samples into 480-sample frames (as `PauseTracker` does), keeps only
the window, and after each frame says `.listening`, `.finishing(ring)` or `.stop`. It isn't thread-safe; the session
feeds it inside the audio sink's handler, which runs under the sink's lock.

`testdata/silence-stop-cases.json` holds 20 cases, read by `SilenceStopTests.swift` and `SilenceStopTests.cs`:
- Off;
- silence only;
- 2 s, 3 s and 5 s pauses;
- a pause shorter than the choice;
- a long silence before the first word;
- a dictation longer than the window;
- a breath under the threshold;
- music under the threshold, with and without speech;
- a cough after speech, a cough in the last second, and a cough alone;
- keyboard noise and fast typing alone;
- typing after speech;
- speaking again in the last second;
- syllables with short dips;
- a single 150 ms sound.

Each case gives `stopsAt` and `finishingAt`, and every frame is also checked against `SilenceWatch`. The file also
holds the `choices` and `stopFrames` tables. A third test feeds real samples in 640-sample blocks, the size Windows
captures in.

## AudioRecorder: not touched (the owner's rule)

The order lists `AudioRecorder.swift` / `Audio/AudioRecorder.cs`. Neither is changed. The equivalent outside them:
`SessionController` already gives the dictation's samples to its own handler through `AudioSink.begin` / `Begin`, with
the pre-roll first and then every block in order. The handler now also feeds the `SilenceWatch`, and the watch takes
its levels from those samples with `AudioLevel.rms` on VoiceActivity's 30 ms frames. The recorder's `onLevel` /
`OnLevel` gives one RMS per block of varying length, with no timing. That suits the waveform but not a rule counted in
frames. When the watch's status changes, the handler posts it to the main / UI thread
(`silenceChanged` / `SilenceChanged`). The main thread only compares the watch's identity with `silenceWatch` /
`_silenceWatch`, which `stopCapture` / `StopCapture` clears, so a late post from an earlier dictation is dropped. With
the setting Off no watch is made, and the handler and timings are as before.

## Files

| File | Change |
|---|---|
| `macos/Sources/TypelessCore/SilenceStop.swift`, `windows/src/TypelessCore/SilenceStop.cs` | New: `SilenceStop` and `SilenceWatch`, as above. |
| `testdata/silence-stop-cases.json` | New, shared. |
| `macos/Tests/TypelessCoreTests/SilenceStopTests.swift`, `windows/tests/TypelessCore.Tests/SilenceStopTests.cs` | New. |
| `macos/Sources/OpenTypeless/Settings.swift`, `windows/src/OpenTypeless/Services/AppSettings.cs` | `handsFreePause` (Int seconds, default 0). Windows reads and writes it through `SilenceStop.Choice`; macOS through `SilenceStop.choice` wherever it's used. |
| `macos/Sources/TypelessCore/SettingsTransfer.swift`, `windows/src/TypelessCore/SettingsTransfer.cs` | `handsFreePause` (integer) goes across in a settings file (a value not offered reads as Off). Not in the order's file list, and no batch owns these files. |
| both `GeneralPage`s | The row in While recording, between Capsule position and Maximum recording: a pop-up (`SheetPopUp` / `ComboBox`) of the four choices, its line, and help that says it's hands-free only, counts from the first speech, shows "Finishing…" in the last second (speaking again keeps recording), and that Esc still cancels. |
| both `SettingsIndex`es, `testdata/settings-search-cases.json` | A row entry ("auto stop, silence, stop talking, hands free, 自动结束, 停顿"). Three search cases: "auto stop" (en), "freihändig" (de) and "停顿" (zh), each finding only this row. |
| both `SessionController`s | The watch is made at `startRecording` / `StartRecording` from the setting, fed in the sink handler, kept in `silenceWatch`, and cleared in `stopCapture`, which also hides "Finishing…". `silenceChanged` / `SilenceChanged` decide as described above. `SessionController.Automation.cs` didn't need a change. |
| `HUD.swift` | `HUDModel` is extended: `finishing: Double?` (published, set through `showFinishing`, which also has VoiceOver say "Finishing…" as it starts) and `finishingText`. `HUDView` shows `FinishingNotice` (a pause icon in the voice colour and "Finishing…", one line, `fixedSize`, fit-probed) in the preview's place while `finishing` is set, and `SendButton` gets a `finishing` ring (the working ring's style, `Brand.ink`) round ↑. `HUDController.show` clears it for any phase but recording, and at a new recording's start. |
| `HudModel.cs`, `HudWindow.cs` | The same on Windows: `Finishing`, `FinishingChanged`, `ShowFinishing`, `FinishingText`; `FinishingRow` in the preview's place; a `ProgressArc` round ↑ (the working ring's colour); `OnFinishingChanged` redraws when the ring shows or goes (and has Narrator say "Finishing…") and otherwise only moves the ring; the capsule is the preview's height while it shows; `HudController.Show` clears it as on macOS. |
| `UISnapshots.swift`, `UISnapshots.cs` | A new `hud-finishing` picture, right after `hud-nosound`: recording, the ring at 0.6, "Finishing…". The same 124-pt panel as "No sound" on macOS. |
| `scripts/ci/check_snapshots.py` | `"finishing"` added to `HUD_STATES` (last, so `hud-answer` still follows `hud-nosound` in the inventory). Every language gets it, en and de included. |
| `scripts/ci/test_checks.py` | Counts: off-screen en 77 → 78, live 49 → 50 (twice). New `test_finishing_capsule_is_pictured_by_both_apps`. The landing-row test's "middle" bound is now `(len(rows) - 1) // 2`, because the new row made Recording & text 14 rows and Input device is the 7th (6 before, 7 after). |
| `i18n/strings.json`, `macos/Sources/TypelessCore/TranslationsJSON.swift` (regenerated) | The title, the line, the help and "Finishing…" in all seven languages. The quoted name in the help matches each language's "Finishing…". "Off" and "{0} s" were already there. |

## The existing hud-* pictures

They should stay pixel-identical. Nothing in them sets `finishing`, so `FinishingNotice` and the new ring aren't in the
view tree (macOS), and `Render` takes the old branches (Windows). `hud-finishing` is taken after `hud-nosound`, and
every picture after it is drawn on another surface (the Ask card). Neither app can render here, so CI's pictures are
the proof.

## Checks

- `python3 i18n/check.py`: the first run regenerated `TranslationsJSON.swift` (reported as 1 problem), and the second
  run reports 0 problems.
- `python3 scripts/ci/test_design_tokens.py`: OK (32 tests).
- `(cd scripts/ci && python3 -m unittest discover -p 'test_*.py')`: OK (133 tests) after the count updates.
- `dotnet test windows/tests/TypelessCore.Tests --nologo`: 747 passed, 9 skipped, 0 failed, including
  the 3 new ones and the new search cases).
- `dotnet build … -t:Compile …`: succeeded, 0 errors. The 4 warnings are all from before this change.
- Swift can't be built here. The Swift was read through by hand: no shadowed or redeclared locals, explicit `self` in
  closures (`self?.silenceChanged`), and the `if let` shorthand only on locals and properties.

## Risks and open points

- **Tuning.** 240 ms of voiced frames, 90 ms gaps and the 50 % density are judgement, not measured on real recordings.
  A one-syllable word under 240 ms said after a long pause ("ok") counts as noise and doesn't hold off the stop. Fast
  typing at under 90 ms between clicks could add up to speech. The constants are in one place on each platform and in
  the shared cases.
- **Merging with batch B.** `UISnapshots.swift`, `UISnapshots.cs`, `check_snapshots.py` and `test_checks.py` are B's
  files in the order's split. The edits are small and local: one block after `hud-nosound`, one tuple entry, two counts,
  one test and one bound. B's own count changes will conflict textually with the counts here, and the merged counts are
  the sum.
- **WO-113's checks on `default-*-recording`** (the new row in every language, nothing squeezed or clipped) and the
  `hud-finishing` pictures can only be judged from CI's pictures. The longest title is French, "Terminer les mains
  libres après une pause", next to a short pop-up ("Désactivé").
- macOS's `silenceChanged` runs from `DispatchQueue.main.async` + `MainActor.assumeIsolated`, as the live preview's
  updates do.
