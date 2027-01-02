# OpenTypeless logo

<p align="center">
  <img src="mark.svg" height="120" alt="OpenTypeless mark">
  &nbsp;&nbsp;&nbsp;&nbsp;
  <img src="app-icon.svg" width="140" alt="OpenTypeless app icon">
  &nbsp;&nbsp;&nbsp;&nbsp;
  <img src="app-icon-dark.svg" width="140" alt="OpenTypeless app icon on charcoal">
</p>

**A key, a voice, a cursor.** You hold a key (the amber block), you speak (the three white bars), and text appears at the
cursor (the crimson I-beam), which stands behind the key and shines through it. Amber is the voice and crimson the
cursor everywhere in the app too ([DESIGN-LANGUAGE.md](../DESIGN-LANGUAGE.md)).

The mark stands on its own, with no plate: both colours hold on white and on black. Windows uses it like that, since
Windows icons carry their own silhouette. macOS puts it on a white plate on Apple's icon grid (824 px on a 1024 px canvas,
with a soft shadow).

## Files

| File | Use |
|---|---|
| [`mark.svg`](mark.svg) | The mark alone, no plate. Light or dark backgrounds, the website, print. |
| [`app-icon.svg`](app-icon.svg) | The mark on its white plate: app stores, social cards, anywhere an app icon is expected. |
| [`app-icon-dark.svg`](app-icon-dark.svg) | The same on a charcoal plate, where a white one would be too bright. |
| [`mark-mono.svg`](mark-mono.svg) | One colour (`currentColor`), the key at half strength: the menu bar and the tray. |
| `macos/Resources/AppIcon.icns`, `.png` | The macOS icon, 16 to 1024 px. Every README shows the PNG. |
| `windows/src/OpenTypeless/Assets/AppIcon.ico`, `.png` | The Windows icon, 16 to 256 px. |

The icons are drawn by hand and not generated: the sizes up to 64 px have their own drawings, with fewer details and the
strokes on whole pixels. Replace the files to change them, then run
[`scripts/app_marks.py`](../../scripts/app_marks.py), which takes the small drawings out of the `.ico` for the apps to
show beside their name (`AppMark`).

## In one colour

Inside the app and in the menu bar or tray the mark is drawn in code, by `Logo` in
`macos/Sources/OpenTypeless/DesignSystem.swift` and in `windows/src/OpenTypeless/UI/DesignSystem.cs` (and `TrayGlyphs`),
with the same numbers on both. The bars and the cursor stay; what you speak into changes shape:

| State | Shape |
|---|---|
| Ready | The key, at half strength with the bars cut out, and the cursor solid in front of it |
| Recording | A filled disc with the bars and the cursor cut out |
| Processing | A ring round the bars (half strength) and the cursor |

The menu-bar panel's head shows the bars and the cursor alone, in its own circle (`VoiceBars`).

## Colours

| | Hex | |
|---|---|---|
| Key | `#FF8200`, `#FFA90C`, `#FFB41A` | Amber, top left to bottom right |
| Cursor | `#FF4D6A` to `#E8173F` | Crimson, top to bottom |
| Light through the key | `#FF5E9C`, `#FF91BF`, `#FFBAD0`, and `#FFE84F` around it | |
| White plate | `#FFFFFF` to `#F8F6F4` | Top to bottom |
| Charcoal plate | `#2E2D31` to `#161618` | Top to bottom |

## Use

- Keep clear space around the mark of at least the cursor's width.
- Keep the key amber and the cursor crimson; don't give the bars colours of their own.
- Don't put the coloured mark on orange or red backgrounds; use the one-colour version in white there.
- Don't add a microphone, a speech bubble or an outline, and don't stretch, rotate or re-space the parts.
