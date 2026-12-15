# Round 9c judge: General and Shortcut (fixed build 58f8f2c, WO-46)

*Judged 2026-12-15 against round 9b (`reviews-r9b/general-shortcut.md`) and 2.14.1 (`shots/main`). Pictures read on both
platforms: en-light, en-dark, en-light-used, de-light, fr-light, zh-light; default, `narrow-*`, `bottom-*`, `landed-*`,
`search-*`, `links-*`; macOS `en-light-live`, `en-dark-live`. Keycaps, badges, Send key and thumbnails zoomed with PIL.*

## Scores (2.14.1 → 9b → 9c)

| Module | macOS | Windows | Verdict |
|---|---|---|---|
| General | 6.5 → 7.5 → **8.0** | 6.5 → 7.0 → **7.5** | Better. The pickers now end flush at the row's edge. Input device reads "System default", with "Now: Apple Virtual Sound Device" as its subtitle. The masthead wraps to two lines in de and fr. The test meter shows at rest. macOS now holds up next to System Settings. Windows loses half a point for truncation at the minimum size: "Keyboard & pa…" is cut even in English. |
| Shortcut | 6 → 7.5 → **8.0** | 5.5 → 7.0 → **7.5** | Better. The chosen key is filled in ink with a ✓ badge and reads at a glance in light and dark. The Fn hint is a row on the hero card. Send key is a four-way segmented control. One new defect on macOS: that control is centred in its 280 frame and ends 45 px short. Windows: the AltGr note now sits right under the hero, but as a grey filled card. The ✓ in the badge is a faint 1 px grey stroke. Send key and Undo aren't in any picture. |

## Round-9b must-fixes: status

| # | Item | Status |
|---|---|---|
| 1 | macOS pickers centred, not right-aligned | **Done** for Language, Input device and Switch key (`rowPicker`). **Regressed in a new place:** the segmented Send key (see A1). |
| 2 | Input device value cut off | **Done** on both platforms. The subtitle shows on macOS; Windows CI has no device, so it shows none. |
| 3 | Windows "Keyboard & paste" wraps at the minimum size | **Partly.** It no longer wraps, but it is now cut to "Keyboard & pa…" (en), "Clavier et coll…" (fr) and "Tastatur & Einf…" (de). macOS de shows "Bedienungshil…" too (A2). |
| 4 | Masthead subtitle cut in de and fr | **Done.** It takes two lines (`de-light/narrow-de-shortcut`, `fr-light/narrow-fr-general`, both platforms). |
| 5 | Windows AltGr note at the page's foot | **Done** (it is under the hero), but in a style that doesn't match the page (A3). |
| 6 | macOS grey emoji banner | **Done.** It is now a row on the hero card, under a divider, with Keyboard Settings at the end. Good. |
| 7 | Windows dark nav glyphs | **Not done** in my scope (chrome). General's graphite glyph is still dim on the dark pane (`windows/en-dark/settings-en-general.png`). |
| 8a | Windows Undo glyph | **Not done.** `ShortcutPage.cs` l.284 still has `UndoLastInsertion => Glyphs.Enter` (needs the icon font). |
| 8b | Windows NumberBoxes | **Done:** compact, 96 wide. But the box's left edge moves with the unit's length (min vs 字/分钟, `zh-light/landed-zh`). |
| 8c | "Microphone" twice in search | **Not done** (`search-en.png`, both platforms). |
| D1 | Selected keycap in ink with ✓ | **Done** on both platforms. Windows badge contrast is weak (A4). |
| D2 | Send key segmented; Switch key as a Chord | **Done.** macOS alignment is off (A1). Windows SelectorBar isn't shown in any picture. |
| D3 | General's long middle | **Partly.** The meter is at rest and the capsule pictures are on their own line. Still no `mid-*-general` picture, so the "While recording" card was never seen whole. |

## Must-fixes (visual defects)

**A1. macOS: the Send key segmented control ends at x≈851; every other control ends at 896.**
- Pictures: `macos/en-light/settings-en-shortcut.png`, `en-light-live/…`, `zh-light/…`, `de-light/…`.
- Code: `ShortcutPage.swift` l.219–230. A segmented `Picker` with short labels doesn't stretch to its frame, so
  `.frame(width: PickerWidth.long)` centres it, the same bug as 9b #1.
- Change, either one:
  - Replace `.frame(width: PickerWidth.long)` with `.fixedSize().frame(maxWidth: .infinity, alignment: .trailing)`.
  - Or make the segments fill: `.frame(maxWidth: .infinity)` *inside* the 280 frame, which gives equal segments ending at 896.
    This is the better choice, since it matches the 280 Input device picker above.
- Move `rowPicker` from `GeneralPage.swift` to a shared place so both pages use one helper.

**A2. The permission tile titles are cut at the minimum size: Windows in every long language (English included), macOS in de.**
- Pictures: `windows/en-light/narrow-en-general.png` ("Keyboard & pa…"), `windows/fr-light/narrow-fr-general.png`,
  `windows/de-light/narrow-de-general.png`, `macos/de-light/narrow-de-general.png` ("Bedienungshil…").
- Cause: the "✓ Allowed" caption takes about 60 px of a 270 px tile.
- Code: macOS `GeneralPage.swift` `PermissionTile.state` (~l.484); Windows `GeneralPage.cs` `PermissionTile` (~l.744–760).
- Change: when the state is granted and the tile is narrow, drop the "Allowed" word and keep only the ✓ glyph, with
  "Allowed" as its tooltip and accessibility label. Use `ViewThatFits { full; glyphOnly }` on macOS, and a `SizeChanged`
  check under ~300 px on Windows. Alternatively put the state under the title, as the non-compact layout does. The title
  must never be cut.

**A3. Windows: the AltGr note is a grey filled `NoticeBar`, 70 px tall, on a page of white cards.**
- This is exactly what 9b #6 fixed on macOS. The two platforms now differ: macOS has a hint row inside the hero card;
  Windows has a separate grey box between sections.
- Pictures: `windows/en-light/settings-en-shortcut.png`, `de-light/…`, `zh-light/…`, `en-dark/…`.
- Code: `ShortcutPage.cs` l.207–212.
- Change: add it to `shortcut.Body` as a `CardRow` after a divider, as on macOS:
  - Glyph: `Glyphs.Info` or a keyboard glyph.
  - Title: "Right Alt is AltGr on German, French… layouts".
  - Put the rest of the sentence in the row's `Help`.
  - Keep the second, Ctrl + Alt `NoticeBar` only when it applies.

**A4. Windows: the ✓ in the selected-key badge is a thin, grey-looking 1 px stroke.**
- It reads as a faint circle in light mode. macOS is crisp.
- Picture: crop of `windows/en-light/settings-en-shortcut.png` at (518,228).
- Code: `ShortcutPage.cs` `HeroKey` l.562: `Ui.Icon(Glyphs.CheckMark, IconSize.Small, Brand.InkBrush)`.
- Change: use the filled or bold check glyph (Fluent `checkmark_12_filled`, or `FontWeight = Bold`) at 10 px. Or invert
  the badge to an ink fill, an onInk check and a 1.5 onInk edge, so it reads on the white key backdrop too. Make BadgeSide 18.

**A5. Smaller items:**
- "Microphone" is listed twice in search. Drop the section entry: `SettingsIndex.swift` l.131, `SettingsIndex.cs` l.108.
- Windows Undo glyph: add `arrow_undo` to `FluentIcons.ttf`, then change `ActionGlyph` (`ShortcutPage.cs` l.284).
- Windows NumberBox: give the unit a fixed-width column (e.g. 48) so the boxes line up across languages
  (`GeneralPage.cs` ~l.165 and l.272).
- macOS Language picker is content-wide (110). Spec §4.0 wants 160. Use `.frame(maxWidth: .infinity)` inside the frame,
  as in A1, so every short picker has one left edge too.

## Design changes that would lift the score most

1. **The CI pictures need to show the middle of both pages** (`mid-*-general`, `mid-*-shortcut`): the "While recording"
   card with the capsule pictures, Command mode on with its Chord, the More shortcuts rows, and the Windows SelectorBar
   Send key.
   - That is about a third of each page that neither round has judged. The WO-46 report itself flags the SelectorBar
     width at the minimum as untested.
   - Owner: `UISnapshots.swift`, and the Windows snapshot runner.
2. **Windows Shortcut: match macOS's hero card.** Put the AltGr hint in the card (A3) and keep the hero's bottom padding
   the same as macOS. Then the two hero cards read the same. With A3 and A4, Windows Shortcut reaches about 8.
3. **General: a small "status" accent in the masthead row on both platforms** (e.g. "Ready · Fn" or the version and
   "Up to date" at the masthead's end). Below the hero, General is still a long list of identical rows; one live fact at
   the top gives it a reason to be opened. This is optional. The page is calm enough to keep as is.

## Settings check (2.14.1 → 9c)

Nothing from the 2.14.1 pictures is missing.
- **General:** every setting is present: Permissions ×2, Inserting text ×5, While recording (Sounds, Mute, Live preview,
  capsule position, Max recording), Microphone ×3, Preferences ×3, Settings file, Updates ×3, About ×3.
- **Shortcut:** the 4 macOS / 3 Windows keys, Record shortcut, the Fn hint (macOS) and AltGr note (Windows), Command
  mode, Send key (macOS; Windows not shown), the Links switch, and the 10-link fold.
- Not visible in any new picture, but present in code:
  - More shortcuts rows 2–3, Open Scratchpad and Undo (`ShortcutPage.swift` l.237, `ShortcutPage.cs` l.265).
  - The Windows Send key (`ShortcutPage.cs` l.227).
- "Show Home when opened at login" is still conditional, as in 2.14.1.

## Keep or redo

**KEEP both pages, on both platforms, and polish.**
- macOS General and Shortcut are at 8: they hold up next to System Settings and Raycast's settings.
- Windows needs A2–A4 (a few hours of work) to join them.
- Fix A1 first. It is a one-line regression of the exact class this round set out to remove.
