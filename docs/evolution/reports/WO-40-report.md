# WO-40 report: General, Shortcut and Vocabulary & Style ("Ember Stage", WO-D)

*Worker, 2026-12-14. Branch `claude/wo-40`, from `97ddabf` (WO-37 and its report). Both platforms, same structure,
order and labels. No Swift or .NET toolchain here, so nothing was built: CI is the first build. `python3 i18n/check.py`
(822 strings, 0 problems), `python3 scripts/ci/test_design_tokens.py` (30 tests) and `(cd scripts/ci && python3 -m
unittest discover -p 'test_*.py')` (102 tests, `test_settings_index.py` included) pass on every commit. No setting was
removed, no row title changed, so `SettingsIndex` and the Windows index are untouched and every entry still lands.*

Commits: `1a7b43f` (General), `b919108` (Shortcut), `5cc7ee1` (Vocabulary & Style), then this report.

Files: `macos/Sources/OpenTypeless/{GeneralPage,ShortcutPage,StylePage}.swift`,
`windows/src/OpenTypeless/UI/Pages/{GeneralPage,ShortcutPage,StylePage}.cs`, `i18n/strings.json` (appended "Right",
"Left"; removed "Change", which this work left unused) and the regenerated `TranslationsJSON.swift`. Nothing outside
the owned files otherwise.

## 1. What changed, page by page

### General (§4.4)

- **Masthead**: `PageScaffold(page: .general, masthead: PageHue.subtitle(.general))` / `MastheadSubtitle =
  PageHue.Subtitle(PageId)`.
- **Hero: Permissions** (the section keeps its title, so it still lands). Two half-width tiles side by side with a
  hairline between: glyph, the permission's name in `headline` with its help tip, and its state. Granted: a check and
  "Allowed", compact (52 tall, one line). Missing: a `Brand.warning` dot, "Needed for dictation" and **Grant…**, 72
  tall. macOS: Microphone and Accessibility; Windows: Microphone and Keyboard & paste (always allowed there). The old
  `PermissionControl` (macOS) and `AllowedStatus` (Windows) are gone; file-private `PermissionTile` on both.
- **Capsule position**: a `PicturePicker` (Bottom / Top / Near the text) in place of the segmented control.
- **Pickers**: Language 160, Input device 280 (file-private `PickerWidth` / `ShortPickerWidth`, `LongPickerWidth`).
- **Fit to surrounding text**: `character.cursor.ibeam` / `Glyphs.Font` (no more "Aa").
- **Show log**: a bordered button on both (was bare text on Windows; judge note).
- **About**: a footer card: `AppTile` 40, "OpenTypeless" in `title3`, `UiLines.openSourceLicence` under it, then the
  three link rows, each opening with a borderless ↗ (no more checkbox-like boxes).

### Shortcut (§4.5)

- **Masthead** as above.
- **Hero: Dictation shortcut.** The presets as `KeyCapLarge` keys in a row, centred: the modifier's name over the side
  (macOS "⌘/⌥/⌃/⇧" over "Right"/"Left", Fn alone; Windows "Alt/Ctrl/Shift/Win" over "Right"/"Left"), which also ends
  the judge's "Droite Alt" word order. The chosen key is `.selected` (ringed); a recorded shortcut that is no preset
  shows as a key of its own after them. While the key is held, the chosen key turns `.pressed` (macOS polls
  `CGEventSource.flagsState(.hidSystemState)` with `Hotkey.isHeld(in:)` at 20 Hz; Windows polls
  `Win32.GetAsyncKeyState(KeyCode) & 0x8000` on a 50 ms `DispatcherQueueTimer`; modifier-only shortcuts only, never in
  the UI snapshots, stopped when the page closes). Under the keys: **Record shortcut** (recording: the pulsing
  placeholder, "Press the new shortcut…" and Cancel), the recorder's message, and the gesture line "Hold to talk · Tap
  once for hands-free · Esc to cancel". The segmented preset picker (macOS) and the preset button grid with its
  `SelectionFill` (Windows) are gone: the keys are the picker.
- **Command mode → Switch key**: a `Chord` of the dictation key and the switch key beside its picker (160).
- **Send key**: picker 160 on both (kept a picker, not §4.5's segmented control, so the two platforms stay one shape).
- **More shortcuts**: each action's shortcut is a chip (160 wide): its keys on the tile, a dim "Not set" with no fill
  (macOS: dashed edge), or "Press the new shortcut…" on an amber (`Brand.voice`) edge while recording; a click records,
  a second click stops; a borderless ✕ before it clears. The Change / Record shortcut buttons are gone (the judge's
  "Record shortcut ×3").
- **Must-fix**: Windows "Undo last insertion" used `Glyphs.Undo` (``), a Segoe glyph that the bundled icon font
  doesn't have, so it drew nothing. It now uses `Glyphs.Enter` (the font's hooked left arrow, macOS's
  `arrow.uturn.backward` shape).
- **Links**: the ten copy buttons are borderless and secondary on both.

### Vocabulary & Style (§4.6)

- **Masthead** as above.
- **Hero: Vocabulary.** The row with the `textformat.abc` / `Glyphs.Font` icon is gone. In its place, in a feature
  card's padding (20): the count as a figure ("5" in `stat`, "terms" in the unit style: `FigureText` /
  `FigureRuns.Text(…, TextRole.Stat)`) with Import… and Export at its right, and the chip cloud with its add field under
  it.
- **Clean-up preferences**: the note is a **paper card**: no fill, edge or ring of its own, text in `reading`, 120 tall
  (was 88), 20 padding. New `paper` parameter on macOS `NoteEditor` (default off) and on Windows' file-private
  `Editor` (lightweight-styling resources set to transparent, border 0, reading size).
- **Writing style**: Learn my writing style takes a pen (`pencil.and.scribble` / `Glyphs.Edit`) instead of "Aa".
- **Translation**: the card opens with a `Chord` [dictation key] + [switch key] → the target language (its native
  name, or the typed name for Other…), then a divider and the rows; Translate into and Switch key pickers 160. Windows
  redraws the line when the hotkey or the typed language changes too.

## 2. Where each setting lives now

| Page | Section (card) | Rows, in order |
|---|---|---|
| General | Permissions (hero tiles) | Microphone · Accessibility (macOS) / Keyboard & paste (Windows) |
| General | Inserting text | Restore clipboard · Save to Scratchpad… · Fit to surrounding text · Press Return after inserting · Say “new line”… |
| General | While recording | Sounds · Mute audio · Live preview · Capsule position (picture picker) · Maximum recording |
| General | Microphone | Input device (280) · Test microphone · Keep microphone ready |
| General | Preferences | Language (160) · Open at login · Show Home when opened at login · Your typing speed |
| General | Updates | What's new · Check automatically · Diagnostics (Show log, bordered) |
| General | About (footer card) | header (tile, name, licence) · the three ↗ link rows |
| Shortcut | Dictation shortcut (hero) | preset keys (+ a recorded one) · Record shortcut · gesture line |
| Shortcut | Edit selected text by voice | Command mode · Switch key (chord + 160) |
| Shortcut | Finish and send | Send key (160) |
| Shortcut | More shortcuts | Paste last dictation · Undo last insertion · … (chips) |
| Shortcut | Links | Let links start dictation · Links for launchers and scripts (fold) |
| Style | Vocabulary (hero) | count figure + Import/Export · chips + add field |
| Style | Spelling | Use text around the cursor… · Learn from my corrections · learned terms · Show all |
| Style | Clean-up preferences (optional) | paper note |
| Style | Writing style | Learn my writing style · note + Learn Now / Clear |
| Style | Snippets | count + Add Snippet · a row per snippet · editor |
| Style | Translation | chord line · Translation mode · Translate into (160) · Language · Switch key (160) |

## 3. Not done (left for the Judge or a later order)

- §4.6 "⋯" menu for Import/Export and the add field in the hero's header: Import… and Export stay as buttons, the add
  field stays at the end of the chips (no new strings, the Exported feedback kept).
- §4.6 learned terms as a fold of the vocabulary hero, a sparkle on learned chips, the dashed empty capsule; snippets as
  trigger chip → expansion; the learned style note as the switch's subtitle. All unchanged.
- §4.4 the indented child row for "Show Home when opened at login".
- `KeyCapLarge` has no amber "pressed" look; the pressed key just drops onto its lip. Promote one in Components if
  wanted.
- `PopoverWindow.cs` (WO-38's file) still uses `Glyphs.Undo` for its undo button, which draws nothing for the same
  reason. Its owner should switch it to `Glyphs.Enter` too (or the font should gain an undo glyph).

## 4. Build risks (unbuilt)

- macOS: `PicturePicker<V>.Option(value:picture:title:)` generic inference in GeneralPage; `HeldKeyWatcher`'s `Timer`
  closure capturing `self` (a Sendable warning in Swift 6 compilers, not an error in Swift 5 mode);
  `ShortcutChip`'s `strokeBorder(_:style:)` with a ternary of `Color`s and `[CGFloat]()` dash; `pencil.and.scribble`
  and `character.cursor.ibeam` need macOS 14+ (the package targets 26). `NoteEditor` gained `var paper = false` after
  `height`: existing calls are unchanged.
- Windows: collection expressions with spread (`[.. hotkey.KeyCaps, chord.KeyCap()]`) into `IReadOnlyList<string>`;
  `TitleLine` (internal) used from GeneralPage; `DispatcherQueue.GetForCurrentThread().CreateTimer()` inside a
  `UIElement` (as HomePage does); constant patterns `Hotkey.VK_*` in a `switch` on `int`; lightweight-styling keys
  (`ButtonBackgroundPointerOver`, `TextControlBackgroundFocused`…) set before the controls load.
- Landing: on Windows the Permissions tiles aren't `CardRow`s, so a search for Microphone / Accessibility lands on (and
  highlights) the Permissions section, not the tile. macOS lands on the tile (`LandingTarget`).
