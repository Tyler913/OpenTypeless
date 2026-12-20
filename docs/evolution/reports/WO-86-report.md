# WO-86 report: sync, see a kept version and use it

Branch `claude/wo-86`, based on 3.8.0 (`aee73973`). Version impact: **minor**. Swift and WinUI were not built here.
The cores are tested on Linux (`dotnet test`). The Swift core is the C# core's twin, and both run the same shared cases.
`Prompts.swift`/`Prompts.cs`, `AudioRecorder*`, `scripts/readme_images.py`, the HUD code, `HistoryPage.*` and
`CleanupDiff*` are untouched.

## What the user gets

- **The sync row.** When the last sync went well and the entries keep an older version, the line under General ›
  Settings file › Sync folder reads "iCloud Drive/OpenTypeless · Synced 2 min ago: 1 updated · 1 older version kept ·
  **Show**". "Show" is a link in the accent colour at the end of the line.
  - macOS: `CardRow.subtitleLink` (`RowLink`). The line is an `AttributedString` with a private URL that the row's
    `openURL` handler takes. A line with a link may use a third line.
  - Windows: `CardRow.SubtitleLink`, a `Hyperlink` inline after the text. `Subtitle` still returns the plain text.
- **Show** opens a sheet (macOS `KeptVersionsSheet`) or a dialog (Windows `KeptVersionsDialog`, a `ContentDialog`)
  titled "Older versions kept", with a line that explains it. Each kept version gets:
  - a title: `Snippet “addr”`, `Term “…”`, `Learned term “…”`, `App setting “Slack”`, `Writing style note`, or
    `Clean-up rules`;
  - `This Mac: “12 Oak St”` (`This PC: …` on Windows), or `This Mac: removed`;
  - `Kept from Office-PC: “12 Oak Street”`. If the version came from this computer it says "Kept from this Mac/PC";
    if the file doesn't name the device, "Kept from another computer".
  - **Use this** and **Dismiss** buttons. On Windows each button's accessible name includes the title.
- **Bounded.** At most 50 (`SyncFolder.keptListLimit`), newest change first, then "and 12 more". The list scrolls
  inside a fixed 280-pt/px area, and the sheet is a fixed 560 pt wide (Windows: ContentDialog, at most 640), so the
  page never grows. Values are put on one line and cut to 80 characters (`keptTextLimit`).
- **Use this** applies the kept value to the app's lists as a change made here (`SyncFolder.useKept`, then
  `applySynced`). The next sync stamps it newer than anything, so it wins on every computer. A kept app setting keeps
  this platform's app. A value removed elsewhere comes back. If this computer can't hold the value (no app here), the
  button dismisses it instead.
- **Dismiss** records the choice. The next sync re-stamps that entry in the state with the same value and without
  `replaced` (`SyncFolder.dismissKept`), so `replaced` disappears on every computer and the value stays the same. If
  the entry changed after it was listed, a dismissal does nothing.
- **Pending choices.** A chosen version disappears from the list at once. It stays hidden until the file shows the
  choice is done (`chosen`, keyed by id + `updatedAt`), so a run that was already under way can't bring it back or
  lose the choice.
- **Device names.** The file has a new top-level field, `"devices": {"<id>": {"name": "Office-PC"}}`. Each computer
  writes its own name there once, and again when it's renamed. On macOS the name comes from
  `SCDynamicStoreCopyComputerName`, on Windows from `Environment.MachineName`, cut to 64 characters. Versions from
  before this keep the field as an unknown top-level field (WO-76). Nothing else about the computer is written, and
  **no API key is ever synced or shown**: the list only shows the synced collections.

## Files

- Core (the earlier worker's two commits, kept as they were after review): `SyncFolder.swift` / `SyncFolder.cs`.
  - `KeptVersion`, `keptVersions`, `listedKept`, `keptName`, `keptText`, `useKept`, `dismissKept`, `deviceNames`,
    `namingDevice`.
  - `testdata/sync-cases.json`: new `kept` (2) and `keptChoices` (5) shared cases.
  - Both `SyncFolderTests`, which add the 50-limit and device-name tests.
- macOS: `FolderSync.swift` (`kept`, `deviceNames`, `use`, `dismiss`, dismissal stamping, the device name),
  `SettingsFile.swift` (the row, `.sheet`), `KeptVersionsSheet.swift` (new), `DesignSystem.swift` (`RowLink`,
  `CardRow.subtitleLink`), `UISnapshots.swift`.
- Windows: `Services/FolderSync.cs` (the same set), `UI/Pages/GeneralPage.cs` (the row), `UI/KeptVersionsDialog.cs`
  (new), `UI/DesignSystem.cs` (`CardRow.SubtitleLink`), `UI/UISnapshots.cs`.
- `i18n/strings.json`: 26 new keys, 7 languages each, German with du. `TranslationsJSON.swift` regenerated.
- `scripts/ci/check_snapshots.py` and `test_checks.py`: the new picture, off-screen runs only, 68 → 69.

## The CI picture: `general-sync-kept-<lang>.png` (both apps)

This is taken right after `general-sync-on-<lang>.png`, while that canned "Synced 2 min ago: 3 added, 1 updated"
sample is still set. A second sample (`UISnapshots.syncKeptSample` / `SyncKeptSample`) holds four made-up versions:
a snippet `addr`, a Slack app setting, the style note, and a learned term removed here. Each also has made-up device
names. The row reads "… · 4 older versions kept · Show", and the list is drawn over the page. On macOS that's the
sheet in a ZStack over the settings view. On Windows it's the real `ContentDialog`, shown without waiting, captured
with `popups: true` (as the search picture does), then hidden. `FolderSync` never sees the sample, and the buttons
are disabled in it. The `hud-*` pictures aren't affected: no HUD code changed, and this runs in the same place as
WO-84's pictures.

## Checks run here

- `dotnet test windows/tests/TypelessCore.Tests --nologo`: 699 passed, 9 skipped, 0 failed.
- `python3 i18n/check.py`: 977 strings, 0 problems.
- `python3 scripts/ci/test_design_tokens.py`: OK.
- `(cd scripts/ci && python3 -m unittest discover -p 'test_*.py')`: OK.
- Not run here: the Swift suite and both app builds (CI).

## Manual test list (Mac + PC on one folder)

1. Wi-Fi off on the PC. Edit snippet `addr` differently on both computers, edit the PC last, then reconnect. On the
   Mac the row says "… · 1 older version kept · Show". Show lists `Snippet “addr”`, with this Mac's value and the one
   kept from the PC by its name.
2. Press **Use this** on the Mac. The row disappears from the list, and the snippet on the Mac changes. Within about
   2 s, plus however long the cloud takes, the PC has it too, and neither computer lists a kept version for it.
3. Make another conflict and press **Dismiss**. The value doesn't change anywhere, and `"replaced"` is gone from that
   entry in `OpenTypeless-sync.json` after the next sync.
4. Open the file. `"devices"` holds both computers' names and nothing else. Search for "sk-": nothing.

## Risks

- None of the app code was built here. Spots to check in CI:
  - macOS: `AttributedString.link` with `.environment(\.openURL, …)` on a `Text`, and `SCDynamicStoreCopyComputerName`
    bridged `as String?`.
  - Windows: the tuple-typed `SubtitleLink`, `Hyperlink` in a `TextBlock` with `TextTrimming`, and
    `ContentDialogMaxWidth` set as a resource.
  - Windows: the ContentDialog in an off-screen window. If it doesn't open, the picture shows only the row.
- The computer's name now goes into the shared file. That's needed for "kept from Office-PC". It's the name the
  computer already shows on its network, but it is new information in the file.
- Use this takes the whole kept value, as the merge is per entry, not per field (WO-76's limit).
- A kept version that differs only in fields this platform doesn't hold (the other platform's app) isn't listed here,
  on purpose.

## Expected effect

Features +0.25, General +0.25 (as the work order states).
