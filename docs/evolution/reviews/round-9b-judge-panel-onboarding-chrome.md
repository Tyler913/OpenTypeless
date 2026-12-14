# Round 9b judge: menu-bar panel, onboarding, window chrome and sidebar, identity

Build: PR 92 ("Ember Stage" + WO-43 opaque macOS sidebar), against 2.14.1. Pictures: `shots/pr-92/{macos,windows}/*`
(en-light, en-dark, en-light-used, de, fr, zh, narrow/wide, macOS *-live), compared with `shots/main/...`.

## Scores (2.14.1 → now, macOS / Windows)

| Module | macOS | Windows | Verdict |
|---|---|---|---|
| Panel at rest | 6.5 → **7.0** | 5.5 → **6.5** | Better. One layout on both; mode grid gives it a job; today's figures folded into the hold card. |
| Panel recording / processing | 5.5 → **7.0** | 5.0 → **6.5** | Better. Subtitle follows state (`0:07 · Release to finish`, `Transcribing… · Esc`); processing pill is neutral with a crimson caret. |
| Onboarding | 6.5 → **7.0** | 6.0 → **6.5** | Better. Before/after card, monogram provider tiles, gesture keycaps. Held back by the watermark and small finish defects. |
| Window chrome + sidebar | 7.0 → **7.0** | 6.5 → **6.5** | Same. macOS gains a sidebar that reaches the top, hue tiles and a status chip, but loses the glass and has a stray hairline. Windows' coloured glyphs are dim in Dark. |
| Identity | 5.5 → **6.5** | 5.0 → **6.0** | Better. Hue tiles, mastheads, monograms and the amber stage make every surface recognisable. Not yet 8: the dark accent and the faint hues in Dark still read unthemed. |

**Opaque macOS sidebar (WO-43).** *Dark* (`en-dark-live/settings-en-general.png`, `en-dark/settings-en-home.png`): #151517 next to the
#1C1C1E canvas looks deliberate and Linear-like. The hue tiles glow on it, and it's the best the window has looked. *Light*
(`en-light-live/settings-en-general.png`, `en-light/settings-en-home.png`): #E9E9EC beside the #F3F3F5 canvas and white cards
makes three greys. The window is readable and steady, but flat and a little dull, and it no longer looks like Tahoe. Off-screen
and live pictures agree (the off-screen render is 220 wide and the live one 232, which is only the capture). **Keep it** (it
removes the flicker source); lighten the Light value one step (must-fix 6).

## Must-fixes (ranked)

1. **Onboarding watermark collides with text.** Both platforms, all steps (`*/en-light/onboarding-en-1..4.png`, worst in
   `windows/en-light/onboarding-en-1.png` and `de-light`): the 260-pt grey bars sit behind the title, the tagline ("appears at"), the
   step-2 subtitle and the step-3 hint. Without the caret's colour they read as grey blobs or a rendering bug, not as the mark.
   *Code:* `macos/.../Onboarding.swift` `Stage` (offset x 64, y −96, 4 % ink); `windows/.../OnboardingWindow.cs` `_watermark` / `RenderWash`.
   *Change:* cut it to 180 tall, push it to x +120 so that no bar crosses the 520-pt content column, and drop to 3 % (Windows draws
   it visibly darker, so match macOS's value). Or draw it only on step 1. If it can't clear the text, remove it.
2. **macOS Dark primary buttons look disabled.** In `macos/en-dark/onboarding-en-1.png`, Continue is #757479 with white text, barely
   different from the disabled Continue in `onboarding-en-2.png`. Windows Dark uses a white button with dark text. The cause is
   still `accent.system` dark 0x757579 (`DesignSystem.swift:49`, previous judge issue 3). *Change:* give the onboarding footer
   buttons (`Onboarding.swift` ~201–219, `.borderedProminent`) `.tint(Brand.ink)` with `Brand.onInk` text, so Dark gets a light
   button like Windows. Better still, raise dark `accent.system` to ≈ #A9A9AE everywhere.
3. **Stray hairline in the macOS title bar.** `macos/*-live/settings-*.png` and `narrow-en-home.png` show a 20-pt vertical line at x≈162
   beside the traffic lights. The `.sidebarTrackingSeparator` has no sidebar item to track since WO-43 (`NSSplitViewItem(viewController:)`).
   *Code:* `SettingsWindow.swift` `SidebarToolbar.toolbarDefaultItemIdentifiers` (~582). *Change:* return
   `SettingsOpenTrace.legacy ? [.sidebarTrackingSeparator] : []` (the same for the allowed identifiers).
4. **Mode tiles: "on" is invisible in macOS Light, and hue glyphs vanish in Dark.** In `macos/en-light-used/popover-en.png`, Clean-up
   (on) is 239 against 244 for the others, a contrast of 1.05:1. In Dark (`*/en-dark/popover-en.png`) the hue glyphs measure 1.8–2.1:1 on the on-tile and
   2.9–3.4:1 off. Live preview's graphite glyph is close to invisible in `windows/zh-dark/popover-zh.png`.
   *Code:* `MenuPopover.swift` `PanelModeTileFace` (background `Brand.selection` vs `primary 0.05`); `PopoverWindow.cs` mode tile.
   *Change:* On should be `ink 10 %` in Light (or a 1.5-pt ink ring like the onboarding's selected provider). Add a Dark variant of
   `PageHue` used only for glyphs (each hue lifted to L≈70 %, at least 3:1 on #2A2A2D), on both platforms. The Windows nav glyphs need the same.
5. **Tile titles truncate in de/fr.** `macos/de-light/popover-de.png` shows "Auswahl bear…" and "Während Sie sp…";
   `macos/fr-dark/popover-fr-recording.png` shows "Modifier la sé…" and "Aperçu en dir…". The same happens on Windows. *Code:* `PanelModeTileFace` `.lineLimit(1)`
   on the title; Windows `TextTrimming` in the tile. *Change:* let the title take 2 lines (`lineLimit(2)`,
   `fixedSize(horizontal:false, vertical:true)`), let the tile grow from its 52 minimum, and keep the caption to 1 line.
6. **Light sidebar is too grey (macOS).** `Surface.sidebar` light 0xE9E9EC → **0xEEEEF1** (a step under the canvas, not two), so the three
   greys collapse to two. Dark stays.
7. **Windows panel's mark circle is invisible in Light.** In `windows/en-light-used/popover-en.png`, the circle is 247 on a 246 card, so the bars
   float off-centre (previous judge issue 5, still open on Windows). *Code:* `PopoverWindow.cs` ~700 `ControlFillColorSecondaryBrush`.
   *Change:* `ControlAltFillColorTertiaryBrush` plus `BorderBrush = CardStrokeColorDefaultBrush`, 1 px, to match macOS's visible circle.
8. **Windows Undo now uses the Enter glyph (↵).** `windows/*/popover-en.png`: since e85a07c it's `Glyphs.Enter`, the same glyph as "Press
   Enter after inserting" in General, so it reads as "press Enter". *Change:* add `Glyphs.ArrowUndo` from the bundled Fluent System Icons
   font (arrow_undo_20_regular) and use it in `PopoverWindow.cs` ~1069.
9. **"Tap once" gesture card: a hand cursor sits on the keycap's corner.** `*/en-light/onboarding-en-4.png` (Windows: floating above
   the cap, nearly on the card edge). It reads as a captured mouse pointer. *Code:* `Onboarding.swift` ~829 `hand.tap.fill`
   overlay; the same in `OnboardingWindow.cs`. *Change:* drop the overlay and show the tap as a small "×1" `MetaChip` under the cap, or a
   2-pt ink ring at 30 % ("pressed once"). Also on Windows, the Esc cap has a heavier lip than the two Alt caps: build all three
   with one component (`LargeKey`).
10. **Windows onboarding has an unwashed 16-px band at the top.** `windows/en-*/onboarding-en-*.png`: rows 0–16 are plain Mica grey
    (243 / 32) above the amber wash, and the picture is 628 tall against 611 in 2.14.1. *Change:* in `OnboardingWindow.cs`, make
    `_wash` cover the title-bar area too (span the 40-px `titleBar` row and set no top margin), or confirm that the capture is to blame.
11. **The setup-issue banner still differs by platform.** macOS (`en-light/popover-en.png`) shows a grey card with a grey mini "Fix", which
    reads as disabled. Windows shows a yellow InfoBar with Fix right after the text, and in German it wraps to a second line (`windows/de-light/popover-de.png`).
    *Change:* `MenuPopover.swift` ~211: put a 4 % warning tint on the banner and make the button bordered ink `.controlSize(.small)`.
    On Windows, put the action in the trailing column, single line.
12. **Small issues.**
    - The Providers attention dot is still 6 pt (macOS) or 4 px (Windows) mustard: use 8 pt system orange, or Windows' `InfoBadge` with an icon.
    - The Windows header gear is visibly smaller than the band icons: use `IconSize.Large` for the header button.
    - The macOS band's "Paste last" clipboard is still filled and heavy: use `doc.on.clipboard` in outline.
    - "→ English" isn't localised in zh/de/fr (英语 / Englisch / Anglais).
    - While recording, the header pill and the hold card both say "Recording": drop the pill while the hold card shows the state, or put the timer in the pill.

## Design changes that would lift these the most

- **A. One light-on-dark accent for Dark macOS** (must-fix 2): ink buttons and switches that are actually light. This is the
  largest identity gap between the platforms.
- **B. A Dark hue ramp** (must-fix 4): lifted hues for glyphs on both platforms. The panel, the Windows nav and the mode tiles then read as
  themed rather than muddy, as System Settings' tiles do.
- **C. A cleaner stage** (must-fix 1): with the watermark tamed, the onboarding is a 7.5–8 on both platforms. The before/after card
  and the gesture cards are already the strongest new pieces in this round.

## Nothing missing

- **Panel:** Settings (now the header gear), History, Scratchpad, Paste last, Undo, Quit, setup/error/update banners, Recent
  (3 rows instead of 5, by spec), the today figures (in the hold card at rest) and click-to-copy are all present on both platforms. macOS lost its
  *labelled* list: the band icons are now named by tooltip only (by spec; flag it if users miss it).
- **Onboarding:** 4 steps, provider choice, key field, Paste, "Create one", model summary, the try-it box, the missing-key notice, the
  Fn emoji hint (macOS) and the AltGr hint (Windows), Skip / Set up later, Start dictating. Step 1's privacy/BYOK sentence now
  lives in step 2's subtitle.
- **Sidebar:** all 8 pages, search, the three groups and the attention dot. The status chip is new.

## Keep or redo

**Keep all three and polish them.** Panel: keep, and fix 4, 5, 7, 8 and 11. Onboarding: keep, and fix 1, 2, 9 and 10. Chrome: keep the opaque sidebar, and fix 3 and 6.
No redo is needed. With those fixes I'd expect panel 7.5 / 7.0, onboarding 7.5 / 7.5, chrome 7.5 / 7.0, identity 7.0 / 6.5.
