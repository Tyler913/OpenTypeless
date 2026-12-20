# Round 14 work orders (WO-67 onward)

*Judge 14a, 2026-12-20, from `../reviews/round-14a-judge.md` (3.3.0). Every order lands on macOS and Windows together
unless it says otherwise. Usual rules apply. Each new string gets its translations, and `python3 i18n/check.py` must
pass. Run `dotnet test windows/tests/TypelessCore.Tests`. `Prompts.swift`/`Prompts.cs` stay byte-identical, and any
prompt change comes with an eval run from `eval/`. No feature is removed. The CI pictures are the evidence.*

Version effect (owner's rule): fix-only is a **patch** (3.3.x). UI polish or a feature is a **minor** (3.x.0).

## Priority and parallel groups

| Pri | Order | Kind | Size | Runs in parallel with |
|---|---|---|---|---|
| 1 | WO-67 Captions and trims | patch | S | 68–72 |
| 2 | WO-71 Providers: safe Remove, aligned fields | patch | S | 67–70, 72 |
| 3 | WO-69 History from the keyboard, Undo for delete | minor | M | 67, 68, 70–72 |
| 4 | WO-68 Undo for removals in Vocabulary & Style and Apps | minor | S | 67, 69–72 |
| 5 | WO-70 HUD device name, panel caption, Scratchpad titles | patch | S | 67–69, 71, 72 |
| 6 | WO-72 CI: live wide size, wider fit probes | CI | S | 67, 68, 71 (its probe lines in History/Scratchpad go in after 69/70, or as a one-line rebase) |
| 7 | WO-73 Long-dictation eval and one default model (was WO-57) | minor | M | all; needs an OpenRouter key to run |
| 8 | WO-74 Clean up long dictations while still recording | minor (perf) | M | 67–73 |
| 9 | WO-75 Ask by voice | minor (feature) | L | after 69, 70 (touches HUD/SessionController) |
| 10 | WO-76 Sync vocabulary, snippets and profiles through a folder | minor (feature) | L | after 68 (Style/Apps) |
| 11 | WO-77 Code-aware names in editors (behind an eval) | minor | M | after 73 (eval tooling) |

**Shared files.** WO-67…71 touch different source files; WO-72 adds one `.fitProbe` modifier line in files WO-69/70 own (rebase onto them). The only shared files are `i18n/strings.json` and its
generated `macos/Sources/TypelessCore/TranslationsJSON.swift`. Each order adds only new keys. Whichever order merges
later rebases, runs `python3 i18n/check.py` (which regenerates the Swift file), and commits the result. WO-67 changes
existing strings ("30 %"), so merge it first if two are ready at once.

---

## WO-67 — Captions and trims (patch)

**Problems and evidence**

1. Windows fr narrow Home caption breaks inside "$US": "Nettoyage 0,14 $U / S" (`windows/fr-dark/narrow-fr-home.png`;
   Windows `fr-dark/wordbreaks.txt`; 3rd round). `HomePage.cs:790` calls `ListLine.WrappingBetweenItems`, which turns
   every space in an item into a no-break space, so "Nettoyage 0,14 $US" is one unbreakable run wider than the
   ~110 px column. WO-65 fixed `SplitLegend`, not this caption.
2. macOS Models clean-up row cuts its price: "In $0.825 · Out $4.13 / 1M t…" (`macos/en-light/default-en-models.png`).
   `ModelsPage.swift:484-489` sets the detail to `lineLimit(1)`. Windows wraps it.
3. "Lower volume: to 30 % while you speak" and the Other audio help text. en, zh, ja and ko write "30%" with no space.
   es, fr, de, ru and pt keep the space and are correct (`i18n/strings.json` ~7895–7905 and the caption key).
4. Windows en General: "Save to Scratchpad when there's nowhere to / type" orphans one word beside a 40 px switch
   (`windows/en-light/default-en-general.png`). macOS fits the title on one line in the same column width.
5. Windows sidebar attention dot (Providers) is Fluent's 4 px `AttentionDotInfoBadgeStyle`. It is barely visible next
   to the 8 px status-chip dot and macOS's 8 px dot (`windows/en-light/default-en-providers.png`).
6. Windows shows "On keyboard layouts such as German or French, Right Alt is AltGr…" on a US layout, in Shortcut and
   in onboarding step 3 (`windows/en-light/default-en-shortcut.png`, `onboarding-en-3.png`).

**Done looks like**

1. `WrappingBetweenItems` (both cores, `ListLine.swift`/`ListLine.cs`) keeps each **amount** whole. "0,14 $US"
   stays together, with the no-break space or narrow no-break space inside it. The space between a label and its
   amount becomes an ordinary space, so the line can break as "Nettoyage / 0,14 $US". Labels with a hyphen keep the
   word joiner. Shared case in a new `testdata/list-line-cases.json` (or the existing ListLine tests): an input, plus
   the positions where a break is allowed.
2. The macOS Models step row's detail may take 2 lines (`lineLimit(2)`, `fixedSize(vertical)`), as on Windows. Add a
   `.fitProbe` to that detail and to the Speech-to-text row's detail, so `trimmed.txt` covers them.
3. en/zh/ja/ko strings use "30%". Add an `i18n/check.py` rule: in en, zh-Hans, zh-Hant, ja and ko, `\d %` is a
   problem. fr/de/es/ru/pt are left alone.
4. Find why the Windows row title wraps at about 290 px when the switch needs about 50. It is probably the title
   column's `MaxWidth` or the `RowFit` share in `UI/DesignSystem.cs`. Let a title take everything but the control's
   width plus `Sheet.ControlGap`. No en/de/fr title in `default-*-general.png` may end with a single-word line, unless
   its own width forces that.
5. The Windows attention dot is 8 × 8 in `Brand.WarningBrush`, as on macOS (`SettingsWindow.xaml.cs` ~617-623): an
   `Ellipse` in the item's content, or an InfoBadge with explicit Width/Height.
6. Show the AltGr note only when the active keyboard layout has AltGr: `GetKeyboardLayout` plus a check that
   `VkKeyScanEx` maps a character to Ctrl+Alt. Shortcut and onboarding use the same check.

**Files** `macos/Sources/TypelessCore/ListLine.swift`, `windows/src/TypelessCore/ListLine.cs`, shared test data and
both ListLine tests; `windows/src/OpenTypeless/UI/Pages/HomePage.cs` (only if the call changes);
`macos/Sources/OpenTypeless/ModelsPage.swift`; `windows/src/OpenTypeless/UI/DesignSystem.cs`;
`windows/src/OpenTypeless/UI/SettingsWindow.xaml.cs`; `windows/src/OpenTypeless/UI/Pages/ShortcutPage.cs`,
`windows/src/OpenTypeless/UI/OnboardingWindow.cs` (the AltGr check, with a helper in `windows/src/OpenTypeless/Input/`);
`i18n/strings.json`, `i18n/check.py`.

**Acceptance** Windows `fr-dark/wordbreaks.txt` is empty, and `narrow-fr-home.png` reads "Nettoyage / 0,14 $US".
`macos/en-light/default-en-models.png` shows "/ 1M tokens" whole. macOS `trimmed.txt` lists the Models detail if it is
ever cut. `i18n/check.py` passes with the new rule. Windows `default-en-general.png` shows the Scratchpad title on one
line. The CI Windows runner (US layout) shows no AltGr note.

**Expected effect** Windows Home +0.25, macOS Models +0.25, General +0.25 on Windows.

---

## WO-68 — Undo for removals in Vocabulary & Style and Apps (minor)

**Problem** A vocabulary term's ✕, a learned term's ✕, a snippet's ✕ and an app profile's Remove act at once, with
no way back (`StylePage.swift:759` `remove(at:)`, `AppsPage.swift:458`, the Windows twins `StylePage.cs`,
`AppsPage.cs:426`). Also, the vocabulary's ✕ is pale until hover, while the learned list's ✕ is dark on macOS
(`macos/en-light/crowded-en-style.png`). The same page draws two different delete affordances.

**Done looks like** After a removal, an inline "Removed “Neovim” · Undo" line appears in the list's foot. It is the
same shared component on every list (one per page at a time; the newest replaces older ones) and lasts 8 s or until
the next edit. Undo puts the item back at its old index. ⌘Z / Ctrl+Z while the page has focus does the same. For an
app profile, Undo restores the whole profile, including its preferences text. Every ✕ on the page has the same
resting colour (the secondary glyph colour, ≥ 3 : 1 against the sheet) and goes darker on hover.

**Files** `macos/Sources/OpenTypeless/StylePage.swift`, `macos/Sources/OpenTypeless/AppsPage.swift`,
`windows/src/OpenTypeless/UI/Pages/StylePage.cs`, `windows/src/OpenTypeless/UI/Pages/AppsPage.cs`. The foot
component goes in a **new** file, `macos/Sources/OpenTypeless/UndoFoot.swift` / `windows/src/OpenTypeless/UI/UndoFoot.cs`,
so it doesn't touch the DesignSystem files that WO-67 owns. `i18n/strings.json` (new keys only).

**Acceptance** A unit or core test for restoring at the index: a pure `UndoableRemoval<T>` in TypelessCore, with
remove, undo and expiry. A snapshot `crowded-en-style-undo.png` on both apps shows the foot after one removal. Add it
to `check_snapshots.py`'s inventory, coordinating with WO-72: WO-68 adds only the name.

**Expected effect** Vocabulary & Style +0.25, Apps +0.25.

---

## WO-69 — History from the keyboard, and Undo instead of a confirm (minor)

**Problem** macOS History's list is a `ScrollView` + `LazyVStack` of `Button`s (`HistoryPage.swift:424-475`). ↑/↓
does nothing, and neither do ⌫, ⌘C or Return. The owner checks History daily. Windows' `ListView` moves with the
arrows but has no Delete key or Ctrl+C on the list. On both, Delete asks "Delete this dictation?" in a dialog
(`HistoryPage.swift:856`), where the rest of the app uses Undo.

**Done looks like**

- macOS: the list takes the keyboard focus when clicked (and with ⌘↓ from the search field). ↑/↓ moves the
  selection across day sections and scrolls it into view (`ScrollViewReader`). ⌥↑/⌥↓ or Home/End go to the first or
  last item. ⌘C copies the selected dictation's text. ⌫ / ⌘⌫ deletes it. Space plays or pauses the recording. Esc in
  the search field clears it, then gives focus back to the list. Use `.focusable()` + `.onMoveCommand` +
  `.onKeyPress` (macOS 14+), as `ScratchpadWindow.swift:270-272` already does for notes.
- Windows: Delete and Ctrl+C on the `ListView` (`KeyboardAccelerator`s on the list), and Space to play.
- Both: Delete removes at once and shows "Dictation deleted · Undo" in the detail's floating bar for 8 s. Undo puts
  the record and its audio back. Delete the files only when the Undo expires or the app quits, so nothing is lost if
  the app crashes in between: move the audio to a `Trash/` subfolder, which is emptied at launch. The confirm dialog
  goes.

**Files** `macos/Sources/OpenTypeless/HistoryPage.swift`, `macos/Sources/OpenTypeless/History.swift`,
`windows/src/OpenTypeless/UI/Pages/HistoryPage.cs`, `windows/src/OpenTypeless/Services/History.cs`,
`i18n/strings.json` (new keys).

**Acceptance** A core or service test: deleting and then undoing restores the record and its audio path, and an
expired delete removes the files. CI picture `history-deleted-en.png` (en-light-used) with the Undo bar. The report
lists every key that works, per platform.

**Expected effect** History +0.5 on macOS, +0.25 on Windows.

---

## WO-70 — HUD device name, panel caption, Scratchpad titles (patch)

**Problems and evidence**

1. Windows no-sound line: "No sound from Microphone (…k(R) Audio)" (`windows/en-light/hud-nosound.png`).
   `VoiceActivity.DisplayName(limit: 24)` cuts by character count. "Microphone (Realtek(R) Audio)" is the most common
   Windows name, and the cut leaves out the vendor.
2. The panel's Translate tile says "→ English", but Home's Translate tile says "Fn + ⇧" (`*/en-light/popover-en.png`
   vs `wide-en-home.png`). Edit selection shows its keys in both places.
3. The Scratchpad sidebar cuts short titles at one line: "Call Sam back about the contr…" (Windows `trimmed.txt`,
   zh/de/fr; `macos/zh-light/scratchpad-zh.png`). A note's title is all you have to find it.

**Done looks like**

1. `displayName` (both cores) first simplifies the name. The forms "Microphone (X)", "Microphone Array (X)",
   "Headset Microphone (X)" and "Mikrofon (X)" become "X" without the generic words. Then "(R)" and "(TM)" are dropped
   ("Realtek Audio"). Only after that is the name middle-cut, at 32 characters. Windows' text `MaxWidth` follows the
   capsule's width (`HudWindow.cs`), not a fixed 290. Shared cases go in `testdata/voice-activity-cases.json`
   (`displayName` section): Realtek, "Microphone Array (Intel® Smart Sound Technology for Digital Microphones)",
   "MacBook Pro Microphone" (unchanged), "AirPods Pro", and a 60-character USB name.
2. The panel's Translate tile caption is "Fn + ⇧ · English" (keys first, then the target). If that is too long at
   340 wide, use the keys alone, the same as Home and Edit selection. The target can go in the tooltip.
3. Scratchpad list titles may take 2 lines (`lineLimit(2)`), with the date line under them. The row grows with them.

**Files** `macos/Sources/TypelessCore/VoiceActivity.swift`, `windows/src/TypelessCore/VoiceActivity.cs`,
`testdata/voice-activity-cases.json`, both LatencyTests (name tests), `windows/src/OpenTypeless/UI/HudWindow.cs`,
`macos/Sources/OpenTypeless/MenuPopover.swift`, `windows/src/OpenTypeless/UI/PopoverWindow.cs`,
`macos/Sources/OpenTypeless/ScratchpadWindow.swift`, `windows/src/OpenTypeless/UI/ScratchpadWindow.cs`.

**Acceptance** `windows/*/hud-nosound.png` reads "No sound from Realtek Audio · Change". The scratchpad entries are
gone from Windows `trimmed.txt`. The popover pictures show the keys on Translate. Shared name cases pass on both.

**Expected effect** HUD +0.25 on Windows, panel/scratchpad +0.25.

---

## WO-71 — Providers: safe Remove, aligned fields, honest key placeholder (patch)

**Problems and evidence**

1. Remove (`ProvidersPage.swift:381` → `settings.removeProvider`, `ProvidersPage.cs:369`) deletes the provider and
   its key from the Keychain or Credential Manager at once, with no confirmation and no Undo.
2. In an open provider, the API Key field starts at x≈463 and is 140 wide, while Base URL starts at x≈372 and is 300
   wide. That's two edges and two widths in one group (`*/en-light/default-en-providers.png`).
3. The empty key's placeholder "sk-or-v1-…" looks like a masked saved key, especially on macOS where the placeholder is
   dark. Models says "OpenRouter has no API key yet" in the same run.

**Done looks like**

1. Remove shows "Removed OpenRouter · Undo" in the provider card's place for 10 s. Use WO-68's component if it has
   landed, or a local copy that is later swapped for it. The key is deleted from secure storage only when that time
   runs out. Undo restores the provider row, its key and its base URL.
2. Key and Base URL share one leading edge and one width (the wider of the two, capped at 360), with Paste to the
   right of the key field. Both use one `CardRow` field layout.
3. The placeholder says "Paste your API key" ("粘贴 API Key"…). A saved key shows as "•••• 3f9a" (the last 4
   characters) in the normal text colour, with a "Saved" check. A field with nothing saved never shows key-like text.

**Files** `macos/Sources/OpenTypeless/ProvidersPage.swift`, `macos/Sources/OpenTypeless/Settings.swift`
(`removeProvider`: deferred delete), `windows/src/OpenTypeless/UI/Pages/ProvidersPage.cs`,
`windows/src/OpenTypeless/Services/AppSettings.cs`, `windows/src/OpenTypeless/Services/Credentials.cs` (deferred
delete), `i18n/strings.json` (new keys). Onboarding's key field (`Onboarding.swift`, `OnboardingWindow.cs`) uses the
same placeholder, so it's in this order too.

**Acceptance** In `default-en-providers.png` the two fields' left edges are within 1 px on both apps. The empty field
reads "Paste your API key". A test that a removed provider's key still exists until expiry, then doesn't (Windows
`Credentials` behind an interface; macOS with a fake keychain).

**Expected effect** Providers +0.5 on both apps.

---

## WO-72 — CI: live wide pictures and wider fit probes (CI)

**Problems** (1) All three live runs report `wide-en-home.png`/`wide-en-history.png` at 677 px instead of 1000. The
CI screen's visible frame is shorter than the window, but the message says a minimum height "pushed the window
taller" (`scripts/ci/check_snapshots.py:321,330`). (2) macOS `FitProbe` covers settings rows, mode tiles and Apps
rows only. The Models detail cut and the Scratchpad titles went unreported.

**Done looks like** Live wide windows are sized to `min(1000, visibleFrame.height)`. The checker compares against the
size the app wrote to a `window-sizes.txt` (as Windows does) and says "shorter/taller" correctly. `.fitProbe` is added
to the Home Recent rows (expected trims are tagged `expected` and listed separately, as Windows' dictation previews
should be). Also to History list rows (tagged expected), the Scratchpad list titles, the panel's Recent rows and the
HUD's notice line. Windows `trimmed.txt` likewise marks dictation previews, which must be trimmed, as `expected` and
lists them apart. That way the 50 real-looking entries per dark scenario stop hiding real trims.

**Files** `macos/Sources/OpenTypeless/UISnapshots.swift`, `macos/Sources/OpenTypeless/FitProbe.swift`, probe calls
in `HomePage.swift`, `HistoryPage.swift` (one modifier per row; coordinate with WO-69 by adding only the modifier),
`ScratchpadWindow.swift` (same, with WO-70), `HUD.swift`; `windows/src/OpenTypeless/UI/UISnapshots.cs`;
`scripts/ci/check_snapshots.py`, `scripts/ci/run_snapshots.py`, `scripts/ci/test_checks.py`.

**Acceptance** No "pushed the window taller" for the live wide pictures. `summary.md` shows "Trimmed (unexpected)" and
"Trimmed (expected: dictation previews)" per scenario, on both apps.

---

## WO-73 — Long-dictation eval and one default model (minor; was WO-57)

Unchanged from `round-13.md` WO-57, still open. Onboarding sets `google/gemini-3.1-flash-lite`
(`Onboarding.swift:43`, `OnboardingWindow.cs:51`), while `defaultChatModel` is `google/gemini-3.8-flash`
(`Providers.swift:139`, `Providers.cs:171`). Deliver `eval/polish-long.json` (12–20 cases, 1,000–6,000 characters,
zh/en/mixed, self-corrections across segment boundaries), `--segmented` in the eval CLI, a dated Dec 2026 table in
`eval/README.md`, and one default, pinned by a core test. The worker writes the set and the CLI. The orchestrator or
the owner runs it with `--budget-usd 1`.

**Files** `eval/*`, `macos/Sources/OpenTypeless/PolishEval.swift`, `windows/src/OpenTypeless.Cli/*`,
`Onboarding.swift`, `OnboardingWindow.cs`, `Providers.swift`, `Providers.cs`, `testdata/polish-guard-cases.json`.

**Expected effect** Accuracy +0.5.

---

## WO-74 — Clean up long dictations while still recording (minor, latency)

**Problem** For a long dictation (the owner's thousands of characters), `SegmentedPolish` starts at release. Parts
whose transcript has been final for minutes then wait together with the last part. The STT side already works ahead
(chunks cut at pauses, a speculative tail).

**Done looks like** While recording, once the chunk transcripts hold more than one segment's worth of settled text
(the segment boundaries `SegmentedPolish` would choose, ending before the last chunk), that segment's clean-up is
started with the same request it would get at release: the same neighbour context, the strength, the app layout of
the app focused when recording started, and the vocabulary. At release, a pre-cleaned segment is reused only if its
transcript slice and every input to its request are byte-identical to what release would send. Otherwise it is
thrown away (and counted as billed). Only the remaining segments, and the joined layout pass if one is used, run
after release. Off when a spend limit is near (`SpendLimit`), when the user cancels (Esc throws away the early
answers), and for recordings under 60 s.

**Files** `macos/Sources/TypelessCore/SegmentedPolish.swift`, `windows/src/TypelessCore/SegmentedPolish.cs`, a new
`EarlyPolish.swift/.cs` in TypelessCore, both `SessionController`s (a hook from chunk results), shared cases
`testdata/early-polish-cases.json` (when to start, when to reuse, when to throw away), History details ("Clean-up:
0.6 s after release, 3 of 4 parts ready early"). No prompt change.

**Acceptance** Shared cases pass on both. On a replay of the 2,915-character fixture through the pipeline with a
fake polish client (latency 1.5 s per part), the time from release to text drops from about the part count × max
concurrency to about one part. Report the measured numbers. No change to the output text for the same inputs (a
golden test).

**Expected effect** Performance +0.25 and the owner's long dictations land seconds sooner.

---

## WO-75 — Ask by voice (minor, feature)

**Why** Wispr Flow's Command Mode and Typeless' "ask" answer a spoken question with an LLM. We only edit a selection
(`SelectionCommand`). People dictate questions ("what's the git command to undo the last commit") and then paste them
into a chat window to get the answer.

**Done looks like** A new shortcut, **Ask** (Shortcut › More shortcuts, not set by default; the panel gets a tile only
if the shortcut is set). Hold it and speak. The answer streams into a HUD card above the capsule, 3 lines visible and
scrollable to 12, with **Insert**, **Copy** and **Open in Scratchpad**. Esc closes it. Nothing is ever inserted
automatically. With text selected, the question is about the selection (the selection goes in the request, as with
Edit selection). It uses the clean-up provider and model. History keeps it as a dictation with a "Question" badge and
the answer in its details. The new `baseAskPrompt` is byte-identical in both `Prompts` files and pinned by a SHA in
`testdata/prompt-variant-cases.json`.

**Eval plan** `eval/ask-cases.json` (≥ 30 cases, en/zh/de/fr): questions with `mustContain` facts, requests with a
selection ("summarise this", "translate this to German"), and refusals of nothing. Every answer is checked to be
plain text in the asked language, under N words unless asked for more, and free of the stock phrases. Run it with
`--eval-polish --ask` on two models, with the table in the README.

**Files** `Prompts.swift`/`Prompts.cs`, a new `AskCommand.swift/.cs` in TypelessCore, `Shortcuts.swift/.cs`, both
`SessionController`s, `HUD.swift`, `HudWindow.cs`, both `ShortcutPage`s, `MenuPopover.swift`, `PopoverWindow.cs`,
History detail, `eval/ask-cases.json`, `eval/README.md`, `i18n/strings.json`, `testdata/prompt-variant-cases.json`.
`hud-answer.png` on both apps.

**Expected effect** Features +0.5.

---

## WO-76 — Sync vocabulary, snippets and app profiles through a folder (minor, feature)

**Why** Wispr Flow syncs the personal dictionary across devices. The owner uses both apps. Today, moving vocabulary
between them is a manual export and import.

**Done looks like** General › Settings file › **Sync folder…**: pick any folder (iCloud Drive, OneDrive, Dropbox,
Syncthing). The app writes `OpenTypeless-sync.json` there. It holds vocabulary (with pairs), snippets, learned terms,
app profiles (by app name plus macOS bundle ID and Windows exe), clean-up preferences, and nothing secret (no keys).
It merges entry by entry, each entry with an id, `updatedAt` and a tombstone on delete, last writer wins per entry.
It merges on launch, on change (debounced 2 s) and when the file changes (FSEvents / `FileSystemWatcher`). Conflicts
never drop an entry silently: both values are kept, the newer one is applied, and the change shows in a
"Synced: 3 added, 1 updated" line under the row. The format is shared and versioned.

**Files** a new `SyncFolder.swift`/`SyncFolder.cs` in TypelessCore, `testdata/sync-cases.json` (merge, tombstone,
clock skew, a half-written file, unknown fields kept), `SettingsTransfer.swift/.cs` (reuse its shapes), both
`GeneralPage`s, `Settings.swift`, `AppSettings.cs`, `i18n/strings.json`.

**Acceptance** Shared merge cases pass on both. Round trip: macOS writes, Windows reads, and the result equals the
union. Atomic write (temp file + rename), with `SafeFile`.

**Expected effect** Features +0.5 (both), Vocabulary & Style +0.25.

---

## WO-77 — Code-aware names in editors (minor, behind an eval)

**Why** Wispr Flow tags files and variables when dictating into Cursor or Windsurf. The owner dictates code requests
("refactor the handleSubmit function"). We already send the text around the cursor to spell names.

**Done looks like** When the front app is a code editor or an AI IDE (VS Code, Cursor, Windsurf, JetBrains, Xcode,
Zed, Terminal apps: the existing `TextLayout` lists), identifiers seen in the context ("handleSubmit",
`user_id`, `App.tsx`) are kept exactly and wrapped in backticks when the app's layout is chat-like (`code` hint).
File names become `@App.tsx` only in Cursor and Windsurf chats. This is a prompt addition: a variant piece like the
layout notes, SHA-pinned.

**Eval plan first** `eval/polish-code.json` (≥ 25 cases with `context`): identifiers in camelCase, snake_case and
paths, and a word that isn't an identifier and must stay plain. `mustContain` "`handleSubmit`", plus
`mustNotContain` cases for false tags. Ship only if the holdout set doesn't regress and the code set passes ≥ 90 %
on the default model.

**Files** `Prompts.swift`/`Prompts.cs` (a variant piece), `TextLayout.swift/.cs`, `eval/polish-code.json`,
`eval/README.md`, `testdata/prompt-variant-cases.json`.

**Expected effect** Accuracy +0.25 for code dictation.
