# Round 11 design direction: "Quiet sheet" settings pages (2.16.0)

Owner's brief (Dec 19, Tyler): keep Home and the main sidebar as they are (2.15.1). Restyle the settings pages
("二级菜单") after the General mockup he liked (`round11-general-liked.png`, option F "Graphite" from the round-10
canvas, `F-General.dc.html`): plain big title, quiet section labels, rows separated by hairlines, a control on the
right, two columns on a wide window. Bold changes are welcome where a page needs another layout (Models, Providers,
Apps, Vocabulary & Style, History). Final call is on taste. Every feature and every setting stays reachable
(Settings search lands on each row). macOS and Windows change together. The HUD capsule is frozen.

Research behind it: `round11-competitors.md` (Typeless's settings sheet: title + one grey line on the left, one
control on the right, one long scroll per section; Superwhisper/VoiceInk model lists: a short recommended list with
speed/accuracy and a cloud/local badge, the rest behind "Show all"; Wispr/Superwhisper show clean-up levels as before
and after examples).

## 1. The page (every settings page: General, Shortcut, Vocabulary & Style, Apps, Providers, Models; History keeps
its own list but takes the same header and type)

- No masthead tile, no subtitle paragraph, no hue colour on the page. A plain title: 24 pt semibold (Windows 24 px
  Semibold), tight tracking, 8 pt from the top of the content area, 28 pt above the first section. A page may put one
  quiet action at the title's trailing end (e.g. History's filter, Models' "Show all").
- Content column: centred, max 912 pt. Padding 40 pt left/right.
- Two columns when the content column is ≥ 860 pt wide: two equal columns, 48 pt gutter, each page decides which
  sections go left and right (sections never split). Under 860 pt: one column, max 640 pt, sections in reading order.
- Sections: a label (13 pt medium, secondary colour, no uppercase, no icon), 8 pt, then rows. 24 pt between sections
  in a column.
- Rows: min height 36 pt, 5 pt vertical padding, a 1 px hairline on TOP of every row (the first row's hairline sits
  under the label). No card background, no rounded container, no row icons (the `icon:` parameter stays in the API for
  search and accessibility but isn't drawn). Left: title 13 pt regular primary; optional description 12 pt secondary,
  one or two lines, under it. Right: the control, 10 pt between controls. Long help that used to be a paragraph becomes
  a short description line plus the existing "?" tip for the rest — never lose the text.
- Nested/folded rows (FoldRow): indent 16 pt, same hairlines.
- Banners/warnings stay, but flat: a 1 px tinted hairline box or a tinted left rule, no filled card.

## 2. Controls

- Switch: 28 × 16, track off = neutral fill, knob neutral; on = calm green track with a light knob.
  Dark: off #383838 / knob #9A9A9A; on #5FB38A / knob #F2F2F2. Light: off #D9D9D9 / knob #FFFFFF; on #3E9B6E / knob
  #FFFFFF. (Both apps already have a custom switch style: restyle it, don't replace the control.)
- Pop-up / menu button: 26 pt tall, 8 pt radius, filled with the control fill (dark #212121, light #EFEFEF), no
  border, text 13 pt secondary-primary, a small chevron. Buttons: same shape and fill, primary text. Link-like actions
  ("Check now", "Project page"): text only, secondary colour, 12–13 pt.
- Text fields / steppers: same fill, 26 pt, unit label inside in secondary colour (like "97 wpm").
- Status values ("✓ Allowed"): secondary text with a small check, no pill.

## 3. Colour (settings pages only; Home, sidebar, HUD unchanged)

| token | dark | light |
|---|---|---|
| page background | #151515 | #FBFBFA |
| hairline | #262626 | #E8E8E6 |
| primary text | #EDEDED | #1C1C1C |
| secondary text | #9A9A9A | #6B6B6B |
| control fill | #212121 | #EFEFEE |
| control fill hover | #2A2A2A | #E6E6E4 |
| accent (switch on, selected) | #5FB38A | #3E9B6E |
| warning text/rule | the existing Brand.warning |

Define these once as tokens in each app's design system (macOS `DesignSystem.swift`, Windows `UI/DesignSystem.cs`),
used by the shared row/section components. Keep the strict design-token lint passing.

## 4. Pages that need their own layout (wave 2)

- General: two columns exactly as the mockup (left: Permissions, Inserting text, Microphone, About; right: While
  recording, Preferences, Settings file, Updates & diagnostics). Every current General setting must have a row.
- Shortcut: two columns: left the shortcut list (each action a row with its keycaps on the right, record/reset as text
  actions on hover), right the options (hold vs toggle, Esc behaviour, etc.).
- Models: one column of three steps ("Speech to text", "Clean-up", "Translation/other" as they exist), each a short
  list: the chosen model as a row with provider mark, price per hour/1M tokens in secondary text, a speed/accuracy hint
  if known, and "Change" opening the existing picker. Backups, hosts, advanced knobs behind a "More options" fold per
  step. A price/usage note at the end. Keep every setting.
- Providers: a list of providers as rows (mark, name, key status "Key set ✓" / "Add key", a test action); the key field
  opens inline under the row. Local/on-device as its own section.
- Vocabulary & Style: two columns: left Vocabulary (add field at the top, entries as rows), right Style (strength as a
  segmented control with a before/after example sentence under it; learn-my-style rows).
- Apps: the per-app profiles as rows (app icon allowed here: it identifies the app), selected app's settings opening
  inline under it.
- History: keep the list, adopt the title, type, hairlines and colours.

## 5. Process

Wave 1: tokens + shared components (both apps) + General two-column. CI screenshots → judge General against the
mockup. Wave 2: per-page layouts. Judges per page from CI screenshots (light + dark, wide + narrow, zh + de for
length). Release 2.16.0 when every page has moved.
