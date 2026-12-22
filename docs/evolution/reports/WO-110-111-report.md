# WO-110 and WO-111: report

*Worker, round 19, branch `claude/r19-a`. Batch A (3.16.1 alone). Each order has its own commit. No version bump, no PR.
Swift can't be built on Linux, so the macOS changes were read by hand. The CI pictures are the evidence still to come.*

## WO-110: mode rows stack when their line would be squeezed; recorder chips keep their size

**The rule (both cores)**
- `RowFit.lineMin` / `RowFit.LineMin` is 240 on both apps.
- New overload `stacks(width:lead:trailing:need:lineNeed:)` / `Stacks(width, lead, trailing, need, lineNeed)`. A row
  stacks when the room beside the control is under the title's need (as before), **or** under `min(lineNeed, lineMin)`.
  - A short line never forces a stack, because it asks only for its own width.
  - `lineNeed` 0 (no line) behaves exactly as the old rule.
- `RowFit.isIdeographic` / `IsIdeographic` went from private to internal. WO-111 reuses it.

**macOS (`DesignSystem.swift`, `RowLayout` and `CardRow`)**
- `RowLayout` has a third hidden probe, `lineProbe`, which measures the line on one line in its style (`.detail` on a
  sheet, `.caption` on a card). It also has `hasLine`, so a row without a line ignores the probe. The subviews are now
  title probe, word probe, line probe, text, control (5).
- Only a line that stands beside the control counts (`lineBeside`: the subtitle unless `detailBelow`).
- The text carries a new `VerticalAlignment.rowText` guide (its centre). `ModeRow`'s `HStack(alignment: .rowText)`
  centres the glyph on the name and line, also when the controls stack under the line.
  - This relies on `Layout`'s default `explicitAlignment` merging its subviews' guides.
  - If it doesn't, the glyph falls back to the row's centre, as in 3.16.0. Check the stacked Translate row in
    `default-*-keys.png`.
- Stacked controls go where `RowLayout` already put them: under the text, at its leading edge, `Space.s` below.
- `ShortcutChip` is `.fixedSize()`. Next to a long title, the title wraps and the chip doesn't ("Non défini" whole).

**Windows (`DesignSystem.cs` `CardRow`, `ShortcutPage.cs`)**
- `CardRow.MeasureOverride` passes `LineNeed()` to the new `RowFit.Stacks` overload. `LineNeed()` is the line's
  `TextFit.Width`, cached per text and font. It is 0 with no line, a collapsed line, or `DetailBelow`.
- Stacked controls go in grid row 1, at the text's leading edge, `Space.S` below (as before).
- New `CardRow.StackedTextCentre()` and `IsStacked`. In `ModeRow`, the row's `SizeChanged` handler calls
  `CentreGlyph`:
  - while the row is stacked, the glyph sits at the text's middle (`Top` plus a margin);
  - otherwise it is centred, as before.

**Cases**
- `testdata/row-fit-cases.json` gains `lineStacks`:
  - de, fr and en Translate and Ask rows on Windows, at the default (two-column, row ≈ 348) and minimum (one column,
    row ≈ 465) widths;
  - macOS en Translate, fr Ask and de-minimum Translate;
  - edge cases: no line, short line, exactly 240, no control, no width.
- The widths, trailing groups and line widths were **measured by eye from the 3.16.0 pictures**
  (`/tmp/j16b/t/pr-119`), to within a few points. They aren't from a probe dump.
- Both test suites read the new section (`RowFitTests.swift`, `RowFitTests.cs`).

**What to expect in the pictures (from those measurements)**
- Windows `default-{de,fr,en}-keys`: Ask, Edit selection and Translate stack. Their lines then get the whole row (2
  lines at most). Live preview and Learn my style stay side by side.
- Windows `narrow-de-keys`: Translate stacks (room ≈ 192). Ask and Edit selection stay beside (room ≈ 250).
- **macOS `default-en-keys`: Ask (room ≈ 228) and Edit selection (≈ 206) also fall under 240 and stack, not only
  Translate.** The order's acceptance expects "unchanged apart from Translate". The rule as ordered (240, the same on
  both apps) gives this. If the judge wants English untouched, lower `lineMin` to about 200, or count only rows whose
  line would wrap to 3 lines or more. That is one number in `RowFit` and the cases.
- The rule is general, not only for mode rows. Any `CardRow` on either app whose line beside a wide control would get
  under 240 now stacks. Check `layout.txt` balance and the other pages' pictures.

## WO-111: one name for a translation target

**Shared table (both cores, `Translation.swift` / `Translation.cs`)**
- New `TranslationLanguage.localizedName(in: AppLanguage = .resolved)` / `TranslationLanguages.LocalizedName([ui])`.
  It is a 9 × 9 table: each listed language in each UI language. `.system` reads as English.
  - Names are lower-case where the language writes them so inside a sentence: "anglais", "inglés", "английский".
  - German keeps nouns capitalised ("Englisch", "vereinfachtes Chinesisch").
- New `TranslationTarget.localizedName(in:)` / `LocalizedName([ui])`. A listed language, also one typed in by its name
  ("english", "日本語"), gets the table name. Any other name stays as typed.
- New `TranslationTarget.unbreakable(_:)` / `Unbreakable`. Spaces become U+00A0, and U+2060 WORD JOINER goes between two
  characters where one is CJK.
- New `chordCaption(keys:into:)` / `ChordCaption`. It writes `keys + " →\u00A0" + unbreakable(name)`, so a line can only
  break inside the keys.
- `nativeName` and `displayName` are unchanged. Picker lists and History still use them.
- `testdata/translation-name-cases.json` (new) covers:
  - all 81 names;
  - targets: code, typed English name, typed native name, another language, trimming, system;
  - unbreakable runs;
  - captions.

  It is read by the new `TranslationNameTests.swift` and `TranslationNameTests.cs`.

**Where each name now comes from**
- Links: "Translate the last dictation into …" uses `localizedName()` (macOS `LinksSection` in `ShortcutPage.swift`,
  Windows `LinksSection.cs`). fr: "… en anglais".
- Keys & modes chord:
  - macOS `translationTarget` and Windows `TranslationSection.Target` use the localised name ("→ Englisch").
  - "Other…" with a typed name still shows the typed name.
- Translate into pop-up:
  - The list keeps the native names.
  - The closed value is the localised name with its first letter capitalised, because it stands alone ("Anglais",
    "Englisch"). That capital is my reading of the order: drop it if the judge wants the bare "anglais".
  - On Windows the `ComboBox` became a `DropDownButton` with a `MenuFlyout` of `ToggleMenuFlyoutItem`s (native names,
    the current one checked, filled as it opens). This is the app's existing sheet pop-up pattern (`ProviderPicker`).
    A `ComboBox` can't show a closed value that differs from its list item. Width 160, content left-aligned, named
    "Translate into" for Narrator.
- Panel tile (`MenuPopover.swift` `translationCaption`, `PopoverWindow.cs` `PanelCaption`): `chordCaption(...)` with the
  localised name. Each app's own `languageName` / `LanguageName` table (built with `L()`) is gone. The shared table
  replaces it.

**i18n**
- The nine keys only those panel tables used ("English", "Simplified Chinese", "Japanese", "Korean", "Spanish",
  "French", "German", "Portuguese", "Russian") were removed from `i18n/strings.json` by key, since check.py reports
  unused keys. Their names now live in the shared table. No keys were added or reordered.
- `TranslationsJSON.swift` was regenerated by `python3 i18n/check.py` (run twice; the second run reports 0 problems).

## Checks (all run locally on this branch)
- `python3 i18n/check.py`: 1048 strings, 7 languages, 0 problems.
- `python3 scripts/ci/test_design_tokens.py`: 32 tests OK.
- `scripts/ci` unittests: 132 tests OK (about 240 s).
- `dotnet test windows/tests/TypelessCore.Tests`: 747 passed, 9 skipped (performance), 0 failed. This includes the new
  `lineStacks` and `TranslationNameTests`.
- Windows `-t:Compile` build: succeeded, 0 warnings.
- Swift: not built (Linux). Read by hand.

## Not done / open
- **Home's Translate tile** (`HomePage.swift:901`, and Windows' Home) still names the target with `displayName` ("→
  English"). `HomePage` belongs to batch B, so it was left alone. It is a one-line change to `localizedName()` once B has
  merged.
- **`docs/DESIGN.md`'s line rule** is WO-113's, in batch B.
- **WO-113's `trim-allow.txt` entry** for `default-{de,fr}-keys` / `narrow-*-keys` can go once this branch has merged.
- **To check in CI pictures:**
  - the glyph's position on stacked mode rows (macOS alignment guide);
  - other pages for rows that now stack under the general line rule;
  - macOS `default-en-keys` (Ask and Edit selection stacking, see above);
  - `popover-zh-ask.png` and `popover-de.png` for the unbreakable target.
