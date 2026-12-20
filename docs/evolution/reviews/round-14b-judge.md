# Round 14b judge: 3.4.0 (PR 103: WO-67…WO-71), both apps

*Judge 14b, 2026-12-20. Pictures: `ci-screenshots` branch `pr-103/{macos,windows}/…` (`SOURCE.txt`: commit `63737124`,
run 50581888349): 512 off-screen images per app, plus three macOS live runs. I read both `summary.md` files and every
scenario's `trimmed.txt` / `wordbreaks.txt`. Code read at `claude/judge-14b` = main = 3.4.0 (`31c10a4c`). No new perf
tables, so Performance and Accuracy keep 14a's scores.*

Same scale as 13a–14a: 10 is better than anything on the market, 5 is the average competitor. Conservative: a score
drops for anything the owner would see in a week of daily use. Δ is against **14a** (3.3.0).

## Scores (3.4.0 vs 14a)

| Module | macOS | Δ | Windows | Δ | Main evidence |
|---|---|---|---|---|---|
| Home | 8.5 | 0 | 8.25 | +0.25 | Windows fr narrow now reads "Nettoyage / 0,14 $US" (`windows/fr-dark/narrow-fr-home.png`). `wordbreaks.txt` is empty in all 18 scenarios. Three rounds late, but fixed |
| General | 8.75 | 0 | 8.5 | +0.25 | "to 30%" on both. The Windows Scratchpad title sits on one line, with a 10 px title–control gap (`windows/en-light/default-en-general.png`) |
| Shortcut | 8.5 | 0 | 8.25 | +0.25 | No AltGr note on the US-layout runner (`windows/en-light/default-en-shortcut.png`). Checking every installed layout is the right call |
| Vocabulary & Style | 9.0 | +0.25 | 8.75 | +0.25 | "Removed “Neovim” · Undo" in the vocabulary's foot on both (`*/en-light/crowded-en-style-undo.png`). One ✕ colour, dark at rest. **Windows: the foot's ↶ glyph doesn't render**: a blank 16 px comes before "Removed", so the text starts right of the list's text edge. macOS ⌘Z has two bugs (MF-2, SF-1) |
| Apps | 8.75 | +0.25 | 8.25 | +0.25 | Profile Remove → foot with Undo, which restores the preferences text. Shares the foot's code with Style |
| Providers | 8.75 | +0.25 | 8.25 | +0.25 | Key and Base URL share one left edge (`*/en-light/default-en-providers.png`, within 1 px). "Paste your API key" placeholder on both. Remove is now safe: nothing is deleted for 10 s. Held at +0.25, not +0.5: **no picture shows the "•••• 3f9a ✓ Saved" face or the "Removed OpenRouter · Undo" row** (the report says so), there's no ⌘Z, and a step switched to a pending provider has no key for up to 10 s (SF-3) |
| Models | 8.75 | +0.25 | 8.25 | 0 | macOS price on two lines: "Out $4.13 / 1M tokens" whole (`macos/en-light/default-en-models.png`) |
| History | 8.5 | +0.25 | 8.25 | 0 | Keyboard and Undo landed (`*/en-light-used/history-deleted-en.png`). **There's only one Undo slot**: a second delete purges the first dictation's audio and record at once. **Windows handles Delete on every key auto-repeat**, so holding Delete for half a second deletes a run of dictations, and only the last one can come back (MF-1). macOS ⌘Z only works while the list has the focus, and the Edit menu may take it first. For Windows: +0.25 for the keys and Undo, −0.25 for the held-Delete loss |
| Scratchpad / panel / search | 8.25 | +0.25 | 8.5 | +0.25 | Translate tile reads "Fn + ⇧ → English" / "Right Alt + Shift → English" (`*/en-light/popover-en.png`). Note titles take two lines, and "Call Sam back…" is gone from Windows `trimmed.txt`. Only the 68-character title is still cut, at line 2, which is fine |
| Onboarding | 8.25 | 0 | 8.25 | +0.25 | Windows step 3 has no AltGr note (`windows/en-light/onboarding-en-3.png`). The default-model split (WO-73) is still open |
| HUD | 8.5 | 0 | 8.5 | +0.25 | "No sound from Realtek Audio · Change" (`windows/en-light/hud-nosound.png`) |
| Performance | 8.75 | 0 | 8.0 | 0 | Not re-measured. WO-74 is open |
| Accuracy / LLM quality | 7.5 | 0 | 7.5 | 0 | No prompt change. WO-73 is open |
| Feature completeness | 8.25 | 0 | 8.5 | 0 | Undo and keyboard History are UX, not new capability. WO-75/76 are open |

Averages: macOS **8.50** (14a: 8.39, +0.11), Windows **8.29** (14a: 8.13, +0.16).

## Claims checked

| WO | Claim | Verdict |
|---|---|---|
| 67 | "$US" whole; Models price on 2 lines; 30%; Windows orphan; 8 px dot; AltGr only with an AltGr layout | **Holds**, all six, in the pictures. `percent_problems` lint is in `i18n/check.py` |
| 68 | Shared `UndoableRemoval` + `UndoFoot`, 8 s, ⌘Z/Ctrl+Z, restore at the old index, one ✕ style, `crowded-en-style-undo.png` | **Holds**, with three gaps: the Windows glyph is blank; macOS `keyCode == 6` (MF-2); macOS ⌘Z goes to a focused text field's stale typing (SF-1) |
| 69 | Keys per platform, trash, Undo 8 s, files purged at expiry/next delete/quit/launch, no dialog, `history-deleted-en.png` | **Holds as written**, but the "next delete" purge is itself a data-loss path (MF-1). Trash is `<support>/Trash`, beside `Sessions`. It is emptied at launch (store init), at quit (macOS `applicationWillTerminate`, Windows `Quit` + `ProcessExit`), and nothing else uses that folder. The Windows single-instance mutex runs before the store, so a second launch can't empty a live trash |
| 70 | Device names, panel caption, Scratchpad titles | **Holds** in pictures and shared cases |
| 71 | Pending removal 10 s, key deleted only at expiry/quit, Undo restores everything; fields aligned; placeholder; saved-key face | **Holds in code. Half-verified in pictures**: alignment and placeholder are visible, but the face and the removed row aren't. The Windows pool-thread timer raises `PropertyChanged` off the UI thread. I checked all nine subscribers (App, Popover, Settings window, Scratchpad, Models, Shortcut, Home, Providers, Style), and each one dispatches or only reads a property name, so it is safe. `removeProvider` refuses a provider in use, so a running dictation's provider can't be removed |

## The three Undo mechanisms

| | Vocabulary/Style/Apps (`UndoFoot`) | History (trash) | Providers (`PendingRemovals`) |
|---|---|---|---|
| Lifetime | 8 s | 8 s | 10 s |
| Data model | applied at once, restore on Undo | moved to `Trash/`, purge at expiry | nothing changes until expiry |
| Where | the list's foot, ↶ + text + · + accent Undo | floating bar, "Dictation deleted Undo" (no ·, no accent on macOS) | in the row's place, trash glyph |
| Keys | ⌘Z / Ctrl+Z page-wide (skips text fields) | ⌘Z / Ctrl+Z only while the list has the focus | none |
| Several at once | one per page; a newer one replaces it (earlier removal stays done, which is fine because it's already saved) | **one; a newer one purges the older one's files** | many, each with its own deadline |
| Leaving the page | foot closes (removal stays done) | Undo survives (store timer) | Undo survives (settings timer) |
| Quit | already final | purged | carried out |
| Crash | already final | purged at next launch | **not** carried out (provider kept, the safe side) |

All three are final on quit, and none fires after its page closes in a way that changes anything the user still
sees: Style/Apps dismiss on `onDisappear`/`OnClosed`, and History/Providers expire into state the page reads when it
comes back. Data loss can only come from History's single slot (MF-1). The rest is inconsistency the owner will feel:
three looks, two lifetimes, ⌘Z that works on two pages and half-works or does nothing on the others. **Decision:
unify**, as a should-fix order (SF-9 → WO-78). It is not a must-fix, because each one works on its own.

## MUST-FIX (3.4.1, patch)

**MF-1: History. A second delete, or a held Delete key, destroys dictations with no Undo (both apps; Windows worse).**
- `macos/Sources/OpenTypeless/History.swift:283` and `windows/src/OpenTypeless/Services/History.cs:357`:
  `deleteWithUndo` / `DeleteWithUndo` calls `finishDelete()` / `FinishDelete(notify: false)` first, which purges the
  earlier dictation's folder (record and audio) at once. Two quick ⌫ taps, or Delete pressed on the wrong row right
  after a deliberate one, lose the first for good.
- `windows/src/OpenTypeless/UI/Pages/HistoryPage.cs:807-817`: the `PreviewKeyDown` Delete/Back case doesn't check
  `e.KeyStatus.WasKeyDown`, so every auto-repeat deletes the next selected dictation. macOS uses `phases: .down`, so it
  is safe from repeats.
- **Fix:** make the store hold a list of pending deletes, each with its own expiry, purged one by one at expiry, quit or
  launch. Undo (button, ⌘Z/Ctrl+Z) restores the newest first. While more than one is pending, the note says "2
  dictations deleted · Undo", and each Undo brings back one. On Windows, ignore repeats: `if (e.KeyStatus.WasKeyDown) {
  e.Handled = true; return; }` for Delete/Back. Test on both platforms: delete A, delete B, undo, undo → both back with
  their audio. Delete A, delete B, expire → both purged.

**MF-2: macOS Undo foot steals ⌘W on AZERTY (and ⌘Y on QWERTZ) for 8 s after any removal.**
- `macos/Sources/OpenTypeless/UndoFoot.swift:113`: `event.keyCode == 6 || event.charactersIgnoringModifiers?.lowercased() == "z"`.
  keyCode 6 is the physical ANSI-Z key. On French AZERTY that key types W, so ⌘W (close window) is swallowed and undoes
  the removal instead. On German QWERTZ the same thing happens to ⌘Y.
- **Fix:** drop the `keyCode` test and match only `charactersIgnoringModifiers == "z"`. Add a comment that layouts move
  Z around.

## SHOULD-FIX

1. **macOS ⌘Z after adding a term undoes the typing, not the removal** (`UndoFoot.swift:115`). The window's field
   editor keeps its typing undo after Enter clears the add field, and a SwiftUI ✕ click doesn't take the focus. So
   `text.undoManager?.canUndo` is still true, and ⌘Z puts the typed text back into the field. Fix: defer to the text
   view only when its `string` isn't empty, or clear the field editor's undo actions in `add()` after `entry = ""`.
2. **History ⌘Z / Ctrl+Z only works with the list focused.** After the detail bar's Delete button, the keys do
   nothing. Put the History Undo key on the page, as `UndoFoot` does (skipping text fields), on both apps. macOS: also
   check that the Edit menu's `undo:` doesn't take ⌘Z first. If it does, implement `undo:` in the responder chain, or
   bind ⌘Z through a page-level local monitor, like `UndoFoot`.
3. **Providers:** (a) no ⌘Z / Ctrl+Z for a removal. (b) Selecting a pending provider for a step in Models leaves that
   step keyless for up to 10 s (`Settings.swift:262` / `AppSettings.cs` `ApiKey` return "" while pending), so a
   dictation in that window fails with "no API key" while the key is still saved. Fix: `selectSTTProvider`,
   `selectPolishProvider` and both backup selectors (`Settings.swift:415-442`, the twins in `AppSettings.cs`) call
   `undoRemoval(id)` first.
4. **Windows Providers redraws the whole page on every `PendingRemovals` change** (`ProvidersPage.cs:53`). When a removal
   expires while you're typing in another provider's field, that field loses its focus and caret. Swap only the
   removed row (or its notice) in place.
5. **Windows Undo foot glyph is blank** (`windows/en-light/crowded-en-style-undo.png`; `UndoFoot.cs` `Ui.Icon(Glyphs.Undo,
   IconSize.Small, …)`). Make it render (font fallback or size), or drop it and start the message at the list's text
   edge.
6. **Deleting the dictation that is still recording or processing** (both `HistoryPage` `deleteWithUndo`: the only
   guard is `files.isActive`). ⌫ now makes this one keystroke. The session's next `update()` re-inserts the record and
   writes its folder again, so it comes back half-deleted. Fix: refuse (or cancel the session first) when the record is
   the controller's current one or is being re-transcribed.
7. **Pictures for WO-71's unverified claims:** `providers-removed-en.png` ("Removed OpenRouter · Undo") and a saved-key
   face from a snapshot flag with a fake key that never touches credential storage. Both apps.
8. **WO-72 is still open:** the live wide pictures are 677 px with the backwards "pushed the window taller" message.
   Windows `trimmed.txt` holds 29–87 expected dictation previews per scenario, which hide real trims.
9. **Unify Undo (new WO-78, minor, UI).** Lifetime: one constant, 10 s, for all three (`UndoableRemovals.lifetime`,
   `HistoryStore.undoSeconds`/`UndoTime`, `PendingRemovals.undoWindow`/`UndoWindow`). Look: one component (icon,
   message, "·", accent Undo, the same VoiceOver/Narrator announcement). The foot and the provider row use it in place,
   and History's floating bar uses the same content. Keys: ⌘Z / Ctrl+Z page-wide on Style, Apps, History and Providers,
   deferring only to a text field that has something to undo. Several at once: a stack per page, with ⌘Z restoring the
   newest, which MF-1 already needs for History. Wording: "Removed “X”" / "Deleted dictation" in one pattern. Leaving
   the page: one rule for all three (recommended: the Undo stays until its time runs out, as History and Providers do
   now). Keep the three data models (applied-then-restore, trash, deferred), because each fits its data. Document that
   only Providers stays as it was on a crash.

## Version

MF-1, MF-2 and SF-1…6 are fixes → **3.4.1**. WO-78 (unified Undo) is UI polish → **3.5.0**.
