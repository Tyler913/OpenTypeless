# Round 22, batch C report: WO-142, WO-144, WO-145, WO-146 (branch `claude/round-22c`)

*Worker, 2026-12-22. From `../work-orders/round-22.md`. The core changes are tested on Linux. Swift and WinUI can't
build here, so CI is the first compile of the apps' Swift and the first run of their pictures. `Prompts.swift`,
`Prompts.cs` and `AudioRecorder*` aren't touched (empty diff), and the version isn't bumped.*

## WO-142: Redo keeps up to 3 earlier versions

- New core twins `RedoVersions.swift` / `RedoVersions.cs`. `EarlierVersion` holds the text and what made it (polished
  and inserted text, mode, target language, custom mode name and id), plus a label and a time. `RedoVersions.push`
  puts the text the entry had first, drops copies of the same text and of the current text, and keeps at most 3.
  `loaded` turns an old `redoneFrom` into one version, so old history files still load. `use` swaps a version with the
  current text. `label` names a version by its mode, "Translated · X", "As said" or "Clean-up · X". `folds` says when a
  long version shows folded (more than 6 lines of 70 characters).
- `DictationRecord` (both apps) gains `earlierVersions` and `versionLabel`. It still reads `redoneFrom` but never writes
  it. A redo keeps the earlier version with its label. "Use this version" (`useVersion` / `UseVersion`) puts that
  version back, keeps the text it replaces as the newest version, and copies the result. Nothing is sent or pasted.
- History shows "Earlier versions · n" in place of "Before the redo". Each version has a label and time, the text
  (folded when long, with "Show all"), Copy, and "Use this version".
- Cases: `testdata/redo-version-cases.json`, run by `RedoVersionTests` in both cores.
  `ProfileModeRunTests.RedoTwiceAndUseTheOriginal` covers the round trip.

## WO-144: a mode's request starts at the pause

- `speculationChanged` now splits. For a mode (the mode key, or an app profile's mode) it calls `speculateMode`;
  otherwise it calls the clean-up as before. `speculateMode` sends the request release would send: it uses the same
  `customRoutes` as a dictation, a redo and a file. Only one request goes per pause. The request is skipped when the
  transcript needs parts, when this month's spend is near the limit (`CustomModes.speculates`), or when no clean-up
  model is set up.
- At release, `ModeSpeculation.reuses` (core) checks that the transcript, the mode id and the instruction are the
  same, and that neither side has a translation. If so, the request already out is taken over (it's noted, and
  `polishHeadStart` is set). Otherwise it's dropped: cancelled, or billed if its answer is in. A mode switch, a
  reset or the cost write also drops it.
- If the request fails or falls back while recording, `modeSpeculationFailed` starts the clean-up of the same
  transcript at once. The fallback at release then takes that clean-up over instead of waiting.
- Cases: `custom-mode-cases.json` → `speculation`, `speculationSpend`. Tests: `CustomModeTests.AModeStartedAheadOfTime`
  and `ProfileModeRunTests.TheRequestStartedAtThePauseIsTheOneReleaseSends`.
- **Not done:** a CI `--mode` run through `run_dictation.py`. The CLI's `--transcribe-file --realtime` path doesn't go
  through `SessionController` or any speculation, so that run wouldn't exercise this code. The cases and the core
  tests are the evidence. `run_dictation.py`, `fake_provider.py` and `Automation.*` are untouched.

## WO-145: a mode on a transcribed file

- `CustomModes.fileTranscriptLimit` = 60,000 characters, with `fitsFile` and a `fileTooLong` message. A file record's
  More menu (both apps) offers "Redo as" your modes only. Clean-up and translation stay dictation-only. The menu shows
  a disabled reason when the transcript is too long. `redo` checks the limit again.
- A file's transcript is laid out with layout commands off, and no snippets are put in. `FileTranscriber` (both)
  clears the mode fields and `versionLabel` when a file is transcribed again.
- Cases: `custom-mode-cases.json` → `fileTranscriptLimit`, `fileTranscripts` (before/unit/count/after form, so the
  file stays small). Tests: `CustomModeTests.AModeOnAFile`, `ProfileModeRunTests.AFileRedoneAsSlotOnesMode`.

## WO-146: two new pictures

- `history-redone-en.png`: a redone record with two earlier versions, shown open, at the wide size. `apps-mode-en.png`:
  the Apps page with the mail profile's fold open and a mode chosen, at the default size. Both apps take both pictures
  (`UISnapshots`).
- `check_snapshots.py`: both are in the expected lists. `history-redone` is in the wide-size check, and
  `INK_BANDS["history-redone-en.png"]` checks the earlier versions' area. `test_checks.py` is updated and has a new test
  that both apps take both pictures.

## Strings

Seven new strings, all 7 languages filled: "Translated · {0}", "As said", "Clean-up · {0}", the 60,000-character
message, "Earlier versions · {0}", "Use this version", "Show all".

## Checks run

- `python3 i18n/check.py`, twice: 1118 strings, 7 languages, 0 problems. `TranslationsJSON.swift` was regenerated.
- `dotnet test windows/tests/TypelessCore.Tests`: 782 passed, 9 skipped, 0 failed.
- Windows `-t:Compile` with `EnableWindowsTargeting`: the only errors are XAML-generated names in `*.xaml.cs` (no
  stubs here). There's no error in any other file.
- `python3 -m unittest discover` in `scripts/ci`: 145 tests OK. `test_design_tokens.py`: OK.
- Swift: no toolchain here, so it isn't compiled or tested locally.

## CI risks

1. Swift compile: the new History views, the `withTaskCancellationHandler` capture, the nested `dressed` function and
   the disabled reason button.
2. The ink band for `history-redone-en.png` is estimated from the earlier history pictures. It may need moving.
3. The squeezed and clipped checks on the new pictures: the version labels, the version boxes, and the Windows menu's
   disabled reason item.
4. Windows `CaptureAppsMode` runs right after the wide resize back to the default size, so there's a timing risk.
5. History snapshots open "Earlier versions" in every picture. Only the sample record has versions.

## Merge notes

- Batch B's app-preferences line goes in `customRoutes`' `dressed` (Swift) / `Dressed` (C#). That's the one place every
  mode's request is built, including the one started at the pause.
- `FileTranscriber.swift` / `FileTranscriber.cs` are touched, but they're in no batch's list.
