# WO-48 report: Providers and Models (round 9b fixes)

Branch `claude/wo-48`. Review: `docs/evolution/reviews/round-9b-judge-providers-models.md`. No Swift or .NET
toolchain here: CI is the first build. `i18n/check.py`, `test_design_tokens.py` and the `scripts/ci` unit tests pass.

## What changed

### Providers (both platforms, same structure)

- **Design change B, must-fixes 1–2.** Each tile for a provider not set up yet is now one Add button: the mark at 28,
  the name in full on up to two lines, and a plus at the end in place of the word "Add" (macOS `plus.circle`, filled
  while the pointer is over it; Windows `Glyphs.Add` in ink). Accessible name and tooltip: "Add DeepSeek". macOS
  wraps the card in a `.plain` button. Windows draws the button as a card (card fill, stroke and corners, the
  button's own hover and press), and `TileGrid` stretches the tiles in a row to one height.
- **Must-fix 4.** The "N connected" chip has left the masthead. Only Add provider stays there, so the subtitle line
  has its room back. The chip now sits at the right end of the section title row.
- **Must-fix 5.** The section is renamed "Your providers" (new string). OpenRouter shows **Recommended** while it has
  no key and the user hasn't added it. It used to check `isSetUp`, which is always true while a step uses
  OpenRouter, so the chip never showed. A provider the user added that still has no key shows **Not set**. The
  SettingsIndex has no entry for this section, so no index or search-case changes were needed.
- **Must-fix 3 (`Monogram` only).** Two letters are drawn at 0.46 of the tile (one letter stays at 0.62).
  - macOS adds `.lineLimit(1).minimumScaleFactor(0.6)`, so "Gm" no longer shows as "G…".
  - Windows counts text elements (`StringInfo`) and sets `MaxLines = 1`.

### Models

- **Design change A (both).** `ModelChip` replaces the provider pop-up over the model-ID field and its list button,
  in the Speech to text and Clean-up rows.
  - **The chip:** one control in the wide column. It shows the provider's mark, the model's short name and the
    provider's name under it, on the pipeline nodes' tile. Its tooltip gives the provider and the full ID.
  - **What it opens** (a popover on macOS, a Flyout on Windows):
    - the provider pop-up/drop-down (the same `ProviderPicker`, configured providers first);
    - a field that searches the provider's models or takes any model ID;
    - the model list, filtered as you type, with the current model ticked or selected;
    - a last row, "Use “…”", which takes the typed text as it is. Enter or Return does the same.
  - **Everything stays reachable:** the provider, any free-typed ID and the list.
  - **Picking a provider:** on macOS the popover stays open and loads the new provider's models. On Windows the page
    re-renders, and the chip reopens its picker as it loads into the new row (`_reopen`).
  - **Row titles** are unchanged ("Model"), so search and landing still work.
  - **Backup rows** keep their own rows and controls: Backup provider, then Backup model ID with its list.
- **Design change C (both).** Both Fallbacks folds start closed. They used to open whenever the backup was on. They
  open from the chevron, from turning the backup on inside them, or from a search landing on a row inside.
  - Clean-up's summary now names the backup's host: "Backup: deepseek-v4.1-flash · Automatic host", or "Host: …"
    when one is picked.
  - Both summaries use the model's short name.
  - On Windows, picking a host refreshes the summary (`HostPicker.Changed`).
- **Smaller (both).** The pipeline's Clean-up line is now the strength plus the price in and out per 1M tokens, when
  it is known: OpenRouter's catalog price, or the custom price for other providers. The provider's name is gone
  from that line. VoiceOver and Narrator still say the provider, through the new `provider` parameter on the
  pipeline node.
- **macOS.**
  - **Must-fix 8:** the strength segmented control uses `.fixedSize()` and leading alignment, so it sits on the text
    column with the sample under it.
  - **Must-fix 9:** Spoken language uses `.fixedSize()` instead of the fixed 160 frame.
  - `ProviderPicker` gains `wide: Bool = true`. Pass `false` for its own width inside the chip's picker.
- **Windows.**
  - **Must-fix 6:** the warning dot has its own Auto column, so it no longer sits on the model name.
  - **Must-fix 7:**
    - Voice is now the shared `VoiceBars` in amber. Its caret is transparent, and the bars are moved over so they
      are centred.
    - Your cursor is now a crimson "A" plus the logo's caret capsule.
  - **Must-fix 10:**
    - Engine is a two-segment `SegmentedChoice` instead of a ComboBox.
    - The backup model's list button is icon-only (a `Button` with a Flyout, no chevron) with a tooltip.
    - Host uses `Glyphs.Cloud` instead of `Glyphs.Server`.
    - The fold's provider drop-down, model field and host drop-down share one width through
      `ColumnWidth.FollowRow`: 280, down to 210 in a narrow row, so the column has one left edge.
  - **Must-fix 11:** Clean up with AI is a four-segment `SegmentedChoice`, not a SelectorBar.
    - **Look:** the segments sit on the neutral tile, and the chosen one is raised on the card fill and stroke.
    - **Narrator:** it hears "Selected" as the chosen segment's item status.

## New strings (appended to strings.json)

"Your providers", "Automatic host", "Host: {0}", "Choose the provider and the model", "Search or type a model ID",
"Use “{0}”", "Model: {0}, {1}" (Windows accessible name), "Selected" (Windows segment status).
`TranslationsJSON.swift` is regenerated.

## Build risks (symbols to watch in CI)

- **macOS**
  - `Card { … }` inside a `Button` label (ProviderTile).
  - `.accessibilityAddTraits(checked ? AccessibilityTraits.isSelected : AccessibilityTraits())`.
  - `ScrollView`/`LazyVStack` inside `.popover`.
  - `ProviderPicker.body` uses `if`/`else` over `picker.wideColumn()` and `picker.fixedSize()`.
  - `PipelineNode` has a new defaulted `provider` property.
  - `PipelineCard` has a new `@ObservedObject var prices = PriceStore.shared`.
- **Windows**
  - `ModelChip` uses `Flyout.IsOpen`, `Flyout.Opened`, `ShowAt(_button)` on Loaded, `ListView.ItemClick` with
    string items, and `TextBox.SelectAll`.
  - `ColumnWidth.FollowRow` adds and removes a local-function event handler.
  - `SegmentedChoice` uses collection expressions passed as `IReadOnlyList<string>`.
  - `price is { InputPerMillion: { } input, OutputPerMillion: { } output }` on `ModelPrice?` (a record).
  - `Body.Children[0] = Pipeline()` replaces the hero after a model is picked or prices refresh.
  - `ModelsPage.ProviderPicker`, `ShortName` and `PipelineMarkSide` are now `internal static`.

## Not done / needs someone else's file

- **The strength sample's "~~um so~~ So" stutter** is in `UiLines` (Components.swift / Components.cs) and
  strings.json, outside this order's ownership.
  - Suggested change: make `strengthSampleLight` "I think we should ship it Friday." on both platforms, with a
    matching strings.json entry.
  - The diff then strikes "um so" and ", uh," cleanly, and no capitalised "So" follows the struck words.
- **The Windows model list** is a flat filtered list, not grouped by vendor. macOS is flat too, for parity. The
  search field replaces the grouping.
- **Not checked by eye:** there is no screenshot run here. Re-shoot `settings-*-providers`, `bottom-*-providers`,
  `*-models` and `warning-*-models`, and open a model chip on both platforms.
  - The `en-light-used` scenario now shows both Fallbacks closed, which is intended.
