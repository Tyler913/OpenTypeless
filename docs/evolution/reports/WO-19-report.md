# WO-19 report: 2.11.0's Settings additions, finished, and the pages below the fold, seen

*Worker, 2026-12-11. Worktree `/home/claude/wt-19`, branch `claude/wo-19`, from `fdefac7` (round-4 baseline).
Commits: `17b7e16` (macOS + scripts + strings), `2ab06f2` (Windows), `71a2f94` (DESIGN.md, DEVELOPMENT.md), `7cc4d57`
(a rename in the macOS Links section), then this report.*

## What changed, file by file

### Snapshots and CI (both platforms; done first, so the review sees the rest)

| File | Change | Why |
|---|---|---|
| `scripts/ci/check_snapshots.py` | `BOTTOM_PAGES = ("general", "shortcut", "providers", "style", "models", "apps")`, `BOTTOM_LANGUAGES = ("en", "de")`, `BOTTOM_DIFFERENCE = 2.0`. `has_bottom(language, live)` is true off screen in those languages. `settings_pictures` lists `bottom-{lang}-{page}.png` right after the page's `settings-*` picture, so the inventory and the contact sheets include it. `MAC_HEIGHTS["bottom"] = 660`. New `bottom_errors`: each `bottom-*` must be the same size as its `settings-*` picture and differ from it by a mean absolute grey difference ≥ 2.0 (`ImageChops.difference` + `ImageStat`), or the capture "wasn't scrolled to its end". A missing or unreadable picture is left to the existing inventory/decode errors, so it's reported once, as missing. | Finding 6: nothing below the fold had ever been captured. |
| `scripts/ci/run_snapshots.py` | Passes `--bottom` to the app when `has_bottom(language, live)`: all four en/de scenarios plus `en-light-used`, never live. `seed_sample_data` writes a 2-second silent `audio.wav` (Python's `wave`, 16 kHz, mono, 16-bit PCM) into the newest seeded dictation's `Sessions/<id>/` folder. The summary text mentions the `bottom-*` pictures. | Finding 6 and finding 1 (History's full action row). |
| `scripts/ci/test_checks.py` | `picture()` knows `bottom-*` (960 × 660, its lower half grey, so it differs like a scrolled page). Existing size tests now cover `bottom-*` at every scale. New `test_a_page_not_scrolled_to_its_end_fails`: the inventory per language and live/off-screen; a differing pair passes on both platforms; an identical pair fails (difference 0.00); 4 changed rows (1.55) fail and 60 rows (23.2) pass; another width fails on Windows; a missing one fails as `missing bottom-en-providers.png`. New `test_only_english_and_german_scenarios_ask_for_the_pages_scrolled`. `test_inventory_matches_both_apps` checks both apps list the same six pages, read `--bottom` and write `bottom-` names. The sample-data test checks that only the newest dictation has `audio.wav`, with the right format and silence. | Order: unit tests for the new check. |
| `macos/…/UISnapshots.swift` | `bottom` (`--bottom` and not `--live`), `bottomPages`. `save(_:sizes:titled:scrolledToEnd:)`: after the default-size capture of a bottom page, `pageScrollView(in:)` finds the page's scroll view (the largest `NSScrollView` right of the 220 pt sidebar whose document is taller than its clip view). `scroll(_:toEnd:)` asks the clip view for a far point, clamps it with `constrainBoundsRect` and calls `reflectScrolledClipView`, which handles flipped and unflipped documents. Then `settle`, capture `bottom-*`, scroll back to the top before the minimum size. With no such scroll view it logs a line and captures anyway, so the check reports it, not a crash. The bitmap code moved into `writeBitmap(of:to:)` and the two-pass layout into `settle(_:)`, unchanged in behaviour. | Order §4. |
| `windows/…/UI/UISnapshots.cs` | `BottomPages`, `--bottom`. After the `settings-*` capture of a bottom page, `CaptureScrolledToEnd` finds the `PageBase` in the window's visual tree (`VisualTreeHelper`), takes its `Content as ScrollViewer`, runs `ChangeView(null, ScrollableHeight, null, true)` then `UpdateLayout()` and waits 300 ms, captures `bottom-*`, and scrolls back to 0 before the minimum size. The offset reached goes into `window-sizes.txt`. | Order §4. |

`DictationRecord` on both platforms has a recording exactly when `audio.wav` exists in its folder (`hasAudio` /
`HasAudio`). `session.json` needs nothing more. The seeded record isn't a file (`source`) or a command, so History
shows Re-transcribe and the recording menu for it, within the default 30-day retention.

### Providers (both)

| File | Change |
|---|---|
| `macos/…/AppsPage.swift` | `AppMonogram` is `internal` instead of `private`. Nothing else changed. |
| `macos/…/SettingsPages.swift` (`ProvidersPage`, `ProviderCard`, the providers' help; new private `ProviderMark`, `ProviderAddRow` beside them) | "Other providers" becomes one `CardSection` per `ProviderGroup`, in `allCases` order, titled `group.title`, shown only when it has providers left. Each row (`ProviderAddRow`): the mark, the name in `body`, a "Runs on this computer; no API key needed" caption for `isLocal` ones only (the group title "On this computer or your own server" doesn't say that), and **Add** at `.controlSize(.small)` with the accessible name "Add <provider>". `capabilityLine` is gone. `ProviderCard`'s header starts with `ProviderMark`, `HStack(spacing: Space.m)`, `rowPadding` `Space.l` / `Space.m` (from 14 / 11). The help keeps the "Add API keys…" sentence and adds what the cards and the list are, and that keys stay on this Mac in a file only the user's account can read (`credentials.json`, DESIGN.md §Keys). |
| `windows/…/UI/Pages/AppsPage.cs` | `AppProfileCard.Monogram` is `internal static` instead of `private static`. Nothing else changed. |
| `windows/…/UI/Pages/ProvidersPage.cs` | One `CardSection` per `ProviderGroup` (`GroupTitle`), so one card per row (`SectionBody`). Each row (`AddRow`) uses CardRow's metrics (16/10 padding, 62 min height): monogram, name (`Body`, wrapping), the local caption only for `IsLocal()`, Add named "Add <provider>". `_others.Spacing = Body.Spacing` (28, the page's own gap between sections). `CapabilityLine` is removed. `ProviderCard`'s header gets a leading Auto column for the monogram, `ColumnSpacing = Space.M`, and the toggle's padding goes to `Space.L` / `Space.M`. The help matches macOS, with the keys line "Keys stay on this PC, in Windows Credential Manager." |

Same tile, letter rule and colour on both platforms as WO-17 settled them: `Color.primary` 8 % /
`ControlFillColorSecondaryBrush`, radius keycap, Headline letter. The mark is hidden from VoiceOver and Narrator
(it already was). The title's Add provider menu stays.

### Links (both)

| File | Change |
|---|---|
| `macos/…/SettingsPages.swift` (`LinksSection`) | The switch row stays as it was. Under it, one `DisclosureGroup(isExpanded: $linksOpen)`. Its label: "Links for Shortcuts and scripts", then a spacer, then the count ("10", secondary, monospaced digits). `linksOpen` starts as `UISnapshots.active`: closed in the app, open in the snapshots. Each row (`row(_:)`): the summary in `body` with the link under it in monospaced `caption`, secondary and `.textSelection(.enabled)`, both `fixedSize(horizontal: false, vertical: true)` so they wrap and never truncate; the copy button at the end, vertically centred. Its tooltip stays "Copy link"; its accessible name is "Copy link: <summary>". The ✓ clears after `copiedFeedback = 1.5` s (`// WO-20: Motion.feedback`), and only if the same link is still the copied one. |
| `windows/…/UI/Pages/ShortcutPage.cs` (`LinksSection`, new `LinkRow`) | The switch's `CardSection` as before. Under it, 4 px down (the gap between a section's cards), one `Microsoft.UI.Xaml.Controls.Expander`: Stretch alignments, `Padding = 0` (the rows pad themselves). Its header is a Grid: `Glyphs.Code` at `IconSize.Large`, so it lines up with the switch row's icon, then "Links for launchers and scripts", then the count, secondary. Its content is one `StackPanel` of rows with `CardDivider { Inset = Space.L }` between them: one surface, not ten cards. **No per-row glyph** (`OpenInNew` is gone from the file). Each row is a Grid of the summary (`Body`, wrapping) over the link (Caption, Cascadia Mono, secondary, `IsTextSelectionEnabled`, `TextWrapping.Wrap`, which breaks inside a word when it must), and the copy button (vertically centred, tooltip "Copy link", name "Copy link: <summary>", ✓ for `CopiedFeedback` = 1.5 s, `// WO-20: Motion.feedback`). The page rebuilds itself on settings changes, so the open state is kept in `_linksOpen`, updated through `RegisterPropertyChangedCallback(Expander.IsExpandedProperty, …)`. It starts as `UISnapshots.Active`. The Expander's automation name is its title. |

**One deliberate difference:** the order names the header "Links for Shortcuts and scripts" on both. Windows has no
Shortcuts app, and its section help already says "a launcher, a script, a Stream Deck or the Run dialog", so Windows
says "Links for launchers and scripts". macOS keeps "Shortcuts", which is Apple's app. If the Judge wants one string,
it's a one-line change.

### The capsule's message (both)

"Links can't start dictation — turn it on in Settings → **Shortcut**": `SessionController.swift:2057` and
`SessionController.Automation.cs:295`, those two lines only. The translations use the sidebar's own page name in every
language: ja ショートカット, ko 단축키, es Atajo, pt Atalho, ru Сочетание клавиш, fr Raccourci, de Tastenkürzel. ja and ko already
did, so their text is unchanged. zh already said 快捷键.

### Docs

- `docs/DESIGN.md`, Links bullet: `redo-last?cleanup=off|light|standard|polished` (a `PolishStrength`, as
  `Automation.swift:68` reads it, case and surrounding spaces ignored) or `?translate=` (a listed language's code or
  any language by name, as `TranslationTarget` takes it). It also describes the folded list, its rows, the distinct
  names and the 1.5 s ✓.
- `docs/DESIGN.md`, Providers "The page." bullet: rewritten for this page, including the groups, the marks, small Add,
  Add provider in the title on both platforms, and the help. The stale "under the cards on Windows" is gone.
- `docs/DEVELOPMENT.md`, CI paragraph: names the `bottom-*` pictures, their languages, the difference check and the
  660 height, and the seeded recording.

### Strings

New, with all 8 languages (zh inline, 7 in `strings.json`): "Copy link: {0}", "Links for Shortcuts and scripts",
"Links for launchers and scripts", the new providers help sentence, "Keys stay on this Mac, …", "Keys stay on this PC,
…", and the capsule string with "Shortcut". **Removed** (not append-only, of necessity): the old "…Settings → Shortcuts"
string, "Only the providers you've set up are listed; …" and "Other providers". The code no longer uses them, and
`check.py` fails on unused keys. `TranslationsJSON.swift` was regenerated by `check.py`.

## Width at the minimum window, de and fr (estimates from control metrics, not seen)

- **macOS:** window 860 − sidebar 220 − 1 = 639 pt of page. The grouped form takes about 20 pt a side, and a
  disclosure's rows are inset by roughly 20 more. With the 16 pt copy glyph and the 12 pt gap, that leaves about
  500 pt for the text column.
  - Longest summaries, in body (13 pt, about 6.4 pt a character): fr "Nettoyer à nouveau la dernière dictée : Soignée"
    is 47 characters, about 300 pt. de "Letztes Diktat erneut bereinigen: Ausgefeilt" is about 285 pt.
  - The link in caption monospaced (11 pt, 0.6 em = 6.6 pt): `opentypeless://redo-last?cleanup=polished` is 41
    characters, about 270 pt.
  - Both fit on one line, now that the summary and the link are stacked rather than side by side. The wrapping is a
    safety net.
- **Windows:** the page is about 556 DIP at the minimum (audit). Less the page's 36 + 36 padding and the row's
  16 + 16, that's 452. Less the copy button (about 32) and the 16 column gap, the text column is about 404 DIP.
  - fr summary in Body (14 px Segoe, about 6.9 a character): about 325.
  - The link in Caption Cascadia Mono (12 px, 7.2 a character): about 295.
  - Both fit, with wrapping (`TextWrapping.Wrap` breaks inside a word if it must) as the safety net.

## How it was tested

- `python3 i18n/check.py`: 754 strings, 0 problems (after the regeneration).
- `python3 scripts/ci/test_design_tokens.py`: 19 tests OK.
- `cd scripts/ci && python3 -m unittest discover -p 'test_*.py'`: 69 tests OK, including the new ones.
- Prompts: `Prompts.swift` / `Prompts.cs` untouched (no diff).
- No Swift or .NET toolchain here, so neither app was built. Every API used was checked against existing use in the repo
  or the SDK, except those listed under Compile risks.

## Expected effect

- **E3:** Providers reads as cards you have, then short groups you could add, each with a mark, small Adds and no
  repeated captions. The Shortcut page is the shortcuts again: the links are one closed row with their count.
- **F1:** the help, the capsule and DESIGN.md describe what is there.
- **F2:** ten distinct copy-button names on both platforms, and the links are selectable.
- **I2:** CI sees the six long pages below the fold in en and de, light and dark, with a check that the scroll happened.
  History in the seeded scenarios shows a recorded dictation's full action row, which WO-20's acceptance needs.
- **J1:** `cleanup=` documented, and the Providers bullet is current.

## Compile risks

**macOS** (CI only):
- `AppMonogram` from `private` to `internal`, used from `SettingsPages.swift` (same module). Its `nonisolated static
  func letter` is unchanged. Low risk.
- `DisclosureGroup(isExpanded:content:label:)` with a `ForEach(Array(…enumerated()), id: \.element)` in its escaping
  content closure, calling the instance method `row(_:)`. This is the same shape as `HistoryPage.swift:628`.
- In `ProvidersPage`, `ForEach(ProviderGroup.allCases, id: \.self) { group in let ids = …; if !ids.isEmpty { CardSection … } }`
  inside the form content: a `let` in a result builder, as the existing Add menu already does.
- `Text(String(AppLink.examples.count)).monospacedDigit()`: `Text.monospacedDigit()` exists from macOS 12.
- `DispatchQueue.main.asyncAfter { if copied == link { copied = nil } }` writes `@State` from a `@Sendable` closure.
  `ScratchpadWindow.swift:383` does the same; at worst a Sendable warning in Swift 5 mode.
- `UISnapshots`: `NSClipView.constrainBoundsRect(_:)`, `setBoundsOrigin(_:)`, `NSScrollView.reflectScrolledClipView(_:)`,
  and a recursive nested function that appends to a local array (non-escaping `forEach(visit)`). These AppKit APIs
  aren't used elsewhere in the repo. They're long-standing (10.0 / 10.9) and inside a `@MainActor` enum.
- **Runtime, not build:** if the grouped `Form` isn't backed by an `NSScrollView` whose document is taller than its
  clip view, `pageScrollView` finds nothing. The `bottom-*` picture then equals the first screen, and the new check
  fails CI with "wasn't scrolled to its end" for that page (a red build, but an honest one). The same happens if
  SwiftUI resets the offset before the capture.

**Windows** (CI only):
- `Microsoft.UI.Xaml.Controls.Expander` built in code: `Header`, `Content`, `IsExpanded`, `Padding`,
  `HorizontalContentAlignment`, and `Expander.IsExpandedProperty` with `RegisterPropertyChangedCallback`. All are in
  WinAppSDK 1.8's WinUI 3. Nothing else in the repo uses `Expander`.
- Whether the default Expander template binds `Padding` to its content area and `HorizontalContentAlignment` to the
  header is a look question, not a build one. If it doesn't, the rows get the template's 16 px on top of their own, or
  the count sits right after the title instead of at the end.
- `AppProfileCard.Monogram` from `private static` to `internal static`, called from `ProvidersPage.cs` (`AppProfileCard`
  is `internal sealed`, same assembly).
- `UISnapshots.CaptureScrolledToEnd`: `VisualTreeHelper.GetChildrenCount` / `GetChild` (already used in
  `OnboardingWindow.cs`), `ScrollViewer.ChangeView(double?, double?, float?, bool)` (`null, ScrollableHeight, null,
  true`; overload resolution takes `double` into `double?`), `UpdateLayout()`, `UserControl.Content as ScrollViewer`.
- `LinksSection()` now returns `FrameworkElement` (a `StackPanel` of the section and the expander). Its one caller adds
  it to `Body.Children`.
- **Runtime:** if `ScrollableHeight` is still 0 when the bottom capture runs (layout not done after the 600 ms
  default-size wait), the picture equals the first screen and the check fails for that page. `window-sizes.txt` logs
  the offset reached for each page, to tell this apart from a page that doesn't scroll.

## Not done / left as is

- The ✓ timing is a local 1.5 s constant on both platforms, marked `// WO-20: Motion.feedback`, for the orchestrator
  to point at WO-20's token at merge.
- `ProviderCard`'s `usage` fallback still says "Can do speech-to-text and clean-up" / "… only" when a set-up provider
  isn't in use. That is the card's own line, not the list's capability line, so the order doesn't ask for it to go.

## Revision 1 (R1–R3, and round-4 visual notes 1, 5 and 8)

*Worker, 2026-12-11, on `ff37ff4` (PR #87's pictures from CI 48875746168, read before and during the work).*

### What changed, and where

- **R1, the Windows monogram tile** (`UI/Pages/AppsPage.cs` `Monogram`, shared by Apps and Providers). The tile was
  `ControlFillColorSecondaryBrush`, which measured 250 on a card of 251 in Light. It is now a layer of
  `TextFillColorPrimaryBrush` at element `Opacity` 0.08 under the letter. That is macOS's `primary.opacity(0.08)`.
  A theme brush can't take an opacity of its own because it's shared, so the layer carries it, and it follows the
  theme without code. Light gives roughly 232 on 251, as macOS's 231 on 247. Dark is a white tint at 8 %, as before
  in effect.
- **R2, the macOS link rows** (`SettingsPages.swift` `LinksSection`). The cause was that a grouped `Form` lays a
  `DisclosureGroup`'s content out as one row. There, `CardDivider` and `rowPadding` draw nothing, because they defer
  to the form. The rows now sit in a `VStack(spacing: 0)` with `.environment(\.inSettingsForm, false)`, so the
  building blocks draw a card's look:
  - `CardDivider(inset: 0)` between the rows;
  - `CardRow`'s own vertical padding (9) and minimum height (42);
  - the content inset `Space.m` (12 pt). I measured that inset in `macos/en-light/bottom-en-shortcut.png`: the
    chevron runs from x 251 to 258 and the label starts at 264.
  - The copy button is `.buttonStyle(.bordered)` and `.controlSize(.small)`, with its glyph in a fixed
    `IconSize.medium` frame, so ✓ and the copy glyph are the same width.
  - `LinksSection` is now `internal` with an explicit `init(settings:)`, for the snapshots.
- **R3, the links at the minimum size, both platforms.** There is a new picture `links-<lang>.png` in the `de` and
  `fr` scenarios, light and dark, not live. The app flag is `--links`, which `run_snapshots.py` passes. The picture
  comes right after `narrow-<lang>-shortcut.png`.
  - **Windows** (`UISnapshots.CaptureLinks`): at the minimum size, it finds the page's `ScrollViewer` and the
    `Expander`, and scrolls so the Expander's top is 16 DIP from the top. It captures, then scrolls back. It logs the
    header's offset, the scroll reached and the client size in `window-sizes.txt`.
  - **macOS:** the grouped form lays out only what it shows, so finding the disclosure's position in it isn't
    dependable. The picture is therefore the sidebar beside `PageScaffold(page: .shortcut) { LinksSection }` at
    `settingsMinimum`. That is the same form at the page's own width, holding the Links section alone, with the
    disclosure open. *This is not the whole page scrolled.* It is named as such in `UISnapshots.swift` and in
    DEVELOPMENT.md.
  - `check_snapshots.py` adds `LINKS_LANGUAGES = ("de", "fr")`, the inventory entry, and the width checks (as
    `narrow`). On macOS it checks a height of 540. A new `links_errors` check requires the same size as
    `narrow-<lang>-shortcut.png` and a mean grey difference of at least 2.0.
  - `run_snapshots.py`'s summary counts the extra pictures.
  - `test_checks.py` has a new test, `test_the_links_at_the_minimum_must_be_the_page_scrolled_to_them`. It covers a
    pair that differs, an identical pair, the wrong width or height, a missing picture, and other languages or live.
    Both apps are checked for `--links` and the file name. `--links` is passed only for de and fr, not live.
- **Visual note 1, Windows History labelled at the default size** (`HistoryPage.cs`, `RedoMenu.cs`). Measured from
  `windows/en-dark/settings-en-history.png` and `wide-en-history.png`:
  - **The room:** the action row's star column has 316 DIP at the default size. The detail is 396 wide, less 2 × 16
    of padding, Delete's 40 and an 8 DIP gap.
  - **What the labelled tier needs:** Copy 78 (90 with "Copied"), Re-transcribe 128, Redo 54, the folder 74, plus
    3 × 8 of spacing. That is 358, or 370 with "Copied".
  - **The changes:**
    - Every action button gets 8 DIP horizontal padding (`RowAction.ButtonPadding`; 11 before when labelled): −12.
    - The icon-to-label gap is `Space.XS` (6 before), here and in the Redo button: −4.
    - The folder `SplitButton` gets the same padding: −6.
    - **The list's minimum on Windows is 208** (240 before; macOS stays 240). This gives the detail +32. Windows'
      card is about 40 DIP narrower than macOS's at the default size.
    - The two tiers are measured with "Copy" and with "Copied". The tier is chosen again while "Copied" shows, as
      macOS's `ViewThatFits` does. So the confirmation can drop the row to icons for 1.5 s, but it never clips.
  - **The result:** the room is 348 and the need is 336 in English (about 342 in French). That is the labelled tier,
    with about 12 DIP to spare (6 in French), by these estimates. Chinese is narrower than English. German ("Neu
    transkribieren", "Kopieren") still needs about 60 more and stays icons at the default size.
  - At the minimum size the icon tier now needs about 200 of about 256, so the narrow size still fits.
  - DESIGN.md's R4 line and History bullet say this.
- **Visual note 5, the Windows onboarding footer.** The footer was fine; the capture was short. The guide's root has
  no background (Mica is behind it), and `RenderTargetBitmap` stops at the last thing drawn. Every picture therefore
  ended at Continue's lower edge, 580 tall. The window's client area is about 612: the footer's 76 DIP, with its 24 DIP
  bottom padding and a 37 DIP button, puts the button's lower edge about 32 DIP above the bottom.
  - `UISnapshots.Capture(…, fill: true)` now gives the root the theme's window colour while it is drawn, the same
    colour the capture composites over anyway, as `CaptureHud` already did. It is used for the onboarding only.
  - Each onboarding picture now logs its window size, client size and content size in `window-sizes.txt`.
  - The footer's layout is unchanged. Its 24 DIP bottom padding is already more than `Space.L`.
- **Visual note 8, the Windows Shortcut preset** (`ShortcutPage.cs`). The selected preset is no longer
  `AccentButtonStyle`.
  - Its background is `SelectionFill`: ink `#2C2C30` at 8 % in Light, white at 16 % in Dark. These are the macOS
    sidebar's and Scratchpad's values. The fill is redrawn on `ActualThemeChanged`.
  - Its name is drawn in `Brand.InkBrush` and in the Headline weight, so the selection doesn't rest on the fill alone.

### How it was checked

- `python3 i18n/check.py`: 0 problems. No new strings: every new text is code comments, captions in CI, or docs.
- `python3 scripts/ci/test_design_tokens.py`: OK.
- `cd scripts/ci && python3 -m unittest discover -p 'test_*.py'`: 70 tests OK, the new one included.
- No Swift or .NET toolchain here, so neither app was built. The APIs were checked against existing use in the repo.
- The pixel figures above come from the CI pictures. The new widths are estimates from those measurements, and the
  next CI run's `settings-*-history.png` and `links-*.png` will confirm or refute them.

### Compile risks

**macOS:**
- `.environment(\.inSettingsForm, false)`: the key path is internal, as `SettingsWindow.swift:283` uses it.
- `.buttonStyle(.bordered)` is available from macOS 12.
- `LinksSection` is now internal with an explicit `init(settings:)`, in the same pattern as `AppsPage`.
- `PageScaffold(page: .shortcut) { LinksSection(settings:) }` uses the `EmptyView` accessory initializer.
- **Runtime, not build:** in a grouped form, a `VStack` inside a `DisclosureGroup` may still get the form's own
  leading inset. If so, the 12 pt inset lands further right than the label, and the next pictures will show it.

**Windows:**
- In `HistoryPage`, the copy button's `Click` lambda calls the local function `ChooseTier`, which is declared after
  it. Local functions are in scope throughout the block, and every variable it captures is declared and assigned
  before the lambda.
- The local function is named `MeasureTiers`, so it doesn't shadow `UIElement.Measure`.
- `RowAction.ButtonPadding` uses target-typed `new(…)`, and `SplitButton.Padding` is set. Whether the `SplitButton`
  template passes `Padding` to its primary part is a question of how it looks, not of whether it builds.
- `CaptureLinks` uses `Descendant<Expander>`, `TransformToVisual(…).TransformPoint(…)` (as `HomePage.cs:1289`) and
  `Math.Clamp`.
- `Capture`'s new optional `fill` parameter reuses `SetEmptyBackground`.
- `ActualThemeChanged += (sender, _) => …` casts `sender` to `Button`.
- **Runtime:** if the Expander's offset is read before layout, the scroll lands short. The log line in
  `window-sizes.txt` shows that, and the new check fails only if the picture equals `narrow-*`.

### Not done

- The notes the review didn't require: the switch's label "Let links start dictation", and German's untranslated
  language name in the translate row. Both are owner's calls or other orders' material.
- German History at the default size stays icons. Its labels are about 60 DIP wider than what fits even after these
  changes.
- macOS History, which already lands in the labelled tier, is unchanged.
