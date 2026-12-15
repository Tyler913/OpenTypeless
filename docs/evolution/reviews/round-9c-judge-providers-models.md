# Round 9c judge: Providers and Models (commit 58f8f2c, after WO ff2889b)

Pictures: `shots/pr-92/{macos,windows}/{en-light,en-dark,en-light-used,de-light,fr-light,zh-light}/` (settings-, bottom-,
narrow-, warning-), macOS `en-light-live`, against `shots/main/...` (2.14.1). No wide-* pictures exist for these pages.

## Scores (2.14.1 → 9b → 9c)

| Module | macOS | Windows | Verdict |
|---|---|---|---|
| Providers | 6.0 → 6.5 → **7.5** (better) | 5.5 → 6.0 → **7.0** (better) | KEEP, polish |
| Models | 5.0 → 6.0 → **7.5** (much better) | 4.5 → 5.0 → **6.5** (much better) | KEEP, polish |

**Providers.** Every 9b defect is gone. The tiles are now whole-tile buttons with a plus, names fit in de/fr/zh on both
platforms (two lines, then an ellipsis: "Alibaba Cloud Model Studio (Q…"), "Gm"/"Qw" fit their monograms, the
subtitle is whole (it wraps to two lines in narrow de/fr), the count chip sits on the "Your providers" row, and
OpenRouter says Recommended until it has a key. It reads like a calm accounts page. What keeps it under 8: the
Custom tile's blank "C" monogram looks unfinished, the Windows Recommended chip has an odd glyph, and the grid of 17
same-sized tiles is still long and flat (four olive/teal-grey monograms look muddy together).

**Models.** The model chip (design change A) landed and is the round's biggest win: each step is one control with
one right edge (macOS 634–897, Windows 611–890), the Fallbacks folds start closed with the backup and host in the
summary, Clean up with AI is a left-aligned segment on the text column, and the page is now hero + 4 rows + 5 rows +
1 row. macOS is close to System Settings quality. Windows matches the structure but its hero breaks in narrow and
long-string windows, its Voice glyph is tiny, and the German language combo is clipped.

## Round-9b must-fixes: status

1 macOS de Add wraps: **done** (plus icon). 2 Windows de/fr names cut: **done**. 3 "G…" monogram: **done** both.
4 masthead subtitle cut: **done** (chip moved, subtitle wraps). 5 "Connected" over Not set: **done** ("Your providers",
Recommended back). 6 Windows dot on the name: **done** (own column). 7 Windows pipeline ends: **partly** (A-caret
done; VoiceBars added but drawn at about half macOS' size). 8 macOS level control floats: **done**. 9 Spoken language
edge/truncation: **done on macOS; not on Windows** (de clips, see M3). 10 Windows Engine/list/Host/fold widths:
**done** where visible (segment, cloud glyph; the picker and open folds are not in the pictures). 11 Windows tab
strip: **done** (segment look). Change A: **done** for the main rows, **not** inside the folds (still
`ProviderPicker` + `ModelField`). B: **done**. C: **done**. Pipeline caption = strength + price: **done**.
Sample-sentence stutter ("~~um so~~ So I think"): **not done** (both platforms, all languages tested).

## Must-fixes (visual defects)

M1. **Windows Models: pipeline names truncate even in English.** `windows/en-light/narrow-en-models.png`:
"mai-transcri…", "gemini-3.8-fl…", "Standard · $0.8…"; de/fr narrow and de full width do the same ("gemini-3.8-f…",
"Normal · 0,825…"), while ~40 px stay empty at each end of the card. macOS shows both names whole at the same width.
Code: `windows/.../Pages/ModelsPage.cs` `Pipeline()` (~line 590): `steps` grid is `HorizontalAlignment.Center` with
Star columns capped by `PipelineNodeWidth` (200, ~line 657), so the stars collapse to a squeezed share. Fix: make
`steps` `HorizontalAlignment.Stretch`, keep the two step columns `1*` with `MaxWidth = 220` and add `MinWidth = 170`,
and give the ends' captions `MaxWidth = 72` with wrapping, so the steps get the room before the ends.

M2. **Windows Models: the Voice glyph is half size.** `windows/*/settings-en-models.png`: the amber bars are about
12 px tall next to a 24 px "A|" caret; macOS draws a 24 pt waveform. Code: `ModelsPage.cs` `Voice()` (~line 746):
`TileSize = IconSize.Hero` draws the logo's bars inside a tile with the logo's padding. Fix: set
`TileSize = IconSize.Hero * 1.8` (keep `Width/Height = IconSize.Hero`, clip off) or draw three plain rounded
rectangles 3 × {12, 22, 16} px in `Brand.VoiceBrush`, so the bars match the caret's height.

M3. **Windows Models, de: Spoken language is clipped, not even ellipsised.** `windows/de-light/bottom-de-models.png`
and `narrow-de-models.png`: "Automatisch erke|". Code: `ModelsPage.cs` ~line 310,
`new ComboBox { Width = ColumnWidth.Short }`. Fix: `MinWidth = ColumnWidth.Short` with no fixed `Width`, as macOS
now does with `.fixedSize()`.

M4. **Windows Providers: the Recommended chip's glyph is not a star.** `windows/en-light/settings-en-providers.png`
(and fr, zh): a small "two diamonds" mark; macOS shows `star.fill`. Code: `Pages/ProvidersPage.cs`
`RefreshHeader()` ~line 430, `Glyphs.Sparkle` (``). Fix: add `Glyphs.StarFill = ""`
(FavoriteStarFill) in `UI/Glyphs.cs` and use it here.

M5. **Both, Providers: the Custom tile looks empty.** `*/en-light/bottom-en-providers.png`: a white/grey tile with a
thin "C", the only unhued mark on the page. Code: macOS `Components.swift` `Monogram` / `ProvidersPage.swift`
`ProviderTile`; Windows `Components.cs` `Monogram.Make`, `ProvidersPage.cs` `Tile()`. Fix: give Custom a glyph on
the neutral hue instead of a letter (`curlybraces` / Windows `` Code), same fill strength as the others.

M6. **Both, Models: the sample sentence still stutters.** `*/bottom-*-models.png`: "~~um so~~ So I think we should,
~~uh,~~ ship it Friday." reads "so So". Code: `UiLines` sample (macOS `TypelessCore`, Windows `UiLines.cs`) and
`i18n/strings.json`. Fix: strike only the filler, keeping one "so": "~~Um,~~ So I think we should~~, uh,~~ ship it Friday."
Same in de ("~~Ähm,~~ Ich denke…") and fr; zh ("~~嗯那个~~我觉得…") is fine already.

M7. **macOS Models, narrow de/fr: the clean-up caption truncates.** `macos/de-light/narrow-de-models.png`:
"Normal · 0,825 $ /…". Code: `ModelsPage.swift` pipeline node (~line 400–500). Fix: in the node, drop the output
price when it doesn't fit (`ViewThatFits { full; "Normal · 0,825 $" }`).

## Design changes that would lift the score most

D1. **Models: the model chip inside both Fallbacks folds too (both).** The open folds still stack
Backup provider over Backup model ID (macOS `ModelsPage.swift` `sttFallbacks`/`polishBackup` ~lines 218–231 use
`ProviderPicker` + `ModelField`; Windows `ModelsPage.cs` ~lines 409/480 `_sttBackupField`/`_backupField`). Use
`ModelChip` there with the price as its row caption: one "Backup model" row, so an open fold looks like the main rows
and the last "too many controls" spot goes away. All settings stay (the picker holds provider, list and any ID).

D2. **Providers: shorter grid with a filter (both).** Seventeen equal tiles in five groups is still a long scroll.
Put the four group names as a segmented filter (All · Speech + clean-up · Clean-up · Speech · Local) above one grid
(macOS `ProvidersPage.swift` "Add a provider" section; Windows `ProvidersPage.cs` `TileGrid`), and give the
monograms the brand's real colours where known instead of three olive/grey tints (Mistral, Anthropic, Kimi,
Ollama read as one muddy family). This is what would take it to 8.

D3. **Windows Models: hero parity (M1 + M2).** Once the steps stretch and the bars match the caret, Windows Models
reaches ~7.5 with macOS.

## Settings check (2.14.1 → 9c)

- Providers: API Key, Paste, env-variable note, Base URL, Get an API key, Remove, Test, Add provider menu, Add on
  every provider (now the tile itself), all four groups, Custom (OpenAI-compatible), "No key needed" on local ones,
  the page's ? help. **All present.**
- Models: Engine, Model (provider, ID and list now in the chip's picker), Spoken language, Fallbacks (Speech),
  Clean up with AI (Off · Light · Standard · Polished), Model with its price, Host, Fallbacks (Clean-up) with
  backup model and host in its summary, Monthly spending limit. Backup provider / Backup model ID / backup price /
  backup Host are inside the closed folds: confirmed in code (macOS `ModelsPage.swift` ~218–231, `polishBackup`
  ~249; Windows `ModelsPage.cs` ~157–160, 409, 480), not visible in any picture. The model picker's "Use '…'" row is
  in code (`ModelPicker`, macOS ~769; Windows `ModelChip` ~1149), not pictured. **Nothing missing.**

## Keep or redo

- **Providers: KEEP and polish.** M4, M5, then D2.
- **Models: KEEP.** The structure is now right on both platforms; fix M1–M3 on Windows, M6 on both, and apply D1.
  No redo needed.
