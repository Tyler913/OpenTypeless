# WO-35 report: Providers and Models in the new look

*Worker, 2026-12-13. Branch `claude/wo-35`. Both platforms, in step. No Swift or .NET toolchain here, so CI is the
first build. `python3 i18n/check.py`, `python3 scripts/ci/test_design_tokens.py` and the `scripts/ci` unit tests pass.
Only the `ProvidersPage` and `ModelsPage` blocks of `SettingsPages.swift` (and their helpers) were edited; the Style
block (WO-34) was not touched.*

## Providers

| Part | Before | After (both platforms) |
| --- | --- | --- |
| Mark | Apps page monogram (`AppMonogram` / `AppProfileCard.Monogram`): radius 5, primary letter, 8 % ink | The row icon tile: 28, `Radius.tile` (7), the `tile` token, letter in headline weight and secondary ink (`ProviderMark` / `ProvidersPage.Mark`, each with its own letter helper so WO-34's Apps changes can't break it) |
| Set-up cards | macOS: one form section each; Windows: 8 apart | One group, 12 (`Space.m`) apart, under the page title |
| Card header | Ad-hoc padding (16 / 12), tertiary chevron | A settings row: inset 14 / 16, 8 vertical, at least 52 / 56; mark, name (headline), "Used for …" (caption), "Not set" pill while no key, chevron in secondary ink as the Models folds draw theirs. Windows: the button's hover fills the card's inner corners (top two while open); VoiceOver/Narrator hear Expanded/Collapsed |
| Fields | Labels caption (Windows medium), 92 / 96 column, padded from the card's edge | Labels body + secondary on one column (as wide as the wider label, at least 96), the block starting under the name (text inset 50 / 56), 12 between fields; Paste and Reset are row buttons |
| Env-variable note | macOS a hard-coded 100 pt indent; Windows 12 px text | A caption under the key's field, starting where the field starts (macOS: a `FieldRow` with an empty label column) |
| Actions | One line inside the fields block | Their own footer row after a hairline: Get an API key (or the local / custom hint, which may wrap), the test's result, Remove, Test (`rowButton()` / standard `Button`) |
| Hairlines | macOS: full width under the header | At the text inset between header, fields and footer |
| Add rows | macOS `controlSize(.small)` Add, own padding; Windows 10 px padding and 62 high (WO-32's side effect) | `CardRow` measures: inset 14 / 16, 8 vertical, 44 / 48 (52 / 56 for the local ones with their line), the regular Add button; hairlines at the text inset (Windows: one panel per section with its own `CardDivider`s at 56, since `SectionBody` can't see a hand-built row's inset) |

## Models

Every row and its order are unchanged; titles unchanged (the settings index test passes).

| Section | Row | Icon (macOS / Windows) | Change |
| --- | --- | --- | --- |
| Speech to text | Engine | `waveform.circle` / Speech | icon on macOS |
| | Speech model (on-device, only while downloading, failed or unsupported) | `arrow.down.circle` / Download | macOS: was a bare `HStack` with no row padding and no hairline; now a `CardRow` (title, state as caption, progress / Retry, the failure in its ?) with its hairline |
| | Model | `brain` / Brain | provider pop-up, model field and browse menu on **one line** (field 150–230 on macOS, 160–220 on Windows beside the provider, so the OpenRouter price caption keeps to one line) |
| | Price (non-OpenRouter) | `dollarsign.circle` / Money | icon on macOS |
| | Host (OpenRouter, several hosts) | `server.rack` / Server | icon on macOS |
| | Spoken language | `character.bubble` / Translate | icon on macOS |
| | Fallbacks (fold) | `checkmark.shield` / Shield | icon on macOS |
| Fallbacks fold | Backup when slow or failing, Backup provider, Backup model ID, Price, Use on-device recognition when offline, Speech model | none | Windows lost its icons inside folds; rows on the text inset on both (macOS padded 36 + inset = 50, was 16 + 14 = 30; Windows padded 40 + 16 = 56, was 36 → 52, the 4 px), hairlines from the text inset |
| Clean-up | Clean up with AI | `sparkles` / Sparkle (was Paragraph) | icon |
| | Model, Host, Price | as above | as above |
| | Backup when slow or failing (fold) | `repeat` / Backup | icon on macOS |
| Clean-up backup fold | Backup provider, Backup model ID, Host / Price | none | as the Fallbacks fold |
| Spending | Monthly spending limit | `dollarsign.circle` / Money | subtitle ("A reminder near and at the limit; dictation keeps working") removed: the row's ? says it in full; the key was removed from `strings.json` |
| | Limit | `chart.bar` / DataUsage | icon on macOS |

Price captions stay the row's caption (secondary); the setup banner's Add key and the speech model's Retry /
Download are row buttons now.

The Windows `FoldGroup` change also moves Shortcut's link rows from 52 to 56, onto the text inset (matching macOS).

## Every setting's place

Providers: Add provider (title), each set-up provider's card (API key + Paste, env note, Base URL + Reset, Get an API
key, Remove, Test), each group's Add rows. Models: as in the table. Search and landing: titles unchanged; macOS'
provider cards keep `.id(id.id)` for Home's Fix (`SetupIssue` scrolls by it); folds still open for a landing.

## Files

`macos/Sources/OpenTypeless/SettingsPages.swift` (Providers and Models blocks), `windows/.../Pages/ProvidersPage.cs`,
`windows/.../Pages/ModelsPage.cs`, `i18n/strings.json` (one key removed), `TranslationsJSON.swift` (regenerated),
`docs/DESIGN.md` (Providers "The page." and the Models bullet).

## Build risks

- macOS: `ProviderMark.letter` is a static func on a `private` view struct called from `body`; `HostRow` and `PriceRow`
  got a `static let symbol` next to an instance `var icon`; `OnDeviceModelRow` now switches over a private enum with
  associated values inside a `@ViewBuilder` func; `ModelField` passes `Double(page)` to `WindowLayout.fieldWidth`.
- macOS SF Symbols assumed present: `waveform.circle`, `brain`, `character.bubble`, `checkmark.shield`, `sparkles`,
  `repeat`, `server.rack`, `dollarsign.circle`, `chart.bar`, `arrow.down.circle` (a missing one draws nothing).
- Windows: `StatusPill` with a `Margin` in its initializer; `LandingHighlight.Inside` for the toggle's corners;
  `new CardDivider { Inset = CardRow.TextInsetWithIcon }` inside a plain `StackPanel`; `ModelField(speech, besideProvider)`
  readonly fields set in the constructor; `Glyphs.Sparkle` (in the font, unused until now).
- Not checked on screen: the macOS cards layout of `SecureField`/`TextField` rows outside a form, and the one-line
  model row at the minimum window width (the caption under "Model" wraps there).
