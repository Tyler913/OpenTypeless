# WO-06: Menu-bar panel (macOS) and tray flyout (Windows): one warning, a brand status mark, consistent commands

**Size:** S–M · **Platforms:** macOS + Windows · **Depends on:** WO-03 (tokens, `VoiceBars`, `UsageFormat.spend`)
· **Parallel with:** WO-04, WO-05, WO-07, WO-08

## Goal

The panel people open from the menu bar or tray says each thing once:
- it shows the app's own mark as its status, in ink at rest, amber while recording and crimson while processing;
- its commands look like one family;
- its text uses the type scale.

## Why

- **E5 Menu-bar panel / tray flyout: 4.5.**
  - "Setup needed" header pill **and** an orange banner, both for the same issue (`MenuPopover.swift:43-47` +
    `116-121`; `PopoverWindow.cs:225-227` + `329-345`).
  - The status module is a blue gradient circle with a mic, the only gradient in the app (`MenuPopover.swift:51-62`;
    `PopoverWindow.cs:241-260`).
  - Menu rows mix filled and outline symbols (`MenuPopover.swift:166-178`: `gearshape.fill`, `clock.fill`,
    `square.and.pencil`, `doc.on.clipboard`, `power`).
  - The Windows band mixes two labelled buttons with three icon-only ones, and a disabled Paste looks pressed
    (`PopoverWindow.cs:470-547`).
  - Every recent row on macOS shows a copy glyph permanently (`MenuPopover.swift:236-239`).
  - Text at 10.5 / 11 / 12.5 pt.
- **F1 IA & copy: 6.5.** The duplicate warnings.
- Snapshots: `mac/en-dark/popover-en.png`, `win/en-dark/popover-en.png`, `win/zh-light/popover-zh.png`.

## Spec

### Both platforms

1. **Header.**
   - The app tile (as now) + "OpenTypeless" in `headline`.
   - The trailing pill shows **only** while recording (`StatusPill` "Recording", `Brand.voice`) or processing
     ("Processing", `Brand.caret`).
   - **No pill for setup issues**: the banner below says it.
2. **Status module** (the rounded block under the header; fill `Color.primary.opacity(0.05)` / the
   `ControlFillColorSecondaryBrush` equivalent, radius 14 / 8):
   - **Leading: a 34 pt / px circle** filled `Color.primary.opacity(0.07)` / `ControlFillColorSecondaryBrush`, holding
     `VoiceBars(size: 22)`:

     | State | Bars | Caret | Extra |
     |---|---|---|---|
     | idle | `Brand.ink` | `Brand.ink` | |
     | recording | `Brand.voiceFill` | `Brand.ink` | The bars may pulse with `Motion.standard`; none when `Motion.reduced` |
     | processing | `Brand.ink` | `Brand.caret` | A 2 pt `Brand.caret` ring round the circle, indeterminate, rotating once per 1.2 s; static at 30 % when `Motion.reduced` |
   - **Text:** the idle line "Hold [keycaps] and speak" in `headline`, with WO-03's small solid keycaps. Recording and
     processing in `headline`. The subline in `caption`, secondary.
3. **Spend module** (only while a limit is set, as now): the amount via `UsageFormat.spend`, `headline` numeric; the
   title `body`; `LimitBar` as on Home.
4. **Warnings.** Unchanged in content:
   - setup issues with **Fix**;
   - the failed last dictation with **Retry**;
   - an update with **Restart / Download**.

   macOS: `Banner` as restyled by WO-03; the setup issue uses `exclamationmark.triangle.fill` multicolor. Windows:
   `NoticeBar`, Warning severity for setup.
5. **Recent.**
   - The header "Recent" `caption` semibold secondary; "Click to copy" stays as the hint (`caption`, tertiary).
   - Rows: text `body`, two lines; meta `caption`, tertiary.
   - **The copy glyph only on hover or after a copy** (the check), on both platforms.
6. **Commands.**
   - **macOS** (`MenuRow`): outline symbols only: `gearshape`, `clock`, `square.and.pencil`, `doc.on.clipboard`,
     `power` (these already exist, so just drop `.fill`). Each at `IconSize.regular`, secondary. Title `body`;
     shortcut `caption`, tertiary.
   - **Windows band:** five **icon-only** buttons evenly spread across the band (a `Grid` of five equal `*` columns),
     in this order: Settings, History, Scratchpad, Paste last dictation, Quit.
     - Each `Style = Subtle`, a 16 px regular Fluent glyph, `Ui.Label(...)` for the tooltip and the automation name.
       Keep the shortcut in the tooltip as now.
     - Disabled: `Opacity = 0.4` with the subtle (transparent) background and border kept. Override the disabled
       visual state's background and border brushes in `Subtle` (`ButtonBackgroundDisabled`,
       `ButtonBorderBrushDisabled` → Transparent as resources on the button), so it never looks like a pressed box.
     - Remove `LabeledButton` if nothing else uses it.
7. **The string "Setup needed"** (`需要完成设置`): after this work order, and WO-03's removal of the sidebar pill, it
   should be unused on both platforms. If `python3 i18n/check.py` reports it as unused, delete its entry from
   `strings.json` (and regenerate `TranslationsJSON.swift` by running the check).
8. Mark both files `// design-tokens: strict`.

### `docs/DESIGN.md` §UI

Rewrite the **menu-bar panel** bullet (split out by WO-03) to describe:
- the brand status mark;
- the one-warning rule;
- the outline symbols;
- the all-icon Windows band.

Also update the "the popover's header has a pill only while recording, processing, or when setup is needed" clause in
the "Less on the page" bullet: drop "or when setup is needed". This is the one clause of that bullet you may edit.

## Constraints

- Every action stays: Settings, History, Scratchpad, Paste last, Quit, Fix, Retry, Download / Restart, copy a recent
  dictation.
- No new strings. If you find you need one, add all eight translations.
- Parity: the same structure and tokens. The macOS rows and the Windows band are each platform's convention, and stay.

## Acceptance criteria

1. `*/en-light/popover-en.png` (setup needed), both platforms: **exactly one** warning element (the banner) and no
   header pill.
2. `*/en-dark/popover-en.png` (configured), both platforms:
   - no warning;
   - the status module shows the **brand bars mark in ink** in a neutral circle, **no blue gradient** (no pixel with
     B > 200, R < 80 and 90 < G < 150 inside the module);
   - recent rows without permanent copy glyphs.
3. `mac/*/popover-*.png`: all five menu-row symbols are outline glyphs (and grep: no `.fill"` among `MenuRow(symbol:`
   arguments).
4. `win/*/popover-*.png`: five equal icon buttons in the band, none with a label, none drawn as a box.
5. `test_design_tokens.py`, `dotnet test`, `i18n/check.py` pass; CI is green.
6. The zh and de renders fit in 340 pt / px with nothing clipped.

## Expected score change

- E5 4.5 → 6.5
- F1 +0.5 (with WO-05)

## Files owned

- `macos/Sources/OpenTypeless/MenuPopover.swift`
- `windows/src/OpenTypeless/UI/PopoverWindow.cs`
- `docs/DESIGN.md`: the menu-bar panel bullet, and the one clause named above
- `i18n/strings.json` (the deletion of "Setup needed" only)
