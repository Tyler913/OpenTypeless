# WO-23 report: the menu bar and the tray

*Worker, 2026-12-11. Branch `claude/wo-23` from `claude/evolution-round-5` (`8d2030a`). Both platforms, in step.*

## What changed, where, why

### 1. A native menu on the secondary click

**macOS** (`AppDelegate.swift`, only inside `// MARK: - Status item + popover`).
- `togglePopover` reads `NSApp.currentEvent`: `.rightMouseUp`, or `.leftMouseUp` with `.control` held, closes the panel if
  it's open and calls `showCommandMenu(from:)`; a plain left click toggles the panel as before.
- `showCommandMenu` sets `statusItem.menu = commandMenu()`, calls `button.performClick(nil)` (which tracks the menu
  modally and returns when it closes) and sets `statusItem.menu = nil`, so the next left click still reaches the action.
- `commandMenu()` builds a fresh `NSMenu` each time (`autoenablesItems = false`): Settings, History, Scratchpad,
  `ShortcutAction.pasteLastDictation.title`, `ShortcutAction.undoLastInsertion.title`, a separator, Quit OpenTypeless; the
  panel's own `L(…)` titles, no new strings, no key equivalents. Paste last is enabled when `state == .idle &&
  !history.records.isEmpty`, Undo last when `state == .idle && lastInsertion != nil`, the panel's rules. Paste last calls
  `controller.pasteLastDictation(releasing: nil)`, which targets the app in front (a status item's menu doesn't take
  focus from it), like the panel's button.
- Dismissal is AppKit's: a click elsewhere or Esc ends tracking.

**Windows** (`UI/TrayIcon.cs`, `UI/TrayMenu.cs` (new), `App.xaml.cs`, `UI/PopoverWindow.cs`).
- `TrayIcon` raises `Clicked(rect)` for `NIN_SELECT` / `NIN_KEYSELECT` only, and a new `ContextMenuRequested(POINT)` for
  `WM_CONTEXTMENU` (right click, Shift+F10, the Menu key), the point read from `wParam` as `NOTIFYICON_VERSION_4` gives it.
- `TrayMenu.Show(point)`: reads the paste target with the shared `PopoverWindow.WindowBeforeTray()` (the rule
  `PopoverWindow.Open` used for `_windowBefore`, now one static helper both call), moves its host to the point (1 × 1
  physical px), shows and activates it, brings it to the front (`ForegroundHelper.Bring` → `SetForegroundWindow`), then
  `MenuFlyout.ShowAt(root, FlyoutShowOptions { Position = (0,0), Placement, ShowMode = Standard })` with
  `ShouldConstrainToRootBounds = false`, so the flyout is a windowed popup outside the host. Placement is away from the
  taskbar (`TopEdgeAlignedRight` from a bottom one, `BottomEdgeAlignedRight` top, `RightEdgeAlignedBottom` left,
  `LeftEdgeAlignedBottom` right). The first time, `ShowAt` waits a low-priority dispatcher turn until the host's content
  is loaded.
- The host: a WinUI `Window` made once, `MakeFloating` then no border and no title bar, `WS_EX_TOOLWINDOW`, a transparent
  `Grid` as content; Alt+F4 only hides it. It's hidden when the flyout closes or an item is clicked. Dismissal: the
  flyout's own light dismiss, plus, when the host is deactivated and the window now in front belongs to another process,
  `flyout.Hide()` (the flyout's own popup taking the activation doesn't count).
- Items: the panel's titles (`L("设置", "Settings")`, …, `ShortcutAction.X.Title()`), Paste last and Undo last enabled under
  `PopoverWindow.Footer`'s rules; Paste last and Undo last give the front back to the window that had it
  (`SetForegroundWindow`, allowed since the host is in front) before calling the controller, Paste last with that window
  as its target. No `KeyboardAccelerator`s.
- `App.xaml.cs` wires `ContextMenuRequested` beside `Clicked`: the panel is dismissed, then the menu shown.
- I didn't need the `TrackPopupMenuEx` fallback: nothing here could test the WinUI host's focus and dismissal, so it's
  the first compile/behaviour risk below. If CI or a person finds it misbehaving, the fallback is a contained change
  to `TrayMenu.Show`.

### 2. One line per Recent row

- **macOS** `RecentRow`: the text `.lineLimit(1)`, `.truncationMode(.tail)`, `body`; the time (`date.shortStamp`) trailing
  in `caption`, secondary, `numeric: true` (monospaced digits); under the pointer, and once copied, the time gives way to
  the copy glyph / the check in the same trailing slot (a `ZStack`, `.fixedSize()`), so the hover fill and the click are
  unchanged and no space is reserved for a hidden glyph. Padding `Space.s` / `Space.xs`, `minHeight: 28` (≤ 30 pt).
  `.help(…)` and `.accessibilityLabel(…)` on the row's button carry `RecentRow.detail(of:)`: the text (first 300
  characters, "…" past that), then the date (`.abbreviated` + `.shortened`), the length and the app profile when one
  applied (records keep no app name; the profile is the app-related field they keep).
- **Windows** `RecentRow`: one `TextBlock` with `CharacterEllipsis`, `Body`; the time (`Formatting.ShortStamp`) trailing
  in `Caption`, secondary, with the copy glyph in the same cell, swapping opacity as on macOS. Padding `(S, XS, S, XS)` →
  about 28 DIP (≤ 32). Tooltip and `AutomationProperties.Name` carry `Detail(record)` (same content, date as `"g"` in
  `Formatting.DateCulture`). Tabular figures: not set explicitly; Segoe UI's digits are tabular by default, and I found
  no existing use of `Typography.NumeralAlignment` in the repo to copy safely.
- Both files carry `design-spacing: strict`. Spacing changes (old → new):

| File | Where | Old | New |
|---|---|---|---|
| `MenuPopover.swift` | status idle line `HStack` | `spacing: 5` | `Space.xs` |
| | status module | `.padding(10)` | `Space.m` |
| | spend module `VStack` | `spacing: 6` | `Space.s` |
| | spend module | `.padding(.vertical, 9)` | `Space.s` |
| | Recent `VStack` | `spacing: 6` | `Space.xs` |
| | `RecentRow` `HStack` | `spacing: 10` | `Space.s` |
| | `RecentRow` text `VStack` | `spacing: 3` | removed (one line) |
| | `RecentRow` glyph | `.padding(.top, 2)` | removed (centred) |
| | `RecentRow` | `.padding(.vertical, 7)` | `Space.xs` (+ `minHeight: 28`) |
| | `MenuRow` `HStack` | `spacing: 10` | `Space.s` |
| | `MenuRow` | `.padding(.horizontal, 6)` | `Space.s` (lines up with the Recent rows) |
| `PopoverWindow.cs` | header grid | `ColumnSpacing = 10` | `Space.S` |
| | pill | `Thickness(Space.S, 2, Space.S, 3)` | `(Space.S, 2, Space.S, 2)` |
| | pill `StackPanel` | `Spacing = 5` | `Space.XS` |
| | status idle line | `Spacing = 6` | `Space.XS` |
| | spend panel | `Spacing = 6`, `Thickness(Space.M, 10, Space.M, 10)` | `Space.S`, `(Space.M, Space.S, Space.M, Space.S)` |
| | Recent stack | `Spacing = 6` | `Space.XS` |
| | `RecentRow` grid | `ColumnSpacing = 10` | `Space.S` |
| | `RecentRow` text stack | `Spacing = 3` | removed |
| | `RecentRow` icon | `Margin = (0, 3, 0, 0)` | removed (centred) |
| | `RecentRow` button | `Thickness(Space.S, 7, Space.S, 7)` | `(Space.S, Space.XS, Space.S, Space.XS)` |
| | footer `Subtle` style | `Thickness(10, 7, 10, 7)` | `(Space.M, Space.S, Space.M, Space.S)` |

  Left as they are (allowed by WO-24's rule): `spacing: 1` between rows, `0`, `BorderThickness` 1. Not spacing: the
  `MarginDips = 12` constant (the window's distance from the taskbar), widths, heights, radii. I checked both files
  with a local stand-in for WO-24's lint (the patterns its order lists): no hits.

### 3. The mark in every state

- **Windows** `TrayGlyphs.Ink`, processing: `ring ? 1 : Mark(u, v, 0.56)` with `ring = |d − 0.41| ≤ 0.055`: the old ring
  with the recording disc's mark inside instead of three dots (the two don't touch: the mark reaches 0.26 of the icon
  from the centre, the ring starts at 0.355). Follows the taskbar's light/dark as before.
- **macOS** `Logo.menuBarImage(state:)` (new, in `enum Logo`): idle and recording drawn exactly as before; processing
  strokes a circle of radius `0.41 × side`, line width `0.11 × side`, and draws the mark (bars at 50 %, caret solid) with
  its caret `0.56 × side` tall, at the 18 pt side. `isTemplate = true`, accessibility description "OpenTypeless" as now.
  `menuBarImage(recording:)` stays and forwards to it (`UISnapshots.swift:167`). `updateStatusIcon` uses
  `menuBarImage(state:)`; `ellipsis.circle` is gone.

### 4. The Windows flyout rises and stops rebuilding

- `Enter()` after `Show`/`Activate`: on `ElementCompositionPreview.GetElementVisual(_root)` (Translation enabled once in
  the constructor), a `Vector3KeyFrameAnimation` on `"Translation"` from 16 px toward the taskbar's edge (the edge
  `Place()` now records: +y bottom, −y top, −x left, +x right) to 0, 250 ms, `CubicBezier((0,0),(0,1))`; and `"Opacity"`
  0 → 1 linear over 83 ms. Skipped under `Motion.Reduced`, when `SnapshotState != null` and when
  `Program.SnapshotDirectory != null`. `Dismiss` stays instant.
- Refreshes: `RefreshIfOpen` (marshalled to the UI thread if needed) starts a one-shot 100 ms `DispatcherQueueTimer`
  unless it's already running; its tick calls `Render(force: false)`, which rebuilds only when `RenderKey()` changed.
  The key: state, record count, the newest record's id and status, the shown five records' ids and text lengths (so a
  transcript arriving in the same record still redraws), `LastInsertion != null`, `ActualTheme`, the resolved language,
  the setup issues' texts, the updater's phase / pending / version, the on-device model's state type, today's and this
  month's figures, and the row showing its check. `Open` forces a render; a row's copy click renders at once (it's the
  answer to the click). Each real rebuild logs `popover: render N` at debug level.

### 5. Reliability tails

- `StallWatch.swift`: `static let longestReading: TimeInterval = 60`; a reading over it is dropped.
- `Services/StallWatch.cs`: `public static readonly TimeSpan LongestReading = TimeSpan.FromSeconds(60)`, dropped the same
  way; new `Pause()` / `Resume()` (resume restarts after the usual 3 s; a generation counter ignores a ping sent before
  the pause that runs after the resume); `Stop()` clears the pause so a quit can't be resumed. `TrayIcon` raises
  `Suspending` on `PBT_APMSUSPEND` and `Resumed` on `PBT_APMRESUMEAUTOMATIC` (beside the existing Locked/Unlocked), and
  `App.xaml.cs` wires them to `StallWatch.Shared.Pause` / `Resume`.
- `SessionController.swift` `:1281` and `:1819` only: `TextInserter.insert(text, restoreClipboard: …, shouldPaste: { … })`.
  No signature change: `TextInserter.swift` untouched.

### 6. DESIGN.md

The menu-bar panel bullet (one-line rows, the secondary-click menu on both, the three status icons, the flyout's rise
and the coalesced, keyed refresh) and the §Diagnostics **Stalls** paragraph (60 s, the pause across sleep on Windows).
Each edit inside its own line; no neighbour reflowed.

## Files

`macos/Sources/OpenTypeless/{AppDelegate (status-item block only), DesignSystem (enum Logo only), MenuPopover, StallWatch,
SessionController (two calls only)}.swift`; `windows/src/OpenTypeless/{App.xaml.cs, Services/StallWatch.cs,
UI/PopoverWindow.cs, UI/TrayIcon.cs, UI/TrayMenu.cs (new)}`; `docs/DESIGN.md`; this report. No new strings, so
`i18n/strings.json` is untouched. No prompt file touched.

## How tested

- `python3 i18n/check.py`: 755 strings, 0 problems.
- `python3 scripts/ci/test_design_tokens.py`: 19 tests OK (`TrayMenu.cs` is marked `design-tokens: strict` and has no
  raw font size).
- `(cd scripts/ci && python3 -m unittest discover -p 'test_*.py')`: 69 tests OK.
- A local stand-in for WO-24's spacing lint over `MenuPopover.swift`, `PopoverWindow.cs`, `TrayMenu.cs`: no hits.
- No Swift or .NET toolchain here: every API checked against the repo's own usage or the SDKs (macOS 26 / Swift 6
  tools in language mode 5; Windows App SDK 1.8). The app was not run.

## Expected effect

E5 7.0 → 7.75 (the secondary-click menu on both; five Recent rows ≈ 145 pt instead of ≈ 250, so the panel is about
100 pt shorter; the flyout rises like Windows' own and doesn't rebuild for nothing). E1 6.75 → 7.0 (the mark in all
three status-icon states). I3 8.5 → 8.75 (no false stall after sleep; keyed, coalesced refresh; labelled closures).

## Compile risks

**macOS**
1. `NSApp.currentEvent` inside the `@objc` action: `NSApp` is `NSApplication!`, `currentEvent` is `NSEvent?`, read on
   the main actor (`AppDelegate` is `@MainActor`). Low.
2. `statusItem.menu = …; button.performClick(nil); statusItem.menu = nil`: `NSStatusItem.menu` is settable,
   `NSStatusBarButton` inherits `performClick(_:)` from `NSControl`. Low. Behaviour risk: Control-click may already be
   turned into a right click by AppKit; both are handled.
3. A nested `func add(…)` inside `commandMenu()` capturing `menu` and `self`, with `#selector(menuX)` on `@objc private`
   methods. Low.
4. `Logo.menuBarImage(state: SessionController.State)`: the typealias for `DictationSession.Phase` (public, `Sendable`,
   three cases) captured by `NSImage`'s drawing handler; the switch is exhaustive. `private static let processingRing`
   is a tuple of `CGFloat`. Low.
5. `MenuPopover.swift`: `let glyph = …` inside a `ViewBuilder` `body`; `.frame(maxWidth:minHeight:alignment:)` in
   SwiftUI's parameter order; `.help(String)` and `.accessibilityLabel(Text)` on the `Button`. Low.

**Windows**
1. **The `MenuFlyout` host** (highest): `new Window { Title, Content }`, `SetBorderAndTitleBar(false, false)`,
   `AppWindow.MoveAndResize(1 × 1)`, then `flyout.ShowAt(_root, new FlyoutShowOptions { Position, Placement, ShowMode })`
   with `ShouldConstrainToRootBounds = false` (`FlyoutBase`, Windows App SDK 1.0+). Compiles on documented APIs;
   behaviour (the windowed popup's placement near a screen edge, light dismiss after `SetForegroundWindow`, the popup
   taking activation from the host) can only be confirmed on a machine. `FrameworkElement.IsLoaded` and `XamlRoot` in a
   property pattern.
2. **The Composition entrance on a `DesktopAcrylicBackdrop` window**: `ElementCompositionPreview.SetIsTranslationEnabled`,
   `CreateVector3KeyFrameAnimation`, `StartAnimation("Translation")` and `"Opacity"` on the root `Grid`'s handout
   visual; the backdrop is window-level and stays still. `Vector2`/`Vector3` from `System.Numerics` (already imported).
3. **The debounce timer's thread**: `DispatcherQueue.CreateTimer()` on the window's (UI) queue, so `Tick` runs on the UI
   thread; `RefreshIfOpen` checks `DispatcherQueue.HasThreadAccess` and re-enqueues itself otherwise.
   `DispatcherQueueTimer.IsRunning` is used to coalesce. No existing use of `HasThreadAccess` in the repo to copy.
4. `string.Join("\u001F", params object?[])` with mixed types (enums, bools, ints, strings) in `RenderKey`. Low.
5. `TrayIcon`: `(short)(wParam & 0xFFFF)` from `nint` into `POINT`'s `int` fields. Low.
6. `StallWatch.Pause` / `Resume` as method groups for `Action` events in `App.xaml.cs`. Low.
