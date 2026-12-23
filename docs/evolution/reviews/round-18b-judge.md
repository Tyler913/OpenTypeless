# Round 18b judge: 3.20.0 code review (PR 123, round 22 merged), both apps

*Judge 18b, 2026-12-22. **Code-only round.** PR 123 hasn't finished CI, so there are no 3.20.0 pictures, and nothing
here is scored. Each finding says what a user would see and its expected impact on the next scored round. I read:*
- *`reviews/round-18a-judge.md`, `work-orders/round-22.md`, `reports/round-22{a,b,c}.md`, LOOP-LOG's 3.20.0 entry;*
- *`git diff origin/main...HEAD` at `d2fae933` (branch `claude/judge-18b`), in full for both `SessionController`s,
  `SessionController.Automation.cs`, `CustomModes.*`, `RedoVersions.*`, `CustomModePrompt.*`, `PolishClient.*`
  (options), `AppProfiles.*`, both `History`s, both `FileTranscriber`s, both `HistoryPage`s (the versions and the More
  menu), `RedoMenu.cs`, `AppsPage.swift`, and the `screenshots` step of `ci.yml`.*

*Run here (Linux):*
- *`dotnet test windows/tests/TypelessCore.Tests`: 788 passed, 9 skipped, 0 failed;*
- *`python3 i18n/check.py`: 1120 strings, 7 languages, 0 problems;*
- *`git diff --stat origin/main` of `Prompts.swift`, `Prompts.cs` and both `AudioRecorder*`: empty.*

*Swift wasn't compiled, as usual. CI is the first compile.*

## Summary

Round 22 is careful work. The three hard parts are mostly sound:
- **WO-144:** the request taken over is the one release would send, through one route builder. Billing of dropped
  answers follows the clean-up's pattern.
- **WO-142:** old `redoneFrom` entries load, and the version list is bounded at 3.
- **WO-141:** the app's preferences reach every mode through that same builder, tags neutralised, goldens byte-equal.

I found **no crash, no double charge and no prompt drift**. There are **two real bugs a daily user will hit**:
1. Re-transcribing a file silently throws away a mode's result (paid, often the reason the file was run).
2. A mode on a long file fails for a predictable reason after up to two minutes.

There is also **one behaviour regression in WO-144**: a mode whose request errored during a pause never gets its own
attempt at release. A handful of small UI bugs complete the list.

## Findings (bugs first)

### 1. Re-transcribing a file drops a mode's result without keeping it (both apps) — **bug, medium**

`FileTranscriber.swift:286-294` / `FileTranscriber.cs:286-295`: on a new transcript, `polishedText` is set to nil,
and a mode's `mode` / `customModeName` / `customModeID` are cleared. The text the record had, for example the "Meeting
notes" WO-145 made from an hour of audio, is **not** pushed as an earlier version. The comment says "Its earlier
versions stay", but the current one isn't added to them.
- **Re-transcribe** is a one-click button in the same action row as More (`HistoryPage.swift:1360-1366`), with no
  confirmation.
- So one click loses a paid result that WO-142 promised to keep.
- **Fix (WO-147):** before clearing, keep the current text with `record.keep(record.currentVersion(label: …))`. Do this
  only when it differs from the new transcript, so the version list holds it and "Use this version" brings it back.

### 2. A mode on a long file: the limit counts characters, but the request is capped by tokens and time — **bug, medium**

`CustomModes.fileTranscriptLimit = 60_000` characters (`CustomModes.swift:38`, `.cs` the same) is the only check. But:
- **The answer is capped at 8,192 tokens** (`CustomModePrompt.maxTokens`, `CustomModePrompt.swift:82-84`). A mode
  that **rewrites** rather than summarises ("Formal", a translation-style mode, a sample "Email reply") on a transcript
  over roughly 25–30 k Latin characters (about 8 k CJK characters) is cut off. `CustomModes.fallback` then calls it
  unusable, and the record says "Couldn't run …, the entry is unchanged".
- **The whole request is capped at `polishTimeout`** = `min(120, 20 + count × 0.05)` (`PolishClient.swift:297-299`).
  That's 120 s for any file transcript over 2,000 characters. An 8 k-token answer at 50–80 tokens/s needs 100–160 s, so
  a long answer times out. `RetryPolicy(retriesTimeouts: false)` doesn't retry it.
- **Input:** 60,000 CJK characters are about 60–90 k input tokens. That's over the context window of many fast
  clean-up models people pick. The 60 k rule counts a Chinese character the same as a Latin letter, which is about 4×
  off in tokens.
- **What the user sees:** they pick "As a mode ▸ Formal" on a 40-minute English file, wait up to two minutes with the
  HUD working, and get "Couldn't run". Nothing says why or what would work.
- **Fix (WO-149):**
  - a token estimate for the limit (CJK about 1 token per character, the rest about 1 per 4);
  - a total time cap for a mode's request that follows its `maxTokens`;
  - a cut-off answer on a file says that the answer was too long for one request and that a summarising mode works
    best on a long file.

### 3. WO-144: a mode request that *errored* during the pause is taken over at release, so the mode never gets its own attempt — **regression, medium-low**

`SessionController.swift:1263` / `SessionController.cs:1416` adopt the speculative mode request whenever its layout and
`ModeSpeculation.reuses` match. They don't check whether it already failed.
- The clean-up path does check, on purpose: "One that already failed (while recording) gets a fresh attempt instead"
  (`SessionController.swift:1343`, `!speculative.outcome.failed`; C# `:1506`, `!IsFaulted && !IsCanceled`).
- **Effect:** a transient error during the pause makes release go straight to the clean-up, and the record says
  "Couldn't run “Email reply”". Examples are a 10-s first-token timeout while the provider is slow, a 429 or a dropped
  connection.
  - 3.19.0 would have sent the mode at release, with its retry.
  - In Mail, where the mode runs on every dictation, this shows up as "my mode randomly didn't run".
- An **unusable answer** (empty, cut off) is fine to adopt, because the same request would most likely give the same
  answer. Only an **error** should get a fresh attempt.
- **Fix (WO-148):**
  - adopt only a request that is still out or that answered;
  - drop an errored one and send the mode again at release;
  - keep the clean-up that `modeSpeculationFailed` started as the hedge;
  - make the rule part of `ModeSpeculation` and its cases.

### 4. WO-144: no limit on mode requests started ahead of time, and Windows leaks a token source per pause — **performance / cost, low-medium**

- **No limit per dictation.** `speculateMode` starts a new request every time the speaker pauses on a new transcript,
  and drops the previous one: it's billed if it finished, cancelled if not (`SessionController.swift:2042-2090`).
  - That's the clean-up's rule, but a mode's answer is much longer: an email, up to 8,192 tokens.
  - A provider bills the tokens it streamed before the cancel, and the app's ledger never sees them, so a one-minute
    dictation in Mail with five pauses can cost several mode answers while Usage shows one.
- **Windows' `CancellationTokenSource`** made per speculative mode (`SessionController.cs:2258`) is never disposed in
  `DropSpeculativeMode` (`:2286`). The speculative clean-up has the same pattern. It's small, but it grows with every
  pause.
- **Fix (WO-155):** at most 3 mode requests ahead of time per dictation (shared rule and cases). Dispose the token
  source when the request is dropped or taken over.

### 5. Small UI bugs (History, versions and the More menu)

- **macOS shows an empty ⋯ menu** for a file with no saved audio while no mode is on. `HistoryPage.swift:1375` shows
  `moreMenu` when `RedoMenu.appliesAsMode`, but `RedoModeChoices` is hidden with no mode on. Windows gets this right
  (`HistoryPage.cs:2709`, `fileModes.Count > 0`), so this is a parity bug.
- **"Use this version" stays enabled during a redo** and then does nothing (`SessionController.swift:2846`,
  `SessionController.Automation.cs:321`, `guard !redoing`). It should be dimmed while a redo runs, as the More menu's
  choices are.
- **macOS' "Show all" is keyed by position** (`HistoryPage.swift:1073`, `unfoldedVersions: Set<Int>`). After a redo,
  versions shift by one, so the unfolded one is now a different version. "Use this version" resets the set, but a redo
  doesn't.
- **"Show all" on a file's version grows the detail by its whole text.** That can be 60,000 characters with
  `textSelection`, so the detail column becomes the one unbounded thing on the page. A long version's text should open
  in a box with a fixed height that scrolls (both apps).
- **A version's label uses today's strength.** `currentLabel(strength: dictation.effectiveStrength)` reads the
  profile's strength now. A dictation made at Light, after Mail's profile moved to Standard, is kept as
  "Clean-up · Standard". The record doesn't store the strength it was made with, so this is a note, not an order.
- **Fix (WO-150)** for the first four.

### 6. CI: a kept platform's folder takes the new run's `time` — **CI, low**

`ci.yml:242` writes one `time` line for the folder. A platform kept from an earlier run keeps its `<sha> <run>` line,
but the folder's `time` is this run's. `trim_baseline.py`'s fallback ("the newest `pr-*` folder that has it, by
`SOURCE.txt` time") can then pick a PR folder whose macOS pictures are older than another folder's. **Fix (WO-151):**
the per-platform line gets its own time, and the fallback sorts by it.

### Checked and correct

- **WO-144 races:**
  - The macOS speculative `Task` inherits the main actor (`@MainActor` class), so `outcome.result` / `.failed` and
    `modeSpeculationFailed` never race `dropSpeculativeMode`. Windows marshals the failure through
    `_dispatcher.TryEnqueue`.
  - A late failure of a dropped or adopted request is ignored by the `number` check.
  - The request taken over is billed once, through `ledger.add`. A dropped one goes to `discardedPolishes` when its
    answer is in. Esc while recording counts them first (`keepCancelledRecording` → `takeDiscardedPolishes`).
  - Cancel during the request taken over reaches it: `withTaskCancellationHandler` on macOS,
    `token.Register(takenOver.Cancel.Cancel)` on Windows.
  - `SpokenLayout.LaidOut` is a value-equal record on Windows (strings and a bool), so `==` works there too.
  - A mode switch drops the speculative mode and starts the right speculation again.
- **WO-144 route sameness:**
  - `customRoutes` / `CustomRoutes` is the one builder for release, the request at the pause, redo and files, and
    `CustomModes.route` adds the app's preferences in the same place.
  - One gap: the key doesn't include the app's preferences, so an edit to Mail's preferences *during* a recording
    isn't seen. That's negligible.
- **WO-142 migration:**
  - `redoneFrom` is read through `RedoVersions.loaded` and never written again.
  - `keep` / `useVersion` clear it, and new fields are optional with `WhenWritingNull`, so 3.19.0 files load.
  - Windows' `Copy()` is a `MemberwiseClone`. The list is replaced whole, never changed in place, so sharing it is
    safe.
  - `restore` of a migrated version (no time, no fields) brings it back as a plain dictation's text, which is the only
    honest choice.
  - The cap holds on every path: `push` and `use` both end in `prefix(limit)`.
- **WO-145:**
  - File-only "As a mode", the limit checked in the menu and again in `redo`, no layout commands and no snippets on a
    file's text.
  - Billing goes through `chargeRedo` once. A file has no profile, so its prompt carries no app preferences.
- **WO-141:**
  - `appPreferences` is trimmed and set only from the profile.
  - The Windows `SystemPrompt` takes `string?` and coalesces it.
  - The summary's parts are shared, and nothing logs the preferences.
- **Swift compile hazards I looked for and didn't find:**
  - `case let .mode(mode), let .modeOff(mode)`;
  - `defaultScrollAnchor(_:for:)` (target is macOS 26);
  - `Date.shortStamp`, `SheetLinkButtonStyle`, `TranslationTarget.localizedName()` and core `L(…)`, all present;
  - the `let` in a `ViewBuilder`;
  - mutating a `PartialRelay` (a class) through a `let` struct.

  The remaining risks are the report's own: `lineLimit(_:reservesSpace:)` in `EditorHeight`, the hidden `Text` that
  sizes the editor, and the disabled reason `Button` in a `Menu`.

### Acceptance gaps carried from round 22

- **WO-144's CI run wasn't written.** The report gives the reason: the CLI's realtime path doesn't go through
  `SessionController`. The cases and `ProfileModeRunTests` are the evidence. WO-148 adds the error case to them.
- **Every pixel value of WO-137 / 138 / 139 / 146** waits for PR 123's run. Judge 19a scores them.

## Expected impact (not scored)

| Area | Expected effect of 3.20.0 | Risk from this review |
|---|---|---|
| History | Up from kept versions with Use this version, and a picture at last | Re-transcribe loses a mode's text (1); small bugs (5) |
| Apps | Up: the fold now says what runs, and the preferences reach the mode | None found |
| Keys & modes | Up if the box fits the sample (pictures) | Swift compile of `EditorHeight` |
| Home / onboarding | Up if the gaps close as the reports predict | Pictures only |
| Performance | Up: a mode starts at the pause | A transient error skips the mode (3); no cap on requests ahead (4) |
| Feature completeness | Up: a mode on a file closes 18a's named gap | Long files fail late and unexplained (2) |

## Competitors: what's next

- **Superwhisper's mode context.** A mode can take the **selected text** or the **clipboard** as context, so "Email
  reply" replies *to* the email you selected. Here a mode sees only the transcript. The selection reader exists (command
  mode's `SelectedText`). **WO-152.**
- **MacWhisper's subtitles.** SRT and VTT from a transcribed file. It's still open from 18a's "Later" list. The pipeline
  cuts a file into chunks at known sample positions, and keeping those positions is enough for chunk-timed cues, split
  at sentences. **WO-153.**
- **Superwhisper's mode list in the menu bar.** The panel's "Your modes" tile only counts them. It should list them
  (at most 6) with their keys and say what the app in front runs ("In Mail: Email reply"). **WO-154** (UI structure).

## MUST-FIX

None before the merge. Nothing here crashes or corrupts data. Finding 1 loses one text per click, and it's the first
order of round 23.

## Version

Round 23 adds two features (mode context, subtitles) and one UI-structure change (the panel's modes), so it's a
**minor: 3.21.0**. The fixes alone would be 3.20.1. See `../work-orders/round-23.md`.
