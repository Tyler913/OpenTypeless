# Round 9c judge: menu-bar panel, onboarding, window chrome and sidebar, identity

Build 58f8f2c (PR 92 after the round-9b fix workers), against 2.14.1 and the round-9b scores. I looked at the pictures in
`shots/pr-92/{macos,windows}/`: en-light, en-light-used, en-dark, de, fr and zh, the macOS `*-live` set, and the contact sheets.
I zoomed into crops with PIL and measured contrast.

**HUD check.** All 160 `hud-*.png` that have a counterpart in `shots/main` are pixel-identical (PIL difference with no bounding box,
same size). The 8 in `macos/en-light-used-live/` have no folder in main, and they're identical to `main/macos/en-light-live/hud-*`.
The HUD is unchanged.

## Scores (2.14.1 → 9b → 9c, macOS / Windows)

| Module | macOS | Windows | Verdict |
|---|---|---|---|
| Panel at rest | 6.5 → 7.0 → **7.5** | 5.5 → 6.5 → **7.0** | Better. The on-tile ring, the 2-line titles, the dark hue ramp (glyphs at 5–5.8:1), the tinted banner, the visible mark circle on Windows and the undo arrow are all in. |
| Panel busy | 5.5 → 7.0 → **7.5** | 5.0 → 6.5 → **7.0** | Better. The duplicate pill is gone and "Recording" is an amber title (4.3:1 in Light, 8:1 in Dark). It's still a quiet state, though: the card looks nearly the same as at rest. |
| Onboarding | 6.5 → 7.0 → **7.5** | 6.0 → 6.5 → **7.0** | Better. The watermark is gone, macOS Dark buttons are light, the hand cursor is gone, all keycaps use one component and the Windows wash reaches the top. Steps 1 and 4 still have dead space, and the Windows caps overrun in de/fr. |
| Chrome + sidebar | 7.0 → 7.0 → **7.5** | 6.5 → 6.5 → **6.5** | macOS is better: the title-bar hairline is gone (no edge at x≈162 in any live shot) and the sidebar is lightened to #EEEEF1. Windows is the same: its Dark nav glyphs were not lifted. |
| Identity | 5.5 → 6.5 → **7.0** | 5.0 → 6.0 → **6.5** | Better. Dark now reads as themed on macOS. Windows keeps bare dim glyphs in the nav and small thin glyphs on the tiles, so the platforms still feel unequal. |

## Round-9b must-fixes: status

1. Onboarding watermark: **done** on both platforms (removed).
2. macOS Dark primary buttons: **done**. Continue and Start dictating are light with dark text, and the disabled button is visibly grey.
3. Title-bar hairline: **done**.
4. On-tile visibility and dark glyphs: **done in the panel** (ink ring on; Dark glyphs at 5.0–5.8:1 on both platforms). **Not done for the Windows nav** (see A).
5. de/fr tile titles: **done** (they wrap to 2 lines). The captions are still cut ("Während Sie sp…", "Pendant que vo…"), which is acceptable.
6. Lighter macOS sidebar: **done** (238,238,241 beside a 243 canvas).
7. Windows mark circle: **done** (232 on 246).
8. Windows undo glyph: **done** (arrow undo).
9. Hand cursor and Esc lip: **done** on both platforms.
10. Windows unwashed top band: **done** (row 0 is 244,234,218).
11. Banner parity: **done**. Both are tinted with a trailing bordered button, and German wraps to 2 lines on both.
12. Small issues: "→ English" localisation **done**; the outline clipboard **done**; the pill dropped while recording **done**; the Windows gear **done**.
    The attention dot is **partly done**: macOS is 8 pt but still mustard (177,141,32); Windows is still about 4 px (12 px²).

## Must-fixes (ranked)

A. **Windows: the Dark nav glyphs are still the light hues.** `windows/en-dark/settings-en-general.png`: History 3.05:1,
   Shortcut 2.89, Vocabulary 2.97, the selected General gear 2.6, all on #202020. They read as muddy, while the panel tiles next to
   them are now lifted. *Code:* `SettingsWindow.xaml.cs` ~294 (row icon) and ~459 (`icon.Foreground = … PageHue.Brush(page)`).
   *Change:* use `new SolidColorBrush(Brand.Rgb(Hue.Glyph(rgb, theme)))`, as `PopoverWindow.cs:585` already does, and update it when the theme changes.

B. **Windows onboarding: "Alt rechts" and "Alt droite" fill the large keycap edge to edge.** `windows/de-light/onboarding-de-4.png`,
   `windows/fr-light/onboarding-fr-4.png` and step 3: the text touches the inner border of the 72-px cap and looks clipped. In
   English the cap splits into "Alt / Right". *Code:* `OnboardingWindow.cs` `Onboarding.LargeKey` (~102) only splits a
   *prefix* "Right " or "右 ". *Change:* also split a suffix side word (" rechts", " links", " droite", " gauche", or better the
   localised side strings that `KeyCaps` uses), so the cap shows "Alt" over "rechts". As a fallback, shrink one-line text that is
   wider than `KeyWidth − 16` to the Caption size.

C. **The hold card's hint is cut in French on both platforms.** In `*/fr-light/popover-fr.png`, "Appuyez une fois pour les mains libres ·
   Échap pour…" (macOS) and "· É…" (Windows) lose the Esc hint. macOS also shrinks the text with `minimumScaleFactor(0.8)`, so its
   caption is smaller than Windows'. *Code:* `MenuPopover.swift` `line(_:)` ~426 (`lineLimit(1)`, `minimumScaleFactor`);
   `PopoverWindow.cs` ~434 (`tip.MaxLines = 1`). *Change:* use `lineLimit(2)` with `fixedSize(horizontal:false, vertical:true)` and no
   scale factor; on Windows, `MaxLines = 2`.

D. **macOS step 4: the gesture cards have unequal heights.** In `macos/en-light/onboarding-en-4.png`, card 1 ends at y 332 and cards 2 and 3 at 318
   (Windows is equal at 355). *Code:* `Onboarding.swift` `DoneStep` HStack (~810) and `GestureCard` (~835). *Change:* add
   `.frame(maxHeight: .infinity, alignment: .top)` to the card, and `.fixedSize(horizontal: false, vertical: true)` to the HStack.

E. **Windows welcome card: empty bottom and an odd glyph.** In `windows/en-light/onboarding-en-1.png`, the before/after card is 132 tall with about 45 px
   empty under the second line. Its clean-up glyph (`Glyphs.Paragraph`) reads like a Devanagari letter beside macOS' AI-cursor
   glyph. *Code:* `OnboardingWindow.cs` `BeforeAfter` (`CardHeight = 132`, `Row(Glyphs.Paragraph…)`). *Change:* drop the
   `MinHeight` (or set it to 96) and use the same "text cursor / AI" glyph as the Edit-selection mode (`HomeMode.EditSelection.Glyph()`).

F. **The step-3 missing-key notice differs by platform.** Windows shows a yellow InfoBar with Add a key; macOS shows a grey card with a grey mini
   button (`en-light/onboarding-en-3.png`). The macOS version reads as disabled, so give it the panel banner's 4 % warning tint
   and bordered small button (the same component as the panel's setup banner).

G. **Small issues.**
   - The Windows Providers dot is about 4 px: use `InfoBadge` or 8 px `SystemFillColorCautionBrush`.
   - The macOS dot is mustard: use `.orange` for the attention state.
   - The Windows tile glyphs are `IconSize.Medium` and thin (`PopoverWindow.cs:587`), and the "aあ" Translate glyph is tiny next to
     macOS' 22-pt multicolour glyph. Use `IconSize.Large`, and filled glyphs for the on tile only (as now).
   - The Windows `BeforeAfter` speech glyph is a circle-mic, while macOS uses the waveform. Use `Glyphs.Waveform` if it's bundled.

## Design changes that would lift the most

1. **Give the recording state a stage** (panel busy → 8). Today, Recording is an amber word on the same grey card. Tint the hold
   card amber at 6 % (Dark 10 %), animate the mark's bars from the input level, and make the 0:07 timer monospaced and prominent.
   This is how Superwhisper and CleanShot make "it's live" obvious. Do it in `MenuPopover.swift` (the hold card's recording branch,
   ~400–420) and in the matching `PopoverWindow.cs` hold-card builder.
2. **Centre each onboarding step vertically.** Steps 1 and 4 leave about 120–200 pt empty above the footer
   (`macos/en-light/onboarding-en-4.png`). Put a `Spacer()` above and below the step body inside the stage, on both platforms, or
   bring the app tile back on step 4 above "You're all set", as 2.14.1 had, so the finish step has a hero.
3. **Hue tiles in the Windows nav** (Windows chrome and identity → 7.5). macOS' tinted squares with white glyphs are the strongest
   identity piece in the app. Windows shows bare glyphs, so the two platforms look like different products. Reuse `Components.cs:99`
   (the masthead hue tile, already built) at 20 px in the nav rows (`SettingsWindow.xaml.cs` ~294/~459), with Home as the app mark.

## Missing settings or commands

None. The panel has Settings (gear), History, Scratchpad, Paste last, Undo, Quit, the setup banner, Recent with Click to copy, today's
figures, and the four mode tiles. Onboarding has the 4 steps, the provider tiles, the key field with Paste, Create one, the model
summary, the try box, the missing-key notice, the Fn hint (macOS) and the AltGr hint (Windows), Skip / Set up later, and Start dictating. The sidebar has 8 pages, search, the groups, the attention dot and the status chip.
Everything from 2.14.1 is present.

## Keep or redo

**Keep all three.** No redo is needed. With A–D fixed and design changes 1 and 3 made, I'd expect panel 8.0 / 7.5, onboarding 8.0 / 7.5,
chrome 7.5 / 7.5, and identity 7.5 / 7.0.
