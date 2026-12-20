# WO-69 report: History from the keyboard, and Undo instead of a confirm

Branch `claude/wo-69`, based on `d5c8d9c1` (Judge 14a). Version impact: **minor**. Keyboard use of History and
delete-with-Undo are new behaviour.

## What changed

| Item | Change | Files |
|---|---|---|
| Trash for deleted dictations (both cores) | New `HistoryTrash`. `put` moves a dictation's folder (record + `audio.wav`) into `Trash/<id>`, replacing whatever an earlier delete left under that name. `restore` moves it back. If something has made the folder again in the meantime (a late save), it moves in only the files that folder lacks. `purge` deletes the folder for good when its Undo expires, and `empty` deletes everything. The trash is `<support>/Trash`, *beside* `Sessions`, so History's loading (WO-56) and its storage figure never see it. | new `macos/Sources/TypelessCore/HistoryTrash.swift`, `windows/src/TypelessCore/HistoryTrash.cs` |
| Store: delete with Undo | New `deleteWithUndo` / `DeleteWithUndo`. It stops playback, makes any earlier pending delete final, takes the record off the list, cancels the record's pending writes and moves the folder to the trash. Then it publishes `undoable` / `Undoable` and starts an 8 s timer (`HistoryStore.undoSeconds` / `UndoTime`). `undoDelete` / `UndoDelete` moves the folder back, puts the record back in date order and saves it again (a save the delete cancelled may have been newer). When the timer fires, or another delete comes, `finishDelete` / `FinishDelete` purges. macOS passes the record's id, so an old timer can't cut a newer delete's Undo short. If the folder can't be moved, it's deleted at once as before, with no Undo. The old `delete` / `Delete` is unchanged and stays immediate: the app's own deletions (presses too short to be speech, cancelled files) must not create an Undo or end the user's. | `macos/…/History.swift`, `windows/…/Services/History.cs` |
| Files deleted only at expiry or quit | `DeletedDictations.trash.empty()` runs at quit: macOS `applicationWillTerminate` after the write queue is flushed; Windows Quit after `AppDataWrites.Queue.Flush()`, and in `ProcessExit`. It also runs at launch, before `load()`, for whatever a crash left behind. | `AppDelegate.swift`, `App.xaml.cs` (one call each), the two `History` files |
| The confirm dialog is gone | "Delete this dictation?" is removed from both apps, along with its two messages and their strings. Delete, whether from the bar's button or a key, removes the dictation at once and selects the next one down (the one above if it was the last). It then shows **"Dictation deleted · Undo"** in the floating bar's glass/acrylic, 8 px above the detail's action bar, for 8 s. Undo selects the restored dictation again. If the last dictation was deleted, the empty state shows the same note at its foot. | both `HistoryPage`s, `i18n/strings.json` (+ regenerated `TranslationsJSON.swift`) |
| macOS keyboard | The list's `ScrollView` is now `.focusable()` with a `@FocusState`. Clicking a row gives it the focus. `ScrollViewReader` and `.id(record.id)` on each row let the keys scroll the selection into view. A new `HistoryListKeys` modifier handles the keys (`onKeyPress`, `onCopyCommand`). The search field takes Esc (`onExitCommand`: clears the search and focuses the list) and ↓ / ⌘↓ (focuses the list). | `macos/…/HistoryPage.swift` |
| Windows keyboard | `ListView.PreviewKeyDown` handles Delete, Backspace, Ctrl+C, Ctrl+Z and Space. After a keyboard delete the focus goes back to the newly selected entry. Esc in the search box clears it and focuses the list. | `windows/…/UI/Pages/HistoryPage.cs` |
| Snapshot | `history-deleted-<lang>.png` (en-light-used, right after `history-long-*`): History wide with the Undo note, using a snapshot flag (`UISnapshots.historyDeleted` / `HistoryDeleted`). Nothing is actually deleted. It's added to `check_snapshots.py`'s inventory as a name only (`HISTORY_DELETED_PICTURE`), and `test_checks.py` expects it. | both `UISnapshots`, `scripts/ci/check_snapshots.py`, `scripts/ci/test_checks.py` |

## Keys that work

**macOS** (the list has the focus after a click, or after ↓ / ⌘↓ / Esc in the search field):

- ↑ / ↓: previous / next dictation, across day sections, scrolled into view.
- ⌥↑ / ⌥↓, ⌘↑ / ⌘↓, Home / End: first / last dictation.
- ⌘C: copies the selected dictation's text, through Edit › Copy (`onCopyCommand`), with a key fallback.
- ⌫, ⌘⌫, ⌦: delete, with Undo.
- ⌘Z: undoes the delete. This is a key fallback only. The Edit menu's Undo (`undo:`) gets ⌘Z first and may swallow it (see risks). The note's Undo button always works.
- Space: plays or pauses the recording, only while no dictation is recording, as the play button does.
- In the search field: Esc clears it and gives the list the focus; ↓ / ⌘↓ gives the list the focus. ⌘F still focuses the search field.

**Windows** (the list has the focus):

- ↑ / ↓, Home / End, Page Up / Down: the ListView's own keys, unchanged.
- Delete, Backspace: delete, with Undo.
- Ctrl+C: copies the selected dictation's text.
- Ctrl+Z: undoes the delete.
- Space: plays or pauses the recording (same idle rule, and the same "Couldn't play" dialog).
- In the search box: Esc clears it and gives the focus back to the selected entry. Ctrl+F still focuses the search box.

**Why Windows uses `PreviewKeyDown`, not `KeyboardAccelerator`s.** The WO says accelerators, but WinUI accelerators
are global by default. A Ctrl+C accelerator on the list could then fire while the focus is in the search box or in the
detail's selectable text, and copy the dictation instead of the selection. Limiting it with `ScopeOwner` set to the
list itself is the one thing I couldn't verify without a build. `PreviewKeyDown` on the list only fires while the
focus is inside the list, and it runs before a `ListViewItem` takes Space to select itself.

## Tests

- New `HistoryTrashTests` with the same five cases on both platforms (xunit / Swift Testing):
  - delete then undo brings back the record and its audio (bytes compared);
  - an expired delete removes the files and can't be undone;
  - quit/launch `empty` clears the trash and leaves `Sessions` alone;
  - nothing to move is refused, and a second delete of the same name replaces the first;
  - undo into a folder that was made again keeps its newer `session.json` and adds the audio.
- `dotnet test windows/tests/TypelessCore.Tests --nologo`: 656 passed, 9 skipped, 0 failed.
- `python3 i18n/check.py`: 0 problems (one new key, "Dictation deleted", in 7 languages; three removed).
- `python3 scripts/ci/test_design_tokens.py`: OK.
- `(cd scripts/ci && python3 -m unittest discover -p 'test_*.py')`: 118 tests OK.
- Swift and WinUI can't be built here. CI builds them.

## Build and behaviour risks (for CI and the Judge)

- **macOS ⌘Z / ⌘C and the Edit menu.** The app's Edit menu has Copy (⌘C, `copy:`) and Undo (⌘Z, `undo:`). Copy is
  covered by `onCopyCommand`. Undo has no SwiftUI hook here, so ⌘Z may be taken by the menu and do nothing. The Undo
  button is the dependable path.
- **macOS ↓ in the search field.** `onKeyPress` on a `TextField` may not see keys that the field editor uses itself.
  If it doesn't fire, ↓ / ⌘↓ just move the caret, and the list still takes the focus by click or Esc.
- **macOS pinned day headers.** `proxy.scrollTo(id)` with no anchor can leave a row that scrolls in from above under
  its section's pinned header. Moving down is fine.
- I re-indented the macOS list block (it's now inside `ScrollViewReader`). WO-72, which adds a `.fitProbe` line there,
  rebases onto this.
- The Windows `HistoryStore` timer is a `DispatcherQueueTimer`, created on the first delete on the UI thread. Nothing
  touches the store's statics from worker threads.

## Expected effect

History +0.5 on macOS (no keyboard before; now arrows, ⌫, ⌘C and Space, plus Undo), +0.25 on Windows (Delete, Ctrl+C
and Space on the list, plus Undo). No feature was removed: the dialog's warning ("its recording is deleted too") isn't
needed now that the recording comes back with Undo.
