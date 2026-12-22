# Round 23, batch B: WO-147, WO-150, WO-153

*Branch `claude/round-23b`, from `59b90780`. Not pushed, so there is no CI run. Swift wasn't compiled here (CI is the
first compile), and the picture values below are what the run must show. The version isn't bumped: batch B alone is
3.21.0 (WO-153 is a feature), and 3.20.1 without it.*

## WO-147: re-transcribing a file keeps the text it had

- `RedoVersions.keptBeforeRetranscribe(current:newTranscript:)` / `KeptBeforeRetranscribe`: true when the text isn't
  blank and isn't the new transcript (scalar by scalar / ordinal).
- Both `FileTranscriber`s (`FileTranscriber.swift:289-305`, `FileTranscriber.cs:289-306`):
  - before the transcript replaces anything, the record's text is taken with
    `record.currentVersion(label: record.currentLabel(strength: …))`. The strength is the record's profile's, as a redo
    takes it. Under a mode the label is the mode's name (its `versionLabel` or `customModeName`).
  - Once the record has the new transcript, `record.keep(earlier)` keeps it when the helper says so. That's the redo's
    path: bounded at 3, duplicates dropped, never the text the entry has now.
  - The same happens when a re-transcribe fails or is cancelled part way (`:265-277` / `:262-277`), before `rawText`
    becomes the partial transcript. If the record still has a mode's text there, `keep` drops it as the entry's own,
    so nothing is lost or doubled.
  - A stale `insertedText` is now cleared with the clean-up. Before, a redo's `insertedText` survived a re-transcribe
    and stayed the entry's text.
- Cases in `redo-version-cases.json` → `retranscribe` (8):
  - a mode's notes are kept;
  - a plain transcript equal to the new one isn't;
  - blank and empty texts aren't;
  - a fourth version drops the oldest;
  - a kept version equal to the new transcript goes;
  - notes kept before are kept once.
- `RedoVersionTests` (both apps) run the cases. They also replay the steps: a file run as a mode, then re-transcribed,
  has the mode's text as version 1. `use(0)` gives it back with `mode == "custom"` and the mode's name (its chip), and
  the transcript becomes version 1.

## WO-150: History's versions and More menu

- **The empty ⋯ menu (macOS):** `RedoMenu.showsMore(_:modesOn:)` (`HistoryPage.swift:2564`) is
  `applies || (appliesAsMode && modesOn) || offersSubtitles || hasAudio`. It's used at `HistoryPage.swift:1386` with
  `AppSettings.shared.customModes.contains(where: \.isOn)`. Windows' check is unchanged apart from WO-153's item:
  `redoes || fileModes.Count > 0 || subtitles || record.HasAudio` (`HistoryPage.cs:2760`). A file with no audio, while
  no mode is on, gets no menu on either app. A file with subtitles gets one.
- **Use this version during a redo:**
  - macOS: `.disabled(redoRunning)` with the tooltip "Wait for the redo to finish" (`HistoryPage.swift:1599`).
    `redoRunning` follows `controller.$redoing` through `.onReceive` (`:1561`), so the detail doesn't observe the whole
    controller.
  - Windows: the click checks `_controller.Redoing` first (`HistoryPage.cs:1540`). When it's set, "Wait for the redo to
    finish" shows in place of the row for 2 s (`SayWaitForTheRedo`), and nothing is called. The row and the note share
    one grid cell, so the row is as high as before while the note is hidden.
- **macOS' Show all key:** `unfoldedVersions` is a `Set<String>` of `RedoVersions.unfoldKey(version)`, the time in ms
  and the text (`HistoryPage.swift:1570`). It resets when the version count changes (`:1560`). New cases →
  `unfold` (5), including the same text at two times giving two keys.
- **A long version shown in full scrolls:** past `RedoVersions.scrollLines = 16` estimated lines (`scrolls`, counted as
  `folds` counts, with cases → `scrolls`, 5), the text sits in a box with a fixed height that scrolls inside it:
  - macOS: a `ScrollView` 16 × 17 pt high (`:1573`);
  - Windows: the `TextBlock` is moved into a `ScrollViewer` with `MaxHeight` 16 × 20 px when Show all is clicked
    (`HistoryPage.cs:1560`, `VersionScrollHeight` at `:1584`).

  Below 16 lines, Show all unfolds as before.
- **Pictures:** `history-redone-en.png` (both) should be unchanged. Its versions are short, so none folds or scrolls.
  Nothing new is shown while no redo runs, and the Windows row keeps its height. No new `squeezed.txt` /
  `clipped.txt` line is expected.

## WO-153: subtitles (SRT and VTT) from a file

- **Positions:** `TranscriptionPipeline.chunkTimes()` / `ChunkTimes()` returns each chunk's start and end in seconds,
  by index, as the chunker cuts it (before silence is trimmed off what's sent). It's noted under the lock in `append`
  and for the tail in `finish`. This is positions only: no audio code changes, and `AudioRecorder*` isn't touched.
- **Record:** `chunkTimes: [ChunkTime]?` / `List<ChunkTime>? ChunkTimes` (`{"index","start","end"}`) is optional and
  not written when null, so older records load. Only `FileTranscriber` sets it, on a finished transcript, and a
  re-transcribe replaces it.
- **`Subtitles` (new, `TypelessCore`, both apps):**
  - `cues(chunks:texts:)` builds cues per chunk from the **transcript** (`chunkTexts`), never from a mode's rewrite.
  - It splits at sentence ends (`. ! ? … 。！？`), and a closing quote or bracket goes with its sentence.
  - A cue has at most 2 lines of 42 characters. Text that's more than half CJK gets 16-character lines: Chinese and
    Japanese are split by characters, Korean at spaces, and punctuation never starts a line.
  - Each cue's time is its share of the chunk by characters, in whole milliseconds with integer arithmetic. A cue then
    starts no earlier than the previous cue's end, lasts at most 7 s and at least 1 s.
  - `srt` (`00:01:02,500`, numbered) and `vtt` (the `WEBVTT` header, `00:01:02.500`) use `\n` line ends and no BOM.
    SRT turns `-->` in the text into `->`. WebVTT writes `& < >` as entities.
  - `fileStem` is the source file's name without its extension.
- **`testdata/subtitle-cases.json`** has 16 cue cases, each with its exact SRT and VTT:
  - one chunk;
  - two sentences sharing a chunk;
  - a long sentence split in two (the first capped at 7 s);
  - two 42-character lines;
  - CJK by characters;
  - a closing 」 kept with its sentence;
  - a 0.4-s chunk padded to 1 s, with the next cue moved to start at 1 s;
  - an empty chunk skipped, and a text with no time skipped;
  - the 7-s cap;
  - past an hour;
  - markup and arrows;
  - Korean;
  - Chinese with a Latin word;
  - a word longer than a line;
  - chunks out of order, with spaces collapsed;
  - no chunks.

  The file also has timestamps and 7 file-name stems. Both `SubtitleTests` compare the files byte for byte (Swift by
  UTF-8 bytes).
- **Pipeline test** (both `SubtitleTests`): 40 s of steady sound written as a WAV and fed through
  `FileTranscription.feed` gives two chunk times. The first starts at 0 and ends where the second starts (at most
  28 s), and the second ends at the audio's end, within one block. Its cues fall within the audio.
- **History › a file's ⋯ menu**, as built:
  - **Export subtitles ›**
    - *From the transcript* (a dimmed header: a `Section` on macOS, a disabled item on Windows)
    - **SRT…**
    - **VTT…**
  - For a finished file with `chunkTimes` (`RedoMenu.exportsSubtitles` / `ExportsSubtitles`), the submenu is enabled.
  - For an older file whose recording is still there (`offersSubtitles` / `OffersSubtitles`), the submenu is dimmed,
    with a dimmed "Re-transcribe this file to export subtitles" under it. An older file with no audio can't get times,
    so it shows nothing.
  - Saving goes through `Exports` (`chooseDestination` + `write` on macOS, `Exports.Save` on Windows). The file is
    made and written off the main thread, atomically. The default name is the source file's name with `.srt` / `.vtt`,
    and a failure shows "Couldn't export the subtitles".
- No new picture: the ⋯ menu isn't in one.

## Strings

Five new keys, all seven languages:
- "Wait for the redo to finish"
- "Export subtitles"
- "From the transcript"
- "Re-transcribe this file to export subtitles"
- "Couldn't export the subtitles"

"SRT…" and "VTT…" are format names and aren't translated.

## Checks run here

- `python3 i18n/check.py`: 1125 strings, 7 languages, 0 problems. The first run regenerated `TranslationsJSON.swift`,
  which is committed.
- `python3 scripts/ci/test_design_tokens.py`: 32 tests OK.
- `(cd scripts/ci && python3 -m unittest discover -p 'test_*.py')`: 157 tests OK (308 s).
- `dotnet test windows/tests/TypelessCore.Tests`: 798 passed, 9 skipped, 0 failed (788 before). The new redo and
  subtitle tests also pass under tr_TR, de_DE and zh_CN.
- Windows type-check (`-t:Compile` with the stubs): succeeded. The only warnings are the 4 that were there before (CS8602 in `SessionController.cs`, three CS0108).
- `git diff --stat origin/main --` `Prompts.swift`, `Prompts.cs` and both `AudioRecorder*`: empty.

## Not done / risks

- **Swift is uncompiled.** The new code is plain:
  - `Subtitles.swift` has no closures that capture `self` and no generics. The local names `pieces`, `cueLines` and
    `result` avoid shadowing the static functions.
  - The risks are in `HistoryPage.swift`:
    - two `.alert` modifiers on the detail;
    - `Button("SRT…")` in a `Section` inside a nested `Menu`;
    - `.help(cond ? L(…) : "")`;
    - `.onReceive(controller.$redoing)`, the same pattern `FileTranscriber` uses on `$state`.
- macOS' scroll box has a fixed height. The 16-line estimate runs long, so a text just past it can leave a few blank
  lines at the box's foot. Windows uses `MaxHeight` and fits.
- Cue timing is by chunk, as ordered. Within a chunk, a sentence's time is its share by characters, not by what was
  said when. A long sentence's first cue is cut at 7 s and can leave a gap before the next.
