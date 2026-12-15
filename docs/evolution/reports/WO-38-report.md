# WO-38 report: window chrome and sidebar, menu-bar panel / tray flyout, Scratchpad (round 9 WO-B)

Branch `claude/wo-38`. Three commits: sidebar (36311c0), panel (8ed7cac), Scratchpad (c9659e3), then this report.
Everything below lands on macOS and Windows in the same structure, order and labels. No feature or setting was removed.

## What changed

### Settings window chrome and sidebar (§4.1)

| | macOS (`SettingsWindow.swift`) | Windows (`UI/SettingsWindow.xaml.cs`) |
|---|---|---|
| Page rows | `HueTile(page:, size: .sidebar)` (WO-37's cached image) + title in regular weight, 8 between; the setup dot (8, `Brand.warning`) at the end | `PageHue.Glyph` in `PageHue.Brush` (Home stays ink; High Contrast keeps the system colours) |
| Search results | the result page's hue tile | the same glyph and hue |
| Header | `AppTile` 28 + "OpenTypeless" in `title3`, 52 tall | unchanged (NavigationView header) |
| Footer | `SidebarStatusChip`: a capsule with a dot and `MetaChip.readyText(key:)` / Recording / Processing / `needsSetupText`; a click opens Home | the same chip as `Nav.PaneFooter` |
| Sizes | sidebar 232, window 1040 × 700, min 860 × 560, detail min 620 | 1040 × 700, min 860 × 560 |
| Dead title band | `SidebarToolbar`: a toolbar holding only `.sidebarTrackingSeparator`, and `allowsFullHeightLayout`, so the glass sidebar runs to the window's top | n/a |

Flicker: the chip's model (`SidebarStatus`) merges session state, settings and permissions, derives one `Kind` and
publishes only when the kind changes, so window activation and key changes never re-publish it. Windows caches the
chip's key the same way (`_statusKey`) and updates on `StateChanged` and the setup-issue refresh only. Activation code,
`SidebarHighlightGuard` and the sidebar probe are untouched.

### Menu-bar panel / tray flyout (§4.10)

Both (`MenuPopover.swift` + `StatusPopover.swift`; `UI/PopoverWindow.cs`), top to bottom:

1. Header, 40 tall: `AppTile` 22, name, the state pill, a **gear** that opens Settings (moved from the band).
   - Must-fix: processing's pill is now **neutral** (`Brand.selection` capsule, ink text, a 2 × 10 crimson caret). Recording keeps the amber `StatusPill`.
2. Hold card. Must-fix: its second line is **state-aware** and live (ticks 4 × a second while open):
   - idle: "Tap once for hands-free · Esc to cancel", plus "Today · 433 words · 1 min saved" (the Today row is gone);
   - recording: "0:07 · Release to finish · Esc to cancel" ("Tap {key} to finish" when hands-free);
   - processing: "Transcribing… · Esc to cancel", then "Cleaning up… · Esc to cancel".
3. Notices (unchanged).
4. Modes, 2 × 2 tiles 52 tall:
   - Translate ("→ English" / Off), Edit selection ("Fn + ⌃"), Live preview: a click toggles each;
   - Clean-up shows the strength and opens Off / Light / Standard / Polished.
   - An "on" tile sits on the soft selection with a filled glyph in its page hue.
5. Recent: 3 rows (was 5), unchanged otherwise.
6. Spend bar (unchanged).
7. Band, 32 × 32 icon buttons with tooltips (with shortcuts), the same on both. History, Scratchpad, Paste last and Undo sit together at the start, then Quit after a divider at the end. This is the **Windows footer must-fix**: clearer grouping, six unlabelled equal icons → four plus Quit. macOS gains the band in place of its row menu.

### Scratchpad (§4.12 + judge #12)

| | macOS (`ScratchpadWindow.swift`) | Windows (`UI/ScratchpadWindow.cs`) |
|---|---|---|
| Commands | `ScratchpadToolbar`: New note after the sidebar's tracking separator; Copy and Delete at the trailing edge, as bordered toolbar items (glass on 26). ⌘N kept through an undrawn SwiftUI button | a command row along the editor card's top: New note (Ctrl+N), "Edited …", Copy, Delete. The lone "+" row is gone |
| "Edited …" | the window's subtitle (title now visible: "Scratchpad") | in the command row |
| List | 240 wide, full height; Today / Earlier groups (caption semibold); rows 56 tall: title, then date + second-line preview in caption secondary; selection pill radius 8 (unchanged look) | 240; the same groups as disabled header items; rows 56 tall; soft selection in radius 8 |
| Editor | `Surface.card` background; 32 sides / 24 top (centred column, max 720); placeholder "Hold {key} to dictate" in an empty note | 32 / 24, the same column; `PlaceholderText` |

Kept: notes list, new, copy (with the macOS check feedback), delete + Undo, autosave, landing from "Save to Scratchpad".

## Where each setting lives now

No setting moved out of Settings.
- The panel's mode tiles are extra switches for settings that still live on their pages: Translate and Edit selection on Shortcut, Live preview on General, and Clean-up's strength on Vocabulary & Style.
- Settings itself moved from the panel's band to its header gear.
- The settings search index is untouched: no row titles changed.

## Edits outside the owned files (tiny, accessors only)

- `TypelessCore/ProcessingProgress.swift` / `.cs`: `isCleaningUp` / `IsCleaningUp` (`polishes && reached >= transcribedAt`).
- `SessionController.swift` (line ~116, outside 150–900) / `Session/SessionController.cs`: `isHandsFree` / `IsHandsFree`.
- `HUD.swift`: `ProcessingBar.isCleaningUp` (non-visual pass-through).
- `i18n/strings.json`: appended these keys at the end, and `TranslationsJSON.swift` was regenerated:
  - "Release to finish"
  - "Tap {0} to finish"
  - "Transcribing…"
  - "Earlier"
  - "Hold {0} to dictate"

File-private components, for the Judge to promote: `SidebarStatusChip`, `SidebarToolbar`, `SidebarStatus`,
`ProcessingPill`, `PanelModeTile(Face)`, `BandButton`, `PanelClock`, `ScratchpadToolbar`, `ScratchpadNSWindow`,
`ScratchpadDays`; Windows `ProcessingPill`, `ModeTile`, `BandCommand`, `GroupHeader`.

## Build risks (no toolchain here; CI is the first compile)

- **macOS toolbars.**
  - `NSToolbarDelegate` / `NSToolbarItemValidation` conformance on `@MainActor` classes (Swift 5 mode).
  - `.sidebarTrackingSeparator` plus `allowsFullHeightLayout` is meant to remove the dead band; check it in the CI pictures. A hidden-title window behaving differently would show up as flicker or a gap.
  - The Scratchpad now shows its title and subtitle; it could look busy next to New note.
- **macOS panel.**
  - `Menu` with `.menuStyle(.button)` and a custom label (the Clean-up tile).
  - `TimelineView(.periodic)` inside an `NSPopover`.
  - `Publishers.MergeMany` over an array of `ObservableObjectPublisher`s.
  - `.symbolVariant`.
  - The status chip in `safeAreaInset` may sit inside or outside the glass panel.
- **macOS Scratchpad.**
  - `Section` headers in a `.sidebar` List.
  - `let` inside a `GeometryReader` builder.
  - The undrawn ⌘N button (`.opacity(0)`) must still take its shortcut.
- **Windows.**
  - `RadioMenuFlyoutItem` as a `Button.Flyout`.
  - `AutomationProperties.SetItemStatus` / `SetLiveSetting`.
  - `NavigationView.PaneFooter`.
  - The `ListViewItemDisabledThemeOpacity` resource override on group headers.
  - The `ListViewItemBackgroundSelected*` overrides.
  - Collection expressions of `TypelessCore.PolishStrength`.
- **Not done:**
  - The Scratchpad toolbar buttons are AppKit bordered items, not SwiftUI `.glass` in a `GlassEffectContainer` (same look on macOS 26, lower risk).
  - The "Created …" tooltip on macOS went with the header; the Windows "Edited" text keeps it.
  - The snapshot code (`UISnapshots.swift`) still draws the Scratchpad sidebar at 220 in its non-live picture. WO-42 owns it.
