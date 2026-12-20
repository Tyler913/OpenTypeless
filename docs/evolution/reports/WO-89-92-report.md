# WO-89 + WO-92 report: the sync row fits; Dismiss is safe; the kept-versions pictures look live

Branch `claude/wo-89`, based on Judge 15a (`c890cb40`). Version impact: **patch** (3.9.1; the version number in
`windows/Directory.Build.props` and the macOS bundle is left for the orchestrator, since WO-90/91 land in the same
patch). Swift and WinUI were not built here. The cores are tested on Linux (`dotnet test`), and the Swift core is the
C# core's twin, run on the same shared cases. `Prompts.swift`/`Prompts.cs`, `AudioRecorder*`,
`scripts/readme_images.py`, `AskCard*`, `HistoryPage*`, `scripts/ci/*` and the HUD code are untouched.

## WO-89: the sync row fits (MF-1)

- **`CardRow` has a "detail below" form on both apps.** macOS: `CardRow(detailBelow: true, detailHelp:)`. Windows:
  `CardRow.DetailBelow` and `CardRow.DetailTip`. The title and the trailing buttons share the first line, laid out by
  the same `RowLayout` / `MeasureOverride` as before. The line runs under both, across the whole row (from the text's
  leading edge to the row's trailing edge). It wraps freely, up to 3 lines (`detailBelowLines` /
  `DetailBelowLines`), with a tail ellipsis. Windows wraps whole words only (`WrapWholeWords`), so a path no longer
  breaks inside a word.
  - macOS: rows without `detailBelow` are built exactly as before. The sheet's and the card's layouts are now
    `sheetLine` / `cardLine`, and the new form wraps them in a `VStack(spacing: Space.xs)` with the line under them.
  - Windows: the line moves out of the title's stack into a third grid row, spanning the text and control columns.
    The highlight spans three rows. With a stacked control (narrow), the order is title, then buttons, then line.
- **The sync row uses it**, and nothing else does. `SettingsFile.swift` (`SyncFolderRow`), `GeneralPage.cs`
  (`RefreshSync`).
- **Review…** (`L("查看…", "Review…")`; de "Ältere Versionen…", fr "Anciennes versions…") is a bordered row button.
  It comes before Stop Syncing / Change Folder… while the last sync went well and kept versions. It opens the sheet
  (macOS) or the dialog (Windows). Its tooltip reads "4 older versions kept" on macOS and "Older versions kept" on
  Windows. " · N older versions kept" stays in the line, as text. On Windows the buttons are rebuilt when *folder /
  no folder* or *Review… / none* changes (`_syncButtonsFor`), not on every refresh.
- **The inline link is gone**, since nothing else used it. macOS `RowLink` / `CardRow.subtitleLink` (and its
  `AttributedString` / `openURL` handling) were removed, and so were Windows `CardRow.SubtitleLink` and its
  `Hyperlink`. The "Show" string is no longer used, so its entry in `strings.json` was replaced by "Review…".
- **Windows short folder path** (`SyncFolderLabel`): a known cloud root is named. `%OneDrive%`,
  `%OneDriveConsumer%` and `%OneDriveCommercial%` count, and so does any path part named `OneDrive`,
  `OneDrive - <org>`, `Dropbox`, `Dropbox (<team>)`, `iCloudDrive` / `iCloud Drive`, or `Google Drive` / `My Drive`.
  So the label reads "OneDrive › OpenTypeless", "OneDrive › Work › Notes", or "OneDrive › … › OpenTypeless" when
  deeper. Any other path shows its last two parts ("Sync › OpenTypeless"). A path of two parts or fewer ("D:\Sync")
  shows as it is. The full path, followed by the rest of the line, is the line's tooltip and its accessible name
  (`DetailTip`). macOS also puts the full path in the line's tooltip (`detailHelp`). Its short form
  (`displayPath`, "iCloud Drive/OpenTypeless") is unchanged.
  I checked the label logic by compiling it in a scratch console: `C:\Users\Sample\OneDrive\OpenTypeless` →
  "OneDrive › OpenTypeless". `…\OneDrive - Contoso\Work\Notes\OpenTypeless` → "OneDrive › … › OpenTypeless".
  `…\Dropbox\OpenTypeless` → "Dropbox › OpenTypeless". `C:\Users\Ada\Sync\OpenTypeless` → "Sync › OpenTypeless".
  `D:\Sync` and `D:\` stay as they are.

## WO-92: Dismiss never beats a newer edit; the pictures look live; focus stays (SF-1, 6, 7)

- **The dismissal moved into the plan, on both cores.**
  - The calls: `SyncFolder.plan(…, dismissals:)` on macOS and `SyncFolder.MakePlan(…, dismissals:)` on Windows. Each
    dismissal is "collection/key" with the `updatedAt` of the version listed.
  - When an entry is re-stamped: after the merge, and only when the **merged** entry (this computer's state plus
    everything in the folder) still has that `updatedAt` and keeps something. It's re-stamped at
    `max(now, updatedAt + 1)` by this device, with `base` = the listed version, the same value, and nothing in
    `replaced`. Because the listed version was the newest of all, nothing else is kept beside it. That's the same
    entry a re-merge would give.
  - Otherwise the dismissal is dropped. The newer change wins as it would have. If that change keeps a version, it's
    listed: `refreshKept` forgets the choice, because the listed `updatedAt` changed.
  - `dismissKept` / `DismissKept` are removed. Both `FolderSync`s pass the pending dismissals to every run (off the
    main/UI thread, as plain values) until the listed version is gone. They no longer edit the state up front.
- **New shared cases** in `testdata/sync-cases.json` → `keptChoices`. A case may now give `folder` (what another
  computer has written since). Otherwise the folder holds `state`, as before.
  1. "Dismiss while the other computer's newer edit is in the folder": the newer edit wins, nothing is re-stamped,
     the live value is "12 Oak Road", and 0 versions are kept on both computers.
  2. "Dismiss while a newer edit that didn't see the listed version is in the folder": the dismissal is dropped, and
     the new kept version ("12 Oak Street" from win) is listed on both computers.
  3. "Dismiss with no change elsewhere": `replaced` is gone and the value is the same (a style note, Windows first).
  Both test suites now pass the dismissal into the plan. Each requires at least 6 cases.
- **Enabled buttons in the pictures.** Use this and Dismiss are no longer disabled for the sample
  (`KeptVersionsSheet.swift`, `KeptVersionsDialog.cs`). `FolderSync.use/dismiss` (macOS) and `FolderSync.Use/Dismiss`
  (Windows) return at once while `UISnapshots.syncKeptSample` / `SyncKeptSample` is set, and log it
  (`AppLog.info` / `AppLog.Info`, category "sync").
- **Windows dialog.**
  - The list's `ScrollViewer` has `MaxHeight = 360` (`ListMaxHeight`) instead of a fixed 280. So it's
    `min(content, 360)`, and the 4 sample versions show without clipping.
  - `Fill` rebuilds the list only when its signature changes (each row's id, `updatedAt` and three texts, plus the
    "more" count). A `StatusChanged` that changes nothing keeps the rows and the focus.
  - After Use this or Dismiss, the focus goes through `UndoFoot.RefocusAfterRemoval`, using the rows' Use this
    buttons as drawn, the pressed row's index, and Done (the dialog's `CloseButton` template part) when the list is
    empty. It keeps the keyboard or programmatic focus state of the pressed button (`UndoFoot.HowFocused`).
  - If nothing changed (the sample, or no folder), the request is cleared and the focus stays where it was.

## Tests run here

- `dotnet test windows/tests/TypelessCore.Tests --nologo`: 704 passed, 9 skipped, 0 failed. This includes
  `KeptChoicesMatchSharedCases` with the 3 new cases.
- `python3 i18n/check.py`: 993 strings, 0 problems. It regenerated `TranslationsJSON.swift`, which is committed.
- `python3 scripts/ci/test_design_tokens.py`: 32 OK.
- `(cd scripts/ci && python3 -m unittest discover -p 'test_*.py')`: OK.

## Risks and what CI should show

- **Swift and WinUI were not built.** The new Swift surfaces are `CardRow`'s `Group { if … }` bodies and the new
  memberwise parameters `detailBelow:` / `detailHelp:`, which `SyncFolderRow` passes in order after `help:`. On
  Windows they are a tuple comparison against a nullable tuple (`_syncButtonsFor`), `ToolTipService` /
  `AutomationProperties` on the line, and `global::OpenTypeless.UI.UISnapshots` from `Services`.
- **Width.** "Review…" is regular-size, like its neighbours, not a smaller control size. Three buttons beside "Sync
  folder" may not fit in a half-width card, notably with the de/fr "Ältere Versionen…". Then `RowLayout` / `RowFit`
  puts the buttons on their own line under the title, and the detail line goes under them. Nothing is cut, but it is
  one line taller. Look at `general-sync-kept-*` and `narrow-*-general`.
- **Pictures.** `general-sync-kept` is still taken only at the size each tool already uses (wide on macOS, the window
  on Windows). No default-size kept picture was added, because that needs `scripts/ci/check_snapshots.py`, which
  belongs to WO-91. The `hud-*` code is untouched. Other settings rows take the unchanged code path.
- **Dismiss timing.** A dismissal now takes effect in the run that reads the folder. If that run fails before
  `plan` (folder missing, unreadable file), the choice stays pending, the row stays hidden from the list, and the
  next run tries again. Before, the state was re-stamped up front.
