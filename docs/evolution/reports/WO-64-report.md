# WO-64 report: the round 13b judge's remaining should-fixes

*Worker, 2026-12-20, branch `claude/wo-64`, from `e02900ea` (3.1.0). No version bump: the orchestrator does it. This
order fixes small things and adds one snapshot, so it is a **patch** (3.1.1).*

Done: SHOULD-FIX 3, 6, 8, 11 and 12 from `reviews/round-13b-judge.md`. Skipped: 10 (HUD glass), as the order says.
Swift and WinUI can't be built here, so CI is the build.

## SF-6: macOS History search (42 ms a keystroke, 921 ms to index)

**Cause of the keystroke time: Apple's `memmem`.** Apple's Libc `memmem` comes from the old FreeBSD code. It is a
byte-by-byte loop: for each position, `cur[0] == s[0] && memcmp(...)`. It uses no `memchr` and no SIMD. .NET's
`IndexOf(string, Ordinal)` instead compares the needle's first and last characters 16 or 32 positions at a time.

I measured this with C over the same buffer the perf test builds: 10,000 seeded dictations, folded, 18.6 MB of UTF-8,
and the test's three queries (`/tmp` bench, x86-64, `-O2`):

| scan | three queries |
|---|---|
| Apple's `memmem` (copied from its source) | 14.2 ms |
| glibc `memmem` (two-way) | 3.8 ms |
| first/last byte, 16 at a time (SSE2) | 2.1 ms |

That is the same 7–9× gap as 42.2 ms vs 4.9 ms on CI. The buffer is not copied per query: `withUnsafeBytes` on the
stored array doesn't copy, and the IDs and starts are read in place. Bridging plays no part in the scan.

**Fix:** `HistorySearchIndex.find` (`macos/Sources/TypelessCore/HistorySearch.swift`) does what .NET does.
- It loads 16 bytes at `position` and 16 at `position + needle.count − 1` (`loadUnaligned` as `SIMD16<UInt8>`).
- It compares them with the needle's first and last bytes and ANDs the two masks.
- It reads the mask as two `UInt64`s rather than through `any()`.
- Only where a lane matches does it `memcmp` the whole needle.
- A scalar loop handles the tail, and `memchr` a one-byte needle.

**Cause of the index time: Foundation on every text.** `fold` ran `decomposedStringWithCompatibilityMapping` (NSString
bridging), then `lowercased()`, then a general-category lookup for each non-ASCII, non-ideograph scalar, on all 20,000
texts. The seeded texts are ASCII, CJK ideographs and full-width/CJK punctuation, and NFKD and lower case leave those
alone or (full-width ASCII) map them to ASCII.

**Fix:** `fold(_:into:)` folds those characters itself:
- ASCII: lower-cased by hand.
- U+FF01–FF5E: minus 0xFEE0.
- `isKeptAsIs`: ideographs, CJK punctuation and brackets, dashes and quotes. I checked each range with Python's
  `unicodedata`: NFKD and lower case leave them as they are, combining class 0, not Mn, not white space.
- Only runs of other characters go through Foundation, exactly as before.

The bytes are the same as before:
- Every character folded by hand is a starter, so NFKD never reorders across a run boundary.
- Swift's `lowercased()` maps one scalar at a time.
- I checked this on 200,000 random strings with a Python model of both versions.
- The new Swift test `theFastFoldMatchesFoldingTheWholeText` compares against the old algorithm on fixed samples and
  2,000 deterministic random strings.

Other changes in `HistorySearch.swift`:
- `updated` folds each text straight into the growing buffer, with the 0x1F separator between texts, rather than
  joining the texts first. The bytes are the same.
- `fold(_:into:)` deliberately calls no `reserveCapacity`. Called once per text on one growing array, it would
  reallocate every time.

**Budgets:** the keystroke budget is back to **30 ms** on both apps: `PerformanceTests.swift` and
`PerformanceTests.cs` (C# passes at 30 here with `OPENTYPELESS_PERF=1`). The macOS index budget stays at 2000 ms. I
expect it to drop to a few hundred ms, but I can't measure that without Swift.

Tests: `findsTheNeedleAtEveryPlace` (needle lengths 1–40 at every place in haystacks around the 16-byte blocks, with
decoys that share the first and last bytes) and the fold equivalence test, both in `HistorySearchTests.swift`. Windows
is unchanged apart from the budget. Its `IndexOf` is already vectorised.

## SF-3: bounded lists end partway into a row

- New shared rule `TypelessCore/ListCut` (Swift and C#), with `testdata/list-cut-cases.json` (11 cases) read by
  `ListCutTests.swift` and `ListCutTests.cs`:
  - Past its most, a list ends 55 % of the way into a row when the edge would show less than 35 % or more than 75 % of
    one.
  - It ends in the row before when too little of the edge row shows.
  - It is never taller than `maxHeight`.
  - A row taller than half the list (an open one) is cut wherever it is.
  - Seven 48-pt rows in 340 now show 6.55 rows (314.4).
- **macOS `BoundedList`:** each row, with its divider, is measured (`onGeometryChange` into `rowHeights` by ID). The
  scroll view is `ListCut.height(...)` tall when it scrolls.
- **Windows `BoundedList`:** `UpdateCut` sets the `ScrollViewer`'s `MaxHeight` from the visible holders' `ActualHeight`.
  It runs on `_rows.SizeChanged` and after each filter. Row sizes don't depend on that height, so it can't loop.
- `docs/DESIGN.md` § Bounded lists describes the rule.

No count was added to the header. Together with the fade, the cut row says there is more.

## SF-8: Windows "Before/After" on the sample's baseline

`Ui.AlignFirstBaseline(label, text)` (`UI/DesignSystem.cs`) sets the label's top margin to the difference between the two
`TextBlock`s' `BaselineOffset`s. Style's strength example (`StylePage.cs`) calls it on each `SizeChanged` of the
labels, the raw sentence and the sample, and on each new sample after a strength change. macOS already uses
`.leadingFirstTextBaseline`. Models has no labels: its sample stands alone under the row.

## SF-12: the panel's "on" tile no longer reads as focus (both apps)

The 1.5 pt (macOS) / 2 px (Windows) ink ring is gone.
- On is now the page's hue at 13 % (18 % under the pointer), the glyph filled as before, and a filled check in the hue
  at the tile's end (`checkmark.circle.fill` / `Glyphs.Completed`), hidden from VoiceOver and Narrator. They already say
  On/Off.
- The ring stays where the fill may not show: with Increase Contrast (macOS `colorSchemeContrast == .increased`) and in
  Windows high contrast (the theme's strong stroke, 2 px, as before).
- Files: `macos/Sources/OpenTypeless/MenuPopover.swift` (`PanelModeTileFace`),
  `windows/src/OpenTypeless/UI/PopoverWindow.cs` (`ModeTile`).

## SF-11: History on a long dictation is pictured (both apps)

- `scripts/ci/run_snapshots.py`:
  - `long_dictation()` builds 14 paragraphs of a Chinese meeting note: 2,915 characters cleaned up, 3,293 as heard.
    Each paragraph has fillers and a self-correction ("下周二，不对，下周一").
  - 3,293 × 2,915 is about 9.6M cells, past CleanupDiff's 2M-cell table, so the picture shows WO-50's Hirschberg path
    (where the owner used to see "Too long to compare").
  - `seed_sample_data(..., long=True)` adds it 50 h old, only for en-light-used. Every other picture still opens on the
    newest dictation.
  - That scenario gets `--history-long`.
- **Apps:** the flag captures History wide (1600 × 1000) on the longest dictation that clean-up changed:
  - `history-long-en.png`: its first screen.
  - `history-long-end-en.png`: the detail scrolled to its end, where "What clean-up changed" is open and compared at
    once, as every snapshot does.
  - The selection is pinned through `UISnapshots.historySelection` / `HistorySelection`, which `HistoryPage` reads only
    while snapshots are active.
  - macOS: `captureHistoryLong`, with `save(... scrolledToEnd:)`.
  - Windows: `CaptureHistoryLong`. It uses the `ScrollViewer` with the most to scroll, through a new `Descendants<T>`.
- `scripts/ci/check_snapshots.py`:
  - `has_history_long` and a `used` parameter on `inventory`, `expected_files` and `check` (plus `--used` on the
    command line). The two pictures follow `wide-en-history`.
  - `history_long_errors`: both must be the wide picture's size, and the end must differ from the first screen by
    `BOTTOM_DIFFERENCE`.
- `scripts/ci/test_checks.py`:
  - New: `test_history_long_is_en_light_used_only_and_must_be_scrolled` and
    `test_the_long_dictation_is_about_3000_characters_that_clean_up_changed`.
  - Updated: the en-light-used command and inventory, the contact sheets and the process checks.

## Tests

- `python3 i18n/check.py`: 873 strings, 0 problems. No new user-facing strings.
- `python3 scripts/ci/test_design_tokens.py`: OK.
- `(cd scripts/ci && python3 -m unittest discover -p 'test_*.py')`: 116 OK, including the two new snapshot tests.
- `dotnet test windows/tests/TypelessCore.Tests`: 631 passed, 9 skipped, including `ListCutTests`.
  `SearchingTenThousandDictations` passes at 30 ms with `OPENTYPELESS_PERF=1`.
- New or changed Swift tests, for CI: `ListCutTests.swift`, and in `HistorySearchTests.swift` the fold equivalence and
  `find` tests.

## Build risks (Swift and WinUI not built here)

- **Swift SIMD in `find`:** `UnsafeRawPointer.loadUnaligned(fromByteOffset:as: SIMD16<UInt8>.self)` (Swift 5.7+),
  `.==`, `.&`, and `unsafeBitCast` of a `SIMDMask<SIMD16<Int8>>` (16 bytes) to `SIMD2<UInt64>`. If the 30 ms budget
  still fails on CI, the scan isn't vectorised as expected. In that case put the budget back to 60 and look at the
  codegen; the index-time fix stands on its own.
- **`String(String.UnicodeScalarView(scalars[a..<b]))`** builds the slow runs. Both initializers are standard; I chose
  them over `String(Substring.UnicodeScalarView)`.
- **macOS `BoundedList`:** each row is now wrapped in a `VStack` with its divider. If any row relied on being a direct
  child of the outer `VStack`, it may lay out differently.
- **Windows:** `(Windows.UI.Color?)null` is fully qualified, since `PopoverWindow.cs` doesn't import `Windows.UI`. The
  local function is named `HueFill`, not `Tint`, which is a type.
- **Pictures to check in CI:**
  - Providers' add list (`*/default-en-providers.png`): a row half shown at the bottom.
  - `windows/*/crowded-en-style.png`: Before/After on the sample's baseline.
  - `*/popover-*.png`: Clean-up's tile tinted teal with a check, no dark ring.
  - The new `en-light-used/history-long-en.png` and `history-long-end-en.png` on both apps: struck-through fillers and a
    "N words changed" caption at the end, not "Too long to compare".
