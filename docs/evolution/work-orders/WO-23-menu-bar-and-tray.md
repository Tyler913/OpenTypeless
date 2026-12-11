# WO-23: The menu bar and the tray: a native menu, a calmer panel, the mark in every state

*Judge, 2026-12-11. Round 5 (in parallel with WO-22 and WO-24). Main dimensions: E5 Menu-bar panel / tray flyout (7.0 at
the round-4 final), E1 Brand & visual identity (6.75), I3 Performance & reliability (8.5). One Worker, both platforms.
Research: `../research/reference-apps-round4.md`, Top 10 items 3, 4, 6 and 10; `../reviews/WO-21-review.md` notes 2 and 4.*

## Why

1. **A right-click opens the same panel as a left-click.** macOS sends both clicks to `togglePopover`
   (`AppDelegate.swift:228`); Windows treats `NIN_SELECT`, `NIN_KEYSELECT` and `WM_CONTEXTMENU` alike
   (`TrayIcon.cs:130`). Every well-made utility in the scout's study (Bartender, Ice, iStat Menus, CleanShot, PowerToys,
   EarTrumpet, Windows' own volume and network icons) gives the secondary click a **native menu** of its commands, and
   people on both systems right-click a tray icon expecting one.
2. **The panel's Recent rows are two lines of text plus a caption each** (`MenuPopover.swift:317-345`,
   `PopoverWindow.cs:528`), so three of them fill half the panel. A menu-bar panel is glanced at; macOS' own Clipboard
   history in Raycast, Maccy and Paste all show one line per item with the detail on hover.
3. **The processing icon isn't ours.** macOS shows the system's `ellipsis.circle` (`AppDelegate.swift:253`); Windows
   draws a ring with three dots (`TrayGlyphs.Ink`). Idle and recording both show the mark; the state in between drops it,
   right when people look at the menu bar to see if their words are coming.
4. **The Windows flyout appears with no motion** and **rebuilds its whole tree on every event** while open
   (`PopoverWindow.cs:145`: state, insertion, history and theme changes each rebuild). Windows 11's own flyouts (volume,
   network, the clock) rise from the taskbar.
5. **StallWatch can log a false stall of minutes after sleep on Windows** (WO-21 review, note 2), and the paste-last
   trailing closures still bind to `shouldPaste` by position (note 4).

## What "done" looks like

### 1. A native menu on the secondary click

- Its items are the panel's commands, in the panel's order and with the panel's titles, so no new strings: **Settings**,
  **History**, **Scratchpad**, **Paste last dictation**, **Undo last dictation**, a separator, **Quit OpenTypeless**. Paste
  last and Undo last are disabled under exactly the panel's rules (`MenuPopover.swift` `pasteLastButton` /
  `undoLastButton`; `PopoverWindow.Footer`). No key equivalents: the shortcuts are global and shown in the panel.
- **macOS:** `togglePopover` reads `NSApp.currentEvent`: `.rightMouseUp`, or a left click with Control held, builds the
  menu (an `NSMenu` built fresh each time, so titles follow the language and the enabling follows the state), sets it as
  `statusItem.menu`, calls `button.performClick(nil)`, and sets `statusItem.menu = nil` again, the documented way to show
  a status item's menu from an action. A plain left click toggles the panel as now. If the panel is open, a right-click
  closes it first.
- **Windows:** `TrayIcon` raises a new `ContextMenuRequested(point)` for `WM_CONTEXTMENU` (right-click, Shift+F10 and the
  Menu key on a focused icon), and `Clicked` for `NIN_SELECT` / `NIN_KEYSELECT` only. A new `UI/TrayMenu.cs` shows a
  WinUI `MenuFlyout` (Fluent look, theme, Narrator) at the point from a small, transparent, tool-window host that is
  brought to the front first (`SetForegroundWindow`, so the menu closes when the user clicks elsewhere) and hidden when
  the flyout closes. Paste last targets the window that was in front before the click: the rule `PopoverWindow.Open`
  uses for `_windowBefore` becomes one static helper both call. If the WinUI host can't be made to behave (focus,
  dismissal), fall back to `TrackPopupMenuEx` with a reason in the report, not silently.
- `App.xaml.cs` wires `ContextMenuRequested` beside `Clicked` (`:73`).

### 2. One line per Recent row

- Each row: the dictation's text on **one line**, truncated at the end, `body`; the time at the trailing edge in
  `caption`, secondary, tabular figures; no second line. The full text (up to its first 300 characters), the date, the
  app and the length go into the tooltip and the accessibility label / `AutomationProperties.Name`. Row height at most
  30 pt on macOS and 32 DIP on Windows; the hover fill and the click (copy) unchanged.
- The panel's spacing on the 4-pt grid (`Space.*` / `Space.*` tokens; the literals 7, 9, 10 and the like go) and both
  files carry the marker `design-spacing: strict` that WO-24's lint reads. WO-24 adds the lint; this order only has to
  leave the two files clean under its rule (padding and spacing literals 0, 1, 2, a multiple of 4 or a `Space` token, or a
  `spacing-exempt: <reason>` comment on the line).

### 3. The mark in every state

- **Processing = the idle mark inside a thin ring**, the same drawing on both: the Windows ring's geometry (radius 0.41
  of the icon, stroke 0.055 on each side) with `Mark(0.56)` inside instead of the three dots. macOS: a template image
  built by `Logo` with the same proportions (`Logo.menuBarImage(state:)` or a new `Logo.menuBarProcessingImage()`), at
  the status bar's size, `isTemplate = true`. Keep `Logo.menuBarImage(recording:)` working: `UISnapshots.swift:167`
  calls it.
- The accessibility description of the status item / the tray tooltip says the state as now.

### 4. The Windows flyout rises and stops rebuilding

- On open, the content (not the window: `AppWindow` moves are not animated) rises **16 px** from the taskbar's edge
  (down from a top taskbar) with a fade: 250 ms, decelerate (`Motion.Standard`'s curve), opacity over the first 83 ms, by
  Composition on the root visual, as Windows 11's flyouts do. Dismiss is instant. Nothing under `Motion.Reduced`, and
  nothing when the snapshots draw it.
- Refreshes while open are **coalesced** (one rebuild at most every 100 ms through a `DispatcherQueueTimer`) and
  **skipped** when a render key (state, the newest record's id, the record count, `LastInsertion`, the theme, the
  language, the warnings) is unchanged; a debug-level `popover: render` line in `app.log` counts real rebuilds.

### 5. Reliability tails

- **StallWatch and sleep:** on both platforms a reading over **60 s** is dropped, not logged as a stall (the main thread
  was asleep, not stuck); on Windows StallWatch also pauses on `PBT_APMSUSPEND` and resumes on `PBT_APMRESUMEAUTOMATIC`
  (the events `TrayIcon` already receives, `:153-154`), wired in `App.xaml.cs`. A unit-free check: the 60 s limit is a
  named constant in both files, equal.
- **Label the paste-last closures**: `TextInserter.insert(…, shouldPaste: { … })` at `SessionController.swift:1281` and
  `:1819` (outside PR #85's lines 150–900), so a future parameter reorder can't silently bind them to another closure.
  Nothing else in `SessionController.swift`.

### 6. DESIGN.md

The **menu-bar panel** bullet (the secondary-click menu, one-line Recent rows, the flyout's rise) and the **Stalls**
paragraph in §Diagnostics (readings over 60 s dropped; paused across sleep on Windows). Nothing else.

## Files owned

- macOS: `AppDelegate.swift` (**only** inside `// MARK: - Status item + popover`); `MenuPopover.swift`;
  `DesignSystem.swift` (**only** `enum Logo`); `StallWatch.swift`; `SessionController.swift` (**only** the two calls at
  `:1281` and `:1819`); `TextInserter.swift` (only if the label needs a signature change; say so).
- Windows: `UI/TrayIcon.cs`; `UI/PopoverWindow.cs`; `UI/TrayMenu.cs` (new); `App.xaml.cs`; `Services/StallWatch.cs`.
- `docs/DESIGN.md` (the panel bullet and the Stalls paragraph); `i18n/strings.json` (append, if any string is new).
- **Not**: `AppDelegate.swift`'s main menu and launch code (WO-22); `DesignSystem.swift` outside `enum Logo`
  (WO-22); `UI/DesignSystem.cs` (WO-22: if the menu needs a style, keep it in `TrayMenu.cs`); `UISnapshots.*` and
  `scripts/ci/*` (WO-22; the panel's existing pictures already cover this order); `HUD.swift`, `HudWindow.cs` (frozen);
  `SessionController.swift` lines 150–900 and `AudioRecorder` (PR #85); `App.xaml`.

## Plan

1. Start from `claude/evolution-round-5` as the orchestrator names it. Read this order, the scout's items 3, 4, 6 and 10,
   and WO-21's review notes 2 and 4.
2. macOS, then Windows. Commit after each platform.
3. Checks: `python3 i18n/check.py`; `python3 -m unittest discover -s scripts/ci -p 'test_*.py'`; `dotnet test
   windows/tests/TypelessCore.Tests` where .NET exists; the prompts' SHA-256 unchanged. **Never run the app or
   `build-app.sh`.**
4. Report: `docs/evolution/reports/WO-23-report.md`: how each menu is shown and dismissed, the processing icon's
   geometry on both, the render key's fields, every spacing change (old → new), and a **compile-risks** list per
   platform (at least: `NSApp.currentEvent` inside the action; `statusItem.menu` + `performClick`; a `MenuFlyout` in a
   host window with `ShowAt(null, point)`; the Composition entrance on a `DesktopAcrylicBackdrop` window; the debounce
   timer's thread).

## Acceptance

From code and checks:

1. Both builds green; all checks pass; no change outside the files and blocks above (`git diff --stat`, and the hunks
   in `AppDelegate.swift`, `DesignSystem.swift` and `SessionController.swift` inside their blocks and lines).
2. Right-click and Control-click (macOS) and `WM_CONTEXTMENU` (Windows) show the menu; a left click and
   `NIN_SELECT`/`NIN_KEYSELECT` still toggle the panel. The menu's titles are the panel's `L(…)` calls (no new strings),
   its enabling the panel's rules, its paste-last target the shared helper.
3. The processing icon is drawn by the app's own code on both, with the stated geometry; `ellipsis.circle` is gone.
4. Windows: the entrance is skipped under `Motion.Reduced` and in snapshots; refreshes are coalesced and keyed.
5. The 60 s constant on both; the suspend/resume wiring on Windows; both paste-last closures labelled `shouldPaste:`.
6. `MenuPopover.swift` and `PopoverWindow.cs` carry `design-spacing: strict` and have no off-grid padding or spacing
   literal (once WO-24 is merged its lint proves it; before that, the Judge reads them).

From CI's pictures (`ci-screenshots` branch, `pr-<n>/macos/…` and `pr-<n>/windows/…`):

7. `en-light-used/popover-en.png` on both platforms: the Recent rows one line each with the time at the trailing edge,
   aligned, nothing clipped, and the panel visibly shorter than in round 4's picture of the same name (`pr-87`).
8. `en-dark/popover-en.png`, `de-dark/popover-de.png`, `zh-light/popover-zh.png` on both: the German and Chinese rows
   truncate cleanly; the footer unchanged.
9. `en-light/popover-en-processing.png` and `en-dark/popover-en-processing.png` on both: the panel as before (the HUD and
   the panel's own state are unchanged). The tray / status icon itself isn't in a picture; the Judge reads its drawing
   code.

## Expected score moves

E5 7.0 → **7.75** (the secondary click every utility has, native on each platform; a panel half as tall; Windows' flyout
moves like Windows'). E1 6.75 → **7.0** (the mark in all three states of the menu-bar icon). I3 8.5 → **8.75** (no false
stalls after sleep; no needless rebuilds while the flyout is open; the closures labelled). Σ 1.5 × 0.75 + 3 × 0.25 + 3 ×
0.25 = **+2.625**.
