# WO-13 report: the settings pages pass

*Worker, 2026-12-05. Branch `wo-13`, from `claude/evolution-round-2` at `a8f151b` (WO-11 revision). Not pushed.*

## What changed

### macOS
- **Strict, no raw sizes.** `SettingsPages.swift:1` and `AppsPage.swift:1` say `// design-tokens: strict`. Every
  `.system(size:)` is now a text style or an icon size: 11 / 11.5 → `caption`; 12 → `caption` when secondary, else
  `body`; 13 → `body`; 13 medium and 14 semibold → `headline`; the Base URL field → `TextStyle.body.font().monospaced()`;
  chevrons (9 and 11 pt) → `Font.icon(IconSize.small, weight: .semibold)`; the empty-state and fallback app symbols
  (28 / 24) → `IconSize.hero`.
- **Colour for state only.** The Fn banner is the neutral banner with an ink globe (`SettingsPages.swift:586`); the
  Providers "Get an API key" link is ink with `.tint(Brand.ink)`, as in the onboarding (`:849-855`); a dictation in
  progress is `Brand.voice` while recording and `Brand.ink` while processing (`:2163-2164`, was `.blue`).
- **Vocabulary chips** (`SettingsPages.swift:1885-1977`): `VocabularyChips` lays the terms out in `ChipFlow`, each a
  `VocabularyChip` (term in `body`, an ink outline at 40 %, a ✕ with help and accessibility label "Remove <term>"), and
  an add field (180 pt) at the end. Return adds; a typed or pasted comma, `，`, `、` or line break adds at once. Adding
  goes through `AppSettings.importVocabulary`, so duplicates (any case), over-long terms and the term limit behave as an
  import; what's left out is said in a caption under the chips (`StylePage.importSummary`, now `static`, no longer
  `private`). Removing rewrites the list joined with ", " (as `forget` already does). Import / Export, learned terms and
  `NoteEditor` (still used by the style note) are unchanged.
- **`ChipFlow`** (`DesignSystem.swift:620-680`), a `Layout`: rows left to right, a new row when the next view doesn't
  fit, each view centred on its row, a view wider than the row offered the row's width.
- **Sidebar logo** (`SettingsWindow.swift:144-147`): leading padding 16 → 6 pt (trailing stays 16), since the sidebar
  keeps its own row margin despite `listRowInsets(EdgeInsets())` and the WO-09 review measured the tile 10 pt right of
  the row icons.
- **Numeric markers**: 25 `// metric:` lines in `DesignSystem.swift` (text sizes, `IconSize`, `Space`, `Radius`,
  `Motion`).

### Windows
- **Strict, no raw sizes.** `GeneralPage`, `ShortcutPage`, `ProvidersPage`, `ModelsPage`, `StylePage` and `AppsPage`
  say `// design-tokens: strict` on line 1. All `Ui.Text(…, <number>)` and `FontSize = <number>` are `TextRole`s by the
  same mapping (the two editors' and the instructions box's `FontSize = 13.5` and the Base URL box's 12.5 removed: a
  `TextBox` is 14 px, Body, by default). Weighted labels became `Headline`; the provider field labels stay Medium as a
  weight variant of `Caption` (`ProvidersPage.cs:343-348`, still measured by `LabelColumn()`). The 12 numeric
  `Ui.Icon` sizes are `IconSize` constants (28 → `Hero`).
- **Colour.** The two AltGr notes on the Shortcut page are `Tint.Gray` (Informational, ink icon) instead of
  `Tint.Blue` (`ShortcutPage.cs:232, 238`; the severity was already Informational, the name now says neutral); the
  recording placeholder's dashed outline is `Brand.InkBrush` instead of `Palette.Brush(Tint.Accent)` (`:319`). The
  Providers link is a `HyperlinkButton`, whose text App.xaml already makes ink (`AccentTextFillColorPrimaryBrush`).
- **Vocabulary chips** (`StylePage.cs:242-358`): the same behaviour as macOS in a `ChipPanel`: chips (`Body`, a 1 px
  ink border at 40 %, corner radius 12, a borderless ✕ named "Remove <term>" by `Ui.Label`), the add field
  (`PlaceholderText` and automation name "Add a term") taking Enter, a typed separator, and paste: the `Paste` event is
  handled so a multi-line clipboard text arrives whole (a one-line `TextBox` would keep its first line). The list
  redraws when `Vocabulary` changes (learned or forgotten terms), keeping the field and its focus.
- **`ChipPanel`** (`DesignSystem.cs:867-925`), a `Panel` with the same algorithm as `ChipFlow`.
- **App icons** (`AppsPage.cs:258-266, 374-380, 559-618`): each profile row starts with a 28 px holder showing the
  generic app glyph (`SettingsPage.Apps.Glyph()`, `IconSize.Hero`, tertiary); `AppIcons.Icon` finds the executable's
  path off the UI thread (a running copy via `Win32.ProcessImagePath`, else `App Paths` in HKCU / HKLM), asks the shell
  for its 32 px thumbnail (`StorageFile.GetThumbnailAsync`), caches found icons by executable name, and returns
  nothing in snapshot mode (`UISnapshots.Active`), as macOS' `AppIcons` does.
- **Numeric markers**: 24 `// metric:` lines in `DesignSystem.cs`.

### Shared
- `scripts/ci/test_design_tokens.py:57-80, 138-187, 288-296, 396-427`: `// metric: <name>[, <name>…]` gives a number
  (the first literal; `FromMilliseconds(n)` → seconds). `space.*`, `icon.*`, `text.*`, `radius.control/keycap` and
  `motion.*` are required on both; they must be equal except `PLATFORM_METRICS` (title 26/28, headline and body 13/14,
  caption 11/12, radius control 6/4 and key cap 7/5, motion 0.12/0.083, 0.3/0.167, 0.42/0.333), which must be exactly
  those; `radius.banner`, `radius.card` (macOS) and `radius.overlay` (Windows) are platform-only. Plus the caption
  floor (11 / 12). A parser test covers reading, a changed documented difference, an undocumented difference and a
  platform-only number on the wrong side.
- `i18n/strings.json`: "Add a term" and "Remove {0}" appended in seven languages; "Names, products, projects,
  separated by commas or lines" **removed** (the text areas it labelled are gone on both platforms, and `check.py`
  fails on an unused string). `TranslationsJSON.swift` regenerated by `check.py`.
- `docs/DESIGN.md` §UI: one bullet on the chips, and one clause on the metric check in the tokens bullet.

## Raw sizes, before → after

| File | Before | After |
|---|---|---|
| `SettingsPages.swift` | 32 | 0 |
| `AppsPage.swift` | 11 | 0 |
| `ShortcutPage.cs` | 3 | 0 |
| `ProvidersPage.cs` | 7 (one on a continuation line the lint can't see) | 0 |
| `ModelsPage.cs` | 2 | 0 |
| `StylePage.cs` | 12 | 0 |
| `AppsPage.cs` | 7 | 0 |
| `GeneralPage.cs` | 0 | 0 |

(The order counted 33 in `SettingsPages.swift`; at `a8f151b` there were 32.) No `token-exempt` line was needed in any of
the eight files.

## Acceptance

1. **Lint and parity**: `python3 scripts/ci/test_design_tokens.py` passes (18 tests) with the eight new strict files;
   the numeric test exists and passes. `swift build` and `swift test` (508 tests) are green; `i18n/check.py` 0
   problems; `scripts/ci` unit tests 64 OK. Windows: CI only.
2. `grep -c "\.system(size:" …/{SettingsPages,AppsPage}.swift` → 0 and 0; no raw sizes in the six Windows pages.
3. Chips at narrow and wide sizes, zh terms: built for it (wrapping layout, 180 pt / px field, middle / end truncation,
   a long term capped at the row's width, 400 px on Windows), **to be seen in CI's `settings-*-style.png` and
   `narrow-*-style.png`**.
4. No system blue: none left in the two Swift files (`grep -n "\.blue\b\|Color.blue\|systemBlue"` empty) and no
   `AccentFill*` brush or `Tint.Blue` in the six Windows pages. **Pixel check in CI.** One risk: the in-form `Banner`
   draws its symbol with `.multicolor`; plain `globe` has no multicolour layers as far as I know, so it should take the
   ink, but if it renders blue the fix is the Banner's rendering mode (`DesignSystem.swift`, outside my one allowed
   addition there).
5. Logo: moved by the measured 10 pt; **±1 pt in `en-light-live` only CI can show.**
6. Windows Apps rows have the icon holder with the fallback glyph in snapshots; same layout as macOS (icon, name and
   summary, chevron). **CI picture.**
7. Chips side by side: same behaviour (Return / Enter, typed separators, paste split, import rules, message), same look
   (ink outline at 40 %, body text, ✕ secondary, 8 spacing both ways).

## Deviations

- **`processing` is ink, not crimson.** The order says "the voice / ink roles"; DESIGN.md's menu-bar pill uses crimson
  for processing. I followed the order. Windows' counterpart (`DictationStatus.Tint`, `UI/SettingsPage.cs:133-140`,
  `_ => Tint.Blue`) is in a file I don't own and is shown by History (WO-14): **not changed**, so History's
  "In progress" stays blue on Windows. A follow-up for whoever owns `SettingsPage.cs`.
- **Windows `PaneHeader` not changed.** I can't measure `NavigationViewItem`'s icon inset without a Windows picture; the
  margin `16,0,16,12` should be compared with the row icons in CI's `settings-*-general.png` (WO-09's K3 on Windows).
- **A string removed** from `strings.json` (append-only rule), because `check.py` fails on unused strings.
- **Typed comma adds at once** on both platforms (beyond "takes Return"): a comma can't be part of a term, and this is
  how chip fields behave.
- `StylePage.importSummary` (macOS) widened from `private` to file-internal `static` for the chips' message.

## Only CI can verify

All Windows compilation and behaviour; every picture (chips in four languages at three sizes, the blue-pixel check, the
logo's ±1 pt, the Windows app-icon fallback); live behaviour of the add field (Return, paste of a multi-line list in
an `NSTextField`, which may fold line breaks: commas still split).

## Compile risks (C#, not built here)

- `ChipPanel : Panel` with `MeasureOverride` / `ArrangeOverride` on `Windows.Foundation.Size` / `Rect` (fully
  qualified; `System.Linq` from implicit usings).
- `StylePage`: `TextBox.Paste` with an `async` lambda (`TextControlPasteEventArgs.Handled` set before the await);
  `plan with { Added = [], Known = 0 }` on the positional record `ImportPlan` (C# 12 collection expression to
  `List<string>`); `Brand.Brush(Brand.Ink, Brand.ThemeOf(this), 0.4)`.
- `AppsPage`: `StorageFile.GetFileFromPathAsync` / `GetThumbnailAsync` / `BitmapImage.SetSourceAsync` in an unpackaged
  app (all failures caught; the glyph stays); `Microsoft.Win32.Registry` (fully qualified).
- Now-unused `using Microsoft.UI.Text;` in a few pages: a warning at most (no warnings-as-errors in the build).
