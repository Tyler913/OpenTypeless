# WO-28 report: a steady sidebar when Settings opens from the menu bar, and several files at once

*Worker, 2026-12-12. Branch `claude/wo-28`, from `be8c6a0` (round-6 head `f9dab23` plus the round-7 work orders). Both
platforms, in step. Neither the Swift nor the .NET toolchain is available here, so nothing was built: CI is the first
build of this work. `python3 i18n/check.py`, `python3 scripts/ci/test_design_tokens.py` and the `scripts/ci` unit tests
pass.*

## 1. The flicker

### The cause (reasoned from the code, not seen on a Mac)

The panel's Settings, History and Fix ran `close(); openSettings(page)` in one turn:

1. `close()` is `popover.performClose(nil)` on a popover with `animates = true`. The popover starts its fade-out, and
   its window stays on screen, and key (the panel made it key on show with `makeKey()`), until the fade ends.
2. `SettingsWindowController.show` then, in the same turn, set `navigation.page` and `navigation.isWindowOpen` (each a
   publish that redraws the whole sidebar, equal value or not), called `NSApp.activate(ignoringOtherApps:)` and
   `makeKeyAndOrderFront`.
3. The settings window becomes key, and the transient popover, losing key, runs its own close as well. While it fades,
   key status can go back to the popover window and then return to the settings window when the popover's window
   orders out. Since macOS 14 activation is also cooperative, so the window can be ordered front before the app is
   active.

The sidebar is an `NSSplitViewItem` sidebar, which macOS 26 draws as Liquid Glass. Its material is drawn one way in a
key window and another way in a window that isn't key. Each change of key status redraws it: dark, grey, dark, grey.
That matches "several times before it settles", and it happens only on this path. A Dock reopen or ⌘, has no second
window fading out.

**How sure: moderately, about 60 %.** The key-status bounce between a fading popover and the window it opens is a known
AppKit pattern, and every step is in the code. Two smaller suspects get fixed defensively too:

- **The equal-value publishes.** These are certain to happen. They are probably not the main cause, because SwiftUI
  coalesces writes made in one turn.
- **The search field taking the focus on its own.** A window that comes on screen may make its first key view first
  responder, and here that is the `NSSearchField`. SwiftUI's sidebar `List` can then take the focus back. Nothing in
  the app asks for it: `focusRequest` only changes on ⌘F, and `makeNSView` records the current count, so creating the
  field doesn't focus it.

### macOS changes

- `StatusPopover.swift`: new `closeAtOnce()`. It sets `animates = false` and calls `popover.close()`, so the panel's
  window is gone in the same call. `show(from:)` sets `animates = true` again, so the panel still fades in, and still
  fades out on every other close (a click outside, the icon, Esc, its other commands).
- `AppDelegate.swift`: the panel's `openSettings` goes to `openSettingsFromPopover(page)`. That calls `closeAtOnce()`,
  then shows the window on the next run-loop turn (`DispatchQueue.main.async`). Every `show` call now names its source
  (see the log line below).
- `MenuPopover.swift`: Fix, Settings and History call `openSettings(…)` alone. The `close()` before it went, because
  `openSettings` now closes the panel itself, at once. The other commands keep `close()`, which still fades.
- `SettingsWindow.swift`, `SettingsWindowController.show(page:landsOnIssue:from:)`:
  - It writes `navigation.page` only when the page differs, and `navigation.isWindowOpen` only when it is false.
  - It calls `NSApp.activate(ignoringOtherApps:)` only when the app isn't active.
  - It calls `makeKeyAndOrderFront` only when the window isn't both visible and key.
  - When the window is coming on screen, it ends with `keepSearchFieldUnfocused(in:)`. If AppKit made the search
    field's field editor first responder (an `NSTextView` whose delegate is an `NSSearchField`), it calls
    `makeFirstResponder(nil)` in the same turn, before anything is drawn. ⌘F still focuses the field through
    `focusRequest`.
- **The log line.** `app.log` gets `settings settings-open from=popover|menu|dock|link|launch`, once per opening. That
  means only when the app isn't active or the window isn't visible and key, so ⌘1…⌘8 inside the open window adds no
  line. The line holds no user text.
  - `menu`: the status item's command menu, the app menu's Settings…, and ⌘1…⌘8.
  - `dock`: `applicationShouldHandleReopen`.
  - `link`: the `.openSettings` notification (in-app requests such as a Fix, and links), and files opened with the app.
  - `launch`: the launch and the end of the guide.
  - `launch` is a fifth name beyond the four the order lists. Without it, those opens would have had to borrow another
    path's name.

### Windows (parity)

- **The tray panel was already single-step.** `PopoverWindow`'s Settings, History and Fix call `Dismiss()`, an instant
  `AppWindow.Hide()`, and then open Settings. The tray menu hides its flyout and host before the action. Both are
  unchanged. I kept them in one turn rather than deferring as on macOS: the hide is synchronous, and a deferral would
  only give another app's window time to take the foreground in between.
- **`SettingsWindow.xaml.cs`, `Show(page, landsOnIssue, from)`:**
  - It no longer rebuilds the page already shown. Before, `Navigate` on the selected item fell through to `ShowPage`
    and built the page again.
  - It runs `AppWindow.Show()`, `Activate()` and `ForegroundHelper.Bring` only when the window isn't visible or isn't
    the foreground window. A request that arrives while it is in front no longer re-activates it.
  - Under the same condition it moves the programmatic focus to the selected NavigationView item, so an activation
    doesn't re-focus or re-select the pane.
  - New `public enum SettingsOpenSource { Popover, Menu, Dock, Link, Launch }`. The same line,
    `settings-open from=<name>`, goes to `app.log` once per opening. `Dock` is the app launched again from Start or
    Explorer (`Program.ActivationRequested`).
- **Outside the files listed:** `App.xaml.cs` passes the source. `ShowSettings(page)` became `ShowSettings(page, from)`,
  and each caller adds one argument. Nothing else there changed. `TrayIcon.cs`, `TrayMenu.cs` and `PopoverWindow.cs`
  needed no change.

## 2. Several files in Transcribe file

- **The pickers already allowed several files and still do.** macOS uses `.fileImporter(…, allowsMultipleSelection:
  true)`, Windows `PickMultipleFilesAsync`.
- **A drop of several files already queued them all**, on both platforms. macOS's `dropDestination(for: URL.self)` gets
  every URL, and Windows' `GetStorageItemsAsync` every item. All of them go to the import sheet, and Transcribe queues
  each one as its own record.
- **The files left out are now counted.** Before, the files that aren't audio or video were dropped silently, and the
  app had no "not supported" message for a drop. The import sheet or dialog now says it once, in orange caption text,
  under the file list and above the estimate: "1 file skipped: not audio or video" or "{0} files skipped: not audio or
  video".
  - These are two new keys in `i18n/strings.json`, with all seven translations. `TranslationsJSON.swift` was
    regenerated by `check.py`.
  - macOS: `FileTranscriber.offer` counts the non-media files into `@Published private(set) var skipped`, which resets
    whenever `offered` empties. History's drop now hands every URL to `offer`, not only the media.
  - Windows: `OfferFiles` counts them before it filters.
  - Folders are not counted on either platform, because a Windows drop already left them out.
  - A drop with no media in it is still refused as before, with no sheet.
  - An `app.log` line `files offered N, skipped M` is written for a drop of more than one file, with no names.
- **No "2 of 5" count.** The queue has no aggregate "Transcribing file…" line. Every file is its own History row, with
  its own state ("Waiting…", "Reading the file… 40%", "Transcribing 3/12 segments", "Cleaning up…") and its own bar. So
  the order's condition for a "2 of 5" string isn't met, and none was added.

## Risks for the CI build

- **macOS:**
  - The new `from:` parameter has a default, so `UISnapshots`' calls are unaffected.
  - `editor.delegate is NSSearchField` is an existential cast check.
  - `DispatchQueue.main.async` from the `@MainActor` app delegate follows the pattern the file already uses.
- **Windows:** `SettingsOpenSource` is declared in `OpenTypeless.UI`, which `App.xaml.cs` already imports. The other
  calls (`Win32.GetForegroundWindow`, `AppLog.Info`, `Palette.Brush(Tint.Orange)`) are used elsewhere in the same
  files.

## What only a person on a Mac can confirm

- **The flicker is gone.** Open Settings from the panel in Dark mode, on macOS 26, both with the window closed and with
  it behind another app. Then `app.log` should show one `settings-open from=popover` per open.
- **The search field is unfocused after opening**, and ⌘F still focuses it.
- **The panel still fades in, and still fades out** on a click outside it.
- **If the flicker remains**, the next suspect is the sidebar's `@ObservedObject var settings: AppSettings`, which
  redraws on any settings change. Nothing in this path writes a setting, though, so it would need a trace.
