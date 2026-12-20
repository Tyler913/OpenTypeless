# WO-53 report: settings consistency pass (patch)

Branch `claude/wo-53`. Work order: `work-orders/round-13.md` §WO-53; evidence in `reviews/round-13a-judge.md`.
Swift and WinUI were not built here (CI builds them); the core and the scripts were tested.

## What changed, item by item

1. **Shortcut footnote under Dictation shortcut.** "A single modifier (Fn, right ⌘…) or a combination (⌥ Space, F5…)"
   (Windows: "Right Ctrl, Right Alt… / Alt + Space, F5…") moved from *How it works*' footer to *Dictation shortcut*'s,
   in the left column. `ShortcutPage.swift` `dictationSection` / `usageSection`; `Pages/ShortcutPage.cs`
   `DictationSection` / `UsageSection`.
2. **Windows' AltGr note in caption style.** The full primary-text row "Right Alt is AltGr on German or French
   layouts" (with its ⓘ) is gone. While Right Alt is the dictation key, its explanation ("On keyboard layouts such as
   German or French, Right Alt is AltGr and types characters like @ and €. If you use it for typing, pick another
   shortcut.", already translated, also used by onboarding) is a second line of the section's footer, in the footer's
   caption style. Its title string was removed from `strings.json` because nothing uses it now.
3. **Strike-throughs stop at the words.** A new display-only helper in both cores, `CleanupDiff.strikeParts` /
   `CleanupDiff.StrikeParts`, splits a removed run into its leading whitespace, the struck body and its trailing
   whitespace ("um so " → "", "um so", " "). Whitespace inside the run is still struck, and a run that is only
   whitespace is drawn plain. Used by:
   - History's Changes view (macOS `CleanupComparisons.attributed`; Windows `HistoryPage.ChangesView` through the new
     `HistoryPage.AddStruck`)
   - the strength samples on Style and Models (macOS `StrengthText.attributed`; Windows `StrengthText.Sample`)
   - onboarding's before/after card (macOS `BeforeAfterCard.runs`; Windows `BeforeAfter`), where the spaces get step 0
     so the animation never strikes them.

   `CleanupDiff.diff`'s output is unchanged: no existing function was touched, and `testdata/cleanup-diff-cases.json`
   passes. `gapAfter` / `GapAfter` (the plain space after a run that touches the next word) still look at the whole
   segment, so they behave as before. Windows' highlighter offsets don't move, because the split runs have the same
   characters.
4. **Providers' Base URL is no longer clipped mid-glyph.** When the field isn't focused and isn't empty, a face over it
   shows the address in one line, cut with an ellipsis: in the middle on macOS (`.truncationMode(.middle)`), at the end
   on Windows (`TextTrimming.CharacterEllipsis`; WinUI has no middle ellipsis). The field's own text is clear
   meanwhile. On Windows that includes its pointer-over colour, through the control-level `TextControlForegroundPointerOver`
   resource. The text comes back when the field gets the focus. The face lets clicks through and is hidden from
   VoiceOver and Narrator, which read the field. The full address is in the tooltip. Files: `ProvidersPage.swift`
   `addressRow` (new `@FocusState addressFocused`); `Pages/ProvidersPage.cs` `AddressFace`. `FieldEnd` now takes a
   `FrameworkElement`, and the Reset column-span logic goes to the new `_urlCell`.
5. **Strings.**
   - One hyphenation everywhere: "Speech-to-text" → "Speech to text" (onboarding), "Speech to text and clean-up",
     "Speech to text only", "Add API keys. Speech to text and clean-up can use different providers.", "Used for
     speech to text (and clean-up)", "Can do speech to text and clean-up".
   - Sentence case: "Add snippet", "Transcribe file…", "Transcribe files" (the sheet's title), "New note" (and the
     untitled note's name), "Copy note" and "Delete note" (Scratchpad's toolbar, so it reads as one with New note),
     "Learn now".

   Each renamed key keeps its seven translations. "Speech-to-text" and its "Speech to text" twin had the same
   translations, so they merged into one key.

   Left on purpose:
   - the Diagnostics report's line `"Speech-to-text: …"`, which isn't localised and is pinned by
     `testdata/diagnostics-cases.json`
   - hyphenated compound adjectives inside sentences ("Speech-to-text models that take them…", "the speech-to-text
     provider ({0})")
   - macOS main-menu items ("Close Window", "Select All"), which follow the menu bar's title case
   - proper names ("Open Scratchpad", "Allow Accessibility", "Keyboard Settings")

   `grep -n '"Speech-to-text' macos windows` now finds only the Diagnostics line on each side.

   **Export:** macOS Style's Export menu now draws its chevron through the sheet's pop-up look
   (`.menuStyle(.button)` + `SheetButtonStyle(popUp: true)` + `.menuIndicator(.hidden)`). In the pictures the system
   indicator was hidden by the sheet's button style, so it matches Windows' `DropDownButton` ("Export ⌄") now. Import
   keeps its "…" on both, because it opens a file dialog straight away.
6. **Providers.**
   - On-device's "Models" link has a trailing "›" on both (macOS a small `chevron.right`; Windows
     `Glyphs.ChevronRight` in the link's content, with its accessible name set to "Models").
   - Deepgram is the one provider the logo set doesn't have (`scripts/make_logos.py` says so). Its "Dg" monogram is
     replaced by the neutral glyph tile Custom uses, with a speech glyph: macOS `GlyphMark(symbol: "waveform")`,
     Windows `GlyphTile(Glyphs.Speech)`. The letters stay as the fallback for a provider that has neither.
7. **Models: an ⓘ on Clean-up.** "After speech to text, a language model tidies the text before it goes in:
   punctuation, fillers and false starts, and paragraphs or lists where they help, keeping your meaning. How much it
   changes is the strength below (also on Vocabulary & Style); an app can have its own on the Apps page." Translations
   are in all eight languages. `ModelsPage.swift` `cleanUpSection`; `Pages/ModelsPage.cs` (`polish` section `Help`).
8. **Apps: the bundle ID.** It already shared Remove's row, but in secondary text it read as a value of its own. It
   is now in tertiary text, a caption of that row (macOS `.foregroundStyle(.tertiary)`; Windows `Ui.Tertiary`), and
   the app row's tooltip now gives the name with its ID, "Slack (com.tinyspeck.slackmacgap)" (macOS adds the summary
   under it, as before).

## Tests

- `dotnet test windows/tests/TypelessCore.Tests`: 616 passed, 7 skipped (performance), 0 failed. This includes the new
  `CleanupDiffTests.StrikePartsLeaveTheEdgeSpacesUnstruck` and the shared cleanup-diff fixture.
- The Swift twin of the new test, `strikePartsLeaveTheEdgeSpacesUnstruck`, is in
  `macos/Tests/TypelessCoreTests/CleanupDiffTests.swift`. It needs CI to run.
- `python3 i18n/check.py`: 873 strings, 0 problems. `TranslationsJSON.swift` was regenerated.
- `python3 scripts/ci/test_design_tokens.py`: OK. `(cd scripts/ci && python3 -m unittest discover -p 'test_*.py')`: 107
  tests OK.

## Build risks (Swift and WinUI unbuilt here)

- macOS `CleanupDiff.strikeParts` builds Strings from `Substring.UnicodeScalarView` slices
  (`String(scalars[..<first])`). That initializer exists, but it is new code in the core.
- macOS Base URL face: `.foregroundStyle(atRest ? Color.clear : Sheet.primary)` must sit inside `sheetField()`'s own
  `foregroundStyle`, and it does. If a plain `TextField` ignores a clear style on some macOS version, the field and the
  face would both draw the text (cosmetic only).
- Windows Base URL face: the Normal state uses `TextBox.Foreground`, which is set to Transparent while at rest and
  cleared on focus. PointerOver relies on the control-level lightweight resource. If that resource isn't honoured,
  hovering the unfocused field would show the field's text under the face (cosmetic only).
- macOS Style's Export menu now uses `SheetButtonStyle(popUp: true)` through `.menuStyle(.button)`, as
  `SheetPopUp` already does. Its label is drawn in the pop-up's softer ink.

## Expected effect

Shortcut +0.5, Vocabulary & Style +0.5, Providers +0.5, Apps +0.25, Models +0.25 (as the work order estimates). Every
change is a patch.
