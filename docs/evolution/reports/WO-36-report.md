# WO-36 report: the macOS sidebar flicker when Settings opens from the menu-bar panel

*Worker, 2026-12-14. Branch `claude/wo-36-flicker`, from `main` at 2.14.1 (`c1e01be`). macOS only: Windows has no such
bug and no shared code changed. No Swift toolchain here, so nothing was built; CI is the first build. `i18n/check.py`,
`test_design_tokens.py` and the `scripts/ci` unit tests (99, five of them new) pass.*

## 1. Every path from the panel to the window, and the candidates

The click: `MenuPopover.swift:210` (Settings row) calls `openSettings(nil)` → `AppDelegate.openSettingsFromPopover`
(2.14.1 `AppDelegate.swift:263-266`): `popover.closeAtOnce()` (`StatusPopover.swift:63`, `animates = false`, `close()`),
then on the next run-loop turn `SettingsWindowController.show(page:from: .popover)` (2.14.1 `SettingsWindow.swift:911-937`):

1. `opening` check and the `settings-open` log line (913).
2. `navigation.page` written only if different (916); `isWindowOpen` false→true on a reopen (917). `SettingsNavigation` is
   an `ObservableObject`; the sidebar observes it whole (283), so a real change re-renders the sidebar.
3. `PermissionsMonitor.setWatching(true)` (918) → `refresh()`, which publishes only on a real change.
4. Window made once (`makeWindow`, `defer: false`, unified-compact toolbar, transparent title bar), reused afterwards.
5. A landing (931) only if a setup issue is on that page (none from the panel's Settings row; Fix only).
6. `updateTitle` (932) writes only when it differs.
7. `NSApp.activate(ignoringOtherApps:)` (933), then at once `makeKeyAndOrderFront` (935), then
   `keepSearchFieldUnfocused` (936).
8. Policy: the app is `.accessory` for its whole life (`main.swift:51`); nothing switches to `.regular` (only the CI
   snapshots do, `UISnapshots.swift` `prepareLiveApp`). So there is no `.accessory ↔ .regular` change on this path.
9. After the window is key: Home's Try-it field takes the focus when `controlActiveState` becomes `.key`
   (`HomePage.swift:290-297`); `didBecomeActiveNotification` → `PermissionsMonitor.refresh()` (`Permissions.swift:70`).
10. Every SwiftUI update of the sidebar that reaches the header row calls `SystemSelectionHidden.updateNSView` (476) →
    `Probe.apply()` (494): `DispatchQueue.main.async` → clear backgrounds (499), and if the highlight style isn't
    `.none`: log `sidebar-highlight reset`, `table.style = table.effectiveStyle` if automatic (505),
    `selectionHighlightStyle = .none` (506), `needsDisplay`.

| # | Candidate | Evidence | Verdict |
|---|---|---|---|
| A | **The probe corrects one frame late, on every update.** SwiftUI writes `.sourceList` back as it updates the list; the probe writes `.none` on the next run-loop turn. Main-queue blocks run after the turn's display/commit observer, so each such update draws one frame in `.sourceList` and the next in `.none`. | 2.14.1 `SettingsWindow.swift:476, 494-509`. WO-17's own comment ("a new one re-applies the setting after SwiftUI's own update of the table", the probe was keyed on `page`) shows the reset was seen when the selection changed. Round 8 (`8e87d70`) assumed resets on every update and added the log line for them. | **Believed: the main cause.** |
| A′ | Why a style flip is the *whole* sidebar, not just the selected row: a table allows vibrancy only in the source-list style, so every row's label and symbol switch between vibrant and plain drawing, and `.sourceList` also draws the system's selection slab under the app's soft fill. | AppKit's `NSView.allowsVibrancy` documentation names `NSTableView` in source-list style (from memory: I could not check it on a Mac). Round 8 cleared the backgrounds, which removed the near-black part but not the vibrancy flip, which fits "still flickers, maybe less". | Part of A. |
| B | **Window ordered front before the app is active.** `activate(ignoringOtherApps:)` is cooperative since macOS 14 and arrives a moment later; `makeKeyAndOrderFront` in the same turn puts the window up as a background window (grey traffic lights, the sidebar's inactive material), then it turns key. That is one look change, and with A each of its steps (ordered front, app active, window key, first responder chosen, Home's field focused) is an update of the list, i.e. a blink. Also `keepSearchFieldUnfocused` runs before the window is key, so it can't catch the search field AppKit focuses later. | 933-936; `HomePage.swift:290-297`. Only the panel path (and links, the Dock, the launch) start from an inactive app; ⌘, and ⌘1…8 don't. That matches "from the menu bar". | **Believed: the multiplier.** |
| C | Popover fade / key bounce (WO-28). | Already removed: the panel closes without animation before the open. | Not the cause now. |
| D | Equal-value publishes. | Guarded since WO-28 (916-917). `isWindowOpen` false→true on a reopen is a real change: one update. | Minor; one more update for A. |
| E | `@ObservedObject settings` / `permissions` in the sidebar (284-285). | Nothing on this path writes a setting; permissions publish only on change. | Not seen on this path. |
| F | Title bar / toolbar / appearance changes. | `updateTitle` writes only on change; nothing changes appearance, material or toolbar on open. | No. |
| G | `.id(settings.appLanguage)` on the List (351). | Only a language change rebuilds the table. | No. |

**How sure: about 65 % that A (made frequent by B) is the flicker.** The mechanism is certain in the code (a correction
one run-loop turn after the change always lets one frame through); what I can't prove without a Mac is that SwiftUI
writes the style back on *each* update rather than only on selection changes. The CI burst below records it: the
`resets` column of `states.csv` counts every time the highlight came back.

## 2. The fix (macOS)

`macos/Sources/OpenTypeless/SettingsWindow.swift`:

- **`SystemSelectionHidden.Probe`** no longer mutates anything per update. It only finds the table once (on the next turn,
  with up to ten retries 50 ms apart if the row isn't in the table yet) and hands it to **`SidebarHighlightGuard`**.
- **`SidebarHighlightGuard`** (new, file-private, one per table): on setup it clears the backgrounds, pins the style
  (`.automatic` → `effectiveStyle`, as before) and sets the highlight to `.none` (the same end state as 2.14.1, so the
  sidebar looks the same). Then it observes `selectionHighlightStyle` and `style` with KVO and puts them back **in the
  same call that changed them**, before anything is drawn (a re-entrancy flag stops it answering its own writes). Kept
  apart from the probe, so the table stays guarded even if the header row leaves it. `app.log`:
  `sidebar-highlight reset (held) N` (the first 20, then one in 100).
- **`SettingsWindowController.show`**: when the app isn't active, it asks for activation and orders the window front
  when `didBecomeActiveNotification` arrives (or after `activationWait`, 0.25 s, if it never does), so the window's first
  frame is already the key window's and the search-field check runs on a key window. `app.log`:
  `settings-front active after N ms` or `settings-front without activation after N ms`. When the app is already active,
  nothing changed.
- **`showFromPopover(_:closing:)`**: the panel's path (close at once, open next turn), moved here from `AppDelegate` so the
  app and the CI burst call the same code. `AppDelegate.openSettingsFromPopover` now just calls it.
- **`SettingsOpenTrace`**: the reset counter and the sidebar table for the burst, and the before/after switch:
  `OPENTYPELESS_SETTINGS_OPEN=legacy` restores 2.14.1's probe and window order exactly (CI's `-legacy` run only).

Kept: the List and its selection binding, so arrow keys, type-select, Full Keyboard Access and VoiceOver's "selected"
are the system's as before; the app's soft selection and ink; the look in every off-screen picture (the end state of the
table is the same as 2.14.1's).

Windows: unchanged (no shared code was touched; the tray path was already single-step and has no such bug).

## 3. Seeing it in CI: the burst

- **App side** (`macos/Sources/OpenTypeless/FlickerBurst.swift`, new; `UISnapshots.run` dispatches `--flicker` to it):
  the app stays `.accessory`, finishes launching, is made inactive (`NSApp.deactivate()`), shows the real `StatusPopover`
  under a real status item, then calls the panel's own `openSettings` closure (which calls `showFromPopover`, the same
  path as a click). A background thread captures the sidebar's rectangle of the settings window with
  `CGWindowListCreateImage` (as the existing live captures do, looked up with `dlsym`) about every 16 ms, from 0.25 s
  before the click to 1.5 s after, scaled to 220 px wide. The main thread pumps events in 4 ms slices and writes a
  `states.csv` row whenever the state changes: app active, window visible, key, first responder class, table highlight
  style, table style, highlight resets so far, panel shown. It opens twice: the window made, then closed and reopened.
  If capture isn't available it says so in `burst.log` and still writes the states.
- **Runner side** (`scripts/ci/run_snapshots.py --flicker`, `scripts/ci/flicker_report.py`, new): three app runs,
  `en-dark-flicker` (fix), `en-dark-flicker-legacy` (2.14.1), `en-light-flicker` (fix), seeded like the dark scenarios.
  For each frame: mean luminance, spread, and the mean per-pixel difference from the previous frame (at 64 px wide). A
  frame is a **swing** if that difference is ≥ 4 (0–255) or the mean moved ≥ 3; a **reversal** is a swing back the other
  way within 6 frames. More than 2 swings, or any reversal, is reported as "flicker suspected". It **never fails the
  run** (60 s limit per run; after a hang the rest are skipped).
- **Where the output lands:** the snapshots artifact, and so the `ci-screenshots` branch, folder `pr-<N>/macos/` for a
  pull request (or `main/macos/` after a push to main):
  - `flicker-en-dark-flicker.png`, `flicker-en-dark-flicker-legacy.png`, `flicker-en-light-flicker.png`: the strips
    (one row of up to 30 frames per row, time in ms under each, swings outlined in red, one block per open);
  - `<run>/flicker/`: `open<N>-<index>.png`, `open<N>-window.png` (the whole window at the end), `frames.csv`,
    `states.csv`, `analysis.csv` (each frame's measures and its state), `burst.log`, `app.log` (the app's own
    `settings-open`, `settings-front` and `sidebar-highlight reset` lines);
  - `summary.md` (and the job summary): a section "Sidebar flicker burst (report only)" with, per open, frames, fps,
    swings with their times, the verdict, and the state changes in order.
- `.github/workflows/macos.yml`: the arm64 run passes `--live --flicker`. A branch push alone doesn't run CI (only pull
  requests and main do), so the data comes with the next PR that includes this branch.

## 4. Risks for the CI build (symbols I was unsure of)

- `table.observe(\.selectionHighlightStyle)` and `table.observe(\.style)` on `NSTableView` (KVO keypaths on ObjC
  properties), with `MainActor.assumeIsolated` inside the handler (the pattern `Permissions.swift` and `EditWatcher.swift`
  use). If SwiftUI's table subclass ever set the ivar without the setter, KVO wouldn't fire; the burst's `resets` and
  `highlight` columns would show it.
- `static weak var` in a `@MainActor enum`; `NSApp.deactivate()`; `Thread(block:)`; `NSLock`; `DispatchSemaphore`;
  a `@convention(c)` function pointer captured by a `@unchecked Sendable` class used off the main thread
  (`CGWindowListCreateImage` from a background thread is assumed thread-safe).
- Runtime: the synchronous correction runs inside SwiftUI's own update of the table. Setting the highlight style there
  is only a property write on AppKit's side, but if it ever re-entered SwiftUI badly the burst's first run would crash
  (reported as "app exited with …", not a failed build) and the off-screen snapshots would show it too.

## 5. What only the owner can confirm, and what I'd ask

- Open Settings from the panel in Dark mode a few times, closed window and window behind another app. Expected: no
  blink; at most the window appearing.
- `app.log` after that: how many `sidebar-highlight reset (held)` lines per open (each one is a blink that 2.14.1 would
  have shown), and `settings-front active after N ms` (N should be small; `without activation` would mean macOS refused
  the activation).
- If it still flickers: the burst's `-legacy` vs fixed strips and `states.csv` say which state change lines up with the
  swings; the next step would be replacing the List's system selection altogether (custom rows with our own keyboard
  and VoiceOver handling), a bigger change I didn't make blind.
