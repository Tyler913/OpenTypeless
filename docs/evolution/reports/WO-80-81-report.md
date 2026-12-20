# WO-80 + WO-81 report: the Ask card lets go, and reads right

*Worker, 2026-12-20, branch `claude/wo-80`. These are fixes for 3.7.1 (MF-1, MF-2, MF-3, SF-1 and SF-2 of
`reviews/round-14c-judge.md`). Both apps changed, and so did both cores, which share their test cases.*

## WO-80: the card goes when you move on, and stops holding Esc (MF-1)

**Core.** `AskCardDismissal` (`macos/Sources/TypelessCore/AskCardDismissal.swift`,
`windows/src/TypelessCore/AskCardDismissal.cs`) is a small state machine with three phases: hidden, answering and
answered. It takes `begin`, `answerComplete(at)`, `keyElsewhere(at, isEscape, isAskKey)`, `mouseDown(at, insideCard)`,
`tick(at)` and `closed()`. Each input returns `Outcome(close, swallowed)`. The machine also exposes `swallowsEscape` and
`deadline`. The rules:
- **Esc** closes the card and is swallowed. While the answer is still coming, the same Esc also cancels the question,
  as before.
- **A key in another app** closes the card from 1 s (`grace`) after the answer is complete. The key is not swallowed.
  The Ask shortcut's own keys never close the card, and nothing happens during the grace second.
- **A mouse-down outside the card** follows the same rule as a key. A mouse-down inside keeps the card and restarts the
  idle clock, so someone who is scrolling a long answer isn't timed out.
- **No input for 120 s** (`idleLifetime`) closes the card.
- Once the card is closed, `swallowsEscape` is false, so the next Esc reaches the app.

`testdata/ask-dismiss-cases.json` has 13 cases, run by `AskCardDismissalTests` on both platforms. They cover every rule
in the WO's list, plus "the next Esc reaches the app", "closed by a button", "no card" and "a new question starts over".

**macOS** (`AskCard.swift`): `finish` starts watching, and `close` or `begin` stops it. Watching means:
- a listen-only `NSEvent.addGlobalMonitorForEvents([.keyDown, .leftMouseDown, .rightMouseDown])` for other apps;
- a local monitor for this app's own windows, where a click counts as inside if `event.window === panel`, so a click
  on Settings closes the card and a click on the card doesn't;
- a 1 s repeating timer for `tick`.

Monitors only observe; the tap still swallows Esc. `SessionController.escapePressed` now calls `askCard.escape()`,
which goes through the machine. `showAnswer` passes in the Ask shortcut's key code. `AppDelegate`'s
`swallowsEscape` sink is unchanged: it already follows `stage`, which now turns `.hidden` on its own.

**Windows**:
- `HotkeyMonitor.WatchForCard(Action<CardInput>?)` is a new observer slot, separate from `KeyObserver`/`WatchClicks`
  because the edit watcher may hold those at the same time. It is called on the UI thread for every key-down let
  through (not a lone modifier, not this app's own keys) and every mouse button going down. It installs the mouse hook
  while set and never swallows anything.
- `AskCardController` holds the machine, a `DispatcherQueueTimer`, and an `Escape()`. A click counts as inside if it
  lands in `GetWindowRect` of the card. `SessionController.EscapePressed` calls `AskCard.Escape()`.
- `App.xaml.cs` already resets `SwallowsEscape` on `ShownChanged`.

The close is quiet: an `app.log` line `ask: card closed: …` and no notice. The answer was already saved in History's
Answer section.

**Manual check (still to do on real machines):**
1. Ask, then type a word into TextEdit or Notepad. The card should go, and the whole word should arrive (keys are only
   observed).
2. Ask, then press Esc in vim. The card should close and that one Esc should be swallowed; the next Esc reaches vim.

## WO-81: the card's text (MF-2, MF-3, SF-1, SF-2)

1. **Commands whole.** `AskCommand.displayLines` / `displayText` are in both cores and used only by the card.
   - A WORD JOINER (U+2060) goes after every `-` that has a non-space to its right: `--hard`, `-rf`, `e-mail`,
     `x86-64`.
   - `isCommandLine` marks a line as a command when all of these hold: it doesn't end in sentence or introduction
     punctuation (any width); it isn't a list item; it has no word ending in `:` or `,`; and either it holds `--`, `|`,
     `~`, `=` or `/` with no CJK, or it starts with a known command word or a PowerShell Verb-Noun plus an argument.
   - Command lines also get joiners after `/`, `\` and `|` inside a token, and are drawn in the monospaced body font
     (macOS `TextStyle.body.font().monospaced()` through an `AttributedString`; Windows a `Run` in
     "Cascadia Mono, Consolas").
   - Insert, Copy and Open in Scratchpad still get the raw answer; their code is unchanged.
   - `testdata/ask-display-cases.json` has 22 cases: input, display text and command lines. The tests also check that
     the display text minus its joiners equals the input.
2. **Hint in the header.**
   - "Esc to close" is now a secondary caption just left of ✕ on both apps, and the foot holds only the three buttons.
     The string key is unchanged, so `strings.json` is untouched.
   - The Windows ✕ is a 28 × 28 transparent ("subtle") button with a 12 px `Glyphs.Cancel` in `Ui.Secondary`.
3. **The whole answer scrolls.** There's no `lineLimit` / `MaxLines` and no ellipsis, and the `expected` trim tag is
   gone. The answer's area is at least `visibleLines` (3) tall, grows to `maxLines` (12) and then scrolls.
   - macOS uses a small `AnswerBox` layout that measures the whole answer in one pass, so `fittingSize` is right the
     first time. It replaces `ViewThatFits`, which with an unspecified height would have chosen the unscrolled text.
   - Windows uses `MinHeight`/`MaxHeight` on the `ScrollViewer`.
   - The two constants keep their names and shared values. Only their doc comments changed.
4. **Selection off**: `.textSelection(.disabled)` and `IsTextSelectionEnabled = false`.
5. **`hud-answer-long.png`** shows a 30-line checklist scrolled to its end. The text is the same on both apps
   (`AskCardView.sampleLongAnswer` / `AskCardWindow.SampleLongAnswer`). macOS uses `.defaultScrollAnchor(.bottom)`;
   Windows uses `ScrollToEnd()`, which calls `ChangeView` to `ScrollableHeight`.
   - `HUD_STATES` gains `answer-long`. The inventory counts in `test_checks.py` went from 63 to 64 and from 42 to 43
     live, and the HUD-name regex now accepts a hyphenated suffix.

## Checks run here

| Check | Result |
|---|---|
| `dotnet test windows/tests/TypelessCore.Tests --nologo` | 694 passed, 9 skipped, 0 failed (new: `AskCardDismissalTests` ×2, `AnswersAreDrawnAsSharedCasesSay`) |
| `python3 i18n/check.py` | 948 strings, 0 problems (no new strings) |
| `python3 scripts/ci/test_design_tokens.py` | 32 tests OK |
| `(cd scripts/ci && python3 -m unittest discover -p 'test_*.py')` | 121 tests OK |

Not built here: Swift and WinUI. CI has to build them. `Prompts.swift`/`Prompts.cs`, `AudioRecorder*` and
`scripts/readme_images.py` are untouched.

## Pictures CI should show

- Every `hud-answer.png` reads "git reset --soft HEAD~1" in monospace and "Use --hard" on one line. The hint sits in the
  header, and on Windows the ✕ is readable.
- No `hud-answer` line in any `trimmed.txt`.
- `hud-answer-long.png` ends on "30. Lock the door behind you."
- The other `hud-*` pictures should not change: no capsule code was touched.

## Risks

- **Swift compile, untested here.** It uses `AttributedString` with the SwiftUI `FontAttribute` subscript,
  `.defaultScrollAnchor`, a `Layout` called with a trailing closure (as `FitProbeLayout` is), and
  `MainActor.assumeIsolated` in the monitor and timer closures, following `EditWatcher`.
- **Off-screen picture of the long answer.** `defaultScrollAnchor(.bottom)` may not apply in an off-screen
  `NSHostingView` render. If `hud-answer-long.png` shows the start of the list on macOS, scroll it with a
  `ScrollViewReader` instead.
- **Monitor permissions.** A global `keyDown` monitor needs Accessibility, which the app already has for its tap.
- **Command-line guesses.** A prose line with no final punctuation that holds `/`, `=` or `~` (such as "1/2 cup flour")
  is drawn monospaced. That's harmless, and only the drawing changes.
- **Inventory merge.** WO-84, running in parallel, also adds pictures, so the counts in `test_checks.py` (64 / 43) will
  conflict. Whichever branch merges later adds its own pictures to the counts.
- **Windows: what counts as "inside".** A click lands on the card if it falls in the card window's rectangle; a click
  on another OpenTypeless window counts as outside, as on macOS.
