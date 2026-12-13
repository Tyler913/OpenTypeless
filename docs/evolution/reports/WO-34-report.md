# WO-34 report: Vocabulary & Style and Apps in the new look

*Worker, 2026-12-13. Branch `claude/wo-34`. Both platforms, in step. Neither the Swift nor the .NET toolchain is
available here, so neither platform was built: CI is the first build of this work. `python3 i18n/check.py`,
`python3 scripts/ci/test_design_tokens.py` and the `scripts/ci` unit tests (settings index included) pass.*

Files changed: `SettingsPages.swift` (only the `StylePage` block and its helpers: `StyleSection`, `TranslationSection`,
`NoteEditor`, `VocabularyChips`, `VocabularyChip`, `SnippetList`, `SnippetRow`, `SnippetEditor`, `LearnedTermRow`),
`AppsPage.swift`, `Pages/StylePage.cs`, `Pages/AppsPage.cs`, `i18n/strings.json` (7 keys appended, 2 of mine removed),
`TranslationsJSON.swift` (regenerated), `docs/DESIGN.md` (the Vocabulary chips bullet became the Vocabulary & Style
bullet, and an Apps bullet after it). Nothing in `DesignSystem.*` or another page's block.

## How the layout rules were applied

- Every row is a `CardRow` with an icon, on both platforms, so its divider starts at the text inset (50 / 56) on its
  own (macOS `CardDivider()`, Windows `SectionBody`).
- What belongs to a row (the chips under the vocabulary's first row, the style note and its buttons under the switch,
  an app's own preferences field under its title) sits **in the same item** with no line between, set in to the
  row's text inset. On Windows that item is a `StackPanel { row, panel }` added to the section as one element; on macOS
  a `VStack(spacing: 0)` (or simply no `CardDivider`). Landing still finds the row inside (`Descendants<CardRow>`).
- A panel that is not a row (a snippet's editor) keeps the rule `SectionBody` has for "a page's own panel": its line
  starts at the rows' inset; macOS writes `CardDivider(inset: RowMetrics.inset)` there so both match.
- A field of several lines is the platform's field look (macOS `NoteEditor`, Windows' standard bordered TextBox; the
  Windows editor was borderless and transparent before). Alone in a card it's set in by the rows' inset all round;
  under a row, at its text inset. `NoteEditor` no longer pads itself: its callers place it.
- Row buttons use `rowButton()` on macOS (Import…, Export, Learn Now, Clear, Show all, Add Snippet, the editor's
  Cancel/Save) and the standard `Button` on Windows.

## Before → after

Icons: macOS SF Symbol / Windows `Glyphs` name.

### Vocabulary & Style

| Section | Before | After |
| --- | --- | --- |
| Vocabulary | Chips (ink outline) with a rounded-border field, a full-width line, then small Import/Export buttons on a loose row | One item: a first row `textformat.abc` / `Font`, title = the count ("No terms yet", "1 term", "12 terms"), **Import…** and **Export** at its end; under its title (text inset, no line) the chips on the `tile` fill in a capsule, no outline; the add field the size of a chip (macOS: + and the text in a dashed hairline capsule, ink while focused; Windows: the TextBox with a chip's corners, chips 32 high to match it). The message about what was left out stays under the chips. |
| Spelling | Rows without icons on macOS; learned terms hand-built (headline term, caption, date, ✕) at a 16 inset; "Show all N" as a caption link | Use text around the cursor `text.viewfinder` / `ScanText`; Learn from my corrections `lightbulb` / `Lightbulb`; each learned term a row `character.book.closed` / `Dictionary` (the term, "heard as …" under it, the date and ✕ at the end, the ✕ named and with its tooltip on both); "N more" `list.bullet` / `List` with a **Show all** button. |
| Clean-up preferences (optional) | macOS: the field 12 in; Windows: a borderless transparent box | The field alone in its card, set in by the rows' inset (14 / 16) all round, in the field look. |
| Writing style | macOS no icon; the note in its own divided row, then a full-width line and small buttons | Learn my writing style `textformat` / `TextStyle`; while on, the note with **Learn Now**, **Clear** and the spinner under it, at the text inset, no line between. The footer (why a run gave nothing) unchanged. |
| Snippets | Empty: a row with the example and the button; otherwise hand-built rows (headline trigger, caption) and a full-width "+ Add Snippet" button at the end | Always a first row `text.insert` / `TextExpand`: the count ("No snippets yet" with the example under it, "1 snippet", "3 snippets") and **Add Snippet** (disabled while a new one is open). Each snippet a row `note.text` / `Page`: the trigger, what it inserts on one line cut at 60 characters, Edit and Delete; on macOS a click on the row still edits it, as before. The editor opens in place (unchanged in function; on macOS its expansion field is now `NoteEditor` and Save the prominent button, as Windows' accent Save). |
| Translation | macOS no icons; Windows Translate twice | Translation mode `translate` / `Translate` (its subtitle with the key kept: it says what the title can't); Translate into `globe` / `Globe` (Windows was Translate); Language `character.bubble` / `Language`; Switch key `shift` / `Shift`. |

### Apps

| Part | Before | After |
| --- | --- | --- |
| An app's first row | 12 between icon and name, 16 in, Windows button radius 8 | A row's geometry: the icon (or monogram) where a row's tile is (14 / 16 in, 8 / 12 to the text), name in `headline`, summary in `caption`, chevron, 52 / 56 high; Windows' pointer-over fill follows the card's corners (all four closed, the top two open). |
| Monogram | primary at 8 %, keycap radius (7 macOS, 5 Windows) | The rows' tile: `Brand.tile`, `Radius.tile` (7 both), 28. The providers' marks use it too (they call `AppMonogram` / `AppProfileCard.Monogram`). |
| Settings rows | macOS no icons; Windows Paragraph twice, Translate for language; dividers at 14 | Clean up with AI `sparkles` / `Sparkle`; Press Return/Enter after inserting `return` / `Enter`; Spoken language `globe` / `Language`; Layout `paragraphsign` / `Paragraph`; lines at the text inset. |
| The app's own preferences | A title with an always-shown "?" over a field | A row `text.bubble` / `Message` (its "?" on hover, as every row's), the field under it at the text inset, no line between; still dimmed / disabled while the app isn't cleaned up. |
| Footer | Bundle id and a small bordered (macOS) / standard (Windows) Remove | A line across the card, then on one line the bundle id in tertiary caption (one line, cut in the middle, selectable) and a quiet red borderless **Remove**. |
| Between cards | 24 on macOS (each card a page item), 8 on Windows | 12 on both, Recommended settings 24 below. |
| Add app | macOS at the end of the title; Windows a button under the cards | At the end of the title on both once there's an app (Windows' `Accessory`); before that, in the card that says there are none, as before. |
| Recommended settings | macOS no icons; the switch had "Light for chat and code, Polished for email" under it | Switch `wand.and.stars` / `Wand`, no subtitle (the rows under it say what each kind gets; the help says the rest); chat `bubble.left` / `Message`, email `paperplane` / `Send`, code `chevron.left.forwardslash.chevron.right` / `Code`, each with its apps under it. |

## Every setting's place

Vocabulary (terms, add, remove, import, export: CSV or text), Use text around the cursor, Learn from my corrections
and each learned term's ✕, Show all, Clean-up preferences, Learn my writing style, the note, Learn Now, Clear, every
snippet's edit/delete/add and its editor, Translation mode, Translate into, Language, Switch key; on Apps every
profile's five overrides, its preferences, Remove, Add app (running apps, Applications / a program), Recommended
settings. All are there, in the same order. Section and row titles in `SettingsIndex` are unchanged, so search and
landing find the same rows (`test_settings_index.py` passes). App profiles have no index entries of their own (the
index finds them through the page), so no landing into a collapsed card is needed.

## Strings

Added: "No terms yet", "1 term", "{0} terms", "{0} more", "Show all", "1 snippet", "{0} snippets" (eight languages).
Removed (no longer used): "Light for chat and code, Polished for email" (its meaning is in the rows and the help),
"Show all {0}".

## Build risks (no compiler here)

- macOS SF Symbols new to the app: `textformat.abc`, `text.viewfinder`, `character.book.closed`, `text.insert`,
  `character.bubble`, `text.bubble`, `bubble.left`, `sparkles` (a missing name draws nothing; it doesn't fail).
- macOS: `Capsule().strokeBorder(_:style:)` with `StrokeStyle(lineWidth:dash:)` and a `[CGFloat]()` / `[3, 2]` ternary;
  `TextField` with `.textFieldStyle(.plain)` and `.focused($fieldFocused)`; `CardRow(…) { EmptyView() }`;
  `.buttonStyle(.borderedProminent)`; `.onTapGesture(perform:)` on a `CardRow` holding buttons (the buttons should win).
- Windows: `_addTerm.CornerRadius` (Control.CornerRadius); `Border.ActualThemeChanged` with `(_, _)`;
  `Palette.Theme("SystemFillColorCriticalBrush")` for Remove's text (a standard WinUI theme resource; a hover state may
  draw its own foreground); the pattern variable `open` captured in a lambda in `RenderSnippets`; `line[..cut]`;
  `const double HeaderHeight = 56 - 2 * Space.S`; `Accessory = null` on the page (a set-only `UIElement?`).

## Not done / for the Judge

- Windows' `SectionBody` starts the line above any element that isn't a `CardRow` (or `FoldGroup`) at 16. That's why the
  snippet editor's line is at the rows' inset on both. A tiny additive hook in `DesignSystem.cs` (say, an attached
  "divider inset" a panel can set) would let a panel that belongs to a row take the text inset; not mine to add.
- The page-level DESIGN.md bullet (WO-32's "Native controls, laid out by the system") still names only General and
  Shortcut as being on the new look; Style and Apps now are too (`drawsCards`, from the round's phase-B commit).
- Clicking a snippet's row edits it on macOS only, as before (Windows never had it; a `Tapped` on a row that holds
  buttons risked firing with them).
- The Add app button keeps macOS' small chevron (it opens a menu); Windows' is a plain button, as before.
