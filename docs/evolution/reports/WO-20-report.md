# WO-20 report: History's row in three tiers; History, Home and the panel answer what you do

*Worker, 2026-12-11. Branch `claude/wo-20` from `fdefac7` (round-4 baseline). Commits: `99f79c6` (macOS and the
token), `f7a507b` (Windows), `e9ea6cd` (the Windows row at the minimum, Recent alone, a scoped macOS animation,
DESIGN.md), and this report.*

## What changed, file by file

### Both platforms: one token

- **`Motion.feedback`, 1.5 s.** `DesignSystem.swift`: `static let feedback: TimeInterval = 1.5 // metric: motion.feedback`.
  `UI/DesignSystem.cs`: `Feedback = TimeSpan.FromMilliseconds(1500) // metric: motion.feedback`.
- **`scripts/ci/test_design_tokens.py`.** `motion.feedback` is in `REQUIRED_METRICS`. It is not in `PLATFORM_METRICS`,
  so the two values must be equal.
- **Every copy / saved / exported check** in the owned files now holds for the token:
  - macOS: History's Copy, saved recording and Export; Home's Recent (was 1.2 s); the panel's recent rows (was 1.2 s).
  - Windows: History's Copy, saved recording and Export; Home's Recent (was 1.2 s); the tray's recent rows (was 1.2 s).
  - No `1_500_000_000`, `asyncAfter(… + 1.2)`, `Task.Delay(1500)` or `FromSeconds(1.2)` is left for copy feedback in
    the owned files. The one `FromSeconds(1.2)` left in `PopoverWindow.cs` is the processing arc's turn, not feedback.

### macOS

**`HistoryPage.swift`**

- **The action row.** `HStack { ViewThatFits(in: .horizontal) { actions(.full); actions(.primary); actions(.icons) }
  .frame(maxWidth: .infinity, alignment: .leading); deleteButton }`.
  - Delete is outside the tiers. It is fixed-size, so the stack places it first and gives the tiers the rest.
  - `actions(_ tier:)` builds Copy, Re-transcribe (or Cancel), `RedoMenu` and the recording menu. The menus keep
    `.fixedSize()` in every tier.
  - Tier rule: Copy and Re-transcribe (or Cancel) are labelled in `.full` and `.primary`. Redo clean-up is labelled
    only in `.full`. The recording menu was already icon-only (`folder` and its arrow) and stays so in every tier.
  - **`ActionLabel`** (a `ViewModifier`). Icon-only means `.labelStyle(.iconOnly)`, `.help(label)` and
    `.accessibilityLabel(label)`. Labelled keeps the old description tooltip where there was one (Re-transcribe's two,
    Redo's).
  - **`RedoMenu`** gains `var labelled = true`. History passes `tier == .full`. The menu keeps its ⌄ and its menu role
    when icon-only.
- **The copy icon.** It is a `Label { Text } icon: { Image(...).contentTransition(.symbolEffect(.replace)) }`. The
  change is wrapped in `withAnimation(Motion.reduced ? nil : Motion.quick)`, inside the button action and its `Task`.
  The saved-recording ✓ does the same.
- **Detail crossfade.** The detail sits in a `ZStack`. `HistoryDetail(...).id(record.id).transition(.opacity)` is
  driven by `.animation(Motion.reduced ? nil : Motion.standard, value: selected)` on the `ZStack`. It is still one
  subview of `ListDetailLayout`.

**`HomePage.swift`**

- The hero figure and the three `StatCell` numbers have `.contentTransition(.numericText())` and
  `.animation(Motion.reduced ? nil : Motion.standard, value: …value)`.
- Recent's check:
  - holds for `Motion.feedback`;
  - swaps with `.contentTransition(.symbolEffect(.replace))`;
  - is animated by a scoped `.animation(Motion.reduced ? nil : Motion.quick, value: copied)` placed before the
    opacity, so hover isn't animated.

**`MenuPopover.swift`** (copy feedback only). This is the same as Home's Recent: `Motion.feedback`, the symbol replace
and the scoped animation.

**`SettingsWindow.swift`** (the detail host only). The page is in a `ZStack` as
`page.id(navigation.page).transition(.opacity)`, with `.animation(Motion.reduced ? nil : Motion.quick, value:
navigation.page)`. It fades only, with no slide. The snapshots aren't affected: `UISnapshots` builds a fresh
`SettingsNavigation` per page, so no page change is ever animated there.

### Windows

**`UI/Pages/HistoryPage.cs`**

- **The row.** The `Grid` is now `* | Auto`, with `ColumnSpacing = Space.S` and padding `Space.L / Space.M`.
  - The actions are a left-aligned horizontal `StackPanel` inside a `Border` (`actionsHost`) in the star column.
  - Delete is in the `Auto` column. It is never pushed out: an over-wide panel is clipped by its slot instead of
    growing the column.
- **`RowAction`** (a nested class) is one action: an icon, then a `TextBlock` label that has a 6 px left margin rather
  than panel spacing, so the icon alone has no trailing gap.
  - `SetLabelled(false)` collapses the label and sets the tooltip to the label.
  - It also sets the button's padding to `Space.S, 5, Space.S, 6` (an icon button's, against `ButtonPadding`'s 11).
  - `SetLabelled(true)` restores the label and the help tooltip (or none) and `ClearValue`s the padding.
  - The accessible name is always the label, with "Copied" while copied.
  - `Rename` covers Copy → Copied → Copy.
- **Tiers.** `actionsHost.SizeChanged` picks the tier.
  - The first time it fires, the handler applies tier 0 and then tier 1, measuring `leading` at infinity after each.
    That is once per built detail: another dictation, a status change or a language change builds a new one.
  - It then picks tier 0, 1 or 2 from the room. Moving to a wider tier needs 2 DIP to spare (hysteresis).
  - It calls `InvalidateMeasure()` after a change.
  - Tier 2 also drops the panel's spacing from 8 to `Space.XS`, as a command bar's icons (see the arithmetic).
- **Icons.** Copy, Cancel, Re-transcribe, the folder and Delete use `IconSize.Medium` (16, Fluent's command-icon
  size). The raw 13 / 14 are gone from the row. The playback button (14) and the export icon (14) are in the header
  and toolbar, which the order doesn't name, so they are unchanged.
- **Detail crossfade.** `_detailHost.ContentTransitions` is a `ContentThemeTransition { HorizontalOffset = 0,
  VerticalOffset = 0 }`, so it fades only. In `ShowDetail`, transitions are taken off around the content swap when the
  same dictation is rebuilt (`_detailId` is unchanged) or `Motion.Reduced`, the pattern `OnboardingWindow` uses.
  `ShowEmpty` clears `_detailId`.
- The Copy, saved-recording and Export checks hold for `Motion.Feedback`.

**`UI/RedoMenu.cs`**

- `Button(record, controller, out TextBlock label)` hands its label back, so History can hide it.
- Its icon is now `IconSize.Medium`, like the row's.
- It uses the margin instead of spacing.
- It has one caller.

**`UI/Glyphs.cs` + `windows/scripts/make-icon-font.py`**

- `Glyphs.Undo = ""` (Segoe Fluent Icons "Undo").
- The app's own icon font (`Assets/Fonts/FluentIcons.ttf`, generated from Fluent UI System Icons) doesn't hold an undo
  arrow. Regenerating it needs fontTools and the upstream release, and PyPI isn't reachable from this container.
- So `Undo` is a *system* glyph: past `Glyphs.Last`, drawn in a `FontIcon` with no `FontFamily`, which is WinUI's
  `SymbolThemeFontFamily` (Segoe Fluent Icons, falling back to Segoe MDL2 Assets, which has the same code point).
- `Glyphs.cs` is generated, so I taught the generator a `SYSTEM_ICONS` list and checked that `write_constants()`
  reproduces the new `Glyphs.cs` byte for byte (with fontTools stubbed).
- Outside the owned files, with this reason: without the script change, the next regeneration would drop `Undo`.

**`UI/PopoverWindow.cs`**

- The band's Undo last insertion uses `Glyphs.Undo`. `Glyphs.Cancel` is gone from the band.
- `Command()` draws a glyph past `Glyphs.Last` as `new FontIcon { Glyph, FontSize = IconSize.Medium }`.
- The tray's recent-row check holds for `Motion.Feedback`.

**`UI/Pages/HomePage.cs`**

- **Coalescing.** `OnChanged` (usage, prices, history; any thread) enqueues a restart of `_renderDelay`, a 250 ms
  non-repeating `DispatcherQueueTimer`. Its tick calls `RenderIfChanged`.
- **Render key.** `RenderKey()` returns `(Figures, Recent, Rest)`:
  - **Figures:** the four `Stat`s (title, value, caption, help, tooltip).
  - **Recent:** the top five records with text (id, text, date, duration).
  - **Rest:** language, theme, today, empty or not, opened empty, setup issues, the shortcut's caps, a hash of every
    ledger day (date, words, dictations) with the count, today's, the month's and all-time totals (record
    `ToString`), the spend limit, the spend card's help line (price list date), and the 30-day trend.
  - `Render()` records the key.
- **`RenderIfChanged`.**
  - An unchanged key draws nothing.
  - When only Figures changed, `FigureViews.Update` sets the hero's value, caption and "?", and the three cells'
    value, caption, "?" and tooltip, in place. It then re-runs the hero's fit rule, so the trend still shows or hides
    correctly.
  - When only Recent changed, `ReplaceRecent()` swaps the Recent card alone (it's always last).
  - Anything else runs `Render()` as before; the Try-it card is kept as before.
- **Hidden / minimised.** `WindowShowing` is `_window.IsVisible` and the presenter not `Minimized`. When it is false,
  the tick only sets `_stale`. `_window.AppWindow.Changed` calls `RenderIfChanged` once when it's back on screen and
  stale. Hidden needs nothing new: hiding removes the page and `OnClosed` unsubscribes, and the timer is stopped and
  the window handler removed there too.
- **`Figures()`** now computes the card's content once. `Draw` and `RenderKey` share it, so the key and the drawing
  can't disagree.
- `FiguresCard` is now an instance method. Its fit rule is a local `Fit(width)` that `SizeChanged` and
  `FigureViews.Refit` both call.
- Direct renders are unchanged: the theme change and a setup-issue or shortcut change.

### Docs

`docs/DESIGN.md`, §UI:

- The design-tokens bullet's Motion list gains `feedback`, and where motion is used (and that Reduce Motion turns off
  the crossfades).
- Home's bullet: the check holds for `feedback`; Windows' render rules.
- A new **History** bullet for the three-tier row.
- The panel's bullet: the Undo glyph and the feedback hold.

## The row's arithmetic

These are estimates from control metrics, not measured (no toolchain here). macOS has `.controlSize(.small)` with
11 pt SF at ≈ 5.5 pt a character:

- labelled button: 31 + text;
- labelled pull-down menu: 47 + text;
- icon-only button: 28;
- icon menu: 44;
- Delete: 28;
- 8 between items, 32 of padding.

Windows uses Body 14 px Segoe UI at ≈ 7 px a character:

- labelled button: 46 + text (padding 22, border 2, icon 16, 6 margin);
- labelled `DropDownButton`: 66 + text;
- icon-only button: 34 with the new padding;
- icon drop-down: 54;
- the recording `SplitButton`: 72 (the audit's figure);
- Delete: 40;
- the actions get the detail's width − 32 padding − 8 column gap − 40 Delete.

Pane widths are the audit's (DESIGN §Window sizes):

| | macOS detail pane | Windows room for the actions |
|---|---|---|
| Default (960 × 660) | ≈ 452 pt | ≈ 410 − 80 = **330** DIP |
| Minimum (860 × 540) | ≈ 352 pt | ≈ 303 − 80 = **223** DIP |

Widths each tier wants. macOS figures are the whole row with padding and Delete; Windows figures are the actions
alone.

| | macOS tier 1 | macOS tier 2 | macOS tier 3 | Windows tier 1 | Windows tier 2 | Windows tier 3 |
|---|---|---|---|---|---|---|
| en (Copy / Re-transcribe / Redo clean-up) | 410 | 336 | 236 | 464 | 361 | 206 |
| de (Kopieren / Neu transkribieren / Erneut bereinigen) | 482 | 385 | 236 | 555 | 424 | 206 |
| fr (Copier / Retranscrire / Refaire le nettoyage) | 454 | 341 | 236 | 520 | 368 | 206 |

Where each lands, and the slack left:

| | macOS default (452) | macOS minimum (352) | Windows default (330) | Windows minimum (223) |
|---|---|---|---|---|
| en | tier 1, +42 | tier 2, +16 | tier 3, +124 | tier 3, +17 |
| de | tier 2, +67 | tier 3, +116 | tier 3, +124 | tier 3, +17 |
| fr | tier 2, +111 | tier 2, +11 | tier 3, +124 | tier 3, +17 |

Before the change:

- Windows needed ≈ 560 with Delete in a column that grew, so Delete was pushed out at the default size.
- macOS truncated labels below ≈ 422 / 465.

Now nothing is clipped and Delete is always in its own column.

Two consequences, both on Windows:

- At the default size the Windows detail is only ≈ 410 DIP wide, so every language shows icons only there. English
  gets tier 2 from a window ≈ 990 DIP wide and tier 1 from ≈ 1110.
- At the minimum, tier 3 with the default 11 px button padding and 8 spacing would want ≈ 236 against ≈ 223, so the
  recording button would be clipped by a few pixels. Hence the icon-button padding (8) and the 4 px spacing in tier 3.
  These are estimates, and WO-19's `narrow-de-history.png` will settle them.

## Renders per dictation on Windows Home

These are `Changed` raises along one ordinary dictation in `Session/SessionController.cs`, with clean-up on:

1. `_history.Create()` (`:624`), raises History.Changed.
2. `_history.Update` with status Recording (`:630`).
3. `_history.Update` with status Processing (`FinishRecording`, `:905`).
4. `_history.Update` saving the transcript while clean-up runs (`PolishAndDeliver`, `:1150`).
5. `UsageStore.Record` in `Account` → `Charge` (`:1892`), raises Usage.Changed (words and cost).
6. `_history.Update` with the final text (`:1279`), straight after 5.

- **Before:** each raise enqueued `Render()`, so there were **6 full rebuilds**, each with up to 371 heatmap squares.
- **After:**
  - 1 and 2 are one burst. The record has no text yet, so Recent, the figures and the rest are unchanged: **no
    render**.
  - 3 changes nothing Home shows: **no render**.
  - 4 puts the raw transcript in Recent. It is its own burst when clean-up takes longer than 250 ms, and then **only
    the Recent card is replaced**.
  - 5 and 6 are one burst: the figures, trend, heatmap, spend and Recent change, so **one full render**.
- So a dictation causes **at most one full rebuild** (plus at most one Recent-card swap), and none while the window
  is minimised.
- A dictation that fails or is cancelled goes through the same first three raises and ends in one burst.
- A price-list refresh that changes nothing shown draws nothing.

## How I tested

- `python3 i18n/check.py`: 750 strings, 7 languages, 0 problems. No new strings: the icon-only names reuse the labels.
- `python3 scripts/ci/test_design_tokens.py`: OK, with `motion.feedback` required and equal.
- `(cd scripts/ci && python3 -m unittest discover -p 'test_*.py')`: OK.
- The prompts weren't touched.
- The generator: `write_constants()` run with fontTools stubbed reproduces `Glyphs.cs` byte for byte.
- No Swift or .NET toolchain here, so `swift build`, `dotnet build` and `dotnet test` are left to CI. I checked each
  API against the targets (macOS 26, Windows App SDK 1.8, .NET 10) and against existing uses in the repo where there
  were any (see the compile risks).

## Deviations from the order

- **`Glyphs.Undo` is a Segoe Fluent Icons glyph, not one in the app's icon font.** This is exactly what the order
  wrote (`U+E7A7`). It needs a `FontIcon` without the app's `FontFamily`, so `PopoverWindow.Command` special-cases
  glyphs past `Glyphs.Last`. A later regeneration with fontTools could add `arrow_undo` to the app font instead, for an
  exact stroke match.
- **`make-icon-font.py`** was edited (not owned): see above.
- **The Windows icon-only padding and the tier-3 spacing** are my additions, so tier 3 fits at the minimum.
- **Windows Home also replaces Recent alone.** The order asked for in-place figures only, but without this the
  mid-dictation transcript would cost a second full rebuild.
- **The macOS recording menu** is icon-only in every tier, as it already was. No "Recording" label was added, which
  would have been a new string.

## Expected effect

- **E7** 6.5 → 7.0: the row fits at every size and language; Delete is always there; the detail crossfades.
- **E5** 6.75 → 7.0: the tray's Undo is an undo arrow; one feedback timing.
- **E2** 7.75 → 8.0: the figures roll on macOS; Windows Home stops rebuilding for nothing.
- **E1** 6.5 → 6.75: motion on tokens, with one feedback timing in the system.
- **I3** 8.0 → 8.25: glyph and motion parity.

## Compile risks

### macOS

1. **`ViewThatFits` over tiers that hold `Menu`s with `.fixedSize()` and `.labelStyle(.iconOnly)`.**
   - `ViewThatFits` is already used in `HomePage.swift`, and `Menu` with `primaryAction:` was already used.
   - `.labelStyle(.iconOnly)` on a `Menu` / `Button` is standard API (macOS 11+).
   - Behaviour risk: whether `ViewThatFits` measures a pull-down `Menu`'s ideal width with its indicator.
2. **`ActionLabel`** is a `private` file-scope `ViewModifier` with `@ViewBuilder func body(content:)`, an `if let help`
   shorthand, and `.modifier(...)` used inside the internal `RedoMenu`'s `body`, whose opaque return type hides it.
3. **`.contentTransition(.symbolEffect(.replace))`** on an `Image` inside a `Label`'s `icon:` closure (macOS 14+; the
   HUD already uses it). **`.contentTransition(.numericText())`** (macOS 14+) on `Text` after the custom
   `.textStyle(…)` modifier.
4. **`Task.sleep(for: .seconds(Motion.feedback))`** with a `TimeInterval` (`Duration.seconds(Double)`; `Task.sleep(for:)`
   is already used in `Updater.swift`). **`DispatchQueue.main.asyncAfter(deadline: .now() + Motion.feedback)`**:
   `DispatchTime + Double`.
5. **`withAnimation(Motion.reduced ? nil : Motion.quick)`** (`Animation?`) inside a `Button` action and a `Task` in
   `HistoryDetail`.
6. **`.animation(_:value:)` with an `Animation?` ternary** on a `ZStack` keyed by `selected` (the selection id) and by
   `navigation.page` (`SettingsPage`, a `String` enum, `Equatable`). `.id(navigation.page)` needs `Hashable`, which a
   `String` raw-value enum is.

### Windows

1. **`ContentThemeTransition` on a `ContentControl`'s `ContentTransitions`**, with `HorizontalOffset` / `VerticalOffset
   = 0`. It is written fully qualified (`Microsoft.UI.Xaml.Media.Animation`). `OnboardingWindow` already uses it with
   `HorizontalOffset`, but `VerticalOffset` is unverified in this repo. Behaviour risk: with both offsets 0 the
   transition should be a pure fade; if WinUI ignores a zero offset and falls back to its default, the detail will
   slide 40 px, which is not a compile error.
2. **`_window.AppWindow.Changed += OnWindowChanged`** with the handler typed `(Microsoft.UI.Windowing.AppWindow,
   Microsoft.UI.Windowing.AppWindowChangedEventArgs)`. Also `AppWindow.Presenter is not OverlappedPresenter { State:
   OverlappedPresenterState.Minimized }`. `OverlappedPresenter` is used in the repo; `Changed` and `State` are not.
3. **`new FontIcon { Glyph = glyph, FontSize = IconSize.Medium }` with no `FontFamily`**, relying on the default
   `SymbolThemeFontFamily` to draw U+E7A7. If the default style didn't set it, the band would show a box; this is not
   a compile error.
4. **`RedoMenu.Button(..., out TextBlock label)`**, with `label` assigned before it is used in the collection
   initializer. **`ToolTipService.GetToolTip(element) as string`**. **`AutomationProperties.SetName`** and
   **`Control.ClearValue(Control.PaddingProperty)`**.
5. **The C# in `HomePage.cs`:**
   - tuple equality on `(string, string, string)`;
   - `foreach (var (day, usage) in ledger.Days)` (`KeyValuePair` deconstruction);
   - `HashCode`;
   - `StringBuilder.Append(double?)`, which binds to `Append(object)`;
   - a `private sealed record FigureViews` with a positional tuple-array parameter;
   - `Body.Children.IndexOf` / `RemoveAt` / `Insert` on `UIElementCollection`;
   - `DispatcherQueue.GetForCurrentThread().CreateTimer()`, the pattern `HistoryPage` uses.
6. **`Task.Delay(Motion.Feedback)`** (`TimeSpan`) and **`timer.Interval = Motion.Feedback`**.
7. **The measure-in-`SizeChanged` pattern** in History's row: `leading.Measure(new Windows.Foundation.Size(∞, ∞))`
   inside the `Border`'s `SizeChanged`, as `HomePage.FiguresCard` already does. Behaviour risk: one frame at tier 0
   before the first choice.
