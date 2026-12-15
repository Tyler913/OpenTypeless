# Round 9c judge: Vocabulary & Style, Apps (build 58f8f2c)

Pictures read: `settings-*`, `bottom-*`, `narrow-*` for style and apps in en-light, en-dark, en-light-used, de-light, de-dark, fr-light, zh-light on both platforms, plus macOS en-light-live, en-dark-live and en-light-used-live. I compared each with its 2.14.1 twin in `shots/main` and zoomed with PIL crops. No `wide-*` pictures exist for these two pages.

## Scores (2.14.1 → 9b → 9c)

| Module | macOS | Windows | Verdict |
|---|---|---|---|
| Vocabulary & Style | 6 → 6.5 → **7.0** | 6 → 6.0 → **6.5** | Better: every 9b fix landed. The middle is still a stack of grey rows. KEEP |
| Apps | 6 → 6.5 → **7.5** | 6 → 6.0 → **7.0** | Clearly better: the open card is now a designed form. KEEP |

**Style.** The headline translation target, the fade while the mode is off, the example chips, the glyph column and the Windows tray icons all fixed what they were meant to fix. The page still reads as a 2.14.1 stack of five similar grey sections. The clean-up card is shorter, but it still shows a 64-pt blank gap between its placeholder and the chips. Nothing in this module looks broken on macOS. On Windows, dark mode loses the add-term outline and both editors' placeholders read as typed text.

**Apps.** This is the biggest jump in my modules:
- The settings sit in two labelled columns.
- Layout is a row of chips.
- The open tile is tinted in its hue, with the card 8 below it.
- The add tile is now one low dashed row.
- The recommended lists fit on one line.
- The live run shows real Mail and Terminal icons.

It stops short of 8 for three reasons: the macOS pickers hug their text and end at different widths, the caret is nearly invisible, and the Windows chips look different from the macOS chips.

## 9b must-fixes: status

**Style**
1. Empty clean-up block: **partly.** The chips are there and the field is 64 instead of 120, but 64 still leaves about 2 lines of air (`M bottom-en-style` y 167–235).
2. Translation header: **done.** The target is in the headline, it fades at 0.5 while off, and the new subtitle string is in.
3. Glyphs outside the column: **done**, with one exception. `signature` is centred but still 22 px wide where the others are 14–16 (M, x 265–287 against 269–283).
4. Windows "Add a term" box: **done** in light. In dark the dashed outline is invisible (see S1).
5. Windows Import and Export arrows: **done**, as download and share glyphs.
6. Icon-to-label gaps: **done.** Both are about 7–8 px in zh.
- Design change 2: **partly.** Example chips and a translation chord card are in. Snippets as trigger chips can't be verified, because no picture has a snippet. Design change 3 (add field in the head, ⋯ menu): **not done.**

**Apps**
1. Ragged picker edges: **partly.** The right column no longer floats, because the pickers now start at their labels. On macOS they still hug their text (136, 122, 178 px wide), while Windows fills 280.
2. Clipped values: **done** on both, including fr and de ("Standard (Automatisch erkennen)" fits).
3. Card tied to its tile: **done.** It has the 8 gap, a caret and the hue tint, but the caret barely shows (see A2).
4. Note placeholder: **done.** "e.g. “Use a more formal tone”" now shows.
5. Add tile row: **done.** It is a 44-tall full-width dashed row.
6. Recommended lists: **done**, as "Slack, WeChat, QQ +10".
7. Real icons: **done on macOS live** (Mail, Terminal). Windows has none.
8. Masthead glyph: **not done.** Windows still uses the outlined `Glyphs.AllApps` (E006), and this is chrome, not mine.

## Must-fixes (9c)

**A1. The macOS pickers hug their text and end at three different widths (M).** Picture: `en-light-used/settings-en-apps.png`. The pickers are 136, 122 and 178 wide, while every Windows picker fills its column (`windows/.../settings-en-apps.png`). Code: `AppsPage.swift` `LabelledField` ~l.643. `control.frame(maxWidth: ColumnWidth.wide, alignment: .leading)` only caps the width, and a menu `Picker` keeps its ideal size. **Fix:** on the `Picker` itself, put `.frame(maxWidth: .infinity)` before the outer cap, or use `.frame(width: min(ColumnWidth.wide, columnWidth))` the way Windows uses `Math.Min(ColumnWidth.Wide, width)` (`AppsPage.cs` ~l.646). Both platforms then show 280 pickers with one shared right edge per column.

**A2. The caret almost disappears (both).** Picture: `settings-en-apps.png`, zoomed (y 262–276 M, 305–320 W). It is a 12×6 white triangle on a white card that has no visible border in light mode, so it reads as a smudge. Code: `AppsPage.swift` `CardCaret` ~l.711 with `AppGridMetrics.caretWidth/Height` l.185; `AppsPage.cs` l.456–457 and l.580–612. **Fix:** make it 16×8. Draw its two sides in `Theme.hairline` at full strength (Windows: `ControlStrokeColorDefaultBrush`, not the card stroke), and give the card the same 1-px hairline while an app is open, so the caret and its edge read as one outline.

**A3. The Windows layout chips are a different control from the macOS chips (W).** Picture: `windows/en-light-used/settings-en-apps.png`, zoomed.
- Windows draws white chips with a 1-px border, and macOS draws grey `Brand.tile` chips with no border. Windows' own Vocabulary chips are also grey and borderless.
- The Natural glyph (`Glyphs.Paragraph`) renders as a hooked ≡.
- Email is a paper plane on Windows and an envelope on macOS.

Code: `AppsPage.cs` `LayoutChips()` l.667–700 and `LayoutGlyph` l.708–714. **Fix:**
- On the unchecked `ToggleButton`, set `ToggleButtonBackground`, `ToggleButtonBackgroundPointerOver` and `ToggleButtonBorderBrush` to the tile brush that the Vocabulary chips use, with `BorderThickness 0`.
- Change the glyphs to `AlignLeft` (E8E4) for Natural and `Mail` (E715) for Email.

**S1. The dashed "Add a term" outline is invisible in dark (W).** Picture: `windows/en-dark/settings-en-style.png` x 290–470, y 316–344. The stroke matches the card fill (43,43,43). Code: `StylePage.cs` l.346–347 and l.369, `Stroke = CardStrokeColorDefaultBrush`. **Fix:** use `ControlStrongStrokeColorDefaultBrush` at 0.5 opacity, or `TextFillColorTertiaryBrush`. Use the same brush in `LostFocus` (l.369).

**S2. On Windows, the placeholders look like typed text (W).** The clean-up placeholder is about #5F5F5F in light and #CECECE in dark; the macOS tertiary is about #BDBDBD. In dark, "Your own rules…" and "e.g. “Use a more formal tone”" are nearly white. Pictures: `windows/en-dark/settings-en-style.png` y 611 and `windows/en-dark/bottom-en-apps.png` y 138. Code: `StylePage.cs` `Editor(...)` l.887 and `AppsPage.cs` l.519. **Fix:** set `Resources["TextControlPlaceholderForeground"]` and `…PlaceholderForegroundPointerOver/Focused` to `TextFillColorTertiaryBrush` in the shared editor and on the Apps note box.

**S3. The empty clean-up card still has a blank band (both).** Picture: `en-light-used/bottom-en-style.png`. Between the placeholder line and the chips there is about 64 px of nothing. Code: `StylePage.swift` l.78 and `StylePage.cs` l.111, `collapsedHeight: 64`. **Fix:** use `collapsedHeight: 32` (one reading line plus its inset). The chips then sit straight under the placeholder, and the card drops from about 142 to about 110. It still grows to 120 on focus.

**S4. The dividers start in different places on the two platforms (M vs W, minor).** On macOS, the Translation card's divider starts 14 in, at x 267, while every other divider on the page starts at the text column. Windows starts this one at the text column. Code: `StylePage.swift` ~l.291 `CardDivider(inset: RowMetrics.inset)`. **Fix:** drop the `inset:` argument so that it uses the default text inset, which matches Windows and the Spelling card.

**S5. The signature glyph is oversized (M, minor).** Code: `StylePage.swift` l.235. **Fix:** use `pencil.line` or `hand.draw`, which fit in about 16 px, or scale the glyph to 0.8 locally.

**A4. Small details (minor).**
- **A line opens with "·" in the narrow Mail tile (M).** Picture: `narrow-en-apps.png`: "· Own clean-up preferences". **Fix:** join the parts with a non-breaking space before each "·" (`"\u{00A0}· "`) in the tile summary.
- **Real icons are smaller than the monograms (M live).** They are about 34 px against 40. **Fix:** draw `AppIcons` at `iconSide × 1.2` and clip to the frame, which offsets the icons' transparent margin.

## The design changes that would lift the score most

1. **Style: a hero head with the add field, and a ⋯ menu (9b design change 3, still open).** Put the "5 terms" figure, a 240-wide add field (Return adds) and a ⋯ menu for Import and Export on one line. The chip cloud then holds only chips, and the first card looks like Raycast or Things, not a form.
2. **Style: merge Writing style into the Clean-up card.** Make it a switch row at the card's foot ("Learn my writing style"), and drop the separate one-row section. That leaves four sections instead of five, with less grey repetition. Together with S3, the page shortens by about 120 px.
3. **Apps: one shared outline for the open tile and its card.** With A2 done, the tile's 1-pt hue ring and the card's hairline meet at the caret. That is the CleanShot/Arc "drawer" look, and it is what moves this page from 7.5 to 8.

## Settings check (2.14.1 → 9c)

- **Style:** all present.
  - Vocabulary: terms, add, remove, Import…, Export (with its menu).
  - Spelling: both switches.
  - Clean-up preferences.
  - Learn my writing style.
  - Snippets: empty state with Add Snippet.
  - Translation mode with its help.
- **Apps:** all present.
  - Add app (the head button and the low row).
  - Per app: Clean up with AI, Press Return/Enter after inserting, Spoken language, Layout (now chips, all 4 plus Default), Clean-up preferences for this app, the bundle ID or exe, and Remove.
  - Recommended settings: the switch and the 3 categories.
  - The help (?) buttons.
- **Can't verify** (no picture of the state):
  - Writing style turned on (Learn Now, Clear).
  - Translation turned on (Translate into, Language, Other…, Switch key).
  - Learned terms with Show all.
  - Snippets as trigger chips.
  - An empty Apps page.
  - Real icons on Windows.

## Keep or redo

- **Vocabulary & Style: KEEP.** Fix S1–S4, then make design changes 1–2. It does not need a redo; the shapes are right, and only the middle is too uniform.
- **Apps: KEEP.** The grid and the labelled card are now the right design. Fix A1–A3 for an 8 on macOS and about 7.5–8 on Windows.
