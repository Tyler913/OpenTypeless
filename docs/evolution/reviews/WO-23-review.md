# WO-23 review: the menu bar and tray

**Verdict: ACCEPT.** Reviewed at `cf95c69` against `origin/main` `d182b7b` (2.12.0), from the code and CI
48892889535's pictures. Nothing is must-fix and nothing is should-fix. A few small items are listed under Nice.

## Acceptance, item by item

| # | Item | Result | Evidence |
|---|---|---|---|
| 1 | Secondary click opens a native menu with the same commands | **Done** | macOS: the status item's right-click and ⌃-click set `statusItem.menu = commandMenu()`, call `performClick(nil)`, then clear it, so a primary click still opens the panel. Windows: `TrayMenu` is a WinUI `MenuFlyout` on a 1×1 tool-window host. `WM_CONTEXTMENU` is split from `NIN_SELECT` / `NIN_KEYSELECT`, so Shift+F10 and the Menu key work too. The commands are the same on both platforms (paste last, history, settings, quit), with the same strings. |
| 2 | Processing icon is the mark with a ring | **Done** | Both draw a ring of radius 0.41 and width 0.11 around the mark, with the caret at 0.56. `ellipsis.circle` is gone. |
| 3 | Panel is shorter with data; Recent rows on one line | **Done** | `popover-*` with data: macOS 718 → 545 px, Windows 610 → 390 px. Light panels without data grew by 4 px (macOS) and 2 px (Windows). |
| 4 | Windows flyout rises; refresh is coalesced | **Done** | A Composition rise of 16 DIP over 250 ms, with the fade at 83 ms, held under reduced motion. Refreshes are coalesced at 100 ms and skipped when `RenderKey()` is unchanged. |
| 5 | StallWatch: longest reading 60 s, and no false stall after sleep | **Done** | `longestReading` and `LongestReading` are both 60 s. Windows pauses and resumes on `PBT_APMSUSPEND` / `PBT_APMRESUMEAUTOMATIC`, with a generation counter so a stale timer can't fire. |
| 6 | Paste-last closures are labelled | **Done** | `shouldPaste:` at `SessionController.swift:1281` and `:1819`. The labels are the only change in the frozen file's range, and they change no behaviour. |

## Must-fix

None. The HUD is not touched: every `hud-*.png` is pixel-identical to `pr-87`'s.

## Should-fix

None.

## Nice

- **The redraw check misses same-length edits.** `RenderKey` (`PopoverWindow.cs:216-219`) keys each record on its id
  and text length. An edit that keeps the length the same (redo, a style rewrite) doesn't redraw that row. Use a hash
  of the text, or a revision counter.
- **Check that Exit still quits.** `TrayMenu`'s host cancels `Closing` (`TrayMenu.cs:143-146`). Confirm on a device
  that Exit and a sign-out still end the process. CI can't show this.
- **macOS has no sleep pause.** macOS `StallWatch` relies only on the 60 s cap, while Windows pauses on suspend.
  Observing `NSWorkspace.willSleepNotification` and `didWakeNotification` would give parity.
- **The keycap gap shrank.** In "Hold [Right Alt] and speak", the gap after the keycap went from 6 to 4 on Windows
  (`PopoverWindow.cs:398`, `Spacing = Space.XS`) and from 5 to 4 on macOS (`MenuPopover.swift:69`). It now reads
  cramped. `Space.s` (8) would keep the old look on the grid.
- **Long time stamps crowd the row.** "Yesterday 9:04 PM" takes about 30 % of a Recent row
  (`MenuPopover.swift:349`, `PopoverWindow.cs:676`). Show the time alone for yesterday, under a "Yesterday" group, or
  use a short relative form.

## By the pictures (CI 48892889535)

- **`macos/en-light-used/popover-en.png`, `windows/en-light-used/popover-en.png`.** Recent rows are one line each:
  the text, then a quiet stamp on the right. The panel is 545 px on macOS (was 718) and 390 px on Windows (was 610).
  Nothing is clipped.
- **`*/de-dark/popover-de.png`, `*/zh-light/popover-zh.png`.** Long German and Chinese rows end in a clean ellipsis,
  and the stamps stay right-aligned.
- **`macos/en-dark/popover-en.png`.** The processing state reads well in dark mode.
- **`*/en-dark-live/popover-live.png`.** The live capture matches the offscreen one.
- **Not visible in any picture.** The new right-click menus, the processing ring in the menu bar and tray, and the
  Windows rise animation. The scores take these from the code alone, which is why E5 moves by only half a point.
