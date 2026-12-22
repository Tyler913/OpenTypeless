# WO-96 + WO-97 report: a follow-up keeps its card; the small detail bugs

Branch `claude/wo-96`, based on judge 15b (`4b4144c0`, 3.13.2). Batch A, version impact: **patch** (3.13.3, together with
WO-95, which another worker does in parallel; nothing here touches `SegmentedPolish*`, `EarlyPolish`, usage or spend).
Swift and WinUI weren't built here, so CI has to build them. The Windows app's C# was type-checked on Linux with the stub
targets (`dotnet build windows/src/OpenTypeless/OpenTypeless.csproj -t:Compile -p:EnableWindowsTargeting=true
-p:CustomAfterMicrosoftCommonTargets=/tmp/tc/after.targets -p:ManifestTool=/tmp/tc/mt.sh`). A deliberate type error was
added once and reported, so the check really compiles. `Prompts.swift`/`Prompts.cs`, `AudioRecorder*` and
`scripts/readme_images.py` are untouched.

## WO-96: a follow-up keeps its card and its conversation

**Core, shared:** `AskConversation` (`AskCommand.swift` / `AskCommand.cs`) replaces the session's tuple. It holds
`firstID`, `firstQuestion`, `turns` (what a follow-up carries) and `answered` (every question answered, since `turns` keeps
only the newest 3). `AskConversation.after(outcome, conversation, answered:)` is the pure helper:
- `answered` moves the conversation on;
- `tooShort`, `empty`, `cancelled`, `selectionTooLong` and `failed` leave it as it was;
- `cardClosed` and `otherDictation` end it.

`restoresCard(outcome)` says whether the card comes back. `nextQuestionNumber` = `answered + 1`. There are 11 shared
cases in `testdata/ask-followup-cases.json` → `sessionCases`, including "too short keeps the conversation", and every
outcome has a case. Both test suites read them.

**The card** (`AskCard.swift`, `AskCard.cs`):
- `holdForFollowUp(number:firstQuestion:)` / `HoldForFollowUp` keeps a snapshot of what's shown. While it holds:
  - "Listening…" takes the question's place, then the live preview's words through `hear` / `Hear`;
  - the answer is drawn in the secondary colour;
  - Insert, Copy and Open in Scratchpad are disabled;
  - the dismissal monitors and the idle clock are stopped (`dismissal.begin()`).
- `begin` for the follow-up's real question keeps the snapshot. Only `finish` (an answer came) or `close` drops it.
- `restore()` / `Restore()` puts back the question, answer, selection line, follow-up line and number, then
  `answerComplete(now)` and watching again. That restarts the idle clock.
- `endWithoutAnswer()` restores, or closes a question of its own.
- `onClosed` / `Closed` fires only when the card goes for good.
- The follow-up line now reads **"Following up · question N"**. It isn't cut any more and no longer tagged as an expected
  cut (macOS `fitProbe` without `expected`, Windows without `TrimAudit.Expected`). "Following up: <first question>" is its
  tooltip and its VoiceOver / Narrator name.

**The session** (both `SessionController`s):
- **Start:** the card isn't closed at the top of `startRecording` any more. After `began`:
  - an Ask with an answer on the card (and not already held) holds it and takes the conversation;
  - anything else closes it, with `after(.cardClosed / .otherDictation)`.
- **Card closed elsewhere:** `askCard.onClosed` ends the conversation (✕, Esc on the card, Insert, Copy, Scratchpad, idle,
  a key or a click elsewhere).
- **Every way of ending with no answer restores the card:**
  - `reset()` / `Reset()` calls `askCard.restore()`. It does nothing after an answer, because `finish` already dropped
    the snapshot. That one call covers the accidental tap, "No speech detected", transcription failures,
    `failIfUnfinished`, a selection too long and Esc on a long recording.
  - `cancel` (Esc) and the answer path's error, empty-answer and superseded branches call `endWithoutAnswer()` in place of
    `close()`.
- **Answer:** an answer sets `askConversation = AskConversation.after(.answered, …)`.

**Pictures:** a new `hud-answer-followup-listening.png` on both apps (the first answer dimmed, "Following up · question 2",
"Listening…", buttons off). Added to `check_snapshots.HUD_STATES`, and the `test_checks.py` counts are 71→72 and 45→46
(live). `hud-answer-followup.png` changes on purpose: its line is now "Following up · question 2". The other `hud-*`
pictures aren't touched (no change to their code paths or order; the new one comes last).

## WO-97: small detail bugs

- **History, questions** (both apps):
  - `copiedText` / `CopiedText` is a question's answer when it has one, else `outputText`. The floating bar's Copy, ⌘C /
    Ctrl+C and the macOS drag use it.
  - On a question the bar's Copy has the tooltip **"Copy answer"**: as the labelled help on both apps, and as the
    icon-only tooltip and name on macOS.
  - The link beside "Answer" is **"Copy question"**.
- **History foot:** `countLine(records)` reads "6 dictations · 1 question", or one kind alone ("7 dictations",
  "2 questions"). I counted two kinds only, questions and the rest, so the "7 items" case can't happen yet. The fuller
  kinds (edits, translations, files) are WO-99's `kinds` helper.
- **Follow-up chip clickable** (lead's ask, from SF-4):
  - "Follow-up to: …" is now a link: underlined, a link pointer on macOS, a `HyperlinkButton` on Windows. Its tooltip and
    hint are "Show the first question", and a click selects the conversation's first question.
  - If the search hides that record, the search is cleared first.
  - macOS `HistoryDetail` gained a `select` closure. Windows gained `SelectRecord(id)`.
- **Windows chip, emoji-safe:** `RawText[..40]` became a text-element cut (`TextMetrics.CharacterCount` +
  `StringInfo.SubstringByTextElements`).
- **Windows Get started ring:** a second `ProgressRing` at 100 % in the tile colour (`Brand.TileBrush`, the brush macOS's
  `Brand.tile` track uses) sits under the value ring in a 20 × 20 grid (`Components.cs`).
- **Snippet previews:**
  - The new core helper `SnippetVariables.previewSegments` / `PreviewSegments` (and `previewText`) cuts at 60 characters
    (graphemes / text elements). The cut falls before a `{token}`, never inside it. A first token longer than the limit
    shows whole, and spaces before "…" go.
  - There are 8 shared cases in `testdata/snippet-variable-cases.json` → `previewCuts`. One is the "{week…" bug, and one
    checks that an emoji isn't split.
  - Both StylePages use the helper. The macOS `preview(_:)` had no other caller and was folded into `line(_:)` plus the
    helper. Windows' UTF-16 `Preview` became `PreviewLine` plus the helper.
- **? Variables list:**
  - Each token is a link that inserts it at the editor's caret, over a selection if there is one, or at the end if the
    text was never clicked into. The caret then sits after it.
  - macOS: `NoteEditor` takes an optional `selection: Binding<TextSelection?>` (`TextEditor(text:selection:)`).
  - Windows: `SelectionStart` / `SelectionLength`, respecting `MaxLength`, then focus back to the box.
  - Each token's name and tooltip is "Insert {date}", with its meaning as the hint.
  - The token column was already `Auto` (Windows) or sized to its content (macOS `Grid`), with `Space.m` between the
    columns, so its width needed no change.

New strings, each with its 7 translations (German uses du): "Following up · question {0}", "1 question",
"{0} questions", "Copy question", "Show the first question", "Insert {0}". `TranslationsJSON.swift` is regenerated.

## Tests

- `dotnet test windows/tests/TypelessCore.Tests`: **725 passed**, 9 skipped, 0 failed. New:
  `ConversationAfterFollowsSharedCases` and `PreviewCutsFollowSharedCases`.
- Swift twins: `conversationAfterFollowsSharedCases` and `sharedPreviewCuts`. They are not run here; CI runs them.
- `python3 i18n/check.py`: 0 problems (1017 strings).
- `python3 scripts/ci/test_design_tokens.py`: OK.
- `scripts/ci` unittests: 128 OK.
- Windows app C#: type-checks (stub targets).

## Risks / for the judge

- The Swift isn't compiled here. Two APIs are the ones to check: `TextEditor(text:selection:)` with
  `TextSelection.indices` / `.selection(range)`, and `.pointerStyle(.link)`. Both are macOS 15+, and the package targets
  macOS 26.
- The follow-up card is restored from `reset()`. If some future path calls `reset()` mid-answer before `finish`, the old
  answer would come back. Today every caller ends the run.
- During a follow-up the ✕ still works: it closes the card and ends the conversation. The follow-up being recorded
  carries on with the turns it took at the start, and its answer opens a new card.
- `style-snippets-en.png` and `history-question-en.png` change slightly. The tokens are links now, with no padding on
  Windows, and the Answer link reads "Copy question". Please check `trimmed.txt` for any new cut: the new strings are
  short. `default-en-home.png` (Windows) should show the ring's track.
