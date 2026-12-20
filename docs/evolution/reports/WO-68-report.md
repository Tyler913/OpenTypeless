# WO-68 report: Undo for removals in Vocabulary & Style and Apps

Branch `claude/wo-68`, based on `d5c8d9c1` (Judge 14a). Version impact: **minor**, because this is a user-facing
behaviour change (Undo). Swift and WinUI can't be built in this container, so CI has to build both apps.

## What changed

| Item | Change | Files |
|---|---|---|
| Core | `UndoableRemoval<T>` is pure. It removes an item at an index or the first match. It knows when it runs out (8 s, `UndoableRemovals.lifetime`; a clock set back doesn't make it run out). It puts the item back at its old index, or at the end when the list has shrunk since. It refuses once it has run out, or when `isSame` finds the item already back. Shared cases are in `testdata/undoable-removal-cases.json` (14). | `macos/Sources/TypelessCore/UndoableRemoval.swift`, `windows/src/TypelessCore/UndoableRemoval.cs`, both `UndoableRemovalTests` |
| Shared component | `UndoFootModel` (one per page) and `UndoFoot` (one per list). The foot reads "↶ Removed “Neovim” · **Undo**" in detail text, with Undo semibold in the sheet accent. It shows on a sheet row under a hairline at the end of the list the item left. It lasts 8 s or until the next edit, and a newer removal replaces it. ⌘Z / Ctrl+Z on the page does the same as Undo. VoiceOver/Narrator announce "Removed “X”. Press ⌘Z/Ctrl+Z to undo". | new `macos/Sources/OpenTypeless/UndoFoot.swift`, `windows/src/OpenTypeless/UI/UndoFoot.cs` |
| Settings | `forget` / `Forget`, `deleteSnippet` / `DeleteSnippet` and `removeAppProfile` / `RemoveAppProfile` now **return** what they removed (`@discardableResult` on macOS). New `restoreForgotten`, `restoreSnippet` and `restoreAppProfile` put it back at its index. A learned term goes back into the learned list **and** its vocabulary entry goes back at its own index. The term is also dropped from the forgotten set, so it can be learned again. A snippet isn't restored if its trigger has been taken since. A profile isn't restored if the app has a profile again. | `macos/…/Settings.swift`, `windows/…/Services/AppSettings.cs` |
| Vocabulary & Style | Undo is wired for vocabulary ✕, learned-term ✕ and snippet ✕. The page has one model and three feet (`vocabulary`, `learned`, `snippets`). These count as edits and close the foot: adding a term, confirming an import, a learned term's "Always replace", Add snippet, and saving a snippet. | both `StylePage`s |
| One ✕ look | Every ✕ on the page is now one `RemoveButton`. At rest it uses the sheet's secondary colour (`Sheet.secondary` / `Sheet.SecondaryBrush`, #6B6B6B light, about 5:1 on the sheet). On hover it turns primary, and on Windows also on keyboard focus. The vocabulary's 45 % rest opacity is gone on both apps. Windows' learned/snippet ✕ moved from `TextFillColorSecondary` to the sheet's secondary. | both `StylePage`s |
| Apps | Remove now goes through the page (`AppsPage.remove`), and the foot sits under the profiles list. Undo restores the whole profile, preferences text included, at its index and opens it again. Changing any setting in a fold, or adding an app, counts as an edit. On Windows, `AppProfileFold`'s last argument is now `onRemove` (the page removes), where it used to be `onRemoved`. | both `AppsPage`s |
| Snapshot | `crowded-en-style-undo.png`, on both apps. It shows the crowded Style page after "Neovim" was removed from the vocabulary, with the foot showing. It's set through `UISnapshots.undoSample` / `UndoSample`, with no timer. I added it to `check_snapshots.py`'s inventory, by name only (right after `crowded-<lang>-style.png`). `test_checks.py` counts have been updated (60→61, resized 32→33), and there's an order assertion. | `UISnapshots.swift`, `UISnapshots.cs`, `scripts/ci/check_snapshots.py`, `scripts/ci/test_checks.py` |
| Strings | New keys: "Removed “{0}”", "Press ⌘Z to undo", "Press Ctrl+Z to undo", "Undo (⌘Z)", "Undo (Ctrl+Z)". "Undo" already existed. German uses du ("Drücke … zum Widerrufen", Strg+Z). | `i18n/strings.json`, regenerated `TranslationsJSON.swift` |

## Shared API (for WO-69 and WO-71)

**Core, both platforms**

```swift
UndoableRemovals.lifetime                       // 8 s
UndoableRemoval<T>.remove(at:from:&list, at: now) -> UndoableRemoval?      // nil: nothing there
UndoableRemoval<T>.remove(from:&list, at: now) { matches } -> UndoableRemoval?
removal.isExpired(at: now) / removal.restoreIndex(count:)
removal.restore(into:&list, at: now, isSame:) -> Int?   // where it went; nil = expired or already present
removal.restore(into:&list, at: now) -> Int?            // T: Equatable
```
```csharp
UndoableRemovals.Lifetime                                             // TimeSpan 8 s
UndoableRemoval<T>.Remove(list, index, now) / .RemoveFirst(list, match, now) -> UndoableRemoval<T>?
removal.IsExpired(now) / removal.RestoreIndex(count)
removal.Restore(list, now, isSame = null) -> int?                     // default: EqualityComparer<T>.Default
```

**UI, macOS** (`UndoFoot.swift`)

```swift
@StateObject private var undo = UndoFootModel()          // one per page
UndoFoot(model: undo, list: "name")                      // at the end of each list; shows only for its list
undo.offer(UndoFootModel.removed(name), in: "name") { /* restore */ }   // optional lifetime:
undo.edited()                                            // another change: close it
undo.dismiss() / undo.undo()
somePage.undoFootKeys(undo)                              // ⌘Z in the page's window; dismisses on disappear
UndoFootModel(sample: message, in: list)                 // snapshots: shown, no timer
```
For ⌘Z: when the window's first responder is an `NSTextView` with `undoManager.canUndo`, ⌘Z goes to the text instead.

**UI, Windows** (`UndoFoot.cs`)

```csharp
private readonly UndoFootModel _undo = new();             // one per page
var foot = new UndoFoot(_undo, "name");                    // add to the section's Body after the list (collapsed while idle; re-adding after Body.Clear is fine)
_undo.Offer(UndoFootModel.Removed(name), "name", () => { /* restore */ });  // optional lifetime
_undo.Edited(); _undo.Dismiss(); _undo.Undo();
_undo.AttachKeys(this);                                     // Ctrl+Z on the page (not when a TextBox/RichEditBox/PasswordBox has focus)
_undo.ShowSample(message, list);                            // snapshots
```
The model uses a `DispatcherQueueTimer` that's created the first time `Offer` runs, on the UI thread. It has no
statics. Call `Dismiss()` in `OnClosed`.

WO-69 (History) uses a floating bar rather than a list foot. It can reuse `UndoFootModel` and `UndoableRemoval` as
they are, and draw its own bar from `List`/`Message` + `Changed` (Windows) or `current` (macOS).

## Tests

- `dotnet test windows/tests/TypelessCore.Tests`: 653 passed, 9 skipped (2 new: shared cases, remove-first/same-ness).
- `python3 i18n/check.py`: 0 problems.
- `python3 scripts/ci/test_design_tokens.py`: OK (the new files are under `design-tokens: strict` / `design-spacing: strict`).
- `scripts/ci` unittest discover: OK after updating `test_checks.py` (one count test needed the new picture).
- Swift tests (`UndoableRemovalTests.swift`) read the same JSON. They aren't run here.

## Build risks (Swift/WinUI unbuilt)

- macOS `UndoFootModel` is not `@MainActor`, so I could call it from the local key monitor and a `DispatchWorkItem` in
  Swift 5 mode, as `HotkeyRecorder` does. It posts the VoiceOver announcement directly instead of going through
  `SettingsSearch.announce`, which is main-actor.
- macOS `Settings.swift` passes the `@Published private(set)` arrays `inout` into `UndoableRemoval.remove(from:)`.
- Windows: `FocusManager.GetFocusedElement(XamlRoot)` is used in the accelerator. `PageBase.Announce` is called from
  the model.
- `Settings.swift` and `AppSettings.cs` weren't in the work order's file list. The restore methods need the private
  setters, so I added to them, all of it additive apart from the three return types. If WO-71 also edits these
  files, expect a textual merge in nearby lines.
- `i18n/strings.json` has keys appended at the end, so whichever order merges second rebases and runs `check.py`.

## Expected effect

Vocabulary & Style +0.25 and Apps +0.25 on both apps: every removal on these pages can be undone, and the page has
one ✕ look.
