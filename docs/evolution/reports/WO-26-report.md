# WO-26 report: The settings frame, finished

*Worker, 2026-12-12. Branch `claude/wo-26`, from `569b0ac` (2.13.0 and the round-6 plan). No Swift or .NET toolchain
was available, so nothing here was compiled. CI is the first build. The compile risks are listed at the end.*

## What

### Pictures (§6), done first

- **macOS live** (`macos/Sources/OpenTypeless/UISnapshots.swift`): the live run now also takes two pictures.
  - `search-en.png`: the real Settings window on General. The sidebar's `NSSearchField` becomes first responder, and
    "Mic" goes in through the window's field editor (`insertText(_:replacementRange:)`), as typing would.
  - `landed-en.png`: the window is landed on Preferences › Language (`landedAnchor`, the same anchor as the off-screen
    picture) and captured once the landing has scrolled.
  - Both are best effort. Each waits up to 3 s for the window to be key. If a picture can't be taken, it is left out
    with a "left out" line, and the summary reports it missing under "Live (best effort)".
- **Windows** (`windows/src/OpenTypeless/UI/UISnapshots.cs`): `CaptureLanded` now runs before `CaptureSearch`, so the
  search box is at rest in `landed-*.png`, as it is after a Fix.
- **Checks** (`scripts/ci/check_snapshots.py`, `run_snapshots.py`, `test_checks.py`):
  - The live inventory expects `search-en.png` and `landed-en.png`. `find_pictures` lists them for live runs too.
  - `landed_errors` now runs on the live pair: the live landing must differ from the live `settings-en-general.png`.
    The comparison with `bottom-*` stays where a bottom picture exists (en and de, off-screen).
  - New test: `test_a_live_landing_is_compared_with_the_live_first_screen`. The live inventory test counts 27 files.
    The same-anchor test now reads `landedAnchor`, which both macOS captures use.
- **`docs/DEVELOPMENT.md`**: the CI paragraph names the two live pictures and says Windows takes the landing first.

### macOS (`macos/Sources/OpenTypeless/SettingsWindow.swift`, the Landing block of `DesignSystem.swift`)

- **§1, title over scrolled content. Chosen: a hairline.**
  - `PageScaffold` overlays `TitleEdge` along the form's top edge, across the page pane. It is a 1 pt
    `Theme.hairline` rectangle, shown only while the form is scrolled down from its top.
  - It fades on `Motion.quick`. Under Reduce Motion, and in the snapshots, it appears at once.
  - It takes no room, so a page at its top is laid out exactly as before, with no line.
  - Whether the form is scrolled comes from `FormScrollProbe`, an `NSViewRepresentable` behind the form. It finds the
    form's own `NSScrollView` (the largest one under the probe's middle) and watches its clip view's
    `boundsDidChangeNotification`. Offset = `clip.bounds.minY + contentInsets.top` for a flipped document. It reports
    only when the value flips (more than 0.5 pt, or not), on the next run-loop turn.
  - **Why not the system scroll-edge effect.** The off-screen pictures come from `cacheDisplay`, which draws no
    backdrop or glass effects, so a soft edge would be invisible in every off-screen picture and visible only live.
    Moving the header into `.safeAreaBar` would also lay the content out under it. That changes where the first
    section sits at the top (acceptance 6) and how the landing centres.
  - **Why not `onScrollGeometryChange`.** A grouped `Form` is an AppKit table, and that modifier isn't documented to
    report for it. A clip-view observer sees the reader's scrolling, the landing's and the snapshots' alike.
  - **Landing.** The landing's centring (`scroll(_:)` and `LandingProbe`) is unchanged. It centres in the form's own
    scroll view, which already starts below the title, so a centred row can't end up under it.
  - **Which pages.** Home and History don't use the grouped form and are unchanged. Apps does use it (`form` is true
    there), so it gets the hairline when scrolled. The order assumed it doesn't.
- **§2, one left edge in the sidebar.**
  - Measured in `pr-88` (`macos/en-light/settings-en-general.png`, points):
    - off-screen: the field spans 15…204 and the selection capsule 10…209;
    - live (`en-light-live`): the field's fill spans 24…211 px and the capsule 18…217 px. That is 6 px, since the bezel
      draws its fill 1 px in.
  - The sidebar keeps a 15 pt row margin even with zero row insets. The field now gets
    `.padding(.horizontal, SidebarSelection.inset - rowMargin)`, which is −5 pt.
  - Expected result: off-screen 10…209, the same as the capsule. Live, the fill 1 px inside the capsule's edges,
    because of the bezel. Both should be within 1 px; CI's pictures are the check.
  - `SidebarSelection.inset` (10) is now one named constant, shared by the field and the capsule. The tile is
    untouched (still the WO-09 alignment).
- **§6 follow-up, the faint query.** `SidebarSearchField` sets `field.textColor = .labelColor`. The new live
  `search-en.png` is the proof. Because the field has the label colour in all states, the off-screen picture should
  darken too.
- **§4, landings.**
  - `LandingTarget` has an `@AccessibilityFocusState`. A landed row or section title sets it once per landing, either
    when it appears (the form lays a row out as it scrolls into view) or when a new landing serial arrives. The serial
    that took VoiceOver's focus is recorded in `LandingTarget.focused`.
  - `SettingsNavigation.land(on:)` no longer announces at once. 0.65 s later (`scrollDelay + focusWait`) it announces
    "Section, Row" only if no row took the focus. That covers a provider's card, which isn't a `LandingTarget`, and a
    row the page doesn't show.
  - **The keyboard focus is not moved.** A grouped `Form` gives no reliable way to move it to a row.
- **Announcements.**
  - `SettingsSearch.announceResults` is debounced with a `DispatchWorkItem`: 0.3 s after the last change of the query,
    at `.medium` priority. It is cancelled whenever the query changes again.
  - `announce(_:priority:)` defaults to `.high`. ↓ / ↑ still announce at once, at `.high`.
- **On-device anchor.** macOS `SetupIssue` can't report a not-ready on-device engine: `SpeechSetup.ready` is true for
  `.onDevice` (Apple's recognizer needs no download). There is nothing to anchor, so `HomePage.swift` is unchanged.
- **§7, spacing.** The file is marked `// design-spacing: strict` and passes `lint_spacing`:
  - sidebar header `HStack(spacing: 10)` → `Space.s` (8): the name sits 2 pt nearer the tile;
  - the header's `.padding(.leading, 6)`: exempt (it lines the tile up with the icons past the sidebar's row margin);
  - `SidebarSelection`'s 10: exempt (the system selection's own inset);
  - the field's −5: exempt (the row margin);
  - `PageScaffold`'s title `HStack(spacing: 6)` → `Space.s` (8): the "?" sits 2 pt further from the title.

### Windows (`UI/SettingsWindow.xaml.cs`, `UI/SettingsPage.cs`, `CardRow` and `LandingHighlight` in `UI/DesignSystem.cs`)

- **§3, results on one line.**
  - Popup width: `WidenSuggestions()` runs when the box loads and on every `ShowResults`.
  - It finds the `Popup` in the `AutoSuggestBox`'s template (`PageBase.Descendants<Popup>(_search)`). It sets
    `MinWidth = 432` DIP on the popup's child (the suggestions container) and on any `ListView` inside it, less the
    container's border and padding.
  - A minimum width outranks the width the box gives them, so the panel keeps its left edge under the box's and
    grows right over the page. From the box at x≈16, that ends at 448 DIP; the minimum window is 860.
  - Fallback whether or not that works: each suggestion's title and path are `NoWrap` with `CharacterEllipsis`. A
    tooltip with "Title, Path" is set only while one of them is trimmed (`IsTextTrimmedChanged`).
  - **Measured widths.** These used Liberation Sans as a Segoe UI stand-in, Body 14 px and Caption 12 px. Each
    suggestion adds about 56 DIP of overhead (item padding 24 + icon 16 + spacing 12 + container), which leaves
    376 DIP for text at 432.

    | | Longest title | Longest path |
    |---|---|---|
    | en | 308 ("Save to Scratchpad when there's nowhere to type") | 194 |
    | de | 319 | 307 ("Tastenkürzel › Ausgewählten Text per Sprache bearbeiten") |
    | fr | 359 | 260 |
    | zh | 136 | 128 |

    All fit at 432, so no ellipsis is expected in en, de, fr or zh. At the old 200 DIP width (about 144 for text),
    most of them were cut.
  - `QueryIcon` is now `Ui.Icon(Glyphs.Search, IconSize.Small)`.
- **§4, landings.**
  - `PageBase.LandNow` keeps the result of `focus.Focus(FocusState.Programmatic)`. It announces "Section, Row" only
    when no control took the focus. The focus change is what Narrator reads.
  - `PageBase.Announce(from, text, important = true)`: `important: false` raises the notification as `MostRecent`
    rather than `ImportantMostRecent`.
  - The result count is debounced with a one-shot `DispatcherQueueTimer` (`_announce`, 300 ms). `ShowResults`
    restarts it, and `ClearSearch` and an empty query stop it. On the tick, `AnnounceResults` recounts for the box's
    current text and announces with `important: false`. ↓ / ↑ through the suggestions is spoken by the box itself, as
    before.
  - **No rebuild.**
    - `PageBase.PageId` names the page.
    - `SettingsWindow.Shows(page)` is true when `_page == page` and the hosted `PageBase` is that page.
    - `Land` calls `Navigate` only when the page isn't shown, so a landing on the shown page scrolls from where it is.
    - Ctrl+1…8 does nothing on the shown page.
    - `Navigate` itself, used by `Show(page)` and the snapshots, is unchanged.
- **§5, the notch.** The page `pr-88` picture shows a darker diagonal at the card's bottom-right corner
  (`windows/en-light/landed-en.png` at 903…905, 369…371). The fill had the card's outer radius (4) but sits inside
  its 1 px border, whose inner curve has radius 3.
  - `LandingHighlight.Inside(outer, border = 1)` gives each corner less the border, never below 0.
  - `CardRow` uses `Inside(Card.Radius)`. The fill's edge now follows the border's inner curve at every corner.
- **§7, spacing.**
  - `SettingsWindow.xaml.cs` and `SettingsPage.cs` are marked `// design-spacing: strict`. Both pass `lint_spacing`.
  - In `SettingsPage.cs`: the title row's `Spacing = 6` → `Space.S` (8); the scrolling stack's top padding
    `showsTitle ? 6 : 14` → `Space.S : Space.L` (8 or 16); the fixed grid's top `6` → `Space.S`.
  - So the page title sits 2 DIP lower on every page, and Home's headline 2 DIP lower. `SettingsWindow.xaml.cs` was
    already on the grid.

### DESIGN.md (§8)

- Only the **Settings window** and **Native controls** bullets changed. Each is still one line.
- They now cover:
  - the shared 10 pt edge of the field and the selection;
  - the 432 DIP suggestions and their ellipsis and tooltip;
  - the debounced count;
  - the focus per platform, and "Section, Row" said only when nothing took the focus;
  - no rebuild on the shown page;
  - the title's hairline;
  - the landed fill inside the card's border.

## How tested

- Each commit passed:
  - `python3 i18n/check.py`: 771 strings, 7 languages, 0 problems;
  - `python3 scripts/ci/test_design_tokens.py`: 24 tests OK;
  - `(cd scripts/ci && python3 -m unittest discover -p 'test_*.py')`: 91 tests OK.
- `lint_spacing` was run on the three newly strict files: no problems.
- No strings were added, and no prompts were touched.
- `dotnet test` and the Swift build couldn't run here (no toolchain).
- Every changed file was re-read for syntax, types, nullability and usings.

## Parity notes

- Both platforms now:
  - debounce the count by 300 ms at normal priority;
  - say a landing once: through focus where focus moved, else "Section, Row";
  - keep the results on one line.
- The remaining difference is that macOS moves VoiceOver's focus but not the keyboard focus, while Windows moves the
  keyboard focus, which Narrator follows.
- Windows' page title scrolls with the page, as in Windows 11 Settings. Only macOS has the hairline.
- The macOS on-device anchor doesn't apply (see above).

## Compile and behaviour risks

### macOS

1. **`.safeAreaBar` / `scrollEdgeEffectStyle` on a grouped `Form`**: not used, so there's no availability risk. What
   remains is whether a hairline reads as well as the system's soft edge live. The live `landed-en.png` shows it.
2. **`onScrollGeometryChange` on a `Form`**: not used. `FormScrollProbe` relies on these:
   - the form being the largest `NSScrollView` under the probe's middle;
   - its document view being flipped (SwiftUI's is). The non-flipped branch is there too;
   - `NSClipView.contentInsets.top`;
   - `postsBoundsChangedNotifications` posting for programmatic scrolls.

   If it never attaches (it tries 10 times, 0.1 s apart), the hairline never shows and nothing else changes.
3. **`AccessibilityFocusState` inside a `Form` row.**
   - `.accessibilityFocused($voiceOverFocus)` is on the row's `HStack`, which is a container (title plus control)
     rather than one element. VoiceOver may move to its first child or ignore it. If it ignores it, the 0.65 s
     fallback announcement won't fire either, because `LandingTarget.focused` was already set. Then VoiceOver hears
     nothing. That is the main behaviour risk to check with VoiceOver.
   - The setter is used from a non-mutating method of the `ViewModifier`. `AccessibilityFocusState.wrappedValue` is
     declared `nonmutating set`, as `FocusState`'s is.
   - `nonisolated(unsafe) static var focused` needs Swift 5.10 or later. It is read from a `DispatchQueue.main`
     closure in a `@MainActor` class.
4. **The search field's −5 pt padding.** A `List` row may clip its content to the cell, which would cut off the
   field's bezel ends instead of extending it. CI's `settings-*` and live pictures show which. The fallback is a
   leading-only shift.
5. **`.onChange(of: landing?.serial) { … }`**: the zero-argument form, available on macOS 14 and later; the target
   is 26.
6. **Live search typing.** `window.makeFirstResponder(field)`, a 0.3 s pump, then the window's first responder
   (the field editor, an `NSTextView`) gets `insertText(_:replacementRange:)`. If the first responder isn't a text
   view by then, a line says so and the picture shows an empty field, still taken. The check doesn't test what the
   query is.

### Windows

1. **Resizing an `AutoSuggestBox` popup's child.**
   - This assumes the template's `Popup` is a visual descendant of the box: `VisualTreeHelper` reaches it, though not
     its child.
   - It also assumes the box sets `Width` on the container or the list, not `MaxWidth`. A `MaxWidth` would beat
     `MinWidth`, and the popup would stay 200 wide; the ellipsis and tooltip then apply.
   - If only the `ListView`'s width were set inside a wider `Border`, the list would be centred in it. Setting
     `MinWidth` on both is meant to prevent that.
   - CI's `search-*.png` shows which. `GetOpenPopupsForXamlRoot`, which the order suggests, would only find the popup
     while it's open. The template walk also works before the first open.
2. **Reusing a page in `NavigationView` without `Navigate`.**
   - `Land` on the shown page calls `PageBase.Land`. That page `IsLoaded`, so `LandNow` is queued at low priority, as
     before.
   - `Shows` checks both `_page` and the hosted page's `PageId`. A sidebar click whose page hasn't been built yet
     still navigates.
   - Nothing else depends on the rebuild.
3. **`TextBlock.IsTextTrimmed` / `IsTextTrimmedChanged`**: in WinUI 3 since its UWP origin (1903). If it misbehaves,
   only the tooltip is lost.
4. **`UIElement.Focus(FocusState)` returning `bool`**: used to decide whether to announce. If it returns true but focus
   lands elsewhere, the landing goes unspoken except for whatever Narrator reads for the focus.
5. **`AutomationNotificationProcessing.MostRecent`**: an existing enum member. Narrator may queue it after the
   typed-letter echo, as intended.
6. **The `DispatcherQueueTimer` field** is created before `BuildNavigation()`, which calls `ClearSearch()`, which
   uses it. The ordering matters.

## Not done

- No toolchain, so nothing was built or run. Behaviour with VoiceOver and Narrator is unverified.
- The macOS keyboard focus isn't moved on a landing, as the order allows.

## Proposals

- If the live picture shows the hairline reading as harsh on Liquid Glass, try the system's soft scroll edge in a
  later round. That needs `.safeAreaBar` and a live-only check.
- If macOS VoiceOver ignores focus on the row container, give `LandingTarget` the row's control as the focus target,
  through an environment value, so it focuses a single element.
- Windows: move the suggestions' width into a theme resource, if a future WinAppSDK exposes one for the
  `AutoSuggestBox` list.
