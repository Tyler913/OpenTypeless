# WO-14 report: accessibility follow-ups, History on tokens, the panel's states in CI

*Worker, 2026-12-05. Branch `wo-14`, from `claude/evolution-round-2` at `a8f151b`. Commits `d29ac26` (core),
`c9268f4` (macOS), `835d560` (Windows, snapshots, checks), `b3df6d9` (Windows fixes), and this report.*

## Checks run here

| Check | Result |
|---|---|
| `cd macos && swift build && swift test` | build complete; 511 tests in 59 suites passed |
| `python3 i18n/check.py` | 696 strings, 7 languages, 0 problems (`TranslationsJSON.swift` regenerated and committed) |
| `python3 scripts/ci/test_design_tokens.py` | 16 tests OK, with `HistoryPage.swift` and `HistoryPage.cs` now strict |
| `scripts/ci` unit tests (venv) | 62 tests OK |
| `dotnet test`, the Windows build, the snapshots | **CI only** (no .NET here) |

## Changes

### 1. Windows provider tiles as a selection (`windows/src/OpenTypeless/UI/OnboardingWindow.cs`)

- `:446-494` The five tiles are `RadioButton`s in one `RadioButtons` group (`MaxColumns` 5, named "Connect a provider").
  The group sets each tile to a fifth of its width on `SizeChanged` (`:468-472`), because its layout makes every column
  as wide as the widest item. `RadioButtonsColumnSpacing` is overridden to `Space.S` (`:464`) so the gaps stay as they were.
  When the choice changes, the step is drawn again, as before. If the arrow keys made the change, `_focusProviderChoice`
  (`:105`) puts the keyboard focus back on the chosen tile after the redraw (`:474-477`), and the key field doesn't take
  it (`:515-519`). Otherwise every arrow press would send the focus to the key box.
- `:594-652` `ProviderTile` returns a `RadioButton` with its own `ControlTemplate`, loaded with `XamlReader`. The
  template is a `Border` and a `ContentPresenter`, so there's no circle and no accent fill. The look is the same as
  before: the card fill, a 2 px ink ring and an ink caption when chosen, a 1 px card stroke otherwise. Hover uses
  `ControlFillColorSecondaryBrush`, as the old checked pointer-over did. Each tile also sets `PositionInSet` and
  `SizeOfSet`.
- macOS (`Onboarding.swift:409-440`, not changed): each tile is a `Button` labelled "name, caption" with `.isSelected`
  when chosen. The `HStack` (`:351`) **is not** an accessibility group. VoiceOver reads each tile on its own, as
  "OpenRouter, Recommended, selected, button", with no "1 of 5" and no group name. `Onboarding.swift` isn't one of my
  files, so I left it. Suggested follow-up: `.accessibilityElement(children: .contain)` and
  `.accessibilityLabel(L("连接服务商", "Connect a provider"))` on the `HStack`.

### 2. "What clean-up changed" for the ear (both platforms)

- Core: `CleanupDiff.spokenSummary` (`macos/Sources/TypelessCore/CleanupDiff.swift:122-207`) and `SpokenSummary`
  (`windows/src/TypelessCore/CleanupDiff.cs:153-242`) are the same code. They return the cleaned-up text, then
  "Removed: …." and "Added: …." built from translated templates, with the words joined by a translated separator.
  How the words are picked:
  - Words are listed in order. Chinese characters and kana next to each other count as one word ("那个嗯").
  - A word that only changed its capitals or accent encoding within one change isn't listed. `summary` doesn't count
    it either, so the label agrees with the caption: "um, let's" becoming "Let's" lists "Um", not "let's" and "Let's".
  - Each list stops at `spokenWordCap` (12) words and then "…".
- `testdata/cleanup-diff-cases.json`: a new top-level `"spoken"` array with 9 cases, appended after `"cases"`. They cover
  fillers, a self-correction with a capital-only change, added words, a changed word, punctuation only, a Chinese run with
  Chinese labels, the cap, everything removed, and both texts empty. The existing cases are unchanged.
- Tests: `CleanupDiffTests.swift` `spokenSummaries` and `spokenWordsJoinChineseRuns`. `CleanupDiffTests.cs`
  `SpokenSummaries` and `SpokenWordsJoinChineseRuns`.
- Views: `HistoryPage.swift:636-638` sets `.accessibilityLabel(CleanupComparisons.spoken(segments))` on the Changes text
  (`:752-758`). `HistoryPage.cs:715-716` sets `AutomationProperties.SetName` on the Changes `TextBlock` (`:726-731`). The
  strike-through and tint are unchanged, and so is the caption.

### 3. The activity grid as one element (both platforms)

- Core: `ActivitySummary` is new in both apps (`macos/Sources/TypelessCore/ActivitySummary.swift`,
  `windows/src/TypelessCore/ActivitySummary.cs`). It holds the weeks, the dictations, the days with a dictation and the
  busiest weekday. There is no busiest weekday when nothing was dictated or when two weekdays tie: "most on Monday"
  would be wrong for a tie. Days still to come aren't counted. The fixture is the new
  `testdata/activity-summary-cases.json` (6 cases), with `ActivitySummaryTests.{swift,cs}`.
- macOS `HomePage.swift:690-760`:
  - The grid is `.accessibilityElement(children: .ignore)` with `.accessibilityLabel(summary)`, so the squares, weekday
    labels and month labels leave the accessibility tree.
  - The legend is hidden as before.
  - A `HelpTip` with the same summary sits at the left of the legend row (`:711`), so keyboard users get it too. It
    shows only while the pointer is over the grid (`pointerInside`, `:653`), like a row's "?".
  - The text comes from `ActivityHeatmap.summary` (`:728-751`). The weekday name uses `standaloneWeekdaySymbols` in
    the UI language.
- Windows `HomePage.cs:715-724, 823-918`:
  - The grid sits in `SummaryHost`, a `UserControl` with its own `FrameworkElementAutomationPeer`. The peer is control
    type Image, its name is the summary, and it reports no children.
  - The legend's two texts are now `Raw` one by one. A `StackPanel` has no peer, so the old `Raw` on the panel hid
    nothing.
  - A `HelpTip` (topic "Activity") holds the same summary. It is revealed while the pointer is over the heatmap.
  - A transparent fill on the content keeps the pointer "inside" between squares (`b3df6d9`).
  - `Summary` (`:874-890`) gets the weekday from `Dates.GetDayName`.
- Order says "141 dictations on 63 days". Singular forms are separate strings ("1 dictation on 1 day",
  "{1} dictations on 1 day").

### 4. History strict

- `HistoryPage.swift` has `// design-tokens: strict` on line 1. Every one of the 24 raw sizes became a `TextStyle`:
  - Body text (12–13 pt): `.body`.
  - Row and detail metadata (10.5–12 pt): `.caption`. Medium and semibold variants are written
    `TextStyle.caption.font().weight(…)`, the pattern `HomePage` uses.
  - The 14 pt headings: `.headline`.
  - The Transcribe Files sheet title (17 pt): `.title2`.
  - The empty-state symbol: `.font(.icon(36))`.
  - The detail text keeps `.reading` (15 pt), as WO-08 set it.
  - Nothing is under 11 pt. Small changes: the list preview goes from 12.5 to 13 pt and the detail date from 14 to
    13 pt semibold. The `DesignSystem` comment names `title2` for "the History detail heading", but 20 pt would wrap at
    the narrow size, so I used `.headline`. The Judge may prefer `title2`.
- `HistoryPage.cs` has the strict marker after the namespace, as `HomePage.cs` does. Every `Ui.Text(…, number)` became
  a `TextRole`: Body 14, Caption 12, Headline 14 semibold. A local `Weighted` helper (`:802-807`) gives Caption its
  medium and semibold variants. `FileName` lost its size parameter. Icons keep their numbers: the lint doesn't cover
  `Ui.Icon`, and 14 isn't an `IconSize`.

### 5. The panel's states in CI

- macOS `MenuPopover.swift`:
  - New snapshot-only property `snapshotState` (default nil) and a private `state` that falls back to the controller's.
    The 4 reads of `controller.state` now read `state`.
  - `StatusMark` and `Mark` get a still flag (`still: snapshotState != nil`), used as `Motion.reduced || forcedStill`.
  - In the app nothing changes: `snapshotState` is always nil there.
- Windows `PopoverWindow.cs`: the same thing as an init-only `SnapshotState` plus a private `State`, replacing the 5
  `_controller.State` reads. `StatusMark(state, still)` skips `Pulse` and `Spin` when still, so the bars are at full
  opacity and the arc stands at 30 % from the top.
- `UISnapshots.swift` (after `popover-{lang}.png`) and `UISnapshots.cs:111-121` write `popover-{lang}-recording.png`
  and `popover-{lang}-processing.png`.
- `scripts/ci/check_snapshots.py` `inventory()` lists them right after `popover-{lang}.png`.
- `scripts/ci/test_checks.py`:
  - Counts go 32 → 34, and live 23 → 25 (twice).
  - `test_inventory_matches_both_apps` now also checks `UISnapshots.cs`, as the WO-11 review asked. It checks the order
    of the three panel names, that both `UISnapshots` files write the two state names, and the Windows size table
    (`wide`, `settings`, `narrow`).

**New snapshot names:** `popover-{en,zh,de,fr}-recording.png`, `popover-{en,zh,de,fr}-processing.png`, on both
platforms, in the off-screen and the macOS live runs.

## New strings (`i18n/strings.json`, appended, all 7 languages)

- `Removed: {0}.`
- `Added: {0}.`
- `Activity, last {0} weeks: no dictations yet`
- `Activity, last {0} weeks: 1 dictation on 1 day`
- `Activity, last {0} weeks: {1} dictations on 1 day`
- `Activity, last {0} weeks: {1} dictations on {2} days`
- `; most on {0}`

The list separator reuses the existing `", "` / `、` key.

## Acceptance criteria

1. **CI green, fixture identical on both platforms, lint with History strict.** macOS and Python are green here.
   Windows is CI only. Both platforms run the same `spoken` and `activity-summary` cases with ordinal comparison.
2. **Windows tiles expose SelectionItem; arrow keys move the choice; same look.** `RadioButton` items in `RadioButtons`
   give SelectionItem, arrow-key selection, and Tab once. The look is the same code as before (ring, card fill, no
   accent) through a template with no accent brush. The pictures need checking: `onboarding-*-2.png` against the WO-11
   run (see risks).
3. **Accessible labels.** The Changes view's label or name is the spoken summary. The heatmap is one element with the
   summary and no exposed children on both platforms. On macOS the children are ignored. On Windows the peer reports
   none, and the legend texts are `Raw`.
4. **Snapshots.** The two states on both platforms, still frames. Whether the pixels show amber bars and a crimson ring
   with no system blue is for the CI pictures.
5. **`settings-*-history.png`.** Only type changes. On Windows, several 12–13 px texts go to 14 px Body, and row
   metadata from 11–11.5 to 12 px Caption. Compare with the WO-11 run.

## What a person should hear (one sitting, VoiceOver and Narrator)

1. **History → a cleaned-up dictation → "What clean-up changed" → Changes.** Move to the text. You should hear the
   cleaned-up text, then for example: "I think we should go. Removed: Um, so, uh." With added words: "… Added: on."
   In Chinese: "我想说一下：明天开会。 删去：那个嗯、就是。" The caption below is still read as "Removed 3 words".
2. **Home → Activity card.** VoiceOver: one element, "Activity, last 22 weeks: 141 dictations on 63 days; most on
   Tuesday". Narrator: the same, then "image". There should be no squares and no "Less" or "More". Tab reaches the "?"
   under the grid. Narrator says "About Activity". Activating it opens the same sentence. The "?" appears only while the
   pointer is over the grid, or while it has keyboard focus (Windows) or is revealed by focus (macOS).
3. **Windows onboarding, step 2.** Tab into the tiles. Narrator should say "OpenRouter, Recommended, radio button,
   selected, 1 of 5", and the focus rectangle sits on the chosen tile. The Right arrow moves the choice to OpenAI and
   the key box below changes. Focus stays on the tiles, and Narrator says "OpenAI, selected, 2 of 5". One Tab leaves
   the group for the key box. Check the hover fill, and that no tile ever shows an accent fill or a circle.
4. **macOS onboarding, step 2.** Each tile reads "name, caption, selected, button". There is no "1 of 5" (see item 1).

## Deviations

- **Files outside the list:**
  - `macos/Sources/TypelessCore/ActivitySummary.swift`, `windows/src/TypelessCore/ActivitySummary.cs`, their tests and
    `testdata/activity-summary-cases.json` are new. The order asks for a core function with a fixture when the summary
    computes more than sums, and the busiest weekday does. I didn't put it in `UsageLedger`, which isn't my file.
  - `MenuPopover.swift` and `PopoverWindow.cs` changed. The state can't be forced from outside: `SessionController.state`
    is `private(set)`. The change is a snapshot-only property with no behaviour change, as the order allows.
  - `TranslationsJSON.swift` was regenerated by `i18n/check.py`.
- **`OnboardingWindow.cs` outside `ProviderTile`:** two lines of the key field (`key.Loaded`) and one field. Without
  them, choosing with the arrow keys would put the focus back on the key box after every press.
- **The heatmap's "?"** is beside the legend, not in the card's title. The text depends on how many weeks fit the
  width, which only the grid knows.
- Spoken-word cap: 12 words per list. The caption has no cap to copy, so this cap is my own reading of "capped like
  the caption".

## Compile and CI risks (Windows, unverified here)

- **`RadioButtons` layout.** I assumed the template's `ColumnMajorUniformToLargestGridLayout` reads
  `RadioButtonsColumnSpacing`. If that key doesn't exist, the default spacing applies: the tiles are a few px narrower
  or wider than the row, and the last one may clip. Check `onboarding-*-2.png` at default width. A header margin above
  the group (if any) would also show there. Fallback: the same `RadioButton` tiles in the old `Grid`, with
  `XYFocusKeyboardNavigation` and `TabFocusNavigation = Once`.
- **Overrides and templates.** The `FrameworkElementAutomationPeer` overrides (`GetChildrenCore` returning
  `IList<AutomationPeer>`, `IsControlElementCore`, `IsContentElementCore`, `GetAutomationControlTypeCore`,
  `GetClassNameCore`) and the template loaded with `XamlReader` (`TemplateBinding CornerRadius` and `Foreground` on
  `ContentPresenter`) are standard WinUI 3 APIs. I read them over but couldn't compile them.
- **`SnapshotState` and the extra windows.** `SnapshotState` is `init` on a `Window` subclass, set in an object
  initializer after the constructor, before `Open`. Each language opens two more popover windows. They are hidden, as
  the first one is.
- **`Dates.GetDayName((DayOfWeek)weekday)`.** Day names come from the UI culture's nominative form: "Dienstag",
  "mardi". The French string reads "surtout le mardi".
