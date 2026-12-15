# WO-39 report: Home and History ("Ember Stage", WO-C)

*Worker, 2026-12-14. Branch `claude/wo-39`. Both platforms. No Swift or .NET toolchain here, so nothing was built: CI
is the first build. `python3 i18n/check.py` (821 strings, 0 problems), `python3 scripts/ci/test_design_tokens.py` and
`(cd scripts/ci && python3 -m unittest discover -p 'test_*.py')` pass on every commit. Window activation,
`SidebarHighlightGuard`, the sidebar probe, `DesignSystem.*`, `Components.*`, `UISnapshots.*`, the HUD and the
recorder are untouched.*

Commits: `484fdaa` (LocalNumbers), `d2ef7e0` (macOS Home), `22977ea` (Windows Home), `fc13692` (macOS History),
`5d1048d` (Windows History), then this report.

## 1. Numbers in the app's language (must-fix 4)

`LocalNumbers` in TypelessCore on both platforms (`macos/Sources/TypelessCore/LocalNumbers.swift`,
`windows/src/TypelessCore/LocalNumbers.cs`): group and decimal separators per UI language (fr U+202F and ",", de/es/pt
"." and ",", ru U+00A0 and ",", es groups only from 10 000), `count`, `decimal`, `ratio` ("1,5×"), `money` / `spend` /
`rate` with the currency sign placed for the language ("0,0006 $US", "US$ 0,12"), and `bytes` ("90 KB", fr "90 Ko",
ru "90 КБ"). `UsageFormat.money/spend/rate/count` and `duration`'s hours go through it, so every figure that used them
follows the language with no call site changed. English and Chinese output is unchanged. One fixture,
`testdata/number-format-cases.json` (134 cases), is read by `LocalNumbersTests` on both platforms. History's sizes now
use `LocalNumbers.bytes` instead of `ByteCountFormatter` / `Formatting.Bytes`; Speaking speed's ratio uses
`LocalNumbers.decimal`.

## 2. Home (§4.2), both platforms, same order

1. **Stage band** (first card, ≥ 176, `stage.tint` wash from the top-leading corner to clear at 60 %, 20 padding). In
   use: the hotkey line in `title2`, "Time saved" with its "?" (the WO-30 rule, unchanged) over the figure in `hero`,
   the caret rule (blinks twice the first time Home appears in a session; not with Reduce Motion / animations off or
   in the snapshots); the 30-day bars on the right, 320 wide and 72 tall, Open Scratchpad above them; under the figure
   when the band is narrow. First run: the hotkey line in `title`, "Let go, and clean text appears at your cursor.",
   Open Scratchpad, and the `SetupChecklist` (300 wide; under the text when narrow): API key and microphone come from
   the existing setup issues with their Fix / Grant… landing where Fix did; Accessibility (macOS) the same; Windows'
   "Allow keyboard & paste" is always done; "Try your first dictation".
2. In use: the setup issues' banners (as before), then **four stat tiles** (`StatTile`, 4 across, 2 × 2 under 760):
   Words dictated ("433 today", this month on the tooltip), Speaking speed ("1.5× your typing speed"), Dictations (the
   streak, the longest on the tooltip, or the longest as the line), This month (the spend; the limit's bar on the tile
   while a limit is set, else the speech / clean-up split). Clicking This month opens a popover (macOS) / flyout
   (Windows) with the old Spend card in full: today, the month with its split or limit bar, all time, how the amounts
   are counted (with the price list's date), and the unpriced requests with Set prices.
3. **Recent**, directly under the tiles (must-fix 3): 5 rows of 44, dividers inset on both sides, a dictation's lines
   joined with " · " and list bullets dropped. The default window now shows four or more rows.
4. The unpriced-requests notice (as before).
5. **Modes**: the four `ModeTile`s under "Modes". Each switch is the setting itself (macOS: the `AppSettings` binding;
   Windows: `ModeTile.Switch` set from and writing `AppSettings`, updated in place when the setting changes anywhere).
   Learn my style switched off calls `StyleLearner.switchedOff()` as its row does. Clicking a tile lands on its row:
   Style › Translation › Translation mode; Shortcut › Edit selected text by voice › Command mode; General › While
   recording › Live preview (beta); Style › Writing style › Learn my writing style. Captions: "Fn + ⇧ → English"
   (the language once translation is on), "Fn + ⌃", and the fixed lines.
6. **Activity** with the streak line as its caption ("7-day streak · Longest streak 31 days"), shown once there is a
   dictation. The heatmap now labels the current month from its second week (judge note).

Before the first dictation: the band, Try it here, the gesture strip (`DictationTips`, columns), Modes. The empty
activity grid is gone (its string "Each day you dictate fills a square." was removed from strings.json).

Removed (their figures all live on above): macOS `HomeHeadline`, `Stat`, `FiguresCard`, `StatCell`, `ProportionalRow`;
Windows `Headline`, `FiguresCard`, `FigureViews`, `Stat`, the Activity / Spend side-by-side row. Kept: `SpendSummary`
and its parts (now in the popover), `LimitBar` (the tray panel and menu use it), `SetupIssue(s)`, `ActivityHeatmap`,
`TrendChart`, `DictationTips`, the Try-it card. macOS `SetupIssue` gained a `kind` for the checklist.

## 3. History (§4.3), both platforms

- **Head**, 72 tall: "History" in `title` with its "?", "128 dictations · 90 KB" (`PageHue.historySubtitle`) under it
  once there is something; Export (now labelled, a menu whose items have glyphs: CSV, JSON, Markdown; still exports
  what the list shows) and Transcribe File… (prominent: `.borderedProminent` in ink / `AccentButtonStyle`).
- **Two panes, no outer card**: the list on the canvas, 320 wide (36 % of the panes, 240–320), a 32-tall search, sticky
  day headers on the canvas, rows ≥ 64; the selected row is a raised card (macOS: card fill + hairline, radius 10;
  Windows: the ListView's selected background set to the card fill, rows radius 10). **Storage moved to the list's
  foot**, 36 tall under a hairline: "90 KB · Recordings: 1 month ▾" (the retention menu, unchanged choices; "Don't keep
  recordings" reads alone). The detail is a card: the date in `title2`, status, the play control as a 32 circle (time
  shown while playing as before), the facts as `MetaChip`s (duration, words, cost, translation, edit, profile,
  recommendation, offline) with the timing "?"; the text in `reading`; the actions on a **floating bar** over the
  text (macOS `FloatingActionBar`, Liquid Glass; Windows the `FloatingActionBar` border, acrylic, radius 12,
  ThemeShadow), same three label tiers as before, a divider, then Delete; the text scrolls under the bar with 64 of
  room at its end.
- **Must-fix 1 / 2 (dead strip, one frame rule)**: Home and History both use one page frame: a centred column at most
  960 wide plus the page margins (macOS `PageFrame.maxWidth` in HomePage.swift with `PageScaffold(maxWidth:)`; Windows
  `HomePage.FrameWidth` = 960 + 2 × 36, set on History's root grid, which is centred). The detail no longer stops at the
  680 reading width inside a wider pane, so the strip is gone at every size.
- **Diff**: what clean-up added is underlined on an amber (`voiceFill`) tint at 18 % instead of the crimson tint.
- **Empty state**: the brand mark's bars, 72, tertiary; "No dictations yet"; the two lines; Transcribe File….
- Every action kept: search, export (matching only), transcribe files (drop, multi-select, the import sheet), retention,
  storage size, play / pause with time, Changes / Raw, Before snippets, Copy, Re-transcribe, Retry, Cancel while a file
  runs, Redo ▾ (RedoMenu unchanged), show / save recording, Delete with its confirmation, failed / cancelled notices,
  timings.

## 4. Where each setting lives

No setting moved and no row title changed, so `SettingsIndex` and the settings-index test are untouched. Home's mode
switches write the same four settings their rows do (Style, Shortcut, General); History's retention menu writes the
same `historyRetention` / `HistoryRetention` as before, now from the list's foot instead of the title bar.

## 5. Strings

Added (end of strings.json, 7 languages): "Recordings: {0}". Removed: "Each day you dictate fills a square." (no longer
used on either platform). Everything else reuses existing keys and WO-37's.

## 6. Build risks (CI is the first build)

- macOS: `TileGrid` (a SwiftUI `Layout`), `HistoryPanes` (`Layout`), `CaretBlink.done` as a plain `static var`
  (Swift 5 mode, no strict concurrency), the `Binding(get:set:)` for Learn my style, `.popover` on the This month tile's
  button, `Text.LineStyle(pattern:color:)` as `UnderlineStyleAttribute`, `ChipFlow` with a `HelpTip` among the chips,
  `ViewThatFits` inside `FloatingActionBar`'s glass `HStack`, `.accessibilityAddTraits(selected ? .isSelected : [])`.
- Windows: `Button.Flyout` with a `Flyout` (Primitives.FlyoutPlacementMode, fully qualified); collection expressions
  passed as `IReadOnlyList<FrameworkElement>`; History removes the base page's title row from its root grid and inserts
  its own head (relies on PageBase's non-scrolling layout: header first in row 0); the ListView lightweight-styling keys
  `ListViewItemBackgroundSelected*` (unknown keys would be ignored, not fail); `FloatingActionBar.Make` with no
  commands and its `Child` replaced by the action grid; `container.CornerRadius` on list rows.
- Behaviour to look at in the CI pictures: the Windows selected row has the card fill but no hairline (the presenter
  draws no border from resources); the floating bar spans the detail less 16 each side on Windows (its tiers need a
  width) where macOS fits it to its buttons.
