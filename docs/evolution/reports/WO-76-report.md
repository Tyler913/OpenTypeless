# WO-76 report: sync vocabulary, snippets, learned terms and app settings through a folder

Branch `claude/wo-76`, based on 3.5.0 (`8626bf74`). Version impact: **minor (feature)**. There's no version bump in
this branch (the orchestrator decides). Swift and WinUI were not built here. The cores were tested on Windows
(`dotnet test`), and the Swift twin was written to match line by line.

## What the user gets

General › Settings file › **Sync folder** (a second row under "Export or import settings"):

- Off by default. **Choose Folder…** opens a folder picker. On macOS it opens in iCloud Drive when that's there, and
  its button says "Sync Here". Once a folder is picked, the row shows **Stop Syncing** and **Change Folder…**.
- Under the title: the folder ("iCloud Drive/OpenTypeless", "OneDrive\Sync", or the path), then how the last sync went:
  "Synced just now", "Synced 2 min ago", "Synced at 9:04", followed by ": 3 added, 1 updated" when a sync within the
  last hour changed something here. Other states: "Syncing…", "Waiting for iCloud Drive to download the sync file…"
  (macOS), "Can't read the sync file yet (it may still be downloading); trying again.", "The sync file is from a newer
  version…", "Couldn't sync: <reason>". On macOS the line is redrawn every 30 s. On Windows it's redrawn with the
  page's 1.5 s timer and on every status change.
- What's shared: the **vocabulary**, including "heard → written" pairs; **learned terms**, with their heard-as forms
  and dates; **forgotten terms**, so a term removed on one computer isn't learned again on the other; **snippets**;
  **app settings** (profiles); and the clean-up preferences **extra instructions** and **style note**. Nothing else is
  shared: no API keys, providers, models, hotkey, microphone, or the sync folder path itself. The snapshot functions
  (`AppSettings.syncSnapshot()` / `SyncSnapshot()`) are the only way anything gets into the file.
- The folder holds one file, `OpenTypeless-sync.json`. Each computer also keeps `sync-state.json` in its app-support
  folder.

## The file format (shared, versioned)

```json
{
  "format": "OpenTypeless sync", "version": 1,
  "vocabulary": { "typelist → typeless": { "value": {"text": "TypeList → Typeless"}, "updatedAt": 1766224800000, "device": "…" } },
  "learned":    { "ada": { "value": {"term": "Ada", "heardAs": ["aida"], "learnedAt": 1766224800000}, … } },
  "forgotten":  { "bob": { "value": {"term": "bob"}, … } },
  "snippets":   { "sig": { "value": {"trigger": "sig", "expansion": "Best, Ada"}, … } },
  "profiles":   { "slack": { "value": {"name": "Slack", "macApp": "com.tinyspeck.slackmacgap", "windowsApp": "slack.exe",
                                       "instructions": "", "polish": true, "strength": "light"}, … } },
  "settings":   { "styleNote": { "value": {"name": "styleNote", "value": "Short."}, … } },
  "github":     { "deleted": true, "updatedAt": …, "device": …, "base": … }
}
```

(The last line is only there to show a tombstone. Tombstones live inside their collection.)

- **Keys** are the same on both platforms, whatever the local ID. Vocabulary: the normalized entry, lowercased (so
  "TypeList -> Typeless" is the same entry as "TypeList → Typeless"). Learned and forgotten: the term, lowercased.
  Snippets: `SnippetExpander.key(trigger)`. Profiles: the **app name**, lowercased, so the Mac's Slack and Windows'
  Slack are one entry that holds **both** `macApp` and `windowsApp`. A second profile with a name that's already taken
  gets `name#2`. Settings: the setting's name.
- **Per entry:** `updatedAt` (ms since 1970), `device` (a random ID per install, never synced elsewhere), `base` (the
  `updatedAt` of the version it replaced), `deleted` for a tombstone, and `replaced` (the losing value of a conflict).
- **Unknown fields are kept:** at the top level (a newer version's collections), on an entry, and inside a value. A
  field the app doesn't write (another platform's app, a newer field) survives a local edit.
- **Version:** a file with `version` > 1 isn't merged or written ("from a newer version"). A file without the format
  marker, or with a collection that isn't an object, is unreadable as a whole. A single malformed entry is skipped.

## Merge rules (`SyncFolder.swift` / `SyncFolder.cs`, both cores)

1. **Stamp** (`stamp` / `Stamp`): compare the app's snapshot with this computer's state. A new or changed entry gets
   `max(now, previous.updatedAt + 1)`. A missing one becomes a tombstone the same way. **Clock skew:** an edit made
   after seeing a change from a clock that's ahead still wins.
2. **Merge** (`merge` / `Merge`): for every key, the newest version wins. On a tie, the device that sorts first (UTF-8
   ordinal) wins. Then a tombstone beats a value, and finally the value that sorts last wins. That makes the result
   the same on both platforms. A live version that lost **without the winner having seen it** (its `updatedAt` is
   later than the winner's `base`) is kept in `replaced`, so **a conflict never drops an edit silently**. For
   profiles, a missing `macApp`/`windowsApp` is filled in from any version. Tombstones older than **180 days** are
   dropped.
3. **Joining** (`plan`): when an entry is seen here for the first time and the folder already has it live, the local
   version is stamped 0. The folder's value wins, and the local value is kept in `replaced`. An empty clean-up
   preference seen for the first time is also stamped 0. That way a second computer joining with empty defaults, or
   with a differently set Slack profile, doesn't overwrite what the first one has.
4. **Plan** (`plan` / `MakePlan`): the app's lists afterwards are its own items in its own order, with updates applied
   and removed items taken out, then the new items, oldest first. It also returns the counts (added / updated /
   removed). A profile whose app exists only on the other platform stays in the file. It isn't shown here, and it
   isn't tombstoned here.
5. **Undo (WO-78):** `localDeletions` plus `DeletionHold`. While any local removal is younger than
   `UndoableRemovals.lifetime` (10 s), the sync waits until that time has passed. A removal that's undone within the
   10 s never leaves the computer. A clock set back is handled.

## Folder handling (app layers)

| | macOS `FolderSync.swift` | Windows `Services/FolderSync.cs` |
|---|---|---|
| When | launch, 2 s after a settings change (only if a synced value changed), a folder event (`DispatchSource` on the folder), every 5 min | launch, 2 s after a change, `FileSystemWatcher` (main file and copies only), every 5 min |
| Read | `NSFileCoordinator` read | `SafeFile.ReadAllText` (retries on sharing violations) |
| Write | only if the merged entries differ from the file's (no ping-pong between the platforms' formatting); a temp file `.OpenTypeless-sync.json.xxxx.tmp` next to it, then `replaceItemAt`/move, under a coordinated `.forReplacing` write | the same check; `SafeFile.WriteAllBytes` (temp, flush to disk, move) |
| Conflicted copies | "OpenTypeless-sync 2.json", "… (1).json", "…-DESKTOP.json", "… (X's conflicted copy …).json", "….sync-conflict-….json" are merged and then deleted once the file is written; iCloud `NSFileVersion` conflict versions are merged and resolved | the same names, merged and then deleted |
| Placeholders | `.OpenTypeless-sync.json.icloud`: asks for the download (`startDownloadingUbiquitousItem`) and waits without writing | OneDrive/Dropbox online-only files hydrate when read |
| Unreadable file | left alone for 10 min (it may be half downloaded), then renamed to `OpenTypeless-sync.json.unreadable-<stamp>` (kept) and written fresh | same |
| Local data | never lost: the app's lists are replaced only when the snapshot is unchanged since the folder was read (otherwise it merges again), and snippets or profiles that can't be keyed are kept | same |
| State | `sync-state.json` in Application Support; an unreadable one is moved aside (`SafeFile`), and the Mac joins afresh | `%LOCALAPPDATA%\OpenTypeless\sync-state.json`, same |

Picking a different folder, or stopping, clears the state, so the computer joins the new folder as a newcomer (step 3).

## Files

- Core: `macos/Sources/TypelessCore/SyncFolder.swift` (with the `SyncJSON` value type),
  `windows/src/TypelessCore/SyncFolder.cs`, `testdata/sync-cases.json` (22 merge cases, 17 names, 8 reads, 4 hold
  sequences), `macos/Tests/TypelessCoreTests/SyncFolderTests.swift`, `windows/tests/TypelessCore.Tests/SyncFolderTests.cs`.
- macOS: `FolderSync.swift` (new), `Settings.swift` (`syncFolder`, `syncDevice`, `syncSnapshot()`, `applySynced`,
  `replace…` helpers), `SettingsFile.swift` (`SyncFolderRow`), `AppDelegate.swift` (start).
- Windows: `Services/FolderSync.cs` (new), `Services/AppSettings.cs` (`SyncFolderPath`, `SyncDevice`, `SyncSnapshot()`,
  `ApplySynced`), `UI/Pages/GeneralPage.cs` (the row), `App.xaml.cs` (start).
- Both settings indexes: a "Sync folder" row under Settings file (keywords sync, icloud, onedrive, dropbox, 同步, 云盘).
- `i18n/strings.json` and the regenerated `TranslationsJSON.swift`: 20 new keys, 7 languages each, German with du.

`SettingsTransfer.*` is unchanged. The sync reuses its idea (named values, never keys), but with its own per-entry
format, because a settings file replaces values and the sync merges them.

## Tests run here

- `dotnet test windows/tests/TypelessCore.Tests --nologo`: everything passes, including the 7 new `SyncFolderTests` (681 passed, 9 skipped).
  Those cover the shared merge, name, read and hold cases. There's also a Mac→Windows→Mac round trip: the union is
  correct, both apps end up on the profile, and a second sync changes nothing. Finally, there are the canonical-text
  and no-secrets checks. A deliberately broken expectation was confirmed to fail.
- `python3 i18n/check.py`: 0 problems. `python3 scripts/ci/test_design_tokens.py` and
  `(cd scripts/ci && python3 -m unittest discover -p 'test_*.py')`: OK (118 tests).
- Not run here: the Swift suite and both app builds (CI).

## Manual test list for the owner (Mac + Windows on the same folder)

Use a folder both computers see, for example a Dropbox folder, or OneDrive on both, or iCloud Drive with iCloud for
Windows. Start with the Mac.

1. **Off by default.** General › Settings file shows "Sync folder" with **Choose Folder…** and nothing under the title.
   Nothing is written anywhere.
2. **Mac first.** Choose the folder. Within a second the line says "… · Synced just now", and the folder contains
   `OpenTypeless-sync.json`. Open it: your vocabulary, snippets, app settings and style note are there, and **no API
   key** is in it (search for "sk-").
3. **Windows joins.** On the PC, choose the same folder. Within a few seconds the Mac's vocabulary terms, pairs (e.g.
   "TypeList → Typeless") and snippets appear on Vocabulary & Style, and the line says "Synced just now: N added". Your
   PC-only terms are still there and reach the Mac within about 2 s of the file arriving.
4. **Edit → other side.** Add a term on the Mac. It appears on the PC as soon as the cloud delivers the file, or within
   5 minutes. Edit a snippet's expansion on the PC, and it changes on the Mac ("1 updated").
5. **Removal with Undo.** Remove a term on the Mac and press **Undo** within 10 s. The PC never loses it. Remove it
   again and let the 10 s run out. About 10 s later it's gone on the PC too, and it **doesn't come back** after both
   sync again (tombstone).
6. **Learned terms.** Fix a dictated word on the Mac so a term is learned. The PC lists it under learned terms, with
   its "heard as" form. "Forget" it on the PC, and it's gone on the Mac and isn't learned again there.
7. **App settings by name.** Make a "Slack" app setting on the Mac (say, instructions "Casual."). On the PC, a Slack
   setting for `slack.exe` takes those instructions once Slack is in the PC's list, or right away if you already had
   one. A Mac-only app such as Xcode doesn't appear on the PC, and isn't removed from the file by it.
8. **Clean-up preferences.** Change Style › extra instructions or the style note on one computer. It arrives on the
   other. A computer that joins with an empty box doesn't blank the other's.
9. **Conflict.** Turn Wi-Fi off on the PC, edit the same snippet differently on both, then turn Wi-Fi back on. The
   later edit wins on both. The file keeps the other value under that entry's `"replaced"`. Your cloud service may
   leave a "conflicted copy" file in the folder: it's merged and removed after the next sync.
10. **Broken file.** With both apps quit, put `{"format": "OpenTypeless sync", "version": 1, "voc` into the file.
    Start one app. The line says "Can't read the sync file yet…", nothing local changes, and the file is left alone.
    After 10 minutes, or on a later sync after that, it's renamed `OpenTypeless-sync.json.unreadable-…` and a good file
    is written from that computer's own data.
11. **Deleted file.** Delete `OpenTypeless-sync.json` while both apps run. The next sync on either computer writes it
    again with everything.
12. **iCloud placeholder (Mac).** With the file evicted from iCloud ("Remove Download"), launch the app. It says
    "Waiting for iCloud Drive to download the sync file…", downloads it, and then syncs.
13. **Stop Syncing.** The row goes back to Choose Folder…, edits no longer reach the file, and the file stays for the
    other computer.
14. **Settings file export** (General › Export…) still holds no `syncFolder` or `syncDevice`.

## Risks and limits

- **Not compiled here:** `FolderSync.swift`, `SyncFolder.swift`, the macOS row, the WinUI row and `FolderSync.cs`.
  The Swift core mirrors the tested C# core, but CI has to compile both suites. Likely trouble spots: `SyncJSON`
  decoding order (Bool before Int64) and the closures in `merge`/`keys`.
- **Last writer wins per entry, not per field.** If two computers change different fields of the same profile, one
  value wins and the other is kept only in `replaced`. Merging the heard-as forms of a learned term edited on both
  sides is the same.
- **Joining favors the folder.** When the second computer joins, its own differently set profile or snippet with the
  same name or trigger loses to the folder's (kept in `replaced`). This is on purpose, so a fresh install can't blank
  a set-up one. But it can surprise someone who set up both computers by hand before syncing.
- **Duplicate profile names** ("Notes" for two apps) sync as `notes` and `notes#2` by order. If the two computers list
  them in a different order, they can pair up wrongly.
- **A change made in the last 2 s before quitting** syncs at the next launch, not at quit.
- iCloud for Windows and some network shares don't raise file events. The 5-minute poll covers them.
- `styleLearnedNote` isn't synced. A style note that arrives from the other computer counts as edited by hand here, so
  style learning won't replace it automatically.
- Settings search lists the new row on both platforms. CI's UI snapshots will show the General page one row taller.
