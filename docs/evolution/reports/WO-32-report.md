# WO-32 report: one look for every settings page, on General and Shortcut

*Worker, 2026-12-13. Branch `claude/wo-32`. Both platforms, in step. Neither the Swift nor the .NET toolchain is
available here, so neither platform was built: CI is the first build of this work. `python3 i18n/check.py`,
`python3 scripts/ci/test_design_tokens.py` and the `scripts/ci` unit tests pass.*

## What the page looks like now

- Every row leads with its icon on a 28 pt/px tile (radius 7, the neutral `tile` token: ink at 7 %, white at 10 % in
  Dark), the icon in the secondary ink.
- Rows are 44 pt tall on macOS, 52 with a line under the title (Windows 48 / 56 px, its text being 14 px). The divider
  between rows starts where the row's text starts, not at the card's edge.
- Cards have a 12 pt/px radius (was 14 on macOS, the 8 px overlay radius on Windows) and a 1 px hairline edge.
- Sections stand 24 apart; a section's title (headline weight, primary ink, the **?** kept) sits 8 above its card.
- The content is one column of at most 720, centred in the window.
- Five subtitles that repeated the title or the help are gone; one moved into the row's **?**; the About rows' lines
  became their **?**. Nothing was taken out of the help texts, and no setting is gone.
- Row buttons share one size: the regular bordered button on macOS (`rowButton()`), the standard `Button` on Windows.

On macOS, General and Shortcut leave the grouped `Form` for this layout (title pinned above a `ScrollView`, hairline
under it once scrolled, as before). The other macOS pages stay a grouped `Form` until they opt in with one line
(`SettingsPage.drawsCards`). On Windows the shared `SectionBody` changed, so **every** settings page now groups a
section's rows on one card with hairlines between them, as the Windows 11 Settings app's grouped sections do; the
tile shows on every `CardRow` that has a `Glyph`.

## Component API

### macOS (`DesignSystem.swift`, `SettingsWindow.swift`)

| Name | What it is |
| --- | --- |
| `Brand.tile` | Colour token `tile` (`#2C2C30` at 7 % / white at 10 %). |
| `Radius.card` | 12 (was 14). `Theme.cardRadius` follows it. |
| `Radius.tile` | 7, the icon tile's corner. |
| `Theme.cardBorder` | `Color.primary.opacity(0.07)`, the card's hairline edge. |
| `RowMetrics` | `inset` 14, `iconSide` 28, `iconGap` 8, `textInset` 50 (= inset + icon + gap), `minHeight` 44, `minHeightWithSubtitle` 52, `verticalPadding` 8. |
| `RowIcon(symbol:)` | The 28 pt tile with an SF Symbol in it; `CardRow(icon:)` uses it (it used `IconBadge(size: 24)`). Accessibility-hidden. |
| `View.rowButton()` | The one size for a row's buttons (`.controlSize(.regular)`). Replaces `.controlSize(.small)` on General, Shortcut and the settings-file row. |
| `EnvironmentValues.settingsCards` | `true` inside a cards page; read by `CardDivider`. |
| `CardDivider(inset: CGFloat? = nil)` | `nil` (the default) means: the text's leading edge on a cards page (50), else the card's inset (14). An explicit value still wins, so `CardDivider(inset: 0)` and other callers are unchanged. |
| `PageScaffold(page:form:cards:…)` | New `cards: Bool? = nil`; `nil` takes `page.drawsCards`. All existing call sites compile unchanged (it is last among the flags and defaulted, also in the `EmptyView` init). |
| `SettingsPage.drawsCards` | `true` for `.general` and `.shortcut`. Adding a case here moves a page to the new look. |
| `CardRow`, `CardSection`, `Card`, `SectionTitle` | Same initialisers. Outside a form: the tile, the new heights, the hairline edge, title in primary ink. Inside a form they draw as before. |

`LinksSection` (Shortcut) keeps its API. Its disclosure is now a row of its own (the code icon, the title, the count
and a chevron button with the same help and accessibility strings) instead of a `DisclosureGroup`, so it lines up with
the other rows; the link rows sit under it at the text inset.

### Windows (`UI/DesignSystem.cs`, `UI/SettingsPage.cs`)

| Name | What it is |
| --- | --- |
| `Brand.Tile`, `Brand.TileBrush(ElementTheme)` | Colour token `tile`, the same values as macOS. |
| `Radius.Group` | 12 (`// metric: radius.card`). Named `Group` because `Card.Radius` would shadow `Radius.Card` inside `Card`. |
| `Radius.Tile` | 7. |
| `Card.LargeRadius` | Now 12; `Card.Make(large)` always uses it (the parameter is kept for callers). `Card.Radius` (4) is unchanged. |
| `CardRow.Inset` (16), `TileSide` (28), `TileGap` (12), `TextInsetWithIcon` (56) | Public constants, for rows built by hand. |
| `CardRow.TextInset` | Where this row's text starts (56 with a glyph, 16 without). |
| `CardRow.Glyph` | As before; setting it now shows the tile. |
| `CardRow.Subtitle` | As before; it now also raises the row's minimum height from 48 to 56. |
| `SectionBody` | Same methods (`Add`, `Remove`, `Clear`, `Count`, `CardDivider`). It now holds one card for the section; each added element gets a 1 px hairline above it (starting at the row's `TextInset`, a `FoldGroup`'s 56, or else 16), hidden above the first visible element, and the card collapses while no element is visible. `CardDivider()` adds nothing visible any more (the hairlines are automatic), so callers that add one keep working. |
| `CardSection` | Same API; the title sits 8 above the card, its highlight bleed follows. |
| `SettingsPage.FormWidth` | 720 + the page margins; sections 24 apart. |

`scripts/ci/test_design_tokens.py` now requires the `tile` token and the `radius.card` and `radius.tile` metrics on
both platforms (`radius.card` was macOS-only).

## Before → after, row by row

Icons: macOS SF Symbol / Windows `Glyphs` name. "Help" means the text now behind the row's **?**.

### General

| Section | Row | Icon (macOS / Windows) | Line under the title |
| --- | --- | --- | --- |
| Permissions | Microphone | `mic` / Microphone (new tile; was a 24 pt badge) | none, unchanged |
| Permissions | Accessibility (Windows: Keyboard & paste) | `accessibility` / Keyboard | none, unchanged |
| Inserting text | Restore clipboard | `doc.on.clipboard` / Paste | none, unchanged |
| Inserting text | Save to Scratchpad when there's nowhere to type | `note.text` / Page | none, unchanged |
| Inserting text | Fit to surrounding text | `textformat` / TextStyle | **removed** ("Adjusts spacing and capitals at the cursor"; the help already says it) |
| Inserting text | Press Return / Enter after inserting | `return` / Enter | none, unchanged |
| Inserting text | Say "new line" for a line break | `paragraphsign` / Paragraph | none, unchanged |
| While recording | Sounds | `speaker.wave.2` / Volume | **moved to help** ("Soft chime when recording starts and stops") |
| While recording | Mute audio while recording | `speaker.slash` / Mute | none, unchanged |
| While recording | Live preview (beta) | `eye` / Eye | **removed** ("Shows your words above the capsule as you talk"; in the help) |
| While recording | Capsule position | `rectangle.bottomthird.inset.filled` / Placement | none, unchanged |
| While recording | Maximum recording | `timer` / Timer | none, unchanged |
| Microphone | Input device | `mic` / Microphone | none, unchanged |
| Microphone | Test microphone | `waveform` / MicPulse | kept (only while testing: what to watch for) |
| Microphone | Keep microphone ready | `bolt` / Flash | **removed** ("Recording starts the instant you press the key"; the help's first sentence) |
| Preferences | Language | `globe` / Language | none, unchanged |
| Preferences | Open at login | `power` / Power | none, unchanged |
| Preferences | Show Home when opened at login | `house` / Home | none, unchanged |
| Preferences | Your typing speed | `gauge.with.dots.needle.67percent` / Speed | none, unchanged |
| Settings file | Export or import settings | `square.and.arrow.up` / Export | none, unchanged |
| Updates | OpenTypeless *version* | `arrow.down.circle` / Download (was Rocket) | kept (the update status) |
| Updates | What's new in *version* | `newspaper` / News | kept (the release notes) |
| Updates | Check automatically | `arrow.triangle.2.circlepath` / Sync | none, unchanged |
| Updates | Diagnostics | `waveform.path.ecg` / DataUsage (was Page) | none, unchanged |
| About | Project page | `chevron.left.forwardslash.chevron.right` / Code | **moved to help** ("Open source, MIT licence") |
| About | All releases | `list.bullet` / List | **moved to help** ("Every version and what changed") |
| About | Report an issue | `exclamationmark.bubble` / Message | **moved to help** ("Copy diagnostics first, under Updates") |

### Shortcut

| Section | Row | Icon (macOS / Windows) | Line under the title |
| --- | --- | --- | --- |
| Dictation shortcut | the current shortcut and its preset picker | none (the hero; divider now at the card inset) | unchanged |
| Finish and send | Send key | `paperplane` / Send | **removed** ("Ends the dictation, then sends the text"; the help says it in full) |
| More shortcuts | Paste last dictation | `doc.on.clipboard` / Paste | none (the action's text was already the help) |
| More shortcuts | Undo last insertion | `arrow.uturn.backward` / Undo | none |
| More shortcuts | Open Scratchpad | `note.text` / Page | none |
| Edit selected text by voice | Command mode | `wand.and.stars` / Wand | **removed** ("Hold the dictation shortcut and press … too: …"; the section's help explains it with the key) |
| Edit selected text by voice | Switch key | `shift` / Shift | kept (only when it clashes with translation mode) |
| Links | Let links start dictation | `mic` / Microphone | none, unchanged |
| Links | Links for launchers and scripts (disclosure) | `chevron.left.forwardslash.chevron.right` / Code | none; the count stays at the end. Windows: a `FoldGroup` row in the section's card (was an `Expander` below it); macOS: a row with a chevron (was a `DisclosureGroup`) |

The five strings no longer used were removed from `i18n/strings.json` (the check fails on unused keys); every text
that moved into help kept its key.

## Outside the owned files

- `macos/Sources/OpenTypeless/SettingsFile.swift`: the settings-file row on General got its icon
  (`square.and.arrow.up`) and `rowButton()`. Two lines; needed so General has an icon on every row.
- `macos/Sources/TypelessCore/TranslationsJSON.swift`: regenerated by `i18n/check.py`.
- Not touched: `SettingsSidebar`, `SystemSelectionHidden`, `SettingsWindowController`, HomePage, HistoryPage, the HUD.

## Side effects on pages not in this order

- The card radius (12) and hairline edge reach every card outside a form: Home, History, Apps, onboarding (macOS) and
  every `Card.Make` on Windows.
- `CardRow(icon:)` outside a form (Home, onboarding) now draws the tile and the new row heights.
- Windows: every settings page's sections become one grouped card. Explicit `CardDivider` insets (e.g. the Style
  page's `Inset = 0`) are no longer drawn; the automatic hairline is used instead. `FoldGroup` (Models page) indents
  its rows by 36, now 4 px off the 56 text inset; the Providers page's hand-built add row keeps the old padding
  (10 px, 62 high), so it is a little taller than the rows next to it. Both are for the orders that restyle those pages.

## Build risks (no compiler here)

- macOS: `onScrollGeometryChange(for:of:action:)` and `ScrollGeometry.contentInsets` (macOS 15+; the target is 26).
- macOS: the SF Symbol names `rectangle.bottomthird.inset.filled`, `gauge.with.dots.needle.67percent`,
  `exclamationmark.bubble`, `waveform.path.ecg` (a missing name draws nothing, it doesn't fail the build).
- macOS: the UI snapshots and the landing probe look for the page's scroll view; the cards page uses a SwiftUI
  `ScrollView`, assumed to be backed by an `NSScrollView` as the `Form` is.
- Windows: the nested `private sealed record Item` in `SectionBody`, `UnregisterPropertyChangedCallback` with the
  token from `RegisterPropertyChangedCallback`, the `FoldGroup` type pattern from `DesignSystem.cs` (same namespace,
  `internal`), and a `ContentControl` passed as `FoldGroup`'s trailing `Control`.
- Windows: nullable warnings-as-errors on the new code paths.
