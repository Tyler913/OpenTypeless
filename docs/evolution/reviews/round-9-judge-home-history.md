# Round 9 judge: Home, History, Scratchpad (OpenTypeless 2.14.1)

*Visual-design judge, 2026-12-14. Pictures: `/home/claude/shots/main/{macos,windows}/<scenario>/`. I looked at en-light-used (the main one), en-light (empty), en-dark, en-light-live (macOS), zh-light, de-light, de-dark and fr-dark, at the default, wide and narrow sizes, plus the Scratchpad. I read DESIGN.md for the History and Scratchpad rules. I changed no code.*

Scale: 1–10, half points, strict. 5 = an average competitor (Wispr Flow, Superwhisper, VoiceInk, Typeless, Aqua Voice). 8 = better than all but the best. 10 = Raycast, Things 3, Linear or Apple's own apps.

## Scores

| Surface | macOS | Windows |
|---|---:|---:|
| Home | **6.5**: a clear hierarchy (key-cap headline, big "9 h 24 min", 30-day bars) and the amber heatmap gives it a face. But it's still a stack of same-weight grey cards, Recent sits below the fold, and the wide window is 40 % empty. | **6.0**: the same layout with flatter cards. At the default size Recent shows **zero** rows (`en-light-used/settings-en-home.png`). The warning bar is styled differently from macOS. In French the headline touches the Scratchpad button (`fr-dark/narrow-fr-home.png`). |
| History | **5.5**: the "What clean-up changed" diff is a real differentiator, but the wide layout is broken (dead 310 px strip, see P1). The selection is a heavy grey slab and the toolbar has unlabeled icon menus. | **6.0**: the native list selection with its accent bar reads better and the layout is sound at every size. But the inserted-word tint is nearly invisible in dark mode, and the German toolbar drops every label at the default size. |
| Scratchpad | **5.0**: a clean Notes clone. Each title just repeats the first line, nothing on screen invites you to dictate, and the flat grey list (non-live) feels unfinished. The live Liquid Glass version is better (`en-light-live/scratchpad-en.png`). | **5.0**: the same. "New Note" as a list row works, but the editor is a bare text box with nothing guiding you, and the list has no previews. |

## Most important problems, ranked

1. **The macOS History detail pane stops short of its own edge at wide sizes** (`macos/en-light-used/wide-en-history.png`). The text, the diff, the play button and the delete button all stop at x≈1258, but the pane and its header line run to x≈1567. That leaves a 310 px dead strip, and the play and trash buttons float in mid-air. **Fix:** let the header and toolbar span the pane (play and trash at its trailing edge), and centre a readable text column (max ≈ 680 pt) inside. Or cap the whole split view's width, as Home does.

2. **The page frame jumps between Home and History** (`macos/en-light-used/wide-en-home.png` vs `wide-en-history.png`). At wide sizes Home is a centred column with its title at x=461, while History is leading-aligned with its title at x=253 and fills the width. Switching pages makes the title jump 200 px. **Fix:** one page-frame rule for both: the same max width and the same alignment, with only History's list and detail allowed to grow.

3. **Home's first screen favours accounting over content** (`windows/en-light-used/settings-en-home.png`: 0 Recent rows; `macos/…/settings-en-home.png`: 2 rows, the second cut off). Time saved, three stats, the heatmap and Spend come first. Recent, the only thing you can act on, comes last. **Fix:** move Recent up to sit beside or under the hero, or fold Spend into a compact right rail. The default window should show at least 4 recent dictations.

4. **Numbers, currency and units ignore the locale on both platforms** (`fr-dark/narrow-fr-home.png`, `macos/fr-dark/settings-fr-history.png`, `windows/de-dark/settings-de-history.png`). French shows "176,789", "2,159", "1.5×", "$0.0006" and "90 KB". "2,159 dictées" reads as two point one five nine. **Fix:** format through the locale's number formatter ("176 789", "1,5×", "0,0006 $", "90 Ko"). Also, the Windows French key-cap reads "Droite Alt"; it should be "Alt droite".

5. **The "added" colour in the diff reads as an error, and nearly vanishes in dark mode** (`windows/en-dark/settings-en-history.png`, `macos/en-dark/settings-en-history.png`: "Let's" on a dark maroon tint). The caret red sits right next to grey strikethrough, so the eye reads the inserted word as the mistake. **Fix:** draw insertions with a clear underline in the text colour plus a lighter tint (≥ 3:1 against the block), or use the amber of the heatmap. Keep the red for errors only.

6. **The macOS History list selection is a heavy, dated grey slab** (`macos/en-light-used/settings-en-history.png`, `wide-en-history.png`). It is a ~22 % grey block behind dark text, and it doesn't match the sidebar and Scratchpad pill (8 % ink, which DESIGN.md specifies for those). **Fix:** the same 8 % ink pill (16 % white in dark), with the accent tint while the list has focus.

7. **The History toolbar and header say too little and too much at once** (`macos/en-light-used/settings-en-history.png`, `windows/de-dark/settings-de-history.png`).
   - Too little: the wand⌄ and folder⌄ menus have no labels at the default size on macOS, and in German on Windows every action becomes an icon.
   - Too much: the "90 KB" storage chip in the page header carries the same weight as Transcribe File… and Export.
   - **Fix:** label "Redo clean-up". Fold Save recording into the Share/Export menu. Move the storage figure to a quiet footer under the list ("42 dictations · 90 KB").

8. **The History detail pane is mostly empty** (`settings-en-history.png`, both platforms). Under a 2-line dictation, 200+ px of blank space separates "Removed 4 words" from the toolbar. On Windows, at the narrow size, that caption touches the toolbar's divider instead (`windows/en-light-used/narrow-en-history.png`). **Fix:** put the data DESIGN.md says History already keeps under the diff, as a quiet key–value list: the app it went to, the model, release-to-text time, the profile and the recommendation. Or dock the toolbar under the content rather than at the pane's foot.

9. **Recent rows look unfinished** (`macos/en-light-used/settings-en-home.png`, `windows/en-light-used/wide-en-home.png`).
   - Row dividers are inset on the left but run to the card's right edge.
   - A dictated list is flattened into "A few things for the release: - Update the changelog - Tag the build".
   - Times are bare text with no hint of where each dictation went.
   - **Fix:** inset the dividers on both sides. Render line breaks as " · " or "↵". Add the target app's icon at the row's leading edge, as Wispr Flow's feed does.

10. **The heatmap has edge-case flaws** (`macos/en-light/wide-en-home.png`, `macos/en-light-used/settings-en-home.png`).
    - The current month never gets a label: data runs to Dec 13, but the last label is "Nov".
    - The empty state draws 52 weeks of grey squares, a wall of nothing.
    - At the default size on macOS (empty state), the grid stops about 40 pt short of the card's trailing edge.
    - **Fix:** label a partial month once it has ≥ 2 columns. In the empty state show 12 weeks with one sentence. Justify the grid to the card.

11. **The warning bar and the attention dot differ between the platforms** (`en-light/settings-en-home.png`, both). macOS has a neutral grey bar with a tiny "Fix" chip at the far right. Windows has a yellow InfoBar with "Fix" right after the text. The Providers dot is ~6 pt on macOS and ~3 px on Windows. **Fix:** one style on both: an amber tint, the icon, the message, and the action at the trailing edge. The dot is 6 on both.

12. **The Scratchpad doesn't sell itself** (`scratchpad-en.png`, both platforms).
    - Every title repeats the note's first line, and a one-line note shows the same words twice.
    - There are no preview lines in the list.
    - The editor has no hint that you can dictate into it ("Hold Fn to dictate").
    - The text runs edge to edge with no readable measure.
    - **Fix:**
      - Show a 1-line preview of the second line, in the secondary colour.
      - Put a placeholder in an empty note, and show a live mic pill in the header while dictating.
      - Cap the text column at ≈ 680 and centre it.
      - On the non-live macOS window, use the same sidebar material as Settings rather than flat #EBEBEB.

## Bold ideas that would lift the score most

1. **A feed-first Home (Things 3's Today + Linear's Inbox).**
   - The main column is the day's dictations: the app icon, the first line, a "−4 words" clean-up chip, and a hover row with Copy, Redo and Open in History.
   - Stats shrink to a slim right rail: the big Time saved figure with its 30-day sparkline, words and wpm as small pairs, and Spend as a single line. The heatmap folds into the rail as a compact 12-week strip.
   - The page becomes something you use every day, not a dashboard you glance at once. It also fixes problems 3, 9 and the wide-window emptiness in one move.

2. **History as a listening and reading tool (Descript + Superwhisper + Apple Voice Memos).**
   - A waveform scrubber across the top of the detail pane replaces the lone ▶ button.
   - The words highlight as the audio plays.
   - "What clean-up changed" becomes a true track-changes view: strikethrough for removals, a clear underline for insertions, and a hover on any change shows what was said.
   - No competitor shows audio, transcript and clean-up together like this. It turns the existing diff from a curiosity into the reason to open History, and it fills the empty pane (problem 8).

3. **One warm identity across the three surfaces (Raycast's discipline, Bear's typography).**
   - The amber heatmap and the caret are already the app's only memorable marks. Make them the system: amber for activity, the caret colour only for live recording.
   - Use one 8 % ink selection pill everywhere, one page frame (max ≈ 920, centred), and one readable text column (≈ 680, 15–16 pt, 1.5 line height) for History's detail and the Scratchpad editor.
   - Fewer card borders: group by spacing and section headers, as Linear does, rather than grey boxes in grey boxes.
