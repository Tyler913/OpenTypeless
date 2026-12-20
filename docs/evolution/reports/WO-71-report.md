# WO-71 report: Providers: safe Remove, aligned fields, honest key placeholder

Branch `claude/wo-71`, based on `d5c8d9c1` (Judge 14a, 3.3.0). Version impact: **patch**, as the work order says.
It fixes a data-loss trap and two UI faults, and adds no feature. By the owner's rule ("UI 修修补补 = 中版本") the UI
half could count as minor instead. The orchestrator decides when it merges.

## What changed

| Item | Change | Files |
|---|---|---|
| 1. Remove with Undo | **Remove** no longer deletes anything right away. The provider goes into `PendingRemovals` (new, in both cores) with a deadline 10 s out. While it's pending, the app treats it as removed: `apiKey`/`savedAPIKey` return "", `isSetUp` is false (unless a step uses it), and it leaves the Add menu. **Nothing saved changes.** In the row's place the page shows **"Removed OpenRouter · Undo"**: a trash glyph in the mark's column, quiet secondary text, and Undo as the sheet's link, the same notice style as Scratchpad's "Note deleted · Undo". Undo just drops the pending entry, so the provider comes back with its row (still open), its key and its base URL exactly as they were. When the 10 s run out, a timer carries out the removal: key deleted from `credentials.json` / Credential Manager, base URL cleared, `addedProviders` entry removed. That is the old `removeProvider` body, now `forget`. The same happens on quit: on macOS through `NSApplication.willTerminateNotification`, on Windows through `AppSettings.Flush()`, which `App.Quit` and `ProcessExit` both call. A provider that a step was switched to during the 10 s is kept. A provider added again while its removal is pending is forgotten first, so it comes back fresh. VoiceOver/Narrator announce "Removed X", and Remove has the hint "You can undo this for 10 seconds". | `macos/Sources/TypelessCore/ProviderRemovals.swift` (new), `windows/src/TypelessCore/ProviderRemovals.cs` (new), `macos/…/Settings.swift`, `windows/…/Services/AppSettings.cs`, both `ProvidersPage`s |
| 2. Aligned fields | API Key and Base URL now have **one width and one leading edge**. On **Windows**, the key's `FieldEnd` takes the address's `ColumnWidth.Address`/`AddressReserve`, so both follow the row with the same clamp. On **macOS**, the open fold measures its own width and the wider of its two titles (hidden probes, `onGeometryChange`). Both fields then get `.frame(width: min(360, max(210, fold − 16 − title)))`. The key no longer uses `wideColumn()` and the address no longer uses `growsTrailing`. Paste stays to the right of the key field, inside the shared width. Both rows end at the fold's edge, so equal widths give equal left edges. | both `ProvidersPage`s |
| 3. Placeholder and saved key | `keyPlaceholder` now returns **"Paste your API key"** (粘贴 API Key…, an existing translated string) for every provider that takes a key. Local providers keep "optional". There's no more "sk-or-v1-…". Onboarding uses the same property, so it changes too. At rest, a **saved key shows as "•••• 3f9a"** (`KeyMask.masked`: the last 4 of a key of 12+ characters, only dots for a shorter one, nil for none) in the primary text colour, with **"✓ Saved"** at the field's end. On macOS the face is a button drawn as the field (fill, height, radius); a click swaps in the focused `SecureField`, and leaving the field brings the face back. Paste shows the face at once. On Windows the face lies over the `PasswordBox`: the box's dots are transparent at rest and the face lets clicks through, in the same way as the address face. Narrator gets "Saved" as help text. An empty field never shows key-like text. | `macos/Sources/TypelessCore/Providers.swift`, `windows/src/TypelessCore/Providers.cs`, both `ProvidersPage`s |
| Strings | New: "Removed {0}", "Saved", "Click to change the key", "You can undo this for 10 seconds", in all 7 languages (de uses du). The Swift table is regenerated. | `i18n/strings.json`, `macos/Sources/TypelessCore/TranslationsJSON.swift` |

## Tests

- New `ProviderRemovalsTests` on both platforms, using a fake keychain / fake credential store behind `ProviderForgetting` / `IProviderForgetter`. The fake keys are obviously fake (`test-key-not-real-…`). The tests cover:
  - a removed provider's key still exists at 9.9 s and is gone at 10 s, and other keys are untouched;
  - Undo keeps the key;
  - quitting forgets every pending removal;
  - removing again doesn't move the deadline;
  - `KeyMask` (empty → nil, short → dots, long → "•••• 3f9a");
  - no provider's placeholder looks like a key (no "…", no "sk" prefix, no "_").
- `dotnet test windows/tests/TypelessCore.Tests`: 657 passed (6 new), 9 skipped, 0 failed.
- `python3 i18n/check.py`: 0 problems.
- `python3 scripts/ci/test_design_tokens.py`: OK.
- `scripts/ci` unittest discover: 118 tests OK.
- Swift and WinUI were not built here. CI decides.

## Build risks (written without a compiler)

- **macOS**:
  - `PendingRemovals.expire(at:in: some ProviderForgetting)` is called with a private nested `Forgetter` struct.
  - `.onGeometryChange` is on the fold and on a `.hidden()` probe stack in its `.background`.
  - `onChange(of:) { _, focused in }` is used (macOS 14+ form).
  - `SettingsSearch.announce` is reused for the announcement.
  - `NotificationCenter` observer in `AppSettings.init` (Swift 5 language mode, so no Sendable error expected).
- **Windows**:
  - `AppSettings` now implements `IProviderForgetter` (public `Forget`).
  - It uses a `System.Threading.Timer`, created only on Remove and never during the type initializer. Its callback runs on a pool thread and raises `PropertyChanged("PendingRemovals")`. Every handler I found dispatches to its UI thread.
  - A ternary in `Render` casts to `UIElement`.
- **Behaviour to look at in the pictures**: on Windows, Base URL's field still spans Reset's column while Reset is hidden. The two fields share their left edge and their outer width, but the key field is narrower by Paste. That matches "Paste to the right of the key field".

## Not done / limits

- No snapshot shows a removed provider or a saved key. Snapshots use `OPENROUTER_API_KEY`, which never fills the field, and I didn't want snapshot runs writing to credential storage. A snapshot of "Removed X · Undo" could be added with WO-72 or WO-68's UndoFoot.
- WO-68's shared `UndoFoot` hadn't landed. The notice is a local `RemovedProviderRow` / `RemovedRow`, to be swapped for it later.
- On Windows, the page is redrawn when a removal starts, is undone or runs out (the same way Remove redrew it before). If the 10 s run out while you're typing in another provider's field, that field loses focus. macOS (SwiftUI diffing) doesn't have this.
- A pending removal that's interrupted by a crash, a kill, or a Windows sign-out that skips `ProcessExit` is simply not carried out. The provider and its key stay. That is the safe direction.
- If the user switches a step (Models) to a provider during its 10 s, that step sees no key until the removal is dropped at expiry. Then the key reappears and the provider is kept.

## Expected effect

Providers +0.5 on both apps (the work order's estimate). Remove can no longer destroy a key with one click, the open
provider's fields line up, and an empty key field no longer looks like a saved one.
