# WO-59 report: "No sound from {device} · Change" in the capsule

Branch `claude/wo-59`, from main at 3.2.0 (`cdabc9ec`). Version impact: **minor** (a new feature). The capsule's look
doesn't change. The only addition is the new line, and it shows only while a recording has heard nothing.

## What changed

| Item | Change | Files |
|---|---|---|
| Detector | A new `NoSoundWatch` in both cores. It takes `update(level:at:)`: a block's RMS and the seconds since the recording started, or only the time (`level` nil, a clock check for an input that delivers no blocks at all). It answers `.shown` once `wait` = 3 s have passed with no level above `floor` = `VoiceActivity.minimumThreshold` (0.004). It answers `.cleared` at the first level above the floor. After anything has been heard, it never shows again in that recording, because a pause to think isn't a silent mic. `displayName` / `DisplayName` cuts a name longer than 24 characters in the middle ("Microphone A…tion Audio)"), so the line stays one line and the start and end of the name, which tell devices apart, both stay. | `macos/Sources/TypelessCore/VoiceActivity.swift`, `windows/src/TypelessCore/VoiceActivity.cs` |
| Shared cases | `testdata/voice-activity-cases.json` has a new `noSound` section with 6 synthesized WAV cases, fed in 640-sample (40 ms) blocks. Silent: shown at sample 48000. Virtual-device hiss at about −63 dBFS: shown. Voice from the start: never shown. Speech after 2 s: never shown. A short word then 5 s of silence: never shown. Silence for 4 s then voice: shown at 48000, cleared at 64640. Both suites also have a clock-only test and a name-shortening test. | `testdata/voice-activity-cases.json`, `macos/Tests/TypelessCoreTests/LatencyTests.swift`, `windows/tests/TypelessCore.Tests/LatencyTests.cs` |
| Level source | The detector reads the existing level path: `recorder.onLevel` / `OnLevel` → `hud.model.push(level:)` / `Hud.Model.Push`. `push` now also feeds the watch. A one-shot timer at 3.05 s covers the case where no level arrives at all. **No `AudioRecorder*` file is touched.** | `HUD.swift` (`HUDModel`), `Session/HudModel.cs` |
| Capsule line (macOS) | The line goes where the live preview would be: above the capsule at the bottom of the screen, below it at the top. It only shows while recording, and only when there is no preview text, so a running preview always wins and is unaffected. It uses the notices' style (`noticeStyle()`: 13 pt medium, 16/12 padding) on the same glass capsule as the preview. It reads: orange `mic.slash.fill` + "No sound from {device}" (one line) + "·" + a **Change** button in `Brand.voice`. The panel takes clicks over that line too: `noticeFrame` is next to `capsuleFrame` in `updateMouse`. VoiceOver announces the line when it appears. | `macos/Sources/OpenTypeless/HUD.swift` |
| Capsule line (Windows) | The line goes in the capsule window where the preview line would be, with the same extra 26 dips. It reads: orange mic glyph + text (13 pt medium, max 290 dips, ellipsis) + "·" + **Change** in `Brand.VoiceBrush`. It is tappable without activating the window. Narrator announces it. There's no mic-off glyph in the app's icon font, so it uses the mic glyph in orange. | `windows/src/OpenTypeless/UI/HudWindow.cs` |
| Change | The session cancels the recording as Esc would, because it has heard nothing. Then Settings opens and **lands on General › Microphone › Input device**. macOS: the `openSettings` notification takes optional `section`/`row` keys, and `AppDelegate` lands on them instead of the page's setup issue. Windows: a new `LandSettingsRequested(page, section, row)` event, handled in `App.xaml.cs`. | `SessionController.swift` (+19 lines), `AppDelegate.swift`, `Session/SessionController.cs` (+25 lines), `App.xaml.cs` |
| Device name | Read from the list already read off the main/UI thread (`SystemStatus.shared.snapshot` / `MicrophoneList.Last`): the opened device, else the default. It's only read when the line is about to show. If the name isn't known, the line says "No sound from the microphone". No CoreAudio or MMDevice call runs on the main thread. | both `SessionController`s |
| Stop | `HUDController.show` / `HudController.Show` with any phase other than recording stops the watch. That covers release, Esc, errors and hidden. | `HUD.swift`, `HudWindow.cs` |
| Log | Short `hud` lines: `no-sound notice shown: nothing from {device} for 3s`, `no-sound notice cleared: sound arrived`, `no-sound notice cleared: recording ended`, `no-sound notice: Change`. | `HUD.swift`, `HudModel.cs`, both `SessionController`s |
| Snapshots | New `hud-nosound.png` on both apps, captured after `hud-top`. macOS: "MacBook Pro Microphone", rendered at 420 × 124 because the line has the notices' padding, which matches the real panel's height (`HUDController.size`). The other HUD pictures still render at 420 × 110 through the same code path. Windows: "Microphone (Realtek(R) Audio)", shortened by `DisplayName`. `HUD_STATES` gains `nosound`. There is a new test, `test_no_sound_capsule_is_pictured_by_both_apps`, and the inventory counts go 59 → 60 and 39 → 40. | `UISnapshots.swift`, `UI/UISnapshots.cs`, `scripts/ci/check_snapshots.py`, `scripts/ci/test_checks.py` |

i18n: 3 new keys, each with 7 translations: "No sound from {0}", "No sound from the microphone", and "Choose another
microphone" (the Change button's accessibility hint). German uses du ("Wähle ein anderes Mikrofon"). "Change" already
existed. `TranslationsJSON.swift` was regenerated.

## Existing pictures

With no silent device, the view trees produce the same output as before:
- macOS: the preview branch is unchanged. The new `else if` adds nothing when `silentDevice` is nil. The HUD loop moved into a local `saveHUD` with the same size and backdrop.
- Windows: `Render` builds the same stack when the preview shows, and the bare row otherwise. `Resize` adds `PreviewDips` only for the preview, as before, or for the new line.

## Tests run here

- `dotnet test windows/tests/TypelessCore.Tests --nologo`: 651 passed, 9 skipped, 0 failed.
- `python3 i18n/check.py`: 901 strings, 0 problems.
- `python3 scripts/ci/test_design_tokens.py`: 32 OK.
- `(cd scripts/ci && python3 -m unittest discover -p 'test_*.py')`: 117 tests, OK (after updating the three inventory counts: 59 → 60, 39 → 40 twice).
- Swift and WinUI were not built here; CI builds them.

## Risks and notes

- **Floor choice.** The order says "the voice-activity floor", so the floor is 0.004 RMS. A working mic in a very quiet room, with the speaker silent for the first 3 s, will also show the line until they speak. It clears with the first word, never comes back in that recording, and doesn't touch the audio. If this turns out to be annoying, a lower floor (about 0.001) would catch only dead or muted inputs.
- **Change cancels the recording** (as Esc does) before opening Settings. The order only says it opens General › Microphone, but a recording on the wrong mic has nothing to keep, and leaving it running in the background while Settings is open would be worse. Esc's own rules still apply (e.g. a long recording is kept in History).
- **Swift build risks.** `guard let self` inside the `Task` in `AppDelegate`'s observer. The local `saveHUD` function calls the static `save` unqualified. `HUDModel.noSound` is a `@MainActor` static used from a `View` body. `DispatchWorkItem { [weak self] in self?.checkSound(level: nil) }` in a `@MainActor` class uses the same pattern `HUDController.show` already uses.
- **WinUI build risks.** `HudModel` now uses `Microsoft.UI.Dispatching` and `System.Diagnostics` (both are imported). `AccessibilityView.Raw` is in `Microsoft.UI.Xaml.Automation.Peers`, which `HudWindow.cs` already imports.
- On Windows, a long Japanese or Korean message with a 24-character device name can still end in "…" at 290 dips. That would only be reported in `trimmed.txt`; the snapshot device's name should fit in en, de and fr.
