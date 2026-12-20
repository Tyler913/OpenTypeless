# Round 16 work orders (WO-89 onward)

*Judge 15a, 2026-12-20, from `../reviews/round-15a-judge.md` (3.9.0). Every order lands on macOS and Windows together
unless it says otherwise. The usual rules apply:*
- *Each new string gets its translations, and `python3 i18n/check.py` must pass.*
- *Run `dotnet test windows/tests/TypelessCore.Tests`.*
- *`Prompts.swift` / `Prompts.cs` stay byte-identical, and any prompt change comes with an eval run.*
- *No feature is removed.*
- *The CI pictures are the evidence, and that includes `trimmed.txt` and `wordbreaks.txt`. Read them.*

Version effect (owner's rule): fix-only is a **patch**, 3.9.x. UI polish or a feature is a **minor**, 3.x.0.

Still open: WO-73 (long-dictation eval, needs an OpenRouter key), WO-74 (held), WO-77 (code-aware names, behind an
eval), WO-87 (vocabulary that scales, behind an eval and a key), WO-88 (Ask follow-up).

## Priority and parallel groups

| Pri | Order | Kind | Size | Runs in parallel with |
|---|---|---|---|---|
| 1 | WO-89 The sync row fits: its line below, Review… button, short Windows path (MF-1) | patch | S | 90, 92 (shares `GeneralPage.cs` / `SettingsFile.swift` with 92's pictures: 89 first) |
| 2 | WO-90 Ask card: the question whole, a keycap for Esc, scrolling counts, History answer styled (MF-2, SF-4, 5, 8) | patch | S | 89, 91, 92 |
| 3 | WO-91 No cut lines: de/fr text, Scratchpad preview, a CI gate on new trims (MF-3, SF-9) | patch + CI | S | 89, 90, 92 (strings: rebase) |
| 4 | WO-92 Kept versions: Dismiss never beats a newer edit; live-looking pictures; focus (SF-1, 6, 7) | patch | S | 90, 91; after 89 |
| 5 | WO-93 History: the long comparison's navigation stays on screen (SF-2, 3, 10) | minor | S–M | 89–92 |
| 6 | WO-94 Snippet variables: date, time, clipboard, cursor (competitor feature) | minor (feature) | M | all |

**Shared files.** WO-89 and WO-92 both touch the sync row and the kept-versions sheet/dialog, so merge 89 first. As
always, `i18n/strings.json` and the generated `TranslationsJSON.swift` take only new keys. The order that merges
later rebases, runs `python3 i18n/check.py`, and commits the result.

---

## WO-89 — The sync row fits (patch)

**Why** (MF-1) On macOS the row's line ("iCloud Drive/OpenTypeless · Synced 2 min ago: 3 added, 1 updated · 4
older versions kept · Show") is cut at 3 lines beside two fixed buttons. The "Show" link that opens WO-86's list is
never on screen (`macos/*/general-sync-kept-*.png`, `trimmed.txt`). On Windows it wraps into about 160 px, 5 lines,
and breaks the path inside a word (`windows/*/wordbreaks.txt`).

**Done looks like**
- `CardRow` gets a "detail below" form, on both apps. The title and the trailing buttons share the first line, and the
  detail runs under both, across the whole row, wrapping freely, at most 3 lines. The sync row uses it, and nothing
  else changes.
- When versions are kept, a small bordered **Review…** button ("Older versions…" in the de/fr wording) joins Stop
  Syncing / Change Folder…. It opens the sheet / dialog. The " · N older versions kept" stays in the line, as text.
  The inline `RowLink` / `SubtitleLink` can stay for other uses, or be removed if nothing else uses it.
- Windows shows the folder as the macOS row does: a known cloud root is named ("OneDrive › OpenTypeless", "Dropbox ›
  OpenTypeless"), otherwise the last two path parts. The full path is in the tooltip and the accessible name.

**Files** `macos/Sources/OpenTypeless/DesignSystem.swift` (`CardRow`), `SettingsFile.swift` (`SyncFolderRow`);
`windows/src/OpenTypeless/UI/DesignSystem.cs` (`CardRow`), `UI/Pages/GeneralPage.cs` (`SyncFolderLabel`, the row);
`i18n/strings.json` (the button).

**Acceptance** No `general-sync-*` line in any `trimmed.txt` or `wordbreaks.txt`. `general-sync-kept-en.png` shows
Review… on both apps, at the default and wide sizes. `narrow-*-general` shows the row whole.

**Expected effect** General +0.25 (macOS, back), Features +0.25 (macOS, the list counts once reachable).

---

## WO-90 — The Ask card shows its whole question, and reading counts (patch)

**Why** (MF-2, SF-4, SF-5, SF-8) Since "Esc to close" moved into the header, every `hud-answer*.png` cuts the
question. Scrolling a long answer doesn't count as activity, so a 2-minute read with a trackpad closes the card. A
streaming answer past 12 lines arrives out of sight. History's Answer section draws code as prose. On macOS dark,
Insert looks grey.

**Done looks like**
1. The question wraps to at most 2 lines (macOS `lineLimit(2)`; Windows `MaxLines = 2`, wrap). The hint is a keycap
   `esc` (the Shortcut page's keycap style, `Keycap` / `ShortcutKeycap`) left of ✕, with "Esc to close" as its tooltip
   and accessible name. Remove `TrimAudit.Expected(_question)`. A question over 2 lines is an expected cut, and only
   that one.
2. `AskCardDismissal.activity(at:)` (both cores) restarts the idle clock like a click inside. It's fed by a scroll over
   the card: macOS `.scrollWheel` in the local monitor when `event.window === panel`; Windows `WM_MOUSEWHEEL` in the
   card's rectangle. Add two shared cases to `testdata/ask-dismiss-cases.json`.
3. While the answer streams, the scroll view follows its end, unless the user has scrolled up since the last chunk.
4. History's Answer section (`HistoryPage.swift:894`, `HistoryPage.cs:1966-1975`) uses `AskCommand.displayLines`, with
   joiners and a monospaced command line, as the card does. Copy from History still copies the raw text.
5. `hud-answer` joins the macOS live run (`hud-answer-live.png`). If Insert is grey there, give it an explicit accent
   fill, as the capsule's buttons have.

**Files** both `AskCard`s, both `AskCardDismissal` cores, `testdata/ask-dismiss-cases.json`, both test projects, both
`HistoryPage`s, `HotkeyMonitor.cs` (wheel in the card watcher), the macOS live snapshot list,
`scripts/ci/check_snapshots.py` / `test_checks.py` (the live picture).

**Acceptance** Every `hud-answer.png` shows "What's the git command to undo the last commit?" whole, in all 8
scenarios on both apps. There is no `hud-answer` line in any `trimmed.txt`. `history-question-en.png` draws `git reset
--soft HEAD~1` monospaced. The new shared cases pass on both apps.

**Expected effect** HUD +0.25 (both), History +0 (it's a detail).

---

## WO-91 — No cut lines (patch + CI)

**Why** (MF-3, SF-9) The new subtitles from 3.8.0 are cut on macOS in de and fr (5 unexpected lines in each
`macos/{de,fr}-*/trimmed.txt`). The Scratchpad preview has been an unexpected trim on both apps since 3.7.0. CI lists
all of these, and nobody acts on them.

**Done looks like**
- Shorter de/fr strings for `sync.off` and the Ask row's line, so they fit in 2 lines on macOS at the default size. Keep
  the meaning. Check the other 5 languages against the same pictures.
- The Scratchpad note preview: either tag it as an expected one-line preview (both apps), or give it 2 lines.
- **A gate.** `check_snapshots.py` compares each scenario's *unexpected* `trimmed.txt` and `wordbreaks.txt` lines with
  the previous run's on `ci-screenshots` (the base PR's folder; the first run passes). A new one fails the job, naming
  the picture and the text. A line can be allowed in `scripts/ci/trim-allow.txt`, one per line, with a reason.

**Files** `i18n/strings.json` (and the generated Swift), the Scratchpad note row on both apps,
`scripts/ci/check_snapshots.py`, `test_checks.py`, a new `scripts/ci/trim-allow.txt`.

**Acceptance** Every `trimmed.txt` "unexpected" list is empty on both apps, in all 9 scenarios. A unit test in
`test_checks.py` shows that a new trim fails and an allowed one passes.

**Expected effect** Shortcut +0.25 on macOS (its line whole in de/fr). It also makes WO-89's General +0.25 hold in
every language. This answers the owner's "many small UI bugs" at the source.

---

## WO-92 — Kept versions: Dismiss is safe; the pictures look live; focus stays (patch)

**Why** (SF-1, SF-6, SF-7)
- `dismissKept` (`SyncFolder.swift:769-779`, `SyncFolder.cs:741-760`) re-stamps the local entry at `now` with its old
  value. If the other computer changed that entry since, and its change is already in the folder, the re-stamp wins
  and undoes it.
- The pictures show Use this and Dismiss greyed (the sample disables them).
- The Windows dialog rebuilds its list on every `StatusChanged` and drops the focus.

**Done looks like**
- `plan(…)` takes the dismissals and re-stamps an entry only when the *folder's* merged entry still has the listed
  `updatedAt`. Otherwise the dismissal is dropped (it's done: a newer change exists), and the new kept version, if any,
  is listed. Add shared cases in `testdata/sync-cases.json`: "dismiss while the other computer's newer edit is in the
  folder → the newer edit wins, and nothing is re-stamped" and "dismiss with no change elsewhere → replaced gone, value
  same".
- In the sample, the buttons are enabled. `FolderSync.use/dismiss` do nothing while `UISnapshots.syncKeptSample` is
  set, and log that.
- The Windows list is `min(content, 360)` px tall, so 4 items show without clipping. After Use this or Dismiss, the
  focus goes to the next item's Use this, or to Done when the list is empty (`UndoFoot.RefocusAfterRemoval`). The list
  is rebuilt only when its items changed.

**Files** both `SyncFolder` cores, both `FolderSync`s, `testdata/sync-cases.json`, both `SyncFolderTests`,
`KeptVersionsSheet.swift`, `KeptVersionsDialog.cs`.

**Acceptance** The new shared cases pass on both apps. `general-sync-kept-en.png` shows enabled buttons and all 4
items whole on Windows.

---

## WO-93 — History: the long comparison's navigation stays on screen (minor)

**Why** (SF-2, SF-3, SF-10) The "20 changes in 5 of 14 paragraphs · Previous · Next" line scrolls away with the
text. At the end of a long comparison (`history-long-end-en.png`), the buttons are gone. Next steps by paragraph while
the header counts changes. On Windows the header can't wrap. `[` with nothing chosen opens every changed block at once.

**Done looks like**
- While a long comparison is open, the floating action bar holds "‹ 2 of 5 ›" before Copy: Previous, the position in
  changed paragraphs, and Next. Each arrow is off at its end, and the tooltips mention `[` / `]`. The summary line stays
  at the top, and its own Previous · Next go.
- The position updates as the user scrolls: the changed block nearest the middle of the detail becomes `current`.
- `[` with no `current` goes to the last **shown** changed block. `]` past the shown ones opens the next 40, as Show
  more does.
- Windows: the summary is a wrapping `TextBlock` (it no longer shares a `StackPanel` with the buttons).
- New pictures: `history-long-end-en.png` showing the bar's "5 of 5", and `narrow-de-history-long.png` (en-light-used
  → de-light-used, or a de sample run).

**Files** both `HistoryPage`s (the action bar, `LongCleanupChanges` / `LongChangesView`), `CleanupDiff` (a
`nearestChanged(items, visibleIndex)` helper if needed, with shared cases), both snapshot tools, `check_snapshots.py`
and `test_checks.py`, `i18n/strings.json` ("2 of 5", tooltips).

**Acceptance** In `history-long-end-en.png` the bar reads "5 of 5" with Next off, on both apps. There's no
`history-long` line in any `trimmed.txt`.

**Expected effect** History +0.25 (both).

---

## WO-94 — Snippet variables (minor, competitor feature)

**Why** Our snippets are static text. OpenWhispr has `{{date}}` / `{{time}}`, TextExpander and Raycast have date,
clipboard and cursor, and Wispr Flow has rich-text snippets (`../research/competitors.md:35, 135, 163`). A support
reply, a daily note's heading or "meeting with {clipboard}" is a daily hook. Snippets already sync (WO-76), so the
variables travel for free.

**Done looks like**
- In an expansion, these are replaced at insert time:
  - `{date}` (the system's medium date in the app's language), `{time}` (short time), `{weekday}`;
  - `{date:yyyy-MM-dd}` (a fixed, documented subset of patterns: `yyyy MM dd HH mm`);
  - `{clipboard}` (the clipboard's text as it was before the dictation began, cut to 2,000 characters);
  - `{cursor}` (where the caret is left: after insert, move left by the number of characters after it, the way the
    insertion code already places the caret; only when the target allows it, otherwise dropped).
- `{{` writes a literal `{`. An unknown `{name}` stays as typed.
- `SnippetVariables.expand(expansion, now, locale, clipboard) -> (text, caretFromEnd)` in both cores, with shared
  `testdata/snippet-variable-cases.json` (≥ 15 cases: each variable, escaping, unknown names, CJK, a cursor at the
  start and end, a clipboard holding braces). Expansion previews in Vocabulary & Style show the variables as small
  tokens, not replaced.
- The snippet editor has a "?" listing the variables. There's no other UI.
- History keeps what was inserted (the expanded text) as now.

**Files** both `Snippets` cores (the expand call), new `SnippetVariables.swift/.cs`, both `SessionController`s'
insertion (caret), both `StylePage`s (preview tokens, help), `i18n/strings.json`, shared cases, both test projects. A
`crowded-en-style.png` snippet with `{date}` shows the token.

**Acceptance** The shared cases pass on both apps. Manual: a snippet "Today is {date}. {cursor}" said into TextEdit or
Notepad inserts the date and leaves the caret at the end.

**Expected effect** Features +0.25 (both), Vocabulary & Style +0.

---

Version: WO-89…92 → **3.9.1**. WO-93, WO-94 → **3.10.0**.
