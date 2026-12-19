# WO-56 report: History that stays fast at 10,000 dictations (minor)

Branch `claude/wo-56`. Work order: `work-orders/round-13.md` §WO-56; evidence in `reviews/round-13a-judge.md`
(Performance row). I didn't build Swift or WinUI here (CI builds them). I tested the core and the scripts. I also
compiled the WinUI project's C# on Linux with the XAML and manifest steps stubbed out: my files gave no errors (details
under *Build risks*).

## What changed

### Launch: the newest 200 on the UI thread, the rest off it

Before, `HistoryStore.load` (macOS) and `HistoryStore.Load` (Windows) read and decoded every `session.json` one at a
time, on the main/UI thread, inside the `history.load` step. Then retention ran `stat` on every recording, also on that
thread.

Now (`History.swift`, `Services/History.cs`):

1. The UI thread lists `Sessions/`. `HistoryLoading.split` sorts the folder names newest first. Record IDs start with
   `yyyyMMdd-HHmmss`, so name order is time order. The UI thread decodes only the newest `HistoryLoading.firstPage`
   (200), spread over the cores (`HistoryLoading.concurrentMap`). The window, the panel, Home's recent list and Paste
   Last have those at once. This is still the `history.load` breadcrumb.
2. The rest are read on a background thread (`Task.detached` on macOS, `Task.Run` on Windows), spread over the cores,
   along with each recording's size. They come back through `MainActor.run` (macOS) or the captured `DispatcherQueue`
   (Windows) and are merged by date (`history.merge` breadcrumb). Both lists are newest first, so the merge is usually
   just an append. Any record created during the load (a dictation started right at launch) is already in `records`,
   and its ID is skipped.
3. Retention (`applyRetention`) waits until `isLoaded` / `IsLoaded`, then runs once over every record. It reads the
   recording sizes measured in the background, so the main thread no longer runs 10,000 `stat` calls.
4. Interrupted records ("recording"/"processing" at launch → failed and retryable) are fixed in `adopt` / `Adopt` for
   both parts, as before.
5. Windows still deletes folders with neither `session.json` nor `audio.wav`. It now does this while reading, only for
   folders listed at launch, so it can't hit a folder made since.
6. The log line keeps its prefix and gains timings: `history loaded: N dictations (newest 200 in X ms, all in Y ms)`.
   It's written once every record is in.
7. `whenLoaded(_:)` / `WhenLoaded(Action)` runs code once everything is read. Usage's first-run count (used only when
   `usage.json` doesn't exist yet) now waits for it, so it still counts every dictation. Nothing is saved before then,
   so if the app quits in between, the count starts over on the next launch.
8. Windows: without a dispatcher queue (not on the UI thread) everything is read at once, as before.

**Stored format: unchanged.** Same folders, same `session.json`, same decoder and options. Nothing new is written. No
index file was added, so there's nothing to go stale.

### Search: folded once, off the UI thread, debounced

There's a new core type, `HistorySearchIndex` (`TypelessCore/HistorySearch.swift` / `.cs`, twins):

- Each dictation's texts (what went in, the clean-up, the transcript, a file's name; each distinct one once) are folded
  once and laid end to end in one buffer, with a NUL after each document. Folding means compatibility-decomposed, lower
  case, non-spacing marks dropped, white space collapsed, as `SettingsIndex` / `ListFilter` already do. macOS stores
  UTF-8 bytes; Windows stores a string.
- A keystroke's search is one scan of the buffer: `memmem` on macOS, ordinal `IndexOf` on Windows. A binary search maps
  each hit to its document, then the scan jumps to the next document.
- `updated(_:)` / `Updated` returns a new index. A document whose texts are unchanged has its folded slice copied from
  the old buffer, so only new or changed dictations are folded again. Each folded text is held once. The index is
  immutable, so a search can read one index while the next is built.
- One change in behaviour: search now also ignores accents and width ("cafe" finds "Café", "full" finds "ＦＵＬＬ"),
  and "one line" finds "one\n\nline". A query can't match across two texts or two dictations.

On the pages:

- **macOS** (`HistoryPage.swift`): there's a new `HistorySearch` StateObject. The index is built off the main thread
  when the page appears and after each change to `history.records`. Each build starts from the previous one. A search
  waits 120 ms (`HistorySearch.debounce`), cancels the one before it, waits for the latest index, and runs
  `matches` in a detached task. The main thread only filters `history.records` by the set of IDs found. Clearing the
  field shows everything at once. While a search is active, a change to the records re-runs it without the pause.
- **macOS**: day sections (`sections(of:)`) now call the calendar once per day, not once per record. With thousands of
  records that was most of each redraw.
- **Windows** (`Pages/HistoryPage.cs`): the debounce went from 150 to 120 ms. `Filtered` was three
  `CurrentCultureIgnoreCase` `Contains` calls per record, on the UI thread, also on every history change. It now
  filters by the found ID set. `Reindex` chains index builds on `Task.Run`, and each build drops its reference to the
  one before. `RunSearch` searches off the UI thread and drops an answer if a newer search has started or the page has
  closed. `Update` replaces the list's collection when more than 200 entries arrive or leave at once (the rest of the
  history coming in), instead of thousands of single inserts.

The History detail (CleanupDiff "What clean-up changed", WO-50's comparisons) and the WO-52/53 History edits are
unchanged.

## Measurements

These are from the new opt-in budgets (`OPENTYPELESS_PERF=1`, Release), on this Linux container (4 cores, warm file
cache). Each run seeds 10,000 `session.json` files with about 2 KB of mixed Chinese and English text (a transcript and
its clean-up), in the apps' format.

| Check (both suites, same names and budgets) | Before (same machine) | After | Budget |
| --- | --: | --: | --: |
| History launch: newest 200 of 10,000 dictations (UI thread) | 194 ms (all 10,000, sequential, on the UI thread) | 20 ms | 150 ms |
| History launch: the other 9,800 (background) | — | 84 ms | 3000 ms |
| History search: index 10,000 dictations (background) | — | 106 ms | 2000 ms |
| History search: re-index after a new dictation (background) | — | 6 ms | 100 ms |
| History search: a keystroke over 10,000 dictations (3 queries) | 409 ms (1 query, culture-aware `Contains`, UI thread) | 4 ms | 30 ms |

The "before" numbers came from a throwaway test, which I deleted. macOS and Windows file systems (APFS, NTFS with
Defender) will be slower than a warm Linux tmpfs. The budgets leave room for that. CI's perf steps
(`macos/scripts/perf.sh`, `windows/scripts/perf.ps1`) already run everything in `PerformanceTests`, so both run-summary
tables will show the five new rows. The scripts didn't need changes.

## Tests

- New `HistorySearchTests` (macOS `.swift`, Windows `.cs`, the same 7 cases): case, accents, width and spacing; a blank
  query is no search; document order, with each document counted once; no matches across texts or documents; a rebuild
  follows changes and removals and leaves the old index as it was; newest-first split; `concurrentMap` keeps the order.
- New perf tests `historyLaunchWithTenThousandDictations` and `searchingTenThousandDictations` on both platforms, plus a
  shared `SeededHistory` seeder.
- `dotnet test windows/tests/TypelessCore.Tests`: 627 passed, 9 skipped (the opt-in perf budgets among them), 636 total.
  `python3 i18n/check.py`: 0 problems. `test_design_tokens.py`: OK. `scripts/ci` unittests: 109 OK.
- No new user-facing strings.

## Build risks (Swift, WinUI)

- **WinUI**: I compiled `OpenTypeless.csproj` on Linux with `EnableWindowsTargeting`, the XAML pages switched off and a
  stub `mt.exe`. History.cs, UsageStore.cs and HistoryPage.cs gave no errors or warnings. The remaining errors were the
  missing XAML-generated members, plus one that is already in the base branch: `Pages/StylePage.cs(734,17)` **CS0136,
  `open` declared twice** in the WO-51 snippets list (commit fe4f0a29). That will make the Windows build red no matter
  what this order does. It's in WO-54's area, so I left it alone.
- **Swift**: I couldn't build it. The package is in Swift 5 language mode, so Sendable problems are warnings at most.
  Things to check in CI:
  - `memmem` in TypelessCore (Darwin, through Foundation).
  - `DispatchQueue.concurrentPerform` writing through an `UnsafeMutableBufferPointer` in `HistoryLoading.concurrentMap`.
  - `nonisolated` static helpers on the `@MainActor` `HistoryStore` / `HistorySearch` (`read`, `milliseconds`,
    `document`), called from `Task.detached`.
  - The `@MainActor () -> Void` closure array for `whenLoaded`.
  - `onChange(of: history.records)` (the array is `Equatable`; an unchanged buffer compares by identity).
- **Behaviour to check in the app**: right after launch with more than 200 dictations, History's count in the footer
  shows the first page for a moment (well under a second for 10,000 here) before it shows the whole number.
  Search results can be about 120 ms behind typing, which is the debounce.

## Expected effect

Performance +0.5 on both platforms (8.0). With 10,000 dictations, the main/UI thread's launch work stays at about
20 ms, and a keystroke's search costs the main thread only a set lookup per record.
