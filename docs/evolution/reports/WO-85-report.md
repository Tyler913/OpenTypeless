# WO-85 report (branch `claude/wo-85`)

*Worker, 2026-12-20. From `../work-orders/round-15.md` (WO-85) and `../reviews/round-14c-judge.md` (SF-9, and the
History row's "7 dictations · …"). A previous worker began this order and was cut off. It left two commits (the core
blocks and the shared cases) and three snapshot-tool files that weren't committed. I reviewed them, kept them, and
committed the three files as they were. The core is tested on Linux. Swift can't build here, so CI is the evidence for
macOS. For Windows, the app's C# was type-checked on Linux (see Tests). `Prompts.swift` / `Prompts.cs`, `AudioRecorder*`,
`readme_images.py` and WO-86's files (`SettingsFile`, `GeneralPage`, `FolderSync`) aren't touched. No `hud-*` code
changed.*

## What changed

**Core (`CleanupDiff.swift` / `CleanupDiff.cs`, from the earlier commits, reviewed and kept)**
- `blocks(segments)` / `Blocks(segments)` turns a comparison into blocks:
  - **Paragraphs** are split at whitespace that holds a line break, in the unchanged text.
  - A **changed** block is a changed paragraph, shown whole. A paragraph of more than 8 sentences shows only the
    sentences around its changes, and its runs of 2 or more unchanged sentences collapse.
  - A **context** block is the first sentence of the unchanged paragraph that follows a change.
  - A **collapsed** block (n paragraphs or n sentences) is a run of unchanged text, kept whole so it can open in place.
- It also returns `changes` (runs of removed or added text), `changedParagraphs`, `paragraphs` and `isLong` (more than 3
  paragraphs or more than 400 words). The pass is linear.
- `testdata/diff-blocks-cases.json` has 15 shared cases, run by both suites. They cover short text, collapsing, context,
  Chinese sentence ends, line breaks inside a change, nothing changed, the 400-word threshold, closing quotes, and "3.5"
  and "…" not ending a sentence. An "AssertWhole" check makes sure no change is ever dropped from the changed blocks.

**Core, new in this pass (both cores and both suites)**
- `changedBlocksShown = 40`, plus three helpers:
  - `shownCount(items, changedBlocks:)` gives how many blocks show while N changed blocks may.
  - `blockIndex(items, change:)` finds the block that holds change k.
  - `changedBlocks(items, through:)` counts the changed blocks up to an index.
- With these, a dictation that changed in hundreds of places shows 40 changed blocks, then "Show 23 more changes". The
  page grows only when the user asks.
- Test: `shownBlocksAreBoundedAndChangesAreFound` / `ShownBlocksAreBoundedAndChangesAreFound`.

**macOS (`HistoryPage.swift`)**
- `CleanupComparisons.Outcome.compared` now carries the `BlockList` too. Both are worked out off the main thread.
- When `isLong` (and there is at least one change), "What clean-up changed" shows `LongCleanupChanges`:
  - A header line, "12 changes in 9 of 14 paragraphs · Previous · Next". It stacks on two lines when it doesn't fit.
  - Then, in the same light box, the changed blocks. They use the same attributed marks and VoiceOver summary as the
    short view.
  - Context sentences in the secondary colour.
  - A "› 4 paragraphs unchanged" line for each collapsed run, which opens in place.
  - "Show N more changes" when the comparison is past 40 changed blocks.
- Previous / Next, and `[` / `]` anywhere in the window, move between changed blocks:
  - The keys go through a local key monitor, as the page's ⌘Z does. They are read by character, so a layout that types
    `[` with ⌥ works. A text field being edited keeps the keys.
  - The detail scrolls the block to the middle (`ScrollViewReader`) and lights it with `Brand.selection`, as a landing
    lights a row. The light fades after `Motion.feedback`.
  - Each button is disabled at its end.
- The comparison state is keyed by `.id(record.id)`, so each dictation starts fresh.
- The footer shows "7 dictations" with nothing after it until the size is known. The "· …" is gone.
- Shorter dictations take the old code path, unchanged.

**Windows (`HistoryPage.cs`)**
- The same view, built by `LongChangesView`. `ChangesView`'s text is now `ChangesText(segments)`, so the short view
  builds the same tree as before.
- Context and collapsed lines match macOS. Previous and Next use `Sheet.Link`, with tooltips "Previous change ([)" and
  "Next change (])".
- A change is lit with `Brand.SelectionBrush` and brought into view with `StartBringIntoView` (ratio 0.5, no animation
  with Animation effects off). A `DispatcherQueueTimer` fades it after `Motion.Feedback`.
- `[` / `]` come through the page's `CharacterReceived`, so they work by character on any layout. A focused text box
  keeps them. The handler goes to the long view on screen through `ChangeStep`, which is set on Loaded and cleared on
  Unloaded, on the UI thread only.

**Strings.** There are 16 new keys, each with its 8 translations, and German uses du. The keys cover the summary
(including the 1-change, 1-paragraph and single-paragraph forms), Previous and Next with their tooltips, n paragraphs or
sentences unchanged, "Show the unchanged text" and "Show N more changes". `TranslationsJSON.swift` was regenerated.

**CI pictures (`history-long-next-en.png`, both apps, en-light-used)**
- `run_snapshots.py`: the fake long dictation (14 paragraphs of about 3,000 Chinese characters) now changes only
  paragraphs 1, 2, 6, 10 and 13. Before, it changed every paragraph, which would have hidden the collapsing.
- `check_snapshots.py` / `test_checks.py` expect the new picture right after `history-long-end`, at the size of
  `wide-*-history`. It must differ from the first screen, or the check fails with "Next didn't scroll to a change".
- To capture it, the apps go to the second changed block and keep the light on:
  - macOS: `UISnapshots.historyNext`, with one pass that only lays out and a second pass that captures.
  - Windows: `UISnapshots.HistoryNext`. It leaves History and comes back, then captures after 1.5 s.

## Tests
- `dotnet test windows/tests/TypelessCore.Tests --nologo`: 700 passed, 9 skipped, 0 failed. These include
  `DiffBlocksTests` (shared cases, timing under 200 ms on 3,000 words) and the existing CleanupDiff perf tests.
- `python3 i18n/check.py`: 967 strings, 0 problems.
- `python3 scripts/ci/test_design_tokens.py`: OK.
- `(cd scripts/ci && python3 -m unittest discover -p 'test_*.py')`: 121 tests OK.
- The Windows app's C#, type-checked on Linux: the real `OpenTypeless.csproj` with `-t:Compile` and the XAML compiler
  stubbed out, using a scratch targets file in /tmp that isn't committed. It builds with 0 errors. This caught a
  definite-assignment error in the Previous and Next buttons, which is now fixed. XAML itself and the Swift app aren't
  checked here.

## Risks
- **The macOS picture** depends on `ScrollViewReader.scrollTo` working in the off-screen hosting window. If it doesn't
  scroll, `check_snapshots` reports "Next didn't scroll to a change".
- **Previous / Next step by changed block**, not by single change. A block with three changes is one step. The header
  still counts every change.
- **Untested by hand**: the `[` / `]` keys and the timing of the light fading.
- **Unchanged parts**: the cleaned text above the comparison is still shown whole, as the order asks. Opening a
  collapsed run is permanent until the user picks another dictation.

## Expected effect
History +0.25 on both apps, as the order says.
