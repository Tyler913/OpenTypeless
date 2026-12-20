# Round 14c judge: 3.7.0 (PR 105 one Undo, PR 106 sync folder + CI pictures, PR 107 Ask by voice), both apps

*Judge 14c, 2026-12-20. Pictures: `ci-screenshots` branch `pr-107/{macos,windows}/…` (`SOURCE.txt`: commit `95975f36`,
run 50635296207): 524 off-screen images per app, plus three macOS live runs (126 images, every titled window key). I
read both `summary.md` files, every scenario's `trimmed.txt` and `wordbreaks.txt`, all 21 `hud-answer.png` and a broad
sample (General, Shortcut, panel, History used/long/deleted, Providers removed, crowded Style, fr/de pages). Code read at
`claude/judge-14c` = main = 3.7.0 (`8ada1e2f`). `dotnet test windows/tests/TypelessCore.Tests`: 691 passed, 9 skipped,
0 failed. `python3 i18n/check.py`: 948 strings, 0 problems. There are no new perf tables, and the Ask eval wasn't run
(no key), so Performance and Accuracy keep 14b's scores.*

The scale is the same as 13a–14b: 10 is better than anything on the market, 5 is the average competitor. Scores are
conservative: one drops for anything the owner would see in a week of daily use. Δ is against **14b** (3.4.0). Between
14b and now, 3.4.1 (WO-79) fixed 14b's MF-1, MF-2 and SF-1…6, so 14b's History and Undo deductions are re-scored here.

## Scores (3.7.0 vs 14b)

| Module | macOS | Δ | Windows | Δ | Main evidence |
|---|---|---|---|---|---|
| Home | 8.5 | 0 | 8.25 | 0 | Nothing changed. `wordbreaks.txt` is empty in all 18 scenarios |
| General | 8.75 | 0 | 8.5 | 0 | New "Sync folder · Choose Folder…" row (`*/en-light/default-en-general.png`). No subtitle says what it shares, and **no picture shows it switched on**: the "Synced 2 min ago: 3 added, 1 updated" status is unseen (SF-3) |
| Shortcut | 8.5 | 0 | 8.25 | 0 | "Ask · Not set" in More shortcuts (`*/en-light/default-en-shortcut.png`). It's a bare one-word title beside "Paste last dictation", with no line saying what it does (SF-3) |
| Vocabulary & Style | 9.25 | +0.25 | 9.0 | +0.25 | ⌘Z now goes by character (no more ⌘W on AZERTY) and works after adding a term. Unified `UndoNote` (`*/en-light/crowded-en-style-undo.png`). Vocabulary syncs. The Windows glyph is drawn now. **Windows: removing a term redraws the list and drops the focus** (SF-7) |
| Apps | 9.0 | +0.25 | 8.5 | +0.25 | Same `UndoNote`, 10 s, page-wide keys. Profiles sync with both platforms' app ids |
| Providers | 9.0 | +0.25 | 8.5 | +0.25 | `providers-removed-en.png` finally shows "Removed “OpenAI” · Undo" in the row's place, on both apps. Choosing a pending provider in Models cancels its removal. Windows swaps one row instead of redrawing the page |
| Models | 8.75 | 0 | 8.25 | 0 | Unchanged |
| History | 8.75 | +0.25 | 8.75 | +0.5 | Deletes stack, and Windows ignores Delete auto-repeat (14b's MF-1 is fixed, so Windows gets back its −0.25). Page-wide ⌘Z / Ctrl+Z. "Question" badge and an Answer section. **The long-dictation diff is still the whole 2,674 words again under the cleaned text** (`*/en-light-used/history-long-end-en.png`, the owner's complaint, WO-85). macOS footer reads "7 dictations · …" while the size is computed (`macos/en-light-used/history-long-en.png`) |
| Scratchpad / panel / search | 8.25 | 0 | 8.5 | 0 | The Ask tile only shows once the shortcut is set, and no picture shows it (SF-3) |
| Onboarding | 8.25 | 0 | 8.25 | 0 | Unchanged. WO-73 is open |
| HUD | 8.5 | 0 | 8.25 | −0.25 | The Ask card is a good piece of design: glass, the question on one line, Insert / Copy / Open in Scratchpad, never takes focus. But: **"Use --" / "hard instead…" breaks the flag over two lines in every `hud-answer.png`, on both apps** (MF-2). **The card swallows Esc system-wide for as long as it stays up, and it never goes away on its own** (MF-1). **Windows cuts "Esc zum Schl…" and "Échap p…"** (`windows/{de,fr}-*/trimmed.txt`; `windows/fr-dark/hud-answer.png`), and its ✕ is a 6 px light-grey glyph (MF-3). For Windows: +0.25 for the card, −0.5 for the cuts, the ✕ and the shared bugs. For macOS: +0.25, −0.25 |
| Performance | 8.75 | 0 | 8.0 | 0 | Not re-measured. WO-74 is held |
| Accuracy / LLM quality | 7.5 | 0 | 7.5 | 0 | `baseAskPrompt` is SHA-pinned, and `eval/ask-cases.json` has 37 cases, but the two-model table still says "not measured yet". WO-73 is open |
| Feature completeness | 9.0 | +0.75 | 9.25 | +0.75 | Two competitor features landed: sync through a folder (Wispr Flow syncs its dictionary) and Ask by voice (Wispr Command Mode, Typeless ask). Each was expected to add +0.5. Held at +0.75 together: Ask stops reading at 12 lines (SF-1), and sync keeps conflicts where nobody can see them (WO-86) |

Averages: macOS **8.63** (14b: 8.50, +0.13), Windows **8.41** (14b: 8.29, +0.12).

## Claims checked

| WO | Claim | Verdict |
|---|---|---|
| 79 | Stacked deletes; Windows ignores auto-repeat; can't delete the live record; ⌘Z by character; ⌘Z after add; page-wide History/Providers keys; pending provider cancelled on select; one-row swap; glyph drawn | **Holds** in code. `PageUndoKeys` (`UndoFoot.swift:251-282`) matches `charactersIgnoringModifiers == "z"`, and it defers only to a non-empty text view that can undo. Windows checks `WasKeyDown` (`UndoFoot.cs:321`) |
| 78 | One `UndoNote`, 10 s, verb-first wording, a stack per page, lasting across page switches | **Holds** in pictures (`crowded-en-style-undo`, `providers-removed-en`, `history-deleted-en`: one look on both apps). On Windows the arrow glyph is a ↵, and macOS draws ↶. That's a small mismatch, not worth an order |
| 76 | Merge per entry, `replaced` kept, 180-day tombstones, atomic writes, conflict copies merged, unreadable file kept aside after 10 min, waits for open Undos, no keys | **Holds** in code and in the shared cases (`SyncFolderTests` pass). A careful piece of work: lists are applied only when the snapshot didn't move during the read, and a joining computer yields to the folder. Three real but rare gaps: SF-4, SF-5, SF-6. Nothing is pictured with sync switched on |
| 72 | Live wide windows fitted to the screen, the size message the right way round, expected trims apart | **Holds**: `macos/en-light-live/window-sizes.txt` says "1600 × 1000 fitted to the screen's visible frame 1024 × 677 pt". Windows still lists the 28 one-line snippet previews of `crowded-en-style*.png` as *unexpected*, which buries real trims like the card's (SF-8) |
| 75 | Ask shortcut, the card streams, Insert/Copy/Scratchpad, Esc closes, nothing automatic, selection as subject, History badge, pinned prompt, `hud-answer.png` | **Holds as written**. The way it closes is the problem (MF-1), and so is the way it wraps (MF-2). Insert really does go to the app in front: macOS uses `.nonactivatingPanel` + `acceptsFirstMouse` (`AskCard.swift:114-135`), Windows uses `WS_EX_NOACTIVATE` + `MA_NOACTIVATE` (`AskCard.cs:130, 304-308`). A new dictation closes the card first, so a late Insert can't race it. Terminals and line-copying editors are refused before ⌘C/Ctrl+C (`SelectionReader`), so Ask never sends Ctrl+C into a console |

## MUST-FIX (3.7.1, patch)

**MF-1: The Ask card keeps Esc from every app until it is closed, and nothing closes it but Esc, ✕, a button or the next
dictation (both apps).**
- macOS `AppDelegate.swift:70-76` and `:84`: `hotkey.swallowsEscape = state != .idle || stage != .hidden`.
  `SessionController.swift:512-518` turns that Esc into `askCard.close()`. `AskCard.swift:76-81` is the only place the
  card closes, and it has no timer and no reaction to the user moving on. The panel is `.statusBar` level and
  `.canJoinAllSpaces` (`AskCard.swift:120-123`), so it also floats over every Space and full-screen app.
- Windows `App.xaml.cs:109` and `:118-119`, `SessionController.cs:566-573`, the same pattern. The card is `HWND_TOPMOST`
  (`AskCard.cs:229`).
- What the owner hits: ask a question, read the answer, and don't click anything. Go back to work. The next Esc anywhere
  (leaving vim's insert mode, closing a dialog, a browser's full-screen video) is eaten, and the card stays over the
  screen until then.
- **Fix (WO-80):** the card closes, and stops taking Esc, as soon as the user clearly moves on. That means a mouse-down
  outside the card, or a key typed into another app other than Esc and the Ask shortcut's own keys, after a 1 s grace
  from when the answer is complete. Use a listen-only monitor (macOS `addGlobalMonitorForEvents` for
  `.leftMouseDown/.rightMouseDown/.keyDown`; Windows: the existing low-level hook, which only *observes* those). With no
  input at all, it closes 2 minutes after the answer. The answer stays in History (Answer section), so nothing is lost.
  Put the rule in a small core state machine (`AskCardDismissal` in both cores, shared `testdata/ask-dismiss-cases.json`:
  key in another app → close and stop swallowing; Esc → close and swallow; mouse inside the card → stays; key during the
  grace → stays; 120 s idle → close).

**MF-2: Answers break inside command-line flags and code: "Use --" / "hard instead to drop them too." (both apps, every
`hud-answer.png` in all 9 + 3 scenarios).**
- `AskCard.swift:212-219` (`Text(model.answer)`) and `AskCard.cs:106, 141` (`TextBlock` with wrap) use the system line
  breaker, which may break after a hyphen. Text from `baseAskPrompt` ("A command, code or a formula goes on a line of
  its own") is full of `--soft`, `-rf`, `HEAD~1`, `a-b`. The owner named this one in the brief.
- **Fix (WO-81):** add `AskCommand.displayText(_:)` in both cores, for the card only. Insert, Copy and Scratchpad keep the
  raw answer byte for byte. It puts a WORD JOINER (U+2060) after each `-` that has a non-space on its right and on its
  left (or that starts a token, as in `--hard`), so "--hard", "e-mail" and "x86-64" never break inside. A line the prompt
  put on its own that looks like a command (no sentence-ending punctuation, and it starts with a known command word or
  holds `--`, `|`, `/`, `~` or `=`) is drawn in the monospaced body style with no wrapping inside its tokens. Shared
  `testdata/ask-display-cases.json` (input → display text, and the raw text is unchanged). Acceptance: every
  `hud-answer.png` reads "Use --hard" on one line, and Copy gives no U+2060.

**MF-3: The Windows card cuts its own hint in de/fr, and its ✕ is barely visible.**
- `windows/de-light/trimmed.txt` and `de-dark/trimmed.txt`: `hud-answer.png: Esc zum Schließen`. fr: `Échap pour fermer`.
  On screen they read "Esc zu…" and "Échap p…" (`windows/fr-dark/hud-answer.png`). `AskCard.cs:191-209`: three Auto
  columns of buttons with "Im Notizblock öffnen" leave the star column too little room. macOS fits all four languages.
- The ✕ (`AskCard.cs:173-182`, `IconSize.Small` with `Background = null`, `Padding = XS`) draws about 6 px of light grey
  (`windows/en-light/hud-answer.png`, top right). macOS draws a 20 pt secondary ✕.
- **Fix (WO-81):** move "Esc to close" into the header, as a caption just left of the ✕, on both apps, so the foot is
  only the three buttons. Make the Windows ✕ a 28 × 28 px subtle button with a 12 px glyph in the secondary text
  colour, as the HUD's own close is. Acceptance: no `hud-answer.png` line in any `trimmed.txt`.

## SHOULD-FIX

1. **A long answer can't be read in the card.** `AskCommand.maxTokens = 2048`, but the text is `lineLimit(12)` /
   `MaxLines = 12` with an ellipsis (`AskCard.swift:215`, `AskCard.cs:141-142`). "Write an email to…" stops mid-sentence
   at line 12, and the scroll only reaches that far. Fix: the scroll view holds the whole answer (it stays 3 lines tall,
   growing to 12, then scrolls). Drop the line limit. (WO-81)
2. **The answer looks selectable but isn't.** `.textSelection(.enabled)` (`AskCard.swift:219`) and
   `IsTextSelectionEnabled` (`AskCard.cs:143`) sit in a window that never becomes key, so a drag selects nothing that
   ⌘C/Ctrl+C can copy. Either turn selection off, or let a drag inside the answer make the card key just for that (and
   hand the focus back on close). Turning it off is simpler and honest. (WO-81)
3. **New features with no pictures and no words.** Add a subtitle to the Ask row: "Hold and ask a question; the answer
   shows above the capsule". Add pictures, on both apps: `shortcut-ask-set-en.png` (Ask set, the subtitle),
   `popover-en-ask.png` (the panel tile once set), `history-question-en.png` (badge and Answer section) and
   `general-sync-on-en.png` (a snapshot flag with a fake folder and a canned `.synced(2 min ago, 3 added, 1 updated)`
   status, which never touches the disk). (WO-84)
4. **Sync: switching folders while a sync is running can carry the old folder's state into the new one.**
   `FolderSync.swift:65-69` (`choose`) resets the state, but a run already in flight (`running`, `:142-145`) finishes
   into `finish` (`:165-178`), which only checks `folder != nil`. It applies that run's plan and saves the *old* folder's
   entries, tombstones included, as the new folder's state. The next sync can then push old tombstones into the new
   folder and delete terms other computers there still have. Windows is the same: `FolderSync.cs:70-74`, `:175-186`,
   `:209-226`. Fix: stamp each run with the folder path (or a generation counter bumped by `restart`), and have `finish`
   drop an outcome whose folder isn't the current one, then sync again. Test: choose A, start a slow run, choose B, let
   the run finish → the state is empty, and B gets no tombstones from A. (WO-82)
5. **Windows saves the sync state out of order.** `FolderSync.cs:387-397`: every sync starts its own `Task.Run` write.
   Two syncs 2 s apart (a file event right after a local change) can finish in the wrong order and leave an older
   state on disk. At the next launch, an entry that differs from that older state is stamped "now" and beats a newer
   edit from the other computer (it's kept in `replaced`, but it is undone). macOS uses one serial queue. Fix: one
   writer, latest wins (a `SemaphoreSlim(1)` plus "skip if a newer one is queued"). (WO-82)
6. **macOS can drop a file event's sync.** `FolderSync.swift:112-122`: `schedule(onlyIfChanged:)` cancels the pending
   item. A file event's forced sync, replaced within 2 s by any settings change that doesn't touch the synced lists, then
   returns early (`lastSnapshot == syncSnapshot()`). The other computer's change waits for the 5-minute poll. Windows
   keeps a `_forced` flag (`FolderSync.cs:118-131`). Port it. (WO-82)
7. **Windows loses the keyboard focus on every ✕ removal.** `StylePage.cs:441-455` calls `RenderTerms()`, which throws
   away the button that had the focus. The other pages that redraw their list on removal (learned terms, snippets, Apps,
   History rows) very likely do the same; check each. The focus then falls
   back to the window's first stop (the sidebar's "Find a setting", where `crowded-en-style-undo.png` and
   `providers-removed-en.png` show the caret; check whether that's the snapshot tool or this). From there Ctrl+Z
   doesn't reach `PageUndoKeys` (`UndoFoot.cs:313-322` listens on the page), and Tab starts over from the top. Fix:
   after a removal, focus the ✕ of the row now at that index (or the one before, or the list when it's empty). Make
   this one helper in `UndoFoot.cs`, used by all four pages. (WO-83)
8. **Windows trimmed-text noise.** The 28 snippet previews in `crowded-en-style*.png` are one-line previews by design,
   yet they're listed as *unexpected* in every en scenario, above the real trims (the card's hint was nearly lost
   among them). Tag them `TrimAudit.Expected`, as the dictation previews are. (WO-84)
9. **History on long dictations** (the owner's standing complaint): the detail shows the cleaned text, then "What
   clean-up changed" repeats all of it with marks. That's 2,674 words twice (`*/en-light-used/history-long-end-en.png`).
   It's a minor-version change (WO-85).
10. **Sync merges past the vocabulary's own limit.** Import refuses past `VocabularyTransfer.maxTerms = 1000`
    (`VocabularyTransfer.swift:40`), but `SyncFolder.plan` (`SyncFolder.swift:474-520`) adds every remote term. Two
    computers near the limit end up over it, and the whole list goes into every clean-up prompt
    (`Prompts.swift:191-197`, no cap). That's a list that grows without bound, in the request. See WO-87 for the real
    fix. Until then, cap the applied vocabulary at `maxTerms` (newest kept, the rest left in the file and not
    tombstoned) and say so in the sync line ("12 terms over the limit not added"). (WO-82)

## Version

MF-1…3 and SF-1…8 and SF-10 are fixes → **3.7.1** (WO-80…84). WO-85…88 are UI and feature work → **3.8.0**.
