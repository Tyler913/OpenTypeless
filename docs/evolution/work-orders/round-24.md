# Round 24 work orders (WO-157 onward)

*Judge 19a, 2026-12-22, from `../reviews/round-19a-judge.md` (a code review of round 23 merged on 3.20.0, before its CI
run). Every order lands on macOS and Windows together unless it says otherwise. The usual rules apply:*
- *Each new string gets its translations, and `python3 i18n/check.py` must pass.*
- *Run `dotnet test windows/tests/TypelessCore.Tests` and the `scripts/ci` unittests.*
- ***`Prompts.swift` / `Prompts.cs` stay byte-identical, and `AudioRecorder.swift` / `Audio/AudioRecorder.cs` stay
  untouched.** Each batch's report shows `git diff --stat d2fae933 -- macos/Sources/TypelessCore/Prompts.swift
  windows/src/TypelessCore/Prompts.cs macos/Sources/OpenTypeless/AudioRecorder.swift
  windows/src/OpenTypeless/Audio/AudioRecorder.cs` empty. `CustomModePrompt.*` isn't `Prompts.*`, but no order here
  changes it.*
- *No feature or setting is removed. A menu item that moves (WO-163) is still there, one level down. Old settings and
  history files still load.*
- *API keys, instruction text, per-app preferences, selected text and clipboard text are never logged.*
- *Nothing here needs a local Swift or WinUI build:*
  - *Swift compiles first on CI;*
  - *Windows' app is type-checked on Linux with the stub targets (`-t:Compile`);*
  - *Core logic is decided in `TypelessCore` with shared cases in `testdata/`, so the Windows tests prove it here and
    the Swift tests on CI.*
- ***Each batch writes its report** as `docs/evolution/reports/round-24{a,b,c}.md`, with the acceptance values and what
  wasn't done.*

Version effect (owner's rule): fix-only is a **patch**. UI changes or a feature are a **minor**. A whole-UI or logic
rethink is a **major**, and nothing here is one. **Rounds 23 and 24 ship together as 3.21.0.** The release merge sets
`macos/scripts/build-app.sh:28` and `windows/Directory.Build.props:6`.

**Many rounds, one CI run.** Each batch builds on its own branch and commits its orders one by one. It may loop several
times over its own orders (fix, re-read, add cases) before it pushes, and it pushes once, after the Linux checks pass. The
batches share no source file. They meet only in `i18n/strings.json`: add keys, never reorder, and merge by key. A string
that changes wording is replaced in place, as WO-149 did.

Still parked: **WO-102** (the Ask and follow-up eval; it needs the owner's key), WO-77 and WO-87 (both behind an eval).

## Batches

| Batch | Release alone | Orders | Kind | One line |
|---|---|---|---|---|
| **A** | minor (patch without WO-161) | WO-157, WO-158, WO-161 | fix / feature | Modes in the session: context read once and no wasted requests ahead of time, a first-token deadline that fits a long file, a model per mode |
| **B** | minor (patch without WO-162, WO-163) | WO-159, WO-162, WO-163, WO-164 | fix / feature / UI structure / performance | Files and History: subtitles that don't drift, a transcript with timestamps, one Export › in the ⋯ menu, long versions drawn cheaply |
| **C** | minor | WO-160 | UI polish | The panel: the app in front known from launch, the list fits the screen, the mode running here marked |
| **D** | none (eval) | WO-102 | eval | Unchanged; the owner's machine |

**Files by batch (no overlap):**
- **A:**
  - `macos/Sources/OpenTypeless/SessionController.swift`, `windows/src/OpenTypeless/Session/SessionController.cs`,
    `SessionController.Automation.cs`;
  - `macos/Sources/TypelessCore/CustomModes.swift`, `windows/src/TypelessCore/CustomModes.cs`,
    `testdata/custom-mode-cases.json`;
  - `HedgedPolish.swift` / `.cs` (a pass-through);
  - both `ShortcutPage`s;
  - `macos/Sources/OpenTypeless/Settings.swift` (`updateCustomMode`), `windows/src/OpenTypeless/Services/AppSettings.cs`
    (only if `UpdateCustomMode` needs it);
  - the mode tests: `CustomModeTests`, `ProfileModeRunTests`, both apps.
- **B:**
  - `macos/Sources/TypelessCore/Subtitles.swift`, `windows/src/TypelessCore/Subtitles.cs`, `testdata/subtitle-cases.json`,
    both `SubtitleTests`;
  - new `HistoryMenus.swift` / `HistoryMenus.cs` (`TypelessCore`), new `testdata/history-menu-cases.json`, new
    `HistoryMenuTests` (both);
  - `macos/Sources/TypelessCore/RedoVersions.swift`, `windows/src/TypelessCore/RedoVersions.cs`,
    `testdata/redo-version-cases.json`, both `RedoVersionTests`;
  - both `HistoryPage`s, `windows/src/OpenTypeless/UI/RedoMenu.cs`;
  - `macos/Sources/OpenTypeless/Exports.swift`, `windows/src/OpenTypeless/UI/Exports.cs`.
- **C:**
  - `macos/Sources/OpenTypeless/MenuPopover.swift`, `macos/Sources/OpenTypeless/AppDelegate.swift` (one line, at launch),
    `windows/src/OpenTypeless/UI/PopoverWindow.cs`;
  - `macos/Sources/TypelessCore/AppProfiles.swift`, `windows/src/TypelessCore/AppProfiles.cs`,
    `testdata/app-profile-cases.json`, both `AppProfileTests`.
- **All:** `i18n/strings.json`, by key.

Notes for the merge:
- WO-161 (A) adds `CustomMode.model`. B and C read `CustomMode` as it is, and its new field is defaulted, so their
  positional and labelled uses build unchanged.
- WO-162 / WO-163 (B) use `Subtitles.cues` after WO-159's change, in the same batch.
- No batch adds a picture. WO-161's Model row shows in the existing `keys-custom-mode-context-en.png` (the same fold), and
  WO-160's list in `popover-*.png`.

---

## Batch A: modes in the session

### WO-157 — A mode's context is read once, and no request starts ahead of time before it's in (fix, cost)

**Why** (`../reviews/round-19a-judge.md` §1, §5, §6)
- A request ahead of time is keyed with the context it has by then (`SessionController.swift:2106`,
  `speculativeModeContext` `:2221-2231`; `.cs:2318`, `:2447-2456`).
- A selection that comes in later is the norm in apps without an Accessibility / UI Automation selection, because the
  ⌘C / Ctrl+C fallback waits for the key to be let go of (`SelectedText.swift:93-97`).
- In those apps all 3 requests that WO-155 allows are dropped at release and billed: up to 3 mode answers paid for and
  thrown away on every dictation.
- The clipboard is read at every pause and again at release. On Windows each read can hold the UI thread up to 150 ms
  (`TextInserter.cs:514-522`).
- Windows never disposes `_modeSelectionCancel` (`SessionController.cs:2385-2387`, `:2461-2462`).
- The help says the text goes to "the clean-up provider", but the backup route gets it too
  (`SessionController.swift:1861-1863`, `.cs:2086`).

**Done looks like**
- **A shared rule.** `CustomModes.speculates(spend:started:contextReady:)` is also false while the mode takes a context
  that isn't in yet. `contextReady` is true for a mode with no context, and for the clipboard (it's in from the start).
  For the selection, it's true once the read has finished, with or without text.
  - A pause skipped for this reason doesn't count toward `speculationLimit`.
  - The session note says once per dictation: `mode request ahead of time waits for the selection`.
  - Both apps keep a "selection read done" flag next to `modeSelection` / `_modeSelection`, set when the read's task
    ends.
- **The clipboard is read once, as the recording starts** (where the selection read starts, `SessionController.swift:882-890`,
  `.cs:1005-1015`). That one value is what every pause and release use.
  - The read at stop (`:1108-1111`, `.cs:1229-1232`) and the read at each pause (`:2227`, `.cs:2453`) go.
  - The help changes to say the text is read as you start dictating.
- **Windows:** the selection read's token source is disposed with `DisposeWhenDone(_modeSelectionRead, cancel)` when it's
  dropped, never while `SelectedText.Read` can still use it.
- **The Context row's help, both apps:** "The selected text or the clipboard's text goes to the clean-up provider (and
  its backup, when one is set) with the instruction, as reference. It's read as you start dictating; a redo sends none."
  It replaces the old string in place, in 7 languages.

**Acceptance**
- `custom-mode-cases.json` → `speculationSpend` gains `contextReady`. The cases cover:
  - false at `started` 0 (no request);
  - true at 0 and at 2 (a request);
  - true at 3 (none, the limit).

  Both apps.
- A `ProfileModeRunTests` case, `ASelectionThatComesLateStartsNoRequestAhead`:
  - two pauses before the selection is in start no request;
  - after it's in, a pause starts one, and release adopts it (sent once in all, and the context is in that one request).
- `grep -n "NSPasteboard.general.string\|ClipboardSnapshot.ReadText" ` in the mode-context code of both
  `SessionController`s shows one call each. The report quotes them with file:line.
- The Windows type-check is clean, with no new warning.

**Kind / size** fix · S. **Version** patch. **Files** both `SessionController`s, `CustomModes.*`,
`testdata/custom-mode-cases.json`, both `ShortcutPage`s (the help string), `CustomModeTests`, `ProfileModeRunTests`,
`i18n/strings.json`.

### WO-158 — A mode on a long file gets a first-token deadline that fits its prompt, and a timeout says so (fix)

**Why** (§2)
- WO-149 gave a mode's request its own total cap, but the first-token deadline is still 10 s for every request
  (`PolishClient.swift:308`, `PolishClient.cs:370`).
- A 24,000-token prompt (WO-149's limit) on a queued or reasoning model can need longer before its first token, and
  `retriesTimeouts: false` (`CustomModes.swift:346`) doesn't retry it.
- The file then says only "Couldn't run".

**Done looks like**
- `CustomModes.firstTokenTimeout(transcript:) = min(45, 10 + tokenEstimate(transcript) / 1000)` seconds, in integer
  division, so a dictation under 1,000 tokens keeps exactly 10 s.
  - It's passed with `totalTimeout` through `HedgedPolish.run` (a new defaulted `firstTokenTimeout:` argument on both
    apps) to `polish(… firstTokenTimeout:)`.
  - Every mode's request uses it. The clean-up's own requests don't change.
- **The message:** `CustomModes.redoFailure(modeName:isFile:fallback:timedOut:)`. A redo on a file whose request ended in
  `APIError.timeout` / `ApiException` timeout says "“X” took too long to start answering — try again, or choose a faster
  clean-up model".
  - `runRedo` / `RunRedo` pass `timedOut` from the error they caught (`SessionController.swift` `runRedo`,
    `SessionController.Automation.cs:256-264`).
  - Anything else keeps WO-149's messages.

**Acceptance**
- `custom-mode-cases.json` → `modeFirstToken`, both apps with the same seconds:
  - 20 characters → 10;
  - 3,999 Latin characters (1,000 tokens) → 11;
  - 96,000 Latin characters → 34;
  - 60,000 CJK characters → 45 (the cap).
- A `ProfileModeRunTests` case: a mode's request on a long transcript is still answered after an 11-s first-token delay
  from the fake server (use the server's delay hook, or a smaller scaled case if the 11 s is too slow for CI; say which in
  the report). The same request with a 10-s deadline times out.
- `redoFailure` cases: timed out on a file gives the new message, timed out on a dictation gives "Couldn't run",
  truncated on a file gives WO-149's message.

**Kind / size** fix · S. **Version** patch. **Files** `CustomModes.*`, `HedgedPolish.*`, both `SessionController`s and
`SessionController.Automation.cs` (the message), `testdata/custom-mode-cases.json`, the mode tests, `i18n/strings.json`.

### WO-161 — Each mode can use its own model (feature, competitor: Superwhisper)

**Why**
- Superwhisper's modes each pick a model: a large one for "Meeting notes" on an hour of audio, a fast one for "Email
  reply" while you wait.
- Here every mode uses the clean-up model. A mode on a file (WO-145, WO-149) is exactly where a bigger model pays off,
  and where a fast one fails.
- The route builder is already the one function for every mode's request (`customRoutes`,
  `SessionController.swift:1856-1870`, `.cs:2080-2092`).

**Done looks like**
- `CustomMode.model: String?`. Nil means "Same as clean-up". It's saved under `"model"` only when set, as `"context"` is
  (custom `init(from:)` / `Decode` read a non-string or blank value as nil), so old files load and a mode without a model
  is saved as 3.21.0's first half saved it. `kept`, `updateCustomMode` and `Encode` keep it.
- **Keys & modes › a mode's fold:** a **Model** row under Context, as a pop-up.
  - Its first item is "Same as clean-up (<model's short name>)". Then come the clean-up provider's models, as the Models
    page's clean-up picker lists them (the same source; no second list to keep), then "Other…", which takes a model ID in
    a field.
  - The help says the model must be one the clean-up provider has.
  - This is one row, not a section.
- **The request:** `CustomModes.route(… model:)` sets the primary route's `options.model` when the mode has one. The
  backup route keeps the backup model.
  - The request at the pause, at release and in a redo all go through `customRoutes`, so they're the same.
  - `ModeSpeculation` gains `model` in its key.
  - The session note says `mode model: <id>`. The model ID is not secret.
- **Pricing and Usage** follow the model actually sent. The ledger already takes it from the route, and the report
  confirms it with file:line.
- **A model the provider no longer has** fails as any model would, then falls back to the clean-up (WO-124's path). The
  fold shows the stored ID as it is.

**Acceptance**
- `custom-mode-cases.json` → `modeModel`:
  - decode and encode (none, set, blank, a number);
  - `route` with and without a model, on primary and backup;
  - `speculation` with a different model → not reused.

  Both apps.
- A `ProfileModeRunTests` case: a mode with `model: "big"` sends `"model":"big"` on its request, and a mode without one
  sends the clean-up model.
- `keys-custom-mode-context-en.png` (both, the existing picture) shows the Model row under Context. There's no new
  `squeezed.txt` / `clipped.txt` line for it. Note in the report if WO-156's ink band needs to move.

**Kind / size** feature · M. **Version** minor. **Files** `CustomModes.*`, both `SessionController`s (`customRoutes`, the
note), both `ShortcutPage`s, `Settings.swift` / `AppSettings.cs` (keeping the field), `testdata/custom-mode-cases.json`,
the mode tests, `i18n/strings.json`.

Batch A alone: **minor** (WO-161 is a feature). Without WO-161: **patch**.

---

## Batch B: files and History

### WO-159 — Subtitles don't drift on short sentences, and both apps count characters the same at the edges (fix)

**Why** (§3, §4)
- `Subtitles.cues` gives every sentence at least 1 s and starts the next at its end (`Subtitles.swift:101-106`,
  `Subtitles.cs:87-93`). Twenty short replies in a 10-s chunk run to about 20 s, and every later cue of the file shifts.
- The apps split by Swift `Character`s vs .NET text elements, and test sentence ends by `Character` vs UTF-16 `char`
  (`Subtitles.swift:172-200`, `:253-262`; `Subtitles.cs:150-200`, `:249-275`). No case pins Devanagari, ZWJ emoji, flags or
  a terminator with a variation selector.

**Done looks like**
- **Short cues merge.** Within one chunk, a cue whose share is under `minMilliseconds` is joined to the next cue of the
  same chunk when the two fit in one cue: their units re-flowed at the line limit give at most `maxLines` lines. The
  chunk's last short cue joins the one before it on the same terms. Merging repeats until no short cue can merge.
- **A drift bound.** No cue of a chunk ends more than `minMilliseconds` after that chunk's end. Where the 1-s minimum
  would break that, the cue keeps its own share, but never under `floorMilliseconds = 500`. Cues still never overlap.
  Document the order the rules apply in.
- **Parity.** Add cases for:
  - Hindi with a conjunct (क्ष);
  - a ZWJ family emoji;
  - a flag;
  - `Really?︎` (U+FE0E after the terminator);
  - a word with a combining accent at a line's end.

  Where the apps disagree, make both count the way the cases say. Prefer Swift's `Character` semantics, and on Windows
  test terminators and closers on the text element's first scalar.
- The existing cases change only where the new rules apply. The report lists each changed case and why.

**Acceptance**
- `subtitle-cases.json` gains:
  - `short sentences in one chunk` (20 × "Yes." in 10 s; the last cue ends ≤ 11 s);
  - `short sentences then a long one`;
  - `a 0.3-s chunk after a full one` (the floor);
  - the 5 parity cases.

  Each has its exact SRT and VTT, and both apps are byte for byte.
- Both `SubtitleTests` also check, for every case:
  - no overlap;
  - each cue ≥ 500 ms and ≤ 7 s;
  - each cue ends ≤ its chunk's end + 1 s.

**Kind / size** fix · S. **Version** patch. **Files** `Subtitles.*`, `testdata/subtitle-cases.json`, both `SubtitleTests`.

### WO-162 — A transcribed file exports as text with timestamps (feature, competitor: MacWhisper)

**Why**
- After plain text and SRT, MacWhisper's most used file export is the transcript with a timestamp before each
  paragraph. It's what people paste into meeting notes and show notes.
- WO-153 made the cues. A paragraph view of them is a few lines of Core.

**Done looks like**
- `Subtitles.timestamped(cues:format:)`, Core, both apps:
  - **Paragraphs:** a new one starts at a chunk boundary, or at a sentence end once the paragraph spans
    `paragraphSeconds = 30` s or more.
  - **Each paragraph** is `[hh:mm:ss] ` followed by its cues' text with lines joined by a space.
  - **`.text`:** paragraphs separated by a blank line, `\n` line ends, no BOM.
  - **`.markdown`:** a first line `# <file stem>`, a blank line, then each paragraph as `**[hh:mm:ss]** text`. Markdown
    characters in the text (`* _ [ ] # \``) are escaped with `\`.
- **History › a file's ⋯ menu › Export ›** (WO-163): "Text with timestamps…" (.txt) and "Markdown with timestamps…" (.md).
  - They save through `Exports` (off the main thread, atomically), with the source file's name.
  - They're enabled under the same rule as subtitles (`exportsSubtitles`), and dimmed under it otherwise, from the
    transcript, never a mode's text.

**Acceptance**
- `subtitle-cases.json` → `timestamped`, exact bytes on both apps. It has:
  - one chunk;
  - a 70-s chunk split at a sentence after 30 s;
  - two chunks;
  - past an hour;
  - Markdown escaping;
  - CJK;
  - no cues (`.text` is "", `.markdown` is the title line alone).
- The report lists the menu items as built on both apps.

**Kind / size** feature · S–M. **Version** minor. **Files** `Subtitles.*`, `testdata/subtitle-cases.json`, both
`SubtitleTests`, both `HistoryPage`s, `RedoMenu.cs`, both `Exports`, `i18n/strings.json`.

### WO-163 — History's ⋯ menu gets one Export › and a clear order (UI structure)

**Why**
- A file's ⋯ menu now holds:
  - As a mode ›;
  - Export subtitles › with a dimmed header;
  - a dimmed reason item;
  - Show recording;
  - Save recording.

  With WO-162 it would gain two more export items.
- A dictation's menu holds Clean up again ›, Translate into › and the recording's items.
- Exports and actions are mixed, and the dimmed reason is a menu item that does nothing. MacWhisper and Superwhisper
  group exports under one Export submenu.

**Done looks like**
- **One shared order**, decided in Core as `HistoryMenus.more(isFile:hasTranscript:modesOn:hasTimes:hasAudio:)`. It
  returns the sections and items as ids, and both pages render the list:
  1. **Actions:**
     - a dictation: Clean up again ›, Translate into ›;
     - a file: As a mode › (while a mode is on).
  2. **Export ›:**
     - "Subtitles (SRT)…", "Subtitles (VTT)…";
     - "Text with timestamps…", "Markdown with timestamps…";
     - a divider;
     - "Recording (WAV)…", the old Save recording, moved here with its name kept as the item's accessibility label.
  3. **Show recording in Finder / File Explorer.**
- **For an older file with no times,** the timed items are dimmed, and the Export › submenu has one dimmed line at its
  top: "Re-transcribe this file to get timed exports". It replaces "Re-transcribe this file to export subtitles" in place.
  There's no separate top-level dimmed item any more.
- **Never an empty menu, and never an empty submenu.** Export › shows only when it has an enabled item or the dimmed
  timed items. `showsMore` follows `HistoryMenus.more(...)` being non-empty, on both apps.
- Save recording's check mark ("Saved" for a moment, round 9b) still shows, now on the Export › item's row, on Windows,
  and as macOS shows it today.

**Acceptance**
- `testdata/history-menu-cases.json`: dictation with and without audio, file with times, older file with audio, file
  with no audio and no mode on (empty), and file with no audio with a mode on. The ids and their order are equal on
  both apps (`HistoryMenuTests`).
- The report quotes both pages' rendering loops with file:line. No item that existed in 3.20.0 is missing from the cases.
- `history-redone-en.png` (both): unchanged. The menu isn't in a picture.

**Kind / size** UI structure · S–M. **Version** minor. **Files** new `HistoryMenus.*`, new
`testdata/history-menu-cases.json`, new `HistoryMenuTests` (both), both `HistoryPage`s, `RedoMenu.cs`,
`i18n/strings.json`.

### WO-164 — Long kept versions are drawn from a bounded prefix while folded, and keyed cheaply (performance)

**Why**
- A file's kept version can be 60,000 characters, and there are 3.
- Every time the detail is built:
  - `RedoVersions.folds` and `RedoVersions.scrolls` each walk the text by `Character`;
  - `unfoldKey` builds a key holding the **whole text** and hashes it;
  - the folded `Text` / `TextBlock` is handed all 60,000 characters to lay out with a line limit of 4.
- That's three 60 k-character layouts and six walks on each update of a detail the user is only scrolling past
  (`HistoryPage.swift:1566-1625`, `HistoryPage.cs:1515-1575`, `RedoVersions.swift:51-81`).

**Done looks like**
- `RedoVersions.display(_ version:) -> VersionDisplay`, Core, both apps:
  - `key`: the time in ms, the UTF-8 length and a 64-bit FNV-1a hash of the UTF-8, as text. The same text at two times
    still gives two keys.
  - `folds` and `scrolls`: from one walk that stops at `scrollLines + 1` estimated lines.
  - `preview`: the shortest prefix that covers `foldedLines + 1` estimated lines (at most `(foldedLines + 1) ×
    charactersPerLine` characters, cut at a character boundary).
- Both pages use it. A folded version draws `preview` (its line limit still cuts it, with "…"). Unfolded, it draws the
  whole text in WO-150's scroll box. Copy and Use this version still use the whole text.
- macOS keeps `unfoldedVersions` as a set of `display.key`.

**Acceptance**
- `redo-version-cases.json` → `display`:
  - short, long and 60,000-character versions;
  - the same text at two times (two keys);
  - the same time with different text (two keys);
  - CJK, and one long paragraph;

  each with `folds`, `scrolls` and `preview`'s length. Both apps.
- A Core performance test (Windows, in the existing `PerformanceTests` pattern, kept off the coverage leg as the others
  are, WO-129): `display` of three 60,000-character versions takes under 5 ms in all. A plain test that always runs checks
  that `preview` is at most `(foldedLines + 1) × charactersPerLine` characters.
- `history-redone-en.png` (both): unchanged.

**Kind / size** performance · S. **Version** patch. **Files** `RedoVersions.*`, `testdata/redo-version-cases.json`,
both `RedoVersionTests` (and the Windows `PerformanceTests` case, inside the test project), both `HistoryPage`s.

Batch B alone: **minor** (WO-162, WO-163). Without them: **patch**.

---

## Batch C: the panel

### WO-160 — The panel knows the app in front from launch, its list fits the screen, and the mode running here is marked (UI polish)

**Why** (§7)
- **The first opening can miss the app in front.** macOS makes `PanelFrontApp.shared` only when the panel's view is first
  built (`MenuPopover.swift:21`, `:547-560`). If OpenTypeless is in front then, the "In Mail: Email reply" line is
  missing until another app activates. Windows reads it at every opening (`PopoverWindow.cs:174`).
- **The list can outgrow a small screen.** With 6 modes and the front line, the tile adds about 200 pt. The panel has no
  scroller, so on a 1280 × 800 screen it can reach past the visible frame.
- **Nothing ties the line to its row.** The front line names a mode, but you have to find that mode's row in the list
  yourself.

**Done looks like**
- **macOS:** `_ = PanelFrontApp.shared` in `applicationDidFinishLaunching` (`AppDelegate.swift`), so it observes from
  launch. Nothing else changes in `AppDelegate`.
- **`PanelModeList.shown(count:screenHeight:) -> (rows: Int, more: Int)`**, Core, both apps:
  - all rows when the screen's visible height (points / DIPs) is at least 900;
  - 4 at 800 or more;
  - 3 below.

  It never shows more than `count`, and it shows "+ N more" when `more > 0`, which is a row that lands on Keys & modes ›
  Modes (the title's anchor). The list stays bounded, and is now bounded by the screen too.
  - The screen is the panel's own: `NSScreen` of the status item's window on macOS, the work area of the panel's monitor
    on Windows.
  - In the snapshots, use 1080 so the pictures show all 3 sample modes.
- **The row of the mode the front line names** gets a small filled dot before its name, in Keys & modes' hue, with the
  accessibility value "Runs in Mail". It adds no height. With no front line, there's no dot.

**Acceptance**
- `app-profile-cases.json` → `panelShown`: counts 0, 3 and 6 at heights 700, 800, 899, 900 and 1440. Both apps.
- `popover-*.png` (the seeded ones, both apps): the 3 sample modes, with the dot on Email reply's row and the front line
  uncut. No new `squeezed.txt` / `clipped.txt` / `trimmed.txt` line.
- The report quotes the launch line and the screen read with file:line.

**Kind / size** UI polish · S. **Version** minor (a screen changes). **Files** `MenuPopover.swift`, `AppDelegate.swift`,
`PopoverWindow.cs`, `AppProfiles.*`, `testdata/app-profile-cases.json`, both `AppProfileTests`, `i18n/strings.json`.

Batch C alone: **minor**.

---

## Next round (not ordered)

- **WO-156's ink band** for `keys-custom-mode-context-en.png` is a guess that covers three rows. After the first CI run,
  narrow it to the Context row (and WO-161's Model row) from the picture.
- **Starting a mode from the panel's row** (Superwhisper's menu-bar mode switch): it needs a session entry point
  (`modeRequested(slot:)`), so one batch has to own both `SessionController`s and both panels.
- **Segment timing from the provider** (OpenAI / Groq `verbose_json` segments) for subtitles finer than a chunk.
- **Mode context from the screen** (Aqua Voice), once WO-157 makes the selection read cheap and the cost of context is
  understood.
- **A version's label uses today's strength** (from 18b): still needs the record to keep its strength.
- **macOS arm64 runner gap** and **Windows' French allowances:** as in 18a.
- **WO-102** is still parked. It needs the owner's key.
