# Round 11b judge: General and Shortcut ("quiet sheet", PR #95 after the 11a fixes)

*Judged 2026-12-19 from the CI pictures in `r11b/pr-95`, against 2.15.0 (`shots/pr-92`, the round-9c baseline) and
11a (`r11shots/pr-95`). Pictures read: macOS en-light (default, wide, bottom), en-dark-live, de-light (wide, bottom),
de-dark (default, narrow), fr-light wide; Windows en-light (default, wide, bottom), en-dark default and bottom
(zoomed), de-light bottom and narrow, de-dark narrow, fr-dark. Also read the owner's mockup
(`research/round11-general-liked.png`). The code was checked where a cause was unclear.*

## Scores (9c → 11a → 11b)

| Page | Platform | Looks | Usability | Verdict |
|---|---|---|---|---|
| General | macOS | 8.0 → 8.5 → **9.0** | 8.0 → 8.5 → **8.5** | This is now the mockup. At wide nothing truncates in en, de or fr. About sits under its version on the left. Import comes before Export. In one column About ends the page. Edges, hairlines and rhythm are clean in light and dark. |
| General | Windows | 7.5 → 8.0 → **8.5** | 7.5 → 8.0 → **8.5** | The microphone pop-up hugs its value. The number fields are 26 px tall with the unit and stepper inside, and both share one left edge (en and de). Same order and same About as macOS. The two-column layout still hasn't been seen, because CI clamps wide to 1028. |
| Shortcut | macOS | 8.0 → 8.0 → **8.5** | 8.0 → 7.5 → **8.5** | 11a M7 is fixed: Record is always shown, and a Common keys row brings back one-click presets. Held back by one defect: Common keys is a system segmented control, while Send key on the same page is the sheet's own (M1 below). |
| Shortcut | Windows | 7.5 → 7.0 → **8.5** | 7.5 → 7.5 → **8.0** | The AltGr InfoBar is gone and is now a plain row with its text in the "?" tip. The copy buttons and the chevron end on the edge. Send key is shown whole at wide and matches Common keys. It is the calmest Windows page so far. |

## 11a must-fixes: status

| 11a | Status | Evidence |
|---|---|---|
| M1 two-column truncation (en/de) | **Fixed** | `macos/en-light/wide-en-general.png`, `de-light/wide-de-general.png`, `fr-light/wide-fr-general.png`: the links sit as a line under "OpenTypeless 2.15.1". "Importieren… / Exportieren…" are whole. Only the title "Einstellungen exportieren oder importieren" wraps, as asked. |
| M2 About in the middle of one column | **Fixed** (both apps) | `macos/en-light/bottom-en-general.png`, `windows/en-light/bottom-en-general.png`, `de-light/bottom-de-general.png`: About is the last section, after Updates. At wide it closes the left column (`SheetColumns … last`). |
| M3 Windows AltGr filled card | **Fixed** | `windows/en-light/settings-en-shortcut.png`, `de-light/narrow-de-shortcut.png`, `fr-dark/settings-fr-shortcut.png`: one hairline row, "Right Alt is AltGr on German or French layouts", with the long text in `Help`. The Ctrl+Alt note is a row in More shortcuts, and warnings are flat `Banner`s. |
| M4 Windows General controls | **Fixed** | Input device hugs "System default" (`windows/en-light/settings-en-general.png`). Maximum recording and Typing speed are 26 px tall, with the unit and stepper inside and one shared left edge, x≈764 in en and de (`bottom-en-general.png`, `de-light/bottom-de-general.png`). |
| M5 Import / Export order | **Fixed** | Import… then Export… on both apps, in every language checked. |
| M6 right edge | **Fixed** | The macOS text links ("Keyboard Settings", "Show log") end on the column edge (900/901). The Windows copy buttons and fold chevron end at 902–903, against 904 for the switches, which is within the 2 px a WinUI glyph box adds. |
| M7 dictation key hidden | **Fixed** | "Record" is always visible before the chip, and the Common keys row offers Fn / Right ⌘ / Right ⌥ / Right ⌃ (Windows: Right Alt / Ctrl / Shift) in one click. |

## What works

- **General is the mockup on both apps.** It has one left edge, the hairline on top of each row, no last-row line, calm green switches, pop-ups that hug their values, and quiet secondary status values. Light (#FBFBFA) is as good as dark.
- **Long strings fit.** In de and fr at wide, every control is whole. Only titles and descriptions wrap, which is the intended behaviour. zh has plenty of room.
- **Parity.** General and Shortcut on Windows now read as the same design as macOS: the same sections in the same order, the same About, the same Common keys row and the same flat AltGr notes as rows.
- **Every setting is still reachable.**
  - General: Permissions ×2; Inserting ×5; Input device, Test and Keep ready; While recording ×5; Language, Open at login, Typing speed; Import / Export; Check automatically / Check now; Show log / Copy diagnostics; About with 3 links.
  - Shortcut: dictation key (chip menu, Record, Common keys), Fn / AltGr hint, 3 action shortcuts, Command mode, How it works, Send key, Links toggle with 10 copyable links.

## MUST-FIX

**M1. macOS Shortcut has two different segmented controls on one page.**
- Pictures:
  - `macos/en-light/settings-en-shortcut.png`, `wide-en-shortcut.png` (zoomed): Common keys is the system segmented control. It has a darker grey selected segment, a grey fill and separators between segments. "Right ⌃" sits tight against the right end.
  - `macos/en-light/bottom-en-shortcut.png`: Send key, a few rows below, is the sheet's control, with a white raised pill on a light fill.
  - The dark pictures (`de-dark/narrow-de-shortcut.png`) show the same mismatch.
  - Windows uses one `SegmentedChoice` for both, which matches macOS's Send key. So macOS is the odd one out, and the parity breaks too.
- Code: `macos/Sources/OpenTypeless/ShortcutPage.swift` `presetPicker` (l.273–279, `.pickerStyle(.segmented)`). Line 395 already says the sheet uses "the sheet's neutral segments … not the system's".
- Fix: build Common keys with `SheetSegmented` (selection index −1 = none while a recorded key is in use), so both controls on the page share one shape, fill and selected state.

No other real defects found on these two pages.

## Still to decide (carried from 11a, owner-visible)

- **The default window doesn't show two columns.** At 960 × 660 both pages are one column, so the owner sees the mockup's two-column layout only after widening the window. My pick is still a wider default for Settings (about 1180 × 760, on both apps).
- **Windows two-column has never been pictured.** The CI wide picture is clamped to 1028. One real ≥ 1200 Windows picture of General and Shortcut is needed before 2.16.0 ships.

## Nice-to-have

- **Windows number fields are about 140 px wide**, with the number pushed right and an empty fill on the left. macOS hugs them at about 77 px. A width of about 96 (en) / 128 (de "Wörter/Min.") would match. Zoomed, the number sits about 1–2 px above the unit's baseline. Align them on one baseline (`GeneralPage.cs` `NumberField`).
- **macOS dictation chip is still a box in a box.** "Fn ⌄" draws a bordered white keycap inside the filled pop-up (`KeyCaps` inside `SheetButtonStyle(popUp:)`). Drop the keycap border inside the pop-up. Windows has the same with "Right Alt".
- **Shortcut wide is unbalanced.** The right column (How it works, Send key, ten Links) runs to y≈890, the left ends at y≈440 (`macos/en-light/wide-en-shortcut.png`). Moving "How it works" under Command mode on the left would even the columns.
- **Common keys duplicates the chip menu's list.** That's acceptable for one-click access. With a preset chosen, the chip could show just the key and leave the presets to the row.
- **The Windows AltGr row has no visible hint until hover.** Its advice ("pick another shortcut if you type @ or €") is only in the hover "?". A one-line description, as the macOS Fn row has its "Keyboard Settings" action, would make it read as useful rather than as a bare statement.
- **German forms of address are mixed app-wide.** General's "Zeigt die Wörter in der Kapsel, während Sie sprechen" uses "Sie", next to "Deine Tippgeschwindigkeit" and "Halte das Tastenkürzel". `i18n/strings.json` holds about 18 de strings with Sie/Ihr. One pass to "du" is needed (not specific to these pages).
- **The Test microphone meter at rest is still an empty grey bar.** It looks disabled. The mockup's small bar glyph reads better.
