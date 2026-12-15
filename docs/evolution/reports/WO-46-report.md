# WO-46 report: General and Shortcut (round 9, phase C)

Review: `docs/evolution/reviews/round-9b-judge-general-shortcut.md`. Branch `claude/wo-46`.

## What changed

### Must-fixes

| # | Fix | macOS | Windows |
|---|---|---|---|
| 1 | Pickers flush with the row's end | `GeneralPage.swift`: a file-private `rowPicker(width:)` (`.frame(maxWidth: .infinity, alignment: .trailing).frame(width:)`) on Language and Input device; `ShortcutPage.swift`: the same two frames on the Switch key picker. Send key is no longer a popup (below). | ComboBoxes already have a fixed width; no change. |
| 2 | Input device cut off | The `""` item reads just "System default"; the row's subtitle says "Now: <device>" while System default is picked (`defaultMicrophoneLine`). | Same: the first item is "System default"; `_inputRow` keeps the row, and `RefreshInputSubtitle()` sets "Now: <device>" when the list is filled and when the choice changes. |
| 3 | "Keyboard & paste" wrapping in the hero | Already one line (`lineLimit(1)`). | `PermissionTile`: the title is `NoWrap`, `MaxLines = 1`, `CharacterEllipsis`, with the full title as its tooltip. |
| 4 | Masthead subtitle cut at the minimum size | `Components.swift` `Masthead`: `lineLimit(2)` with `fixedSize(horizontal: false, vertical: true)`; the doc comment says two lines. | `Components.cs` `Masthead.Make`: `MaxLines = 2`, `TextWrapping.Wrap`, ellipsis after that. Nothing else in either file was touched. |
| 5 | AltGr note at the page's foot | (Fn hint, see 6.) | The two AltGr `NoticeBar`s are added straight after the hero card. The shadows-a-shortcut warning stays at the foot. |
| 6 | Grey emoji banner | The Fn hint is now a `CardRow` on the hero card, under a divider: globe glyph, "Tapping Fn may open the emoji picker", its "?" and a trailing "Keyboard Settings" button. The `Banner` is gone. | n/a (Windows has no Fn key; its AltGr note sits in the same place, under the hero). |
| 8 | Smaller items | Test microphone's meter is always in the row: flat at rest, live while testing. | NumberBoxes use `SpinButtonPlacementMode.Compact`, 96 wide (`NumberWidth`). The meter is always visible (set to 0 at rest). |

### Design changes

- **Selected keycap** (both platforms): a new private `HeroKey` in each `ShortcutPage` wraps `KeyCapLarge` without
  changing it. The chosen key is filled in ink, with its labels in onInk (the side word at 75 %), sitting on its lip.
  A 16 pt ✓ badge (onInk fill, 1.5 ink edge, ink check) straddles its top-right corner. While the key is held, the
  key drops onto its lip (`KeyCapState.Pressed`) under an amber wash (voiceFill at 25 %, a 1 pt voice edge), and the
  badge stays. Windows high contrast keeps `KeyCapLarge`'s ring and has no fill or badge. `KeyCapState.Selected` is
  no longer drawn on macOS, and is drawn on Windows only in high contrast.
- **Send key as four choices** (§4.5):
  - macOS: a `.segmented` Picker, 280 wide, Off · ↩ · ⇧↩ · ⌘↩. Each segment's accessibility label and the picker's
    tooltip give the full name.
  - Windows: a `SelectorBar` (as ModelsPage's strength picker), Off · Enter · Shift + Enter · Ctrl + Enter.
- **Command mode Switch key as a `Chord`**: this was already built on both platforms. No change.
- **General's long middle**:
  - The capsule-position pictures moved to the row's second line, under the title. They are left-aligned at the
    text inset, as Models sets its strengths. Windows wraps the row and the pictures in a `StackPanel`.
  - The Test microphone meter is shown at rest.

### Strings

- Added `Now: {0}` (当前：…).
- Removed ` ({0})`, which is no longer used.
- `i18n/check.py` was run twice and is clean. `TranslationsJSON.swift` was regenerated.

## Left undone (files I don't own)

1. **Windows Undo glyph** (must-fix 8). The action still uses `Glyphs.Enter`. The fix needs Fluent `arrow_undo` in
   `Assets/Fonts/FluentIcons.ttf`, made through `windows/scripts/make-icon-font.py`. That would regenerate
   `Glyphs.cs` (e.g. `ArrowUndo = ""`). After that, change `ShortcutPage.cs` `ActionGlyph`:
   `ShortcutAction.UndoLastInsertion => Glyphs.ArrowUndo`.
2. **"Microphone" twice in search** (must-fix 8). Drop the section entry in both index files, and update
   `testdata/settings-search-cases.json` if a case expects it:
   - `macos/Sources/TypelessCore/SettingsIndex.swift` l.131: `section("general", ("麦克风", "Microphone"), …)`
   - `windows/src/TypelessCore/SettingsIndex.cs` l.108: `Section("general", ("麦克风", "Microphone"), …)`
3. **Windows dark nav glyphs** (must-fix 7). This is chrome. In Dark, tint the nav glyphs lighter: graphite →
   #A0A0A6, slate → #8A9BC0.
4. **Full-width capsule strip.** `PicturePicker`'s thumbnails are fixed at 88 wide (Components). The row now gives
   them a line of their own, but making them stretch is a Components change.

## Build risks (no toolchain here)

- **macOS:**
  - `HeroKey` overlays: `overlay(alignment:)` with `if`/`else if` content, and `.animation(_:value:)` with an optional
    `Animation`. Both patterns are already used in the codebase.
  - `.pickerStyle(.segmented)` with `.accessibilityLabel` before `.tag`.
  - The exhaustive `switch` over TypelessCore's `SendKey` has no `default`, which is fine within one package.
  - Two file-private helpers have distinct names (`rowPicker` in General only).
- **Windows:**
  - The nested `HeroKey : UserControl` declares `Held` as a set-only property.
  - The other new calls are `SelectorBar` / `SelectorBarItem` (used in ModelsPage), `NumberBoxSpinButtonPlacementMode.Compact`,
    and `TitleLine.Label` (a public field of an internal class).
  - The lambda parameter `shortcut` shadows the local `CardSection shortcut`, as it did before the move.
- **Untested visually:**
  - The SelectorBar's natural width beside "Send key" at the minimum window size.
  - Whether the macOS segment labels reach VoiceOver (the tooltip is the fallback).
