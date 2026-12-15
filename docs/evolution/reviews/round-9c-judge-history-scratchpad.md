# Round 9c re-judge: History and Scratchpad (fixed build 58f8f2c, WO-45)

*Strict UI judge, 2026-12-15. NEW `/home/claude/shots/pr-92/`, OLD `/home/claude/shots/main/`. Looked at en-light, en-light-used, en-dark, de-light/dark, fr-dark, zh-dark/light at the default, `narrow-*` and `wide-*` sizes, plus macOS `*-live`. Cropped the bars, highlights and Scratchpad corners with PIL. No code changed.*

## Scores (2.14.1 → 9b → 9c)

| Module | macOS | Windows |
|---|---|---|
| History | 5.5 → 6.5 → **7.0** (better) | 6.0 → 6.0 → **6.5** (better) |
| Scratchpad | 5.0 → 6.0 → **6.5** (better) | 5.0 → 5.5 → **6.0** (better) |

**History, macOS (live).**
- The bar is now one opaque glass capsule: Copy, Re-transcribe, ⋯, divider, red Delete. Nothing bleeds through it at the narrow size (`en-light-used-live/narrow-en-history.png`).
- At the default size it is labelled again and centred (`settings-en-history.png`).
- The date keeps its time ("Dec 15, 2026 12:04 AM"). The head reads "6 dictations" only, and the footer owns storage in caption grey.
- Two things hold it at 7: the detail card is still 35 % empty at the default size and 50 % at wide, and the new **Details list never appears in any picture** (see must-fix 1). So change B can't be judged and gives nothing yet.

**History, Windows.**
- The 9b defects are gone. The date is "Dec 14, 2026 11:48 PM" everywhere, including "14 déc. 2026 23:47" at the narrow size in French.
- The dark-mode insertion is readable (`en-dark`, `de-dark`, `zh-dark`). The bar is centred, quiet, 16 above the card and labelled in en and zh.
- The narrow French bar holds all four controls (`fr-dark/narrow-fr-history.png`).
- What's left: no fade under the bar, so the visible text is cut mid-glyph at the card's scroll edge (narrow, must-fix 2). German falls to icons at the default size ("Kopieren / Erneut transkribieren" don't fit), where macOS German does the same, so it is at least consistent.

**Scratchpad, macOS (live).** New note now sits at the sidebar's trailing edge, as Notes has it. The previews drop list markers ("Check the demo setup"). Copy and Delete are one glass pair, top right. It is still a bare canvas: there is a scroller track beside a two-line note, and the groups are only "Today / Earlier".

**Scratchpad, Windows.** The editor is now a real card (radius 12, stroke, 16 right and bottom), which is the biggest single gain. But the list's selection runs to 4 px from the window's left edge while the card keeps 16 on the right. The card's top sits about 33 px under the caption, hugging it. And the gutter between list and card is only about 5 px, so the left half looks unfinished next to the right.

## Round-9b must-fixes: status

| # | 9b must-fix | Status |
|---|---|---|
| 1 | macOS text bleeding through the bar | **Done**: one capsule, menus styled. The 24 pt fade is in, but the bar still covers lines 2–3 at the narrow size until scrolled (acceptable for a floating bar). |
| 2 | Windows date cut off | **Done** at every size and locale. |
| 3 | Windows Recording split button clipped | **Done** (moved into ⋯). |
| 4 | Windows insertion unreadable in dark | **Done**. |
| 5 | Windows stretched bar, doubled frames | **Done**: centred, quiet buttons, `Space.L` above the card. |
| 6 | Default size lost its labels | **Done** in en, fr and zh. In de it is all icons on both platforms (fine). |
| 7 | Storage shown twice | **Done**. |
| 8 | macOS New note stranded | **Done**. |
| 9 | No dictation hint on macOS | **Not verifiable**: the seeded note isn't empty and no empty-note picture exists. The worker says the hint was already there. |
| 10 | Raw list markers in Scratchpad previews | **Done**. The History list still shows "release: - Update the changelog - Tag…" (see must-fix 4). |
| 11 | Windows editor runs into the edges | **Done** on the right and bottom; the left and top are still off (must-fix 3). |
| 12 | Harness | **Not done**. The live `wide-*` pictures are 677 px tall, the Windows `wide-*` is 1028 px wide, and the non-live macOS pictures draw no capsule and no Scratchpad toolbar. |

## Must-fixes (round 9c)

1. **Both platforms (harness): the Details list is never drawn, so the biggest 9b design change is invisible.**
   - **Cause:** `seed_sample_data` (`scripts/ci/run_snapshots.py` ~L130) writes a `session.json` with no `timing`, and `HistoryDetails.rows` (`HistoryPage.swift` ~L1302; same on Windows) returns `[]` for a nil timing.
   - **Fix:** add `"timing": {"delivery": "pasted", "delivered": 1.4, "transcription": 0.9, "polish": 0.5, "polishFirstToken": 0.2, "polishModel": "gpt-4.1-mini", "usedContext": true}` to the newest sample (and a shorter one to two others). Re-judge then: Details is the change that should fill the 35–50 % blank card.

2. **Windows History, narrow: the text is cut mid-line at the card's scroll edge, with no fade** (`windows/en-light-used/narrow-en-history.png`, `fr-dark/narrow-fr-history.png`: "3, and, uh, invite the design team." loses its descenders).
   - macOS masks a 24 pt fade here; Windows doesn't.
   - **Fix:** in `HistoryPage.cs` ~L1418, put a 24 px `Rectangle` in row 2, bottom-aligned, `IsHitTestVisible=false`, filled with a `LinearGradientBrush` from transparent to the card's fill (`Card` background, swapped on `ActualThemeChanged`). Place it under `floating` in z-order, matching macOS' `.mask`.

3. **Windows Scratchpad: the left half doesn't match the inset card** (`windows/*/scratchpad-*.png`).
   - The selection pill runs from x = 4 to 236, against the card's 16 on the right.
   - **Fix** (`ScratchpadWindow.cs`):
     - give the list `Padding (Space.S, 0, Space.S, Space.S)` at ~L201;
     - give the card `Margin (Space.S, Space.XS, Space.L, Space.L)` at ~L346, so the gutter is 8 and the card clears the caption;
     - left-align the "Today/Earlier" captions and row text to the same 16 px inset as the caption's "Scratchpad".

4. **Both: the History list flattens bulleted dictations into "release: - Update the changelog - Tag…"** (every `*-history.png`).
   - `onOneLine` (Swift `HistoryRow.preview` ~L500) and `Formatting.OneLine` (C# `Preview` ~L1035) join lines with a space.
   - **Fix:** join with " · " and drop each line's list marker with the existing `ScratchpadDays.withoutListMarker` / `WithoutListMarker` rule. The row would read "A few things for the release: · Update the changelog · Tag the build".

5. **Both Scratchpads: "Earlier" lumps yesterday in with last week, unlike History's Today / Yesterday / "Sun, Dec 13".**
   - Rows then repeat "Yesterday 11:28 PM" under "Earlier", and dates read numeric ("12/13 12:28 AM", "13.12 00:10"), where History reads "Sun, Dec 13".
   - **Fix:** use History's day-grouping helper in `ScratchpadDays.groups` (Swift ~L535) and `ScratchpadWindow.cs` ~L394–449, and show only the time in each row, as History does.

6. **macOS Scratchpad: an empty vertical scroller track beside a two-line note** (`*-live/scratchpad-en.png`, x ≈ 770, full height).
   - **Fix:** set `scrollView.autohidesScrollers = true` on the editor's `NSScrollView` (`ScratchpadEditor`, `ScratchpadWindow.swift` ~L377). The same chunky track shows on the History list in the live pictures. That may only be the CI Mac's "always show scroll bars" setting, so check before you change it.

7. **Both, empty History: two identical "Transcribe File…" buttons**, one ink in the head and one in the empty state (`macos/en-light-live/settings-en-history.png`, `windows/de-light/settings-de-history.png`).
   - The title also drops 8 pt when the count line is gone.
   - **Fix:** hide the head's button while the list is empty, or keep the head's and drop the empty state's. Keep the head's height fixed by reserving the count line.

## Design changes that would lift the score most

- **A. Details, then a waveform.** Once must-fix 1 shows Details, judge whether it fills the card.
  - If it still leaves space, put a slim waveform scrubber under the chips (9b's idea 2; the recording is already there for the play button).
  - That plus Details is the path to 7.5–8 for History.
- **B. A Scratchpad that looks like an app, not a text field.** Things and Bear are the models here:
  - a large title line in the editor (the first line set in title3 weight, the rest in reading);
  - a word count and "Edited …" in the footer, not the toolbar;
  - the dictation hint visible in a new note.
  - On Windows, also apply must-fix 3. Both would then reach about 7.

## Settings against 2.14.1

Nothing is missing:
- search; Export (CSV, JSON, Markdown); Transcribe File; retention ("Recordings: 1 month ▾"); storage size;
- play; Changes / Raw transcript; Before snippets;
- Copy, Re-transcribe, Cancel; Clean up again and Translate (now inside ⋯); Show and Save recording (⋯); Delete.

The Redo button's own tooltip was removed with the button. Its menu items keep their labels.

The timing HelpTip beside the chips was removed in favour of Details, which isn't visible in any picture (must-fix 1). I can't confirm from pictures that the timing info is still reachable. The code shows it is (`HistoryDetails.rows`).

The Scratchpad still has: notes list, new note, copy, delete, autosave.

## Verdict

**KEEP both and polish.** The fixes landed cleanly: every 9b visual defect except the harness is resolved on both platforms. Next:
- Fix the harness seed (1) so Details can be judged.
- Finish the Windows edges (2, 3).
- Give the Scratchpad more character (B).
