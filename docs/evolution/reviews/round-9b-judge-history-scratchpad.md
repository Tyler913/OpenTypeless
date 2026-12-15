# Round 9b judge: History and Scratchpad (Ember Stage build, PR #92)

*Strict UI judge, 2026-12-14. NEW `/home/claude/shots/pr-92/`, OLD 2.14.1 `/home/claude/shots/main/`. I looked at en-light, en-light-used, en-dark, de-light/dark, fr-dark, zh-light/dark, at the default, `narrow-*` and `wide-*` sizes, plus macOS `*-live`. I cropped with PIL where the text was small. I changed no code.*

## Scores (2.14.1 → round 9)

| Module | macOS | Windows |
|---|---|---|
| History | 5.5 → **6.5** (better) | 6.0 → **6.0** (same: some gains, some regressions) |
| Scratchpad | 5.0 → **6.0** (better) | 5.0 → **5.5** (slightly better) |

**History, macOS.** Round 8's two worst problems are fixed. The wide window no longer has a dead 310 px strip, and the page uses Home's frame, so content runs x = 431–1390 on both pages (`wide-en-history.png` vs `wide-en-home.png`). The head is clean: a count line, one ink button, Export. The date in title2 with meta chips gives the detail a real header. The amber underlined insertion no longer reads as an error, and numbers follow the locale ("0,0006 $US", "90 Ko").

What holds it at 6.5:
- The floating bar is broken at the narrow size.
- At the default size the bar is icons only, where 2.14.1 had "Copy" and "Re-transcribe" labelled.
- Under a short dictation, about 60 % of the detail card is still empty.

**History, Windows.** The new head, the chips and the accent-bar selection are good. But:
- the date title is cut off at every size;
- the Recording split button is clipped at the narrow size;
- in dark mode the inserted word is black on brown;
- the bar stretches the whole pane width with a dead gap in the middle.

**Scratchpad, macOS (live).** It now has a glass toolbar, the title and "Edited 11:14 PM" as the window subtitle, Today/Earlier groups, a second-line preview and a capped reading column. But "New note" floats alone near the trailing pair. The title still repeats the note's first line. There is no dictation hint (Windows has one).

**Scratchpad, Windows.** Day groups and previews are new, and New Note moved into the editor header. Otherwise it is the 2.14.1 window: the editor pane runs into the right and bottom edges, and there is no card inset as in History.

## Must-fixes (visual defects)

1. **macOS: the text bleeds through the floating bar at the narrow size** (`macos/en-light-used-live/narrow-en-history.png`). "invite the design team" runs behind the Redo and Recording menus, and between the buttons, so neither is readable.
   - **Cause:** `FloatingActionBar` (`Components.swift` ~L582) is a bare `GlassEffectContainer`. Each button is its own small glass shape with no capsule behind it, and the two `Menu`s ignore `.buttonStyle(.glass)`, so they render as thin, see-through glass.
   - **Fix:** give the HStack a single `.glassEffect(.regular, in: Capsule())` (the spec's "Liquid Glass capsule"). Give the menus `.menuStyle(.button)` so `.buttonStyle(.glass)` applies to them. In `HistoryDetail.body` (`HistoryPage.swift` ~L596), add a 24 pt fade at the bottom of the ScrollView (`.mask(LinearGradient…)`) so lines dissolve rather than collide.
   - If `Components.swift` is off-limits, wrap the bar file-privately in `HistoryPage.swift`.

2. **Windows: the detail's date is cut off** (`windows/en-light-used/settings-en-history.png`: "Monday, December 14, 2026 10:…"; `narrow-en-history.png`: "Monday, December 1…"; `fr-dark/narrow-fr-history.png`: "lundi 14 décembre 2…", with the time lost entirely).
   - **Cause:** `HistoryPage.cs` ~L1078 uses `ToString("f")`, the long date with the weekday. macOS uses `.abbreviated` ("Dec 14, 2026 at 10:58 PM").
   - **Fix:** build the same abbreviated stamp as `PopoverWindow.Stamp`/`Abbreviated` (~L986–1010): abbreviated month, no weekday, then the `"t"` time. Never let the time be the part that gets cut.

3. **Windows: the Recording split button is clipped at the narrow size** (`windows/en-light-used/narrow-en-history.png`, `fr-dark/narrow-fr-history.png`). Its chevron half is cut at the border, so "Save recording…" looks unreachable.
   - **Cause:** `actionsHost` (~L1265) clips once tier 2 is still wider than `room`.
   - **Fix:** add a fourth tier that folds Redo and Recording into one "⋯" `DropDownButton`, or measure tier 2 including the SplitButton's secondary part and never apply a tier that doesn't fit.

4. **Windows: the inserted word is unreadable in dark mode** (`windows/en-dark/settings-en-history.png`, also `de-dark` and `zh-dark`). "Let's" is drawn in near-black on a brown tint.
   - **Cause:** in `ChangesView` (~L898) the `TextHighlighter` has no `Foreground`, so WinUI uses its default highlight text colour.
   - **Fix:** set `Foreground = Ui.Primary` (the theme's TextFillColorPrimary), and update it in the `ActualThemeChanged` handler too. macOS is fine (white on amber, amber underline).

5. **Windows: the bar is a stretched slab with a dead gap and doubled frames** (`windows/en-light-used/settings-en-history.png`). Bordered buttons sit inside a bordered acrylic bar. The bar runs 16 px from each card edge with empty space between the folder menu and Delete, and sits 8 px (`Space.S`) above the card's bottom where the spec says 16. macOS centres its buttons, so the two platforms differ.
   - **Fix** (~L1334–1338): set `HorizontalAlignment = Center` and `Margin = (0, 0, 0, Space.L)`. Use borderless `AppBarButton`-style buttons inside the acrylic, as the spec's `CommandBar` intends.

6. **Both platforms: the default size lost its labels** (`macos/en-light-used-live/settings-en-history.png`, `windows/en-light-used/settings-en-history.png`). At 960 × 660 the detail is about 400 pt wide, so `ViewThatFits` and `ChooseTier` fall to all icons. 2.14.1 labelled Copy and Re-transcribe at this size. See design change A.

7. **The storage size is shown twice** ("6 dictations · 90 KB" in the head, "90 KB · Recordings: 1 month" in the list footer, both platforms).
   - **Fix:** drop "· 90 KB" from the head (`head(_:)` ~L118 on macOS, and the head on Windows); the footer owns storage.
   - The footer's "Recordings: 1 month" is set in a primary, near-bold weight. Make it caption secondary, as the spec says.

8. **macOS Scratchpad: the "New note" button is stranded** (`macos/en-light-used-live/scratchpad-en.png`). It sits alone at x ≈ 662, next to Copy and Delete but not grouped with them, so it looks misplaced.
   - **Fix** (`ScratchpadWindow.swift` ~L597): put it at the sidebar's trailing edge with `[.flexibleSpace, newNote, .sidebarTrackingSeparator, .flexibleSpace, copy, delete]`, as Notes does with compose. Or group all three in one glass cluster.

9. **macOS Scratchpad has no dictation hint.** Windows sets `PlaceholderText "Hold {key} to dictate"` (`ScratchpadWindow.cs` L541); the macOS editor has none, so the platforms differ. Add the same overlay text in the macOS `ScratchpadEditor`. The editor already computes the cursor inset (~L377–385) for exactly this.

10. **The Scratchpad preview shows raw list markers on both platforms** ("12/12 11:24 PM - Check the demo set…").
    - **Fix:** strip a leading `-`, `*`, `•` or `1.` in `ScratchpadDays.preview` (Swift ~L546) and `Preview` (C# ~L506).

11. **Windows Scratchpad: the editor pane runs into the window's edges** (`windows/*/scratchpad-*.png`).
    - **Cause:** the card (~L336) has radius (8, 0, 0, 0) and a border on two sides only.
    - **Fix:** a full card with a 16 inset on the right and bottom and radius 12, matching History's detail card and the spec's "the editor on a card".

12. **Only in the CI pictures, not seen by users: the non-live macOS shots draw no glass buttons.** The History bar shows only the two menus, and the Scratchpad has no toolbar at all (`macos/en-light-used/settings-en-history.png`, `macos/en-light/scratchpad-en.png`). Only the `*-live` pictures can be judged for these controls.
    - The live `wide-*` pictures are 677 px tall instead of 1000 (`summary.md`).
    - The Windows `wide-*` picture is only 1028 px wide, so it doesn't test wide at all.
    - These are worth fixing in the harness (WO-42).

## Design changes that would lift the score most

**A. One "More" menu, so the default size keeps its labels** (both platforms). The bar would hold **Copy**, **Re-transcribe**, **⋯** and **Delete**. The ⋯ menu would hold Clean up again ›, Translate into ›, a divider, Show recording in Finder/Explorer and Save recording….
- Labelled, that is about 300 pt, which fits the 400 pt detail at 960 × 660. It also fixes must-fixes 3 and 6.
- Code: macOS `actions(_:)` (~L639) and `RedoMenu` (~L1165); Windows the `leading` panel (~L1185–1262).

**B. Fill the empty detail with a quiet "Details" list** under "What clean-up changed": the app it went to, the model, the release-to-text time (now hidden in a HelpTip), the profile, and Recommended.
- Two columns of caption key–value pairs. This is the data the spec's Keeps list already promises.
- It turns 60 % blank card into a reason to open History.
- Further out: a waveform scrubber across the detail header (round-9 bold idea 2) would lift History to 7.5+.

**C. Scratchpad titles that don't echo the body.**
- The list shows the first line once, as the title.
- A one-line note shows the date alone under it, with no repeat (that already happens).
- The preview line (second line, without list markers, must-fix 10) does the rest.
- Add Windows' "Hold Fn to dictate" placeholder on macOS (must-fix 9) and an inset editor card on Windows (11).
- With those, both platforms reach about 6.5.

## Settings and features against 2.14.1

Everything is still reachable:
- search;
- Export as CSV, JSON or Markdown;
- Transcribe File… (in the head and in the empty state);
- retention ("Recordings: 1 month ▾", the Keep recordings picker);
- storage size and its 1.9 MB/min tooltip;
- play;
- Changes / Raw transcript;
- Before snippets;
- Copy, Re-transcribe and Cancel;
- Redo clean-up and Translate;
- Show and Save recording;
- Delete with confirmation.

Scratchpad: the notes list, new (⌘N kept as a hidden button), copy, delete and autosave are all there.

Not a regression, but note: retention can't be set while History is empty (no footer), the same as in 2.14.1.

## Verdict

**KEEP both and polish.** The structure (head, list on the canvas, detail card with chips, floating bar) is right and matches the spec. What's wrong is finishing work: the bar's material and width, Windows date formatting, tiering and dark contrast.

Do must-fixes 1–5 and change A first. Then B for History, and 8–11 for the Scratchpad. After that, History should reach about 7.0–7.5 on both platforms and the Scratchpad about 6.5.
