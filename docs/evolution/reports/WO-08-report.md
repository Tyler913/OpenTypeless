# WO-08 report: "What clean-up changed" in History

*Worker, 2026-12-04. Branch `worktree-agent-ae377f112b4a3d6ba`, based on `claude/sleepy-hawking-y2phfy` at 38fa62f.*

## Summary

History now shows exactly what clean-up did to a dictation, on both platforms.

- **The core.** `CleanupDiff` in TypelessCore (Swift and C#, line for line) compares the transcript with the cleaned-up
  text token by token:
  - the tokens are whitespace runs, single CJK characters (via `WordCount.isCJKWordCharacter` / `IsCjkWordCharacter`),
    words (via `WordCount.isWordCharacter` / `IsWordCharacter`, with ' ’ - inside) and other single scalars;
  - the shared start and end are trimmed, and the middle is an LCS, capped at 2,000,000 cells.

  It returns `same` / `removed` / `added` segments, or nil when the texts are too long to compare. `summary` counts the
  words removed and added with `WordCount`.
- **The fixture.** `testdata/cleanup-diff-cases.json` has 24 cases. The C# tests and the Swift tests both read it. **I
  ran the Swift tests too**, on Linux with a Swift 6.1.2 toolchain, against the real `CleanupDiff.swift` and
  `CleanupDiffTests.swift` (details under "Test results"). That run caught a compile error in the Swift test before it
  could turn CI red.
- **History.** For a cleaned-up dictation, the "Raw transcript" disclosure becomes **What clean-up changed**, with a
  Changes / Raw transcript control:
  - macOS: a segmented `Picker`;
  - Windows: a `SelectorBar`.

  Changes shows:
  - removed text struck through in grey;
  - added or changed text on a 14 % `Brand.caret` tint;
  - the rest as it went in;
  - a caption ("Removed 4 words").

  The comparison runs off the main / UI thread and is cached per record by the page. It is hidden for translations and
  commands. The disclosure starts open in the snapshots.
- **The Windows disclosure** is now a light chevron toggle instead of a bordered `Expander`, and "Before snippets"
  uses it too.

## Changes, file by file

- **`windows/src/TypelessCore/CleanupDiff.cs`** (new):
  - `Kind`, `Segment`, `MaxCells`, `Diff`, `Summary`, `HasChanges`, and the internal `Tokens`;
  - tokens are interned to integers (all whitespace = 0), so the LCS compares ints in one flat `int[]` table.
- **`macos/Sources/TypelessCore/CleanupDiff.swift`** (new): the same code line by line.
  - Tokens are interned by their **scalar arrays** (`[[UInt32]: Int]`), because Swift's `String ==` uses canonical
    equivalence and C# compares ordinally. Without that, decomposed "é" would match composed "é" on macOS only.
  - The table is `[Int32]`.
- **`testdata/cleanup-diff-cases.json`** (new): 24 cases, with combining marks and ZWJ written as `\u` escapes so you
  can read them.
- **`windows/tests/TypelessCore.Tests/CleanupDiffTests.cs`** (new):
  - `SharedCases`: every fixture case, plus the properties below;
  - `TokensFollowWordsCharactersAndSpaces`;
  - `LongDictationsAreComparedUpToTheCap`: just under the cap gives a diff, over the cap gives null, and one fix in a
    3,000-word text gives a diff;
  - `SummaryLeavesOutCapitalsAndAccentEncoding`;
  - `[PerformanceFact] ComparingLongDictations`.
- **`macos/Tests/TypelessCoreTests/CleanupDiffTests.swift`** (new): the same five tests. Strings are compared scalar by
  scalar, and the perf test is `.enabled(if: Performance.isEnabled)`.
- **`macos/Sources/OpenTypeless/HistoryPage.swift`**
  - `HistoryPage` owns a `@StateObject CleanupComparisons`. It is `@MainActor`, and keeps `[record ID: (raw, cleaned,
    outcome)]`.
  - `compare(_:)` runs `CleanupDiff.diff` in `Task.detached(priority: .userInitiated)` and stores the result. It is
    started from `HistoryDetail`'s `.task(id: record.polishedText)`.
  - `outcome(for:)` checks that the texts still match, because a retry keeps the ID. With `UISnapshots.active` it
    compares inline, so the PNG can't catch it half-way.
  - `CleanupComparisons.applies(to:)`: `polishedText != nil && !rawText.isEmpty && polished != raw && translation ==
    nil && !isCommand`.
  - `attributed(_:)` builds an `AttributedString`, with the attribute keys named explicitly
    (`AttributeScopes.SwiftUIAttributes.ForegroundColorAttribute` / `StrikethroughStyleAttribute` /
    `BackgroundColorAttribute`) so AppKit's and SwiftUI's `strikethroughStyle` can't clash:
    - `removed`: `Color.secondary` with `Text.LineStyle.single`;
    - `added`: `Brand.caret.opacity(0.14)` as the background.
  - `caption(_:)`.
  - `HistoryDetail`:
    - `showChanges` starts as `UISnapshots.active`;
    - a segmented `Picker` (labels hidden; its accessible label is the disclosure title);
    - the Changes text is `.textStyle(.reading)`, selectable, in a light box (`Radius.control`, `Space.m`);
    - when the text is too long, the picker is disabled on Raw transcript, under the "Too long to compare…" caption.
  - The detail's main text uses `.textStyle(.reading)` (was 14 pt, line spacing 3).
  - The disclosure helper is now generic over its content. Its label and the earlier-text box use the `body` style.
- **`windows/src/OpenTypeless/UI/Pages/HistoryPage.cs`**
  - `_comparisons`: `Dictionary<id, (Raw, Cleaned, Task<List<Segment>?>)>`.
  - `Comparison(record)` starts `Task.Run(() => CleanupDiff.Diff(…))` once per record and text, or uses
    `Task.FromResult` in snapshots.
  - `CleanupChanges(record)`:
    - a `SelectorBar` with `Changes` and `Raw transcript` items;
    - a `ProgressRing` while the comparison is pending, then it renders when it completes (on the UI thread, via the
      captured synchronization context);
    - when too long: the caption plus the raw text, with the selector set to Raw transcript and disabled.
  - `ChangesView`:
    - a `TextBlock` in `TextRole.Reading`, with `Run`s;
    - removed runs: `Ui.Secondary` + `TextDecorations.Strikethrough`;
    - added text: **one `TextHighlighter`** whose `Ranges` are the added runs' UTF-16 offsets, with a background of
      `Brand.Caret` at 14 %. It is swapped on `ActualThemeChanged`, because the review asked that long-lived Brand
      colours follow a theme switch.
  - `Disclosure(title, content, expanded)`: a `HyperlinkButton` holding an `IconSize.Small` chevron, rotated 90° when
    open, and the title in `TextRole.Body`. It replaces the `Expander`, and "Before snippets" and "Raw transcript" use
    it too.
  - `EarlierText` / `Box`: the body role on `SubtleFillColorSecondaryBrush`, `Radius.Control`, `Space.M`.
  - The main text uses `TextRole.Reading`.
- **`docs/DESIGN.md`**: a new `#### What clean-up changed` subsection at the end of §Clean-up, after "Long
  dictations". It covers where it shows, the tokens, the LCS with trimming, the cap, and the off-main-thread cache.
- **`i18n/strings.json`**: 10 keys appended at the end, each with all 7 translations; zh is inline. `TranslationsJSON.swift`
  was regenerated by `check.py`.
  - The work order's 6: "What clean-up changed", "Changes", "Removed {0} words · added {1}", "Removed {0} words",
    "No words changed, only punctuation and capitals", "Too long to compare. See the raw transcript."
  - 4 more, so the English caption isn't "Removed 1 words" or "Removed 0 words · added 2": "Removed 1 word · added
    {0}", "Removed 1 word", "Added {0} words", "Added 1 word". In es / pt / fr / de / ru the plural captions use a
    "Palabras eliminadas: {0}" form, so they read correctly for any count.

Nothing outside the files this order owns was edited, apart from the regenerated `TranslationsJSON.swift`, which
INDEX rule 1 allows.

## Where I departed from the spec, and why

1. **Tidying whitespace (spec step 6).** "A whitespace-only removed or added segment becomes `same`" contradicts the
   step-7 property "`cleaned` = the non-removed texts". With "red , green" → "red, green", a removed " " turned into
   `same` would display "red , green", and the cleaned-up text would no longer be exact.
   - What I did instead: **added** whitespace becomes `same`, as specified, and **removed** whitespace is left out.
   - The result: Changes always reads as the cleaned-up text, with no struck-out spaces.
   - The tests assert that `cleaned` equals the non-removed texts **exactly**, and that `raw` equals the non-added texts
     **with all whitespace removed**. Collapsing runs to one space, as the spec says, can't hold either: the
     "red , green" case loses a space entirely.
2. **What `summary` counts.**
   - A literal count over the removed and added texts makes "hello" → "Hello" "Removed 1 words · added 1". Then
     "No words changed, only punctuation and capitals" could never appear for the order's own case 7.
   - So within one change, meaning the removed and added segments between two `same` ones, words that match after
     NFC and lower-casing are left out of both counts.
   - Lower-casing uses Unicode's full mapping on both platforms. In C# İ is handled by hand, the one place the full
     mapping differs from the simple one.
   - The case is still **shown** as a change: "let's" is struck through and "Let's" is tinted. Only the caption leaves
     it out.
3. **The perf budget.** Two 1,500-word texts with 10 % of their words changed *throughout* are about 3,000 tokens a
   side, about 9 M cells, which is over the order's own 2 M cap, so `diff` answers nil. I measure three things, all
   with a 150 ms budget:
   - 1,500 words with 10 % changed in one passage, which is compared;
   - 1,500 words with 10 % changed throughout, which correctly answers "too long";
   - the worst case the cap allows: 700 words, every 10th changed, about 1.96 M cells, which is compared.

   In practice, a dictation of more than about 700 words that clean-up touched all through shows "Too long to compare".
   Memory, not time, is what limits the cap: 2 M cells is 8 MB, and the cap case takes 6–7 ms. I kept the order's
   value.
4. **The added-text background, on both platforms.** No radius, because neither `AttributedString` nor
   `TextHighlighter` has one. Both do draw a background, so there's parity without the underline fallback.

## Acceptance criteria

1. **`dotnet test`: met.** 539 passed, 7 skipped, against 535 / 6 at 38fa62f. The new tests are 4 facts plus 1
   `[PerformanceFact]`, skipped without `OPENTYPELESS_PERF=1`. The fixture has **24 cases (≥ 16)**, and the property
   assertions run on every case that isn't nil. **The Swift tests read the same fixture**, and passed on Linux; see
   below.
2. **`python3 i18n/check.py`: met.** 682 strings, 0 problems (672 before).
3. **Snapshots: only CI can tell.** What to compare is below.
4. **Code: met.**
   - The diff runs off the main / UI thread: `Task.detached` / `Task.Run`.
   - It is cached per record ID, and checked against the texts it was made from.
   - It is hidden for translations and commands (`applies(to:)` / `ShowsCleanupChanges`).
   - Snapshots compare inline, on purpose.
5. **CI green: only CI can tell.** The evidence that it will be:
   - Swift core and tests: compiled and run with Swift 6.1.2 on Linux (`swift test`), with the real files and
     `WordCount`;
   - Windows app: every `.cs` file in `windows/src/OpenTypeless` compiled against the Windows App SDK 1.8 references
     (a scratch project with `EnableWindowsTargeting`), with **0 errors**. The one warning (CS8602 in
     `SessionController.cs:1477`) was there before. Only the Windows-only MakePri step fails, as for earlier orders;
   - the SwiftUI page can't be compiled here: it was checked by reading. Every API used exists on macOS 26:
     - `AttributedString`'s `subscript<K: AttributedStringKey>(_: K.Type)` with the SwiftUI attribute keys;
     - `Text.LineStyle.single`, `Picker(…).pickerStyle(.segmented)`, `.task(id:)`, `Task.detached`;
     - the `Sendable` `Outcome`, whose payload is `CleanupDiff.Segment: Sendable`;
     - `@MainActor` on the cache;
     - `UISnapshots.active`, which is `nonisolated(unsafe)`.

Other checks:
- the CI scripts' unit tests: **53 OK**;
- `scripts/ci/test_design_tokens.py`: **13 OK**;
- `Prompts.swift` / `Prompts.cs`: untouched (`git diff` empty);
- **cases reviewed by hand.** I generated the expected values from the C# and reviewed every case by hand. For example:
  - "Um, so I think, uh, we should go." → removed "Um, so " and ", uh,", 3 words;
  - 那个/嗯 → 3 characters;
  - えーと → 3 kana (ー counts, as `WordCount` counts it);
  - "get hub" → "GitHub" → 2 removed, 1 added;
  - the decomposed → composed "café" → struck and tinted, but 0 words;
  - the 👨‍👩‍👧 family → removed as one run, 0 words;
  - the translation-like rewrite → 6 removed, 10 added.

## Test results

```
dotnet test windows/tests/TypelessCore.Tests --nologo
  Passed!  - Failed: 0, Passed: 539, Skipped: 7, Total: 546

OPENTYPELESS_PERF=1 dotnet test -c Release --filter CleanupDiff   (5/5 passed)
  1,500 words, 10 % changed in one passage            3.9 ms  (budget 150)
  1,500 words, 10 % changed throughout (over the cap) 1.6 ms  (budget 150)
  700 words, 10 % changed throughout (at the cap)     7.2 ms  (budget 150)

swift test (Swift 6.1.2, Linux; real CleanupDiff.swift + WordCount + CleanupDiffTests.swift)
  ✔ 5 tests passed (sharedCases: all 24 fixture cases identical to C#)
  release, OPENTYPELESS_PERF=1: 2.7 ms / 2.2 ms / 5.7 ms

python3 i18n/check.py                         682 strings, 7 languages, 0 problems
cd scripts/ci && python3 -m unittest discover  Ran 53 tests  OK
python3 scripts/ci/test_design_tokens.py       Ran 13 tests  OK
WinUI type-check (Windows App SDK 1.8 refs)    0 errors (MakePri step: Windows-only)
```

## Snapshots for the Judge

The selected record in both dark scenarios is WO-01's first sample, the newest:
- raw: "Um, let's move the launch review to Thursday, no, Friday at 3, and, uh, invite the design team.";
- cleaned: "Let's move the launch review to Friday at 3, and invite the design team."

The fixture case "the snapshot sample" pins the exact segments:

```
removed "Um, let's" | added "Let's" | " move the launch review to " | removed "Thursday, no, " |
"Friday at 3, and" | removed ", uh," | " invite the design team."      → "Removed 4 words"
```

| PNG | Must show |
|---|---|
| `{mac,win}/en-dark/settings-en-history.png` | The detail shows the dictation in the reading size. Under it is **What clean-up changed** (Windows: a chevron pointing down, no bordered expander box), open, with the **Changes \| Raw transcript** control on **Changes**. Then a light box holding: "~~Um, let's~~" grey and struck, then "Let's" on a faint crimson tint, "move the launch review to ~~Thursday, no,~~ Friday at 3, and~~, uh,~~ invite the design team.", and under it the caption **"Removed 4 words"**. |
| `{mac,win}/zh-dark/settings-zh-history.png` | The same record (the English sample is the newest), with the Chinese UI: **整理改了什么**, **改动 \| 原始转写**, the same strikes and tint, and the caption **删去 4 字**. |
| `{mac,win}/*-light/settings-*-history.png` | Unchanged: an empty History in the first run. |
| `*/de-dark/…history.png` (if rendered) | "Was die Bereinigung geändert hat", "Änderungen \| Rohtranskript", "Wörter entfernt: 4", none of it clipped. |

To sample with PIL:
- the "Let's" tint is about `#FF4D6A` at 14 % over the dark box, a dark reddish grey;
- the struck words are in the secondary text colour, with a horizontal line through the glyphs' middle.

## Risks

- **Windows `TextHighlighter` with `Inlines`.** The ranges are UTF-16 offsets over the concatenated runs. I expect the
  tint on exactly "Let's"; if it is shifted, the offsets are counted differently from what I assumed, and the fix is
  small. `SelectorBar` in a code-built tree is the other first: the spec's fallback (two `ToggleButton`s) is easy if it
  misbehaves.
- **macOS `Picker(.segmented)` with `.fixedSize()` in a disclosure.** It renders off-screen like the other pickers in
  the snapshots. If it doesn't, the Changes text still shows.
- **Screen readers** read the Changes text as plain text, removed words included: strike and tint are visual only.
  Raw transcript is a click away, and the caption gives the counts. Accessibility labels for the runs are a candidate
  for round 2.
- **Graphemes.** A change inside an emoji ZWJ sequence, such as one family member swapped, splits the grapheme between
  runs. Removing or adding a whole emoji is fine.
- **The cap.** As noted above, long dictations that were changed throughout get "Too long to compare".
- **Token strictness.** The History files are **not** marked `design-tokens: strict`. The list rows, toolbar and file
  sheet still use raw sizes, and migrating them all is round 2. Every line this order added uses tokens.

## Expected score effect

| Dimension | Change | Why |
|---|---|---|
| C1 Clean-up quality | 7.0 → 7.5 | The minimal-edit behaviour is now visible and checkable per dictation |
| D1 Feature breadth | 6.5 → 7.0 | A feature no competitor ships (`competitors.md` §6, idea 2) |
| E7 History | 5.5 → 6.0 | Reading-size detail text, a lighter disclosure on Windows, and the Changes view |
| I2 Tests | +0.5 | A new shared fixture (24 cases), property assertions, and the Swift side actually run once |
