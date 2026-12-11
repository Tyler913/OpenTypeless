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
