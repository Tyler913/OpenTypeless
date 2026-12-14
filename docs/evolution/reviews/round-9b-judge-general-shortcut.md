# Round 9b judge: General and Shortcut ("Ember Stage", PR #92)

*Judged 2026-12-14 against 2.14.1 (`shots/main`). Pictures read: en-light, en-dark, en-light-used, de-light, fr-light,
zh-light; default, `narrow-*`, `bottom-*`, `landed-*`, `search-*`, `links-*`; macOS `*-live` (General, Shortcut,
landed, search). Crops zoomed where text is small. Code read, not edited.*

## Scores (2.14.1 → round 9)

| Module | macOS | Windows | Verdict |
|---|---|---|---|
| General | 6.5 → **7.5** | 6.5 → **7.0** | Better. The masthead, white cards on a grey canvas, glyphs with no tile and the compact permission strip make the page calm and clear. The dark-mode switches are fixed: on is light with a dark knob. On Windows the switches sit on the 891 line, and About is one card with link rows. It isn't 8 yet: three alignment and truncation defects, and the page is still a long stack of identical rows below the hero. |
| Shortcut | 6 → **7.5** | 5.5 → **7.0** | Clearly better, the biggest gain of my modules. The keycap row is now the page's anchor and matches on both platforms, and "Right" is now lower-case in de and fr. "Record shortcut" appears once. Empty shortcuts show a "Not set" chip, and copy is a borderless icon. Still held back: the chosen keycap is marked only by a thin ring, the Send key popup sits out of line on macOS, and the Windows AltGr note is at the very bottom. |

8+ needs the must-fixes below, plus a stronger selected state on the keycaps.

## Must-fixes (visual defects)

1. **macOS: 160-wide pickers are centred in their frame, not right-aligned.** The Language menu ends at x≈872 and
   Send key at x≈870, while switches, steppers, buttons and the 280 Input device picker end at 896. This is a regression:
   in 2.14.1 they ended at 896.
   - Pictures: `macos/en-light/landed-en.png`, `zh-light/landed-zh.png`, `en-light/settings-en-shortcut.png`,
     `narrow-en-shortcut.png`, `fr-light/narrow-fr-shortcut.png`.
   - Code: `GeneralPage.swift` ~l.157 (Language), `ShortcutPage.swift` ~l.214 (Send key) and ~l.495 (Switch key), all
     `.frame(width: PickerWidth.short)`. A menu Picker sizes to its content and is centred in that frame.
   - Change: `.frame(width: PickerWidth.short, alignment: .trailing)`. Better, to get the spec's equal widths, wrap it in
     `HStack { Spacer(minLength: 0); picker.fixedSize() }.frame(width: 160)`, or give the picker
     `.frame(maxWidth: .infinity)` inside the 160 frame.
2. **macOS: the Input device value is cut off:** "System default (Apple Virtual Sound D…" (en; de and fr are worse).
   Windows shows "System default", so the two platforms also differ.
   - Pictures: `macos/en-light/landed-en.png`, `en-light-live/landed-en.png`.
   - Code: `GeneralPage.swift` ~l.117, the `""` tag's text.
   - Change: make the collapsed label just "System default", and show the device name only in the menu items, or as the
     row's subtitle ("Now: Apple Virtual Sound Device"). Do the same on Windows (`GeneralPage.cs` `_micPicker`).
3. **Windows: "Keyboard & paste" wraps onto two lines in the hero at the minimum size**, with the (?) floating below it
   ("Clavier et collage" in fr).
   - Pictures: `windows/en-light/narrow-en-general.png`, `fr-light/narrow-fr-general.png`.
   - Code: `GeneralPage.cs` `PermissionTile` (~l.707): the title column is squeezed by the state column.
   - Change: set the title to `MaxLines = 1` with `TextTrimming = CharacterEllipsis` (with a tooltip). Or, when the tile
     is under ~300 px, put "Allowed" under the title, as in the 72-tall non-compact layout.
4. **The masthead subtitle is cut off at the minimum size in de and fr** ("…Übersetzen oder Bearbei…", "…et l'a…").
   It is the page's only explanation, and about 35 px of the card's width is left unused.
   - Pictures: `de-light/narrow-de-shortcut.png` (both platforms), `fr-light/narrow-fr-shortcut.png` (macOS),
     `windows/fr-light/narrow-fr-general.png`.
   - Code: macOS `Components.swift` `Masthead` ~l.190 `.lineLimit(1)`; Windows `Components.cs` `Masthead` ~l.163
     `MaxLines = 1`. These are shared files, so this goes to the components owner.
   - Change: allow 2 lines (`lineLimit(2)` / `MaxLines = 2`, wrap). The 96 masthead has room for it.
5. **Windows: the AltGr note is the last thing on the Shortcut page**, about 1,000 px below the Right Alt key it warns
   about. The spec (§4.5) puts it under the hero.
   - Picture: `windows/en-light/bottom-en-shortcut.png`.
   - Code: `ShortcutPage.cs` ~l.246–257: the `NoticeBar`s are added after `LinksSection()`.
   - Change: add the two AltGr `NoticeBar`s straight after `Body.Children.Add(shortcut)` (~l.199). Keep the
     shadows-shortcut warning where it is.
6. **macOS: the emoji-picker banner is a grey filled card**, left from 2.14.1, on a page of white cards. Its (?) sits
   against the button.
   - Pictures: `macos/en-light/bottom-en-shortcut.png`, `de-light/bottom-de-shortcut.png`.
   - Code: `ShortcutPage.swift` ~l.234, `Banner(...)`.
   - Change: make it a normal `CardSection` row (glyph, title, trailing "Keyboard Settings" button), or move it under the
     hero next to the Fn keycap, the key it is about.
7. **Windows dark: the General nav glyph (graphite #6B6B70) nearly disappears** on the dark pane (about 2:1), and
   History (slate) is weak too.
   - Pictures: `windows/en-dark/settings-en-general.png`, `-shortcut.png`.
   - Code: chrome (`PageHue` use in the nav items).
   - Change: in Dark, use a lighter tint for nav glyphs (graphite → #A0A0A6, slate → #8A9BC0), or the filled glyph on a
     20 px hue tile, as on macOS. This is owned by the chrome judge; noted here because it is General's entry.
8. **Smaller items:**
   - Windows Undo last insertion uses `Glyphs.Enter` (`ShortcutPage.cs` ~l.271). It is the same ↵ as "Press Enter after
     inserting" on General, so it reads as Enter, not Undo. Add Fluent `ArrowUndo` to the bundled font.
   - The Windows Max recording and typing-speed `NumberBox`es with inline spin buttons (`GeneralPage.cs` ~l.146, ~l.251)
     are 120 px of chrome, and their unit hangs past the column. Use `SpinButtonPlacementMode.Compact`, with the unit
     inside the header or as the row subtitle.
   - The search results list "Microphone" twice (General › Permissions and General) (`search-en.png`, both platforms).
     Drop the section-level entry, or rename it "Microphone section".

## Design changes that would lift the score most

1. **A selected keycap that reads at a glance (Shortcut, both platforms).** Today all four keys look alike, and the
   selection is a 2 pt ring that also looks like a focus ring (`keycaps` crop of `settings-en-shortcut.png`).
   - Fill the selected key in solid ink with onInk text, and add the ✓ badge from §4.5, which wasn't built.
   - Keep the amber "held" state on top.
   - Code: macOS `ShortcutPage.swift` ~l.271 (`KeyCapLarge(... selected)`); Windows `ShortcutPage.cs` `KeyButton`
     ~l.436.
   - This alone takes Shortcut to about 8.
2. **Finish the hero's spec items on Shortcut.**
   - Send key as the 4-part segmented control in §4.5 (Off · ↩ · ⇧↩ · ⌘↩ / Enter…), 280 wide. It is still a popup on
     both platforms.
   - The Command mode switch key as a mini-keycap `Chord` ("Fn + ⌃") before its picker.
   - Together these bring the keycap language down the page, so it isn't only at the top.
3. **General: break up the long middle.** Below the hero, General is 18 rows of the same shape.
   - Make "Test microphone" live inline (the amber 6-bar meter showing at rest is fine, not only while testing).
   - Give the capsule-position row the full-width picture strip from the spec, as the row's second line, instead of
     trailing thumbnails squeezed beside the title (`en-light-live/landed-en.png` top).
   - Note: no picture shows the "While recording" card whole on either platform, so I couldn't judge the picture picker
     fully. WO-42 should add a `mid-*-general` picture.

## Settings check (2.14.1 → round 9)

Every setting from the 2.14.1 pictures is present on both platforms, in the same order:
- **General:** Permissions ×2, Inserting text ×5, While recording ×5, Microphone ×3, Preferences (Language, Open at
  login, typing speed), Settings file, Updates ×3, About ×3.
- **Shortcut:** 4 (macOS) / 3 (Windows) keys plus Record shortcut, Command mode, Send key, More shortcuts ×3, Links
  switch plus the fold of 10, the emoji banner (macOS), the AltGr note (Windows).

"Show Home when opened at login" is never shown, because Open at login is off in every scenario. It is conditional, as in
2.14.1, and not missing. Search lands correctly (Language highlighted on both platforms, all three live pictures fine).

Note: macOS `links-*` shows an old-style 28 pt pinned page title. That comes from the composite in `UISnapshots.swift`
~l.101 (`PageScaffold` without the masthead) and is not what users see. Live has no toolbar title once the masthead scrolls
away (`en-light-live/landed-en.png`); that belongs to the chrome review.

## Keep or redo

**KEEP both pages and polish them.** The structure is right and in parity, and the hero ideas work.
- First: must-fixes 1–5, which are cheap (alignment, truncation, placement).
- Then design changes 1 and 2 on Shortcut.
- With those, Shortcut reaches about 8 on both platforms, and General about 8 on macOS and 7.5 on Windows.
