# WO-50 report: compare long dictations in "What clean-up changed"

## What was wrong
`CleanupDiff.diff` built the whole LCS table and gave up (nil → "Too long to compare") past 2,000,000 cells. A Chinese
token is one character, so a ~1,500-character dictation that clean-up touched throughout already hit it.

## What changed
- **`macos/Sources/TypelessCore/CleanupDiff.swift`, `windows/src/TypelessCore/CleanupDiff.cs`** (line-by-line twins):
  - The table code moved, unchanged but for offsets, into `table`/`Table(i0, i1, j0, j1)`.
  - New `align`/`Align`: if the part fits `tableCells`/`TableCells` (2,000,000, the old cap) or is one row, it's the
    table, exactly as before. Otherwise Hirschberg's split: a forward row (LCS of the top half against each prefix) and
    a backward row (bottom half against each suffix), split at the first column with the largest sum (strict `>`, so a
    tie goes to the smallest column, which keeps removals ahead of additions like the table's `>=` rule), recurse on
    top then bottom. Memory: two rows of `columns + 1` ints plus at most one 2M-cell table (8 MB) at a time; recursion
    depth ≈ log2(rows).
  - `maxCells`/`MaxCells` is now 400,000,000 cells: the cap past which it returns nil. Justification: release C# does
    100M cells (two 10,000-char Chinese texts, every character different) in ~0.22 s here, so 400M (two ~20,000-char
    texts that differ throughout) is ~1 s off the UI thread; past that a "diff" is a wall of changes nobody reads, and
    the check happens before any work. Shared prefix/suffix stripping still happens first; I didn't add anchor
    splitting (not needed for the speed target; it'd change outputs and add a second algorithm to keep twinned).
  - Internal overload `diff(raw:cleaned:ignoringCase:tableCells:)` / `Diff(raw, cleaned, ignoringCase, tableCells)` so
    tests can force the split path on small inputs.
- **Output at or under 2M cells is byte-for-byte what it was** (same code path; the old fixture cases all pass).
- **`testdata/cleanup-diff-cases.json`**: the old "long dictation over the cap" (`one two `×400 vs `uno dos `×400,
  ~2.56M cells) now compares, so it became "long dictation past the whole table, compared in parts" with a segment
  count + checksum; a new "over the cap" case uses ×6000 (23,999² ≈ 576M cells → nil). Two generated long Chinese cases
  (3,000 chars tidied 9 % throughout ≈ 9M cells; 2,000 chars 60 % replaced ≈ 4M cells). New fields, documented in
  `_generateComment`: `generate` (a 32-bit LCG over the file's `alphabet`), and `segmentCount` + `checksum` (FNV-1a 64
  over kind / scalars / separator) instead of `segments` so the JSON stays small. The expected values were computed by
  an independent Python re-implementation (not the C# code) and the C# suite matches them, so the Swift suite matching
  them means the twins agree.
- **Tests** (`windows/tests/TypelessCore.Tests/CleanupDiffTests.cs`, `macos/Tests/TypelessCoreTests/CleanupDiffTests.swift`):
  shared-case runners handle `generate`/`checksum`; new `PartsKeepAsMuchAsTheWholeTable` (300 random texts of words,
  spaces, newlines, Chinese, punctuation; split with tables of 0/1/7/40 cells keeps as many tokens as the whole table,
  and the keep-the-texts/tidy properties hold; the default path equals the whole table); `LongDictationsAreComparedUpToTheCap`
  updated (×400 compares, 800/800 words; ×6000 nil); C#-only `TenThousandCharactersCompareQuickly` (10k×10k different
  throughout, < 5 s; ~0.7 s in a debug build here). Perf suites (opt-in): "1,500 words 10 % throughout" now expects a
  comparison (150/150), plus a 10,000-character case with a 1,000 ms budget.
- **History pages**: unchanged behaviour. macOS still runs `CleanupComparisons.compare` in `Task.detached`, Windows in
  `Task.Run` (snapshots compare inline); both still show "Too long to compare" for a nil result. Only comments updated.
- **`docs/DESIGN.md`** Clean-up "Cap" bullet rewritten.

## Test results (this container)
- `dotnet test windows/tests/TypelessCore.Tests --nologo`: 613 passed, 7 skipped (perf), 0 failed.
- With `OPENTYPELESS_PERF=1`, Release: 1,500 words/10 % throughout 23 ms (budget 150), 700 words 5.8 ms,
  10,000 Chinese chars different throughout 223 ms (budget 1,000).
- `python3 i18n/check.py`: 871 strings, 0 problems (no new strings).
- `(cd scripts/ci && python3 -m unittest discover -p 'test_*.py')`: 106 tests OK.

## Risks / what CI must confirm (Swift wasn't compiled here)
- Swift compile of `CleanupDiff.swift`: recursive `private static func align(... inout [Segment])`, the local
  dictionary named `table` in `diff` shadowing the static func `table` (only `align` calls it, so no clash), Int32 rows.
- Swift tests: `Generator` decoding (UInt32 fields), nested `next()` funcs capturing a local `var state`, FNV with
  `&*`, `tableCells: .max`. `sharedCases` must match the C# checksums (if Swift tokenises or splits differently, the
  checksum cases fail and say so).
- Swift debug-build time of the shared cases (two Hirschberg cases of 4–9M cells): expected well under a few seconds.
- Over 2M cells the split can place an ambiguous change differently from what a (hypothetical) whole table would;
  both are optimal LCS alignments and both platforms do the same thing.
