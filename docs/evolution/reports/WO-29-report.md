# WO-29 report: a calmer Models page, the same settings in fewer rows

*Worker, 2026-12-12. Branch `claude/wo-29`, from `be8c6a0` (round 7's work orders on `f9dab23`). Both platforms, in
step. Neither the Swift nor the .NET toolchain is available here, so neither app was built: CI is the first build of
this work. The three local checks pass (`i18n/check.py`, `test_design_tokens.py`, the `scripts/ci` unittest suite,
94 tests).*

## What the page is now

Both platforms, same rows, same order, same labels (rows in brackets show only when the condition holds):

**Speech to text**
1. Engine: Provider / On-device (macOS segmented control as before; **Windows gains this row**, a list, where on-device
   used to be the first item of the provider's menu).
2. On-device: the speech model's row, as before. Provider:
   - **Model**: the provider's picker over the model's field and browse menu, in one row (a two-line trailing column).
     OpenRouter's price is the **caption under the model** ("As billed", "In $0.825 · Out $4.12 / 1M tokens"); where the
     price comes from ("Live from OpenRouter, updated …") joins the row's **?** after the vocabulary-hint note.
   - [Host]: OpenRouter model with several hosts, as before (read-only for speech).
   - [Price]: a row of fields, only for a provider other than OpenRouter (an entered price can't be a caption).
3. Spoken language.
4. [Provider] **Fallbacks** (folded; closed unless the backup is on). Closed summary: "No backup" or "Backup: <model>",
   then "On-device when offline" or "Offline needs the speech model" while that switch is on. Inside:
   - Backup when slow or failing (switch);
   - [on] Backup provider, Backup model ID (OpenRouter price as its caption), [non-OpenRouter] Price;
   - Use on-device recognition when offline (switch);
   - [on] Speech model (macOS: Download while missing / progress; Windows: Download / progress / Remove).

**Clean-up**
1. Clean up with AI (level).
2. [not Off] **Model** (provider over model, price caption, reasoning note + price source in the **?**), [Host] or
   [Price] as above.
3. [not Off] **Backup when slow or failing**: header row with its own switch and the chevron (folded; closed unless on).
   Closed summary: "On · <model>" / "Off". Open (whether on or off): Backup provider, Backup model ID (price caption),
   [Host] or [Price].

**Spending**: unchanged.

Off hides the clean-up's model and backup rows; their values are untouched (they were already only hidden).

Rows on screen at the default settings (OpenRouter, backups off, offline on): speech 7 → 4 (Engine, Model, Spoken
language, Fallbacks), clean-up 5 → 3 (level, Model, Backup). On Windows the speech card also loses the always-visible
"Speech model / Download" card (now inside Fallbacks, and the closed summary says "Offline needs the speech model").

## Setting → where it is now

| Setting (before) | macOS now | Windows now |
| --- | --- | --- |
| Speech: Engine (macOS) / On-device item in Provider menu (Windows) | Speech to text › Engine (unchanged) | Speech to text › **Engine** row (new; Provider / On-device list) |
| Speech: Provider | Speech to text › Model row, picker above the field | same |
| Speech: Model (field + list) | Speech to text › Model row | same |
| Speech: Price (OpenRouter "As billed") | caption under Model | same |
| Speech: Price (other providers, $/min fields) | Speech to text › Price row under Model | same |
| Speech: Host (OpenRouter, read-only) | Speech to text › Host row under Model | same |
| Speech: Spoken language | Speech to text › Spoken language | same |
| Speech: Backup speech-to-text (switch) | Fallbacks › **Backup when slow or failing** | same |
| Speech: Backup provider | Fallbacks › Backup provider (while backup on) | same |
| Speech: Backup model ID | Fallbacks › Backup model ID (while backup on) | same |
| Speech: backup Price | caption under Backup model ID (OpenRouter) / Fallbacks › Price row (others) | same |
| Speech: Use on-device recognition when offline | Fallbacks › Use on-device recognition when offline | same |
| Speech: speech model download (offline) | Fallbacks › Speech model (Download / progress) | Fallbacks › Speech model (Download / progress / Remove) |
| Speech: on-device model (engine On-device) | under Engine, as before | under Engine, as before |
| Clean-up: Clean up with AI (level) | Clean-up › Clean up with AI | same |
| Clean-up: Provider | Clean-up › Model row, picker above the field | same |
| Clean-up: Model | Clean-up › Model row | same |
| Clean-up: Host (picker) | Clean-up › Host row under Model | same |
| Clean-up: Price | caption under Model (OpenRouter) / Price row (others) | same |
| Clean-up: Backup model (switch) | Clean-up › **Backup when slow or failing** header (switch + chevron) | same |
| Clean-up: Backup provider | inside Backup when slow or failing | same |
| Clean-up: Backup model ID | inside Backup when slow or failing | same |
| Clean-up: backup Host | inside Backup when slow or failing | same |
| Clean-up: backup Price | caption under Backup model ID / Price row inside the group | same |
| Spending: Monthly spending limit, Limit | Spending (unchanged) | same |
| Setup banners (missing key) | under their card, as before | same |

Nothing removed. Every help text kept (the old "Asked too when a request is slow or fails" subtitle is dropped because
the new title says it; its "?" text is unchanged).

## Groups

- **macOS** (`SettingsPages.swift`): `FoldRow`, a `CardRow` whose trailing is the group's own control (if any) and a
  plain button with `chevron.right` turned 90° when open (label = the group's title, value Expanded/Collapsed, tooltip
  Expand/Collapse). The rows follow in the same form section, set 16 pt in (`Space.l`). A plain header row rather than
  `DisclosureGroup`: inside the grouped form a disclosure's content is one row with no separators (see `LinksSection`),
  and the header has to be a `CardRow` so landing finds it by title.
  State: `@State sttFallbacksOpen / polishBackupOpen: Bool?`, nil follows the backup's switch; turning a backup on sets
  it open.
- **Windows** (`Pages/ModelsPage.cs`): `FoldGroup`, one card (as a SettingsExpander): the header `CardRow` with
  `[switch] + chevron button` (`Glyphs.ChevronRight` turned by a `RotateTransform`), then the rows in a `StackPanel`
  set 36 in, a hairline above each that follows the row's visibility. Opening and closing changes visibility in place
  (no re-render, so focus stays). Not the WinUI `Expander`: its header can't be a `CardRow`, which landing looks for by
  title, and a switch inside its header toggle button is less sure. State: `bool? _sttFallbacksOpen / _polishBackupOpen`,
  same rule.
- `HostPicker.AddTo(FoldGroup)` added beside `AddTo(SectionBody)`; `PriceEditor` gains `ModelRow` + `ModelHelp` so an
  OpenRouter price becomes the model row's caption and "?".

## Search and landing

- Index (`SettingsIndex.swift` / `.cs`, same entries): Engine is `both`; the two Provider rows are gone (that row no
  longer exists) and their words ("provider", "stt provider" / "llm provider", 服务商) are keywords of the Model rows,
  so "provider" still lands on the row holding the picker; "Backup speech-to-text" and "Backup model" are now "Backup
  when slow or failing" (old names kept as keywords); **Fallbacks** added as a row of Speech to text.
- `testdata/settings-search-cases.json`: the two engine cases become one on both platforms; a "fallbacks" case added.
- Landing on a row inside a closed group opens it first: macOS `ModelsPage.openForLanding()` on appear and on each new
  landing (the scroll comes 0.15 s later, so the rows exist). Windows: a new `protected virtual bool
  RevealForLanding(section, row)` in `PageBase` (**`UI/SettingsPage.cs`, outside the files I own: 11 lines**), called at
  the start of `LandNow`; `ModelsPage` overrides it and, when it opened a group, the landing runs again at low priority.
- Rows shown only while a switch is on (Backup provider while the speech backup is off; Price for OpenRouter) still land
  on their section, as before.

## Strings

12 new keys with seven translations (Fallbacks, Backup when slow or failing, the Fallbacks help, Backup: {0}, No backup,
On-device when offline, Offline needs the speech model, On · {0}, Expand, Collapse, Expanded, Collapsed). Removed the
three that are no longer used (Backup model, Backup speech-to-text, Asked too when a request is slow or fails).
`TranslationsJSON.swift` regenerated. Reused: Model, Price, Host, Off, Provider, On-device, Engine, and every help.

## DESIGN.md

New UI bullet **Models** (WO-29) before Window sizes; the offline section's path now reads Models → Speech to text →
Fallbacks → Use on-device recognition when offline.

## CI risks (unbuilt code)

- Swift: `FoldRow` (generic `@ViewBuilder` trailing, `@Binding` toggled in a button), `ProviderAndModel`, `PriceText`;
  `@ObservedObject var prices = PriceStore.shared` added to `ModelsPage` (internal, so the memberwise init stays usable
  from `SettingsWindow.swift`); `.onChange(of: navigation.landing?.serial)` (Int?); `Group { … }.padding(.leading,
  Space.l)` on rows inside the form section.
- C#: `RotateTransform` on a `FontIcon`, `new Windows.Foundation.Point(0.5, 0.5)`, `Microsoft.UI.Colors.Transparent`,
  `AutomationProperties.SetHelpText`, collection-expression `string[]` properties, `Dictionary.Remove(key, out value)`.
- Look: the two-line Model row at the narrow size (`narrow-en-models`), and whether the 16 pt / 36 indent reads as
  nested in the pictures. The Models pictures show the groups closed (their default), so the rows inside them are only
  in the `bottom-*` pictures if a backup is on there.

## Not done

- No snapshot of an open group was added (the snapshot runner isn't in my files); a landing on a row inside a group is
  only exercised by hand.
