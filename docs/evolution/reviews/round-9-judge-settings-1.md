# Round 9 judge: settings pages (General, Shortcut, Vocabulary & Style, Apps) and the window chrome

*Visual judge, 2026-12-14. OpenTypeless 2.14.1. Pictures: `shots/main/{macos,windows}/<scenario>/`. I looked at
en-light-used (the main one), en-light, en-dark, en-light-live and en-dark-live (macOS), zh-light, de-light (default,
`narrow-*`, `links-*`) and fr-dark on both platforms, plus `bottom-*`, `landed-*` and `search-*`. Scale: 5 = an
average competitor (Wispr Flow, Superwhisper, VoiceInk, Typeless), 8 = better than all but the best, 10 = the best on
the market (Raycast, Things 3, Linear, macOS System Settings at its best).*

Two notes on the captures:

- The non-live macOS pictures are taken with the window in the background, so every switch that is on is drawn
  grey. I judged switch contrast from the `*-live` pictures. The background look still matters, because people
  dictate into another app while Settings stays open behind it.
- The Apps page shows letter monograms in every snapshot, because the snapshots never look up real icons
  (`AppsPage.swift:133`, `AppsPage.cs:633`). The live app shows the real icons, so I scored the monogram only as the
  fallback it is.

## Scores

| Page | macOS | Windows |
|---|---|---|
| General | **6.5**: a clean copy of System Settings, but ten grey rows look exactly alike, icon weights are mixed, and in dark mode an on switch is hard to tell from an off one. | **6.5**: a faithful copy of Windows 11 Settings. Switches end 12 px short of the buttons and pickers. "Show log" is bare text next to a bordered button. |
| Shortcut | **6**: the Fn keycap is the best element on any of these pages. Next to it, the key choice is a small segmented control pushed to the left. "Record shortcut" appears three times, and 10 heavy copy buttons fill the end. | **5.5**: the **Undo last insertion** tile is empty (missing glyph). The three key choices are full-width, button-weight slabs. "Droite Alt" and "Rechts Ctrl" are wrong. "Esc / bricht ab" breaks onto a second line in German at the narrow size. |
| Vocabulary & Style | **6**: the term chips are good. The `Abc` and `Aa` symbols read as grey text, not icons. The empty clean-up box sits inside a card and looks like an unfinished form. | **6**: the chips match macOS. The Import (→\|) and Export (\|→) arrows read the wrong way round. The add field is a bare TextBox among chips. |
| Apps | **6**: the structure is right (an accordion, bundle ID in the footer, a quiet Remove). The open card is a long, dense stack. Recommended settings is long comma lists that wrap. | **6**: the same, and in parity. The monogram tiles are flat grey letters. Pickers have uneven widths, so their left edges are ragged. |
| Window chrome and sidebar | **7**: a real Liquid Glass sidebar, a soft selection pill, search shares the edge with the rows, groups separated by gaps. It is still a 220 pt column at the minimum size, and the brand header is plain. | **6.5**: Mica, NavigationView and a 3 px indicator are idiomatic. The title bar text is tiny (12 px). The attention dot is about 3 px and floats far from its label. The results flyout covers the page. |

**Module average: 6.2.** These pages beat the average competitor on order, parity and restraint. They do not beat
the good ones on character: nothing on them would make someone stop and look.

## The most important problems, ranked

1. **Monotony: every page is the same grey stack.** General, Shortcut, Style and Apps are each a title, then
   grey section labels, then grey cards, then 28 pt neutral tiles holding secondary-ink glyphs, then a switch. Each
   page has no single element that tells you where you are. The sidebar icon is not repeated on the page, and no
   colour, illustration or summary takes its place.
   - **Pictures:** `en-light-used/settings-en-general.png`, `-style.png`, `-apps.png` (both platforms).
   - **Fix:** give each page one anchor at the top, such as a hero row or a status line (see bold idea 1). Let at
     most one control per page carry weight; everything else stays quiet.
2. **macOS dark mode: an on switch is barely different from an off one.** The `accent.system` dark value `#757579`
   gives a mid-grey track with a white knob, next to a dark track with a white knob. In a background window both are
   grey in light mode too. Windows dark (light track, dark knob) reads at once.
   - **Pictures:** `en-dark-live/settings-en-general.png`; `en-light-used/settings-en-general.png` (background
     window).
   - **Fix:** use a custom `ToggleStyle` for settings switches. Draw the on track in `Brand.ink` (`#E6E6EA` in dark)
     with an `onInk` knob, as Windows does. Keep the state visible when the window is not key, at reduced opacity
     rather than grey.
3. **Windows: the Undo icon is missing.** `Glyphs.Undo` is `` from the system symbol font (`SYSTEM_ICONS` in
   `make-icon-font.py`). `Ui.Icon` always sets `FontFamily = Icons.Font` (`DesignSystem.cs:315`), and the bundled
   font has no E7A7, so the tile is empty. The popover's Undo command (`PopoverWindow.cs:844`) is probably affected
   the same way.
   - **Pictures:** `windows/en-light-used/settings-en-shortcut.png`, `windows/fr-dark/settings-fr-shortcut.png`.
   - **Fix:** add Fluent `arrow_undo` to the bundled font, the same way as the other icons, and drop
     `SYSTEM_ICONS`. Add a test that every glyph `Ui.Icon` can be handed lies within First…Last.
4. **Windows: switches don't line up with the other controls.** Every `ToggleSwitch` ends near x 879. Every
   button, picker and NumberBox ends at x 891. The ragged right edge shows on every page.
   - **Pictures:** `windows/en-light-used/settings-en-shortcut.png` (Command mode against Send key),
     `bottom-en-general.png`.
   - **Fix:** take out the switch's built-in content column. Set `OnContent`/`OffContent` to null and `MinWidth="0"`
     (or retemplate the column away), so the knob track's right edge sits on the 891 line, as in Windows 11
     Settings.
5. **Icon weight and metaphor don't match.**
   - **macOS:** `textformat.abc` ("Abc") and `textformat` ("Aa") render as big grey letters. The clipboard, `¶`
     and copy symbols are filled and heavy, next to hairline outline symbols.
   - **Windows:** "Fit to surrounding text" and "Learn my writing style" use a pen squiggle, and Spoken language
     uses "A?".
   - **Across platforms:** the same row gets a different metaphor on each.
   - **Pictures:** `macos/en-light-used/settings-en-general.png`, `-style.png`; `windows/.../settings-en-apps.png`.
   - **Fix:** one weight on macOS (regular outline, `.symbolRenderingMode(.hierarchical)`), with no letterform
     symbols. Choose one metaphor per row and keep it in a shared table that a test checks on both platforms.
6. **Heavy repeated controls.** "Record shortcut" ×3 (×4 in French, as "Enregistrer un raccourci") on unset
   shortcuts, and 10 bordered copy buttons in the links list.
   - **Pictures:** `en-light-used/settings-en-shortcut.png`, `bottom-en-shortcut.png`, `de-light/links-de.png`.
   - **Fix:** use a Raycast-style recorder chip that shows the binding, or a dim "Not set", and becomes "Press keys…"
     when clicked. Make the copy buttons borderless icons that show on hover or focus, and let a click on the row copy.
7. **The shortcut choice under the keycap is weak on both platforms, and they don't match.** macOS has a narrow
   segmented control on the left, with a `Right ^` label that looks broken. Windows has three full-width
   button-weight slabs that outweigh the keycap they serve.
   - **Pictures:** `settings-en-shortcut.png` (both), `macos/de-light/narrow-de-shortcut.png`.
   - **Fix:** make the choices small keycaps in the same `KeyCapColors` as the hero, side by side, with the
     selected one solid. Same design on both platforms.
8. **The clean-up preferences boxes look unfinished.** The field is a large empty box inside a card inside a section,
   with only the placeholder for content. The Apps page repeats it inside each open app.
   - **Pictures:** `settings-en-style.png`, `settings-en-apps.png` (both).
   - **Fix:** make it a row ("Clean-up preferences", with a one-line preview of the text or "None", and Edit), opened
     in place or in a sheet. Or make it borderless inside the card and 2 lines tall until focused.
9. **Wording and clipping.**
   - Windows French "Droite Alt" should be "Alt droite"; German "Rechts Ctrl" should be "Strg rechts" (German keys
     say Strg).
   - Windows `narrow-de-shortcut`: "Esc / bricht ab" breaks onto a second line.
   - macOS `landed-en`: "System default (Apple Virtual S…" is cut off.
   - **Fix:** add key-name strings per language. Make the hint caption `lineLimit(1)` with scaling, or put
     "Esc …" on its own line. Give the device picker a wider maximum, or show "System default" with the device name
     as a caption.
10. **The end of General is a mix of control styles.** "Show log" is bare text next to the bordered "Copy
    diagnostics". The About rows end in icon-only bordered boxes (↗) that look like checkboxes.
    - **Picture:** `bottom-en-general.png` (both).
    - **Fix:** make each About row clickable with a trailing ↗ glyph, as System Settings does. Make both Diagnostics
      actions buttons, or put them in one menu.
11. **The sidebar at the narrow size, and its attention dot.**
    - The sidebar keeps its full width (220 pt / 232 px) at 860 wide, so the content column loses about a quarter of
      the window.
    - The Windows attention dot is tiny and floats about 90 px right of "Anbieter".
    - **Pictures:** `de-light/narrow-de-general.png` (both).
    - **Fix:** narrow the sidebar to about 190 at the minimum size. On Windows use the standard `InfoBadge` size,
      placed right after the label or at the row's end padding, the same as macOS.
12. **Apps: the Recommended settings rows wrap.** They are long comma lists that wrap to two lines, and the app
    fallbacks are flat grey letters.
    - **Picture:** `bottom-en-apps.png` (both).
    - **Fix:** show a stack of 4–5 real app icons and "+8", with the full list on hover. Tint monograms with a hue
      taken from the name (as 1Password and Linear do). This is a fallback-only exception to the "no coloured tiles"
      rule.

## Bold ideas

1. **Give each page a hero that shows its state, not just its name** (Things 3's calm headers; Raycast's hotkey page).
   - **Shortcut:** opens on a large live keyboard strip. The chosen key glows amber while it is held, so a test press
     shows the shortcut working.
   - **General:** opens on one status line: "Ready · Fn to talk · MacBook Pro Microphone · Inserting with clipboard
     restore".
   - **Vocabulary:** opens on the term cloud as the first object, not on a row.
   - This answers problem 1. It gives each page an identity, and the rows below can stay quiet.
2. **Apps as a master–detail view with real icons** (Raycast's Extensions settings, Linear's settings).
   - **Layout:** on the left, a list of apps with their real icons and a one-word summary of each. On the right,
     the chosen app's settings, plus a small **preview** that shows a sample sentence as it would come out in that
     app (Slack light vs Mail polished). Wispr Flow and Typeless only describe styles in words; a preview would show
     the difference.
   - **Gain:** this ends the accordion nesting and the ragged pickers.
3. **Relax "no coloured tiles" in one place: the sidebar** (macOS System Settings, Raycast).
   - **The change:** put the sidebar icons on small solid squircles, one muted hue per group: warm amber for
     Home/History (the voice), ink for the four behaviour pages, slate blue for Providers/Models. Leave the page rows
     neutral.
   - **Gain:** this is the cheapest way to add colour and wayfinding, and it keeps the "colour means state" rule
     intact on the pages, where state matters. It does go against DESIGN.md's current rule, so the owner has to
     decide.
