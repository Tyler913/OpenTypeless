# Round 18 work orders (WO-103 onward)

*Judge 16a, 2026-12-22, from `../reviews/round-16a-judge.md` (3.15.0). Every order lands on macOS and Windows together
unless it says otherwise. The usual rules apply:*
- *Each new string gets its translations, and `python3 i18n/check.py` must pass.*
- *Run `dotnet test windows/tests/TypelessCore.Tests`.*
- *`Prompts.swift` / `Prompts.cs` stay byte-identical.*
- *No feature or setting is removed.*
- *Every old anchor, deep link and search title still lands (`testdata/settings-page-cases.json`, `settings-search-cases.json`).*
- *The CI pictures are the evidence, and that includes `trimmed.txt`, `wordbreaks.txt` and `layout.txt`.*

Version effect (owner's rule): fix-only is a **patch**. UI changes or a feature are a **minor**. A whole-UI or logic
rethink is a **major**, and nothing here is one.

**Fewer, bigger CI runs.** Each batch is built on one branch and its orders are committed one by one. Don't push
between orders of a batch. Run the Linux checks locally instead: `dotnet test`, `i18n/check.py`, the `scripts/ci`
unittests and `test_design_tokens.py`. Then push once, and CI runs once for the batch, pictures included. It merges as
one release. If batch A is small enough when B is ready, A and B may share one run and ship as 3.16.0, as 3.14 and
3.15 did.

Still open from before: WO-102 (the Ask and follow-up eval; needs the owner's key), WO-77 and WO-87 (both behind an
eval).

## Batches

| Batch | Release | Orders | One line |
|---|---|---|---|
| **A** | 3.15.1 (patch) | WO-103, WO-104 | The sidebar fits at the minimum size, with quiet group labels on Windows; small landings, search, History and CI fixes |
| **B** | 3.16.0 (minor) | WO-105, WO-106, WO-107, WO-108, WO-109 | Keys & modes as the modes family, with General and the send keys rebalanced; Home full width; AI providers shorter; onboarding hands over; History memoised |
| **D** | none (eval) | WO-102 (round 17) | Unchanged; owner's machine |

The order across batches is A → B. Within B, WO-105 touches Keys & modes, General and Recording & text. WO-106 touches
Home and the popover, WO-107 AI providers, WO-108 Onboarding and WO-109 History. They meet only in `i18n/strings.json`,
the settings index and the snapshot tools.

---

## Batch A: 3.15.1

### WO-103 — The sidebar fits, and its labels are quiet (patch, MF-1, MF-2)

**Why**
- At 860 × 540 the sidebar overflows on both apps.
  - macOS draws "App" and General under the status chip, and cuts the app's name to "OpenTypel…"
    (`SettingsWindow.swift:405-413`: a `safeAreaInset` with no background).
  - Windows hides AI providers and General behind the `PaneFooter` (`SettingsWindow.xaml.cs:104`), even when General is
    the page shown.
  - Evidence: `pr-118/*/en-light/narrow-en-general.png` and `pr-118/*/de-light/narrow-de-keys.png`. 3.13.2 fit.
- Windows' group labels are bare `NavigationViewItemHeader`s (`SettingsWindow.xaml.cs:437`). They're as big as the
  pages, and in the same colour.

**Done looks like**
- **Groups:** `[home, history] · Dictation [keys, recording, words, style, apps] · [ai, general]`. "Dictation" is the
  only label, and the last group is apart by the group gap alone. Both apps' `groups` / `GroupTitle` change; the
  "AI" / "App" strings stay in i18n only if something else uses them. ⌘/Ctrl+1…9 keep the same order.
- **Windows label:**
  - A `TextBlock` in the Caption role with `Ui.Secondary`, left edge on the items' text, its row at most 28 px.
  - Items are 36 px (`NavigationViewItemOnLeftMinHeight`), as in Windows 11 Settings.
  - It sits the same, relative to the items, as macOS's `Section` header.
- **macOS:** the bottom inset is drawn on `Surface.sidebar`, so a row can never draw under the chip. The app name keeps
  its whole width (no scroller at the minimum size in en/de/fr/zh).
- **CI:**
  - Both snapshot tools write `sidebar.txt` for every off-screen picture: `<picture>\t<lastRowBottom>\t<footerTop>`.
  - `check_snapshots.py` fails when the last row's bottom is below the footer's top, in any language or size.
  - `test_checks.py` gets a passing case and a failing case.
- **Acceptance:** `narrow-*-general.png` and `narrow-de-keys.png` on both apps show all nine pages above the chip. The
  name isn't cut. `default-en-general.png` (Windows) shows a small grey "Dictation".

**Kind / size** patch · S–M. **Files** both `SettingsWindow`s, `SettingsPages` group lists (and their test cases), both
snapshot tools, `check_snapshots.py`, `test_checks.py`, `docs/DESIGN.md` (sidebar paragraph).

### WO-104 — Small landings, search, History and CI fixes (patch, SF-6, SF-8, SF-9 minus the memo)

**Done looks like**
- **Panel:**
  - Ask's "Set a key ›" lands on Keys & modes › Dictation shortcut › Ask, as Home's tile does (`MenuPopover.swift:160`
    and the Windows tray popover).
  - **Fix** lands on the issue's anchor (`SetupIssue.anchor`), as Home's does (`MenuPopover.swift:251`, Windows twin).
- **Search:**
  - A result's path never breaks inside a page name: non-breaking spaces within the name, a break allowed only after
    " › " (macOS `SettingsWindow.swift` results; Windows already fits on one line at 432).
  - The permission row's index entry is titled "Microphone permission" (and "Accessibility permission" / "Keyboard &
    paste permission"), so "mic" no longer finds two plain "Microphone" results.
  - The search cases are updated.
- **Ask tile:** the caption "Set a key" loses its own "›", because the tile has one (`Components.swift:408`, Windows
  `Components.cs`).
- **History:**
  - "Follow-up to: …" is hidden while the Conversation section is shown under the answer. It still shows for a
    follow-up whose conversation has only itself (root deleted).
  - The footer's size reads "· 111 KB in all" under a chip (as now under All).
- **CI:**
  - `default-*` pictures and `layout.txt` are taken with every fold closed, as a user sees them. `linksOpen =
    UISnapshots.active` (`ShortcutPage.swift:475`) and its Windows twin open it only for `bottom-*` / `links-*`.
  - `summary.md`'s intro names the 3.15 pages (Keys & modes, Recording & text, Words, Style, AI providers) and the real
    landing picture (Recording & text › Microphone › Input device).
  - The README pictures: `readme_images.py` takes vocabulary.png from `opening-en-words.png` (the WO-100 report's
    suggestion), and the caption follows.

**Kind / size** patch · S. **Files** both popovers, `SettingsIndex` (both) and `settings-search-cases.json`, the macOS
search results view, both `Components`, both `HistoryPage`s, both `ShortcutPage`s, both snapshot tools,
`scripts/ci/check_snapshots.py` (summary text), `scripts/readme_images.py`, README, `i18n/strings.json`.

Batch A version: **3.15.1**.

---

## Batch B: 3.16.0

### WO-105 — Keys & modes is the modes family; send keys together; General is the App page (minor, SF-1, SF-2, SF-3)

**Why**
- Home shows six modes as peers. Keys & modes spreads them over four sections, under other names ("Edit selected text
  by voice › Command mode" vs "Edit selection", `ShortcutPage.swift:600-605`, `Components.swift:389`).
- Ask is Not set by default, with no quick picker.
- Links (power use) take the prime right column.
- "Press Return after inserting" (Recording & text) and the Send key (Keys & modes) are one job on two pages, and the
  Send key silently wins (`SessionController.swift:1903-1912`).
- General is three short cards, with Diagnostics under "Updates".

**Done looks like**
- **Keys & modes, left column:**
  - **Dictation shortcut**: Start dictating, Common keys, the Fn hint, unchanged.
  - Then a **Modes** section with one row per mode, in Home's order and under Home's names: Ask, Edit selection,
    Translate, Live preview, and Learn my style as a link row "On Style ›". A row shows:
    - the mode's glyph in its tile colour;
    - its name and one line of what it does;
    - its key chip (Ask, Edit selection's chord, Translate's chord);
    - its switch (not on Ask).
  - Each row's options go in a fold under it: Translate's target and switch key, Edit selection's switch key and
    Command mode's help. A row whose switch is turned on opens its fold once.
  - **Ask** gets Common keys like the dictation key: right ⌘ / right ⌥ / right ⌃ on macOS, and Right Ctrl / Right Shift
    / Right Alt on Windows, leaving out the dictation key. Plus Record.
- **Keys & modes, right column:**
  - How it works;
  - **Finish and send**: the Send key, then "Press Return after inserting" (moved from Recording & text › Inserting
    text), with the line "When a send key is set, it's pressed instead";
  - More shortcuts.
- **General:**
  - Preferences;
  - Settings file and sync;
  - Updates;
  - **Links** (moved from Keys & modes, unchanged inside);
  - **About & diagnostics** (Diagnostics and Show log, moved out of Updates).
  - Two columns, and each column is at least 0.5× the other at the default size.
- **Names are one per mode** on Home, the popover, Keys & modes and in search. The old titles stay as search aliases:
  "Command mode", "Edit selected text by voice", "Translation mode".
- **Landings:**
  - Every old anchor maps to its new place: the shared cases gain the moved rows.
  - Home's tiles land on the mode's row.
  - `?page=shortcut` still opens Keys & modes.
- **Acceptance:**
  - `default-en-keys.png` shows Modes in the first screen.
  - `layout.txt` for keys and general is within 2.5×, measured with folds closed (WO-104).
  - `default-en-general.png` has no empty half.
  - New pictures: `keys-modes-open-en.png` (Translate's fold open) and `shortcut-ask-set` taken via Common keys.
  - There's no new line in `trimmed.txt`.

**Kind / size** minor · L. **Files** both `ShortcutPage`s (and `CommandModeSection`, `TranslationSection`,
`LivePreviewSection`), both `GeneralPage`s, `Components` (`HomeMode` names), both `SettingsIndex`es and their cases,
`settings-page-cases.json`, both snapshot tools, `docs/DESIGN.md`, `i18n/strings.json`.

### WO-106 — Home uses a wide window (minor, SF-4)

**Done looks like**
- Over the same 1300 pt threshold as History (`HistoryWidth.wideWindow`), Home drops `PageFrame.maxWidth`
  (`HomePage.swift:33`). The hero and stats are at most 1200, centred, and the Modes grid goes 6 × 1 when each cell gets
  at least `minCell`.
- The panel's tiles and Home's tiles share one list. The panel keeps its Clean-up quick switch, and says why in the
  DESIGN paragraph.
- Pictures: `wide-en-home.png` (en-light-used) shows 6 × 1, and the default and narrow sizes are unchanged.

**Kind / size** minor · S. **Files** both `HomePage`s, `TileGrid` / `TileColumns`, `docs/DESIGN.md`.

### WO-107 — AI providers is shorter to read (minor, SF-5)

**Done looks like**
- **A spend line under the title:** "This month $0.41 · No limit ›", or "· Limit $5, $0.41 used ›". It lands on
  Spending. It uses the same figures as Home's "This month" (`UsageStore`), and isn't shown before the first priced
  dictation.
- **"Add a provider"** is a fold, closed by default, with its count ("14 more providers"). The title's **Add provider**
  menu is unchanged. Search and the Fix still land inside it: a landing opens the fold.
- Your providers' cards: the one in use is open, the rest closed (as now). Check this holds on both apps.
- **Acceptance:** `default-en-ai.png` shows the spend line (en-light-used). `bottom-en-ai.png` is at least a screen
  shorter than in 3.15.0 (`process.log` "scrolled to … DIP"). `crowded-en-ai.png` opens the fold, so the bounded list
  is still seen.

**Kind / size** minor · M. **Files** `AIProvidersPage.swift`, `ProvidersPage` (both), `ModelsPage` (both, spend
summary), both snapshot tools, `i18n/strings.json`.

### WO-108 — Onboarding hands over to the modes (minor, SF-7)

**Done looks like**
- Under the three key cards on "You're all set", there's one line: "More: Ask · Translate · Edit selection — set them up
  in Keys & modes ›". Each name is the mode's glyph and title.
- The link closes onboarding and lands on Keys & modes › Modes. "Start dictating" is unchanged.
- `onboarding-*-4.png` on both apps, with no new cut in de/fr.

**Kind / size** minor · S. **Files** `Onboarding.swift`, `OnboardingWindow.cs`, `i18n/strings.json`.

### WO-109 — History counts once per change (performance, SF-9)

**Why** `HistoryPage.swift:40-42` counts kinds and filters the whole list in `body`, inside a `GeometryReader`, so this
runs on every frame of a live resize. The Windows twin recounts on every refresh (`HistoryPage.cs:714`).

**Done looks like**
- Counts and the filtered list are kept, and worked out again only when `records`, the search's matches or the chip
  change. On macOS, a small `@StateObject` keyed on `history.revision`. On Windows, the existing refresh does it once.
- The selection lookup uses an id index, not `first(where:)` per update.
- A 10,000-record test, in both suites' style: a resize-like 60 updates with no data change do no counting (count the
  calls).
- No picture changes.

**Kind / size** performance (counts as part of the minor) · S. **Files** both `HistoryPage`s, both `History` stores (a
revision counter if there isn't one), the tests.

Batch B version: **3.16.0**.
