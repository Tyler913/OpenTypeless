# Audit, round 4: OpenTypeless 2.11.0, read from the code

*Judge, 2026-12-11. Branch `claude/evolution-round-4` = `main` at `aed004b` (2.11.0, PR #86). Paths are relative to
`macos/Sources/OpenTypeless/` (macOS), `windows/src/OpenTypeless/` (Windows) or the repository root where they start
with `docs/`, `scripts/` or `testdata/`.*

**How this round is judged.** CI renders every page to PNG, but the artifact host is blocked from this environment, so
**no round-4 picture has been seen**. The README pictures in `docs/images/` are from 2026-12-05, before round 3, and
are used only to orient (layout, density), never as evidence for 2.11.0. Every finding below is read from the code:
layout code, tokens (`DesignSystem.*`, `App.xaml`), translations, and the checks in `scripts/ci/`. Where a finding is
a layout estimate (widths added up from control metrics), it says so. Checks run here: `python3 i18n/check.py` (750
strings, 0 problems), `python3 scripts/ci/test_design_tokens.py` (19 tests, OK), the `scripts/ci` unit tests (67, OK).

## The short version

2.11.0 is a good release underneath: four features with shared fixtures on both platforms
(`testdata/app-link-cases.json`, `insertion-undo-cases.json`, `settings-transfer-cases.json`), the dark-mode switch
fixed with a tested token, the edit watcher off the main thread. What it added to the **screens** was added fast and is
the least finished UI in the app:

1. **History's action row no longer fits** once a dictation has a recording (the normal case: recordings are kept a
   month by default). The new **Redo clean-up** button is the fourth labelled control in a row that never wraps or
   shrinks. By my arithmetic it pushes **Delete out of the card on Windows at the default window size** and truncates
   labels on macOS at the minimum (and in German at the default). CI can't show it: its sample dictations have no
   recordings (finding 1).
2. **The new lists are long and monotone, and below the fold where CI never looks.** Providers now ends in "Other
   providers": 14–17 identical rows, each repeating one of four capability lines, each with a full-size **Add**. The
   Shortcut page gains ten link rows; on Windows that is ten separate cards with the same ↗ glyph. Every copy button is
   named "Copy link", so a screen reader can't tell them apart (findings 2, 3, 6).
3. **On macOS, delivery still asks other apps on the main thread**, where the hotkey's event tap also runs: up to
   about a second in which every key pressed anywhere on the Mac waits. Windows asks off its UI thread and runs its
   hook on a thread of its own. 2.11.0 bounded the macOS wait; it didn't move it (finding 7).
4. **Both apps write History and the usage ledger on the UI thread** several times per dictation, the cost the
   Windows settings store already documents as "a few to a few hundred milliseconds (antivirus)" (finding 8).
5. **Windows Home rebuilds itself on every History change**, about six times per dictation while the window is open
   (finding 9).
6. Small parity and copy drifts: the tray band's **Undo is drawn as ✕**, help text and DESIGN.md describe 2.10's
   Providers page, the link docs say `?strength=` where the code reads `?cleanup=` (findings 4, 5, 10).

None of this needs a new look. Round 3 made the main pages look finished. Round 4's job is to bring 2.11.0's additions
up to that bar, let CI see them, and take the remaining waits off the UI threads.

---

## Findings, ranked by user-visible impact

### 1. History's action row overflows once a dictation has a recording (both platforms; 2.11.0)

- **Where.** macOS `HistoryPage.swift:508-580`: one `HStack(spacing: 8)` of Copy, Re-transcribe, **Redo clean-up**
  (`RedoMenu`, `.fixedSize()`, `:538-540`, `:1007-1027`), the recording menu (`.fixedSize()`), `Spacer`, Delete;
  `.controlSize(.small)`, 16 pt side padding. Windows `Pages/HistoryPage.cs:1006-1090`: a `Grid` of `Auto | * | Auto`
  whose first column is a horizontal `StackPanel` (`Spacing = 8`) of Copy, Re-transcribe, **Redo clean-up**
  (`RedoMenu.Button`, a `DropDownButton`, `:1074`) and the recording `SplitButton`; Delete sits in the last `Auto`
  column.
- **Estimate (from control metrics, not seen).** The detail pane is the card minus History's list (32 %, clamped
  240–340, DESIGN §Window sizes).
  - Windows, default window: content ≈ 716 DIP → card ≈ 650 → list 240 → detail ≈ 410. The row wants ≈ 93 (Copy) +
    136 (Re-transcribe) + 156 (Redo clean-up with its chevron) + 72 (recording split button) + 3 × 8 + 32 padding +
    48 (Delete) ≈ **560**. A horizontal `StackPanel` in an `Auto` column never shrinks, so the Delete column is pushed
    past the card's edge and clipped. **Delete is likely unreachable at the default size in English.**
  - macOS, default: detail ≈ 452 pt; the row ≈ 422 in English, ≈ 465 in German ("Kopieren", "Neu transkribieren",
    "Erneut bereinigen"). At the minimum (detail ≈ 352) every language overflows; SwiftUI then truncates the two
    unfixed labels ("Neu tra…") because the menus are `fixedSize`.
- **Why CI can't see it.** `scripts/ci/run_snapshots.py:46`: the seeded dictations are "text, no recordings", so the
  pictures show Copy, Redo and Delete only, which fit. Re-transcribe and the recording menu are never rendered.
- **What good looks like.** Apple Mail's and Notes' toolbars, Windows 11 File Explorer's command bar: when room runs
  out, labels go first (icon-only, with a tooltip and an accessible name), then secondary commands move into a "More"
  menu. Never a clipped control.
- **Fix (WO-20).** Three tiers chosen by width on both platforms (labelled → primary labelled, the rest icon-only →
  all icon-only), Delete always visible; CI seeds one dictation with a recording (WO-19).

### 2. Providers → "Other providers": a long, monotone list below the cards (both platforms; 2.11.0)

- **Where.** macOS `SettingsPages.swift:803-813`, Windows `Pages/ProvidersPage.cs:66-82`. With OpenRouter set up, 17
  rows; with a typical two providers, 16. Each row is the name, one of **four** capability lines
  (`capabilityLine`, `SettingsPages.swift:859-863`, and its twin in `Pages/ProvidersPage.cs`) repeated down the list ("Clean-up
  only" eight times), and an **Add** button. On macOS the Add is regular size while every other button in a settings
  row is `.controlSize(.small)` (Export… and Import… in `SettingsFile.swift:108`, among others);
  and on Windows each row is its own card (`SectionBody` puts every row on a card), so 16 cards
  of about 62 px: roughly 1,000 px of identical rows.
- **What's wrong.** Round 3's finding 9 (one card on an empty page) is fixed by its opposite: a page that is mostly a
  catalogue. The rows carry no identity (no mark), the grouping the Add menu already has (`ProviderGroup.title`:
  "Speech-to-text and clean-up", "Clean-up", "Speech to text", "On this computer or your own server") is flattened
  into a repeated caption, and the set-up cards above them have no mark either, so the page has nothing to scan by.
- **Copy left behind.** The page's **?** still says "Only the providers you've set up are listed; add others with Add
  provider" (`SettingsPages.swift:789-790`; Windows has the same text in its page help). DESIGN.md §Providers says Add
  provider sits "under the cards on Windows" (`docs/DESIGN.md:237`); 2.11.0 moved it to the title on both.
- **What good looks like.** macOS Internet Accounts and Windows 11 "Email & accounts": the accounts you have first,
  then "Add account" as a short list of services, each with its mark; never a capability sentence per row.
- **Fix (WO-19).** The four groups as four small sections under their own titles, no per-row capability line; a 28 ×
  28 monogram tile (the Apps page's) before every provider name, set-up cards included; small Add buttons on macOS;
  the help text and DESIGN.md brought up to date.

### 3. Shortcut → Links: ten rows of monospaced text, ten identical "Copy link" buttons (both; 2.11.0)

- **Where.** macOS `SettingsPages.swift:664-722`; Windows `Pages/ShortcutPage.cs:250-297`. The switch, then ten rows
  (`AppLink.examples`, `TypelessCore/Automation.swift:93-97`): a summary as the row title, the link in monospaced
  `caption` and a copy button **beside** it.
  - Windows: ten separate cards (the `CardDivider`s are dropped by `SectionBody`, `UI/DesignSystem.cs:711-724`), every
    one with the same `OpenInNew` glyph.
  - At the minimum window (≈ 556 DIP / 640 pt of page), "Clean up the last dictation again: Polished" (de "Letztes
    Diktat erneut bereinigen: Ausgefeilt") and `opentypeless://redo-last?cleanup=polished` (≈ 270 px in caption mono)
    compete for one row; the title gets what's left and wraps or clips (estimate).
  - Every copy button's accessible name is "Copy link" (`SettingsPages.swift:694-695`, and the same name in `Pages/ShortcutPage.cs`):
    VoiceOver and Narrator read ten identical buttons.
  - macOS never clears its ✓: `copied = link` is set and never reset (`SettingsPages.swift:688`); Windows resets
    after 1.5 s.
- **What's wrong.** A power-user reference list takes more room on the Shortcut page than the shortcuts themselves,
  against DESIGN.md's own "Less on the page".
- **What good looks like.** Windows 11 Settings' `SettingsExpander` (a header row that opens onto child rows, each a
  title with a caption under it); macOS's disclosure rows in System Settings → Keyboard → Text Replacements.
- **Fix (WO-19).** The switch stays a row; the links go behind one disclosure ("Links for Shortcuts and scripts", the
  count at its end), collapsed by default and open in the snapshots. Each link row: the summary in `body`, the link
  under it in monospaced `caption`, the copy button at the end, named "Copy link: <summary>".

### 4. The tray band's Undo is a ✕ (Windows; 2.11.0)

- **Where.** `UI/PopoverWindow.cs:660`: `Command(Glyphs.Cancel, …)` for **Undo last insertion**; `Glyphs.Cancel` is
  `` ("dismiss", `UI/Glyphs.cs:46`). macOS uses `arrow.uturn.backward` (`Hotkey.swift:147`).
- **What's wrong.** An icon-only band of six commands, where the fifth is a ✕ beside Quit's power symbol, reads as
  "close the panel". It's the one place the two apps draw the same command with different meanings.
- **Fix (WO-20).** A Fluent Undo glyph (``) as `Glyphs.Undo`.

### 5. Copy and docs that still describe 2.10 or say something else (both)

- Providers' help and DESIGN.md:237 (finding 2).
- DESIGN.md:230 documents `redo-last?strength=…`; the parser reads `cleanup=` (`TypelessCore/Automation.swift:68`)
  and the Settings list shows `?cleanup=polished`. A user following the docs gets a link that does nothing.
- DESIGN.md:228 says Undo last insertion reads the field "off the main thread". On macOS it reads on the main actor
  (`SessionController.swift:1899-1903`, `FocusProbe.textAroundCursor`).
- The capsule says "turn it on in Settings → **Shortcuts**" (`SessionController.swift:2057`,
  `Session/SessionController.Automation.cs:295`); the page is called **Shortcut** on both platforms
  (`SettingsWindow.swift:16`, `UI/SettingsPage.cs:34`).

### 6. Below the fold is never captured (both)

- **Where.** `scripts/ci/check_snapshots.py:52-76`: every Settings picture is the page's first screen at three sizes.
  What sits below it has never been seen in CI on either platform: General's Microphone, Preferences, **Settings
  file** (2.11.0) and Updates with Copy diagnostics; Shortcut's **Links** (2.11.0) and Command mode; Providers' **Other
  providers** (2.11.0); Vocabulary & Style's Snippets, Writing style and Translation; Models' Spending; Apps' lower
  profiles. Round 3's candidate list already asked for "a scrolled General capture" (`work-orders/INDEX.md:177`).
- And History's full action row (finding 1): no sample dictation has a recording.
- **Fix (WO-19).** A `bottom-*` capture of the long pages (scrolled to the end, default size), a check that it differs
  from the top capture, and one seeded dictation with a short recording.

### 7. macOS asks other apps on the main thread at delivery, where the event tap runs (performance)

- **Where.** The hotkey's tap is on the main run loop (`Hotkey.swift:314-316`). At delivery, all on the main actor:
  `FocusProbe.focusedTarget()` (`SessionController.swift:1491`, budget 0.5 s, `FocusProbe.swift:31-70`), then
  `fitToCursor` → `FocusProbe.textAroundCursor()` (`:1598`, 0.3 s, `FocusProbe.swift:104-119`), then
  `FocusProbe.isCursorStill` inside `TextInserter.insert`'s `stillFits` (`:1510`, 0.15 s). Also `deliverEdit`
  (`:1271`), Paste last dictation (`:1797`) and Undo last insertion (`:1902`, 0.3 s).
- **Effect.** With an app that answers Accessibility slowly (a busy Electron app, a hung browser tab), up to ≈ 0.95 s
  per dictation in which the main thread is blocked: every key pressed anywhere on the Mac waits in the tap, the
  capsule's animation stops, and a long enough stall makes macOS disable the tap (`Hotkey.swift:351-370` re-enables
  it after the fact). 2.11.0 *bounded* these reads (before, `focusedTarget` alone could take 16 × 0.3 s); it didn't move
  them.
- **Windows** awaits the same probes off its UI thread (`Session/SessionController.cs:1630-1658`, 2007) and runs its
  keyboard hook on a thread of its own (`Input/HotkeyMonitor.cs:170`). So this is also a parity gap (I3).
- **Fix (WO-21).** The probes on a serial Accessibility queue, awaited with the same budgets; `stillFits` async.

### 8. History and the usage ledger are written on the UI thread (both; performance)

- **Where.** macOS `History.swift:247-253` (`save`: pretty-printed JSON, atomic write) from `create`/`update`
  (`:218-236`), `UsageStore.swift:27, 52` (`ledger.save`). Windows `Services/History.cs:311-323` (`File.WriteAllBytes`
  + `File.Move`) from `Create`/`Update`, `Services/UsageStore.cs:35, 67, 82`. `Session/SessionController.cs` calls
  `_history.Update`/`Create` 19 times; several run per dictation.
- **Effect.** Small files, usually a millisecond; but `Services/AppSettings.cs:1203-1207` records that writing a file
  on Windows "took from a few to a few hundred milliseconds (antivirus scans the new file)", which is why settings
  already save off the UI thread. History and the ledger never got the same treatment, on either platform.
- **Fix (WO-21).** A small write queue (latest write per file wins, a delete cancels what's pending for its folder,
  flushed at quit), the same on both, with unit tests in each core.

### 9. Windows Home rebuilds on every History change (performance)

- **Where.** `UI/Pages/HomePage.cs:64-66, 87, 104-118`: `_usage.Changed`, `_prices.Changed` and `_history.Changed` each
  enqueue `Render()`, which rebuilds every card but the Try-it card: the figures, the 30 trend bars, up to 371
  heatmap squares with their hover handlers, Spend and Recent. A dictation raises `History.Changed` on create, on every
  update and at the end; most of those change nothing Home shows. macOS diffs (SwiftUI), so it doesn't pay this.
- **Fix (WO-20).** Coalesce, and skip a render whose inputs haven't changed (a key over what Home draws).

### 10. macOS settings import reads the chosen file on the main thread, with no size limit (robustness, parity)

- `SettingsFile.swift:138` reads `Data(contentsOf:)` on the main actor; Windows reads off the UI thread and treats
  anything over 20,000,000 bytes as unreadable (`UI/Pages/GeneralPage.cs:344`). Picking a large JSON by mistake freezes the Mac
  app. **Fix (WO-21).**

### 11. Rhythm: most spacing on the pages is off the 4-point grid (both; craft) — not ordered this batch

- `Space` is a 4 pt grid (`DesignSystem.swift:173-181`), and the lint checks font sizes only. Counting `padding`/
  `spacing` literals in the macOS page files (SettingsPages, HistoryPage, HomePage, AppsPage, MenuPopover, Onboarding,
  ScratchpadWindow, SettingsWindow): **94 of 135** non-zero literals are off the grid (10 × 27, 6 × 24, 2 × 13,
  14 × 7, 3 × 5, …). Windows' pages: 52 of 82 (`Spacing = 6` × 24). Examples a designer would notice side by side:
  `ProviderCard`'s 14/11 header padding (`SettingsPages.swift:905-906`) against the form's own rows; History's 6 px
  icon-to-label gaps and 13/14 px icons on Windows (`Pages/HistoryPage.cs:1016-1060`, outside `IconSize`).
- Not a defect, and fixing it file by file risks the narrow layouts WO-11 settled. A candidate for batch 2: extend the
  lint to spacing in strict files, with a reasoned exception list, page by page.

### 12. The shared looks are still written out inline (both; maintainability) — not ordered this batch

- The text-field look is written three times on macOS (`Onboarding.swift:710`, `HomePage.swift:245`,
  `SettingsPages.swift:1989`), the soft selection twice (the sidebar and the Scratchpad), and the monogram lives
  privately in `AppsPage.*`. Round 3 planned to lift them into `DesignSystem.*` after batch 1 (`INDEX.md`, round 3
  rule 3). WO-19 makes the monogram shared; the rest is a batch-2 candidate with finding 11.

---

## Page by page, both platforms side by side

| Surface | macOS | Windows | Verdict for 2.11.0 |
|---|---|---|---|
| **Home** | Unchanged since 2.10.0: figures with the 30-day trend, today ring, Try-it hero, Activity, Spend, Recent (`HomePage.swift`). Recent's copy ✓ holds 1.2 s (`:637-640`), History's 1.5 s. | Same layout; rebuilds on every History change (finding 9). | Still the best page. Numbers snap when they change: a `numericText` transition (macOS) and in-place updates (Windows) would make the reward feel alive. |
| **History** | Round 3's empty state and toolbar; diff with the word gap. Action row overflows with a recording (finding 1). | Same, and the overflow likely clips Delete at the default size. | The one page 2.11.0 made worse. |
| **Menu-bar panel / tray flyout** | New "Today" line (caption, secondary, one line, `MenuPopover.swift:92-110`) and an Undo last insertion row with its shortcut (`undoLastButton`, `:212, 231`). Recent rows' right-click Redo menu. | Same Today line (`PopoverWindow.cs:407-427`); a sixth band button, drawn as ✕ (finding 4). | The Today line is exactly what round 3 asked for: one line of text, not a chart. Right-click-only Redo is hard to discover, which is acceptable for a power feature. |
| **General** | New "Settings file" section, Export… / Import… small buttons with a confirmation (`SettingsFile.swift:95-128`). | Same, with a size guard and off-thread read. | Fine and consistent; the Mac read is on the main thread (finding 10). Never captured (finding 6). |
| **Shortcut** | Links section (finding 3). | Ten link cards (finding 3). | Heaviest new UI; screen readers can't tell the copy buttons apart. |
| **Providers** | Other providers list; Add provider moved to the title (finding 2). | Same, sixteen cards. | Fills the page, but as a catalogue; stale help. |
| **Models, Vocabulary & Style, Apps** | Unchanged. The macOS dark-mode switch is now `switch.on` (#98989D on a #2C2C2E row, tested ≥ 4.5:1, `scripts/ci/test_design_tokens.py:347-349`) on every `RowSwitch`. | Unchanged; Windows' on-switch was already near-white ink. | Round 3's finding 11 closed, with a test. Good. |
| **Onboarding, Scratchpad** | Unchanged. | Unchanged. | — |
| **Capsule (HUD)** | Unchanged; the look is the owner's. New notices: "Links can't start dictation…" (with the wrong page name, finding 5), undo verdicts. | Same. | No defects found in the new states. |

## Performance and threading, both platforms

| Path | macOS | Windows | Gap |
|---|---|---|---|
| Hotkey / hook | `CGEventTap` on the **main** run loop (`Hotkey.swift:315`) | `WH_KEYBOARD_LL` on its own highest-priority thread (`Input/HotkeyMonitor.cs:170`) | macOS keys wait for whatever the main thread does |
| Focus and cursor probes at delivery | Synchronous on the main actor, budgets 0.5 / 0.3 / 0.15 s (finding 7) | `await`ed off the UI thread | Finding 7 (WO-21) |
| Edit watcher | Own serial queue, one read at a time (2.11.0, `EditWatcher.swift:66, 244-247`) | Own reads off-thread | Closed in 2.11.0 |
| Selection, cursor context, caret | Off the main thread with deadlines (DESIGN §Command mode, §Text around the cursor) | Same | — |
| Settings save | `UserDefaults` (cheap) | Debounced, off the UI thread (`AppSettings.cs:1203-1207`) | — |
| History / ledger writes | Main thread (finding 8) | UI thread (finding 8) | Both (WO-21) |
| Home redraw | SwiftUI diff | Full rebuild per change (finding 9) | Windows (WO-20) |
| Clean-up diff, export, storage size | Off the main thread | Off the UI thread | — |
| A stall that does happen | Not recorded anywhere | Not recorded anywhere | Neither app can tell the owner it hitched; `app.log` could (WO-21) |

## Robustness

- **Links reach the app from any web page.** Only `start` and `toggle` wait for "Let links start dictation"
  (`AppLink.opensMicrophone`, `TypelessCore/Automation.swift:31`; `SessionController.swift:2056`). `paste-last`
  pastes the last dictation into whatever has focus, which for a link opened by a web page is that browser
  (`SessionController.swift:2072-2080`); `redo-last` spends a clean-up request; `undo-last` sends ⌘Z / Ctrl+Z.
  Browsers ask before opening a custom scheme, so a user has to click Allow, but a page that asks for that click can
  then read back the user's last dictation from its own text box. **An owner decision**, not ordered: putting
  `paste-last`, `undo-last` and `redo-last` behind the same switch would change a behaviour he just shipped.
- Settings import (finding 10).
- `SettingsTransfer`, `InsertionUndo` and `AppLink` each have a shared fixture read by both test suites: good.

## Parity gaps (2.11.0)

| Item | macOS | Windows |
|---|---|---|
| Undo in the panel | `arrow.uturn.backward` | ✕ (`Glyphs.Cancel`) |
| Links' rows | One section, rows divided | Ten cards, one glyph repeated |
| Delivery probes | Main thread | Off the UI thread |
| Settings import | Main thread, no limit | Off the UI thread, 20,000,000-byte limit |
| Copy ✓ on a link | Never clears | Clears after 1.5 s |
| Page entrance | None | `EntranceThemeTransition` 24 px (`UI/SettingsWindow.xaml:48-52`) |
| Home redraw | Diffed | Rebuilt |

## What this means for the scores

Read in `../scorecard.md`, "Round 4 baseline". In short: D1 rises for four real features with shared fixtures, A1 for
the edit watcher off the main thread, E5 for the Today line; E7 falls for the action row, J1 for three docs that now
say the wrong thing. The settings pages hold: the dark switches and the filled Providers page are real gains, but the
new lists are heavy and have never been seen.

## What I'll check in the round-4 reviews

- **WO-19:** `bottom-*` pictures exist for the listed pages and differ from the top ones; the Providers page shows four
  group sections with monograms and no repeated capability line; the Links disclosure; ten distinct copy-button names;
  the seeded recording makes History's detail show Re-transcribe and the recording menu.
- **WO-20:** the action-row tiers (code, and the report's width arithmetic in en/de/fr at the minimum and default
  sizes); `Glyphs.Undo` in the band; the motion items each tied to a `Motion` token and switched off under Reduce
  Motion / animation effects off; Windows Home's render count per dictation.
- **WO-21:** every delivery-time probe `await`ed off the main thread on macOS with unchanged budgets; History and
  ledger writes through the queue on both, its tests in both cores; the stall line in `app.log` on both, never with
  dictated text.
- Every order: `python3 i18n/check.py`, `python3 scripts/ci/test_design_tokens.py`, the `scripts/ci` tests, the
  prompts' SHA-256 unchanged, `dotnet test` and both builds green in CI. Read the diff against the owned files.
- If the orchestrator can get pictures, the round-4 UI scores get re-read from them, up or down.
