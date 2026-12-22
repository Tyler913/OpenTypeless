# Round 24 batch B report: files and History (WO-159, WO-162, WO-163, WO-164)

*Branch `claude/round-24b`. It isn't pushed, and the version isn't bumped (still 3.20.0; the release merge sets 3.21.0).
Swift wasn't compiled here, so CI is the first compile of every Swift line below. The Windows app was type-checked on
Linux with the stub targets.*

An earlier worker was cut off. It left an uncommitted draft of `Subtitles.cs` and a new `Graphemes.cs`:
- I kept its short-cue join, `Block` / `Layout`, the first-scalar sentence ends and `Graphemes`.
- I rewrote its timing step. The draft didn't keep the drift bound: a cue that started late, after a cue before it that
  ran long, could still end more than 1 s past its chunk's end.
- I ported all of it to Swift.

## Commits

| Commit | What |
|---|---|
| `ec17793b` | WO-159: subtitles don't drift on short sentences; characters counted as Swift counts them |
| `804a0dfc` | WO-162 (Core): `Subtitles.timestamped`, text and Markdown with timestamps |
| `8b8e8bb6` | WO-163 (Core): `HistoryMenus.more`, one order for History's More menu |
| `fa1a59fe` | WO-162, WO-163: both History pages draw the More menu from `HistoryMenus`, with one Export ›; strings |
| `282c7281` | WO-164: long kept versions drawn from a short prefix while folded, keyed cheaply |
| `61cda9aa` | `WINDOWS-PORT.md`: the ⋯ menu with Export › |

## WO-159: subtitles that don't drift, and characters counted the same way

**The rules, in the order they apply** (`Subtitles.cues`, the same on both apps; the doc comment lists them):
1. Each sentence is cut into cues of at most `maxLines` lines.
2. Each cue gets a share of its chunk's time, by its number of characters.
3. **Short cues join.** A cue whose share is under 1 s joins the next cue of its chunk. The chunk's last cue joins the cue
   before it instead. A join happens only if the two cues' words, laid out again, fit in 2 lines. Then the shares are
   worked out again. This repeats until no short cue can join.
4. **Start and end.** A cue starts at the later of its share's start and the previous cue's end, so cues never overlap.
   It ends at the later of its share's end and its start + 1 s, but never more than 7 s after its start.
5. **Drift bound.** A cue ends at most 1 s after its chunk's end, minus 500 ms for each cue of the chunk still to come,
   so each of those still has room for its floor.
6. **Floor.** A cue lasts at least 500 ms (`floorMilliseconds`). If the floor and the bound can't both hold, the floor
   wins. That only happens with a tiny chunk of long text that can't join, right after a chunk that ran long, and none of
   the cases does it.

**Parity:**
- **Characters.** On Windows they now come from `Graphemes`: .NET text elements, plus Unicode 15.1's GB9c, which joins an
  Indic conjunct such as क्ष into one character the way Swift's `Character` does. .NET 10 counts "क्ष" as 2 and
  "क्षत्रिय" as 5. `Graphemes` counts them as 1 and 3, as Swift does.
- **Sentence ends and closers.** Both apps now check a character's first scalar, so `Really?︎` (U+FE0E after the `?`)
  ends a sentence on both. Before, Swift compared whole `Character`s, so it didn't end one there.
- **Cues** now carry `chunk` and `endsSentence`, which WO-162 needs. Both are defaulted, so existing calls still build.

**Changed existing case: one.** In `CJK split by characters at sentence ends`, "谢谢！" (a 750-ms share) now joins
"请大家准时参加。". The result is cues 0–6250 and 6250–9000 ms, where before there were three cues ending at 9250 ms,
250 ms past the chunk.

**New cases** in `subtitle-cases.json`, each with exact SRT and VTT:

| Case | What it shows |
|---|---|
| `short sentences in one chunk` | 20 × "Yes." in 10 s gives 10 cues of 1 s; the last ends at 10.000 s (the order asked for ≤ 11 s) |
| `short sentences then a long one` | "Yes. No. Right." joins into one cue of 1578 ms |
| `a 0.3-s chunk after a full one` | "Right." is shrunk to 645 ms, so it ends at exactly the chunk's end + 1 s |
| `Hindi with a conjunct counts it as one character` | 42 characters with GB9c, so one line; 46 text elements would break it |
| `a ZWJ family emoji is one character` | the line breaks after "we all" |
| `a flag is one character` | the same, with flags |
| `a terminator with a variation selector ends a sentence` | `Really?︎` ends a sentence |
| `a combining accent at a line's end` | `café` with U+0301 ends a 42-character line |

There's also a new `graphemes` list: 8 texts and their character counts. Swift checks `String.count`, and Windows checks
`Graphemes.Count`.

**Checks both `SubtitleTests` now run on every case:**
- no two cues overlap;
- each cue lasts at least 500 ms and at most 7 s;
- each cue ends no later than its chunk's end + 1 s.

## WO-162: a transcript with timestamps

**`Subtitles.timestamped(cues:format:title:)`**, in Core on both apps:
- **Where a paragraph starts:** at a new chunk, or after a cue that ends a sentence once the paragraph spans
  `paragraphSeconds` = 30 s.
- **Each paragraph:** `[hh:mm:ss] ` (cut down to the second), then the text. Lines and cues are joined by a space, except
  next to a Chinese or Japanese character.
- **`.text`:** a blank line between paragraphs, and "" when there are no cues.
- **`.markdown`:** a `# <stem>` line, then `**[hh:mm:ss]** text` for each paragraph. The characters `\ ` * _ [ ] #` are
  escaped. I added `\` to the order's list, so a backslash in the text stays literal.

The `title:` argument is new: it's the file's stem, for the Markdown heading. All output uses `\n` line ends and the
invariant culture (`Pad` is invariant), with no BOM. On Windows the bytes come from `UTF8Encoding(false)`.

**Cases (`timestamped`, exact bytes):**
- one chunk;
- a 70-s chunk, split at 00:00:34;
- two chunks;
- past an hour (00:59:59, then 01:02:05);
- Markdown escaping (title `Notes\_v2 \#1`);
- CJK, with no spaces added;
- no cues (`""`, and `# Empty\n`).

**Menu items as built**, under History › a file's ⋯ › Export ›:
- **"Text with timestamps…"** saves a `.txt` file:
  - macOS: `HistoryPage.swift:1465` (`exportEntry`) → `exportTimestamped`, `:1541`;
  - Windows: `HistoryPage.cs:3093` (`MoreEntries`) → `ExportTimestamped`, `:3160`.
- **"Markdown with timestamps…"** saves a `.md` file, through the same code.

Both save under the source file's stem, through `Exports`, off the main thread. The text comes from the transcript's
chunks, never from a mode's text. The items are enabled under the same rule as subtitles: the file has `chunkTimes`. The
macOS save dialog's type is `Exports.timestampedType`.

## WO-163: one Export › in History's ⋯ menu

**`HistoryMenus.more(isFile:hasTranscript:modesOn:hasTimes:hasAudio:)`**, in Core on both apps
(`HistoryMenus.swift`, `HistoryMenus.cs`), builds the menu in sections with a divider between them:
1. **Actions:**
   - a dictation: Clean up again ›, Translate into ›, and As a mode › while a mode is on (that last one was already
     there, so nothing is lost);
   - a file: As a mode ›.
2. **Export ›:**
   - a file's Subtitles (SRT)…, Subtitles (VTT)…, Text with timestamps… and Markdown with timestamps…;
   - when the file kept no times but still has its recording, those 4 are dimmed, with a dimmed "Re-transcribe this file
     to get timed exports" above them;
   - then a divider and Recording (WAV)…, the old Save recording…. "Save recording…" is kept as its accessibility label
     (macOS `.accessibilityLabel`, Windows `Ui.Label`).
3. **Show recording in Finder / File Explorer.**

There's never an empty menu, an empty submenu, or a divider at an end. A test checks all 32 combinations of the inputs.
`RedoMenu.showsMore` on macOS, and `More(...).Count > 0` on Windows, follow it.

**The rendering loops:**
- **macOS:** `HistoryPage.swift:1410` (`ForEach(moreItems…)`) → `moreEntry` `:1431` → `exportEntry` `:1465`.
  `RedoMenu.more` is at `:2644`.
- **Windows:** `HistoryPage.cs:2761` (`RedoMenu.More`, `RedoMenu.cs:40`) and `:2776` (`foreach (var entry in
  moreItems)`) → `MoreEntries` `:3093`. Each call makes new items, because a WinUI item can have only one parent.
- The ⋯ button's check mark after a save works as before. On Windows the `ShowSaved` local is passed down to the
  Recording (WAV)… item.
- `RedoMenu.Items` (which the tray panel uses, batch C's file) is unchanged. It's now built from the new
  `CleanUpItem` / `TranslateItem`.

**`history-menu-cases.json` has 11 cases:**
- dictations:
  - with audio;
  - without audio;
  - with a mode on;
  - failed, with audio;
- files:
  - with times;
  - with times and a mode on;
  - with times and no audio;
  - an older file with audio;
  - no audio and no mode on (empty);
  - no audio with a mode on;
  - still transcribing, with audio.

Every 3.20.0 item is in them: Clean up again, Translate into, As a mode, Save recording (as Recording (WAV)…) and Show
recording. So are round 23's subtitle items.

**Strings:**
- **Replaced in place:**
  - "Export subtitles" → "Subtitles (SRT)…";
  - "From the transcript" → "Subtitles (VTT)…";
  - "Re-transcribe this file to export subtitles" → "Re-transcribe this file to get timed exports".
- **Added:** "Text with timestamps…", "Markdown with timestamps…", "Recording (WAV)…" and "Couldn't export the text".
- All 7 languages are filled. The total is 1135, up from 1131. The submenu reuses the existing "Export" string.

## WO-164: long versions drawn cheaply

**`RedoVersions.display(_:)`** returns a `VersionDisplay`, in Core on both apps:
- **`key`:** `<ms or ->:<UTF-8 length>:<FNV-1a 64, 16 hex digits>`. Windows hashes the UTF-8 as it encodes it, with no
  copy.
- **`folds` and `scrolls`:** from one walk of the text that stops once it's past 16 lines. They're equal to the old
  `folds` / `scrolls`, and the tests check that on every case.
- **`preview`:** the shortest prefix that covers 7 whole estimated lines, at most 7 × 70 = 490 characters, cut at a
  character boundary. `foldedLines` is 6 in the code; the order said 4.
- **Line ends:** "\n" and "\r\n" both end a line.

**How the pages use it:**
- A folded version draws `preview`, and the line limit still adds "…".
- "Show all" swaps in the whole text. On Windows it's set on the same `TextBlock` before it moves into the scroll box.
- Copy and Use this version still use the whole text.
- macOS keys `unfoldedVersions` by `display.key`.
- Code: macOS `HistoryPage.swift:1641`, `:1661`; Windows `HistoryPage.cs:1521`, `:1532`.

**Cases (`display`): 10.** They cover a short version, 7 short lines, long paragraphs, 60,000 characters, one long
paragraph, CJK, the same text at two times, the same time with different text, and no time. Each case has its exact key,
`folds`, `scrolls` and `previewLength`. All 10 keys differ.

**Tests:**
- `APreviewIsBounded` / `aPreviewIsBounded` always runs: the preview is ≤ 490 characters and is a prefix of the text.
- A Windows `PerformanceFact`, `DrawingThreeLongVersions` (Category Timing, so it stays off the coverage leg): three
  60,000-character versions run through `display`. In Release here it takes **1.5–2.5 ms** in the test (about 1 ms
  warm), against a budget of **5 ms**.
- `Fnv1a` is marked `AggressiveOptimization`, so it's already optimised the first time History draws a detail.

`history-redone-en.png` should come out unchanged: its sample versions are short, so `preview` is the whole text.

## Checks (Linux, at the branch head)

| Check | Result |
|---|---|
| `python3 i18n/check.py` (twice) | First run regenerated `TranslationsJSON.swift` (committed). Second run: 1135 strings, 7 languages, 0 problems |
| `python3 scripts/ci/test_design_tokens.py` | 32 tests OK |
| `scripts/ci` unittests | 162 tests OK |
| `dotnet test windows/tests/TypelessCore.Tests` | **813 passed**, 10 skipped, 0 failed (806 → 813; the new perf case is the 10th skip) |
| The new and changed suites under `tr_TR.UTF-8` / `de_DE.UTF-8` | 23 / 23 passed in each |
| Windows type-check (`-t:Compile`, stub targets) | 0 errors. The 4 warnings were there before this batch, in files it doesn't touch |
| Release perf, `DrawingThreeLongVersions` | 1.5–2.5 ms / 5 ms |
| `git diff --stat d2fae933 --` on `Prompts.swift`, `Prompts.cs` and both `AudioRecorder*` | empty |

I touched none of batch A's or C's files. Like every batch, this one shares `i18n/strings.json`: keys were replaced in
place or added after "Couldn't export the subtitles", with nothing reordered.

## Not done, and CI risks

- **Swift's grapheme counting (the main parity risk).** The Hindi case and `graphemes` both assume macOS 26's Swift
  runtime applies GB9c, so "क्ष".count == 1. Swift 6 implements Unicode 15.1's rules. If CI's runtime doesn't,
  `graphemesCountAsWindowsDoes` and the Hindi cue case fail on macOS. The fix would then be to drop GB9c from `Graphemes`
  and regenerate those two cases. Unicode 16 also extends the conjunct rule to more scripts than the six `Graphemes`
  knows; no case uses them.
- **Swift compile risks**, none of which I'm sure of:
  - the new `@ViewBuilder` functions with `switch` in `HistoryDetail` (`moreEntry` calls `exportEntry`, so there's no
    recursion in an opaque type);
  - the private `Block` struct holding the private `Unit` struct;
  - `String.UnicodeScalarView` appends in `escapeMarkdown`;
  - locals named `blocks` / `units` that shadow static functions. Every call to one of those functions is written
    `Self.`.
- **The macOS PerfBench mirror of `DrawingThreeLongVersions` isn't added.** PerfBench isn't on batch B's file list, and
  the order asked for Windows only.
- **The 5-ms budget** runs at roughly 2× its local time. A slow shared Windows runner could get close to it.
- **The menu isn't in any picture.** The order says so, and no picture changed. de / fr widths don't apply to menus.
- **The preview is cut by an estimate (70 characters a line).** In a column wider than that estimate, a folded preview
  could end before the 6th line without "…". "Show all" is still there, and the whole text is one click away.
