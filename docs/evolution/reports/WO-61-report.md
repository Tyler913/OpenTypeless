# WO-61 report: Other audio while recording (keep playing, lower, mute, pause)

*Worker, 2026-12-20, branch `claude/wo-61`, from `e02900ea` (3.1.0). There's no version bump here because the
orchestrator does it. This is a feature, so it's a minor bump.*

General › While recording used to have a switch, "Mute audio while recording". That switch is now a pop-up called
**Other audio**:

| Platform | Choices |
| --- | --- |
| macOS | Keep playing · Lower volume · Mute |
| Windows | Keep playing · Lower volume · Mute · Pause |

Swift and WinUI can't be built in this container. The code follows patterns already in the repository, and CI is the
build.

## The macOS decision: no Pause

As the work order allows, the Mac ships Lower and Mute and leaves out Pause. I looked for a reliable public way to know
what is playing before sending the play/pause key, and found none:

- **MediaRemote** knows what's playing and can pause it, and Control Center uses it. But it is private, and since
  macOS 15.4 `mediaremoted` turns away clients that lack Apple's entitlement. The community workarounds (running the
  framework through `/usr/bin/perl`, AppleScript, injecting code) are hacks that break with OS updates.
- **The play/pause media key** (a posted system-defined event) is a *toggle*, and it goes to the "Now Playing" app. The
  app producing the sound may be a different one. If the sound comes from a call, a game or a browser tab that doesn't
  take the key, the key would *start* Music in the middle of a dictation. It would also resume something the speaker
  had paused on purpose.
- **CoreAudio's "is playing" properties** are public:
  - `kAudioDevicePropertyDeviceIsRunningSomewhere` on the default output;
  - per process since macOS 14.2: `kAudioHardwarePropertyProcessObjectList` with `kAudioProcessPropertyIsRunningOutput`.

  They only say that an output stream is open, not that sound is coming out. Browsers keep streams open for a while
  after pausing, calls keep them open, and our own start chime opens one. They also can't say which app the media key
  would reach. Combining them with the key is still a guess, and a wrong guess starts music.

If a Mac settings file carries `pause` (imported from Windows), the Mac does Mute and the menu shows Mute
(`OtherAudio.available(canPause:)`).

## What changed

### Core (shared by both apps)
- **`OtherAudio`** in `macos/Sources/TypelessCore/OtherAudio.swift` and `windows/src/TypelessCore/OtherAudio.cs`.
  - Choices: `keep`, `lower`, `mute`, `pause`.
  - `choices(canPause)` gives the menu.
  - `available(canPause)` turns Pause into Mute where pausing isn't possible.
  - `lowered(from:)` returns 30 % of the current volume, clamped.
  - `isStillLowered` has a 0.02 tolerance.
- **Migration, `stored(muteSwitch, choice)`.** The old `muteWhileRecording` switch is kept, and kept in step, for older
  versions. It works like `PolishStrength.stored`:
  - switch off → Keep playing;
  - switch on with no choice, or with an unknown one or `keep` → **Mute** (so old on → Mute);
  - otherwise the saved choice.

  Writing a choice saves `otherAudio` and sets the switch to `choice != keep`, so an older version still silences the
  sound in some way.
- **Settings file:** `otherAudio` is added to `SettingsTransfer.shared` as text on both platforms.
- **Settings search:** the row is now "Other audio", with the keywords lower, duck, volume, pause, 音量 and 暂停.

### macOS
- **`OutputMute.swift`:**
  - `start(_ choice:after:)` replaces `mute(after:)`.
  - Lower uses `kAudioHardwareServiceDeviceProperty_VirtualMainVolume`, the volume the menu bar slider sets, which also
    works on outputs that only have per-channel volumes.
  - The saved `Change` gets an optional `lowered`. Records saved before this still decode as mutes.
  - Restoring a Lower puts the volume back only if it is still the lowered value. A volume changed during recording
    stays.
  - The header comment explains why there is no Pause.
- **`Settings.swift`:** `otherAudio` combines the now-private switch with the new `otherAudio` key.
- **`GeneralPage.swift`:** a `SheetPopUp` row, like Capsule position.
- **`SessionController.swift`:** one line changed: `outputMute.start(settings.otherAudio, after: …)`. The existing
  restore in `stopCapture()` is untouched.

### Windows
- **`Audio/OutputMute.cs`:**
  - `Start(choice, delay)` replaces `Mute(delay)`.
  - Lower uses `IAudioEndpointVolume.Get/SetMasterVolumeLevelScalar`.
  - The marker file is either the endpoint ID alone (a mute, the old format, still read) or
    `lower / id / volume / lowered`.
  - **Pause** uses `GlobalSystemMediaTransportControlsSessionManager.RequestAsync()` and then `GetSessions()`. Every
    session that is `Playing` with `IsPauseEnabled` gets `TryPauseAsync()`, and each one that answers true is
    remembered.
  - Restore resumes only the remembered sessions that are still `Paused` and have `IsPlayEnabled`. An app the speaker
    played or stopped meanwhile is left alone.
  - The media controls are called on the thread pool. A restore during the delay cancels the pause. A restore while the
    pause is in flight waits for it, then resumes what it paused.
  - A pause is not kept across a crash, because resuming music at the next launch would be a surprise.
- **`Services/AppSettings.cs`:** an `OtherAudio` property replaces `MuteWhileRecording`, with the same migration.
- **`UI/Pages/GeneralPage.cs`:** a `ComboBox` row, like Capsule position, with an accessible name.
- **`Session/SessionController.cs`:** one line changed: `_outputMute.Start(_settings.OtherAudio, …)`.
- **`App.xaml.cs`:** `Quit` now calls `OutputMute.RestoreLeftover()`, as macOS's `applicationWillTerminate` already
  does. It undoes a lower or mute, and waits up to 1 s for apps being resumed.

### Restoring exactly once
Every path out of recording goes through `stopCapture()` / `StopCapture()`, which calls `restore()`:

- release;
- accidental tap;
- Esc / cancel (`cancel` calls `stopCapture` when capturing);
- keep-cancelled;
- errors that stop capture;
- quit (`stopForQuit`).

`restore()` cancels a pending start, then:

- clears the saved change *before* undoing it;
- on Windows, also takes the pause task out before resuming.

So a second call finds nothing left to do. The launch and quit `restoreLeftover()` calls are no-ops when nothing is
saved.

### Strings
All eight languages are added for "Other audio", "Keep playing", "Lower volume", "Mute" and the two help texts (macOS
and Windows). "Pause" already existed. The two old strings are removed. German uses du; French, Portuguese and Russian
use vous, você and вы.

## Tests
- `testdata/other-audio-cases.json` is read by `macos/Tests/TypelessCoreTests/OtherAudioTests.swift` and
  `windows/tests/TypelessCore.Tests/OtherAudioTests.cs`. It covers:
  - the migration table (old on → Mute, old off → Keep playing, unknown or `keep` with the switch on → Mute, switch off
    wins);
  - the switch written back for each choice;
  - `available`;
  - the choices per platform;
  - lowering and its tolerance.
- `dotnet test windows/tests/TypelessCore.Tests`: 636 passed, 9 skipped, 0 failed.
- `python3 i18n/check.py`: 0 problems (`TranslationsJSON.swift` regenerated).
- `scripts/ci/test_design_tokens.py` and the `scripts/ci` unittest discovery (including the settings-index check) pass.

## Risks
- **Windows Pause:**
  - It only reaches apps that publish System Media Transport Controls. Spotify, Edge, Chrome, Firefox and Media Player
    do. Many games and some players don't, and they keep playing.
  - Some apps answer `TryPauseAsync` true and take a moment to pause.
  - Unpackaged desktop apps can use the API (no capability declaration), but a corporate policy could block it. In that
    case it logs and does nothing.
- **Lower on macOS:** an output with no settable virtual main volume (some HDMI/DisplayPort outputs) can't be lowered.
  It logs and does nothing, while Mute still works there through the mute switch or the volume.
- **The 0.02 "still lowered" tolerance:** if the speaker nudges the volume by less than that during a recording, it is
  still restored.
- **macOS Pause:** it is not offered, so Superwhisper keeps an edge on the Mac.

## Manual checks for the owner
1. **Migration:** with the old "Mute audio while recording" on, update the app. General › While recording › Other audio
   shows **Mute**. With the switch off, it shows **Keep playing**.
2. **Lower:** play music at about 60 % volume and dictate. The volume drops to about 18 % after the chime, then returns
   to 60 % after the stop. Repeat, pressing a volume key mid-recording: the volume you set stays.
3. **Mute:** while music plays, the speakers are muted during the recording and unmuted afterwards. Speakers that were
   already muted stay muted.
4. **Pause (Windows):**
   - Spotify or a YouTube tab playing → it pauses after the chime and resumes after the stop.
   - Something paused beforehand stays paused.
   - With two players going, both pause and both resume.
5. **Cancel and error:** press Esc mid-recording, then try a recording that fails (for example with no network and no
   fallback). The sound comes back once each time, and nothing resumes twice.
6. **Quit mid-recording** from the tray or menu bar → the sound comes back (unmuted, volume restored, paused app
   resumed).
7. **Crash:** force-quit mid-recording with Lower or Mute. The next launch restores the volume or the mute.
8. **Very short tap** (shorter than the 300 ms chime delay) → nothing is lowered, muted or paused.
