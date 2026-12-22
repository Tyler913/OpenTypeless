# WO-106, WO-107, WO-109 (and WO-104's History items): report

*Worker, round 18, branch `claude/wo-106`. Batch B (3.16.0). Committed one order at a time. No version bump, no PR.*

## WO-109: History counts once per change (performance)

**What changed**
- **`HistoryListMemo` in both cores** (`macos/Sources/TypelessCore/HistoryKinds.swift`, `windows/src/TypelessCore/HistoryKinds.cs`).
  - It holds the kinds' counts, the chip in force (`HistoryKinds.effective`), the records shown, how many of each kind are shown (for the foot), and an index of the shown records by ID.
  - It is keyed on three values: the store's revision, the search's finds and the chosen chip.
    - The kinds are counted again only when the revision changes.
    - The list is filtered again only when the revision, the finds or the chip in force change.
  - A redraw that changes none of these compares three values and returns the stored result.
  - `countings` / `filterings` count the calls, for the tests.
- **Store revisions:**
  - macOS: `HistoryStore.revision` is bumped in `records`' `didSet`, so it changes on every kind of mutation.
  - Windows: `HistoryStore.Revision` is bumped wherever `_records` changes. Retention bumps it only when something changed.
  - macOS `HistorySearch.revision` is bumped when `matches` is set. On Windows each search makes a new set, so the memo compares by reference.
- **macOS `HistoryPage`:**
  - The memo lives in a `@StateObject` (`HistoryListState`), so `body` and the `GeometryReader` closure reuse it on every frame of a live resize.
  - The day sections are kept the same way, keyed on `filterings` and today's date (so "Today" still changes at midnight).
  - The selection lookups (`selectedID`, the detail's record, the "is it hidden?" check) use the ID index. `first(where:)` and `contains(where:)` are gone from this path.
  - The foot's count uses the kept per-kind counts. The old `records.reduce` over `isAsk` on every redraw is gone.
- **Windows `HistoryPage`:**
  - `Filtered`, `KindFilter` and the chips read the memo. Before, every access re-filtered with `ToList()`: a `Render` did it 3–4 times.
  - `SelectAndShow` uses the index. `EntryFor` looks for the list entry starting at the record's position, since the entries are the records with day labels in between.
- **Tests:** `aResizeDoesNoCounting` (Swift) and `ARefreshWithNothingChangedDoesNoCounting` (C#), 10,000 records each.
  - 60 updates with no change: still 1 counting and 1 filtering.
  - A chip filters again without counting.
  - A search's finds filter again.
  - A new record counts again.
  - A chip whose last record has gone falls back to All.
- **Pictures:** none should change.

## WO-104 (History items only)

- **Follow-up chip:** "Follow-up to: …" no longer shows while the Conversation section is shown under the answer.
  - A follow-up left alone still shows its chip: its first question deleted and no other turns left, so its conversation is empty.
  - Windows works out the conversation once per detail (`turns`) and uses it for both the chip and the section.
- **Foot:** under a chip or a search, the size reads "· 111 KB in all" (zh "共 111 KB"). Under All with no search it stays "· 111 KB". New key `{0} in all`.
  - **Deviation:** I also did this for a search, not only a chip, because the count shows a subset there too. One flag (`isFiltered`) controls it, if the Judge wants chip only.

## WO-106: Home uses a wide window

- **Wide threshold:** over History's threshold (macOS `HistoryWidth.isWide`, 1300 including the sidebar; Windows `HistoryPage.WideWindow`, now `internal`), Home drops the 960 column.
  - The hero, the banners, the figures, Activity, Recent and the notice stand in a centred column of at most 1200 (`PageFrame.wideMaxWidth`, `HomePage.WideMaxWidth`).
  - The modes row takes the page's whole width. In a 1600 window that is about 1300 on macOS, so each of the six tiles gets about 200, which clears `ModeTile.minWidth` for English.
  - **Deviation from "one column":** at 1200, each tile would get 186.7. My estimate of the English `minWidth` is about 189, so the tiles would stay 3 × 2. That is why the modes take the page's width. The cost is that the modes' edges stand about 50 pt outside the hero's on each side at 1600. If the Judge would rather have one edge, the alternative is to widen the whole column to what six tiles need.
- **macOS:** `wide` is a `@State` set by `onGeometryChange(for: Bool.self)`, not a `GeometryReader`. That way a live resize doesn't re-run Home's body (the ledger totals, streaks, trend) on every frame; it changes only when the threshold is crossed.
  - Not wide, the layout is as before: a leading-aligned fill, then an unconstrained frame.
- **Windows:** `FitWidth()` runs on `SizeChanged`, and does work only when the window crosses the threshold, or after a render or a Recent replacement.
  - It sets the frame's `MaxWidth` (no cap when wide) and each `Body` child's `MaxWidth`: 1200 when wide, so it's centred; the modes row has no cap.
- **One list for both:** `HomeMode.panel` (macOS) and `HomePage.PanelModes` (Windows) are Home's list in Home's order, less Dictate and Learn my style.
  - The panel's switch tiles come from that list, with one shared setter (macOS `HomeMode.setting(_:)`; Windows static `HomePage.ModeOn` / `SetMode`). Home's tiles use the same setter.
  - The panel's order is now Ask; Edit selection, Translate; Live preview, Clean-up. Before, Translate came first, so the popover pictures change.
  - Clean-up stays as the panel's quick switch. DESIGN.md's Home paragraph says why: it's not a mode, but it's the one setting that changes every dictation's text.
  - I left Ask's landing in the popover (WO-104, the other worker's) untouched.
- **DESIGN.md:** the Home paragraph and the panel sentence are updated.

## WO-107: AI providers is shorter to read

- **Spend line:** "This month $0.41 · No limit ›", or "This month · Limit $5.00, $0.41 used ›" while a limit is set.
  - It is the page's first item, under the title (macOS `SpendSummaryLine` in `ModelsPage.swift`; Windows `AIProvidersPage.RefreshSpend` / `SpendLine`).
  - It is a sheet link that lands on Spending.
  - It uses `UsageStore`'s ledger month (Home's "This month") and is hidden while the ledger has no priced cost.
  - Windows redraws it on usage changes and on the spend-limit settings, and only when its text changes.
- **"Add a provider" fold:** closed by default. The fold row shows the count ("14 more providers") and, while closed, the first three names as its line.
  - A landing on the section opens it (macOS `openForLanding`; Windows `RevealForLanding` → `RefreshAddSection`).
  - The crowded snapshot opens it (macOS `onAppear`; Windows field initialiser, both reading `crowdedProviders`).
  - The title's **Add provider** menu is unchanged.
- **Provider cards:** I checked, and both apps do the same thing. Open are the providers that a step uses and that have no key yet; every other card is closed. I didn't change it.
- **New strings:** `1 more provider`, `{0} more providers`, the two spend lines, and the link's hint, in all eight languages. none of the German strings uses a Sie form (i18n/check.py passes); Russian avoids the plural ("Ещё провайдеров: {0}").
- **DESIGN.md:** the Providers paragraph is updated.

## Checks run (Linux)

- `python3 i18n/check.py`: 0 problems. `TranslationsJSON.swift` was regenerated and committed.
- `python3 scripts/ci/test_design_tokens.py`: OK.
- `scripts/ci` unittests: 131 OK.
- `dotnet test windows/tests/TypelessCore.Tests`: 743 passed, 9 skipped.
- Windows type-check (`-t:Compile` with the stubs): succeeded.
- Swift couldn't be built here. I read it closely for redeclarations, `self.` in closures and access levels (fileprivate `DaySection`).

## Risks

- **Swift compiles only in CI.** Most of the new Swift is in `HistoryPage` (the memo wiring, the `countLine` overloads) and in `MenuPopover`'s `PanelTile` / `ForEach` over slices.
- **`bottom-en-ai` may not be a full screen shorter.** Folding the list saves about 330–380 pt, and the spend line adds about 30.
- **6 × 1 depends on font metrics:** `wide-en-home` should show it. German titles may stay 3 × 2, which the spec allows.
- **Merges:** `i18n/strings.json` and `TranslationsJSON.swift` will conflict with the parallel workers. I put my keys next to related ones, not at the end. The popover edits stay out of the Ask and Fix lines WO-104 touches, and Home's `HomeMode.anchor` extension is untouched for WO-105.
