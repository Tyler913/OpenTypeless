# WO-75 report: Ask by voice

Branch `claude/wo-75`, based on 3.6.0 (`0618f08f`). Version impact: **minor (feature)**. There's no version bump in
this branch (the orchestrator decides). Swift and WinUI were not built here. The cores were tested on Linux
(`dotnet test`), and the Swift twins were written to match line by line. The work came in two parts: a first worker
wrote the cores, the prompt, the eval set and half of the macOS UI, and a second worker reviewed that state, kept it,
and finished the macOS UI, all of the Windows UI, the strings, the pictures and this report.

## What the user gets

- **Shortcut › More shortcuts › Ask.** It isn't set by default. Its row says "Hold it and ask a question; the answer
  shows above the capsule to insert, copy or keep. With text selected, it's about that text. Nothing goes in on its
  own".
- **Hold it and speak**, the way the dictation hotkey works. A tap makes it hands-free: tap again, or use the capsule's
  ↑, to finish. The capsule shows a "? Ask" badge. Command chords and key combinations don't apply while it records.
- **The answer streams into a card above the capsule** (below it when the capsule hangs from the top of the screen).
  The card shows the question on one line, plus "About the selected text (N characters)" when there was a selection.
  The answer shows 3 lines and scrolls to 12. A longer answer is cut at 12 lines on the card, but Insert, Copy and Open
  in Scratchpad all get the whole text. Once the answer is in, the card shows **Insert** (accent), **Copy**, **Open in
  Scratchpad**, ✕ and "Esc to close". Esc closes it, and is kept from the app in front only while the card shows.
  - **Nothing is ever inserted automatically.** Insert pastes at the cursor the way a dictation does, with the clipboard
    put back. If the paste can't land, the answer stays on the clipboard and the capsule says "Copied". Copy puts the
    answer on the clipboard. Open in Scratchpad opens a new note holding the answer, saved right away. Each of these
    closes the card. The card never takes focus (macOS: a non-activating panel that is never key; Windows:
    `WS_EX_NOACTIVATE` plus `MA_NOACTIVATE`), so Insert goes to the app that was in front.
  - A new dictation or question closes an open card first, so a late Insert can't race the new text.
  - VoiceOver and Narrator read "Answer: …" once the whole answer is in.
- **With text selected**, the question is about the selection. It is read the way Edit selection reads it
  (Accessibility first, then the menu's Copy, then ⌘C / Ctrl+C after the keys are let go of). It goes in the request as
  data. No selection is fine: the question is then asked on its own. A selection over the edit limit stops the question
  with the same message an edit shows. Terminals and password fields count as "no selection".
- **Provider:** the clean-up provider and model, with the backup route hedged as for an edit. The speaker's clean-up
  preferences and vocabulary go into the prompt's appendix. The text around the cursor is never sent with a question.
- **Menu-bar panel / tray panel:** an Ask tile (the question glyph) after Undo last insertion, **only once the shortcut
  is set**. It starts a hands-free question. Without the shortcut the band is unchanged, so the existing `popover-*`
  pictures don't change.
- **History:** a question is kept as an entry whose text is the question. The list row has a quiet "Question" badge
  after its duration. The details have a "Question" chip ("Question about a selection (N characters)" when there was a
  selection), and an **Answer** section under the question, with the answer as the card showed it. The details also
  record where it went (`answered`, then `pasted` / `copied` / `scratchpad` once a button is used). A question is never
  re-transcribed, redone, retried, or pasted again by Paste last dictation (`isRequest` / `IsRequest`: an edit or a
  question). The selection itself is never kept, only its length, as for an edit.

## Where

| Part | macOS | Windows |
| --- | --- | --- |
| Session (shortcut held/tapped, mode, no chords) | `TypelessCore/DictationSession.swift` (`askDown`, `askUp`, `askRequested`) | `TypelessCore/DictationSession.cs` |
| Prompt (SHA-pinned), request, answer clean-up | `Prompts.swift` (`baseAskPrompt`, `askUserMessage`, `sanitizeAskOutput`), `PolishClient.swift` (`ask` option), `AskCommand.swift` | `Prompts.cs`, `PolishClient.cs`, `AskCommand.cs` |
| Shared cases | `testdata/ask-cases.json`, `testdata/session-cases.json`, `askPromptSHA256` in `testdata/prompt-variant-cases.json` | same files |
| Key handling (press and release of the Ask shortcut) | `Hotkey.swift` (`onAskPress`/`onAskRelease`, release also caught after the tap was off) | `Input/HotkeyMonitor.cs` (`OnAskPress`/`OnAskRelease`) |
| Card | `AskCard.swift` (new: `AskCardController`, `AskCardView`) | `UI/AskCard.cs` (new: `AskCardController`, `AskCardWindow`) |
| Flow | `SessionController.swift` (`askPressed`, `readAskSelection`, `answerQuestion`, `showAnswer`, `insertAnswer`) | `Session/SessionController.cs` (same names) |
| Capsule anchor for the card | `HUD.swift` (`cardAnchor`, no drawing change) | `UI/HudWindow.cs` (`CardAnchor`, `Placed`, no drawing change) |
| Esc while the card shows | `AppDelegate.swift` | `App.xaml.cs` |
| Shortcut row | `Hotkey.swift` (title, subtitle, symbol), `ShortcutPage.swift` | `Input/Hotkey.cs`, `UI/Pages/ShortcutPage.cs` |
| Panel tile | `MenuPopover.swift` | `UI/PopoverWindow.cs` |
| Scratchpad note | `ScratchpadWindow.swift` (`show(note:)`) | `UI/ScratchpadWindow.cs` (`OpenWithNote`) |
| History | `History.swift` (`answer`, `isAsk`, `isRequest`), `HistoryPage.swift` (`QuestionBadge`, chip, Answer section) | `Services/History.cs`, `UI/Pages/HistoryPage.cs`, `UI/RedoMenu.cs`, `Session/SessionController.Automation.cs` |
| Eval | `eval/ask-cases.json` (37 cases: en/zh/de/fr, selections, a selection giving orders, things not to refuse), `--ask` in both command lines, `eval/README.md` | same |
| Strings | 19 new keys in `i18n/strings.json` (8 languages; German uses du), `TranslationsJSON.swift` regenerated | |
| Pictures | `hud-answer.png` in `UISnapshots.swift`, after `hud-nosound` | `hud-answer.png` in `UI/UISnapshots.cs` |

`answer` is a new optional field in the History JSON, the same key on both apps. Older entries decode without it.

## Pictures

The new picture, `hud-answer.png`, is the card with made-up text: the question "What's the git command to undo the
last commit?" and a two-line answer. No request is sent and no key is used. macOS draws it off screen over the capsule
pictures' gradient, or bare in a live run. Windows renders the card's content over the theme's window colour.
`HUD_STATES` gains `answer`. The inventory counts go from 62 to 63 (off screen) and from 41 to 42 (live). A new test,
`test_answer_card_is_pictured_by_both_apps`, checks that both apps write it after `hud-nosound`. The capsule's drawing
code didn't change (the badge is set only while recording a question), so every existing `hud-*` picture should stay
pixel-identical. The panel's band only changes when the Ask shortcut is set, and the snapshots don't set it.

## Tests

- `dotnet test windows/tests/TypelessCore.Tests --nologo`: **691 passed, 9 skipped, 0 failed** (the core's Ask session
  cases, the ask prompt SHA, the answer clean-up and the eval checks).
- `python3 i18n/check.py`: 948 strings, 0 problems.
- `python3 scripts/ci/test_design_tokens.py`: 32 OK. Both new card files follow the token and spacing rules (Windows'
  `AskCard.cs` says `design-tokens: strict` / `design-spacing: strict`).
- `(cd scripts/ci && python3 -m unittest discover -p 'test_*.py')`: 121 OK.
- Every changed C# file was parsed with Roslyn (syntax only). None of the new code has a syntax error.
  `UISnapshots.cs` reports a parse error at line 73, but that line is unchanged and the error comes from the older
  parser used for the check.
- `baseAskPrompt` and `BaseAskPrompt` were compared after stripping indentation: byte-identical. The existing prompts'
  SHA (`polishPromptSHA256`) is unchanged.
- Not run here: the Swift build and tests, the WinUI build, and the eval itself. There is no network or API key in this
  container, so the two-model table in `eval/README.md` still says "not measured yet".

## Risks and things to look at in CI

- **WinUI card sizing.** `AskCardWindow` measures its card (inside a `Canvas`, so the card's height isn't capped) and
  sizes the window to it, with a 120-DIP fallback before the first layout. If the first `Measure` comes back empty, the
  window may be one layout pass late, so check `windows/*/hud-answer.png` for a cut-off foot.
- **Clicks on a non-activating window.** The Windows card relies on the same `MA_NOACTIVATE` subclass as the capsule.
  The macOS panel uses `acceptsFirstMouse`. Insert must paste into the app in front, not into the card.
- **Selection by ⌘C / Ctrl+C** waits for the Ask shortcut's keys to be released (or the hotkey's, from the panel tile).
  Started from the panel, the front app is the panel's own on macOS, so no selection is read.
- **Swift concurrency.** The partial-answer closure captures the `@MainActor` card controller and the progress bar in a
  `@Sendable` closure, the same way the existing clean-up progress closure does. Strict Swift 6 checking is where this
  would fail if it fails anywhere.
- AudioRecorder* and `scripts/readme_images.py` were not touched. No key is logged: the log notes only whether there
  was a selection and how long it was.

## Expected effect

Features +0.5 on both apps, as the work order says. This is the first feature that answers a spoken question instead
of only editing a selection. It shows the answer instead of inserting it, so a wrong answer costs nothing.
