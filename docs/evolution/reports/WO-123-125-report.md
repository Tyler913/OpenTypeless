# WO-123 – WO-125 report: one layout for the modes, your own modes (engine and screens)

Branch `claude/r20-c`, based on `e45f0a07` (judge 17a, round-20 orders). Batch C (meant to ship as 3.18.0; the version
isn't bumped here). One commit per order, plus one that removed build scratch files committed by mistake with WO-124.

Swift can't be built here, so **CI is the first compile of every Swift change**. The Windows app was type-checked on Linux
with the stub targets (`-t:Compile`). `Prompts.swift`, `Prompts.cs` and `AudioRecorder*` are untouched:
`git diff origin/main -- '*AudioRecorder*' '*Prompts.swift' '*Prompts.cs'` prints nothing.

## WO-123: the modes family has one layout (`21283ca3`)

- `RowFit` gets a family: `FamilyRow` / `familyStacks`. The rows of one card stack their controls together, or none of them
  does. Shared cases in `testdata/row-fit-cases.json` (`familyStacks`), read by both suites.
- macOS `DesignSystem.swift`: `RowFamily` (an observable that collects each member's fit and says whether the family
  stacks) and `ControlsSpread` (keys at the text's edge, the switch and chevron at the row's trailing edge, so every
  switch in the card lines up). Windows `DesignSystem.cs`: `RowFamily`, and `CardRow.MeasureOverride` with
  `ControlSpread`, the same rules.
- Keys & modes › Modes: Ask's, Edit selection's, Translate's and the custom modes' rows are one family. A switch with no
  fold keeps the chevron's room, so it ends where the others do. Hidden links in a row take no width. There's a new
  `tapOnceLine` string.

## WO-124: your own modes, the engine (`4048b937`, then `a8dde4a7`)

- **Core** (`CustomModes.swift` / `.cs`, `testdata/custom-mode-cases.json`): there can be at most 6 modes. Names are at
  most 24 characters and instructions at most 1,500. The core does validation (empty, too long, taken name, full),
  `badge` (capped at 14 characters with "…"), `freeSlot`, `kept`, `decode`/`encode` (an unreadable entry is dropped and
  counted), `boundSlots`, and the six starters. `CustomModePrompt` puts the instruction in the request as **data**, inside
  `<instruction>` tags in the system message, never as the system prompt itself. `PolishOptions.customInstruction` is
  checked first, so the new path never goes through `Prompts`. The run goes through `RetryPolicy` and `HedgedPolish` as a
  single part.
- **Keys**: `ShortcutAction.customMode1…6` (raw `mode1…6`) are held keys and one-shots. `ShortcutMap.modeModifierKeys`
  (C#: computed once, in the constructor) and `heldModifierAction` are on both platforms. The hotkey monitors (`Hotkey.swift`,
  `HotkeyMonitor.cs`) get mode press, release and "other key" (a chord). A slot's key reaches the monitor only while a mode
  that's on is bound to it. `recordedShortcutMap` / `RecordedShortcuts` hold every bound slot, so conflict checks see an
  off mode's key too.
- **Session** (`SessionController` both): `RecordingMode.custom`. Hold to speak, let go to run. The HUD shows the mode's
  badge. Cursor context and speculation are off for a custom mode. If the run fails, the app inserts the clean-up ("Couldn't
  run “X” — inserted the clean-up"), or the words as spoken when clean-up fails too. Retry and Redo keep the mode.
- **Settings**: on macOS, `customModes` (Data) and `customModeSlots` are in UserDefaults; on Windows they're in
  settings.json. The settings file exports and imports them, and says how many modes it dropped.
- **History**: `mode = "custom"`, `customModeName`, `customModeID`. A custom record counts as a dictation (no new chip
  kind) and is billed as a clean-up.
- **Logs**: API keys and instruction text are never logged. The diagnostics note says only `mode “Name” (custom)`, the name
  History already keeps.
- Tests: `CustomModeRunTests` (both) hold slot 1 through the session against a fake server. They check that the system
  message carries `<instruction>\n…\n</instruction>`, that the answer is inserted, and that a 400 falls back to the
  clean-up. I dropped an "empty answer" test: `ApiClient` already throws on an empty answer.
- 24 strings in `i18n/strings.json`.

## WO-125: your own modes, the screens (this commit)

- **Keys & modes › Modes** (both `ShortcutPage`s):
  - After the built-ins there's one row per custom mode: `sparkles` / Fluent Sparkle in the page's hue, the name, the
    instruction's first line (one line, cut with "…", tagged `expected` for the probes: macOS `CardRow.cutsDetail`, Windows
    `CardRow.CutsLine` with `TrimAudit.Expected`), the key chip, the switch and the chevron. The row is in WO-123's family.
  - The fold has:
    - Name, with a counter from 20 / 24.
    - Instruction: macOS `NoteEditor`, 4 lines growing to 8 and then scrolling; Windows a multi-line box with its own
      scroller. Its counter starts at 1,200 / 1,500.
    - Key, recorded as Ask's is. Conflicts are said in the row ("Already Ask's key", "Already the dictation key",
      "Already “X”'s key"), and another action's refusal names the mode.
    - Delete mode, with Undo in the card's foot (`UndoFootModel.keys` / `UndoFootModel.Keys`, list "modes"). Undo puts the
      mode back on its slot, with its key while that key is free.
  - A change is kept as it's typed while it's valid. Otherwise the reason shows under the field.
  - The last row is "+ New mode". Its fold has the six starters as chips plus "Blank" ("My mode" / "Tidy up what I
    said."). A taken name gets a number. The new mode's fold opens. With 6 modes the row reads "6 of 6 modes", is dimmed and
    disabled, and says "Delete one to add another".
  - The section's ⓘ says what a mode does and that the instruction is sent with what you say.
- **Home** (both): each mode that's on is a tile after the built-ins, captioned "Hold ⌃⌥1" or "Set a key", landing on
  its row. With 7–12 tiles the grid goes 6, 4 or 3 across (a short last row only at 3). **Tiles are capped at 320 wide** at
  wide sizes, with the grid centred in the column. The cap is never below the narrowest tile that keeps its text whole
  (`max(320, minCell)`).
- **The panel** (`MenuPopover.swift`, `PopoverWindow.cs`): one full-width tile after the built-ins, "Your modes · N",
  captioned "New mode" with none and "Set in Keys & modes" otherwise. It opens Keys & modes › Modes › Your modes. It's one
  tile whatever N is.
- **History** (both): a custom record shows a chip with the mode's name (`sparkles`), next to the app profile chip. History
  search finds the name.
- **Search** (both `SettingsIndex`es): new rows "Your modes" and "New mode" under keys/Modes, and each mode by its name as
  written (`Title(verbatim:)` / `Title.AsWritten`, never translated). `search(…, modes:)` takes the names. The Settings
  windows pass them. `settings-search-cases.json` has 5 new cases (Your modes, New mode, "email rep", French "notes de r",
  German "förmliche"), and both harnesses pass `modes`. Old anchors are unchanged.
- **Pictures** (`UISnapshots.swift` / `.cs`):
  - Sample modes (data, not translated) are "Email reply" (long, four-line instruction), "Notes de réunion" and
    "Förmliche E-Mail-Antwort", on ⌃⌥1–3 (Windows Ctrl+Alt+1–3). The seeded scenarios (dark and en-light-used) have them on
    every page: Keys & modes, Home's tiles, and the panel's "Your modes · 3". The first-run scenarios get them only for their
    own pictures. On macOS they're held in memory, never saved, and the slots' keys are put back.
  - The new pictures are:
    - `keys-custom-modes-<lang>.png` at the size the window opens at, and `narrow-<lang>-keys-custom-modes.png` at the
      minimum, both landed on "Your modes", in every scenario.
    - English only: `keys-custom-mode-edit-en.png` (Email reply's fold open) and `keys-custom-modes-full-en.png` (6 modes,
      "6 of 6 modes").
    - `hud-custom.png` (the badge capped: "Förmliche E-M…").
    - In en-light-used: `history-custom-en.png` (the chip) and `narrow-en-history-list.png` (History's list at the minimum).
      `detailAlone` is now a choice per picture: `UISnapshots.historyListAlone` / `HistoryListAlone`.
  - `popover-*`, `home` and `wide-en-home` change by themselves, with the tile and the seeded modes.
  - `check_snapshots.py` and `test_checks.py` are updated. The off-screen English inventory goes 78 → 83, plus 2 in
    en-light-used. The resized pictures go 37 → 38. The live inventory goes 50 → 51 (`hud-custom.png`). There's a new test,
    `test_custom_modes_are_pictured_by_both_apps`.
- 20 strings in `i18n/strings.json`. `TranslationsJSON.swift` is regenerated.

### Where I departed from the order

- The order's German sample name, "Antwort als förmliche E-Mail", has 28 characters. That's over the 24 the WO-124
  engine allows, so `CustomModes.validate` refuses it and Windows' `decode` would drop it. I used "Förmliche E-Mail-Antwort"
  instead: exactly 24 characters, still the longest name a mode can have, and its badge is still capped. The search case
  uses that name too.
- The narrow Keys & modes picture is landed on "Your modes" so the custom rows are on screen at the minimum. Because of
  that it shows the landing highlight, as `landed-*` does.

## Checks (run here, on the final tree)

| Check | Result |
|---|---|
| `python3 i18n/check.py` (twice) | 1097 strings, 7 languages, 0 problems |
| `python3 scripts/ci/test_design_tokens.py` | OK |
| `scripts/ci` unittest discover | 137 tests OK |
| `dotnet test windows/tests/TypelessCore.Tests` | 758 passed, 9 skipped, 0 failed |
| Windows `-t:Compile` with the stub targets | Build succeeded |
| `git diff origin/main -- '*AudioRecorder*' '*Prompts.swift' '*Prompts.cs'` | empty |

## What I couldn't produce here

- **Pictures**: none can be rendered on Linux. I can't measure the right edge of the switch column in one German
  picture per app (`keys-custom-modes-de.png` / `settings-de-keys.png`), or the panel's height with 0 modes against 6
  (`popover-en.png` in a first-run scenario against a seeded one with `fullModes`). Both should come from CI's
  artifacts. By construction the panel gains one row, the same with 0 or 6 modes.
- **The manual steps** (making, editing, deleting and undoing a mode on both apps, one picture per step) need a local run
  on a Mac and on Windows. They aren't done.

## Risks

- **Swift is uncompiled.** I read every Swift change for redeclarations, explicit `self.` in escaping closures and
  overloads (`captureLanded` has three, each with its own labels), but CI is the first compile.
- `RowFamily` settles asynchronously: a family's rows can lay out once unstacked before they stack together. Watch
  `keys-*` for a stray frame.
- In More shortcuts, hovering a row with hidden links can reflow it, now that hidden links take no width.
- `GeneralPage.cs` (the settings file's dropped-modes line) is in batch B's area. It's a small, separate hunk.
- Capping Home's tiles at 320 changes every existing wide Home picture (`wide-*-home`). That's intended. The panel gains
  one row in every `popover-*`.
- On macOS, the seeded scenarios' sample modes live in memory. A run that dies mid-way can leave the sample keys on slots
  1–3 in UserDefaults. The keys do nothing without a mode bound to them, and `addCustomMode` clears a slot's key when it
  takes the slot.
