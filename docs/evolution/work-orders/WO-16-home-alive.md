# WO-16: Home that feels alive (a 30-day trend, "today", a first run with warmth) and the in-use pages in light

*Judge, 2026-12-06. Round 3, batch 1 (in parallel with WO-17 and WO-18). Main dimensions: E2 Home (7.0 at the round-3
baseline), E1 Identity (6.0), I2 Test coverage (8.25). One Worker, both platforms. Audit:
`../research/ui-audit-round3.md`, findings 3, 4 and 12.*

## Why

Home is the page the app opens on and the one the owner looks at most. It is tidy, but static:
- **In use** (`mac/en-dark-live/settings-en-home.png`, `win/en-dark/settings-en-home.png`): the figures card is "Time
  saved / 9 h 45 min" and then ≈ 290 pt of nothing to its right (≈ 550 pt at `wide-en-home.png`). Every number is a
  lifetime total; nothing shows rhythm or today. The heatmap has no "now" among 280 squares. Wispr Flow's Insights
  (streak heatmap, WPM, share cards), Superwhisper's stat card and new Home, Apple's Screen Time (a figure over a bar
  chart of days with an average line) and the Windows Clock's Focus Sessions (today and the streak first) all make
  the stats the reward.
- **First run** (`mac/en-light-live/settings-en-home.png`, `win/en-light/settings-en-home.png`): grey on grey; the
  focused Try-it box is drawn with a 2 pt **#969698** ring that reads as disabled, plus a scroll-bar track in the empty
  box (x 890–900); the page ends with a caption and 114 pt of white. Onboarding's amber wash and live mark are dropped
  the moment the user arrives.
- **Never seen:** the in-use Home, History, panel and Scratchpad in light mode. The light scenarios start empty
  (`scripts/ci/run_snapshots.py:39-44`), so every round-3 change to them would be judged in one theme.

## What "done" looks like

### Part 0 — one more snapshot scenario (do this first; both platforms share the scripts)

1. A scenario **`en-light-used`**: English, light, seeded with `seed_sample_data` and given the placeholder key, as the
   dark scenarios are (`run_snapshots.py` `scenarios()`, `scenario_env`, the `if theme == "dark"` seeding). Its
   inventory is the full one (`check_snapshots.inventory("en")`), so the contact sheet `contact-en-light-used.png`
   is made like the others. Not live. The summary text counts it.
2. `test_checks.py` covers the new scenario name (e.g. that `scenarios()` yields it once, seeded, not live).
3. `docs/DEVELOPMENT.md` CI section: one sentence on what `en-light-used` is for.

### Part A — the figures card gets a 30-day trend (both platforms)

The card's top row becomes two columns (the stats row under the hairline doesn't change):
- **Left column**, as now but tighter: "Time saved" (`headline`) with its **?**, the figure (`display`), then
  "vs. typing at 100 wpm" (`caption`, secondary) **under** the figure instead of beside it, then the 24 × 3 crimson
  rule 8 pt below. Width: its content's.
- **Right column**, `Space.xl` (24) from the left one, filling the rest, trailing-aligned: **30 bars, one per day**
  ending today (the ledger's words per day; `UsageLedger.day(_:)` / its C# port; no core change).
  - Height 56 pt / px; gap 3; bar width = (column − 29 × 3) / 30, capped at 10; bars right-aligned when capped;
    corner radius 1.5 (Windows 2, Fluent's smallest).
  - Scaled to the busiest of the 30 days. A day with words: `voiceFill` at 50 %. **Today: `voiceFill` at 100 %** (the
    heatmap's top shade), even when it's the tallest. A day without words: a 2 pt stub in `fill.quaternary` (Windows
    `ControlFillColorTertiary`), so the baseline reads.
  - A dashed line at the 30-day average (of the days *with* words): 1 pt, `secondary` at 50 %, dash 3/3, as Screen
    Time draws its average. No numbers on the chart.
  - Under the bars, trailing: "Last 30 days" in `caption`, secondary.
  - Accessibility: one element, "Last 30 days: {n} words, {m} today" (VoiceOver label / Narrator name), as the heatmap
    already speaks a summary (`ActivityHeatmap.summary`).
  - **When the column would be under 160 pt it is hidden**, not squeezed (`ViewThatFits` on macOS; on Windows a
    `SizeChanged` rule on the card). At the minimum window in German it may be hidden; at the default size in every
    language it shows.
- **Today in the heatmap**: today's square gets a **1.5 pt `caret` (crimson) ring** drawn inside the square (the
  square keeps its size and position), whatever its shade. The tooltip/bubble and the summary don't change.
- **Recent's hairlines** inset 16 pt from the card's leading edge, as a grouped form's separators are
  (`mac/en-dark/wide-en-home.png` y 630–744 now run from x 461 while the text starts at 477). Windows the same.

### Part B — the first run gets warmth (both platforms)

1. **The Try-it card is the hero.**
   - Inside the card, the onboarding's wash: `voiceFill` at 7 % in light, 6 % in dark, as a vertical gradient from
     the card's top to clear at 120 pt, clipped to the card's shape.
   - In its title row, before "Try it here": the brand mark `VoiceBars` at 24 pt in a 32 pt neutral circle
     (`Color.primary` at 7 %, as the panel's status mark). **Ink at rest; `voiceFill` bars, breathing, while a
     dictation is recording; a `caret` caret while processing** — the panel's `StatusMark` mapping
     (`MenuPopover.swift:226-276`, `PopoverWindow.cs:319-…`), re-implemented locally without the ring (don't edit the
     panel files). Still with Reduce Motion / animations off. `accessibilityHidden`.
   - The box: text in **`reading`** (15 pt, 6 pt between lines; Windows 15 px, line height 21) for both the text and
     the placeholder. macOS: no border at rest beyond a 1 pt `Color.primary` at 10 % hairline; **focused: a 1.5 pt
     `Brand.ink` at 35 % ring plus a 3 pt outer halo of `Brand.ink` at 8 %** (replaces the 2 pt at 50 %). **No
     scroller while the text fits** (`.scrollIndicators(.hidden)` or the enclosing `NSScrollView`'s
     `scrollerStyle = .overlay`). Windows keeps the `TextBox`'s own Fluent focus underline; only the text size changes.
   - Height stays 120; the card's padding stays `Space.l`.
2. **The frame of the reward under the tips.** The caption "Hold {key} and talk. Your stats will show up here." is
   replaced by the **Activity card in its empty state**, full width: the real `ActivityHeatmap` with no data (every
   square the empty shade), today's square ringed in crimson as in part A, the Less/More legend hidden, and in the
   title row, after "Activity", the caption **"Each day you dictate fills a square."** (secondary). The figures card
   and Spend still appear only after the first dictation; no zeros anywhere. VoiceOver/Narrator: the heatmap's
   summary for an empty ledger is that caption.
3. While the first dictation lands (`openedEmpty`), the page changes as it does now: the figures appear above, the
   empty Activity card is replaced by the real Activity + Spend row.

### Strings

New, each with 8 translations in `i18n/strings.json` (append): "Last 30 days", "Each day you dictate fills a square.",
the chart's spoken summary ("Last 30 days: {0} words, {1} today"). The old caption string is deleted only if nothing
else uses it (check `check.py`'s unused report).

## Files owned

- `macos/Sources/OpenTypeless/HomePage.swift` (all of it, including `ActivityHeatmap`; `DictationTips` keeps its API,
  the onboarding uses it).
- `windows/src/OpenTypeless/UI/Pages/HomePage.cs` (all of it; `LimitBar`, `SetupIssues` and `DictationTips` keep
  their signatures: the panel, sidebar and onboarding use them).
- `scripts/ci/run_snapshots.py`, `scripts/ci/check_snapshots.py` (only if the scenario needs it),
  `scripts/ci/test_checks.py`; `.github/workflows/{macos,windows}.yml` only if an artifact path must change (say so).
- `docs/DEVELOPMENT.md` (CI section, one sentence); `docs/DESIGN.md`: the **Home** bullet of §UI and the **Heatmap**
  bullet of §Home page and usage accounting; `i18n/strings.json` (append).
- **Not** `MenuPopover.swift`, `PopoverWindow.cs`, `DesignSystem.*`, `HistoryPage.*`, `Onboarding*`, `SettingsWindow*`,
  `UISnapshots.*` (other orders, or no need). If the trend needs a token, write the number inline with a `// metric:`
  comment rather than touching `DesignSystem.*`, and say so in the report.

## Plan

1. Branch from `claude/sleepy-hawking-y2phfy` (or the round-3 branch the orchestrator names): `git merge --ff-only`
   it first. Read this order, the audit's findings 3, 4, 12, and DESIGN.md's Home and Heatmap bullets.
2. Part 0, then part A on macOS, then Windows, then part B on both. Commit after each platform.
3. Checks: `python3 i18n/check.py`; `python3 scripts/ci/test_design_tokens.py` (both Home files stay strict);
   `cd scripts/ci && python3 -m unittest discover -p 'test_*.py'`; `dotnet test windows/tests/TypelessCore.Tests`
   where .NET exists; prompts' SHA-256 unchanged. **Never run the app or `build-app.sh`.**
4. Report: `docs/evolution/reports/WO-16-report.md`, with a **compile-risks** list for each platform.

## Acceptance (the Judge checks the CI pictures)

1. Both builds green; all checks above pass; the new `en-light-used` folder and its contact sheet exist on all four
   snapshot artifacts.
2. **Trend**, in `settings-en-home.png` and `wide-en-home.png` of `en-dark`, `en-light-used` (both platforms) and
   `mac/en-dark-live`: 30 bars in the figures card's top-right; the rightmost bar amber (R > 200, 120 < G < 200,
   B < 90); the others visibly lighter amber; a dashed horizontal line across them; "Last 30 days" under them; the
   figure's caption under the figure; no overlap with the "Time saved" column. The bars' right edge within 2 pt / px
   of the card's inner right edge (20 pt padding).
3. **Narrow:** `narrow-{en,de,fr,zh}-home.png` (dark, both platforms): no overlap, no clipping; the chart either fits
   (≥ 160 wide) or is absent.
4. **Today ring:** in every in-use Home picture, exactly one heatmap square has crimson border pixels (R > 180,
   G < 90, B < 100), and it is the newest square in the grid (today).
5. **First run** (`mac/en-light-live`, `mac/en-light`, `win/en-light`, and the zh/de/fr light pictures): the wash in the
   Try-it card's top rows (a pixel 8 pt inside its top-left is warmer than one 8 pt above its bottom-left: R − B larger
   by at least 5); the 24 pt mark in
   ink before "Try it here"; **no scroll track** in the box (x 880–910 of the box is the box's own fill); the focused
   ring, if drawn, no darker than #B4B4B6 at its brightest-contrast pixel; the empty Activity card under the tips with
   today ringed and the caption at its title's end; nothing else below it.
6. **Parity:** mac/Windows pairs of `settings-en-home`, `wide-en-home` (dark and light-used) and the first run side by
   side: same structure, same chart rules.
7. Recent's hairlines start 16 pt / px right of the card's leading edge (`wide-en-home`).

## Expected score moves

E2 7.0 → **7.75** (the stats move and show today; the first run is a branded invitation). E1 6.0 → **6.25** (amber
and crimson each get a meaningful job on the main page). I2 8.25 → **8.5** (the in-use pages are seen in light).
About **+0.10** overall.
