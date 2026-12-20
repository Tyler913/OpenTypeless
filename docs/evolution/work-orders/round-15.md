# Round 15 work orders (WO-80 onward)

*Judge 14c, 2026-12-20, from `../reviews/round-14c-judge.md` (3.7.0). Every order lands on macOS and Windows together
unless it says otherwise. The usual rules apply. Each new string gets its translations, and `python3 i18n/check.py`
must pass. Run `dotnet test windows/tests/TypelessCore.Tests`. `Prompts.swift`/`Prompts.cs` stay byte-identical, and
any prompt change comes with an eval run from `eval/`. No feature is removed. The CI pictures are the evidence.*

Version effect (owner's rule): fix-only is a **patch**, 3.7.x. UI polish or a feature is a **minor**, 3.x.0.

Still open from round 14: WO-73 (long-dictation eval, needs an OpenRouter key), WO-74 (held on `claude/wo-74` until
WO-73), WO-77 (code-aware names, behind an eval).

## Priority and parallel groups

| Pri | Order | Kind | Size | Runs in parallel with |
|---|---|---|---|---|
| 1 | WO-80 Ask card goes when you move on, and lets go of Esc (MF-1) | patch | S | 82, 83, 84 (shares `AskCard.*` with 81: same branch, or 80 first) |
| 2 | WO-81 Ask card text: commands whole, hint and ✕ fit, whole answer scrolls (MF-2, MF-3, SF-1, SF-2) | patch | S | 82, 83, 84 |
| 3 | WO-82 Sync hardening: folder switch, ordered state, forced sync, vocabulary limit (SF-4, 5, 6, 10) | patch | S | 80, 81, 83, 84 |
| 4 | WO-83 Windows: focus after a removal (SF-7) | patch | S | 80, 81, 82, 84 |
| 5 | WO-84 Pictures and words for Ask and sync; Windows trim noise (SF-3, SF-8) | CI + patch | S | after 81 (the Ask subtitle string), or rebase |
| 6 | WO-85 History: long dictations show only what changed | minor | M | 86–88 |
| 7 | WO-86 Sync: see and use a kept version | minor | S–M | after 82 |
| 8 | WO-87 Vocabulary that scales: only the relevant terms in the prompt | minor (behind an eval) | M | after 73's eval tooling; needs a key |
| 9 | WO-88 Ask a follow-up (competitor feature) | minor (feature) | M | after 80, 81 |

**Shared files.** WO-80 and WO-81 both touch `AskCard.swift`/`AskCard.cs`. Do them on one branch, or merge 80 first
and rebase 81. As always, `i18n/strings.json` and the generated `TranslationsJSON.swift` take only new keys: the order
that merges later rebases, runs `python3 i18n/check.py`, and commits the result.

---

## WO-80 — The Ask card goes when you move on, and lets go of Esc (patch)

**Why** (MF-1) While the card shows, the hotkey hook swallows every Esc system-wide (`AppDelegate.swift:70-76, 84`;
`App.xaml.cs:109, 118-119`), and the card closes only by Esc, ✕, a button or the next dictation (`AskCard.swift:76-81`).
It also floats over every Space (`.statusBar`, `.canJoinAllSpaces`) and over every window on Windows
(`HWND_TOPMOST`). Read an answer, go back to work without clicking, and the next Esc in vim, a dialog or a video is
eaten.

**Done looks like**
- A core state machine `AskCardDismissal` (TypelessCore, both platforms) with inputs `answerComplete(at)`,
  `keyElsewhere(at, isEscape, isAskKey)`, `mouseDown(at, insideCard)`, `tick(at)`. Its outputs are `close` and
  `swallowEsc: Bool`. Rules:
  - Esc closes the card, and Esc is swallowed.
  - From 1 s after the answer is complete, any other key typed into another app (not the Ask shortcut's keys) closes it
    and is **not** swallowed. So does a mouse-down outside the card.
  - A mouse-down inside the card keeps it.
  - With no input, it closes 120 s after the answer.
  - While the answer is still on its way, Esc cancels the question, as now.
- macOS: a listen-only `NSEvent.addGlobalMonitorForEvents(matching: [.keyDown, .leftMouseDown, .rightMouseDown])`
  while the card shows (removed on close), feeding the machine. Windows: the existing low-level keyboard/mouse hooks
  feed it, observe only, and never swallow anything but Esc.
- The answer is still in History (Answer section). The close is quiet, with no "Copied" or other notice.
- `testdata/ask-dismiss-cases.json` (≥ 8 cases), run by both core test suites.

**Files** `macos/Sources/TypelessCore/AskCommand.swift` (or a new `AskCardDismissal.swift`), its Windows twin,
`macos/Sources/OpenTypeless/AskCard.swift`, `SessionController.swift`, `AppDelegate.swift`;
`windows/src/OpenTypeless/UI/AskCard.cs`, `Session/SessionController.cs`, `App.xaml.cs`, the hook in
`windows/src/OpenTypeless/Input/`; the shared cases; both test projects.

**Acceptance** The shared cases pass on both. Manual (in the report): ask, type a word into TextEdit / Notepad → the card
is gone, and the word went in whole; ask, press Esc in vim → the card closes (that one Esc is swallowed, as designed);
the next Esc reaches vim.

---

## WO-81 — Ask card text: commands kept whole, the hint and ✕ fit, the whole answer scrolls (patch)

**Why** (MF-2, MF-3, SF-1, SF-2) Every `hud-answer.png` breaks "Use --" / "hard". The Windows de/fr hint is cut
("Esc zu…", "Échap p…", in `windows/{de,fr}-*/trimmed.txt`). The Windows ✕ is about 6 px of light grey. Answers stop
at 12 lines with "…", though `maxTokens` is 2048. The answer looks selectable, but the window never takes the focus.

**Done looks like**
1. `AskCommand.displayText(_:)` in both cores, used only by the card. A WORD JOINER (U+2060) goes after each `-` with a
   non-space on its right and either a non-space or a token start on its left (`--hard`, `e-mail`, `x86-64`, `-rf`). A
   line that stands alone and looks like a command (no sentence-final punctuation, and it holds `--`, `|`, `~`, `=` or
   `/`, or starts with a lowercase command word followed by an argument) gets the monospaced body style. Insert, Copy and
   Open in Scratchpad use the raw answer. `testdata/ask-display-cases.json`: input, display text, and "raw unchanged".
2. "Esc to close" moves to the header, as a secondary caption left of the ✕, on both apps. The foot holds only Insert,
   Copy and Open in Scratchpad. Windows ✕: a 28 × 28 px subtle button with a 12 px glyph in the secondary text colour.
3. The answer scrolls through all of itself. It is 3 lines tall, grows to 12, then scrolls, with no `lineLimit` /
   `MaxLines` and no ellipsis. The `expected` trim tag on the answer goes, because it isn't cut any more.
4. Text selection off in the answer (`textSelection(.disabled)`, `IsTextSelectionEnabled = false`), since a window that
   never becomes key can't copy a selection. Copy is the way.
5. Add a `hud-answer-long.png` snapshot: a 30-line answer scrolled to the end.

**Files** both `AskCommand`, both `AskCard`, `testdata/ask-display-cases.json`, both test projects, both snapshot tools
(the new picture), `i18n/strings.json` (only if a string moves; the hint keeps its key).

**Acceptance** All `hud-answer.png` show "--hard" whole. No `hud-answer` line in any `trimmed.txt`. The ✕ is visible in
`windows/en-light/hud-answer.png`. `hud-answer-long.png` shows the last line of the answer.

---

## WO-82 — Sync hardening (patch)

**Why** (SF-4, SF-5, SF-6, SF-10) These are rare gaps in otherwise careful sync code, and each could undo or delete
something on another computer.

**Done looks like**
1. **Folder switch.** Each run carries the folder it read (path, or a generation bumped by `restart`). `finish` drops
   an outcome from a folder that's no longer the current one, saves nothing, and syncs again
   (`FolderSync.swift:142-178`, `FolderSync.cs:175-226`).
2. **Ordered state writes on Windows** (`FolderSync.cs:387-397`). There is one writer, and only the latest pending
   state is written.
3. **macOS forced syncs** (`FolderSync.swift:112-122`): a `forced` flag like Windows' `_forced`, so a file event's sync
   isn't swallowed by an unrelated settings change.
4. **Vocabulary limit.** `SyncFolder.plan` adds remote vocabulary terms only up to `VocabularyTransfer.maxTerms`
   (1000). It keeps the newest, and the rest stay in the file, neither applied nor tombstoned. `Changes` gets
   `overLimit`, and the sync line says "12 terms over the limit not added". Add a shared case.

**Files** `macos/Sources/OpenTypeless/FolderSync.swift`, `windows/src/OpenTypeless/Services/FolderSync.cs`, both
`SyncFolder` cores, `testdata/sync-cases.json`, both General sync-row status lines, `i18n/strings.json`.

**Acceptance** New shared cases: limit; and "choose A, run in flight, choose B → state empty, B gets no tombstone
from A" as a unit test of the run tagging (both platforms, with a fake run). Existing sync cases still pass.

---

## WO-83 — Windows: the focus stays put after a removal (patch, Windows only)

**Why** (SF-7) `StylePage.cs:441-455` redraws the list after a ✕, throwing away the focused button. The focus falls to
the window's first stop. From there Ctrl+Z misses the page's `PageUndoKeys` (`UndoFoot.cs:313-322`), and Tab restarts
from the sidebar.

**Done looks like** There's one helper, `UndoFoot.RefocusAfterRemoval(list, index)`. After any removal from a list it
focuses the ✕ of the row now at `index`, or the one before, or the list's add field or the list itself when it's empty,
with `FocusState.Keyboard` when the removal came from the keyboard and `Programmatic` otherwise. It's used by
vocabulary, learned terms, snippets, Apps profiles, Providers and History. Undo puts the focus on the restored row's ✕
(or the History row).

**Files** `windows/src/OpenTypeless/UI/UndoFoot.cs`, `UI/Pages/StylePage.cs`, `AppsPage.cs`, `ProvidersPage.cs`,
`HistoryPage.cs`.

**Acceptance** A UI snapshot step (`crowded-en-style-undo.png`) logs the focused element after the scripted removal, and
it's the next row's ✕, not the search box. Manual: Tab to a ✕, Space, Ctrl+Z → the term is back and the focus is on
it.

---

## WO-84 — Pictures and words for Ask and sync; less trim noise (CI + patch)

**Why** (SF-3, SF-8) The sync row has never been pictured switched on. Neither have the Ask shortcut once set, the panel's
Ask tile, or a History question. "Ask" is a bare one-word row. On Windows, 28 snippet previews are listed as
unexpected trims in every en scenario.

**Done looks like**
- The Ask row subtitle: "Hold and ask a question; the answer shows above the capsule" (8 languages).
- The sync row subtitle when off: "Shares vocabulary, snippets and app settings with your other computers. No keys."
- New snapshots on both apps:
  - `shortcut-ask-set-en.png`;
  - `popover-en-ask.png`;
  - `history-question-en.png` (a sample question record with its answer);
  - `general-sync-on-en.png`, from a snapshot flag with a fake folder path and a canned status of 2 min ago, 3 added,
    1 updated. It never reads or writes a folder.
- Windows `TrimAudit.Expected` on snippet expansion previews.

**Files** both `ShortcutPage`s, both General sync rows, both snapshot tools and their sample data, the Windows snippet
row, `i18n/strings.json`, `scripts/ci/check_snapshots.py` (if it lists expected names).

**Acceptance** The four pictures exist in all scenarios that list pages, and Windows en `trimmed.txt` has no
`crowded-en-style` lines under "unexpected".

---

## WO-85 — History: a long dictation shows only what changed (minor)

**Why** This is the owner's standing complaint. On a 2,674-word dictation, the detail shows the cleaned text and then
"What clean-up changed" with all of it again (`*/en-light-used/history-long-end-en.png`). Finding the eight real edits
means scrolling through 5,000 words.

**Done looks like**
- When the dictation is longer than 3 paragraphs or 400 words, "What clean-up changed" shows the changed paragraphs
  only, each with its first unchanged sentence as context. Runs of unchanged paragraphs collapse into one quiet line,
  "4 paragraphs unchanged", which opens in place.
- A header line reads "12 changes in 9 of 14 paragraphs · Previous · Next". The buttons, and `[` / `]` keys on both
  apps, scroll to each change in turn and highlight it briefly.
- Shorter dictations look exactly as now.
- The split into paragraphs and the collapsing are in `CleanupDiff` (both cores), with shared cases (input diff →
  blocks: changed, context, collapsed(n)).
- While the size is being worked out, the macOS footer shows "7 dictations" with nothing after it, instead of
  "7 dictations · …".

**Files** `CleanupDiff.swift/.cs`, `testdata/cleanup-diff-cases.json` (or a new `diff-blocks-cases.json`), both
`HistoryPage`s, `i18n/strings.json`.

**Acceptance** `history-long-end-en.png` fits every change of the sample in one screen, or shows the collapse lines. A
new `history-long-next-en.png` shows a change after Next. The shared cases pass on both.

**Expected effect** History +0.25 (both).

---

## WO-86 — Sync: see a kept version, and use it (minor)

**Why** WO-76 promises that a conflict never drops an edit silently. The losing value is kept in `replaced`, inside a
JSON file nobody reads. Wispr Flow just overwrites, so showing the kept version would put us ahead.

**Done looks like**
- When the last sync kept a version, the sync row's line reads "Synced 2 min ago: 1 updated · 1 older version kept ·
  Show".
- Show opens a small sheet or flyout listing each kept version. Each one reads, for example, `Snippet "addr" — this
  Mac: "12 Oak St"; kept from Office-PC: "12 Oak Street"`, with **Use this** (which applies the kept value as a new
  local change) and **Dismiss** (which clears that entry's `replaced`). At most 50 are listed, newest first, with "and
  12 more" below.
- The list is bounded and scrolls inside the sheet. It doesn't grow the page.

**Files** both `SyncFolder` cores (a `keptVersions(entries)` query, plus a "use"/"dismiss" stamp), both `FolderSync`s,
both General sync rows, `testdata/sync-cases.json`, `i18n/strings.json`, a `general-sync-kept-en.png` snapshot.

**Acceptance** Shared cases: Use this → the kept value wins on every computer at the next sync; Dismiss → `replaced` is
gone, and the value is unchanged.

**Expected effect** Features +0.25, General +0.25.

---

## WO-87 — Vocabulary that scales: only the relevant terms go in the prompt (minor, behind an eval)

**Why** `Prompts.appendix` (`Prompts.swift:191-197`) sends every vocabulary term, plus the learned misheard pairs, with
every clean-up. With sync, two computers' lists add up to as many as 1000 terms, about 4k tokens on each dictation.
That costs money and latency, and it can make the model reach for terms that weren't said. It's the prompt-side twin of
the owner's "lists that grow without bound". Speech-to-text hints are already capped (`VocabularyHints.maxTerms = 100`).

**Done looks like**
- `VocabularyHints.forPrompt(terms, transcript, recent)` in both cores:
  - It includes every term whose words, or whose heard-as forms, match the raw transcript (fuzzy, as the misheard
    matching does), plus the most recently added or used terms.
  - It's capped at 150 terms in all, and it keeps the vocabulary's order.
  - Under 150 terms, nothing changes, so the prompt bytes are identical.
- The prompt text itself doesn't change (the appendix's wording is kept). Only the list it gets is picked, so the SHA
  pins of the base prompts stay.

**Eval plan first** Use `eval/polish-holdout.json` plus a new `eval/polish-bigvocab.json`: 25 cases, each with a
600-term vocabulary that includes the 1–3 terms the case needs, `mustContain` on those terms and `mustNotContain` on
near-miss terms. Ship only if bigvocab passes ≥ 90 % with the cap and the holdout set doesn't regress. Report the token
counts before and after.

**Files** `VocabularyHints.swift/.cs`, both `SessionController`s (the call), the eval files, `eval/README.md`, shared
cases `testdata/vocabulary-prompt-cases.json`.

**Expected effect** Accuracy +0.25 for large vocabularies, Performance +0.25 (prompt size).

---

## WO-88 — Ask a follow-up (minor, feature)

**Why** Wispr Flow's Command Mode and ChatGPT's voice let you keep going: "and how do I undo that?" Today each Ask
stands alone. A second question about the answer just shown has to repeat everything.

**Done looks like**
- While the card shows (WO-80's rules), pressing the Ask shortcut again asks a follow-up. The request carries the last
  question and answer (up to 3 turns, each answer capped at 2,000 characters) as earlier turns. The card shows the new
  question under the old answer, and the new answer streams below. The card keeps its size limits and scrolls.
- With no card showing, Ask starts fresh, as now.
- History keeps each turn as its own question record, linked by a `thread` id. The detail shows "Follow-up to: <first
  question>".
- The prompt gets a short variant piece for follow-ups, byte-identical and SHA-pinned. `eval/ask-cases.json` gains 8
  two-turn cases.

**Files** both `AskCommand`s (turns in the request), `Prompts.swift`/`Prompts.cs`, `testdata/prompt-variant-cases.json`,
both `SessionController`s, both `AskCard`s, both History details, `eval/ask-cases.json`, `i18n/strings.json`, a
`hud-answer-followup.png` snapshot.

**Expected effect** Features +0.25, HUD +0.25.
