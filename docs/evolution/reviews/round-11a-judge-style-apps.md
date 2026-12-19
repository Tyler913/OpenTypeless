# Round 11a judge: Vocabulary & Style, Apps ("quiet sheet", PR #95 build)

Pictures read: `settings-*`, `bottom-*`, `narrow-*` and `wide-*` for style and apps in en-light, en-dark, en-light-used, de-light, de-dark, fr-light and zh-light, on both platforms. I also read the macOS live shots (en-light-live, en-dark-live, en-light-used-live) and the 2.15.0 twins in `shots/pr-92`. I measured colours and edges with PIL, and checked against the liked mockup (`round11-general-liked.png`) and against `design-direction-round11.md` §1–§4.

Note on the macOS CI pictures: the pictures that aren't live are drawn without the title bar, so the title sits about 25 pt from the top. In the live shots it sits about 65 pt from the window top, which matches the mockup's placement. I judged title placement on the live shots. The non-live pictures also draw TextField prompts too dark. "Add a term" measures 60/210 there, against 155 in the live dark shot. I don't count that against the page.

## Scores (2.15.0 baseline → 11a)

| Page | Platform | Looks | Usability | Verdict |
|---|---|---|---|---|
| Vocabulary & Style | macOS | 7.0 → **7.5** | 7.0 → **7.5** | Clearly calmer. The strength control and its example are a real gain. Vocabulary as rows costs some density. KEEP |
| Vocabulary & Style | Windows | 6.5 → **7.0** | 6.5 → **7.0** | Same layout, but dark placeholders still read as typed text (9c S2 is still open) |
| Apps | macOS | 7.5 → **8.0** | 7.5 → **7.5** | The best fit of the sheet idea so far: profiles as rows that fold open in place. KEEP |
| Apps | Windows | 7.0 → **7.5** | 7.0 → **7.5** | Close parity. Same dark-placeholder issue |

## What works

**Both pages**
- The tokens are exactly on spec on both platforms:
  - Hairline: #262626 dark, #E8E8E6 light.
  - Page: #151515 / #FBFBFA.
  - Control fill: #212121 / #EFEFEE.
- Hairlines are 1 px, with no double lines. The first hairline sits under the section label.
- One left edge (x 261 mac, 273 Windows) holds the title, the section labels and the row titles. Fold rows step in exactly 16.
- The quiet green switches match the mockup.
- The masthead tiles and subtitle paragraphs are gone, and the pages finally look like the General mockup the owner liked.
- Light mode is as clean as dark. The grey page with white cards of 2.15.0 is gone, and nothing looks washed out.
- German, French and Chinese show no truncation or clipping anywhere on either page. "Standard (Automatisch erkennen)", "Par défaut (Détection auto)" and "Textbaustein hinzufügen" all fit.

**Vocabulary & Style**
- Two columns from 860 (`wide-en-style`): words on the left, how it's written on the right, as the brief asks.
- The new **AI clean-up** section is the most useful change: a segmented control for the four strengths, a one-line summary, and a Before/After sentence with the dropped words struck through. That is the Wispr/Superwhisper idea from the research, and it brings the level onto the page where people look for it.
- The Add-a-term field is a single quiet bar. Snippets' empty state is one tidy row.

**Apps**
- The 2.15.0 tile grid and floating card is now a list. Each app is a row (monogram, or the real icon in the live shots: Mail, Terminal) with a one-line summary of what its profile changes. The open app folds its settings in underneath, 16 in, and the fold is closed by the bundle-ID / Remove row. It reads instantly and has none of the 9c caret or outline problems (A1–A3 are moot now).
- Every picker sits right-aligned on a shared right edge, like the mockup.
- Recommended settings reads like General.

## MUST-FIX

**S1. Windows: placeholders in dark mode are nearly white (W).** Pictures: `windows/en-dark/settings-en-style.png` ("Add a term", y 148), `windows/en-dark/bottom-en-style.png` ("Your own rules…", y 366), `windows/en-dark/bottom-en-apps.png` ("e.g. “Use a more formal tone”", y 200), and the same in de-dark ("Begriff hinzufügen").
- Measured text is 205 on the 33 fill. Real terms are 237, and macOS live is 155.
- An empty field looks filled. This was 9c S2 and it is still open.
- Code: `windows/.../UI/DesignSystem.cs`, `Sheet.PageResources` (~l.301–316) sets the TextControl background and border but no placeholder brush.
- **Fix:** add `Set(Of(Secondary), "TextControlPlaceholderForeground", "TextControlPlaceholderForegroundPointerOver", "TextControlPlaceholderForegroundFocused", "TextControlPlaceholderForegroundDisabled")`. One line, and it fixes every sheet field on every page.

**S2. The example sentence is identical for Light and Standard (both).** Picking Light or Standard shows the same "After" line ("So I think we should ship it Friday."), so the example, which is the point of the section, doesn't tell the two levels apart.
- Code: `StrengthSection.result(_:)` in `macos/.../StylePage.swift` ~l.329 (`default: return UiLines.strengthSampleLight`), the Windows twin in `StylePage.cs` ~l.693–700, and the samples in `Components.swift` l.886–888 / `Components.cs` l.1023–1025.
- **Fix:** add a `strengthSampleStandard`, so each level differs visibly in its last step. For example:
  - Light: "So I think we should ship it Friday."
  - Standard: "I think we should ship it Friday."
  - Polished: "Let's ship it on Friday."
- Also look at the Standard diff, which reads "~~um so~~ So I think…". A case-only change shows as a strike plus a re-added word. Have `CleanupDiff` treat "so"→"So" as kept, or start the raw sample with "so um", so that it doesn't stutter.

**A1. macOS: an empty Apps note shows a scroller track (M, live).** Pictures: `macos/en-light-used-live/settings-en-apps.png` and `en-dark-live/settings-en-apps.png`, a grey bar at x 885–895, y 405–465 inside the empty "Clean-up preferences for this app" box. It looks broken for every mouse user.
- Cause: `AppsPage.swift` `SheetTextArea` (~l.555) is a second TextEditor wrapper that lacks `OverlayScrollers`, which only `StylePage.swift`'s `NoteEditor` uses (it is `private` there, l.577).
- **Fix:** move `OverlayScrollers` to `DesignSystem.swift` (internal) and add `.background(OverlayScrollers(focused: focused))` to `SheetTextArea`. Better still, drop `SheetTextArea` and use `NoteEditor` on the sheet. The two fields also set their text at different insets (Style's text is 13 in from the fill edge, Apps' is 9), which is visible when you switch pages. One component fixes both.

**A2. "Add app" uses the same chevron as an open app (both).** Pictures: `settings-en-apps.png` (mac y 113 / Windows y 148). "Add app" ends in ⌄, and so does the open Slack row, while the closed Mail and Terminal rows end in ›. Add app reads as already expanded.
- Code: `AppsPage.swift` ~l.141 (`chevron.down`) and the `AppsPage.cs` add row (~l.216–240).
- **Fix:** give the menu row the pop-up's own `chevron.up.chevron.down` (Windows: the ComboBox glyph E70D at the pop-up's size), or drop the chevron and use the secondary "+" as its only cue. ⌄ and › then mean open and closed, and nothing else.

**A3. At wide sizes the title jumps between pages (M, cross-page).** Picture: `macos/en-light/wide-en-apps.png`. The title sits at x 592, against 456 for General, Shortcut and Style at the same window size. Models and Providers also sit at about 590.
- Going General → Apps moves every edge 136 pt. Apps also uses 640 of a 1380-pt area, which leaves two thirds of the window empty.
- Code: the `PageScaffold.sheetPage` width (`SettingsWindow.swift` ~l.975, `Sheet.singleColumnMax` vs `Sheet.columnMax`).
- **Fix, either of two:**
  - Lead-align a single-column page's 640 column at the left edge of the 912 frame, so the titles never move.
  - Or give Apps two columns from 860 as well: App profiles on the left, Recommended settings on the right, with the open profile folding in the left column.

  The second also uses the space. Do the same on Windows (`SettingsPage.cs` / the sheet column there), although Windows' wide shot is clamped at 1028 and doesn't show it.

## Nice-to-haves

1. **Empty clean-up preferences box (both, 9c S3 still open).** `collapsedHeight: 64` (`StylePage.swift` l.58, `StylePage.cs` ~l.111) leaves about 2 blank lines under the placeholder (`bottom-en-style.png` y 360–422). Use 36–40. It still grows to 120 on focus.
2. **Writing style is a one-row section.** Fold "Learn my writing style" into AI clean-up as its last row (it is a clean-up behaviour). The right column then drops one label and one hairline block, and reads as one story: level, example, learn my style, my own rules.
3. **Translation section order.** The keycap line "Fn + ⇧ → English" sits as an untitled row above the switch it belongs to. Put the switch first and the keycaps either under its description or as a folded row 16 in that shows when the switch is on (or stays faded when off, as now).
4. **Export has hidden options on macOS (parity).** Windows shows a chevron on Export (CSV or plain text), but the macOS `Menu` is `.fixedSize()` with no indicator, so mac users can't tell there's a choice. Add `.menuIndicator(.visible)`, or use `SheetPopUp`'s chevron.
5. **Segmented control parity (verify live).** In the CI pictures, the macOS selected segment is a darker grey (202 on a 239 track, like a pressed button), while Windows draws a white raised pill. If live macOS shows the same, give both one look: selected = page colour (#FBFBFA / #2A2A2A) with a hairline, unselected = control fill. Also, in German "Ausgefeilt" has only about 6 px of padding in its segment (`de-dark/bottom-de-style.png`). Let segments size to their text plus 12 each side.
6. **Vocabulary density.** Twelve full-width 37-pt rows with nothing on the right reads as an empty table once someone has 10 or more terms, and the remove ✕ only appears on hover (the 2.15.0 chips showed it). Keep the rows, but show the ✕ in tertiary at all times (it is the row's only control), or show the term count in the section label ("Vocabulary · 5") and drop the separate "5 terms" row title, so Import and Export sit on the add row.
7. The row "?" tips only show on hover (Layout, Spelling, Learn my writing style). That is fine and consistent with General, but the section-level "?" are always visible. Make sure Settings search still lands on and reveals them.

## Settings check (2.15.0 → 11a)

- **Style:** all present, plus one more.
  - Vocabulary: add, remove (on hover), Show all past 12, Import…, Export (both formats).
  - Spelling: both switches, plus learned terms with Show all (in code; no picture has any).
  - Snippets: empty state with Add Snippet.
  - **AI clean-up strength:** new here, the same setting as Models' and Apps' override.
  - Writing style: the switch, with Learn Now and Clear when on (in code).
  - Clean-up preferences, with the 3 example chips.
  - Translation mode, with keycaps and help.
- **Apps:** all present.
  - Add app (menu row).
  - Per app: Clean up with AI, Press Return/Enter after inserting, Spoken language, Layout (now a pop-up with all four layouts plus Default, with glyphs in the menu), the app's own clean-up preferences, the bundle ID or exe, and Remove.
  - Recommended settings: the switch and the 3 categories.
  - The help tips.
  - The Layout chips became a pop-up. That is fine on the sheet, and the help still explains each layout.
- **Can't verify** (no picture): Writing style on, Translation on, learned terms, a snippet list, an empty Apps page, real app icons on Windows.

## Keep or redo

- **Vocabulary & Style: KEEP.** S1 and S2, then nice-to-haves 1–3, should take it to about 8.
- **Apps: KEEP.** A1–A3 put it at 8–8.5 on both. It is the template the other list pages (Providers, Models) should follow.
