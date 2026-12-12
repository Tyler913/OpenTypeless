# WO-28: A steady sidebar when Settings opens from the menu bar, and several files at once in Transcribe file

*Judge, 2026-12-12. Round 7, from the owner's notes of Dec 12 (items 1 and 4). One Worker, both platforms in step.
Starting point: `claude/evolution-round-6` after stage 3 merged (`f9dab23`).*

## Why

1. **The owner's report (macOS, dark):** opening the main window from the menu-bar panel makes the left sidebar
   (Search, Home, History, …) flicker black and grey several times before it settles.
   - The path: `StatusPopover.swift` (NSPopover, `.transient`, `animates = true`, `makeKey()` on show) →
     `AppDelegate` `openSettings: { settingsWindow.show(page:) }` and `close: { popover.close() }` →
     `SettingsWindowController.show()` (`SettingsWindow.swift` ~806–830): `isWindowOpen = true`,
     `PermissionsMonitor.setWatching(true)`, landing, `updateTitle`, `NSApp.activate(ignoringOtherApps:)`,
     `makeKeyAndOrderFront`.
   - The sidebar is an `NSSplitViewItem` sidebar (Liquid Glass / vibrancy on macOS 26) with an `NSSearchField`.
     Its material draws differently when its window is key or not, so key status bouncing between the closing popover
     and the settings window would flip it dark/grey repeatedly. Other suspects: the search field and the list
     fighting for first responder (`focusRequest` → async `makeFirstResponder`), and repeated sidebar invalidation
     from published state that changes during the open (`isWindowOpen`, permissions, landing).
2. **Transcribe file (item 4):** the owner asked whether several files can be picked at once.
   - The pickers already allow it: macOS `HistoryPage.swift:81` (`.fileImporter(..., allowsMultipleSelection: true)`),
     Windows `Pages/HistoryPage.cs:1389-1395` (`PickMultipleFilesAsync`).
   - Not yet checked: dropping several files at once onto History, and whether the queue shows progress per file.

## What "done" looks like

### 1. No flicker (macOS root cause; Windows parity check)

- Find the cause by reading the code paths above (no Mac here: reason it through and say how sure you are).
- Fix it defensively at the source, for example:
  - close the popover **without animation** (`popover.animates = false` for this close, or `performClose` avoided),
    and open Settings on the next run-loop turn, so only one activation happens;
  - make the settings window key once (`NSApp.activate` then `makeKeyAndOrderFront`, no second `makeKey` from
    anywhere else in that turn); nothing re-requests first responder for the search field on open unless the user
    pressed ⌘F / the search route asked for it;
  - avoid publishing the same state twice during the open (check `@Published` writes that set an equal value;
    guard with `if new != old`).
- Add an `app.log` line (`settings-open from=popover|menu|dock|link`, once per open) so a future report can be tied
  to a path. No user text.
- Windows: trace the tray flyout → Settings path (`UI/PopoverWindow.cs`, `UI/TrayIcon.cs`, `UI/TrayMenu.cs`,
  `UI/SettingsWindow.xaml.cs`). Make it equally single-step: the flyout hides before Settings activates, Settings is
  activated once, the NavigationView pane does not re-template or re-select on activation. Same log line.

### 2. Several files in Transcribe file

- Verify picker multi-select on both (already there; keep it).
- Dropping several audio files on History (or wherever a single drop works today) queues them all, on both. If a
  drop of several files only takes the first, fix it. Unsupported files in a mixed drop are skipped with the
  existing "not supported" message counted once ("2 files skipped").
- If the queue's progress says "Transcribing file…" with no count while several run, show "2 of 5" on both, from one
  string in `strings.json` (append).

## Files owned

- macOS: `StatusPopover.swift`, `AppDelegate.swift` (the popover/settings wiring only), `SettingsWindow.swift`
  (`SettingsWindowController.show` and the sidebar's search-field focus code only), `MenuPopover.swift` (the Open
  Settings action only), `HistoryPage.swift` (the drop and transcribe-queue code only), `FileTranscriber.swift`.
- Windows: `UI/PopoverWindow.cs` (open-settings action only), `UI/TrayIcon.cs`, `UI/TrayMenu.cs`,
  `UI/SettingsWindow.xaml.cs` (activation path only), `Pages/HistoryPage.cs` (drop and queue only).
- `i18n/strings.json` (append only).
- Not yours: `SettingsPages.swift`, `ModelsPage.cs`, `HomePage.*`, `UsageLedger.*`, `UsageStore.*`,
  `SessionController.*`, `AudioRecorder*`, anything HUD.

## Checks

`python3 i18n/check.py`, `python3 scripts/ci/test_design_tokens.py`,
`(cd scripts/ci && python3 -m unittest discover -p 'test_*.py')`. Commit small, with reasons in the messages.
Write `docs/evolution/reports/WO-28-report.md`: the cause you found, how sure you are, what you changed on each
platform, and what only a person on a Mac can confirm.
