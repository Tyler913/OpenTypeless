# Round 11a judge: History, and the app as a set (Home, sidebar, search, landing, HUD, light vs dark)

*Strict UI judge, 2026-12-19. NEW `/home/claude/r11shots/pr-95/`, baseline `/home/claude/shots/pr-92/` (2.15.0) and
`round-9c-judge-history-scratchpad.md` / `round-9c-judge-panel-onboarding-chrome.md`. I looked at History in en-light,
en-light-used, en-dark, de, fr and zh at the default, `narrow-*` and `wide-*` sizes, the macOS `*-live` set, and every
`search-*`, `landed-*`, `hud-*` and Home picture. I diffed pictures against pr-92 with PIL and measured edges, hairlines,
canvas colours and contrast. No code changed.*

## Scores (2.15.0 baseline → round 11a)

| Module | macOS Looks | macOS Usability | Windows Looks | Windows Usability |
|---|---|---|---|---|
| History | 7.0 → **7.0** | 7.0 → **6.5** | 6.5 → **7.0** | 6.5 → **6.5** |
| App as a set (Home + sidebar + sheets) | 7.5 → **7.0** | 7.5 → **7.5** | 6.5 → **6.5** | 7.0 → **7.0** |
| Search results / landing | 7.5 → **8.0** | 8.0 → **8.0** | 7.0 → **7.5** | 7.5 → **7.5** |
| HUD | unchanged (pass) | unchanged | unchanged (pass) | unchanged |

History is flatter and now looks like it belongs with the quiet sheets. But it gained three new defects: the footer is
truncated on both platforms, the macOS date is cut at the minimum size, and the macOS segmented control is green. It also
still carries four round-9c items. So macOS History is level on looks and down on usability. Windows gains a little,
because its old card frame was the weaker part.

## Verification results

**HUD: pass.** 152 of 168 `hud-*.png` are pixel-identical to pr-92. The other 16 are all `hud-working.png`:
- On macOS, only a 19 × 4 px box differs, the three "working" dots, which are captured at another frame of their animation.
- On Windows, 1 px differs.

The capsule itself is untouched.

**Home: pass, as intended.** The Home code (`HomePage.swift`, `HomePage.cs`) has no commit after 2.15.1 (`9e16e93`).
- With an empty library, Home is pixel-identical to pr-92 in all 9 scenarios.
- With sample data, Home differs only in two ways. The activity grid moved under the stats, which is 2.15.1's change, made after pr-92. The sample numbers and dates are relative to the run date.
- The one other difference is `windows/zh-light/wide-zh-home.png`: a 2 px column at x = 1024, which is the scroll indicator's shade.

**Sidebar: pass.** The sidebar strip is pixel-identical to pr-92 in 165 of 168 settings pictures. The 3 that differ are
`windows/*/settings-en-style.png`, at x = 225–228: the page's own edge, not the sidebar.

## History

### What works
- **The plain title.** The 24 pt title with its "?" and the two quiet filled buttons ("Export ⌄", "Transcribe File…") at its end matches the sheets exactly. At the default size the title's left edge is x = 261 (macOS, not live) and 273 (live, Windows), the same as General's.
- **The detail column.** It lost its card and is parted from the list by one 1 px hairline. It reads as part of the same sheet, which is the right call next to General.
- **The list.**
  - Each entry leads with its text, then "10:48 AM · 12s" in secondary grey. That is better than 2.15.0's time-first rows.
  - Day labels are quiet ("Today", "Yesterday") with a hairline under them.
  - The selected entry sits on the control fill with no card.
  - Hairlines are 232 on 251 in light and 38 on 21 in dark, the sheet's tokens.
- **Dark mode on both platforms.** It matches the mockup's colours (page #151515, hairlines #262626) and the insertion highlight is readable.
- **Windows.** The `SelectorBar` "Changes / Raw transcript" with its short underline is quieter than before. The bar still centres. German falls back to icons, as on macOS.
- **zh.** Nothing is truncated in the Chinese pictures (`zh-dark/settings-zh-history.png`). The footer "6 条听写 · 90 KB … 录音保存 1 个月" fits.

### MUST-FIX

1. **Both platforms: the list's footer is truncated at the default and minimum sizes.**
   - macOS shows "6 di… · 90…" (`macos/en-light-used-live/settings-en-history.png`, `narrow-en-history.png`, `en-dark-live`).
   - Windows shows "6 dictation…" (`windows/en-light-used/settings-en-history.png`) and "6 Diktate ·…" (`windows/de-dark/settings-de-history.png`).
   - The count and the size are the facts, and they lose to "Recordings: 1 month ⌄". Only `wide-*` shows them whole.
   - *Code:* macOS `HistoryPage.swift` `storageFooter` (~L203–245); Windows `HistoryPage.cs` `Footer()` (~L318) and `_storage` (~L279).
   - *Fix:* give the count and size priority: `.layoutPriority(1)` with `.fixedSize()` on macOS, and an `Auto` column on Windows. Then let the retention label shorten when it doesn't fit: `ViewThatFits` with "Recordings: 1 month" falling back to "1 month ⌄", with "Keep recordings" as the menu's title and tooltip. On Windows, switch the text in `SizeChanged`.

2. **macOS, minimum size: the date is cut to "Dec 19, 20… 10:50 AM"** (`macos/en-light-used-live/narrow-en-history.png`).
   - This is a regression. pr-92 fitted "Dec 15, 2026 12:04 AM" at the same size, but the sheet's 40 pt padding narrowed the detail column.
   - Windows still fits the whole date (`windows/en-light-used/narrow-en-history.png`).
   - *Code:* `HistoryDetail` header, `HistoryPage.swift` ~L551–560 (the day `Text` with `.truncationMode(.tail)`).
   - *Fix:* use a `ViewThatFits` that drops the year for a date in the current year ("Dec 19 · 10:50 AM") before it ever truncates. Do the same on Windows so the two stay alike.

3. **macOS (live): the selected segment is a filled green with white text**, both "Changes" in History and "Standard" in Models' clean-up control.
   - In dark it measures 2.47:1 (white on #63B58C), which fails AA. In light it is 3.6:1 (`macos/en-dark-live/settings-en-history.png`, `en-dark-live/settings-en-models.png`).
   - It is the loudest thing on the quiet sheet, louder than the switches.
   - Windows draws the same controls neutral (an underline in History, a grey pill in Models), so the platforms disagree.
   - The off-screen macOS pictures show it grey, so the non-live harness hides it.
   - *Code:* `.tint(Sheet.accent)` at `HistoryPage.swift` L79 and in `PageScaffold.sheetPage` (`SettingsWindow.swift`) reaches every `.pickerStyle(.segmented)` (History ~L883, Models, Style).
   - *Fix:* keep the green for switches only; the sheet switch already draws its own colours. Give segmented pickers a neutral look: `.tint(Sheet.primary.opacity(...))`, or better, one small `SheetSegmented` control with a control-fill track, a raised page-colour segment and primary text, used on both platforms.

4. **Both platforms: the list column has three left edges and two hairline lengths.**
   - At the default size on macOS, the title is at x = 261, but the search field, the row hairlines and the selection fill run 269–492, and the footer hairline runs 261–500.
   - On Windows: rows 275–510, search field 282–503, footer 273–512.
   - At wide on macOS, the column is 439, 447 and 439 (`macos/en-light-used/wide-en-history.png`).
   - The sheets put every hairline on one column edge and let a highlight reach 8 past it (General, `landed-*`).
   - *Code:* `HistoryPage.swift` `searchField` (~L262), `list` and `HistoryRow` (~L495–512) against `storageFooter`; Windows `HistoryPage.cs` list pane and `Footer()`.
   - *Fix:* put the search field, the day labels' hairlines, the row hairlines and the footer hairline all on the title's edge. Keep the row text inset as now. Let the selected fill reach 8 past the hairlines, as the landing highlight does.

5. **macOS, wide: History's column is not General's column.**
   - History starts at x = 439, General at 455 and Home at 431 (`wide-en-history.png`, `wide-en-general.png`, `wide-en-home.png`), so the title jumps 16 pt when you switch between History and General.
   - History uses `PageFrame.maxWidth` (960) with `Sheet.padding − Space.xxl`, while the sheets use `Sheet.columnMax` (912) + 2 × 40.
   - *Fix:* frame History with the sheet's own measure (`Sheet.columnMax + 2 * Sheet.padding`) so the History and settings titles line up at every size. Home's 8 pt offset is a separate matter (see the set section).

6. **Carried over from 9c and still open.**
   - **9c-1, harness: the Details list is still never drawn.** `seed_sample_data` (`scripts/ci/run_snapshots.py` ~L118) still writes no `timing`. So the detail column is still 45 % empty at the default size and about 65 % empty at wide (`macos/en-light-used/wide-en-history.png`), and the Details design can't be judged. Add the `timing` object from the 9c review to the newest sample.
   - **9c-4: the list still shows "A few things for the release: - Update the changelog - Tag th…"** (every `*-history.png`). Home's Recent already reads "release: · Update the changelog · Tag the build" through `recentLine` (`HomePage.swift` ~L1131). History doesn't use it: `HistoryRow.preview` (~L519) uses `onOneLine`, and Windows `Preview` (~L1063) uses `Formatting.OneLine`. *Fix:* move `recentLine` into a shared helper and call it in both places, and do the same on Windows.
   - **9c-2, Windows minimum size: no fade at the foot of the detail.** "Removed 4 words" is cut mid-glyph at the window edge (`windows/en-light-used/narrow-en-history.png`). Add the 24 px gradient from the 9c review (`HistoryPage.cs`, the detail's scroll row), filled from `Sheet.page`.
   - **9c-7, empty History: two identical "Transcribe File…" buttons**, one in the head and one in the empty state (`macos/de-light/settings-de-history.png`, `windows/*-light/settings-*-history.png`). The title no longer drops, which is good. Hide the head's button while the list is empty (`head`/`transcribeButton`, `HistoryPage.swift` ~L131–187, and the Windows equivalent).

### Nice-to-have
- The detail's date is title2 bold (about 20 pt) right under a 24 pt page title, so there are two headings in a row. 17 pt semibold would let the page title lead.
- A 16 pt fade at the list's foot above the footer. Today the last entry is cut mid-line ("review. I've addressed the c", live macOS).
- Once Details shows, judge whether a slim waveform under the facts is still needed (9c idea A).

### Settings reachability (History)
Every History feature is still visible:
- search; Export ⌄; Transcribe File…; retention (footer menu); count and size (footer, once must-fix 1 makes them readable);
- play; the facts (duration, words, cost); "What clean-up changed" with Changes / Raw transcript;
- Copy, Re-transcribe, ⋯ (Clean up again, Translate, Show and Save recording); Delete (red, in the live and Windows bars).

## The app as a set

### Does Home still fit next to the quiet sheets?
**Mostly yes, as a deliberate dashboard.** The type, the radii and the sidebar are shared. Home being the one page with
surfaces and the amber hero reads as a landing page, not as a stray. Three seams show when you switch Home ↔ any other page:

- **The canvas colour changes.**
  - macOS: Home is 243 in light and #1C1C1E in dark; every other page, History included, is 251 and #151515.
  - In dark on macOS, Home is now the only page lighter than the sidebar (#151517). The sheets merge with the sidebar as the mockup does; Home doesn't.
  - Windows: Home sits directly on the frame colour (243 / #202020). Every other page sits on an inset content layer with a rounded corner at (233, 33): 251 in light, #151515 in dark. So the content layer appears and disappears as you move between Home and History (`windows/en-dark/settings-en-home.png` against `settings-en-history.png`).
- **The left edge moves.** Home's cards start at x = 253 at the default size (the sheets at 261) and at 431 at wide (the sheets at 455).
- **Colour.** Home's gradient hero and orange bars are the only warm colour left in the app. That's fine for a stats page, but it makes the coloured sidebar tiles the next loudest thing (see below).

**Recommendation (needs the owner's OK, because Home is frozen).** Give Home the sheet's page colour (`Sheet.page`) as its canvas on both platforms, and on Windows put it on the same content layer. Keep everything else on Home pixel-identical. On the lighter 251 canvas, Home's white tiles need their existing 1 px edge in `Sheet.hairline`, which they already have on macOS. This is a background-only change, and it removes the most visible seam in the app.

### Is the sidebar consistent with the sheets?
It is unchanged, as briefed, and it works. But next to monochrome sheets with only green switches, the macOS sidebar's
nine coloured icon tiles are now the most colourful thing on every settings page. The liked mockup has monochrome
line glyphs and quiet group labels ("Settings", "AI").

A later round could offer the owner a monochrome sidebar glyph set: the tile's glyph in `Sheet.secondary`, with the
selected row in primary. On Windows, round 9c's must-fix A (dim Dark nav glyphs, about 3:1) is still open; a monochrome
set would fix it too.

### Search results (`search-*.png`): fine
- **macOS.** The results replace the sidebar list; each result shows a page tile, a title and a "General › Permissions" path.
- **Windows.** A flyout under the box, with an outline gear and the same two lines.
- **Both.** Clean in light and dark, and the de/fr paths fit.
- **Nice-to-have.** "Microphone" appears twice on both platforms: the Permissions row and the Microphone section ("General"). Label a section hit as a section, for example "Microphone · section", or rank it after rows.

### Landing (`landed-*.png`): fine, better than 2.15.0
- The landed row gets a soft fill that reaches 8 past the row ends, with no hard frame: "Language", macOS 251→232 and Windows #151515→#383838.
- On macOS the hairline above the toolbar edge appears once the page is scrolled.
- **Parity (General's judge).** In the landed General, macOS orders "Export… Import…" while Windows and the mockup order "Import… Export…". The number fields also differ: macOS "20 min" with a stepper, Windows a wide NumberBox with "min" outside it.

### Light vs dark across pages
- **Light is as good as dark on both platforms.**
  - The sheet is 251, the hairlines 232, the secondary text #6B6B6B and the switches #3E9B6E.
  - Nothing looks washed out, and the light `*-used` pictures show History and the sheets in use.
- **macOS dark matches the mockup almost exactly:** sidebar and page are both #151515-ish with one divider.
- **Windows dark differs from the mockup.** The title bar and nav pane are #202020 around a darker #151515 well, so the page reads as a sunken hole rather than one surface.
  - Possible fix, frame colour only (owner's call, because the sidebar is frozen): use `Sheet.page` for the nav pane and title bar in Dark.
  - Or lift the dark sheet to about #1A1A1A on Windows only.
- **Harness gap.** The macOS non-live pictures don't show the green segmented control (must-fix 3), the History bar's glass or the red Delete. Judge segmented controls from `*-live` until the harness draws them.

## Must-fix summary (ranked)
1. History footer truncated, both platforms (count and size lose to the retention label).
2. macOS narrow History date cut ("Dec 19, 20…"), a regression.
3. macOS green filled segmented controls: 2.47:1 in dark, and they disagree with Windows. From `.tint(Sheet.accent)`.
4. History list: three left edges and unequal hairlines; put them all on the title's edge.
5. macOS wide History column ≠ sheet column (16 pt jump).
6. Carry-overs from 9c: seed `timing` so Details shows; the list preview uses Home's `recentLine`; the Windows detail fade; the duplicate Transcribe File in empty History.

Owner decisions, not blockers:
- Home on the sheet's page colour and the Windows content layer.
- A monochrome sidebar glyph set.
- The Windows dark frame colour.
