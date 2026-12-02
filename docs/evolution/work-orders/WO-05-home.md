# WO-05: Home, a first run with something to do, and real hierarchy in use

**Size:** M · **Platforms:** macOS + Windows · **Depends on:** WO-03 (tokens, `UsageFormat.spend`, solid keycaps,
`Banner`, `VoiceBars`) · **Parallel with:** WO-04, WO-06, WO-07, WO-08

## Goal

- **First run:** Home invites the user to try dictating right there. A focused practice box is the page's hero, with
  the three key tips as columns under it. The page is no longer half empty.
- **In use:** clear typographic hierarchy (display → title2 → body → caption), section titles inside their cards, an
  amber activity heatmap that fills its card, money at sensible precision, and one crimson accent (the caret rule) as
  the page's single brand moment.

## Why

- **E2 Home: 4.5.**
  - First run: `*/en-light/settings-en-home.png` shows three rows, then about 55 % empty window
    (`HomePage.swift:32-42`, `HomePage.cs:79-86`).
  - In use (`*/en-dark/settings-en-home.png`):
    - 11.5/12/13 pt captions all weigh the same;
    - "Activity" and "Spend" titles float outside their cards (`HomePage.swift:421-435`);
    - the heatmap uses fixed 11 pt cells and leaves about 30 % of its card empty (`HomePage.swift:482-490`);
    - it is in accent blue (`:578-587`, `HomePage.cs:619-626`);
    - spend shows "$0.175" (`Usage.swift:237-242`).
- **G1 First-run friction: 4.5.** Nothing to do on the first screen most users see after onboarding.
- **F1: 6.5.**

## Spec (both platforms; the same structure, native controls)

### Headline (both states)

- "Hold [keycaps] and speak" in `title`, with the WO-03 solid keycaps (large).
- The subline in `body`, secondary.
- "Open Scratchpad" stays as the trailing button.
- `Space.s` between the title and the subline.

### Setup issues

The same list (`SetupIssue.current` / `SetupIssues.Current`), shown once:
- **macOS:** `Banner(symbol: "exclamationmark.triangle.fill", color: Brand.warning, …)`, neutral per WO-03.
- **Windows:** `NoticeBar` Warning (the system InfoBar, already yellow). Change `Tint.Orange` → the Warning severity,
  whatever constant now maps to it.

### First run (`ledger.isEmpty`)

1. **A "Try it" card** (`Card` / `Card.Make(large: true)`), padding `Space.l`:
   - **Title row:** `headline` "Try it here" (new string) and, trailing, `caption` secondary "Nothing here is saved"
     (new string).
   - **A multi-line text box, 120 pt / px tall:**
     - macOS: `TextEditor` with a placeholder overlay.
     - Windows: `TextBox { AcceptsReturn = true, TextWrapping = Wrap, Height = 120 }`.
     - Placeholder: "Click here, hold {0} and say something" (new string; `{0}` = the hotkey's display name).
     - Font `body`.
     - It takes keyboard focus when Home first appears, *only* if the settings window is key. Never steal focus from
       another app.
     - The text is throwaway: kept in view state only.
2. **The three tips as columns:**
   - Add a `columns` layout to `DictationTips`: macOS `DictationTips(layout: .columns)`, Windows
     `DictationTips.Make(columns: true)`. The **default stays the current rows**, which the onboarding's last step uses.
   - Three equal columns in one card, divided by hairlines.
   - Each column: the icon (outline symbol: `mic`, `hand.tap`, `escape` / the Fluent regular glyphs) in `Brand.ink` at
     `IconSize.large`, `Space.s` gap, the title in `headline`, the subtitle in `caption` secondary, wrapping.
   - Padding `Space.l`.
3. The note "Hold {0} and talk. Your stats will show up here." stays, as `caption` secondary, under the tips.

### In use

1. **Figures card.**
   - "Time saved" as `headline`, secondary, with its **?**.
   - The value in `display` (numeric).
   - The caption ("vs. typing at 100 wpm") in `caption` secondary, baseline-aligned beside the value.
   - **Under the value: a 24 × 3 pt / px `Brand.caret` capsule** (the caret rule), `Space.s` below the value. It is
     the only colour in the card.
   - The hairline, then three columns: value `title2` (numeric), label `body`, context `caption` secondary.
   - Padding `Space.l` + 4 (20) on the hero and `Space.l` on the columns.
2. **Activity and Spend** (2 : 1, as now), titles **inside** the card:
   - The card's first row is the title in `headline` (+ **?** for Spend), at padding `Space.l`, then the content.
   - Replace `TitledCard` on both platforms; keep the equal heights.
3. **Heatmap fills its card.**
   - With available width `W` (after the weekday label column and padding):
     - `weeks = clamp(floor((W + gap) / (11 + gap)), 4, 53)`;
     - `cell = min(14, floor((W − gap·(weeks − 1)) / weeks))`;
     - `gap = 3`.
   - Month and weekday labels in `caption` (11 pt / 12 px; no more 9.5).
   - The legend in `caption`.
   - Shades:

     | Level | Colour |
     |---|---|
     | 0 | `Color.primary.opacity(0.07)` / the `ControlFillColorSecondaryBrush` equivalent |
     | 1–4 | `Brand.voiceFill` at 0.30 / 0.50 / 0.75 / 1.0 |
   - Update `ActivityHeatmap.shade` / `Shade` and the legend.
   - The DESIGN.md heatmap sentence (§Home page and usage accounting) changes from "the accent colour" to "amber (the
     voice colour)". This line is yours.
4. **Spend.**
   - Amounts via `UsageFormat.spend` / `UsageFormat.Spend`, in `title2` numeric (macOS) / Title2 (Windows),
     right-aligned.
   - Labels `body` secondary.
   - The split line ("Speech $1.96 · Clean-up $1.14") in `caption`, tertiary, also with `spend`.
   - The `LimitBar` caption in `caption`. Its tint is `Brand.ink` under the warning share, then the system orange and
     red as now: they are attention colours, not the brand.
5. **Recent.**
   - The title inside the card ("Recent" `headline`, with "History ›" trailing in `body` secondary).
   - Rows: text `body`, meta `caption` secondary, monospaced digits.
   - The copy glyph only on hover or just after copying, as now on macOS; make Windows match.
6. **Unpriced warning:** the same Banner / NoticeBar treatment as the setup issues.
7. Section spacing `Space.xl` between blocks; card inner padding per above.

### Both files

- Mark `HomePage.swift` and `Pages/HomePage.cs` with `// design-tokens: strict`. Every `.system(size:` /
  `FontSize =` / numeric `Ui.Text` size in them becomes a token.
- **Keep `HomePage.IconTile(...)`'s signature**: `OnboardingWindow.cs` calls it. Its colour default may change to
  `Brand.ink`.
- Keep `SetupIssue`, `SetupIssues`, `LimitBar`, `ProportionalRow`, `DayLabels`, `ActivityHeatmap.tooltip` and
  `DictationTips` public or internal as they are: other files use them.

## Constraints

- New strings: "Try it here", "Nothing here is saved", "Click here, hold {0} and say something". All eight languages
  in `i18n/strings.json`; `python3 i18n/check.py` passes. Append your entries at the **end** of `strings.json`; the
  orchestrator merges parallel additions.
- No feature removed: every figure, tooltip, **?**, the heatmap hover bubble, the limit bar, click-to-copy and the
  History link stay.
- Parity: the same layout and tokens on both platforms; native controls on each.

## Acceptance criteria

1. **`*/en-light/settings-en-home.png` (first run), both platforms:**
   - the headline with a visible solid key;
   - one warning banner;
   - the "Try it here" card with a text box at least 100 pt / px tall showing the placeholder;
   - three tip columns side by side;
   - the empty background below the last content is **under 30 %** of the page height (measured from the PNG).
2. **`*/en-dark/settings-en-home.png` (in use; configured by WO-01), both platforms:**
   - no warning;
   - "Time saved" with the 40 pt / px figure and a short **crimson** rule under it;
   - the three stats;
   - Activity and Spend with their titles **inside** the cards;
   - heatmap cells amber, with no system-blue pixels anywhere on the page (no pixel with B > 200, R < 80 and
     90 < G < 150);
   - the heatmap's last column within 16 pt / px of its card's right inner edge;
   - "This month" shows **$0.18** (not $0.175);
   - Recent with its title inside the card.
3. The zh and de variants: nothing clipped or overlapping (German long words, Chinese).
4. `test_design_tokens.py` passes with both Home files strict. `dotnet test` and `i18n/check.py` pass. CI is green.
5. The report lists every token mapping decision that wasn't obvious.

## Expected score change

- E2 4.5 → 7.0
- G1 4.5 → 5.0
- F1 6.5 → 7.0 (together with WO-06)
- E1 +0.5

## Files owned

- `macos/Sources/OpenTypeless/HomePage.swift`
- `windows/src/OpenTypeless/UI/Pages/HomePage.cs`
- `docs/DESIGN.md`: the **Home** bullet in §UI, and the **Heatmap** bullet in §Home page and usage accounting
- `i18n/strings.json` (append only)
