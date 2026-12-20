# WO-79 report: History's pending-delete stack, ⌘Z by character, and the 14b should-fixes

Branch `claude/wo-79`, based on `a537e321` (Judge 14b). Version impact: **patch (3.4.1)**. Every item is a fix of
3.4.0 behaviour. There's one new string ("{0} dictations deleted") and one new key on Providers (⌘Z / Ctrl+Z), and
both finish what WO-71 started. WO-78 (unifying the three Undo styles) is **not** done here: lifetimes and looks are
unchanged.

## What changed

| Item | Change | Files |
|---|---|---|
| **MF-1** stack of pending deletes (both cores) | New pure `PendingDeletes<Item>`: entries oldest first, each with its own deadline (`push`, `popNewest`, `expire(at:)`, `removeAll`, `nextDeadline`, `newest`, `count`). Pushing an ID that's already there replaces the earlier entry, because the trash holds one folder per name. | new `macos/Sources/TypelessCore/PendingDeletes.swift`, `windows/src/TypelessCore/PendingDeletes.cs` |
| MF-1 store (both apps) | `deleteWithUndo` no longer calls `finishDelete` first, so it never purges an earlier delete. Each delete is pushed onto the stack, and one timer is set for the earliest deadline, at most 8 s away. On expiry only the entries that have run out are purged, and the timer is set again. `undoDelete` pops the newest, so each Undo brings back one, newest first. `undoable` / `Undoable` is now the newest entry (read-only), and there's a new `undoableCount` / `UndoableCount`. Quit and launch empty the trash as before (WO-69). **Windows:** `UndoTime` is now a static *property*. `Shared` is created by the static initializer before a static field declared further down would be set, and the stack's field initializer reads `UndoTime`. As a field it would have been `TimeSpan.Zero`, and every delete would have expired at once. | `macos/…/History.swift`, `windows/…/Services/History.cs` |
| MF-1 note text | With more than one pending, the bar says "3 dictations deleted · Undo" (`UsageFormat.count`). It says "Dictation deleted" otherwise. The key is `{0} dictations deleted`, in 7 languages. | both `HistoryPage`s, `i18n/strings.json`, regenerated `TranslationsJSON.swift` |
| MF-1 held Delete (Windows) | In the list's `PreviewKeyDown`, Delete and Backspace with `e.KeyStatus.WasKeyDown` are marked handled and do nothing, so holding Delete deletes one dictation. macOS already used `phases: .down`. | `windows/…/UI/Pages/HistoryPage.cs` |
| **MF-2** ⌘Z by character | The `keyCode == 6` test is gone. The foot matches only `charactersIgnoringModifiers == "z"`, with a comment about AZERTY and QWERTZ. | `macos/…/UndoFoot.swift` |
| **SF-1** stale field typing | ⌘Z goes to the focused `NSTextView` only when its `string` isn't empty *and* it can undo. After Enter empties the add field, ⌘Z undoes the removal. | `macos/…/UndoFoot.swift` |
| **SF-2** History ⌘Z / Ctrl+Z page-wide | **macOS:** new `PageUndoKeys`, a local key monitor scoped to the page's window. It's installed on appear and removed on disappear (`.pageUndoKeys(_:)`, in `UndoFoot.swift`). It uses the same character and text-field rules as the foot. A local monitor sees the key before the Edit menu's `undo:` key equivalent, which is the same mechanism as WO-68's foot. The list's own `onKeyPress` ⌘Z stays as a fallback. **Windows:** `PreviewKeyDown` on the page itself (tunnelling, so exactly one Undo per press) handles Ctrl+Z without Shift or Alt. A focused TextBox, RichEditBox or PasswordBox keeps the key, and a held key undoes once. The list's own Ctrl+Z case is removed, so the two can't both fire. | both `HistoryPage`s, `macos/…/UndoFoot.swift` |
| **SF-3a** Providers ⌘Z / Ctrl+Z | Brings back the provider removed last. The cores get `PendingRemovals.newest` / `Newest`: the latest deadline, with ties broken by name so both platforms agree. The settings get `newestPendingRemoval` / `NewestPendingRemoval`. macOS uses `PageUndoKeys`, and Windows uses the same `PreviewKeyDown` rule as History. The notice's Undo link has the "Undo (⌘Z)" / "Undo (Ctrl+Z)" tooltip, an existing string. | both `ProvidersPage`s, `Settings.swift`, `AppSettings.cs`, both `ProviderRemovals` |
| **SF-3b** step switched to a pending provider | `selectSTTProvider`, `selectPolishProvider` and both backup selectors (and their Windows twins) undo a pending removal of the provider they switch to *before* anything else, so the step has its key at once. | `Settings.swift`, `AppSettings.cs` |
| **SF-4** Windows Providers redraw | Each listed provider sits in a `Border` slot. A `PendingRemovals` change now runs `ApplyRemovals`, which swaps only the slots whose state changed: the row becomes the notice on removal, and the notice becomes the row again on Undo. On expiry, a cloud provider's slot leaves the list (new `BoundedList.Remove`) and only the right column's Add section and the Add menu are rebuilt. A local provider's slot becomes its Add row. A removal the page didn't draw itself falls back to a full `Render`. So a key field being typed in keeps its focus and caret. | `windows/…/UI/Pages/ProvidersPage.cs`, `windows/…/UI/DesignSystem.cs` |
| **SF-5** Windows foot glyph | `Glyphs.Undo` is a Segoe code point that the bundled icon font (`Ui.Icon`) doesn't have. The foot now uses `Glyphs.Enter`, the font's hooked arrow back, as the Shortcut page already does. | `windows/…/UI/UndoFoot.cs` |
| **SF-6** deleting a running dictation | New `SessionController.isWorking(on:)` / `IsWorkingOn(id)`: the controller isn't idle and its current record is this one, which covers recording, processing and a retry. The page's delete (keys and button) refuses in that case, and the detail bar's Delete is disabled. The background finishing of an Esc-kept recording already checks whether its record still exists. | both `SessionController`s, both `HistoryPage`s |

## Tests

- New shared cases in `testdata/pending-delete-cases.json` (10 scripted cases): two deletes and two undos, newest first. A second delete doesn't make the first final. The first's expiry doesn't purge the second. Each entry expires at its own time. A held key makes five deletes and five undos. Undo, then delete again. The same ID replaces its earlier entry. Quit makes everything final. And the case where there's nothing to do. They're read by `PendingDeletesTests` on both platforms (xunit and Swift Testing).
- Trash-level tests on both platforms, with `HistoryTrash` and `PendingDeletes` together:
  - delete A, delete B, undo, undo → both come back with their audio and record (bytes compared);
  - delete A, then B 2 s later, expire at 8 s → A is purged, B is still in the trash and restorable; then both expire → both purged.
- `PendingRemovals.newest` / `Newest` test on both.
- `dotnet test windows/tests/TypelessCore.Tests --nologo`: **672 passed, 9 skipped, 0 failed**.
- `python3 i18n/check.py`: 0 problems (909 strings).
- `python3 scripts/ci/test_design_tokens.py`: OK.
- `(cd scripts/ci && python3 -m unittest discover -p 'test_*.py')`: 118 tests OK.
- Swift and WinUI can't be built here. CI builds them.

## Build and behaviour risks

- **Swift `PageUndoKeys`** is a plain (non-`@MainActor`) class, like `UndoFootModel`. Its `undo` closure is set in
  `onAppear` from the view, and calls the `@MainActor` store. This is the same pattern as `UndoFootModel.offer(undo:)`,
  in Swift 5 language mode.
- **Swift `HistoryStore.pendingDeletes`** is a `@Published` property with no default value, assigned first in
  `private init()`.
- **Swift tests:** mutating calls are kept out of `#expect` / `#require` (results go into locals first).
- **Windows `PreviewKeyDown` on the page** for Ctrl+Z (History and Providers): if an accelerator elsewhere in the
  settings window took Ctrl+Z first, the key would do nothing. Before this change nothing on those pages had a Ctrl+Z
  accelerator.
- **Windows Providers slots:** each row is now inside a `Border`. `CardRow.UseSheetLook` already looks through
  `Border`, and the look is applied again on every swap. One case is still a full redraw: a removal started from
  outside the page, for a provider the page doesn't list.
- **Clock set back during an Undo:** the timer never waits more than 8 s and checks again, and an entry whose deadline
  is still in the future stays undoable until it passes, or until quit. This is the safe side: nothing is lost early.
- No version bump in this branch (3.4.1 is the orchestrator's call, as in earlier rounds).

## Expected effect

History: the data-loss path is gone on both platforms (Windows recovers the −0.25 for the held Delete), and ⌘Z /
Ctrl+Z work after the bar's Delete button. Vocabulary & Style on macOS: ⌘W / ⌘Y are safe on AZERTY / QWERTZ, and ⌘Z
after an add undoes the removal. Windows foot: the arrow draws. Providers: ⌘Z / Ctrl+Z, no keyless step, and on
Windows no lost caret when a removal expires.
