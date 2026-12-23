# Round 19a judge: code review of round 23 (WO-147 to WO-156) on top of 3.20.0, both apps

*Judge 19a, 2026-12-22. **Code-only round.** This branch hasn't been through CI since 3.20.0, so there are no pictures of
round 23 and nothing here is scored. Each finding says what a user would see. I read:*
- *`reviews/round-18b-judge.md`, `work-orders/round-23.md`, `reports/round-23{a,b,c}.md`;*
- *`git log --oneline d2fae933..HEAD` (18 commits, the three batches and their merges) and `git diff d2fae933..HEAD` in full
  for both `SessionController`s, `SessionController.Automation.cs`, `CustomModes.*`, `CustomModePrompt.*`,
  `HedgedPolish.*`, `PolishClient.*`, `Subtitles.*`, `TranscriptionPipeline.*`, both `FileTranscriber`s, both `History`s,
  both `HistoryPage`s, `RedoMenu.cs`, `Exports.swift`, `MenuPopover.swift`, `PopoverWindow.cs`, `AppProfiles.*`, both
  `ShortcutPage`s, both `UISnapshots`, `Settings.swift`, `ci.yml`, `check_snapshots.py`, and the new and changed Swift
  tests.*

*Run here (Linux), at `0eafc49e`:*
- *`dotnet test windows/tests/TypelessCore.Tests`: **806 passed**, 9 skipped, 0 failed. That's 788 + 6 (A) + 10 (B) + 2 (C),
  so no batch's tests were lost in the merge;*
- *`python3 i18n/check.py`: **1131 strings** (1120 + 5 + 5 + 1), 7 languages, 0 problems. There are no duplicate keys in
  `strings.json`, and `TranslationsJSON.swift` is current (the check left the tree clean);*
- *`git diff --stat d2fae933..HEAD` of `Prompts.swift`, `Prompts.cs` and both `AudioRecorder*`: empty.*

*Swift wasn't compiled, as usual. CI is the first compile of every line below. The Windows app wasn't type-checked again
at the merged head. Each batch did that on its own branch, and the batches share only `strings.json`.*

## Summary

Round 23 merged cleanly:
- Each batch kept to its own files (`Settings.swift` was the one file outside A's list, and no other batch touches it).
- `CustomMode` gained a defaulted last field on both apps, so B's and C's positional uses still build.
- WO-149 kept `fitsFile` / `FitsFile` / `fileTooLong` as they were named, so B's menu code needed no change.

The three risky parts are mostly right:
- **Subtitles** are byte-identical by construction. Both apps use integer arithmetic, the same character classes, the
  same order and the same escaping.
- **Context capture** is read only when the mode turned it on, and only its length is logged.
- **The panel list** is bounded at 6.

I found **no Swift compile hazard I'm sure of**, so I made **no direct fix**. I checked every new call against its
declaration (see "Compile hazards checked").

There is **one real cost bug** in WO-152 × WO-155, **one residual WO-149 gap** a long file still hits, one subtitle timing
flaw, and a handful of small things.

## Findings (bugs first)

### 1. A mode that takes the selection starts its requests ahead of time before the selection is in, and pays for them all (both apps) — **bug (cost), medium**

- `speculateMode` keys each request ahead of time with the context it has *by then*
  (`SessionController.swift:2106` → `speculativeModeContext`, `:2221-2231`; `SessionController.cs:2318` →
  `SpeculativeModeContext`, `:2447-2456`).
- For a selection mode, that is `modeSelection`, which is set only once `readModeSelection`'s task finishes
  (`SessionController.swift:2182-2198`, `.cs:2383-2410`).
- The read falls back to ⌘C / Ctrl+C **after the key is let go of** (`SelectedText.swift:93-97`). This happens in any app
  where Accessibility / UI Automation doesn't give the selection: Electron apps, many web editors, and most Windows apps
  without a TextPattern.
- So every pause in such an app starts a request keyed with `""`. At release the context is the selection, so
  `ModeSpeculation.reuses` is false, and the request is dropped and billed if it answered (`:1309-1313`, `.cs:1476-1480`). WO-155's cap
  makes that **3 wasted mode answers, up to 8,192 tokens each, on every dictation**, and Usage shows one.
- The same happens, rarely, with the clipboard. A pause reads the clipboard *now* (`:2227`, `.cs:2453`), and release
  reads it again at key-up (`:1108-1111`, `.cs:1229-1232`).
- On Windows each read is `ClipboardSnapshot.ReadText`, which can block the UI thread for up to 150 ms while another app
  holds the clipboard (`TextInserter.cs:514-522`, 10 × 15 ms). That's up to 4 reads per dictation.
- **Fix (WO-157):**
  - A mode whose context isn't in yet starts no request ahead of time, and that doesn't count toward the 3.
  - The clipboard is read **once**, as the recording starts, and that value is used at every pause and at release.
  - Windows disposes `_modeSelectionCancel` (finding 6).

### 2. A mode on a long file still has the 10-s first-token deadline, and a timeout isn't retried (both apps) — **bug (WO-149 gap), medium-low**

- WO-149 gave a mode's request its own **total** cap (`CustomModes.swift:349`, `.cs` `TotalTimeout`), passed through
  `HedgedPolish`.
- The **first-token** deadline is still `polishFirstTokenTimeout = 10` (`PolishClient.swift:308`, `PolishClient.cs:370`)
  for every request. A 24,000-token prompt (WO-149's new limit, about 90 minutes of English) can need more than 10 s
  before the first token arrives. That happens with a queued OpenRouter model, a slow provider, or a reasoning model that
  thinks before it writes.
- `RetryPolicy(maxAttempts: 2, retriesTimeouts: false)` (`CustomModes.swift:346`) doesn't retry it.
- **What the user sees:** "Couldn't run “Meeting notes” — the entry is unchanged" on the exact long files WO-149 was
  meant to make work. The message doesn't say why, because `redoFailure` explains only `.truncated`.
- **Fix (WO-158):**
  - `CustomModes.firstTokenTimeout(transcript:) = min(45, 10 + tokenEstimate / 1,000)` seconds, passed with the total
    cap, so a short dictation keeps 10 s.
  - A redo on a file that timed out says "“X” took too long to start answering — try again, or a faster clean-up model".

### 3. Subtitles: a run of short sentences drifts past its chunk (both apps) — **bug, low-medium**

- `Subtitles.cues` gives every sentence at least 1 s. It then starts the next one at the previous end
  (`Subtitles.swift:101-106`, `Subtitles.cs:87-93`).
- A chunk with many short sentences runs later and later. For example, "Yes. No. Right. OK. Sure." twenty times in a 10-s
  answer gives cues running to about 20 s, which pushes the next chunk's cues late too.
- Nothing caps the drift, so a subtitle file of a call with short replies can end up several seconds behind the audio.
- The cases don't catch it: the 0.4-s case has one sentence.
- **Fix (WO-159):**
  - Sentences whose share is under 1 s are merged into one cue (within `maxLines` × `lineLimit`) before the minimum is
    applied.
  - A cue never starts later than its chunk's end − 1 s, and the minimum shrinks to fit there.
  - New cases go in `subtitle-cases.json`.

### 4. Subtitles parity: graphemes and sentence ends are counted differently at the edges — **parity risk, low**

- **Characters.** Swift counts `Character`s (`Subtitles.swift:172-200`). Windows counts `StringInfo` text elements
  (`Subtitles.cs:271-275`). Both are UAX #29, but each follows its own Unicode version. Devanagari conjuncts (GB9c, Unicode
  15.1) and newer emoji ZWJ sequences may count differently, which changes where a line breaks.
- **Sentence ends.** `endsSentence` / `allIn` check Swift `Character`s against UTF-16 `char`s on Windows
  (`Subtitles.swift:253-262` vs `Subtitles.cs:249-255`). They agree on every case in the file, but no case has a
  terminator with a combining mark or a variation selector (`?︎`).
- **Fix (part of WO-159):**
  - add cases for Hindi, a ZWJ family emoji, a flag, and `?` + U+FE0E;
  - if the platforms disagree, Windows counts by `Rune`s grouped the Swift way, or both count by Unicode scalars.

### 5. Clipboard and selection go to the backup provider too, and the help doesn't say so — **privacy wording, low**

- `customRoutes` dresses **both** routes with the context (`SessionController.swift:1861-1863`, `.cs:2086`), so a hedged
  request sends the selection to the backup provider as well. That's consistent with the instruction and the transcript.
- But the Context row's help says "goes to the clean-up provider" (`ShortcutPage.swift:1275-1278`, `ShortcutPage.cs`
  `ContextHelp`).
- **Fix (in WO-157):** the help says "the clean-up provider (and its backup, when one is set)".
- Logging is right: only the source and the length (`SessionController.swift:2206-2213`, `.cs:2427-2436`,
  `AppLog.Kind(error)` on a failed read). History doesn't keep the context.

### 6. Windows: the selection read's token source is never disposed — **leak, low**

`DropModeContext` / `ReadModeSelection` cancel `_modeSelectionCancel` and drop it, but never call `Dispose`
(`SessionController.cs:2385-2387`, `:2461-2462`). That's one per dictation that runs a selection mode: the same pattern
WO-155 fixed for the requests ahead of time.
- **Not fixed directly:** `Run()` may still be inside `SelectedText.Read` with the token, so disposing it there needs the
  task-done pattern of `DisposeWhenDone`.
- **Fix (in WO-157):** `DisposeWhenDone(_modeSelectionRead, cancel)`.

### 7. The panel: the app in front is unknown until the next app switch, and 6 rows add height with no limit by the screen (macOS / both) — **UI, low**

- **macOS doesn't know the app in front at first.**
  - `PanelFrontApp.shared` is made lazily, by the panel's view (`MenuPopover.swift:21`, `:547-560`), so it starts
    observing only when the panel first opens.
  - If OpenTypeless is in front at that moment (the panel opened from the settings window, or right after onboarding),
    `bundleID` stays nil until another app activates. The first opening shows no "In Mail: Email reply" line.
  - Windows reads `_windowBefore` at every `Open` (`PopoverWindow.cs:174`), so it doesn't have this problem.
- **The panel can outgrow the screen.**
  - With 6 modes and the front line, the tile adds about 200 pt (`YourModesList`, `MenuPopover.swift:583-666`;
    `PopoverWindow.cs:659-749`).
  - The panel has a fixed width and no scroller (`MenuPopover.swift:47`), and it sits under the menu bar. On a
    13-inch display at "More Space" it's fine; on a 1280×800 display it may reach the Dock or the screen edge.
  - It's bounded, but not by the screen.
- **Fix (WO-160):**
  - `PanelFrontApp` is made at launch;
  - the list shows as many rows as fit the screen's visible height (at least 3), then "+ 2 more", which lands on Keys &
    modes;
  - the row of the mode that the app in front runs is marked.

### 8. The context picture's ink band is too wide to prove the Context row is drawn — **CI, low**

- `INK_BANDS["keys-custom-mode-context-en.png"] = (0.28, 0.58, 0.97, 0.95)` (`check_snapshots.py:1031`) covers the
  instruction box, the Context row and the Key row. Any one of them is enough to pass, so a blank Context pop-up would
  still pass.
- The report calls the band a guess. After the first run, it should cover the row alone. That's a CI order once there's
  a picture to measure, so it isn't ordered now; it goes under "Next round".

### 9. Small things (no order)

- **"Use this version" is dimmed for any redo** (macOS `redoRunning` from `controller.$redoing`,
  `HistoryPage.swift:1562`), including a redo of another record. Windows behaves the same, so this is a note.
- **A mode's whole cap on a short dictation went from about 21 s to 55.6 s** (`totalTimeout`, by design, "never less").
  The idle 25 s and first-token 10 s still end a stuck one sooner.
- **Version:** `macos/scripts/build-app.sh:28` and `windows/Directory.Build.props:6` still say 3.20.0. That's right for an
  unmerged loop. The release merge sets them (see "Version").

## Checked and correct

- **WO-148:**
  - macOS `PolishOutcome.state` (`SessionController.swift:2010-2024`) and Windows `ModeSpeculation.StateOf`
    (`CustomModes.cs`) give the same 4 states from the same causes. A thrown cancel on Windows (`ApiException` cancelled,
    faulted) counts as cancelled, not errored.
  - The errored branch drops the request (nothing billed: no result) and keeps the hedge clean-up.
- **WO-149:**
  - `tokenEstimate` matches across the apps, and the shared cases pin it: `unicodeScalars` vs `EnumerateRunes`, the same
    `TranscriptJoiner.isCJK`.
  - `totalTimeout` passes through both `HedgedPolish` overloads. `redoFailure` takes `parts.first?.fallback` on both.
- **WO-155:**
  - The count resets in `start` and not on a mode switch.
  - The "skipped" note is written once.
  - Windows disposes each request's token source once its task is done (`DisposeWhenDone`, `ContinueWith` with
    `ExecuteSynchronously`), and only after the registration that passes Esc on is disposed.
- **WO-152:**
  - The prompt is byte-identical with no context: the rules and the `appRule` are rebuilt in the same order, and the old
    goldens are unchanged.
  - `<context>` tags come out of the instruction and the preferences only when there is a context.
  - Decoding:
    - an unknown value reads as nil on both apps (Swift: custom `init(from:)`; C#: `ModeContexts.Parse`);
    - `"none"` is kept as nil (`kept`, `updateCustomMode`, Windows `Encode`);
    - Windows writes the key only when set, sorted as macOS' `.sortedKeys`.
  - `CustomMode` is never serialised with `JsonSerializer` on Windows (only `Encode` / `Decode`), so the enum can't come
    out as a number.
  - Windows `UpdateCustomMode` uses `with`, and macOS `save()` edits the stored mode, so a name or instruction edit keeps
    the context. Settings transfer goes through `decode` / `encode` too.
- **Context privacy:**
  - Reads happen only when `custom.context` is `.selection` / `.clipboard` (`SessionController.swift:882-890`,
    `.cs:1005-1015`), only for that recording (`modeContextRecord == record.id`), and never on a retry or redo.
  - It's dropped at the next start and in the reset (`SessionController.swift:3291`, `.cs:3269`).
- **WO-147:**
  - The text is taken before `rawText` changes and kept after, through `keep` (bounded at 3, duplicates and the current
    text dropped). That's the same on the failure path.
  - The stale `insertedText` is cleared on both apps.
- **WO-150:**
  - `showsMore` matches Windows' check plus the subtitles item, so the empty ⋯ menu is gone.
  - The unfold key is time and text. The scroll box is bounded on both apps (16 × 17 pt on macOS; Windows uses
    `MaxHeight` 16 × 20 px).
- **WO-153:**
  - `chunkTimes` are noted under the pipeline's lock, from the chunker's own `startSample` (untrimmed), so they're
    positions only.
  - The record field is optional on both apps and written only when set. A re-transcribe replaces it.
  - Cues come from `chunkTexts`, never a mode's text.
  - The files are written through `Exports` (macOS `write(to:)` with a `@Sendable` closure; Windows
    `Exports.Save` with UTF-8, no BOM). Neither has CRLF. SRT turns `-->` into `->`, and VTT escapes `& < >`.
- **WO-154:**
  - `PanelModeList.rows` is the same on both apps (slot order, then made order, at most `CustomModes.limit`; a slot
    outside 1–6 counts as none).
  - `frontMode` uses `modeChoice(...).runs` / `.Running`, so a mode that's off or deleted shows no line.
  - Windows' `RenderKey` includes the rows and the line, so a change redraws the panel.
- **WO-151:** a kept platform keeps its own time, or the folder's old one, and `actionlint` passed in C's run.
- **The merge:**
  - Each batch kept to its own files.
  - The 18 commits have no conflict markers.
  - `strings.json` merged by key (1131 = 1120 + 11).
  - The old 60,000-character string was replaced in place, and nothing else uses it.

## Compile hazards checked (Swift, first compile)

I checked these against their declarations and found nothing certain:
- **`ModeContext.nothing = "none"`.** It isn't called `.none`, so it can't clash with `Optional.none`. The `case
  .selection?:` switches are exhaustive with `default`.
- **`(try? container.decodeIfPresent(String.self, forKey: .context)) ?? nil`** type-checks as `String?`.
- **Closures in `@MainActor` code.** `readModeSelection`'s `Task { [weak self] () -> String? in … if let self, … }`
  inherits the main actor, so `self.modeSelection` is fine. `PanelFrontApp`'s observer calls `MainActor.assumeIsolated`
  on `queue: .main`, and `nonisolated static let inSnapshots` is fine. The package is in Swift 5 mode
  (`Package.swift:13`).
- **Calls in `MenuPopover`, `HistoryPage` and `ShortcutPage`.** All the APIs they use exist with these labels:
  - `HueGlyph.color(.keys)`, `HoverButtonStyle()`, `RowMetrics.iconSide`, `IconSize.medium`, `.fitProbe(_:_:)`,
    `KeyCaps(caps:)`, `Radius.card`;
  - `settings.slot(of:)`, `ShortcutAction.customMode(_:)`, `settings.shortcut(for:)`, `Hotkey.keyCaps`;
  - `SheetPopUp(title:selection:value:)`, `CardRow(title:help:)`;
  - `Exports.chooseDestination(name:type:completion:)`, `Exports.fileName(_:extension:)`, `Exports.write(to:_:)`.
- **`@ViewBuilder` bodies.** The `let`s and `if`/`else` in `yourModesTile` and the `if scrolls { ScrollView … }` in
  `earlierVersion` are valid. `onChange(of:)` uses its zero-argument closure (macOS 14+, the target is 26).
- **Tests.** `APIClient.TranscriptionResult(text:usage:)` is internal memberwise, reached through `@testable`.
  `WAVFileWriter(url:)` / `WAVFileReader(url:)` throw, so `try` is correct. `FileTranscription.feed(_:to:dictating:)`,
  `TranscriptionPipeline(client:options:policy:maxConcurrentRequests:speculate:)`, `EarlierVersion(… customModeID:)`
  and `RedoVersions.use(_:of:current:)` all match.
- **`lock.withLock { positions }`** works on `NSLock`, as `ProfileModeRunTests` already uses it.

The real remaining risks are layout, not compile:
- the nested `ScrollView` in the History detail;
- the `Section` in a nested `Menu`;
- the Context pop-up's width in de / fr.

## Expected impact (not scored)

| Area | Expected effect of rounds 23 + 24 | Risk from this review |
|---|---|---|
| Keys & modes | Up: a mode's Context row, and a per-mode model (WO-161) | The row's fit in de / fr (pictures) |
| Panel | Up: the modes are listed with their keys and what runs here | Height on small screens, first-open line (7) |
| History / files | Up: subtitles, and timestamped text (WO-162) | Drift on short sentences (3) |
| Performance / cost | Up: at most 3 requests ahead of time | Selection modes waste all 3 (1); the long-file first token (2) |
| Feature completeness | Up: Superwhisper's context, MacWhisper's subtitles | — |

## Competitors: what's next

- **Superwhisper's per-mode model.** Each mode picks its own model, for example a big one for "Meeting notes" on a file
  and a fast one for "Email reply". Here every mode uses the clean-up model. The route builder is already one function
  (`customRoutes`). **WO-161.**
- **MacWhisper's "export with timestamps".** A transcript as text with `[00:01:02]` before each paragraph is the most
  common file export after plain text and SRT. It's built on WO-153's cues. **WO-162.**
- **The History ⋯ menu is becoming a drawer.** It holds As a mode ›, Clean up again ›, Translate into ›, Export
  subtitles ›, a dimmed reason, Show recording and Save recording. MacWhisper and Superwhisper group exports under one
  Export submenu. **WO-163** (UI structure).
- **Later:**
  - **mode context from the screen** (Aqua Voice). Only once WO-157 makes context cheap;
  - **segment timing from the provider** (OpenAI / Groq `verbose_json` segments) for subtitles finer than a chunk;
  - **starting a mode from the panel's row** (Superwhisper's menu-bar mode switch). It needs a session entry point, so
    one batch has to touch both the panel and the session.

## MUST-FIX

Finding 1 must be fixed before the release that carries WO-152. It costs money silently, every dictation, for the users
who turn the feature on. It's WO-157, the first order of round 24. Nothing crashes or corrupts data.

## Version

Rounds 23 and 24 ship as one release: **3.21.0** (minor; round 23 and round 24 both add features). Round 24 alone over
3.20.0 would also be a minor. The fixes alone (WO-157 to WO-160) would be a patch. The release merge sets
`build-app.sh:28` and `Directory.Build.props:6`. See `../work-orders/round-24.md`.
