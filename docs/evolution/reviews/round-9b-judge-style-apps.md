# Round 9b judge: Vocabulary & Style, Apps

Pictures read: `settings-*`, `bottom-*`, `narrow-*` for style and apps in en-light, en-dark, en-light-used, de-light, de-dark, fr-light, zh-light and zh-dark on both platforms, plus macOS en-light-live, en-dark-live and en-light-used-live, each next to its 2.14.1 twin in `shots/main`. I zoomed with PIL crops where text was small.

## Scores (2.14.1 → round 9b)

| Module | macOS | Windows | Verdict |
|---|---|---|---|
| Vocabulary & Style | 6 → **6.5** | 6 → **6.0** | Better head, same body. KEEP and polish |
| Apps | 6 → **6.5** | 6 → **6.0** | The grid is a real step up; the open card is worse in detail. KEEP and polish |

**Style.** The masthead, the "5 terms" figure, the white cards on the grey canvas and the plain row glyphs make the top look like an app, not a form. Below the first card it is still the 2.14.1 stack: Spelling, a large empty box, Writing style, Snippets and Translation, all grey rows of the same weight. Windows carries two of last round's defects unchanged. **Apps.** The tile grid with coloured marks is the most visible improvement in my modules. The detail card underneath has regressed: on macOS the pickers are centred in their frames and their edges no longer line up (2.14.1 had them right-aligned), and on Windows the fixed 160 combo boxes cut text off in the middle of a letter. Nothing at 8 yet.

## Must-fixes, Vocabulary & Style

1. **Large empty block in the middle of the page (both).** Picture: `en-light-used/bottom-en-style.png` (M y 120–280, W y 77–237). The paper card is about 160 tall and holds only one line of grey placeholder text. Code: `StylePage.swift` ~l.73, `NoteEditor(height: 120, paper: true)` plus `FeatureCardMetrics.padding`; `StylePage.cs` l.99–105. **Fix:** use 64 while the text is empty and not focused, and 120 once it has focus or text. Better: put the three examples under the field as tappable chips that add their text ("Never use bullet lists" …), so the card shows something.
2. **The translation header is too small to read, says the same thing twice, and looks active when the mode is off (both).** Picture: `bottom-en-style.png`, `bottom-de-style.png`. "→ English" is set in caption grey next to 22-pt keycaps, and the row under it says "press ⇧ Shift too". The header shows even while the mode is off. In English the subtitle reads "that dictation goes in translated", which isn't idiomatic. Code: `StylePage.swift` `TranslationSection` ~l.265–277; `StylePage.cs` l.225–228. **Fix:**
   - Set the target in `headline` primary, as §4.6 asks. If `Chord` takes no font, set the target beside it as a separate `Text`.
   - Use `.opacity(0.5)` on the header while `translationEnabled` is false.
   - Change the subtitle to "Hold the dictation shortcut and press {0} too to translate that dictation". This is a new key in `i18n/strings.json`.
3. **Two glyphs stick out of the glyph column (M).** Picture: `bottom-en-style.png`, zoomed. `translate` (about 26 pt wide) and `pencil.and.scribble` start about 6 px left of the other glyphs. Code: `StylePage.swift` l.223 and l.273, drawn by `CardRow` (`DesignSystem.swift` l.749). **Fix (page-local, without editing DesignSystem):** pick symbols that fit the 20-pt frame, for example `character.bubble` for Translation mode (and `textformat.abc` for Language) and `signature` for Learn my writing style. Or ask WO-37's owner to give `CardRow` a `.frame(width: 20).scaledToFit()` on the image.
4. **The "Add a term" box doesn't match macOS (W).** Picture: `windows/en-light-used/settings-en-style.png` y 320–350. macOS shows a dashed "+ Add a term" capsule; Windows shows a bare underlined TextBox, 180 wide. Code: `StylePage.cs` l.20 `_addTerm`. **Fix:** make it 28 tall with `CornerRadius 14`, a 1-px dashed or `CardStroke` border, no bottom accent, and a leading `Glyphs.Add` in the placeholder row, so it reads as the next chip.
5. **The Import and Export arrows still read as Tab keys (W).** Picture: `settings-en-style.png` (W), zoomed: →| and |→. This was flagged in round 9 and is unchanged. Code: `StylePage.cs` l.27 and l.449. **Fix:** use the Download (E896) and Share (E72D) glyphs, which match macOS's tray-in and tray-out.
6. **Uneven icon-to-label gaps (M, minor).** Picture: `zh-light/settings-zh-style.png`. The gap is about 16 px in Import and about 6 px in Export, because a `Button` `Label` and a `Menu` `Label` are spaced differently. Code: `transferButtons` ~l.101. **Fix:** build both labels as `HStack(spacing: Space.xs) { Image(systemName:); Text() }`.

## Must-fixes, Apps

1. **Ragged picker edges in the open app's card (M, a regression).** Picture: `en-light-used/settings-en-apps.png`, zoomed.
   - The pickers are 136, 122, 160 and 138 wide, and their right edges sit at 885, 878, 897 and 886. Each picker is centred in its 160 frame.
   - Code: `AppsPage.swift` `AppProfileCard` l.383, 406 and 419, and `OverridePicker` l.579 (`.frame(width: ColumnWidth.short)`).
   - **Fix:** use `.frame(maxWidth: .infinity, alignment: .trailing).wideColumn()` for all four, which gives the 280 that §4.7 asks for. At the very least, use `.frame(width: ColumnWidth.short, alignment: .trailing)`.
2. **Picker values cut off (both; on Windows hard-clipped).**
   - **Pictures:**
     - macOS: "Default (Auto-dete…", `settings-en-apps.png`.
     - Windows, en: "Default (Auto-det", cut in the middle of a letter, `windows/en-light-used/settings-en-apps.png`.
     - Windows, fr: three of the four boxes are cut ("Par défaut (Légère", "(Détect", "(Discus"), `windows/fr-light/settings-fr-apps.png`.
     - Windows, de: the same, `narrow-de-apps.png`.
   - **Code:** `AppsPage.cs` l.525, 540, 556 and 574, `Width = ColumnWidth.Short`.
   - **Fix:** `ColumnWidth.Wide` (280) on both platforms, the same as fix 1, plus an `ItemTemplate`/`SelectionBoxItem` `TextBlock` with `TextTrimming = CharacterEllipsis` so that anything that is still too long ends in "…".
3. **The open card isn't visibly tied to its tile (both).** The card sits 16 below the tiles and has no caret (§4.7). The open tile's 2-pt ink ring reads as keyboard focus, not as the selected tile. Picture: `settings-en-apps.png` (both). Code: `AppsPage.swift` `appGrid` l.63 (`spacing: Space.l`) and `AppGridTile` l.205; `AppsPage.cs` l.148–149. **Fix:**
   - Use an 8 gap between the tile row and the open card.
   - Draw a 6-pt caret on the card's top edge under the open tile's centre: a triangle in `surface.card` with the hairline.
   - Give the open tile a hue-tinted fill (`Monogram.hue` at 8 %) and a 1-pt ring.
4. **The per-app note is an empty bordered box with no placeholder (both).** Picture: `settings-en-apps.png`. It also has a different look from the paper card on the Vocabulary & Style page. Code: `AppsPage.swift` l.433 `placeholder: ""`; the matching `Editor(...)` call in `AppsPage.cs` ~l.440. **Fix:** use the placeholder "e.g. “Use a more formal tone”" and the same field style as Style.
5. **The Add app tile sits on a row of its own (both).** Picture: `bottom-en-apps.png` (both). After the open card, a 96-tall dashed tile takes one third of a row and leaves two thirds empty, and it repeats the masthead's Add app button. Code: `appGrid` l.61 (`+ [AppGridItem.add]`); `AppsPage.cs` l.183–193. **Fix:** when the add tile would start a new row, draw it as a 44-tall full-width dashed row ("+ Add app"), or leave it out while an app is open.
6. **The Recommended settings lists still wrap to three lines (both, carried over).** Picture: `bottom-en-apps.png`, "Chat apps". Code: `RecommendedAppsSection` l.530–565; the matching rows in `AppsPage.cs` ~l.257. **Fix:** one line with `lineLimit(1)` and `.truncationMode(.tail)`, the full list in a tooltip, or "Slack, WeChat, QQ +11".
7. **No picture shows the real app icons (both, test gap).**
   - `AppIcons.icon` returns nil whenever `UISnapshots.active` is set, the live run included: `AppsPage.swift` l.292, `AppsPage.cs` l.695.
   - So the hero's main idea has never been seen. The live picture shows an "M" tile for Mail, though Mail is installed.
   - **Fix (WO-42):** allow the lookup in `*-live` runs, where com.apple.mail and com.apple.Terminal exist. On Windows, add Terminal (wt.exe) to the sample.
8. **The masthead glyphs differ (W vs M).** Windows uses an outlined "apps add-in" glyph, a 2 × 2 grid with one square tilted; macOS uses a filled 2 × 2 grid. Picture: `windows/en-light-used/settings-en-apps.png` (zoomed). Code: `SettingsPage.Apps.Glyph()`, which is chrome and not mine. **Fix:** use a filled Apps glyph, as §4.0 asks for the filled variant.

## Design changes that would lift the score most

1. **Apps: build the detail card as §4.7 specifies.** That means a two-column grid with caption labels over 280 pickers, and Layout as chips (Default (Chat) · Natural · Chat · Light structure · Email). The card would drop from about 345 to about 200 tall, the ragged right column and the clipping would go away (fixes 1–2), and the card would look designed rather than like a 2.14.1 row list.
2. **Style: give the rest of the page its own shapes, not grey rows.**
   - Snippets as "trigger chip → expansion", as §4.6 specifies.
   - Clean-up preferences with example chips (fix 1).
   - Translation as one card: the large chord, then "→ English" in headline, with the switch at the right of that same line.
   - Together, these make the page about 30 % shorter and give each section its own form.
3. **Style: move "Add a term" into the hero's head** (240 field at the right, Return adds; Import and Export in a "⋯" menu), as §4.6 specifies. The head would carry the stat, the field and the menu, and the chip cloud under it would hold only chips.

## Settings check (2.14.1 → 9b)

- **Style:** all present.
  - Vocabulary: terms, add, remove, Import…, Export (CSV or text).
  - Spelling: Use text around the cursor; Learn from my corrections, with the learned terms and Show all.
  - Clean-up preferences.
  - Writing style: the switch, with the note, Learn Now and Clear when it's on.
  - Snippets: add, edit, delete.
  - Translation mode, and while it's on, Translate into, Language (Other…) and Switch key.
  - The help (?) buttons are all there.
- **Apps:** all present.
  - Add app (the head button and the tile).
  - Per app: Clean up with AI, Press Return/Enter after inserting, Spoken language, Layout, Clean-up preferences for this app, the bundle ID or exe, and Remove.
  - Recommended settings: the switch and the three categories.
  - The page's help (?).
- **Not visible in any picture** (it depends on state, so I couldn't verify how it looks): Writing style turned on, Translation turned on, an empty Apps page, and learned terms.

## Keep or redo

- **Vocabulary & Style: KEEP.** The hero and masthead work. Polish fixes 1–5, then design changes 2–3.
- **Apps: KEEP the grid; REBUILD the detail card** as the spec's two-column labelled grid with a caret (design change 1). Don't add more rows.
