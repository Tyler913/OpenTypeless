# WO-08: "What clean-up changed": show the edits in History

**Size:** M · **Platforms:** core (both) + History page (both) · **Depends on:** WO-01 (seeded raw ≠ polished samples,
so the snapshot shows it) and WO-03 (tokens) · **Parallel with:** WO-04, WO-05, WO-06, WO-07

## Goal

For any dictation that was cleaned up, History can show exactly what clean-up did to the transcript:
- removed words (fillers, false starts, the overridden half of "Thursday, no, Friday") struck through;
- added or changed words marked.

The raw transcript stays one click away. No competitor shows this (`research/competitors.md` §6 idea 2), and Wispr's
own critics' top complaint is clean-up changing words. It turns a black box into something a user can trust and judge.

## Why

- **C1 Clean-up quality: 7.0.** The quality is good but invisible; users can't see that it's minimal-edit.
- **D1 Feature breadth: 6.5.** A cheap, unique feature that fits the trust story.
- **E7 History: 5.5.** The detail pane's "Raw transcript" is a heavy Expander on Windows (`HistoryPage.cs:523-534`)
  and a plain disclosure on macOS (`HistoryPage.swift:427`).
- It can be done and verified here: the algorithm is pure core logic, tested on Linux with a shared fixture; the UI
  shows in the dark History snapshot once WO-01 seeds a raw/clean pair.

## Spec

### 1. Core: `CleanupDiff`

New files `macos/Sources/TypelessCore/CleanupDiff.swift` and `windows/src/TypelessCore/CleanupDiff.cs`, ported line by
line. Both must give **identical** output for the shared fixture.

```
enum Kind { same, removed, added }
struct Segment { kind: Kind; text: String }
CleanupDiff.diff(raw: String, cleaned: String) -> [Segment]?   // nil = too large to diff
```

**Algorithm (exactly this, so the platforms agree):**

1. **Unicode scalars.** Work on Unicode scalars: Swift `unicodeScalars`, C# `EnumerateRunes()`.
2. **Tokenise** each string into, in order:
   - **whitespace:** a maximal run of scalars with the White_Space property (Swift
     `scalar.properties.isWhitespace`, C# `Rune.IsWhiteSpace`);
   - **CJK:** a single scalar for which `WordCount.isCJKWordCharacter` / `WordCount.IsCjkWordCharacter` (the existing
     core helper; use its actual name) is true;
   - **word:** a maximal run of letters, marks and digits (general categories L*, M*, N*), plus `'` (U+0027), `’`
     (U+2019) and `-` (U+002D) when they sit *between* two such scalars;
   - **other:** any other single scalar (punctuation, symbols, emoji scalars).
3. **Trim the common prefix and suffix** of the two token lists, comparing tokens by text with one exception: two
   whitespace tokens are always equal. They become `same` segments; the `same` prefix takes its text from `cleaned`.
4. **Middle LCS.** On the remaining middle, if `n × m > 2_000_000` return `nil`. Otherwise:
   - build the LCS table `L[i][j]` over the *suffixes* (`L[n][*] = L[*][m] = 0`;
     `L[i][j] = a[i]==b[j] ? L[i+1][j+1]+1 : max(L[i+1][j], L[i][j+1])`), with the same token equality;
   - walk from (0,0):
     - `a[i]==b[j]` → `same` (text from `b[j]`), i++, j++;
     - else if `L[i+1][j] >= L[i][j+1]` → `removed a[i]`, i++;
     - else → `added b[j]`, j++;
   - append the remaining `a` as `removed` and the remaining `b` as `added`.
5. **Merge** consecutive segments of the same kind.
6. **Tidy whitespace.** A `removed` or `added` segment that is *only* whitespace becomes `same` (then merge again), so
   the display isn't full of struck spaces.
7. **Return** the list. `cleaned` must equal the concatenation of the non-`removed` texts, and `raw` the concatenation
   of the non-`added` texts **up to whitespace** (equal after collapsing every whitespace run to one space). The tests
   assert both properties on every case.

Also add `CleanupDiff.summary(segments) -> (removedWords: Int, addedWords: Int)`, counting with `WordCount` over the
removed and added texts, for a caption such as "Removed 4 words · added 1".

**Fixture:** `testdata/cleanup-diff-cases.json`: `{ "_comment": …, "cases": [ { "name", "raw", "cleaned", "segments":
[[kind, text], …] | null, "removedWords", "addedWords" } ] }`. At least these 16 cases, with expected values generated
from the C# implementation and **reviewed by hand** (say in the report that you did):
1. identical
2. empty raw
3. empty cleaned
4. both empty
5. fillers removed ("Um, so I think, uh, we should go." → "I think we should go.")
6. self-correction ("Thursday, no, Friday")
7. punctuation and capitals only ("hello world how are you" → "Hello world, how are you?")
8. Chinese fillers (那个/嗯) removed
9. mixed Chinese–English, with the English kept
10. Japanese with kana
11. a word changed (recognition fix: "get hub" → "GitHub")
12. a list created (newlines added)
13. apostrophe words ("don't", "it's")
14. emoji
15. a long dictation over the cap → `null`
16. a translation-like total rewrite (mostly removed/added)

Tests: `CleanupDiffTests.cs` / `CleanupDiffTests.swift` read the fixture, plus a performance budget: two 1,500-word
texts with 10 % edits diff in under 150 ms on CI. Put it in the existing `PerformanceTests` style if those are skipped
on Linux by design, and give the result in the report.

### 2. History detail, both platforms

Files: `macos/Sources/OpenTypeless/HistoryPage.swift`, `windows/src/OpenTypeless/UI/Pages/HistoryPage.cs`.

1. **When it shows.**
   - Shown when `record.polishedText != nil && !record.rawText.isEmpty && record.translation == nil &&
     !record.isCommand`, i.e. a dictation or file that clean-up changed. For a translation, a command, or raw ==
     polished, keep today's behaviour.
   - Today's "Raw transcript" disclosure (`HistoryPage.swift:427`, `HistoryPage.cs:693`) becomes **"What clean-up
     changed"** (new string). Its content has a two-option control at the top:
     - macOS: `Picker(.segmented)`;
     - Windows: `SelectorBar` (Windows App SDK 1.8 has it), or two `ToggleButton`s styled subtle if `SelectorBar`
       misbehaves in a code-built tree.

     The options are **"Changes"** (new string, the default) and **"Raw transcript"** (the existing string). "Raw
     transcript" shows exactly what the disclosure shows today: the raw text, selectable.
2. **The "Changes" view.** One selectable text block in the `reading` style (15 pt / px, line spacing per WO-03):
   - `same`: primary colour;
   - `removed`: secondary colour **with strikethrough**;
   - `added`: primary colour on a `Brand.caret` background at 14 % opacity, radius 3 if practical, otherwise a plain
     background run.

   Build it as an `AttributedString` (macOS `Text(AttributedString)` with `.strikethroughStyle`,
   `.foregroundColor` and `.backgroundColor`) or as `Run`s in a `TextBlock.Inlines` (Windows: `TextDecorations =
   Strikethrough`; WinUI `Run` has no background, so put added text in a `Span` with `Foreground = Brand.caret` and
   underline, and say in the report which you used. If one platform can't do backgrounds, both use the
   caret-coloured underline for `added`, for parity).

   Below it, a `caption` line from `summary`: "Removed {0} words · added {1}" (new string). Use "Removed {0} words"
   alone when nothing was added, and "No words changed, only punctuation and capitals" (new string) when both counts
   are 0 but the segments differ. Chinese counts characters as words, as `WordCount` does; the existing Chinese UI
   says 字.
3. **`diff` returns nil:** show "Too long to compare. See the raw transcript." (new string) and select "Raw transcript".
4. **Cost.** Compute the diff off the main / UI thread (`Task.detached` / `Task.Run`) and cache it per record ID in the
   page's view state. A long record must not hitch the list selection.
5. **Snapshots.** When `UISnapshots.active` / `UISnapshots.Active`, the disclosure starts **expanded** on "Changes", so
   the dark History snapshot shows it (WO-01 seeded the first sample with "Um, … Thursday, no, Friday …, and, uh, …").
6. **The Windows disclosure.** Make it lighter than the current bordered `Expander`: a `HyperlinkButton`-style toggle
   (a chevron and the title in `body`) that shows or hides the content. Keep the "Before snippets" disclosure working
   the same way: both use the new helper.
7. **Tokens.** The detail pane's main text uses `reading`. This work order owns the History files, so mark them
   `// design-tokens: strict` **only if** you migrate every size in them. Otherwise leave them non-strict and say so;
   a full History pass is round 2.

### 3. `docs/DESIGN.md`

A new short subsection under §Pipeline → Clean-up (after "Long dictations"): **"What clean-up changed"**. It covers:
- the token rules;
- the LCS with trimming;
- the 2,000,000-cell cap;
- where it shows;
- that it's computed off the main thread.

## Constraints

- Prompts untouched; clean-up behaviour unchanged.
- New strings with all eight translations, appended at the end of `strings.json`:
  - "What clean-up changed"
  - "Changes"
  - "Removed {0} words · added {1}"
  - "Removed {0} words"
  - "No words changed, only punctuation and capitals"
  - "Too long to compare. See the raw transcript."
- No feature removed: the raw transcript is still shown and selectable, and "Before snippets" still works.

## Acceptance criteria

1. `dotnet test windows/tests/TypelessCore.Tests`: all pass, with ≥ 16 fixture cases plus the property assertions.
   The Swift tests read the same fixture in CI.
2. `python3 i18n/check.py`: 0 problems.
3. `*/en-dark/settings-en-history.png`, both platforms: the selected first record's detail shows "What clean-up
   changed" expanded on **Changes**, with the Changes/Raw control:
   - "Um," and "Thursday, no," and "uh," struck through in grey;
   - the rest in normal text;
   - a summary caption.

   `*/zh-dark/settings-zh-history.png`: the same for whichever record is selected. If the zh scenario selects the
   English sample, that's fine.
4. Code: the diff runs off the main / UI thread, is cached per record, and is hidden for translations and commands.
5. CI green on both platforms.

## Expected score change

- C1 7.0 → 7.5
- D1 6.5 → 7.0
- E7 5.5 → 6.0
- I2 +0.5 (a new shared fixture)

## Files owned

- `macos/Sources/TypelessCore/CleanupDiff.swift` (new)
- `windows/src/TypelessCore/CleanupDiff.cs` (new)
- `testdata/cleanup-diff-cases.json` (new)
- `CleanupDiffTests.swift` / `CleanupDiffTests.cs` (new)
- `macos/Sources/OpenTypeless/HistoryPage.swift`
- `windows/src/OpenTypeless/UI/Pages/HistoryPage.cs`
- `docs/DESIGN.md` (the new subsection only)
- `i18n/strings.json` (append only)
