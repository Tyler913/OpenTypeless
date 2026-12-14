# WO-41 report: Apps, Providers and Models (round 9 WO-E, §4.7–4.9)

*Worker, 2026-12-14. Branch `claude/wo-41`, from `97ddabf` (WO-37). Both platforms in every commit. No Swift or .NET
toolchain here, so nothing was built: CI is the first build. `python3 i18n/check.py` (820 strings, 0 problems),
`python3 scripts/ci/test_design_tokens.py` (30 tests) and `(cd scripts/ci && python3 -m unittest discover -p
'test_*.py')` (102 tests, the settings-index test among them) pass on every commit. DesignSystem.\*, Components.\*,
SettingsWindow.swift, UISnapshots.\* and the HUD are untouched.*

Commits: `62e0f84` (Models), `74e646f` (Providers), `978d0b2` (Apps), then this report.

## 1. Models (§4.9 and the must-fixes)

The owner found Models cluttered. Every setting stays, in the same order, but the page has less on it:

- **Masthead** (blue, "What turns speech into text…"): `PageScaffold(masthead:)` / `MastheadSubtitle`.
- **Hero: the pipeline.** A feature card: Voice (amber waveform / Speech glyph) → Speech to text → Clean-up → Your
  cursor (crimson caret: SF `character.cursor.ibeam` on macOS, a drawn 3 × 20 capsule on Windows). The two middle steps
  are buttons on the neutral tile, at most 200 wide: the provider's mark at 28, the model's short name (the last part of
  its ID, or the provider's name) and a line (the provider; "Standard · OpenRouter" for clean-up; "On-device"; "Off").
  Clicking one lands on its section, with the landing highlight. A step whose provider has no key gets an orange dot.
- **The "has no API key yet" banners between the sections are gone.** Each provider a step uses that has no key is a
  line under the pipeline with **Add key**, which now lands on that provider's card on Providers (before, it only
  opened the page). Each provider is named once even when two steps use it.
- **One right edge.** The provider's pop-up and the model's field (field plus list button) are one control each, the
  same width (macOS: `wideColumn()`, 280 at the default width, down to 210; Windows: the provider's button stretches to
  the field's width under it, its name at the left). The Host pop-up takes the same width on macOS. Spoken language and
  (Windows) Engine are 160 (`ColumnWidth.short`).
- **One Fallbacks pattern.** Clean-up's backup is now a **Fallbacks** fold exactly like Speech to text's: shield icon,
  summary "Backup: model" / "No backup" while closed, no switch in its header; inside, "Backup when slow or failing"
  (switch, with the hedge help), then Backup provider, Backup model ID, Host and Price only while it's on.
- **Clean up with AI** is a row whose control is the four strengths across the row's second line (segmented on macOS, a
  `SelectorBar` on Windows), with a **sample** under it: the fixed `UiLines.strengthSample*` sentence, the words the
  strength drops struck through in grey (`CleanupDiff`, History's gap rule). It replaces the subtitle, which is now the
  sample's accessibility hint / help text.
- **Speech price caption "As billed" dropped** (OpenRouter speech): nothing is shown under the model there now.
- **Spending:** with a limit set, a thin bar of this month against it under the Limit row (orange once reached).

Where things live now: Speech to text (Engine, Model, Speech model, Price, Host, Spoken language, Fallbacks ▸ Backup
when slow or failing, Backup provider, Backup model ID, Price, Use on-device recognition when offline, Speech model);
Clean-up (Clean up with AI + sample, Model, Host, Price, Fallbacks ▸ Backup when slow or failing, Backup provider,
Backup model ID, Host, Price); Spending (Monthly spending limit, Limit + bar). A landing on any row inside Clean-up's
Fallbacks opens the fold (its switch row joined `polishBackupRows` / `PolishBackupRows`).

## 2. Providers (§4.8)

- **Masthead** (green) with a chip "N connected" (set up and configured) and **Add provider ▾** at its end.
- **Connected** (title over the cards): OpenRouter always first, chip **Recommended** until it's set up (its Remove is
  disabled then: nothing to remove); then every provider set up, as before. Each header is 64 tall: the provider's
  mark at 40 on its fixed hue (`ProviderMark`: OR, OA, Gq, SF, DS, Gm, An, Mi, xA, Qw, Zh, Ki, Db, Dg, EL, Ol, LM, C; a
  fixed index into `Hue.monograms` per provider, the same table on both), the name in title3, and "Used for …" with the
  key masked ("sk-or-v1-…a1b2": the prefix up to the last "-" in its first ten characters, then the last four; "••••"
  for a key under 12 characters; the key requests use, so OPENROUTER_API_KEY shows when it's set). The status chip is
  **Connected** ✓, **Not set** (orange dot / warning), or **Failing** (red, after a failed test until one passes). The
  fields and footer are as before, set in under the name.
- **Add a provider**: under each group's caption (semibold caption, the same group titles), compact tiles 56 tall, three
  to a row (two below about 564 wide), the mark at 28, the name, "No key needed" for local ones, a borderless **Add**.
  The two screens of identical Add rows become about five rows of tiles. Add moves the provider into Connected, open,
  with its key field focused.
- **Windows Base URL**: the field now reaches the edge the key's Paste does when Reset is hidden (the gaps are margins,
  not the grid's column spacing), and its mono face is SemiLight, closer to the key field.

## 3. Apps (§4.7)

- **Masthead** (violet) with Add app ▾ (as before; the empty state keeps its own card and button).
- **Hero: the app grid**: three tiles to a row (two below 512 wide), 16 apart, each 96 tall: the app's real icon at 40
  (macOS `NSWorkspace` icon; Windows the shell thumbnail, now asked at 48), or its monogram on a hue from its name, the
  name in title3 and the summary in two lines of caption. The last tile is dashed "+ Add app", the same menu as the
  masthead's.
- **Detail**: clicking a tile opens that app's settings in a card spanning the grid under its row; one app at a time;
  the open tile has an ink ring; clicking it again or Esc closes it. The card holds the same rows as before (Clean up
  with AI, Press Return/Enter after inserting, Spoken language, Layout, Clean-up preferences for this app) with the
  pickers 160 wide, then the footer (bundle ID / executable, Remove). Snapshots open the first profile, as before.
- **Recommended settings** unchanged.

## 4. Settings search

One index row added on both platforms, in the same commit as the title: Models › Clean-up › **Fallbacks**. No row title
changed. Providers' cards keep their name text (Windows) and `.id(provider.id)` (macOS), so Home's Fix and the new
Add key land on them; Clean-up's Fallbacks opens on landing.

## 5. Strings

Appended: "No key needed". Removed (now unused): "As billed", "On · {0}". The rest reuse existing keys (Connected,
Recommended, Not set, Add key, Backup: {0}, No backup, the `UiLines`).

## 6. Not done, and where it differs from the design

- No 6 pt caret from the open Apps detail card to its tile; no two-column labelled-control layout and no chip picker
  for Layout in the detail (the rows stay rows, per §4.0); no per-node price in the pipeline (the provider's name
  instead: a price for every provider isn't known); the Engine stays a segmented control in its row on macOS and a
  160 combo box on Windows; the model and provider stay stacked rather than side by side at wide widths.
- On Windows the strength control is a `SelectorBar` (underline), not a segmented control: WinUI has none built in.
- Windows' spend bar is drawn when the page renders; changing the limit updates it on the next render, not live.

## 7. Build risks (no toolchain here)

File-private / file-level helpers written instead of touching Components.\*: macOS `ColumnWidth`, `View.wideColumn()`,
`ProviderMark` (SettingsComponents.swift), `ProviderKey`, `ProviderCardMetrics`, `ProviderTile` (ProvidersPage.swift),
`PipelineCard`, `PipelineNode<Mark>`, `PipelineMetrics`, `SymbolMark`, `PipelineEnd`, `PipelineArrow`, `StrengthSample`
(ModelsPage.swift), `AppGridItem`, `AppGridMetrics`, `AppTile`, `AddAppTile` (AppsPage.swift); Windows `ColumnWidth`
(ModelsPage.cs), `ProviderMark`, `ProviderKey`, `ProvidersPage.TileGrid` (ProvidersPage.cs), `AppsPage.AppGrid`.

- macOS: `containerRelativeFrame` on a menu `Picker` (`wideColumn()`); `AttributeScopes.SwiftUIAttributes`
  foreground/strikethrough subscripts in `StrengthSample`; the generic `PipelineNode` with a `@ViewBuilder` trailing
  closure; `switch` over an enum inside a `ForEach` builder (Apps grid); `lineLimit(2, reservesSpace:)`;
  `@FocusState` + `.focused` on the key's `SecureField`; `.onExitCommand` on the Apps detail card.
- Windows: `SelectorBar` / `SelectorBarItem` (as History uses); `UIElementCollection` indexer set
  (`panel.Children[1] = …`); `Grid` subclasses that relay out in `SizeChanged`; `DoubleCollection { 4, 3 }` for the
  dashed tile; `AutomationProperties.SetItemStatus`; `HistoryPage.GapAfter` (internal static) used from Models.
