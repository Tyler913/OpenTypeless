# WO-78 report: one Undo on Vocabulary & Style, Apps, History and Providers

Branch `claude/wo-78`, based on WO-79's fixes (3.4.1). Version impact: **minor (3.5.0)**. This is UI polish plus a
behaviour change: the lifetime goes from 8 s to 10 s, and the foot's Undo now survives leaving the page. There's no
version bump in this branch, as in earlier rounds (the orchestrator decides). This finishes judge 14b SHOULD-FIX 9.
WO-79's fixes and tests are kept.

## Decisions

| | Before (14b table) | Now, on all four pages |
|---|---|---|
| Lifetime | 8 s / 8 s / 10 s | **10 s**, one constant: `UndoableRemovals.lifetime` / `Lifetime`. `PendingRemovals.undoWindow` / `UndoWindow` and `HistoryStore.undoSeconds` / `UndoTime` read it |
| Look | three: foot (↶ · accent), History bar (text + bar button), Providers (trash, link) | **one component, `UndoNote`**: the arrow back, the message in secondary, "·", and Undo in the accent (semibold), tooltip "Undo (⌘Z)" / "Undo (Ctrl+Z)". A list foot draws it under a hairline. History draws it inside the floating bar. Providers draws it in the row's place, with the arrow in the 28-pt marks column so the message lines up with the names. Text is macOS `.body` / Windows `RowTitle` (13) everywhere, so the foot is a little larger than its old `.detail` |
| Wording | "Removed “X”" / "Dictation deleted" / "Removed X" | **verb first** (`UndoNotes`): "Removed “Neovim”", "Removed “OpenRouter”", "Deleted dictation", "Deleted 3 dictations". A foot with more than one waiting in its list says "Removed “Neovim” and 2 more" |
| Announcement | foot only | **all four**: the message, then "Press ⌘Z to undo" / "Press Ctrl+Z to undo", medium priority (Narrator: not important). Added on History's delete, and on Providers in place of the high-priority search announcer |
| Keys | foot: own monitor / accelerator. History, Providers: WO-79 page keys | **one helper per platform, `PageUndoKeys`**, on all four pages. macOS: the WO-79 local monitor (by the character, never the key code; a focused text view keeps ⌘Z only while it has text and can undo). Windows: page `PreviewKeyDown` (Ctrl+Z only, no Shift or Alt; a focused TextBox, RichEditBox or PasswordBox keeps it; a held key undoes once). The foot's `KeyboardAccelerator` and its private monitor are gone |
| Several at once | foot: one, a newer one replaced it | **a stack per page, newest first**. The foot model holds a `PendingDeletes<…>` (WO-79's stack, now with `popNewest(where:)` / `PopNewest(matches)`). A list's foot shows and undoes that list's newest, and ⌘Z / Ctrl+Z undoes the page's newest. Each entry runs out at its own time, with one timer for the earliest deadline (never more than 10 s away) |
| **Leave-page rule** | foot closed on leaving; History and Providers survived | **An Undo lasts its 10 s wherever you go.** Switching pages, closing the settings window and coming back within the time still offers it. Only its time running out, or quitting, ends it. For this, the foot models now live as long as the app (`UndoFootModel.style` / `.apps`, Windows `UndoFootModel.Style` / `.Apps`) |
| Edits | foot: an edit ended it | unchanged on Vocabulary & Style and Apps: an edit to the page's lists clears its stack, so ⌘Z never reaches past the latest change. History and Providers have no such rule |
| Data models | applied-then-restored / trash / deferred | unchanged. Only Providers is left as it was by a crash. A crash makes the lists' removals final, and History's trash is purged at the next launch |

All of this is written in `docs/DESIGN.md` (UI, the last bullet "Undo").

## What changed

| Where | Change |
|---|---|
| `macos/Sources/TypelessCore/UndoableRemoval.swift`, `windows/src/TypelessCore/UndoableRemoval.cs` | Lifetime 10 s. On Windows it's a static **property**, so no type initializer can read it as zero |
| `…/ProviderRemovals.swift`, `…/ProviderRemovals.cs` | `undoWindow` / `UndoWindow` are computed and read the shared lifetime |
| `…/PendingDeletes.swift`, `…/PendingDeletes.cs` | `popNewest(where:)` / `PopNewest(Func<T,bool>)`. The doc comment says it's also the foot's stack |
| `macos/Sources/OpenTypeless/UndoFoot.swift` | New `UndoNotes` (wording, tooltip, VoiceOver) and `UndoNote` (the look). `UndoFootModel` is now a stack with `style` and `apps` singletons, `current(in:)`, `message(in:)`, `undo(in:)` and `edited()`. It has no key monitor of its own: `.undoFootKeys(model)` is now a modifier around a `PageUndoKeys`, and nothing is dismissed on disappear. `UndoFoot` draws `UndoNote` |
| `windows/src/OpenTypeless/UI/UndoFoot.cs` | The same: `UndoNotes`, `UndoNote`, the stack-based `UndoFootModel` with `Style` and `Apps`, and a new `Undone(list)` event. `UndoFoot` listens only between Loaded and Unloaded, so a closed page isn't kept alive by a model that outlives it. `PageUndoKeys.Attach(page, canUndo, undo)` holds the one Ctrl+Z rule |
| Style / Apps pages (both) | They use the long-lived models. **Windows:** an offer's closure now only puts the data back (it captures `settings`, not the page), and the page that's open when Undo runs redraws in `OnUndone` (Style: the list's own render; Apps: `Render`, opening the restored profile through `s_reopen`). `OnClosed` unsubscribes instead of dismissing. **macOS:** SwiftUI redraws from the settings. The Apps "reopen" only works while the same page instance is shown (see risks) |
| History pages (both) | Text from `UndoNotes.deletedDictations`. The floating bar holds an `UndoNote`. The delete announces. Windows Ctrl+Z goes through `PageUndoKeys` |
| Providers pages (both) | The removed row is an `UndoNote` ("Removed “OpenAI”"), with `UndoNotes.announce`. Windows Ctrl+Z goes through `PageUndoKeys`. A snapshot flag `UISnapshots.removedProvider` / `RemovedProvider` draws one provider as removed without any pending removal, so no key is read or deleted |
| UI snapshots (both) | New `providers-removed-<lang>.png`, right after `crowded-<lang>-providers.png` (English, off screen), OpenAI shown removed. `crowded-en-style-undo.png` and `history-deleted-en.png` keep their names. Their look changes (13-pt message; History's bar now has the arrow and "·"), and CI renders them again |
| `scripts/ci/check_snapshots.py`, `test_checks.py` | The new picture is in the inventory and size-checked against `wide-<lang>-providers.png`. Fixture sizes are updated, and the English count is now 62 |
| `i18n/strings.json` (+ regenerated `TranslationsJSON.swift`) | "Dictation deleted" → "Deleted dictation", "{0} dictations deleted" → "Deleted {0} dictations", "Removed {0}" → "{0} and {1} more" (in Russian, "и ещё {1}"; in German, "{0} und {1} weitere"). The existing "Removed “{0}”", "Press ⌘Z to undo" and "Undo (⌘Z)" are reused |
| `testdata/undoable-removal-cases.json` | Lifetime 10, cases at 9.9 s and 10 s, and a new "8 s, the old lifetime: still undoable". `pending-delete-cases.json` is left at its own lifetime parameter (8): it's a parameter of the cases, not the app's value |

## Tests

- New on both platforms: `PendingDeletesTests.aNewestPerListAndOneForThePage` / `ANewestPerListAndOneForThePage` (per-list pop vs page pop, deadlines kept) and `oneUndoLifetime` / `OneUndoLifetime` (10 s, Providers = shared).
- `dotnet test windows/tests/TypelessCore.Tests --nologo`: **674 passed, 9 skipped, 0 failed**.
- `python3 i18n/check.py`: 0 problems (909 strings).
- `python3 scripts/ci/test_design_tokens.py`: OK.
- `(cd scripts/ci && python3 -m unittest discover -p 'test_*.py')`: 118 tests OK.
- Swift and WinUI can't be built here. CI builds them.

## Build and behaviour risks

- **Swift:** `UndoFootModel` is a plain class. Its `@Published private var stack: PendingDeletes<Pending>` holds a
  private struct with a closure. `UndoFootKeys` is a `ViewModifier` with `@StateObject` and an explicit init.
  `StylePage` assigns its `@ObservedObject private var undo` in `init`. `AppsPage` uses
  `@ObservedObject private var undo = UndoFootModel.apps`. A single-expression closure returning `Bool` is passed where
  `() -> Void` is expected (`{ self.model.undo(in: self.list) }`), which Swift allows.
- **C#:** `Pending` is a nested record whose `Undo` property has the same name as the model's `Undo` method. They're
  different types, so they don't clash. `() => UndoDelete()` / `() => Undo()` are bool-returning expression lambdas
  passed as `Action`. The static models are auto-properties, and their constructors read only
  `UndoableRemovals.Lifetime`, a property of another type.
- **macOS Apps "reopen" after Undo:** the closure sets `expanded` on the page that offered it. If Undo comes from the
  page opened again later, the profile comes back but stays closed. Windows reopens it. It's harmless (SwiftUI ignores
  the write), and a small asymmetry.
- **Windows UndoNote width:** the message's `MaxWidth` follows the row's `SizeChanged` (star column), as the old foot
  did. Inside History's centred bar the row is as wide as its content.
- **Leave-page rule:** a Style or Apps removal made, then the page left, can now be undone with ⌘Z / Ctrl+Z when the
  page is opened again within 10 s. That's intended, and documented.
