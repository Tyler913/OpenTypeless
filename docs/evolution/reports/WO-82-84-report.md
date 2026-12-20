# WO-82, WO-83, WO-84 report (branch `claude/wo-82`)

*Worker, 2026-12-20. From `../work-orders/round-15.md` and `../reviews/round-14c-judge.md` (SF-3…8, SF-10). The core
changes are tested on Linux. Swift and WinUI can't build here, so CI is the evidence for the apps. `Prompts.swift` and
`Prompts.cs` aren't touched, and neither are `AskCard.*`, `AppDelegate`, `App.xaml.cs`, `SessionController.*`,
`AudioRecorder*` or `readme_images.py`.*

## WO-82: sync hardening (patch)

1. **Folder switch (SF-4).** `SyncFolder.Runs` (both cores) tags each run with the folder it read and a generation
   counter. `restart()` (choose, stop, launch) bumps the counter. In `FolderSync.swift` and `FolderSync.cs`, `finish`
   now checks `runs.accepts(ticket, folder:)` first. A stale outcome is dropped: no state is applied or saved, and
   `unreadableSince` isn't taken. Then the current folder syncs again. The stale run may still write the old folder's
   own file, which is correct, because that file belongs to the old folder.
   - The state file is also removed safely now. On macOS the removal goes through the serial queue that saves it. On
     Windows the reset calls `AppDataWrites.Queue.Cancel(StatePath)` before deleting. Before this, a save still
     waiting could write the old folder's state back after the reset.
2. **Ordered state writes on Windows (SF-5).** `SaveState` no longer starts one `Task.Run` per sync. It enqueues the
   state on the app's existing `WriteQueue` (`AppDataWrites.Queue`). That queue does one write at a time, in order,
   keeps only the newest bytes waiting for a path, writes atomically, and is flushed at quit.
3. **Forced syncs on macOS (SF-6).** This ports Windows' `_forced` flag. `schedule(onlyIfChanged: false)` (a file event,
   a removal's Undo hold, `runAgain`) sets `forced`. The work item reads the flag and clears it, and only skips on an
   unchanged snapshot when the sync isn't forced. So a settings change within 2 s can no longer swallow a file event's
   sync. `restart()` clears the flag.
4. **Vocabulary limit (SF-10).** `plan(…, vocabularyLimit: VocabularyTransfer.maxTerms)` adds remote terms only up to
   the limit and keeps the newest (they're sorted oldest first, so the oldest are dropped).
   - `Changes.overLimit` counts the terms left out. It is part of `isEmpty`, so the line keeps showing while it's true.
   - The terms left out stay in the file (`Plan.entries`). They are also removed from this computer's new state, a new
     field, `Plan.state`. Without that, the next sync would read them as local deletions and tombstone them on every
     computer. Both `FolderSync`s save `plan.state`.
   - The sync line adds "12 terms over the limit not added" (new key, 8 languages).

**Tests.**
- `testdata/sync-cases.json` has two new shared cases, with an optional `vocabularyLimit` and an `expected.state`.
  "the vocabulary takes new terms only up to its limit…" checks that the newest two of three are added, and that the
  left-out one stays in the entries and out of the state. "a term left out … isn't taken for a removal at the next
  sync" checks that no tombstone is written.
- Both suites now compare `changes.overLimit` and `state`.
- New unit test `aRunStillReadingTheOldFolderIsDroppedAfterASwitch` / `ARunStillReadingTheOldFolderIsDroppedAfterASwitch`
  (both platforms, with a fake run). It goes: choose A, start a run whose plan holds A's tombstone, choose B, then end
  the run. `accepts` is false, the state stays empty, and B keeps its "Beta". The control case shows that applying the
  stale state would have tombstoned "Beta" in B.

## WO-83: Windows focus after a removal (patch, Windows only)

- `UndoFoot.RefocusAfterRemoval(removes, index, empty, how)` focuses the ✕ of the row now at `index`. If that row is
  gone it tries the one before. A filtered-out row is passed over. When nothing is left, it focuses `empty`: the add
  field, Add snippet, the learning switch or Add app. Focus waits until the new buttons are loaded and laid out.
- `UndoFoot.HowFocused` gives `Keyboard` when the pressed ✕ (or the focused element) was reached by keyboard, and
  `Programmatic` otherwise.
- `UndoFootModel.Offer(…, key)` plus `LastUndoneKey` let an Undo focus the row it brought back.
- Used by:
  - **Vocabulary, learned terms, snippets** (`StylePage`). A learned term is now redrawn at once on ✕. A settings-change
    redraw of a list that hasn't changed is skipped, so it can't throw away the button that was just focused.
  - **Apps** profiles: the row button now at that index, or Add app.
  - **Providers**: the notice's Undo takes the focus in the row's place. On Undo, or Ctrl+Z on the page, the restored
    row's first control takes it.
  - **History**: a delete from the bar's Delete button (not only from the list) now focuses the dictation selected
    after it. Undo focuses the dictation it brought back.
- **Snapshot evidence:** after `crowded-en-style-undo.png` (the picture itself is unchanged), `LogFocusAfterRemoval`
  gives the first term's ✕ the keyboard focus, invokes it, and writes the focused element to `window-sizes.txt`, as
  "…: focus after pressing “Remove X” …: Button “Remove Y”, the next row's ✕".
- **The caret in the crowded pictures' search box (SF-7's question):** the crowded pictures are taken after
  `CaptureSearch`, which typed into the sidebar search. So that caret very likely comes from the snapshot tool, not from
  this bug. I left it alone.
- **Manual, not done here (no Windows):** Tab to a ✕, press Space, then Ctrl+Z. The term should come back with the
  focus on its ✕.

## WO-84: pictures and words for Ask and sync (CI + patch)

- **Words**
  - The Ask row has a line under its title on both apps: "Hold and ask a question; the answer shows above the capsule"
    (`ShortcutAction.rowLine` / `RowLine()`, Ask only). The long text stays in the "?".
  - The sync row, when off, says: "Shares vocabulary, snippets and app settings with your other computers. No keys."
  - Two new keys, 8 languages each. German uses du.
- **New pictures, both apps.** They are taken in every off-screen scenario, in each language, wide.
  - `shortcut-ask-set-<lang>.png`: Ask on Ctrl/⌃ + Alt/⌥ + Space, set with the app's own `setShortcut` and put back.
  - `popover-<lang>-ask.png`: the panel's Ask tile, taken while that shortcut is set.
  - `history-question-<lang>.png`: a made-up question and answer (the same text as `hud-answer`). It is added only to
    the in-memory list, through `HistoryStore.showSnapshotSample` / `ShowSnapshotSample`, never saved, and removed
    afterwards. It's shown through the existing `historySelection`.
  - `general-sync-on-<lang>.png`: `UISnapshots.syncSample` / `SyncSample`. It holds a sample folder (iCloud
    Drive/OpenTypeless on macOS, `%OneDrive%\OpenTypeless` or `C:\Users\Sample\OneDrive\OpenTypeless` on Windows) and a
    canned `synced(2 min ago, 3 added, 1 updated)`. Only the row reads it; `FolderSync` never sees it, so no folder is
    read or written. No API key appears anywhere.
  - The Ask pictures only set state through existing settings APIs. AskCard isn't touched.
- **Expected trims:** on Windows, snippet expansion previews are tagged `TrimAudit.Expected`.
- **Inventory:** `check_snapshots.py` lists the four new pictures for off-screen runs only (the macOS live run doesn't
  take them). `test_checks.py` is updated from 63 to 67 pictures.
- **`hud-*`:** these should stay pixel-identical. The HUD code isn't touched, and the Ask shortcut is put back before
  the HUD pictures on both apps.

## Checks run here

- `python3 i18n/check.py`: 951 strings, 0 problems. `TranslationsJSON.swift` was regenerated and committed.
- `python3 scripts/ci/test_design_tokens.py`: OK.
- `(cd scripts/ci && python3 -m unittest discover -p 'test_*.py')`: 121 tests, OK.
- `dotnet test windows/tests/TypelessCore.Tests --nologo`: 692 passed, 9 skipped, 0 failed (691 before, plus the new
  run-tag test).

## Risks

- None of the Swift or WinUI changes have been built. In particular:
  - The focus code depends on WinUI's `Loaded` ordering and a low-priority dispatcher pass.
  - In the WO-83 snapshot step, `ButtonAutomationPeer.Invoke()` and keyboard focus in an off-screen window may refuse;
    the log line then says "refused" or "NOT the next row's ✕".
  - macOS snapshots: `Hotkey(keyCode:modifiers:isModifierOnly:keyLabel:)` is the memberwise init, and
    `DictationRecord(id:date:)`.
- `UISnapshots.swift` and `UISnapshots.cs` are also touched by WO-81 (`hud-answer-long.png`): expect a simple merge.
- Over the limit, the line repeats "N terms over the limit not added" on every sync, as long as that is true. That's
  intended, but it means every such sync also logs.
- A stale run's result is dropped without being saved. If the old folder's write in that run failed, that write is lost
  too, which is harmless: it's the old folder.

## Expected effect

- Feature completeness: SF-4/5/6/10 closed.
- Vocabulary & Style (Windows): SF-7 closed (+0.25 back).
- General, Shortcut, Scratchpad/panel: SF-3 now has pictures and words.
- HUD/trim noise: SF-8 closed. Windows en `trimmed.txt` should have no `crowded-en-style` lines under "unexpected".
