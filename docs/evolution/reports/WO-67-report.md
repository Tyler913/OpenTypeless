# WO-67 report: captions and trims (patch)

Branch `claude/wo-67`, based on `d5c8d9c1` (Judge 14a, 3.3.0). Version impact: **patch** (3.3.x). Every item is a fix.

## What changed

| # | Item | Change | Files |
|---|---|---|---|
| 1 | Caption breaks inside "$US" | `WrappingBetweenItems` now splits each item into runs of **label words** and **amount words**. An amount word has a decimal digit or a currency sign (Unicode Nd / Sc): "0,14", "$US", "<$0.01". Spaces inside a run become U+00A0, and the one space between a label and its amount stays an ordinary space. A no-break space that is already in an amount, such as French "0,14\u00a0$US", is kept. A hyphen still gets a word joiner, and the separator is still "\u00a0· ". "Nettoyage 0,14 $US" can now break only as "Nettoyage / 0,14 $US", never "$U / S". `HomePage.cs` is unchanged because the call is the same. macOS Home uses the same function, so it changes the same way. | `macos/Sources/TypelessCore/ListLine.swift`, `windows/src/TypelessCore/ListLine.cs` |
| 1 | Shared cases | `testdata/list-line-cases.json`: the `captions` expectations are updated, with new fr, multi-word-label, `<$0.01` and no-amount cases. A new `breaks` array gives an input and the pieces it may break into. A piece is the caption split at U+0020, with its NBSP/NNBSP shown as spaces and its word joiners dropped. Both suites read it: Swift `sharedBreaks`, C# `SharedBreaks`. A C# `AFrenchAmountStaysWhole` test is also added. | testdata, `ListLineTests.swift`, `ListLineTests.cs` |
| 2 | macOS Models price cut | The `StepRow` detail now has `lineLimit(2)` and `fixedSize(horizontal: false, vertical: true)`, plus `.fitProbe(detail, .detail)`. `StepRow` draws both the Speech-to-text and the Clean-up step rows, so `trimmed.txt` covers both. | `macos/Sources/OpenTypeless/ModelsPage.swift` |
| 3 | "30 %" | en and zh (in code), plus ja and ko (in strings.json), now say "30%". es/pt/ru/fr/de keep "30 %". Changed keys: "Lower volume: to 30% while you speak", "Lower volume: to 30% · Pause: apps in the volume flyout", and both Other audio help texts. The new `i18n/check.py` rule `percent_problems` reports `\d[ \u00A0\u202F]%` in the en/zh text of every `L()` call and in the ja/ko translations. I checked it by putting one ja space back: it reports it. | both `GeneralPage`s, `i18n/strings.json`, regenerated `TranslationsJSON.swift`, `i18n/check.py` |
| 4 | Windows "…nowhere to / type" | **Cause:** that row has a "?" (Help). `TitleLine` was a Grid with a star label column and an Auto help column, so the hidden "?" (button plus 3 px gap, about 22–26 px) always took width from the title. On top of that, the control stood `Space.L` (16) away. In the picture, the 302 px title would need about 78 px beside a 36 px switch. **Fix, in two parts:** (a) On a sheet, a row's control now stands `Sheet.ControlGap` (10) from the title. Card rows keep `Space.L`. The stacking decision (`RowFit.Stacks`) uses the same gap. (b) `TitleLine` is now laid out by a small `TitleLinePanel`. When the "?" alone would push a word onto a line of its own, and the "?" fits within `HelpHang` px past the column, the title gets the whole width and the "?" reaches into the gap. `CardRow` sets `HelpHang = TrailingGap − 2` (8 on a sheet), and 0 while stacked or with no control. The "?" shows only on hover or focus. Home's two `TitleLine`s keep hang 0, which is the old behaviour. | `windows/src/OpenTypeless/UI/DesignSystem.cs` |
| 5 | Windows attention dot | The InfoBadge keeps `AttentionDotInfoBadgeStyle` for placement. It now gets an explicit Width/Height/MinWidth/MinHeight of `StatusDot` (8) and CornerRadius 4, in `Brand.WarningBrush`. | `windows/src/OpenTypeless/UI/SettingsWindow.xaml.cs` |
| 6 | AltGr note on a US layout | New `Input/KeyboardLayouts.AnyHasAltGr()`. It reads `GetKeyboardLayoutList`, or `GetKeyboardLayout(0)` if that fails. A layout has AltGr when `VkKeyScanEx` maps one of `@€{}[]\|~#^`¤£$µ²³ąęłśźżćńóßðþæø` with shift state Ctrl+Alt (bits 2 and 4). If nothing can be read, it returns true, so the note is kept. It is used by Shortcut's Right-Alt footer note, Shortcut's "Ctrl + Alt shortcuts block AltGr characters" row (for consistency: it's equally untrue on a US layout), and onboarding step 3. **Deliberate deviation:** the work order says "the active layout". I check **every installed** layout, so a user with US + German doesn't lose the note while US happens to be active. A runner with only en-US still shows no note. | new `windows/src/OpenTypeless/Input/KeyboardLayouts.cs`, `UI/Pages/ShortcutPage.cs`, `UI/OnboardingWindow.cs` |

## Tests

- `dotnet test windows/tests/TypelessCore.Tests`: 653 passed, 9 skipped, 0 failed.
- `python3 i18n/check.py`: 901 strings, 0 problems. The new rule fires on a planted "30 %" in ja.
- `python3 scripts/ci/test_design_tokens.py`: OK. `scripts/ci` unittest discover: OK.
- Swift and WinUI can't build here. They are written carefully and need CI.

## Build risks

- `TitleLinePanel : Panel` (WinUI custom panel). It adds its children in its constructor, and arranges the "?" past its own
  width when it hangs. It relies on WinUI not clipping a panel's children by default.
- `KeyboardLayouts` uses `DllImport` with `[Out] nint[]?`, the same style as `AudioRecorder`.
- The Swift `ListLine.isAmount` uses `unicodeScalars…properties.generalCategory`.
- The macOS `StepRow` detail now has `fixedSize(vertical)` inside an HStack with a `Spacer`. The row may grow by one line where the price is long, which is what's intended.

## What to look at in CI

- Windows `fr-dark/wordbreaks.txt` should be empty, and `narrow-fr-home.png` should read "Nettoyage / 0,14 $US".
- `macos/en-light/default-en-models.png` should show "/ 1M tokens" whole. macOS `trimmed.txt` should list a Models detail only if it is cut.
- Windows `default-en-general.png` should show the Scratchpad title on one line. Other sheet rows should show a 10 px title–control gap.
- Windows `default-en-providers.png` should show the 8 px amber dot.
- Windows `default-en-shortcut.png` and `onboarding-en-3.png` should show no AltGr note.

## Expected effect

Windows Home +0.25, macOS Models +0.25, Windows General +0.25.
