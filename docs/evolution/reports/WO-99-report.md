# WO-99 report: History filters, conversations, full width

Branch `claude/wo-99`, based on `5f67776c` (3.14.0 batch A). Batch B, version impact: **minor** (3.14.0, with WO-98,
which another worker does in parallel; nothing here touches Home, the popover, Shortcut, Models, Style or Apps).
Swift and WinUI weren't built here, so CI has to build them. The Windows app's C# was type-checked on Linux with the stub
targets. `Prompts.swift`/`Prompts.cs`, `AudioRecorder*` and `scripts/readme_images.py` are untouched. No `hud-*` code was
touched.

## Core, shared (`HistoryKinds.swift` / `HistoryKinds.cs`, `testdata/history-kind-cases.json`)

- `HistoryKind`: dictation, question, edit, translation, file. `HistoryKind.of(mode:isFile:)` / `HistoryKinds.Of`. A file
  is a file whatever its mode. Then `ask` → question, `command` → edit, `translate` → translation, anything else
  (including an unknown newer mode) → dictation.
- `HistoryKinds.counts` counts in one pass. `chips(counts)` gives the kinds there are, in order, and **none while there's
  one kind or none**: "All · Dictations" alone would say nothing. That's the reading of "only kinds that exist are shown".
  `effective(chosen, counts)` falls back to All once a chosen kind's last record has gone.
- `AskThreads.conversation(of:thread:in:…)`: the root is `askThread ?? id`. It returns every record that is the root or
  points to it, oldest first (ties keep their order). It's empty when that's a single record. One pass, no copy of the
  list.
- Shared cases cover kinds, chips, the fallback, and six conversations: a follow-up, the first question, a question
  nothing follows up, the root deleted, a lone follow-up, and two conversations side by side. Both suites read them
  (`HistoryKindsTests.swift`, `HistoryKindsTests.cs`). A 10,000-record test checks that counting and finding a
  conversation take under 250 ms together; in practice it's about a millisecond.
- The stores: `DictationRecord.kind` / `Kind`, and `HistoryStore.kindCounts()` / `KindCounts()` and
  `conversation(of:)` / `Conversation(record)`.

## History page (both apps)

- **Filter chips** sit under the search field, in a wrapping flow (macOS `ChipFlow`, Windows `ChipPanel`), so they're
  never cut.
  - The chips: All, then each kind there is. A chip is 24 tall, on the control fill, and inverted (primary fill, page
    text) while it's on.
  - A chip's accessible name and tooltip say how many records it holds ("Questions: 3", using the existing `{0}: {1}`
    key). The selected chip has the selected trait (macOS) or item status (Windows).
  - Choosing the chip that's on goes back to All. Chips and search combine: `filtered(kind)` / `Filtered`. Export,
    keyboard navigation and Delete all use the filtered list.
- **The foot counts what's shown.** Under All, Dictations or Questions it says "6 dictations · 1 question" (WO-97's
  line, now over the filtered list). Under a chip it uses that kind's words: "3 edits", "1 translation", "2 files".
- **Conversation**: a question that others follow up, and each follow-up, shows a "Conversation" section under its
  answer.
  - Each turn has a number, its question on one line, and the start of its answer on one line under it. These two lines
    are tagged as expected cuts (`fitProbe(expected:)`, `TrimAudit.Expected`).
  - The current turn is on the selected entry's fill, with "Current question" as its value/item status.
  - Clicking another turn selects it. If the search or the chip hides it, both are cleared, as WO-97's chip already did
    for the search.
  - The "Follow-up to:" chip was already a button that selects the first question (WO-97). It's unchanged.
- **Width.** If the window is wider than 1300 pt (macOS: the page width plus `SidebarMetrics.width` 232; Windows:
  `XamlRoot.Size.Width`), History drops the sheets' column:
  - macOS: `PageScaffold` gets `maxWidth: nil`. Windows: the frame's `MaxWidth` goes to infinity.
  - The list is 340 (`HistoryPanes(wide:)`, `ListWidth(width, wide)`).
  - The detail's header, text and floating bar sit in a text column of at most 760 + 2×16, from the pane's left edge
    (macOS frames; Windows `TextColumn`, a star column with `MaxWidth`). The scroll view still spans the pane.
  - At the default and narrow sizes the detail is narrower than the column, so nothing changes there.

## Pictures

- New, both apps, in en-light-used after `narrow-de-history-long` (and after resizing back to wide on Windows):
  - `history-conversation-en.png`: a made-up three-turn git conversation (`UISnapshots.sampleConversation` /
    `SampleConversation`, never saved), on its second turn;
  - `history-filter-questions-en.png`: the same History with the Questions chip on (snapshot flag `historyKindFilter` /
    `HistoryKindFilter`), on the newest question.
- `check_snapshots.py` has `HISTORY_THREAD_PICTURES` in the inventory. Both pictures must be the size of
  `wide-en-history`. `test_checks.py` expects them, checks their order, and checks that a wrong size fails. The off-screen
  count of 72 for `en` is unchanged, because the pictures are en-light-used only.
- Pictures that change on purpose:
  - every `wide-*-history`, `history-long*`, `history-deleted` and `history-question`: the wide layout;
  - `history-question-*`: the chips now show, because the sample question makes two kinds.
  - The seeded data holds dictations only, so no other picture shows chips.

## i18n

- 16 new keys with all seven translations: All, Questions, Edits, Translations, Files, Filter by kind, Conversation,
  Current question, Show this question, (no answer), and 1/{0} edits, translations, files. German uses du.
  `TranslationsJSON.swift` was regenerated.
- "Dictations" was already a key, for Home's stat tile, with ja "音声入力の回数" and ko "받아쓰기 횟수" ("number of
  dictations"). That doesn't work as a filter, so it's now ja "音声入力" and ko "받아쓰기". This also shortens Home's ja/ko
  stat label.

## Tests run here

- `dotnet test windows/tests/TypelessCore.Tests`: passes, including the 5 new `HistoryKindsTests`.
- The Windows app C# compile with the stubs: succeeds, with no new warnings.
- `python3 i18n/check.py`: 0 problems.
- `python3 scripts/ci/test_design_tokens.py`: OK.
- `scripts/ci` unittest discover: 128 tests OK.
- Swift (`HistoryKindsTests.swift` and the app) wasn't compiled here.

## Risks

- **Swift wasn't compiled.** It was written carefully: there are no reused local names, and the closures sit in structs.
  The History body now sits inside a `GeometryReader`. If that changes how the window's minimum size is computed, CI's
  `narrow-*` sizes would show it.
- **Windows:** the chips are plain `Button`s with lightweight-styling resources for the selected state. The pointer-over
  look of an unselected chip comes from the sheet's button resources.
- **Merge conflicts:** `i18n/strings.json` (the new keys sit after "Show the first question", to keep away from the end
  of the file) and `TranslationsJSON.swift` will likely conflict with WO-98. Regenerate with `python3 i18n/check.py`.
- **Cut gate:** the new pictures bring new texts. The turn lines are expected cuts, and chips and headings are
  `fixedSize` or wrap, so no new unexpected cut is expected. The wide layout makes texts wider, never narrower.
