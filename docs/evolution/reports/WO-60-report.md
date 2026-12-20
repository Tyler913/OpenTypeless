# WO-60 report — Corrections in the vocabulary: "heard → written"

Branch `claude/wo-60`. Version impact: minor (new feature).

## What changed

**Format.** The vocabulary is still the comma-separated string. An entry holding an arrow (`→`, `->`, `=>`, `⇒`)
with text on both sides is a correction pair, stored as `heard → written` (`TypeList -> Typeless` is normalised on
add/import). Everything else, including an arrow with an empty side, is a plain term exactly as before, so saved
vocabularies and files load unchanged.

**Core (both, twins).**
- `VocabularyEntry` (new, `macos/Sources/TypelessCore/VocabularyEntry.swift`, `windows/src/TypelessCore/VocabularyEntry.cs`):
  parse/normalise an entry, `terms` (a pair's written side, which is what goes to speech-to-text hints and the clean-up
  vocabulary), `pairs`, `replace(text, pairs) → (text, count)`.
- Replacement uses the snippet engine rather than a second matcher: `SnippetExpander.substitute(…, asWords: true)`
  (`Snippets.swift` / `Snippets.cs`; `expand` now calls it with `asWords: false`, so snippets behave as before). Matching:
  case- and width-folded (ＴｙｐｅＬｉｓｔ), whole word at a Latin edge (TypeList ≠ TypeLists / MyTypeList), a substring
  next to CJK (克劳德 in 我用克劳德写), whitespace runs/line breaks count as one space, longest heard side wins, one pass
  (no chains: alpha→beta, beta→gamma on "alpha beta" gives "beta gamma"), the written side goes in as typed (case from the
  right side), and a space is put in where Latin meets Han/kana, as the clean-up writes it ("我用 Claude 写代码。"). In
  word mode the snippet-only punctuation rules are off: "TypeList." stays "Typeless.".
- `VocabularyTransfer`: CSV export gets a third column `replaces` **only when there are pairs** (a vocabulary without
  pairs exports byte-identically to before); CSV import reads a `replaces`/`replace`/`替换` header column back into pairs
  (`;`-separated for several); text export/import writes/reads `heard → written` lines. `plan` compares and stores
  normalised entries and holds each side of a pair to `maxTermLength`. The learned `heardAs` column is still reference
  only, never imported.
- `CorrectionLearner.proposedPair(heard:term:isCommonWord:)`: whether a learned misheard form is safe to offer as a pair:
  ≥ 3 Han characters (克劳德 yes; 逻辑 / 黎明 no, they're words), or Latin words with ≥ 3 letters not all everyday words
  (TypeList yes; "type less", "git" no).

**Settings.** `vocabularyTerms` / `VocabularyTerms`, `vocabularyReplacements` / `VocabularyReplacements`;
`dictationVocabulary` uses the terms; `misheardHints` puts the user's pairs first (so the clean-up prompt's existing
"misheard" hint gets them; prompt code untouched, `Prompts.swift`/`Prompts.cs` unchanged); `learn` compares against
the terms; export carries pairs; `addReplacement(heard:term:)`.

**Session pipeline** (`SessionController.swift` `polishAndDeliver` + redo; `SessionController.cs` `PolishAndDeliver`,
`SessionController.Automation.cs` `RunRedo`): after clean-up / translation (or on the transcript when clean-up is off
or failed), before snippets: `VocabularyEntry.replace`, logged as `vocabulary: N replacement(s)`. When a clean-up result
exists, History's polished text includes the replacement (so "What clean-up changed" shows it); without one, History's
transcript stays as heard and `insertedText` records what went in. InsertionJoiner fit and the scratchpad get the
terms (written sides), not raw entries.

**UI (both).** A pair's row shows the written side with "replaces “TypeList”" under it, in WO-51's BoundedList (the add
field still filters it). Add-field placeholder "Add a term, or heard → written"; the Vocabulary help gains one sentence.
A learned-term row gets an "Always replace “x” with Y" arrow button when `proposedPair` allows it and the pair isn't
there yet. Crowded snapshot samples now end with `TypeList → Typeless`, `克劳德 → Claude` (still 60 entries), so the
pictures show pairs at the top of the list (and learned rows show the arrow where the proposal applies).

**Strings.** 3 new keys + the Vocabulary help, all 8 languages (German du); `TranslationsJSON.swift` regenerated.

## Tests
- New `testdata/vocabulary-entry-cases.json` (9 parse, 21 replace, 12 proposal cases), run by
  `VocabularyEntryTests.cs`/`.swift` and `PairProposalTests` / `proposesSharedCases`.
- `testdata/export-cases.json`: `pairTerms` (CSV + text export and round-trip), 4 import cases, 1 plan case;
  `VocabularyPairsRoundTrip` / `vocabularyPairsRoundTrip`.
- `dotnet test windows/tests/TypelessCore.Tests`: 634 passed, 9 skipped, 0 failed. `i18n/check.py`: 0 problems.
  `test_design_tokens.py` and `scripts/ci` unittests: OK.

## Not done / risks
- Swift and WinUI were not built here. Spots to watch in CI: `LearnedTermRow`'s multiple trailing closures
  (`{ forget } onReplace: { … }`); `let` inside a ViewBuilder `if`; C# `VocabularyForExport`'s pattern in a ternary.
- No separate "second field" for the written side: the arrow syntax in the one add field covers it.
- The CLI's polish command doesn't apply pairs (it never applied snippets either).
- Replacing on a translation: pairs apply to the translated text too (harmless for names; a heard form in the source
  language simply won't match).
- macOS's per-scalar folding and Windows' agree on the shared cases; they could differ on exotic case mappings, as for
  snippets.

## Expected effect
Accuracy +0.5, Vocabulary & Style +0.25, Feature completeness +0.25 (as the work order).
