# Round 15a judge: 3.9.0 (PR 108 = 3.8.0, WO-80…84; PR 109 = 3.9.0, WO-85, WO-86), both apps

*Judge 15a, 2026-12-20. Pictures: `ci-screenshots` branch `pr-109/{macos,windows}/…` (`SOURCE.txt`: commit
`21e35778`, run 50667965708). There are 579 off-screen images per app, plus 129 macOS live ones (every titled window
key). I read both `summary.md` files, every scenario's `trimmed.txt` and `wordbreaks.txt`, and
`windows/en-light/window-sizes.txt`. I looked at every new picture (`general-sync-on`, `general-sync-kept`,
`hud-answer-long`, `history-long-next`, `history-question`, `shortcut-ask-set`, `popover-*-ask`) and at a broad
sample (`hud-answer` in en/de/fr light and dark, `history-long-*`, `default-de-{general,shortcut}`,
`narrow-en-general`, and 3.7.0's `pr-107/macos/en-dark/hud-answer.png` for comparison). I read the code at
`claude/judge-15a`, which is main at 3.9.0 (`22551510`). `dotnet test windows/tests/TypelessCore.Tests`: 704 passed,
9 skipped, 0 failed. `python3 i18n/check.py`: 993 strings, 0 problems. There are no new perf tables, and the Ask eval
wasn't run (no key). So Performance and Accuracy keep 14c's scores.*

The scale is the same as in 13a–14c. A 10 is better than anything on the market, and a 5 is the average competitor.
Scores are conservative: one drops for anything the owner would see in a week of daily use. Δ is against **14c**
(3.7.0).

## Scores (3.9.0 vs 14c)

| Module | macOS | Δ | Windows | Δ | Main evidence |
|---|---|---|---|---|---|
| Home | 8.5 | 0 | 8.25 | 0 | Unchanged |
| General | 8.5 | −0.25 | 8.5 | 0 | The sync row is now pictured and explained (`*/en-light/general-sync-on-en.png`), and there's a kept-versions list. **But on macOS the row's line is cut to "…4 older versions kep…", so the "Show" link that opens the list is never on screen** (`macos/en-light/general-sync-kept-en.png`, `trimmed.txt`). The feature can't be reached at the size the window opens at, or at wide (MF-1). **On Windows the same line wraps into a narrow 5-line column beside the two buttons, and it breaks the path inside a word**: "C:\Users\Sample\OneDrive / \OpenTypeless" (`windows/en-light/general-sync-on-en.png`, `wordbreaks.txt`, MF-1). macOS de/fr also cut the new "off" line (MF-3). Windows: +0.25 for the list, −0.25 for the column |
| Shortcut | 8.5 | 0 | 8.5 | +0.25 | The Ask row has its line now (`*/en-light/shortcut-ask-set-en.png`). **macOS cuts it in de and fr**: "Halte gedrückt und stell eine Frage; die Antwort erscheint ü…" (`macos/de-light/default-de-shortcut.png`, MF-3) |
| Vocabulary & Style | 9.25 | 0 | 9.25 | +0.25 | Windows focus after a ✕ holds: `windows/en-light/window-sizes.txt` says "focus after pressing “Remove 克劳德 → Claude”…: Button “Remove TypeList → Typeless”, the next row's ✕". 14c's SF-7 is closed |
| Apps | 9.0 | 0 | 8.5 | 0 | Focus helper used here too. Nothing pictured changed |
| Providers | 9.0 | 0 | 8.5 | 0 | Unchanged |
| Models | 8.75 | 0 | 8.25 | 0 | Unchanged |
| History | 9.0 | +0.25 | 9.0 | +0.25 | **The owner's complaint is answered.** A 2,674-word dictation shows "20 changes in 5 of 14 paragraphs · Previous · Next", only the changed paragraphs, context sentences in grey and "› 3 paragraphs unchanged" (`*/en-light-used/history-long-{end,next}-en.png`). Next lights the second block on both apps. The macOS footer reads "7 dictations · 111 KB" with no "· …". Held at +0.25: **the Previous · Next line scrolls away with the text**, so at the end of a long comparison the buttons are off screen (`history-long-end-en.png`, SF-2). Next and Previous step by paragraph while the header counts 20 changes. The Answer section draws `git reset --soft HEAD~1` in the proportional face (`windows/en-light/history-question-en.png`, SF-5) |
| Scratchpad / panel / search | 8.25 | 0 | 8.5 | 0 | The Ask tile is pictured (`macos/en-light/popover-en-ask.png`). The Scratchpad note preview is still an unexpected trim on both apps (SF-9, from before) |
| Onboarding | 8.25 | 0 | 8.25 | 0 | Unchanged. WO-73 is open |
| HUD | 8.75 | +0.25 | 8.75 | +0.5 | All of 14c's MF-1…3 and SF-1/2 hold (see "Claims checked"). "--soft" and "--hard" stay whole, the command line is monospaced, the Windows ✕ is a real 28 px button, de/fr fit, and a 30-line answer scrolls to "30. Lock the door behind you." (`*/en-light/hud-answer-long.png`). **New: the question is now cut in every `hud-answer.png`**, "What's the git command to undo the l…" (de: "…to undo…"). The hint took its room. On Windows the cut is hidden under `TrimAudit.Expected` (MF-2). Each app: +0.25 per bug class fixed, −0.25 for the title |
| Performance | 8.75 | 0 | 8.0 | 0 | Not re-measured. The long comparison is worked out off the main/UI thread on both apps. WO-74 is held |
| Accuracy / LLM quality | 7.5 | 0 | 7.5 | 0 | No eval run. WO-73 and WO-87 are open |
| Feature completeness | 9.0 | 0 | 9.5 | +0.25 | Kept versions with Use this / Dismiss, and device names in the file: no competitor shows a sync conflict at all. On macOS the list can't be opened from the row as drawn (MF-1), so it isn't counted there yet. Sync hardening (WO-82) holds |

Averages: macOS **8.64** (14c: 8.63, +0.01), Windows **8.52** (14c: 8.41, +0.11).

macOS barely moves. Its History and HUD gains are paid back by a General row that hides the new feature and by new
cut lines in de/fr. Those are exactly the "many small UI bugs" the owner keeps naming. Every one of them is in this
round's `trimmed.txt`, so CI already reports them; nobody acted on them.

## Claims checked

| WO | Claim | Verdict |
|---|---|---|
| 80 | Card closes on a key elsewhere or a click outside (after 1 s), or after 120 s; only Esc swallowed; listen-only monitors; shared cases | **Holds.** Every path stops the monitors and the timer: `begin` → `stopWatching`, `finish` → `startWatching` (which stops first), and `close`. A late `finish` after an Esc is refused by `stage != .hidden` (`AskCard.swift:83`, `AskCard.cs:71`). Nothing eats keys: the macOS global and local monitors return the event, and the Windows `WatchForCard` only enqueues (`HotkeyMonitor.cs:329-333, 352-357`). The gap: scrolling doesn't count as activity (SF-4) |
| 81 | `displayText` with U+2060, monospaced command lines, hint in header, 28 px ✕, whole answer scrolls, no selection, `hud-answer-long.png` | **Holds** in every `hud-answer*.png`. Copy, Insert and Scratchpad still take the raw answer. The header move cut the question (MF-2) |
| 82 | Run tickets on folder switch, Windows writes through `WriteQueue`, macOS `forced`, vocabulary limit with `Plan.state` | **Holds** in code (`FolderSync.swift:236-244`), and the shared cases pass |
| 83 | Windows refocus after removal | **Holds** (the `window-sizes.txt` line above) |
| 84 | Ask and sync subtitles, four new pictures, Windows snippet previews expected | **Holds**, except that the new subtitles are cut on macOS de/fr (MF-3), and the en sync status is cut on macOS (MF-1) |
| 85 | Long comparison: changed paragraphs only, collapse lines, summary · Previous · Next, `[` `]`, Show N more, off the main thread | **Holds.** Switching records quickly is safe. macOS keys outcomes by record ID and checks the texts (`HistoryPage.swift:1632-1643`). Windows renders a late result into the detached detail's own `Border`, which is harmless, and `ChangeStep` is only cleared by its own owner (`HistoryPage.cs:1447-1454`). Detached compares aren't cancelled, which costs CPU and is never wrong. The `[` / `]` monitor goes with `onDisappear`, and a focused text field keeps the keys on both apps. See SF-2, SF-10, SF-11 |
| 86 | Kept versions with Use this / Dismiss, choices synced, 50 newest in a fixed 280-pt area | **Holds** in the cores and the shared cases. Use this is applied as a local change, and Dismiss re-stamps the entry. **The Use this / Dismiss buttons in `general-sync-kept-en.png` are greyed on both apps on purpose** (the sample disables them: `KeptVersionsSheet.swift:89-91`, `KeptVersionsDialog.cs:132-134`), so the picture reads as broken (SF-6). Dismiss can undo a newer edit from another computer (SF-1) |

## MUST-FIX (3.9.1, patch)

**MF-1: The sync row has no room for its own line: macOS hides the "Show" link, and Windows squeezes it into a column
(both apps).**
- macOS: `SyncFolderRow` (`SettingsFile.swift:199-225`) puts the folder, the status and the kept link into one
  `CardRow` subtitle. Beside it are two `.fixedSize()` buttons, Stop Syncing and Change Folder… (`:214-222`), in a
  half-width card. `CardRow` gives a line with a link 3 lines (`DesignSystem.swift:937`), and the text needs 4. So
  "· Show" is cut every time (`macos/*/general-sync-kept-*.png`, `macos/en-light/trimmed.txt`). Even with no versions
  kept, the en status is cut ("Synced 2 min ago: 3 added, 1…", `general-sync-on-en.png`).
- Windows: `GeneralPage.cs:348-367` does the same. The `TextBlock` wraps without a limit, into about 160 px: 5 lines,
  and the path breaks inside a word (`windows/*/wordbreaks.txt`, `general-sync-on-en.png`). A real OneDrive path,
  `C:\Users\<name>\OneDrive - Company\…`, is longer still.
- **Fix (WO-89):** the sync row puts the status under the title-and-buttons line, across the whole row (a `CardRow`
  "detail below" variant). Windows shortens the path the way macOS does ("OneDrive › OpenTypeless", the full path in
  the tooltip). "Show" becomes a small bordered **Review…** button in the trailing group while versions are kept.

**MF-2: The Ask card cuts its own question (both apps, every `hud-answer*.png`, all languages).**
- "Esc to close" moved into the header (`AskCard.swift:283-287`, `AskCard.cs:261-266`). The question keeps one line
  (`AskCard.cs:225-231`, `MaxLines = 1`, tagged `TrimAudit.Expected`) and loses about 90 px. So "What's the git
  command to undo the last commit?" reads "…undo the l…", and in German "…to undo…". The question is what tells the
  user which answer this is.
- **Fix (WO-90):** the question gets up to 2 lines. The hint becomes the small `esc` keycap the Shortcut page already
  draws, next to the ✕, with "Esc to close" as its tooltip and accessible name. Remove the `Expected` tag from the
  question. A question longer than 2 lines may still be cut, and only that cut is expected.

**MF-3: New lines cut in German and French on macOS.**
- `macos/{de,fr}-*/trimmed.txt` list 5 unexpected cuts, all new in 3.8.0 (WO-84):
  - the sync row's off line: "Teilt Vokabular, Textbausteine und App-Einstellungen mit deinen anderen Compute…", in
    `default-`, `wide-` and `search-de-general`;
  - the Ask row's line: "Halte gedrückt und stell eine Frage; die Antwort erscheint ü…", in `default-de-shortcut` and
    `shortcut-ask-set-de`.
- `CardRow` caps a line at 2 (`DesignSystem.swift:937`), and these translations need 3 beside their controls.
  Windows fits them.
- **Fix (WO-91):** shorten the de/fr text. For example: "Teilt Vokabular, Textbausteine und App-Einstellungen. Ohne
  Schlüssel." and "Halten und fragen; die Antwort erscheint über der Kapsel". Also add a CI gate: an *unexpected* line
  in any `trimmed.txt` or `wordbreaks.txt` that wasn't in the previous run fails `check_snapshots.py`. Two of this
  round's three must-fixes were in the report and went unread.

## SHOULD-FIX

1. **Dismiss can undo a newer edit made on another computer.**
   - `SyncFolder.dismissKept` (`SyncFolder.swift:769-779`; `SyncFolder.cs:741-760`) re-stamps the local entry at
     `now` with its old value. It checks only the local state's `updatedAt`.
   - Suppose the other computer changed that entry after this one's last sync, and the change is already in the
     folder. Then the re-stamp is newer and wins (`merge`, `:405-446`). The other computer's edit is undone, and it
     comes back as a fresh "older version kept".
   - Fix: carry the dismissals into `plan`. Re-stamp only when the folder's entry still has the listed `updatedAt`;
     otherwise drop the dismissal and list again. Add a shared case. (WO-92)
2. **The long comparison's navigation scrolls away.**
   - The header (`HistoryPage.swift:1263-1273`; `HistoryPage.cs:1426`) is at the top of the comparison. At its end
     (`history-long-end-en.png`), there is no Previous or Next on screen.
   - Next steps by changed block (5) while the header counts changes (20), so the user can't tell where they are.
   - Fix: put "‹ 2 of 5 ›" into the floating action bar while a long comparison shows, on both apps. It stays on
     screen and states the position in paragraphs. (WO-93)
3. **Windows: the long comparison's header can't wrap.** It's a horizontal `StackPanel` (`HistoryPage.cs:1426-1438`).
   In de at the minimum width, "20 Änderungen in 5 von 14 Absätzen · Vorherige · Nächste" runs past the detail. macOS
   uses `ViewThatFits`. No picture is taken at that size, so add `narrow-de-history-long`. (WO-93)
4. **The Ask card's idle clock ignores scrolling.** The watched events are key-downs and mouse-downs only
   (`AskCard.swift:116`, `HotkeyMonitor.cs:352`). Someone reading a 30-line answer with a trackpad or wheel for 2
   minutes has it closed mid-read. Also, while the answer streams past 12 lines, the view stays at the top and new
   text arrives out of sight. Fix: a scroll over the card counts as a click inside (`AskCardDismissal.activity(at:)`,
   with a shared case). While streaming, follow the end unless the user has scrolled up. (WO-90)
5. **History's Answer section draws code as prose.** `HistoryPage.swift:894` (`Text(answer)`) and
   `HistoryPage.cs:1966-1975` don't use `AskCommand.displayLines`. So `git reset --soft HEAD~1` is proportional, and
   "--hard" can break there again. Use the card's styling. (WO-90)
6. **The kept-versions pictures show greyed buttons.**
   - The sample disables Use this and Dismiss (`KeptVersionsSheet.swift:89-91`, `KeptVersionsDialog.cs:132-134`).
     Both pictures look broken, and the owner flagged them.
   - Enable them in the sample, and make `FolderSync.use/dismiss` no-ops while `UISnapshots.syncKeptSample` is set.
   - Windows' 280 px list clips its fourth row at the bottom edge with only 4 items. The height should be
     `min(content, 360)`. (WO-92)
7. **The Windows kept-versions list is rebuilt on every `StatusChanged`** (`KeptVersionsDialog.cs:67`). After Use
   this or Dismiss, the keyboard focus falls to the dialog's top. Use WO-83's `RefocusAfterRemoval`. (WO-92)
8. **On macOS dark, the card's Insert button is grey** (`macos/{en,fr}-dark/hud-answer.png`; 3.7.0 was the same). A
   prominent button in a panel that never becomes key may draw as inactive. Add `hud-answer` to the live run, and if
   the button is grey there too, give Insert an explicit accent fill. (WO-90)
9. **The Scratchpad note preview is an unexpected trim on both apps, in every scenario** ("Send the weekly update…").
   It's been there since at least 3.7.0. Tag it expected (it's a preview), or show 2 lines. (WO-91)
10. **`[` with nothing chosen yet jumps to the last block and opens every changed block at once**
    (`HistoryPage.swift:1409-1430`, `CleanupDiff.changedBlocks(through:)`). On a dictation that changed throughout,
    that undoes "Show N more" in one keystroke. `[` should go to the last *shown* changed block. (WO-93)

## Competitor gap

- **Snippet variables.** OpenWhispr has `{{date}}`, TextExpander and Raycast have date, clipboard and cursor, and
  Wispr Flow has rich-text snippets (`research/competitors.md:35, 135, 163`). Ours are static text. Variables are small
  and used daily, and they sync through WO-76 as they are (WO-94).
- WO-88 (Ask follow-up) is still the right second one and stays open.

## Version

MF-1…3 and SF-1, 4–9 are fixes → **3.9.1** (WO-89…92). WO-93 (navigation) and WO-94 (snippet variables) are UI and
feature work → **3.10.0**.
