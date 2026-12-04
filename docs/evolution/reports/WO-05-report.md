# WO-05 report: Home, a first run with something to do, and real hierarchy

*Worker, 2026-12-04. Branch `worktree-agent-ad595e3815de5984a`, based on `claude/sleepy-hawking-y2phfy` (ab64738).*

## Summary

Home is rebuilt on the WO-03 tokens on both platforms, with the same structure and native controls on each.

- **First run.** Under the headline and the one setup banner comes a **Try it here** card. It has a 120 pt / px text
  box with the placeholder "Click here, hold [key] and say something". The box takes the focus when Home first
  appears, but only if the settings window is the one in front, and it is saved nowhere. Under the card, the three
  key tips sit as three columns divided by hairlines, then the "your stats will show up here" note.
- **In use.** The figures card has a `headline` label, a 40 pt `display` figure, its basis in `caption` beside it, and
  a 24 × 3 crimson caret rule under it (the page's only brand colour). Then three `title2` / `body` / `caption`
  columns. Activity, Spend and Recent each open on a `headline` title *inside* the card. The heatmap is amber
  (`voiceFill`) and its squares grow to fill the card. Spend is in cents via `UsageFormat.spend`, in `title2`.
- Both Home files are `design-tokens: strict`, with no raw font size and no `token-exempt` line.
- The WO-03 binding note is fixed for my rows: the heatmap no longer uses the accent (ink); it uses `voiceFill`.

I only edited files WO-05 owns: the two `HomePage` files, the Home bullet and the Heatmap bullet of `docs/DESIGN.md`,
and three keys appended to `i18n/strings.json` (with the regenerated `TranslationsJSON.swift`, as rule 1 says).

Commits: `9630004` (macOS), `86159a8` (Windows, plus the macOS "box stays" latch), `4dbbf24` (DESIGN.md, a Swift
init tidy), and this report.

## Changes, file by file

### `macos/Sources/OpenTypeless/HomePage.swift` (strict)

- **`HomePage`**
  - Setup issues and the unpriced warning use `Banner(… color: Brand.warning …)`, which draws a neutral fill with the
    multicolour triangle.
  - New `@State openedEmpty`. When the page opened before the first dictation, `TryItCard` stays while the page is
    up. A first dictation spoken into the box therefore doesn't make the box vanish with its words; the figures
    appear under it. The tips and the note show only while `ledger.isEmpty`.
  - `ProportionalRow` spacing is now `Space.l`. Page spacing was already `Space.xl` (`PageScaffold`).
- **`HomeHeadline`**: `.textStyle(.title)` (26 pt bold) with `KeyCaps(large: true)`, `Space.s` gaps, and the subline in
  `.body` secondary. `minimumScaleFactor(0.7)` is there as a guard for long hotkey names in German.
- **`TryItCard`** (new, private)
  - `Card` with `Space.l` padding.
  - Title row: "Try it here" in `headline`; trailing, "Nothing here is saved" in `caption` secondary.
  - A `TextEditor` (body), 120 pt tall, with a placeholder overlay in `.tertiary`. The overlay is offset by the text
    view's 5 pt line-fragment padding, so it sits where typing starts.
  - The field is `textBackgroundColor` with a `Radius.control` hairline. When focused, the hairline becomes
    `Brand.ink` at 50 %, 2 pt.
  - **Focus:** `@FocusState`. It is set once, on appear or on the first change of `controlActiveState`, and only when
    `controlActiveState == .key` (the settings window is key). It is never set from another app.
- **`DictationTips`**: a new `enum Layout { rows, columns }` and `var layout: Layout = .rows`.
  - `DictationTips()` (onboarding) is unchanged: the same three `CardRow`s with filled symbols and 50 pt dividers.
  - `DictationTips(layout: .columns)`: one `Card` with an `HStack` of three equal columns and 1 pt `Theme.hairline`
    dividers inset `Space.l`.
  - Each column has the outline symbol (`mic`, `hand.tap`, `escape`) at `IconSize.large` in `Brand.ink`, then
    `Space.s`, the `headline` title, and the `caption` secondary subtitle, wrapping. Padding is `Space.l`.
  - `.fixedSize(horizontal: false, vertical: true)` gives the dividers the full column height.
- **`FiguresCard` / `StatCell`**
  - The hero has 20 pt padding (`Space.l + Space.xs`). It holds the `headline` secondary title with its **?**, the
    value in `.display, numeric: true`, the `caption` basis on the first baseline, then a `Capsule` in `Brand.caret`
    24 × 3 (`Space.xl` × 3), `Space.s` below.
  - Then the hairline, then the cells: `title2` numeric, `body`, `caption` secondary, `Space.l` padding.
- **`SectionCard`** (new, private; replaces `TitledCard`)
  - A `Card` whose first row is a `headline` title (header trait), an optional **?** and an optional trailing view,
    with padding `Space.l` (top and sides) and `Space.s` (below). Then the content.
  - It stretches to the row's height, so Activity and Spend stay the same height.
  - An `EmptyView`-trailing convenience init.
- **`RecentDictations`**
  - Built with `SectionCard`: "Recent" plus a trailing "History ›" (`body` secondary, chevron `IconSize.small`).
  - Rows: text in `body`, meta in `.caption, numeric: true`, `Space.l` / `Space.s + 2` padding.
  - The copy glyph is `IconSize.small`, shown on hover or after copying, as before.
- **`SpendLine`**
  - Label in `body` secondary; amount `UsageFormat.spend` in `.title2, numeric: true`, trailing.
  - The split line uses `spend`, in `caption` tertiary.
  - Padding `Space.l` / `Space.s`.
- **`LimitBar`**: the tint is `Brand.ink` below the warning share (was `accentColor`), then orange and red as before.
  The caption is `caption`. `MenuPopover` uses it too, which is intended.
- **`ActivityHeatmap`**
  - New `Metrics(available:)` implementing the spec's formula: gap 3, min 11, max 14, weeks clamped to 4…53.
  - The width comes from `onGeometryChange` into `@State width`, so the grid's height can follow the square size. This
    replaces the old `GeometryReader` with a fixed height. The same API is already used in `HUD.swift`.
  - The label column is `Space.xxl` and the month row `Space.l`. Labels and the legend are `caption`.
  - Squares have radius `cell / 4`.
  - `shade`: level 0 is `Color.primary.opacity(0.07)`; levels 1–4 are `Brand.voiceFill` at 0.30 / 0.50 / 0.75 / 1.0.
  - The hover bubble is caption medium, padded `Space.s` / `Space.xs`, with `Radius.control`.
- Kept: `SetupIssue`, `ProportionalRow`, `DayLabels`, `ActivityHeatmap.tooltip`, `LimitBar` and `DictationTips`, with
  the same names and visibility.

### `windows/src/OpenTypeless/UI/Pages/HomePage.cs` (strict)

The same structure as macOS:

- `Body.Spacing = Space.XL` (was 20).
- `_openedEmpty`, plus `_tryText`, which keeps the box's text across redraws (each `Render` makes a new box, since an
  element can't move between cards).
- `ActualThemeChanged += Render`, so the Brand brushes follow a live theme switch (the WO-03 review's follow-up).
- **Setup issues and unpriced:** `NoticeBar(Glyphs.Warning, Tint.Orange, …)`. `Tint.Orange` *is* the constant that
  maps to `InfoBarSeverity.Warning` in `NoticeBar.Update()`. The system InfoBar is already yellow, so nothing changes
  there.
- **`Headline()`**: `TextRole.Title` words, `Space.S` gaps, the subline in `TextRole.Body` secondary, and the icon at
  `IconSize.Medium`.
- **`TryItCard()`** (new)
  - `Card.Make(large: true)` with `Space.L` padding.
  - Title row: `Headline` plus `Caption` secondary, right-aligned.
  - `TextBox { AcceptsReturn, TextWrapping.Wrap, Height = 120, PlaceholderText }`, with the vertical scroll bar on
    Auto.
  - **Focus:** on `Loaded`, then a low-priority dispatch (after `Show` has brought the window forward). It focuses
    once, and only if `Win32.GetForegroundWindow() == _window.Hwnd`.
- **`DictationTips.Make(bool columns = false)`**
  - With the default, the rows are the same three `CardRow`s as before.
  - With `columns: true`: a `Grid` of star / 1 px / star / 1 px / star. Each column is the regular Fluent glyph at
    `IconSize.Large` in `Brand.InkBrush`, then `Headline` and `Caption` secondary wrapping, with `Space.L` padding.
    Dividers use `DividerStrokeColorDefaultBrush`, inset `Space.L`.
- **`FiguresCard`**
  - `Headline` secondary title, `Display` value, `Caption` basis.
  - The caret rule is a `Border` of 24 × 3, radius 1.5, in `Brand.CaretBrush`, `Space.S` below the value.
  - 20 px hero padding, then `Title2` / `Body` / `Caption` cells with `Space.L` padding.
- **`SectionCard(title, help, content, trailing)`** (new; replaces `TitledCard`): a `Card.Make(large)` whose first grid
  row is a `TitleLine(Headline)` (heading level 2) and the trailing element, padded `Space.L` / `Space.S`. The content
  is in a star row, and the card stretches to the row's height.
- **`Recent()`**
  - Built with `SectionCard`, with a trailing `HyperlinkButton` whose text and chevron are explicitly `Ui.Secondary`.
    The accent-coloured link text (blue before WO-03, near-white ink after) is gone.
  - Rows use `Body` / `Caption`, with `IconSize.Small` copy glyphs that are hover-only, as macOS already was.
- **`SpendLine`**: `UsageFormat.Spend` in `Title2`, right-aligned; label `Body` secondary; split `Caption` tertiary
  with `Spend`.
- **`LimitBar`**: the bar is `Brand.InkBrush` below the warning share (was `Tint.Accent`); the caption is `Caption`.
- **`IconTile`**: the signature is unchanged. The default `size` is now written `IconSize.Large`, the same value 20.
  The colour default is unchanged (the WO allows `Brand.ink` but doesn't require it; its only caller passes a colour).
- **`ActivityHeatmap`**
  - `MetricsFor(width)` gives `(Weeks, Cell)` with the same formula. Squares are `GridLength(cell)` with radius
    `cell / 4`. It re-renders when the metrics change.
  - `LabelWidth` is `Space.XXL`. Labels and the legend are `TextRole.Caption` (12 px, was 9.5 / 10). The legend is
    `AccessibilityView.Raw`.
  - The bubble uses Caption medium, `Radius.Overlay` and token padding.
  - It re-renders on `ActualThemeChanged`.
  - `Shade`: level 0 is `TextFillColorPrimaryBrush`'s colour at 7 %; levels 1–4 are `Brand.VoiceFillBrush`'s colour at
    0.30 / 0.50 / 0.75 / 1.0. New brushes are made, so the shared theme brush is never faded in place.

### `docs/DESIGN.md`

- The **Home** bullet in §UI is rewritten for the first run (the Try-it card, its focus rule, the columns) and for the
  in-use hierarchy (text styles, the caret rule, titles inside cards, spend in cents, the ink limit bar, spacing).
- The **Heatmap** bullet in §Home page and usage accounting: "the accent colour" becomes "amber (the voice colour:
  `voiceFill` at 30, 50, 75 and 100 %)", plus the fill formula and caption labels. Its last sentence, which still
  described the old "four figures in a strip", now describes the one card and the inset titles.

### `i18n/strings.json` (appended) and `TranslationsJSON.swift` (regenerated by `check.py`)

| Key | de | zh (in code) |
|---|---|---|
| Try it here | Hier ausprobieren | 在这里试试 |
| Nothing here is saved | Hier wird nichts gespeichert | 这里的内容不会保存 |
| Click here, hold {0} and say something | Hier klicken, {0} gedrückt halten und etwas sagen | 点这里，按住 {0} 说一句话 |

ja, ko, es, pt, ru and fr are all filled in.

## Token mapping decisions that weren't obvious

| Where | Old | Now | Why |
|---|---|---|---|
| Heatmap level 0 (Windows) | `Tint.Gray` at 0.18 | `TextFillColorPrimaryBrush` colour at 0.07 | The spec says "the `ControlFillColorSecondaryBrush` equivalent". But that brush is `#F9F9F9` at 50 % in Light, invisible on a white card. Primary text at 7 % is the exact equivalent of macOS's `Color.primary.opacity(0.07)` in both themes. |
| Heatmap label column | 30 | `Space.xxl` (32) | A token, and 2 pt more room for "周三" at 11 pt / 12 px. |
| Heatmap month row | 14 | `Space.l` (16) | Fits an 11 pt / 12 px caption line. |
| Heatmap square radius | 2.5 | `cell / 4` | It scales with the square (11 → 2.75, 14 → 3.5). There is no radius token that small. |
| Hero padding | 18 / 16 / 14 (mac), 20 / 16 / 12 (win) | `Space.l + Space.xs` = 20 all round | As specified ("`Space.l` + 4"). |
| Caret rule | — | `Space.xl` × 3, `Capsule` / radius 1.5 | 24 is `Space.xl`; 3 has no token and is the spec's literal. |
| Stat cell inner spacing | 3 / 1 | 2 | There is no token below `xs` (4). 2 keeps value, label and caption reading as one block. |
| Recent row vertical padding | 10 / 11–12 | `Space.s + 2` | Between `s` and `m`: 12 made five rows about 10 pt taller for no gain. |
| Try-it field radius | — | `Radius.control` (6 pt mac); the TextBox's own on Windows | A concentric radius (14 − 16) is negative. The control radius matches a text field. |
| Try-it placeholder inset (mac) | — | `Space.s + 5` | 5 is `NSTextView`'s line-fragment padding, not a design value; it puts the hint where typing starts. |
| Copy glyph column | 14 | `IconSize.regular` (13) | The nearest token that holds an `IconSize.small` glyph. |
| Bubble | 11 pt medium, radius 6 | caption + `.medium` / `FontWeights.Medium`, `Radius.control` (mac) / `Radius.Overlay` (win) | `StatusPill`'s "weight variant of caption" pattern. Windows tooltips use the overlay radius. |
| Spend label | 12 / 12.5 secondary | `body` secondary | The work order says `body` secondary. The 13 pt / 14 px label sits on the `title2` baseline. |
| `LimitBar` (shared with the panel) | accent | ink | The work order says so. The menu-bar panel and tray flyout pick it up as well, which is the same rule. |
| `NoticeBar` severity | `Tint.Orange` | `Tint.Orange` (unchanged) | It already maps to `InfoBarSeverity.Warning`. There is no other warning constant. |

## Acceptance criteria

1. **First run (`*/en-light/settings-en-home.png`): met in code, CI must confirm.**
   - The headline uses WO-03's solid `KeyCaps` (large).
   - Exactly one setup issue in the light scenario gives one banner. The sidebar dot is WO-03's.
   - The Try-it card's text box is 120 tall, with the placeholder showing while it's empty.
   - The tip columns sit side by side.
   - Emptiness, estimated from the layout:
     - macOS at 960 × 660: content ends near y ≈ 520, so about 21 % is empty.
     - Windows at about 944 × 651: content ends near y ≈ 530, so about 19 % is empty.
     - Both are under 30 %. Please measure from the PNG.
2. **In use (`*/en-dark/settings-en-home.png`): met in code, CI must confirm.**
   - No warning: the scenario is configured.
   - The 40 pt / px `display` figure, with a 24 × 3 crimson capsule under it.
   - The three stats.
   - Activity, Spend and Recent titles are inside their cards.
   - Heatmap levels 1–4 are `voiceFill` amber, and no element on Home uses the accent or `Tint.Accent` any more. The
     Windows "History ›" link is now secondary text instead of accent text.
   - **Last column:** by the formula, the slack after the last week is at most 13 pt / px from the card's inner
     (16-padded) edge, which is under 16.
   - "This month" uses `UsageFormat.spend`, so it shows **$0.18** for $0.175. The shared cases include 0.175 → $0.18.
   - **Note on the data:** the WO-01 `en-dark` renders hold Today $0.0082, This month $0.019 and All time $3.29, not
     $0.175. With this change they should read **$0.01 / $0.02 / $3.29**: cents, not three or four decimals. The check
     to make is "two decimals everywhere"; the literal $0.18 only applies if the scenario's month total is 0.175.
   - Recent's title is inside its card.
3. **zh and de: not verifiable here.** The places at risk were checked by reasoning:
   - Every single-line label has `lineLimit(1)` plus `minimumScaleFactor` (mac) or `CharacterEllipsis` (win).
   - The tip columns and the Try-it header have room.
   - The weekday column is 32.

   Please look at `de-light` (the longest tips subtitles) and `zh-dark` (weekday labels).
4. **Tests: met locally. CI green is CI's to say.**
   - `test_design_tokens.py` passes with both Home files strict.
   - `dotnet test` and `i18n/check.py` pass.
   - The full run of `scripts/ci` passes.
5. **The report lists the mappings:** the table above.

## Test results (Linux, this branch)

- `dotnet test windows/tests/TypelessCore.Tests --nologo`: **Passed 535, Skipped 6, Failed 0** (541).
- `python3 i18n/check.py`: **673 strings, 7 languages, 0 problems** (670 + 3).
- `cd scripts/ci && python3 -m unittest discover -p 'test_*.py'`: **53 tests OK**.
- `python3 scripts/ci/test_design_tokens.py`: **13 tests OK**. `HomePage.swift` and `HomePage.cs` are strict; neither
  has a `token-exempt` line.
- The SHA-256 of `Prompts.swift` / `Prompts.cs` is unchanged; neither file was touched.
- **WinUI type check.** I compiled every `.cs` in `windows/src/OpenTypeless` against the Windows App SDK 1.8 reference
  assemblies. I used the WO-03 Worker's scratch project, re-pointed at this worktree, with `EnableWindowsTargeting`
  and the XAML-generated fields stubbed. Result: **0 C# errors**, and `Check.dll` contains the new code. Only the
  Windows-only MakePri step failed, as before.
- **Swift: not compiled here** (no macOS toolchain). I checked every API by hand: `onGeometryChange(for:of:action:)`
  (already used in `HUD.swift`), `@Environment(\.controlActiveState)`, `onChange(of:)` with a zero-argument closure
  (macOS 14+), `@FocusState`, `TextEditor` + `scrollContentBackground`, multiple trailing closures for
  `SectionCard(title:) { … } content: { … }`, and the Swift 5 language mode.

## Snapshots the Judge should compare

The WO-01 run in `scratchpad/wo01/snapshots-*` against the new run, same paths.

| # | PNG | Must show |
|---|---|---|
| H1 | `snapshots-{macos-arm64,macos-x64,windows-x64}/en-light/settings-en-home.png` | Headline with a solid key, **one** neutral/yellow warning banner, the "Try it here" card (title left, "Nothing here is saved" right) with a ≥ 100 pt box showing "Click here, hold Fn and say something" (Windows: the hotkey's name), three tip columns with ink outline icons and hairline dividers, the caption note; empty space below the last content < 30 % of the height. |
| H2 | `…/en-dark/settings-en-home.png` | No banner; "Time saved" headline grey + **?**, 40 pt figure, **crimson 24 × 3 rule** under it; three stats; Activity / Spend / Recent with titles inside their cards; heatmap squares **amber** (no system-blue pixel: B > 200, R < 80, 90 < G < 150); the heatmap's last column ≤ 16 from the card's inner right edge; Spend in cents everywhere (with the WO-01 data: **$0.01 / $0.02 / $3.29**, was $0.0082 / $0.019); "History ›" grey, not blue or near-white accent text. |
| H3 | `…/de-light/settings-de-home.png`, `…/zh-light/settings-zh-home.png` | Tip columns wrap cleanly ("Halte das Tastenkürzel beim Sprechen; …"), Try-it header unclipped. |
| H4 | `…/de-dark`, `…/zh-dark` `settings-*-home.png` | Weekday labels (周一/周三/周五, Mo/Mi/Fr) inside their column; Spend labels and `title2` amounts on one line; nothing clipped. |
| H5 | `snapshots-macos-arm64/en-light-live/settings-en-home.png` | The same as H1 with real glass. If the window was key, the box shows the 2 pt ink focus ring and the caret. |
| H6 | `…/*/popover-*.png` (Windows and macOS, en-dark with a limit set, if any) | `LimitBar` in ink (shared helper), not blue. |
| H7 | `…/*/onboarding-*-4.png` | `DictationTips()` unchanged: three **rows**. |

## Risks

- **Swift compile:** this is the main risk. The likeliest spots:
  - the `SectionCard` overload resolution with two trailing closures;
  - the nested `Metrics` struct;
  - `onGeometryChange`'s closure types.

  Each follows an existing pattern in the codebase.
- **Off-screen focus (mac):** the snapshot sets `controlActiveState = .key`, so the box asks for focus. Off-screen
  `NSTextView`s may or may not accept it. Either way the placeholder shows; only the ring differs.
- **Windows snapshot focus:** if the harness's window is in front, the TextBox is focused and shows its ink underline.
  That is still correct.
- **The first-dictation latch:** after a first dictation on an open Home, the Try-it card stays above the new figures
  until the page is left. This is intended. Without it, the words would vanish the moment they landed.
- **Heatmap height (mac)** comes from a measured width (`@State`). The first layout pass draws 4 weeks, then
  corrects. In the app that is one frame; the snapshot waits 0.4 s.
- **`LimitBar` is shared** with WO-06's panel files. I changed only the helper in my file. If WO-06 re-tints the bar
  locally, theirs wins.

## Expected score effect

| Dimension | Now | Expected |
|---|---|---|
| E2 Home | 4.5 | 7.0 |
| G1 First-run friction | 4.5 | 5.0 |
| F1 | 6.5 | 7.0, together with WO-06 (caption floor on Windows Home: 9.5 / 10 / 10.5 px gone; headings marked) |
| E1 | | +0.5 (the caret rule and the amber heatmap: the brand's two colours appear on its main page) |

## Revision 1 (review F1: the Windows Try-it box lost the focus mid-dictation)

*Worker, after `reviews/WO-05-review.md`. Only `windows/src/OpenTypeless/UI/Pages/HomePage.cs` changed; macOS is untouched.*

**Cause.** Every usage, price or history change re-ran `Render()`. It cleared the page and built a new `TextBox`, so the
focused box left the tree before the dictation's text was pasted.

**Fix.** This goes one step further than the review's detach-and-refocus. The focused box now never leaves the tree at
all.
- **One box for the page's life.** `_tryBox` is made once (`TryBox()`), and so is the card that holds it (`_tryCard`).
  `_tryText` is gone: the box itself keeps the text, caret and selection.
- **`Render()` no longer clears the page.**
  - `Draw(items)` builds the page's elements into a list, with the same content as before.
  - `Render` then removes every child of `Body` except the live Try-it card, and inserts the new elements around it in
    order.
  - The card is never removed and re-added, so a focused box keeps the focus, caret and text through a dictation's
    history and usage updates. The paste finds it.
  - `TryItCard()` returns the same card on every redraw. Only the placeholder is updated, to follow a new shortcut.
- **Theme change.** Here the card's theme brushes have to be rebuilt.
  - `ActualThemeChanged` drops `_tryCard`, and `TryItCard()` builds a new one.
  - Before that, the box is detached from its old panel (`(box.Parent as Panel).Children.Remove(box)`), which avoids
    WinUI's "already the child of another element".
  - If the box was focused (`FocusState != Unfocused`), its `SelectionStart` and `SelectionLength` are saved.
  - The box's `Loaded` handler, which fires again when it re-enters the tree, then focuses it with
    `FocusState.Programmatic` and restores the selection, clamped to the text.
- The first-appearance focus rule is unchanged: once, and only if the settings window is in front.

**Checks.**
- WinUI C# type-checked against the Windows App SDK 1.8 references: **0 errors**.
- `dotnet test`: 535 passed, 6 skipped.
- `i18n/check.py`: 673 strings, 0 problems.
- `scripts/ci`: 53 OK.
- `test_design_tokens.py`: OK.

**To verify on Windows** (not possible here):
1. Open Home on a first run and click into the box.
2. Dictate: the words land in the box. The box stays, and the figures appear under it.
3. Dictate again: the words are appended at the caret.
4. Switch the theme while it's focused: the box keeps its text and the focus.
