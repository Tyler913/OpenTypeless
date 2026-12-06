# WO-16 report: Home that feels alive

*Worker, 2026-12-06. Branch from `claude/sleepy-hawking-y2phfy` at `0071bf9`. Three commits: part 0 (the scenario),
macOS, Windows plus DESIGN.md, then this report.*

## What changed, file by file

### Part 0: the `en-light-used` scenario

- **`scripts/ci/run_snapshots.py`**
  - `scenarios()` now yields `(name, language, theme, seeded, live)`. The new `seeded` element is true for the dark
    scenarios (as before) and for the one new run, `LIGHT_USED = "en-light-used"`: English, light, not live, after the
    eight language × theme runs and before the live ones.
  - `main()` seeds the data folder, and `scenario_env(data, seeded)` gives the placeholder key, by `seeded` instead of
    `theme == "dark"`. The scenario writes the full inventory (`check(directory, "en", False)`), and gets its contact
    sheet `contact-en-light-used.png` through the existing loop.
  - The summary names the scenario and counts it ("… and en-light-used (English, light, with the sample data the dark
    ones have); 9 scenarios, N images each").
  - `seed_sample_data` never skips today any more (`… and age > 0`). Before, a CI run on a weekend or an unlucky
    weekday drew "0 today", and the trend's rightmost bar would have been a grey stub. Because this changes how many
    random numbers are drawn, the rest of the sample half-year differs from 2.9.0's pictures. The figures change, but
    nothing else does.
- **`scripts/ci/test_checks.py`**
  - New `test_en_light_used_is_one_seeded_light_scenario_with_the_full_inventory`:
    - `scenarios()` yields `en-light-used` exactly once, with or without `--live`, light, seeded and not live, and
      every other light run stays unseeded.
    - The app is started with `--light --demo` and the placeholder key.
    - Its data folder has `usage.json` with today in it, plus `Sessions/`. `en-light-data` has no `usage.json`.
    - The folder holds exactly `expected_files("en")`, the contact sheet exists, and the summary names the scenario
      and counts it.
  - The existing tests now unpack five-tuples (`scenario, language, *_, live`). The command count gets `+ 1`. The crash
    test's `side_effect` length is `len(scenarios())`. The placeholder-key test is renamed `…seeded…` and expects the
    key for `en-light-used` too.
- **`docs/DEVELOPMENT.md`** (CI section): one sentence on what `en-light-used` is for.
- **Workflows: not changed.** Both upload `${{ runner.temp }}/snapshots` whole, so the new folder and contact sheet
  are in all four snapshot artifacts without a path change.

### Part A and B, macOS: `macos/Sources/OpenTypeless/HomePage.swift`

- **`FiguresCard`**
  - Takes `trend: [Int]`: 30 days of the ledger's words (`ledger.day(today.adding(days: i − 29))?.words ?? 0`), the
    last one today. The core is unchanged.
  - The top row is `ViewThatFits(in: .horizontal)` with two options:
    - The first is an `HStack(alignment: .bottom, spacing: Space.xl)` holding the hero column
      (`fixedSize(horizontal: true)`, its content's width) and a `TrendChart` with
      `.frame(minWidth: 160, maxWidth: .infinity, alignment: .trailing)`.
    - The second is the hero column alone, so the chart is hidden rather than squeezed.
  - The hero column (`heroColumn`) holds: "Time saved" with its **?**, the figure (`display`), the caption **under** it
    (`caption`, secondary), and the 24 × 3 crimson rule 8 pt below. The stats row under the hairline is unchanged.
- **`TrendChart`** (new, private)
  - Inside a `GeometryReader` 56 pt tall: 30 bars with 3 pt gaps. Bar width is `min(10, (W − 87) / 30)`, and the bars
    sit at the trailing edge when capped. Corner radius is 1.5. The chart is scaled to the busiest day.
  - Fills:
    - A day with words: `Brand.voiceFill.opacity(0.5)`.
    - **Today: `Brand.voiceFill`.**
    - A day without words: a 2 pt stub in `Color(nsColor: .quaternarySystemFill)`.
  - A dashed line marks the average of the days with words: 1 pt, `Color.secondary.opacity(0.5)`, dash `[3, 3]`.
  - "Last 30 days" sits under the bars, trailing, in `caption`, secondary.
  - It is one accessibility element: "Last 30 days: {n} words, {m} today".
  - Its numbers are named constants on the struct, not design tokens. Nothing new is shared, so `DesignSystem.swift`
    is untouched.
- **`ActivityHeatmap`**
  - **Today's square gets `strokeBorder(Brand.caret, lineWidth: 1.5)`** as an overlay. It is inside the square, so the
    square keeps its size and position.
  - New `firstRunCaption: String?`. When it is set, that caption is the VoiceOver summary, and the footer (the legend
    and the **?**) is left out. The bubble and the normal summary are unchanged.
- **`SectionCard`**: a new optional `caption`, drawn right after the title (and its **?**) in `caption`, secondary. It
  wraps rather than cuts. The title gets `layoutPriority(1)`.
- **First run** (`HomePage.body`): the Try-it card, then `DictationTips(layout: .columns)`, then
  `SectionCard("Activity", caption: "Each day you dictate fills a square.")` with the real `ActivityHeatmap` on the
  empty ledger. The "Hold {key} and talk. Your stats will show up here." caption is gone. Once the first dictation
  lands, `openedEmpty` keeps the Try-it card, and the figures and the Activity + Spend row replace the empty card, as
  before.
- **`TryItCard`**
  - **The wash:** a `LinearGradient` from `voiceFill` at 7 % (6 % in Dark) to clear, 120 pt tall, behind the card's
    content and clipped to the card's 14 pt continuous shape.
  - **The mark:** before "Try it here" (the row is now centre-aligned). It is `TryItMark`: `VoiceBars(size: 24)` in a
    32 pt `Color.primary.opacity(0.07)` circle, hidden from VoiceOver.
    - At rest it is all ink. Recording: `voiceFill` bars breathing to 55 % (`Motion.standard`, repeating).
      Processing: a `caret` caret.
    - It is still with Reduce Motion. It is a local re-implementation of the panel's `StatusMark` without the ring;
      `MenuPopover.swift` is not touched.
    - `LiveTryItMark` observes the `SessionController`.
  - **The box:**
    - The text and the placeholder are in `.reading` (15 pt, 6 pt line spacing).
    - At rest: a 1 pt `Color.primary.opacity(0.10)` hairline.
    - **Focused:** a 1.5 pt `Brand.ink.opacity(0.35)` ring and a 3 pt outer halo of `Brand.ink.opacity(0.08)`.
    - **`.scrollIndicators(.never)`**, so there is no scroll track.
    - Height (120) and padding (`Space.l`) are unchanged.
- **`HomePage`** has a new `var controller: SessionController? = nil`. Without a controller, the mark stays at rest.

### Part A and B, Windows: `windows/src/OpenTypeless/UI/Pages/HomePage.cs`

The same structure, one to one:

- **`FiguresCard(hero, trend, stats)`**
  - The top is a `Grid` with an `Auto` column (the figure `StackPanel`: title line, figure, caption under it, rule)
    and a `*` column holding the new **`TrendChart`**, with `ColumnSpacing = Space.XL`.
  - **The 160 px rule:** a `SizeChanged` handler on that grid measures the figure, compares the room left with
    `TrendChart.NarrowestColumn` (160), and either:
    - shows the chart, or
    - collapses it, sets the figure's column to `*` (so the figure's ellipsis still works) and the spacing to 0.
  - It calls `InvalidateMeasure()` on the figure after measuring it at infinity.
- **`TrendChart`** (new `UserControl`)
  - A 56 px `Canvas` of `Rectangle`s (radius 2, Fluent's smallest, capped at half the bar), plus a dashed `Line`
    (`StrokeDashArray {3, 3}`, on a pixel centre), redrawn on `SizeChanged` and `ActualThemeChanged`.
  - "Last 30 days" sits under it.
  - Its own automation peer makes it one Image element named "Last 30 days: {n} words, {m} today", as the heatmap's
    `SummaryHost` does.
- **`ActivityHeatmap`**
  - Today's `Border` gets `BorderBrush = Brand.CaretBrush` and `BorderThickness = 1.5`.
  - New `FirstRunCaption`: when it is set, that is the Narrator name, there is no footer, and the `MinHeight` is
    smaller.
  - `Faded` is now `internal`, for the chart and the mark.
- **`SectionCard(…, caption:)`**: three header columns (title, caption, trailing). The title stays `*` when there is
  no caption.
- **First run:** `DictationTips.Make(columns: true)`, then the empty Activity card. The old note is removed.
- **Try-it card**
  - `Wash()` is a 120 px `LinearGradientBrush` `Border` at the card's top, with top corners `LargeRadius − 1` (inside
    the 1 px border). It is not drawn in high contrast. The card is rebuilt on theme change, as before, so the wash
    follows the theme.
  - `TryItMark(SessionPhase)`: `VoiceBars { TileSize = 24 }` in a 32 px circle (primary text colour at 7 %). The bars
    are `VoiceFillBrush` while recording, with a composition opacity breathe (`Breathe`, the panel's `Pulse` copied
    locally), skipped with animations off. The caret is `CaretBrush` while processing.
  - The mark sits in `_tryMark`. Its child is replaced on `SessionController.StateChanged`, through the dispatcher.
    The page subscribes in its constructor and unsubscribes in `OnClosed`.
  - The `TextBox` gets the reading size (`FontSize = ReadingSize()`, taken from `TextRole.Reading`, so there is no raw
    number). It keeps the Fluent focus underline.
- **`HomePage(SettingsWindow window, SessionController? controller = null)`.**

### Outside the owned files, one line each

Both are needed to hand the page the session, because the mark must follow it:
- **`macos/Sources/OpenTypeless/SettingsWindow.swift`**: in `SettingsDetailView`, `case .home: HomePage(…, controller: controller)`.
  This is not `SettingsSidebar` (WO-17's); it is about 12 lines above it, so the hunks don't touch.
- **`windows/src/OpenTypeless/UI/SettingsWindow.xaml.cs`**: `SettingsPage.Home => new HomePage(this, _controller)`.
  No other order owns this file.

### Docs and strings

- **`docs/DESIGN.md`**:
  - The **Home** bullet of §UI now describes the hero Try-it card, the empty Activity card, the caption under the
    figure and the 30-day trend with its rules.
  - The **Heatmap** bullet gets one sentence on today's crimson ring.
- **`i18n/strings.json`**:
  - Three strings appended, each with all 7 translations: "Last 30 days", "Last 30 days: {0} words, {1} today" and
    "Each day you dictate fills a square.".
  - "Hold {0} and talk. Your stats will show up here." is deleted, because `check.py` reported it as unused.
  - `TranslationsJSON.swift` was regenerated by `check.py`.

## How it was tested

| Check | Result |
|---|---|
| `python3 i18n/check.py` | 699 strings, 7 languages, 0 problems |
| `python3 scripts/ci/test_design_tokens.py` | 18 tests OK (both Home files stay strict, no raw font sizes) |
| `cd scripts/ci && python3 -m unittest discover -p 'test_*.py'` | 65 tests OK (incl. the new en-light-used test) |
| `dotnet test windows/tests/TypelessCore.Tests --nologo` | 551 passed, 7 skipped, 0 failed |
| WinUI type-check | Scratch library project (`net10.0-windows10.0.22621.0`, `EnableWindowsTargeting`, Windows App SDK 1.8 packages, the real `windows/src/OpenTypeless/**/*.cs` + XAML stubs). **0 C# errors, 0 warnings**. The only failure is MakePri.exe, which can't run on Linux, after compilation. The DLL contains `TrendChart`. |
| Prompts | No prompt file touched (the changed files are listed above), so their SHA-256 are unchanged |
| Swift | Not compiled: SwiftUI doesn't exist on Linux, and no core code changed. Reviewed by hand for the risks listed below |

## Deviations from the spec, and why

1. **Recent's hairlines: no change needed.** Measured on the 2.9.0 pictures, both platforms already inset them 16
   from the card's leading edge (`CardDivider(inset: Space.l)`):
   - `mac/en-dark/wide-en-home.png`: the card's fill starts at x 461, and the hairline at y 630 starts at **x 477**.
   - `win/en-dark/wide-en-home.png`: the card starts at x 270, and the hairline at y 697 starts at **x 286**.
   The audit's "from x 461" was the card's fill, not the line.
2. **Windows empty-day stub:** I used the heatmap's empty shade (primary text colour at 7 %), not
   `ControlFillColorTertiary`. Fluent's tertiary control fill is #F9F9F9 at 30 % in Light and white at about 3 % in
   Dark, which is all but invisible on a card, and the stub is there so the baseline reads. It now also matches the
   empty heatmap squares on the same card row. macOS uses `quaternarySystemFill`, as specified.
3. **The Windows mark's circle** is the primary text colour at 7 %, as on macOS (and as the spec's "`Color.primary`
   at 7 %" says). The Windows panel's own circle uses `ControlFillColorSecondaryBrush`, which barely shows on a card.
4. **macOS scroller:** `.scrollIndicators(.never)`, as the onboarding's box already does, rather than "until the text
   overflows". The box still scrolls with the wheel, the trackpad and the caret. Showing a scroller only on overflow
   needs measuring the text, which is more risk than a 120 pt scratch box is worth.
5. **Windows line height:** a `TextBox` has no `LineHeight`, so only the size changes (15 px). The spec's
   "Windows keeps the TextBox's own Fluent focus underline; only the text size changes" covers this.
6. **The first-run Activity card hides the "?" too**, not only the legend. Its text would only repeat the caption,
   which is already the grid's spoken summary.
7. **The caption sits right after "Activity"**, not at the card's trailing end ("in the title row, after
   'Activity'").
8. **The trend's numbers** are named constants on `TrendChart`, with a comment naming WO-16, not `// metric:` lines.
   `// metric:` only means something in the two DesignSystem files, and these are local to one component, not
   shared tokens.
9. **Sample data:** today always has usage (see part 0). Without that, acceptance 2's "rightmost bar amber" would
   depend on the weekday CI runs on.
10. **Two one-line edits outside the owned files** (`SettingsWindow.swift` / `.xaml.cs`), to pass the session
    controller (see above).

## Expected effect

- **E2 Home.**
  - In use, the empty right half of the figures card now shows the last month's rhythm, with today picked out in full
    amber and an average line to read it against.
  - The heatmap has a "you are here".
  - The first run opens on a warm, branded card whose mark answers the key live. It ends on the empty grid it is about
    to fill, not on a caption and white space.
- **E1 Identity:** amber means "voice / today's words" in the chart and crimson means "now" in the heatmap. Each
  brand colour has a job on the main page.
- **I2 Test coverage:** every in-use page (Home, History, the panel, the Scratchpad) is captured in light as well
  (`en-light-used`, full inventory, contact sheet), and the scenario is covered by a unit test.

## What the Judge should check in the CI pictures

The artifacts are `snapshots-macos-arm64`, `snapshots-macos-x64`, `snapshots-windows-x64` and `snapshots-windows-arm64`.

**The scenario.** Each artifact has an `en-light-used/` folder with the full English inventory, and
`contact-en-light-used.png` at its root. `summary.md` names it and counts 9 scenarios.

**The trend**, in these pictures:
- mac: `en-dark/settings-en-home.png`, `en-dark/wide-en-home.png`, `en-dark-live/settings-en-home.png`,
  `en-light-used/settings-en-home.png`, `en-light-used/wide-en-home.png`.
- Windows: `en-dark/settings-en-home.png`, `en-dark/wide-en-home.png`, `en-light-used/settings-en-home.png`,
  `en-light-used/wide-en-home.png`.

In each of them:
- The figures card's top row has "Time saved ?" / "9 h 45 min"-style figure / "vs. typing at 100 wpm" **under** the
  figure / the crimson 24 × 3 rule.
- To the right of that, 30 bars bottom-aligned with the rule's row:
  - The rightmost is solid amber: light #FFA000, dark #FFB020 (R > 200, 120 < G < 200, B < 90).
  - The others are amber at 50 %, visibly lighter.
  - Weekend gaps are 2 pt grey stubs.
- A dashed grey line crosses the bars.
- "Last 30 days" is under the bars at the right.
- The bars' right edge is 20 pt / px inside the card's right edge, ±2.
- Wide, the bars are capped at 10 with 3 gaps (387 wide in all) and set against the right. At the default size they
  are about 10 (just under on Windows, whose card is a little narrower) and fill the column.

**Narrow:** `narrow-{en,de,fr,zh}-home.png` in `{lang}-dark` on both platforms. Expect no overlap or clipping. With
the caption now under the figure, the chart should fit (column ≥ 160) in all four. Where it doesn't, it is simply
absent and the figure has the row.

**The today ring**, in every in-use Home picture above plus `en-light-used/narrow-en-home.png`:
- Exactly one heatmap square has a crimson border: the newest square, at the end of the grid's last column.
- In light the caret is #D41239 (R > 180, G < 90, B < 100).
- **In dark the caret token is #FF4D6A, whose blue is 106.** A fully covered ring pixel is (255, 77, 106), so the
  threshold needs B < 110 in dark, or a check on R > 180 and G < 90.

**First run** (the light, unseeded scenarios):
- Pictures: `mac/en-light/settings-en-home.png`, `mac/en-light/wide-en-home.png`,
  `mac/en-light-live/settings-en-home.png`, `win/en-light/settings-en-home.png`, `win/en-light/wide-en-home.png`, and
  `{zh,de,fr}-light/settings-*-home.png` on both platforms.
- The Try-it card is warmer at its top than its bottom: a pixel 8 pt in from the top-left versus 8 pt above the
  bottom-left. In light on macOS, R − B is about 18 at the top and 0 at the bottom.
- The 32 pt circle with the ink mark is before "Try it here".
- The box's text and placeholder are visibly larger (15).
- On macOS there is no scroll track at the box's right edge (x 880–910 is the box's own white).
- On `en-light-live`, where the box is focused, the ring is light grey (about #B5B5B6, the 1.5 pt ink at 35 %) with
  a faint halo, no longer #969698.
- Under the three tips comes the **Activity** card, with "Each day you dictate fills a square." right after its
  title, an all-empty grid, today's square ringed crimson, no Less/More legend, and nothing under it.
- **At the default size (660 tall) the Activity card reaches the bottom edge of the window.** On macOS the grid's
  last row is at about y 660. On Windows, with the taller InfoBar, most of the grid is below the fold; the page
  scrolls. **Check the whole card, and the ring, in `wide-*-home.png`** (macOS 1000 tall; Windows as tall as the
  runner allows, 779 in 2.9.0).

**Parity:** put these side by side, mac and Windows: `en-dark/settings-en-home.png`, `en-dark/wide-en-home.png`,
`en-light-used/settings-en-home.png`, `en-light-used/wide-en-home.png`, and `en-light/settings-en-home.png`. They
should have the same structure and the same chart rules. Windows bar corners are 2 px rather than 1.5.

**Recent's hairlines:** `en-dark/wide-en-home.png` and `en-light-used/wide-en-home.png`. They start 16 pt / px right of
the card's edge, unchanged.

## Compile risks

### macOS (SwiftUI, not compiled here)

- **`ViewThatFits` with a `fixedSize` hero column.** This compiles. The layout risk is that `ViewThatFits` measures
  the first option's ideal width as hero + 24 + 160, which relies on the `.frame(minWidth: 160, maxWidth: .infinity)`
  around a `GeometryReader`-based view reporting 160. If the chart is missing where it should show, that is the
  place to look.
- **`Color(nsColor: .quaternarySystemFill)`** needs macOS 14; the package targets macOS 26.
- **`SectionCard` memberwise init:** the new `caption` sits between `help` and `trailing`. The `EmptyView` extension
  init passes `caption:` explicitly, and the `Recent` call site uses `title:` plus the two trailing closures, so the
  labels still line up.
- **`TryItMark`'s `switch` over `SessionController.State`** (`DictationSession.Phase`: idle, recording, processing)
  is exhaustive, the same three cases `MenuPopover.StatusMark` switches over.
- **Closures:** no closure is passed as a function parameter. The `GeometryReader`, `ForEach`, `.overlay` and
  `.background` closures capture only `self` (structs) and local values, so the "escaping closure captures
  non-escaping parameter" case cannot occur.
- **`HomePage` memberwise init:** gains `controller:` after `navigation:`; the one call site passes it.
- **`TrendChart`:** has a static `fill(_:today:)` helper, called as `Self.fill`. It doesn't clash with the `fill`
  shape modifier, which is an instance method on `Shape`.

### Windows (type-checked against the WinAppSDK 1.8 reference assemblies: 0 errors)

- **Runtime only:** the `SizeChanged` handler calls `Measure` on a child and then `InvalidateMeasure`. That causes one
  extra layout pass, not a loop, because the grid's own size doesn't change.
- **Runtime only:** `Card.LargeRadius` comes from `OverlayCornerRadius`; the wash takes 1 from it.
