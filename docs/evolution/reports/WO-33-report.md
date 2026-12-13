# WO-33 report: Home that says less and fills its space

*Worker, 2026-12-13. Branch `claude/wo-33`, from `7a90bbc`. Both platforms, in step. Neither the Swift nor the .NET
toolchain is available here, so nothing was built: CI is the first build of this work. The three local checks pass
(`i18n/check.py`, `test_design_tokens.py`, the `scripts/ci` suite, 94 tests).*

Files touched: `macos/Sources/OpenTypeless/HomePage.swift`, `windows/src/OpenTypeless/UI/Pages/HomePage.cs`,
`i18n/strings.json` (and the regenerated `macos/Sources/TypelessCore/TranslationsJSON.swift`), `docs/DESIGN.md` (the
Home bullet only). Nothing in `DesignSystem.*`, `SettingsWindow.swift` or another page.

**WO-32.** `claude/wo-32` had nothing new when this was written, so Home has its own card (macOS `HomeCard` /
`HomeLook.cardRadius`, Windows `HomePage.HomeCard` / `HomePage.CardRadius`) that follows the WO-32 brief: radius 12 and
a hairline edge. When WO-32's shared `Card` lands with the same look, `HomeCard` can become `Card` (one line each); until
then nothing of Home depends on WO-32.

## What changed (both platforms, same order)

Page order is unchanged: headline, setup issues (Fix), [first run: Try it, tips, empty Activity], figures card,
Activity + Spend, unpriced notice, Recent.

1. **Header: one line.** "Hold [key] and speak" and **Open Scratchpad**. The hint "Tap once for hands-free · Esc to
   cancel" left the page and became the headline's tooltip (macOS `.help` + `.accessibilityHint`; Windows
   `ToolTipService` on the headline's Viewbox + `AutomationProperties.HelpText`). Before the first dictation the tips
   card (Hold / Tap once / Esc) still spells it out on the page, so a new user is still taught the key.
2. **Hero says one thing.** "Time saved" with its "?", the figure in `display`, the crimson caret rule. The two caption
   lines ("speaking and waiting counted" / "vs. typing at {wpm} wpm") are gone; the rule is only in the "?" (unchanged
   text: typing these {n} words at {wpm} wpm would take {t}; time saved takes away the whole time dictating took…).
   Without them the hero column (title, figure, rule) is about as tall as the 30-day chart beside it, so the two now
   end together.
3. **Captions earn their place.** Words: "2,619 today" (month on the tooltip, as before). Speaking speed: "2.6× your
   typing speed" stays: in the CI pictures it is on one line in German at the smallest window on both platforms
   ("1.5× so schnell wie Tippen"). Dictations: "28-day streak" (was "28-day streak · Best 28"); the longest streak moved
   to the cell's tooltip while a streak runs, and is the line itself ("Longest streak N days") when none does.
4. **Spend has no hole.** It is now a list of three rows, evenly spaced down the card with a hairline between each:
   **Today** (label secondary, amount at the end in `body`), **This month** (emphasised: amount in `title2`, then the
   month's speech / clean-up split as a 4 pt two-colour bar, speech in `voiceFill`, clean-up in ink at 50 %, and a
   one-line legend in `caption` with a dot of each colour: "● Speech $0.80  ● Clean-up $0.52", one under the other
   where the card is too narrow), **All time**. The room between rows is flexible (at least 4 pt each side of the
   hairline): beside Activity the rows spread over the card's full height; stacked under Activity (narrow window) the
   card takes its natural height. While a monthly limit is set, the limit's bar (unchanged `LimitBar`, ink → orange →
   red, "N% of your $X limit") takes the split bar's place and the legend stays.
   - macOS: `SpendSummary` = `VStack { SpendRow, rowGap, MonthSpend, rowGap, SpendRow }`, `rowGap` =
     `Spacer(minLength: 4) / 1 pt hairline / Spacer(minLength: 4)`; `SplitBar` (GeometryReader, two Capsules);
     `SplitLegend` (`ViewThatFits`: HStack, else VStack).
   - Windows: `SpendSummary` = a Grid of Auto rows (Today, hairline, month, hairline, All time) with Star rows
     (`MinHeight = Space.XS`) between them; `SplitBar` = a 4 px Grid with two star columns weighted by the two costs;
     `SplitLegend` = one wrapping TextBlock of Runs (coloured "●" + "Speech $0.80", an em space, "●" + "Clean‑up
     $0.52", each part with non-breaking spaces so it wraps only between them), Narrator name = the plain split text.
5. **Card look.** Every Home card (figures, Activity, Spend, Recent, Try it, the first-run tips columns) is radius 12
   with a hairline edge: macOS the card fill plus a 1 pt `Theme.hairline` (primary 8 %) stroke; Windows `Card.Make`'s
   card brush and card stroke with the corner radius set to 12. The Try-it wash's inner corner follows (11 px on
   Windows). Recent's list keeps 8 (was 4) under its last row so a hovered row stays clear of the rounder corners. The
   onboarding's tips rows (`DictationTips(.rows)`) keep the shared `Card`.

## Text on Home, before → after (with data, English)

Grey/secondary lines in the header and the figures card (the CI `settings-en-home` picture):

| | Before | After |
| --- | --- | --- |
| Under the headline | "Tap once for hands-free · Esc to cancel" (7 words) | — (tooltip) |
| Under the hero | "speaking and waiting counted" + "vs. typing at 60 wpm" (9 words, 2 lines) | — ("?") |
| Dictations caption | "28-day streak · Best 28" | "28-day streak" |
| Spend | "This month", "Today $0.11 · All time $5.81", "Speech $2.49 · Clean-up $3.32" | "Today", "This month", "● Speech · ● Clean-up" legend, "All time" |

Lines of grey text above Activity: 7 → 4 ("Last 30 days" and the three stat captions). About 20 fewer words in the
first screen; the Spend card has the same number of lines but they now fill it, top to bottom.

Strings: removed `speaking and waiting counted`, `vs. typing at {0} wpm`, `{0}-day streak · Best {1}`,
`Today {0} · All time {1}`, `Today: {0}`; added `All time`, `Speech`, `{0}-day streak` (all 7 translations, reusing the
words of the removed keys). `Clean-up`, `Today`, `This month`, `Longest streak {0} days` already existed.

## Every figure and action is still there (both platforms)

| Item | Where now |
| --- | --- |
| Hold [key] and speak; Open Scratchpad | header, unchanged |
| Tap once for hands-free · Esc to cancel | headline tooltip + accessibility hint/help text; first-run tips card |
| Setup issues + Fix | unchanged |
| Try it here, tips, empty Activity (first run) | unchanged (radius 12 + edge) |
| Time saved figure + "?" rule | figures card; the rule only in the "?" |
| Last 30 days bars, average line, today bar | unchanged |
| Words dictated, today's words; month's words | cell, caption; tooltip |
| Speaking speed, × typing speed | cell, caption |
| Dictations, current streak; longest streak | cell, caption; tooltip (caption when no streak) |
| Activity heatmap, legend, "?" summary, hover bubble | unchanged |
| Spend "?" (OpenRouter / prices) | unchanged |
| Today's spend; today's split | Today row; its tooltip |
| Month's spend; month's split | This month row (title2); split bar + legend (was a tooltip) |
| All time spend; all time's split | All time row; its tooltip (was a tertiary line) |
| Monthly limit bar and % | under the month amount, in the split bar's place |
| Unpriced-requests notice + Set prices | unchanged |
| Recent (5 rows, click to copy, ✓, History ›) | unchanged |

## Risks for the CI build (symbols I could not compile)

- macOS: `HomeCard` is a private generic used inside the internal `DictationTips.body` (opaque `some View`; should be
  fine). `let` statements inside a `GeometryReader` closure (`SplitBar`). `Stat.caption` is now `var caption: String =
  ""` so the hero's memberwise init omits it. `textStyle(_:numeric:)` on a `Text` inside `SplitLegend`.
- Windows: `Microsoft.UI.Xaml.Documents.Run` with `Foreground`, `TextBlock.Inlines.Clear()/Add`; `RowDefinition.MinHeight`
  on star rows (and that a Grid measured with an infinite height then arranged taller spreads its star rows);
  `Grid.ColumnSpacing = cond ? 2 : 0`; `HomePage.HomeCard` called from `DictationTips`; `Math.Max(0, CardRadius - 1)`
  (double overload); `FigureViews` record lost its `HeroCaption` member.

## What to look at in the CI pictures

`settings-en-home` / `wide-en-home` (Spend rows spread to Activity's height, legend on one line), `narrow-*-home` (Spend
under Activity, rows at natural spacing; German legend may go to two lines), `en-light-used` (Light: the hairline edge on
every card), and a Chinese one (转写 / 整理 legend). If Spend's natural height ever exceeds Activity's (a long label
wrapping plus a limit set), Activity gains a little room under its legend; with no limit there is about 30 pt to spare.

## Not done

- No visual check: no toolchain here; the look is by reading the code and the CI pictures of 2.14.0.
- The card look is Home-local until WO-32's shared `Card` lands (see above).
