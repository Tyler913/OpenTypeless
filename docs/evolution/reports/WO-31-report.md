# WO-31 report: Home that looks finished

*Worker, 2026-12-12. Branch `claude/wo-31`, from `be8c6a0` (round 6 head `f9dab23` plus the round-7 orders). Both
platforms, in step. Neither the Swift nor the .NET toolchain is available here, so nothing was built: CI is the first
build of this work. The three local checks pass (`i18n/check.py`, `test_design_tokens.py`, the `scripts/ci` suite).*

**Merge with WO-30.** Home calls only `savedSeconds(wordsPerMinute:)` / `SavedSeconds(double)` and
`typingSeconds(wordsPerMinute:)` / `TypingSeconds(double)`, which exist today and which WO-30 keeps. It no longer calls
`speakingSeconds` on Home (the old tooltip did). Both orders edit `i18n/strings.json` (different keys) and so both
regenerate `macos/Sources/TypelessCore/TranslationsJSON.swift`: if that file conflicts on merge, take either side and
run `python3 i18n/check.py`, which regenerates it.

## What moved where (both platforms, same order)

Page order is unchanged: headline, setup issues (Fix), [first run: Try it, tips, empty Activity], figures card,
Activity + Spend, unpriced notice, Recent.

1. **Header.** "Hold [key] and speak" is still the page's first line. **Open Scratchpad** moved from beside the
   two-line block (centred between headline and hint) to the headline's own line, centred on it, at the top right; the
   hint ("Tap once for hands-free · Esc to cancel") is now under both, full width.
   - macOS `HomeHeadline`: `VStack { HStack { headline, Spacer, Button }, hint }`.
   - Windows `Headline()`: a 2 × 2 `Grid`, row 0 the headline Viewbox and the button, row 1 the hint spanning both.
2. **Hero.** Unchanged figure and 30-day bars. Caption is now "speaking and waiting counted · vs. typing at {wpm} wpm"
   (中文 "已算上说话和等待 · 按每分钟打 {wpm} 字算"). The "?" now states the WO-30 rule: "Typing these {n} words at {wpm}
   wpm would take {t}; time saved takes away the whole time dictating took, speaking and then waiting for the text.
   Change the typing speed under General." It no longer quotes speaking time alone, which would contradict the new
   figure, and it uses no WO-30 symbol, so it compiles before or after WO-30 lands.
3. **Stats row.** Same three figures, same captions and tooltip, in the hero's order and a step quieter: label first
   (`body`, secondary colour), then the `title2` number, then the caption. Each cell has the same lines, so the three
   numbers sit on one baseline. Label on one line: macOS `lineLimit(1)` + `minimumScaleFactor(0.8)` (as before); on
   Windows the label's `TitleLine` is wrapped in a down-only `Viewbox`, so a long German label shrinks instead of
   wrapping and pushing its number down.
4. **Activity + Spend.** Spend is compact: one **This month** row with its `title2` amount (and the limit's bar while
   a limit is set), and at the card's foot in `caption` "Today $0.01 · All time $3.21" (secondary) and the all-time
   split "Speech $2.03 · Clean-up $1.18" (tertiary). The month row's tooltip keeps the month's split; the "Today · All
   time" line's tooltip gives today's split ("Today: Speech … · Clean-up …"), so the today split that used to be a hover
   on the Today line is still there. Side by side (2 : 1) the cards stay equally tall, Spend's foot lines up with the
   heatmap's legend. Under 600 pt / px of page width Spend goes under Activity at full width:
   - macOS: `ProportionalRow` gained `stacksBelow: CGFloat = 0` (default keeps the old behaviour); stacked, each child
     gets its own height.
   - Windows: the row `Grid` has two Auto rows; a `SizeChanged` rule (`StackIfNarrow`) moves the Spend card to row 1,
     zeroes column 1 and swaps column for row spacing; it is called first with `Body.ActualWidth`.
   - At the window sizes CI renders: minimum → stacked (macOS 576 pt of page, Windows ~484 px); default and wide →
     side by side.
5. **Recent.** Same five rows, one line each, click to copy, **History ›**. Rows are 12 above and below (was `Space.s +
   2` = 10, off the grid). The time and duration now end the line flush with "History ›" (the copy glyph, shown on
   hover, moved in front of them instead of reserving a column after them).
6. **Width.** Kept the caps (macOS `Theme.dashboardWidth` 900, Windows 1012 incl. margins), already centred by
   `PageScaffold` / `PageBase`; they are DESIGN.md's documented reading caps and widening the column would only move the
   empty space from the sides to the bottom. What made the wide page look unfinished was the three equal Spend rows
   competing with the hero and the off-grid Recent; those are fixed. `Theme.dashboardWidth` is in DesignSystem.swift,
   not this order's file.
7. No new colours or tokens; the HUD isn't touched; both files stay `design-spacing: strict` (lint passes).
   `docs/DESIGN.md` Home bullet updated (header, hero caption and "?", stats order, compact Spend and stacking, Recent).

`i18n/strings.json`: added "speaking and waiting counted · vs. typing at {0} wpm", the new "?" sentence, "Today {0} ·
All time {1}", "Today: {0}", each with its seven translations; removed the three keys no code uses any more ("vs. typing
at {0} wpm", the old "Saying these {0} words…" tooltip, "All time"), since `check.py` fails on unused keys.

## Every figure and action is still there

| Item | macOS (`HomePage.swift`) | Windows (`Pages/HomePage.cs`) |
| --- | --- | --- |
| "Hold [key] and speak" header, first line | `HomeHeadline` | `Headline()` |
| Hands-free / Esc hint | `HomeHeadline`, under the line | `Headline()`, row 1 |
| Open Scratchpad | `HomeHeadline` button | `Headline()` button |
| Setup issues + Fix | `SetupIssue.current` banners (unchanged) | `SetupIssues.Current` `NoticeBar`s (unchanged) |
| Try it here / tips / empty Activity (first run) | unchanged | unchanged |
| Time saved (figure) | `FiguresCard` hero | `FiguresCard` hero |
| Time saved caption (wpm) | hero caption, new wording | hero caption, new wording |
| Time saved "?" (words, wpm, typing time, rule) | hero `help` | hero `Help` |
| 30-day bars + "Last 30 days" | `TrendChart` (unchanged) | `TrendChart` (unchanged) |
| Words dictated, today, this-month tooltip | `StatCell` | stat cell |
| Speaking speed, × typing speed | `StatCell` | stat cell |
| Dictations, streak · best | `StatCell` | stat cell |
| Activity heatmap, legend, "?" summary, hover bubble | `ActivityHeatmap` (unchanged) | `ActivityHeatmap` (unchanged) |
| Spend "?" (price list date) | `spendHelp` | `SpendHelp()` |
| This month spend (+ limit bar, + month split tooltip) | `SpendSummary` → `SpendLine` | `SpendSummary` → `SpendLine` |
| Today spend (+ today split tooltip) | `SpendSummary` foot line | `SpendSummary` foot line |
| All time spend | `SpendSummary` foot line | `SpendSummary` foot line |
| All-time split speech / clean-up | `SpendSummary` foot, tertiary | `SpendSummary` foot, tertiary |
| Unpriced requests notice + Set prices | unchanged | unchanged |
| Recent (5 rows, text, stamp · duration) | `RecentDictations` / `RecentDictationRow` | `Recent()` / `RecentRow` |
| Click to copy, copy glyph → check | unchanged behaviour | unchanged behaviour |
| History › link | `RecentDictations` trailing | `Recent()` HyperlinkButton |
| Windows redraw keys (figures / Recent / rest) | n/a | unchanged; Spend inputs still in the "rest" key |

## Risks for the CI build (unbuilt here)

- macOS: new `ProportionalRow.stacksBelow` (Layout with `subviews.map`), `static let activityStacksBelow` on
  `HomePage`, `SpendLine.splitText(_:)` (renamed from an instance `split`, which stays as a private computed property).
- Windows: local function `StackIfNarrow` capturing `row`/`spendCard`, `Grid.RowSpacing`, `Viewbox` around a
  `TitleLine`, `SplitText` (static).
- Layout: the longer hero caption makes the hero column wider; in German at the minimum window the 30-day bars may
  now drop out (they are left out below 160 pt by the existing rule) where they used to fit. English fits.

## A better Home, for later (not built)

Put Recent beside the figures on wide windows (two columns: figures + Activity on the left, Spend + Recent on the
right) so a 1600-wide window has no tall empty band; the same information and actions, one breakpoint more.
