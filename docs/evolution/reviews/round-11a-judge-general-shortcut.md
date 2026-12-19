# Round 11a judge: General and Shortcut ("quiet sheet", PR #95)

*Judged 2026-12-19 from the CI pictures in `r11shots/pr-95` against 2.15.0 (`shots/pr-92`) and the round-9c review.
Pictures read: macOS en-light, en-dark, en-light-live, en-light-used, de-light, de-dark, zh-light; Windows en-light,
en-dark, de-light. Sizes: default, narrow, wide, bottom, landed. Also read the owner's mockup
(`research/round11-general-liked.png`).*

## Scores (9c baseline → 11a)

| Page | Platform | Looks | Usability | Verdict |
|---|---|---|---|---|
| General | macOS | 8.0 → **8.5** | 8.0 → **8.5** | Clearly better and close to the mockup. The tiles, icons and masthead are gone. Hairlines are even, the switches are calm green and the pop-ups hug their values. Wide is two columns, as in the mockup. Held back by truncation in the two-column layout (About links, German Settings file buttons) and by About landing mid-page in one column. |
| General | Windows | 7.5 → **8.0** | 7.5 → **8.0** | Same sheet, and the 9c "Keyboard & pa…" cut is gone. Windows controls still look like WinUI defaults next to the quiet rows: a 220 px Input device box with empty fill, NumberBoxes with the unit outside and a centre spin glyph, taller than the pop-ups. Two columns never appear in CI, because the wide window is clamped to about 1028. |
| Shortcut | macOS | 8.0 → **8.0** | 8.0 → **7.5** | Calmer and consistent with General. 9c A1 is fixed: Send key now ends on the edge. But the four big preset keycaps became a small "Fn ⌄" chip, so the choice of key is now one hidden menu away, and Record shows only on hover. At wide, the right column runs far longer than the left (Links open). |
| Shortcut | Windows | 7.5 → **7.0** | 7.5 → **7.5** | The rows are good. The AltGr note is still a filled, bordered card (WinUI InfoBar) with 24 px padding. It is the loudest thing on the page and breaks the sheet. The copy buttons and the chevron in Links stop about 15 px short of the right edge. Send key isn't shown whole in any picture. |

## What works

- **One left edge, one right edge on macOS.** Labels, titles and hairlines all start at the column's left edge. Switches, pop-ups, steppers and buttons end on the right edge (901 at default, 887/1367 at wide). Nested Links rows indent 16 px with their own hairlines. There are no double lines. Each section's first hairline sits under its label, and the last row has no bottom line, exactly as in the mockup.
- **Vertical rhythm.** Rows are 36–37 px, rows with a description about 42 px, and the gap between sections is even throughout. In the live window the title sits about 64 px from the top (`en-light-live/settings-en-general.png`), which matches the mockup's breathing room. The non-live CI pictures crop the titlebar, so the title only *looks* tight there.
- **Light mode is as good as dark.** #FBFBFA with faint hairlines, and the dark-green switch reads well. Status values ("✓ Allowed") are quiet secondary text, as specified.
- **Every General setting has a row.** Permissions ×2; Inserting ×5; Input device, Test, Keep ready; About + 3 links; While recording ×5; Language, Open at login (+ Show Home when on, in `GeneralPage.swift` l.209), Typing speed; Settings file; Check automatically + Check now; Show log + Copy diagnostics. Shortcut: dictation key (with presets + Record in its menu), Fn hint + Keyboard Settings, 3 action shortcuts, Command mode, How it works, Send key, Links toggle + 10 copyable links.
- **zh** fits easily, with no clipping.

## MUST-FIX

**M1. macOS two-column General truncates text (en and de).**
- Pictures: `macos/en-light/wide-en-general.png` shows "Report an iss…". `macos/de-light/wide-de-general.png` shows "Alle Version…", "Problem mel…" and "Exportiere… / Importiere…" (the buttons lose their final "n"). In the same picture the title "Einstellungen exportieren oder importieren" wraps.
- Cause: a 432 pt column has to hold the title, a subtitle and three links. The buttons can be compressed.
- Code: `GeneralPage.swift` `AboutSection` (l.374ff); `SettingsFile.swift` l.116–125.
- Fix:
  - Give links and buttons `.fixedSize()` and let the *title* wrap instead.
  - For About, move the three links under the version as its description line (left side), or keep two links and move "Report an issue" next to Copy diagnostics under Updates, where its tooltip already points.
  - Do the same on Windows (`GeneralPage.cs`) before Windows gets real two-column width.

**M2. In one column, About sits in the middle of the page.**
- Pictures: `macos/en-light/settings-en-general.png` and `windows/en-light/wide-en-general.png` show About between Microphone and While recording. `landed-en.png` shows the About row at the top of the scrolled view.
- Cause: `SheetColumns` lays out left, then right, so About (last on the left) lands mid-page. At the default 960 window *every* user sees this order.
- Code: `GeneralPage.swift` body l.28–39 (`SheetColumns { … AboutSection() } right: { … }`); Windows `GeneralPage.cs`, where the columns are built.
- Fix: give `SheetColumns` an optional single-column order, or a "trailing" section that goes last in one column, so About ends the page after Updates.

**M3. Windows: the AltGr note is a filled card.**
- Pictures: `windows/en-light/settings-en-shortcut.png`, `wide-en-shortcut.png`, `de-light/narrow-de-shortcut.png` (three lines in de).
- Code: `DesignSystem.cs` `NoticeBar` (l.1892, wraps a WinUI `InfoBar`); used at `ShortcutPage.cs` l.149–159.
- Fix, either one:
  - (Better, and it matches macOS's Fn hint.) Make it a row in the Dictation shortcut section, under a hairline: the title "Right Alt is AltGr on German/French layouts", with the rest in the "?" tip.
  - Restyle `NoticeBar` for sheets: no fill, a 1 px tinted left rule, 12 px text, as the brief §1 says.
- The orange warnings use the same control, so the fix applies to them too.

**M4. Windows General controls don't match the sheet's control spec (26 px, hug the content, unit inside).**
- Input device is a fixed 220 px ComboBox, with "System default" left-aligned in a wide empty fill. macOS hugs the value (`windows/en-light/settings-en-general.png` vs `macos/en-light/settings-en-general.png`). Code: `GeneralPage.cs` `MicrophonePickerWidth = 220` (l.386), used at l.33. Use `MinWidth = 0` plus a `MaxWidth` like Capsule position and Language.
- The NumberBoxes (Maximum recording, Typing speed) are about 32 px tall. The number is left-aligned, the spin glyph sits in the middle and the unit is outside the box. The box's left edge also moves with the unit ("20 min" vs "100 wpm"; de "Min." vs "Wörter/Min." in `windows/de-light/bottom-de-general.png`). This is a carry-over of 9c 8b.
  - Code: `GeneralPage.cs` `NumberField` (l.297), `NumberWidth`.
  - Fix: fixed width, the control height token, and the unit inside the box on the right in secondary text, like macOS `SheetNumberField`.

**M5. The order of Import and Export differs between the apps.**
- macOS shows "Export… Import…". Windows and the mockup show "Import… Export…" (`macos/en-light/bottom-en-general.png` vs `windows/en-dark/bottom-en-general.png`).
- Code: `SettingsFile.swift` l.120–124 vs `GeneralPage.cs` l.336.
- Fix: pick one order on both. Import, Export matches the mockup.

**M6. Right edge isn't one line.**
- Windows Links: the copy buttons and the fold chevron end at x≈889, while every other control ends at 904 (`windows/en-light/bottom-en-shortcut.png`, `en-dark/bottom-en-shortcut.png`). Code: the Links fold rows in `ShortcutPage.cs` (trailing padding on the copy `Button`, or the FoldRow inner margin).
- macOS text links (`SheetLinkButtonStyle`: "Keyboard Settings", "Check now", "Show log", About links) end 4–5 px inside the edge (882 vs 887 at wide, 897 vs 901 at default). Code: `DesignSystem.swift` `SheetLinkButtonStyle`. Fix: drop the trailing padding, or put the hit area outside the text with a negative trailing inset.

**M7. Shortcut: the choice of dictation key is now hidden.**
- 2.15.0 showed Fn / Right ⌘ / Right ⌥ / Right ⌃ as one-click keycaps (`shots/pr-92/macos/en-light/settings-en-shortcut.png`). Now it's a small "Fn ⌄" chip, and Record appears only on hover (`ShortcutRow … revealed:`).
- Fix: show "Record" (and "Reset" when changed) always, as quiet text before the chip, or add the description "Fn · or pick another key" under "Start dictating". Keep the menu.
- Code: `ShortcutPage.swift` `dictationSection` / `ShortcutRow`; Windows `ShortcutPage.cs` `DictationSection`.

## Should decide (owner-visible)

**At the default window (960 × 660) General is one column, so the owner never sees the two-column layout he liked unless he widens the window.**
- Two columns need a content width of ≥ 860, which means a window of about 1160 or wider.
- Options:
  - Open Settings pages at about 1180 × 760 by default.
  - Or lower `Sheet.twoColumnsFrom` to about 760 (two 356 pt columns). The longest English row, "Save to Scratchpad when there's nowhere to type", fits about 330 + switch, but de would wrap.
- My pick: a wider default window (both apps), with the threshold unchanged.
- Also: Windows CI clamps wide to about 1028, so the Windows two-column layout has never been seen. A real 1600 picture is needed before release.

## Nice-to-have

- Shortcut wide: the right column (How it works, Send key, Links) is twice the left's height. Move "How it works" to the bottom of the left column, so each column has about one screen. Or put Links last on the left.
- Move the caption "A single modifier (Fn, right ⌘…) or a combination…" from under "How it works" to the "Start dictating" row as its description; it explains that row. In de it breaks after "(⌥" (`macos/de-light/wide-de-shortcut.png`): use a no-break space after ⌥ / Alt in the string.
- The selected segment of Send key is grey. The brief's accent is the calm green for "selected". Consider a green-tinted selected segment so it matches the switches.
- Windows "Not set" chips have solid borders; macOS uses dashed ones. Pick one; dashed reads better as "empty".
- The Test microphone meter at rest is an empty grey bar that looks disabled. The mockup's small bar glyph reads better at rest.
- macOS "Fn ⌄" chip: a bordered keycap inside a filled pop-up is a box in a box. Drop the keycap border inside the pop-up.
- de strings mix forms of address: "während Sie sprechen" vs "Deine Tippgeschwindigkeit" / "Halte das Tastenkürzel". Also "Importieren …" has a space before the ellipsis (Windows de bottom) and "Exportieren…" doesn't.
- Windows Send key: no picture shows it whole. The wide picture's top edge suggests about 312 px vs 188 on macOS. Add a `mid-*-shortcut` picture and make the SelectorBar hug its content.
