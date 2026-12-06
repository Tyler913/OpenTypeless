# WO-18 report: History, Scratchpad, the Windows provider row

*Worker, 2026-12-06. Branch from `0071bf9`; two commits (Windows, then macOS + DESIGN.md) and this report.*

## What changed, file by file

### Windows

**`windows/src/OpenTypeless/UI/OnboardingWindow.cs`** (the regression first)

- **Provider row.** History of the line: `835d560` (WO-14) gave each tile `Math.Floor((W − 32) / 5)`; `f1791c4` moved
  the spacing to App.xaml; `b379e58` dropped the `Math.Floor` to close a 4 px gap at the row's end. That last change
  broke the row. `RadioButtons` lays its items out with `ColumnMajorUniformToLargestGridLayout`, whose column count is
  `1 + floor((available − widest) / (widest + 8))` in float. With unfloored widths (100.8 DIP at W = 536) the tile's
  desired width is rounded *up* to the pixel (101) by layout rounding, so the quotient comes out 3.99 and the row gets
  4 columns. Column-first fill then puts OpenRouter and OpenAI in column 0, which is exactly the 2.9.0 picture.
  No `Math.Floor` placement can be right at every scale *and* end within 2 px of the card. At scale 1, floored DIPs
  leave up to 4 px short. At 1.25 and 1.75, a whole-DIP width can still round up a pixel. And the uniform layout makes
  every column as wide as the widest tile, so a remainder can't be given to one tile. So I followed the order's fallback
  ("replace its ItemsPanel"):
  - On the group's `Loaded`, `TileRow.Install` finds the template's `ItemsRepeater` and swaps its `Layout` for
    `TileRow`, a small `NonVirtualizingLayout` at the end of the file.
  - `TileRow` puts the tiles on one row, in item order (the macOS order), and never wraps.
  - Widths are computed in physical pixels: `each = floor((W − 8·4) · scale / 5)` px. The `r` leftover whole pixels
    (0–4) go one each to the last `r` tiles, and the last tile also takes any fraction of a pixel. The widths add up to
    W exactly and differ by 1 px at most (`TileRow.Widths`).
  - Every tile is arranged at the tallest tile's height, so a two-line name grows the whole row.
  - The group keeps everything WO-14 gave it, because none of it depends on the layout: one tab stop, arrow keys,
    `SelectedIndex`, and PositionInSet/SizeOfSet, which the group sets in `ElementPrepared`. I read `RadioButtons.cpp`;
    `GetLayout()` is used only by test hooks, through `try_as`.
  - The old `SizeChanged` handler that set `tile.Width` is gone.
- **Dark wash.** 5 % over 180 px in dark mode; light mode stays 7 % over 220 px. `_wash.Height` follows the theme in
  `RenderWash`.

**`windows/src/OpenTypeless/UI/Pages/HistoryPage.cs`**

- **Toolbar order:** Transcribe File…, then export, then storage.
  - Storage is a `DropDownButton` with a transparent fill and border. The hover fill comes from the template. It shows
    the drive glyph at `IconSize.Regular` and the size in `body`, both secondary. The menu items are the same.
  - `ShowToolbarExtras(bool)` collapses export and storage while History is empty. `Render` shows them again.
- **Empty state:**
  - `Glyphs.MicPulse` (mic_pulse, the closest Fluent glyph to `waveform.badge.mic`) at 40 px, tertiary.
  - "No dictations yet" in `Title2`.
  - The two lines in `Body`, secondary, centred, in a panel at most 420 wide.
  - A standard "Transcribe File…" button, 16 px under the lines (panel spacing 8 + margin 8).
  - Toolbar and empty state share one `TranscribeButton()` factory.
- **Diff gap:** in `ChangesView`, after a removed run, `GapAfter(segments, i)` adds a plain `Run(" ")` when the
  removed run doesn't end in whitespace and the next run doesn't start with whitespace.
  - The `TextHighlighter` offsets count that space, so the caret tint stays on the added text.
  - `CleanupDiff`, its fixture, `SpokenChanges` (the accessible name) and Copy are untouched.

**`windows/src/OpenTypeless/UI/ScratchpadWindow.cs`**

- Marked `// design-tokens: strict`. No raw font sizes are left:
  - header: `Headline`;
  - list title: `Headline`, date: `Caption`;
  - "Note deleted" and "Edited …": `Caption`;
  - "No note selected": `Body`, its icon `IconSize.Hero`;
  - icon buttons: `IconSize.Medium`;
  - the empty panel's spacing: `Space.M`.
- The editor is 15 px. The size is taken from `TextRole.Reading`, so the file holds no literal. The list keeps its
  native selection.

### macOS

**`macos/Sources/OpenTypeless/HistoryPage.swift`**

- **Toolbar:** `transcribeButton`, then `exportMenu`, then `storageMenu`. The last two are shown only while History has
  records. `storageMenu` is `.menuStyle(.borderlessButton)`, `.foregroundStyle(.secondary)`, with the `internaldrive`
  symbol and `.labelStyle(.titleAndIcon)`. The menu items are unchanged.
- **Empty state** (`emptyState`):
  - `waveform.badge.mic` at 40 pt, tertiary, hidden from VoiceOver.
  - "No dictations yet" in `title2`.
  - The two `body` lines, secondary, centred, at most 420 wide.
  - The same `transcribeButton`, 16 pt under them.
- **Diff gap:** `CleanupComparisons.attributed` appends an attribute-free `AttributedString(" ")` after a removed run
  when `gapAfter(segments, index)` holds. The rule is the same as on Windows. `spoken`, `caption`, Copy and
  `CleanupDiff` are untouched.

**`macos/Sources/OpenTypeless/ScratchpadWindow.swift`**

- Marked `// design-tokens: strict`. `grep -c "\.system(size:"` gives 0.
  - header: `headline`;
  - list title: `headline`, date: `caption`;
  - "Note deleted" and "Edited …": `caption`;
  - "No note selected": `body`, with `note.text` at `IconSize.hero`;
  - the new-note symbol: `IconSize.medium`.
- **Editor:** `applyReadingStyle(to:)` sets `TextStyle.reading.size` (15 pt) and a paragraph style with 6 pt
  `lineSpacing`. It sets them as the font, the `defaultParagraphStyle` and the typing attributes, and applies them to
  the text storage after every `string =`. Dictated text (`insertText`) inherits the typing attributes.
- **Selection** (WO-17's route b, written inline):
  - Rows are plain `Button`s in a `.sidebar` `List` with no selection binding.
  - The selected row's `listRowBackground` is WO-17's pill: radius 8 (continuous), 10 pt in from the row's edges, the
    row's full height, filled with `Color.dynamic(light: 0x2C2C30, dark: 0xFFFFFF, lightOpacity: 0.08,
    darkOpacity: 0.16)`. Its title is `Brand.ink` in `headline` (semibold).
  - These match merged WO-17 (`SidebarSelection`/`SelectedRowInk`), per the coordinator's note: dark is white at
    16 %, not the order's 10 %, because the dark sidebar is #141414 and 10 % gives only about 44.
  - The selected row gets `.accessibilityAddTraits(.isSelected)`.
  - The list is `.focusable()` with `.focusEffectDisabled()`, and `.onMoveCommand` moves the selection with ↑/↓.
  - `model.selection` stays the single source of truth, so `removeBlank` on change still runs.

**`macos/Sources/OpenTypeless/Onboarding.swift`**

- **Dark wash:** `voiceFill` at 5 % over 180 pt in dark mode; light is unchanged (7 % over 220 pt).
- **Field look** (`OnboardingFieldRing`, private, used through `.onboardingFieldRing(focused:cornerRadius:)`):
  - At rest: a 1 pt `Color.primary` 10 % hairline.
  - Focused: a 1.5 pt `Brand.ink` 35 % ring, plus a 3 pt `Brand.ink` 8 % halo just outside it.
  - The try-it box uses it in place of the 2 pt / 60 % ring.
  - The key field is now `.textFieldStyle(.plain)` with `body` text, a `textBackgroundColor` fill at
    `Radius.control`, a `@FocusState`, and the ring. Before, it was `.roundedBorder`, whose focus ring is the
    near-black accent.
  - The names are prefixed `Onboarding…` and private, so they can't collide with WO-16/17's inline field looks when
    the batch merges.
- The try-it box keeps `.scrollIndicators(.never)`. The 2.9.0 picture already shows no scroller there.

### Docs

**`docs/DESIGN.md`**
- §What clean-up changed: one sentence on the display-only gap.
- §Transcribing files: the toolbar order and the empty state. See deviation 3.
- §Scratchpad: the text roles, the reading editor (with the Windows line-height note) and the macOS soft selection.
- §UI onboarding bullet: the light and dark wash numbers. The stale "on Windows they're toggle buttons" is replaced by
  the RadioButtons group and its one-row layout, and the bullet now gives the field look.

No strings were added: every string used already exists. `i18n/strings.json` and `TranslationsJSON.swift` are
untouched. No prompt files were touched.

## Tile-row arithmetic (scale 1, 1.25, 1.5)

From the 2.9.0 picture, the key card and the group are W = 536 DIP wide (x 44–580). The gaps are 4 × 8 DIP.

| scale | row px | room px (− gaps) | each = floor(room/5) | leftover | tile widths (px) | sum + gaps (px) |
|---|---|---|---|---|---|---|
| 1 | 536 | 504 | 100 | 4 | 100, 101, 101, 101, 101 | 504 + 32 = 536 |
| 1.25 | 670 | 630 | 126 | 0 | 126 × 5 | 630 + 40 = 670 |
| 1.5 | 804 | 756 | 151 | 1 | 151, 151, 151, 151, 152 | 756 + 48 = 804 |

- Every gap is a whole number of pixels at these scales: 8, 10 and 12 px. So every tile starts on a pixel, and the
  last ends exactly at the group's right edge, which is the key card's.
- `TileRow` never wraps, so no rounding can push a tile to a second row.
- I also ran `Widths` for every pixel width from 300 to 1600 at scales 1, 1.25, 1.5, 1.75 and 2 (in a scratch
  program). In every case the widths sum to the row, the first four are whole pixels, and no two differ by more than
  1 px.

## How I tested

- `dotnet test windows/tests/TypelessCore.Tests --nologo`: 551 passed, 7 skipped, 0 failed. The CleanupDiff tests are
  unchanged.
- `python3 i18n/check.py`: 697 strings, 0 problems.
- `(cd scripts/ci && python3 -m unittest discover -p 'test_*.py')`: 64 tests OK.
- `python3 scripts/ci/test_design_tokens.py`: OK, with the two Scratchpad files now strict.
- **WinUI type check.** I compiled the whole `windows/src/OpenTypeless` against the Windows App SDK 1.8 reference
  assemblies in a scratch project (as earlier workers did): no C# errors or new warnings. Only MakePri fails, which
  can't run on Linux. A probe in the same project confirmed `TextBox` has no `LineHeight` (deviation 1).
- **Swift.** `swiftc -frontend -parse` (Swift 6.1.2, Linux) parses all three files cleanly. A full type check needs
  the macOS SDK, so the compile risks below were reviewed by hand.
- I didn't run the app or `build-app.sh`.

## Deviations from the spec

1. **Windows Scratchpad editor line height.** WinUI's `TextBox` has no `LineHeight` property: I checked against the
   reference assemblies. Switching to a `RichEditBox` just for line spacing would put the cursor, insertion and undo
   handling at risk. So the editor is 15 px with Segoe UI's own line height (about 20 px) instead of 21. DESIGN.md
   says so.
2. **Tile row: the layout, not the width formula alone.** The order's formula is
   `floor((W − 32) · scale / 5) / scale` with the remainder given back. Under the group's uniform layout, the remainder
   can't go to one tile, and centring breaks the ±1 px left edge. I kept the formula and spread the remainder one
   pixel per tile from the end, inside a one-row layout that replaces the group's (the order's fallback b).
3. **DESIGN.md placement of the History toolbar and empty state.** DESIGN.md had no History-toolbar line to update.
   I put the sentence at the head of §Transcribing files, where Transcribe File… is already described. No other order
   edits that section.
4. **macOS Scratchpad list selection.** I used route (b) of WO-17 (buttons plus `.isSelected` plus `onMoveCommand`)
   rather than suppressing the `NSTableView` highlight. Route (b) is deterministic in the pictures: there is no system
   highlight to fight, and no emphasised white text. The cost: ↑/↓ work only while the list has the keyboard focus
   (after a click or Tab). Type-select and ⇧-range selection don't apply to a single-selection notes list anyway.
5. **Dark selection at 16 %, not 10 %**, and the selected title in ink rather than `.primary`: the coordinator's
   instruction, to match merged WO-17.
6. **Windows storage DropDownButton.** It is "subtle" through a transparent fill and border, as the Scratchpad's icon
   buttons do; WinUI ships no SubtleButtonStyle for DropDownButton. The Windows storage glyph went from 14 to
   `IconSize.Regular` (13).

## Expected effect

- **E6:** the Windows step 2 is fixed: one row, the macOS order, ending on the card's edge, with the models card back
  above the footer. The dark wash is clean, and the macOS fields are calm.
- **E7:** History's first run has a real empty state with its one action. In use, the toolbar leads with the action
  and storage reads as status, and the diff no longer glues words. The Scratchpad is on the type scale with a
  15 pt / 15 px editor and a soft selection.
- **I3:** the tile order, the History toolbar order and the editor size now match across platforms.
- The order predicts E7 6.25 → 7.0, E6 6.5 → 7.25 and I3 7.75 → 8.0.

## CI pictures to check (and what each should show)

**Tile row:** all 16 `win/{en,zh,de,fr}-{light,dark}/onboarding-*-2.png`, x64 and arm64.
- Five tiles on one row: OpenRouter, OpenAI, Groq, SiliconFlow (硅基流动), On-device.
- At scale 1 with W = 536: tile widths 100/101/101/101/101 px. The first tile's left edge is at the key card's left
  edge (x ≈ 44), and the last tile's right edge at the card's right edge (x ≈ 580, ±1).
- All tiles are the same height. If a name wraps (fr/de "On-device"), the whole row is two lines tall.
- In en, the models card's "Clean-up" row sits fully above the footer (about 60 px higher than in 2.9.0).

**History, empty:** `mac/en-light-live`, `mac/en-light`, `win/en-light` (+ `win/{zh,de,fr}-light`), each
`settings-*-history.png` and `narrow-*-history.png`.
- A 40 pt/px symbol (mac `waveform.badge.mic`, Windows mic-pulse), tertiary.
- "No dictations yet" at 20 pt/px semibold, then the two secondary lines, centred, at most 420 wide.
- A "Transcribe File…" button about 16 pt/px under them.
- The toolbar shows **only** Transcribe File…: no "Zero KB" / "0 B" chip and no export button.

**History, in use:** `mac/en-dark-live/settings-en-history.png`, `win/en-dark/settings-en-history.png`, plus
`en-light-used` once WO-16 lands.
- Toolbar left to right: Transcribe File…, export (icon), then a borderless "⛁ 25 KB ⌄" in the secondary colour.
- In the Changes view, a clear space (≥ 3 px of row background) between the struck "let's" and the tinted "Let's".

**Scratchpad:** `mac/*/scratchpad-en.png` and `win/*/scratchpad-en.png`, light and dark.
- The editor text is visibly larger than the list titles: macOS 15 vs 13 pt, Windows 15 vs 14 px.
- macOS: the selected note has WO-17's soft pill (10 pt in from the row edges, radius 8), luminance 215–240 in light
  and 50–75 in dark (about 58 over #141414), with the title in ink and semibold. It matches the settings sidebar's
  selected page. No #1A1A1E slab and no white title.
- Windows: the native list selection.

**Onboarding:**
- `mac/en-dark-live/onboarding-en-1.png` and `win/en-dark/onboarding-en-1.png`: the top-left pixel (x 40, y 5) is
  neutral, R − B ≤ 12 (5 % amber over the dark window).
- `mac/en-light-live/onboarding-en-2.png`: the key field has a light 1 pt hairline, or when focused a soft ring no
  darker than #B4B4B6, not the 2 pt dark ring.
- `mac/en-light-live/onboarding-en-3.png`: the try-it box the same, and no scroller in the empty box.

## Compile risks

**Windows** (the scratch type check passed, so these are runtime risks):
- `TileRow` subclasses `NonVirtualizingLayout` from C#. The compile shows the overrides exist, and C# custom layouts
  are the documented pattern, but it is the first in this app.
- If the template's repeater weren't found on `Loaded`, the group would keep its own layout with natural-width tiles:
  one row, but not full width. It would not wrap as in 2.9.0, because the tiles no longer get a fixed width.

**macOS** (parse-checked only):
- `ScratchpadSidebar`:
  - `.focusable()` + `.focusEffectDisabled()` + `.onMoveCommand` on a `List`. All exist on macOS 14 and later; the
    target is 26.
  - `.accessibilityAddTraits(selected ? .isSelected : [])`: the `AccessibilityTraits` option-set literal.
  - The title's style is a nested ternary of `AnyShapeStyle`s, with an explicit type annotation.
  - `.listRowBackground` on a button row in a `List` with no selection binding. WO-17 uses the same modifier in its
    sidebar.
  - `MoveCommandDirection`'s `default:` may warn as unreachable. That is a warning only.
- `ScratchpadEditor.applyReadingStyle` is a static member of an `NSViewRepresentable`, so it is main-actor isolated.
  It is called only from `makeNSView` and `updateNSView`, which are main-actor too.
- `HistoryPage`:
  - `private static let emptySymbol: CGFloat` is in a non-generic struct.
  - `.menuStyle(.borderlessButton)` is deprecated, but `SettingsPages.swift` already uses it, so it is a warning at
    most.
  - `CleanupComparisons.gapAfter` is a static on the `@MainActor` class, called only from `attributed` on the same
    actor.
- No closure captures a non-escaping parameter. The new closures are `Button` actions and `onMoveCommand`, which
  capture only `self`'s stored properties and locals.

## Revision 1 (review R1, M1, M2)

*Starts from `da933d0`: the round-3 branch with WO-16, WO-17, the orchestrator's fix and the review.*

### R1: the macOS empty History no longer pushes its window open

- **Fix:**
  - **`HistoryPage.swift`:** the empty state's `.fixedSize(horizontal: false, vertical: true).frame(maxWidth: 420)`
    is now `.frame(minWidth: 280, maxWidth: 420)`.
  - **Why it was wrong:** `fixedSize` held the stack at its ideal height for whatever width it was offered. With no
    lower bound on width, SwiftUI's minimum height became the lines wrapped at almost no width (2056 pt in en, 2608 in
    de, 2664 in fr). The snapshot `NSHostingView` turns that minimum into the window's minimum content size.
  - **Why the new frame is safe:** with a 280 pt lower bound, the worst case is the two lines wrapped at 280 pt, a few
    lines of `body`, well inside 540. The page's `.frame(maxWidth: .infinity, maxHeight: .infinity)` gives the stack
    the height it needs, so nothing clips at the narrow size (860 × 540).
- **Same pattern elsewhere:** I checked my other changes against `0071bf9`. The only added `fixedSize` is the
  Transcribe File… button's plain `.fixedSize()`, which was there before the move: a button's intrinsic size, not
  text. Nothing else I added in HistoryPage, ScratchpadWindow or Onboarding has the pattern.
- **New CI check (`scripts/ci/check_snapshots.py`):**
  - `height_errors` checks every macOS `settings-*`, `narrow-*` and `wide-*` picture against 660 / 540 / 1000 × scale,
    ± 2 px. It reads the scale from the default-size picture, as the width check does, and is called from `check()`
    beside `size_errors`.
  - Windows keeps its width-only rule, because its frame and the runner's work area vary.
  - I ran it over the 2.9.0 artifacts: all 18 macOS scenario folders (arm64 and x64, live included) have 0 height
    errors.
- **New test (`scripts/ci/test_checks.py`):**
  - `test_a_mac_page_that_pushes_its_window_taller_fails`:
    - for each of `settings` / `narrow` / `wide`, ± 2 px passes, ± 3 px and the R1 height 2056 fail with one message
      naming the picture;
    - Windows ignores height;
    - at 2×, all heights double, and a 1× height in a 2× capture fails.
  - The test helper `picture()` now draws Settings pictures at their real 1× heights (660 / 540 / 1000) and takes a
    `scale`. The size test's 2× / 125 % section uses it.
  - The process tests write their inventories at a quarter scale, which the checks read from the default picture.
    Full-size pages in every scenario took the suite from 13 s to 160 s; it is now about 40 s.

### M1: no gap between two CJK characters

`gapAfter` (Swift) and `GapAfter` (C#) still require a removed run with no whitespace on either side. They now also
skip the space when both neighbouring characters are CJK:
- Han and kana, using `WordCount`'s `isCJKWordCharacter` / `IsCjkWordCharacter`;
- CJK punctuation, U+3000–303F;
- full-width forms, U+FF00–FFEF.

The C# side reads whole scalars with `Rune.DecodeLastFromUtf16` / `DecodeFromUtf16`, so a broken surrogate decodes as
U+FFFD instead of throwing. Hangul is not CJK here, because Korean puts spaces between words. DESIGN.md's sentence says
so.

### M2: the selected Scratchpad title in `.primary`

The selected note's title is now `.primary`, the same as the other rows. Before, it was `Brand.ink`, a shade lighter in
dark mode. The pill is unchanged: WO-17's radius 8, 10 pt inset, ink 8 % / white 16 %. DESIGN.md says "its title in
the text colour".

### Checks (revision)

- `dotnet test`: 551 passed, 7 skipped, 0 failed.
- `i18n/check.py`: 700 strings, 0 problems.
- `scripts/ci` unit tests: 66 OK.
- `test_design_tokens.py`: OK.
- Windows type check against the Windows App SDK reference assemblies: no C# errors.
- `swiftc -parse` on HistoryPage.swift and ScratchpadWindow.swift: clean.

### What the Judge should see

- Every `mac/*/settings-*-history.png`, `narrow-*-history.png` and `wide-*-history.png` on both architectures is
  960 × 660, 860 × 540 or 1600 × 1000, and CI now fails any that isn't.
- `mac/en-light/settings-en-history.png` shows the same empty state as `en-light-live`.
- The selected Scratchpad title matches the other rows' colour.

### Compile risks (revision)

- **Swift:**
  - `.frame(minWidth:maxWidth:)` is standard.
  - `(0x3000...0x303F).contains(scalar.value)` follows the pattern `Translation.swift` already uses.
  - `WordCount.isCJKWordCharacter` is public in TypelessCore.
- **C#:**
  - `System.Text.Rune.DecodeLastFromUtf16` / `DecodeFromUtf16` take a `string` through its implicit span conversion.
    This compiled in the type check.
