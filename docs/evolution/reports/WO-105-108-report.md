# WO-105 and WO-108 report: Keys & modes gets one Modes section, General gets Links and About & diagnostics, onboarding points to the other modes

Branch `claude/wo-105`, based on `1922d93b` (Judge 16a, round 18). This is round 18 batch work, version impact
**minor** (new UI structure, one new behaviour: Ask on a modifier of its own). Swift and WinUI weren't built here, so CI
has to build them. The Windows app's C# was type-checked on Linux with the stub targets. `Prompts.swift`/`Prompts.cs`,
`AudioRecorder*`, `scripts/readme_images.py` and every `hud-*` code path are untouched.

## Core, shared

- **Ask may be a modifier on its own** (`Shortcuts.swift` / `Shortcuts.cs`). `ShortcutAction.allowsModifierOnly` is true
  only for Ask. `ShortcutMap` keeps a modifier-only chord only for Ask, and exposes it as `askModifierKey` /
  `AskModifierKey`. `conflict(...)` refuses modifier-only chords only for the other actions.
- **Typing through a held Ask key** (`DictationSession.askOtherKey(at:)` / `AskOtherKey`). If a key goes down while Ask
  is held and recording, within the combo window, it cancels silently. This is the dictation key's rule, so right ⌥ + a
  letter still types. Covered by a new shared case in `testdata/session-cases.json`.
- The hotkey monitors (`Hotkey.swift`, `HotkeyMonitor.cs`) press and release Ask on the modifier and let the event
  through. They report another key held with it to the session controller (`askOtherKeyPressed` / `AskOtherKeyPressed`).
- New tests in `ShortcutsTests` on both platforms (`asksKeyCanBeAModifierOnItsOwn`).

## Keys & modes (both apps)

- **Left column:** Dictation shortcut (Start dictating, Common keys, the Fn hint), then **Modes**.
  - Modes has one row per mode, in Home's order and under Home's names: Ask, Edit selection, Translate, Live preview,
    then Learn my style as the link "On Style ›".
  - Each row shows the tile's glyph in the tile's colour, the name with one line under it, the key chip and the switch.
    Ask has no switch.
  - A chevron opens the mode's options in a fold under the row, set in to the name. Turning the switch on opens the fold
    once.
- **Ask** keeps Record/Clear in sight and gets a **Common keys** row. On macOS that's right ⌘, right ⌥ and right ⌃; on
  Windows, Right Ctrl, Right Shift and Right Alt. Whichever one is the dictation key is left out. A pick goes through
  the same conflict check as a recording. Setting the dictation key to the key Ask uses is refused.
- **Folds:** Edit selection's fold has its Switch key and the Command mode text (now `ModeHelp` at the fold's end).
  Translate's fold has Translate into, Language (for Other…), Switch key and its text.
- **Right column:** How it works; Finish and send (Send key, then **Press Return after inserting**, moved from Recording &
  text); More shortcuts.
- The old `CommandModeSection`, `TranslationSection` (macOS), the Live preview section and the old Translation section
  are gone. On Windows, `TranslationSection.cs` is now Translate's fold.
- The clash line now says "Translate uses this key too — pick another".

## General (both apps)

- **Left column:** Preferences, Settings file and sync.
- **Right column:** Updates, **Links** (moved unchanged: `LinksSection` on macOS, `UI/Pages/LinksSection.cs` on Windows),
  and **About & diagnostics**. That section has a Version row, and the Diagnostics row with Copy diagnostics and Show
  log, moved out of Updates. It also has the unclean-exit footer.

## Landings and search

- `HomeMode.anchor` / `HomeModes.Anchor`: Home's Ask, Edit selection, Translate and Live preview tiles now land on their
  row in Modes (`keys/Modes/<name>`). Learn my style and Dictate land where they did.
- **Fold rows are indexed under the mode's name** (`keys/Translate/Switch key`, `keys/Edit selection/Switch key`,
  `keys/Translate/Translate into`, …). This keeps the two Switch keys apart. A landing on one opens its fold (macOS
  `ModeRow.openForLanding`, Windows `LandOnOwn`).
- `SettingsIndex` (both): the Keys & modes and General blocks are rewritten. "Command mode", "Edit selected text by
  voice" and "Translation mode" (with their Chinese names) are kept as aliases of the mode rows.
- `testdata/settings-page-cases.json`:
  - 15 earlier moves are remapped to the new places, and 15 moves from 3.15's keys are added.
  - `"renamed": true` marks a move whose row title changed. The tail-equality check skips those, and the count check
    counts distinct targets.
- `testdata/settings-search-cases.json`: firsts and counts are updated. There are new cases for "command mode", "edit
  selected text by voice", "edit selection", "translate into", "links", "about" and 编辑模式.
- `?page=shortcut` still opens Keys & modes; `SettingsPages` is unchanged.

## Onboarding (WO-108, both apps)

- Under "You're all set" and its key cards there is one more line: **More:** with Ask · Translate · Edit selection,
  each with its glyph, then "Set them up in Keys & modes ›". If the line doesn't fit on one line, it stacks.
- The link closes onboarding the way finishing does, then opens Settings on Keys & modes › Modes. On macOS that's the
  `.openSettings` notification with page and section; on Windows it's the new `SessionController.RequestSettingsLanding`.
- "Start dictating" is unchanged.

## Pictures

- New: `keys-modes-open-en.png`, Keys & modes wide with Translate's fold open. It comes right after
  `shortcut-ask-set-en.png`, in English off-screen scenarios.
- `shortcut-ask-set-*` now sets Ask the way Common keys does: right ⌥ on macOS, Right Ctrl on Windows. It was ⌃⌥Space /
  Ctrl+Alt+Space. The Windows `popover-*-ask` pictures use the same sample key, so they change too.
- `links-de/fr.png` are now taken on General. `check_snapshots.py` changes: `LINKS_PAGE = "general"` and a
  `MODES_OPEN_*` pair; the doc lines are updated. `test_checks.py` is updated to match (77 English pictures).

## Strings

The 11 new strings are translated in all seven languages, with du in German. The 8 strings no longer used are removed.
`TranslationsJSON.swift` is regenerated, and `i18n/check.py` reports 0 problems.

## Deviations from the work order

- **The send-key line under Press Return** reads "When you end with the send key, it's pressed instead", not "When a send
  key is set, it's pressed instead". The session presses the send key only when the recording ended with it (see
  `SessionController`), so the work order's wording would be wrong whenever a dictation ends with a plain release.
- **Live preview** says "Beta: …" in its line rather than "(beta)" in its name, so it has one name everywhere.
- **About & diagnostics** has a Version row, so the section isn't a single row.
- **Two one-line edits outside my files.** `SettingsWindow.swift` now passes `navigation` to `ShortcutPage`.
  `HomePage.swift` changes `HomeMode.anchor`. Windows' anchor is in `Components.cs`.
- The sidebar's "Report an issue" tooltip still says "Copy diagnostics first, under Updates". It lives in
  `SettingsWindow.swift` / `SettingsWindow.xaml.cs` (WO-103's files), so I left it. It should say "under About &
  diagnostics".

## Checks run here

- `python3 i18n/check.py`: 0 problems.
- `python3 scripts/ci/test_design_tokens.py`: OK, 32 tests.
- `(cd scripts/ci && python3 -m unittest discover -p 'test_*.py')`: OK, 131 tests. `test_checks` was re-run after the
  inventory edit and passed, 82 tests.
- `dotnet test windows/tests/TypelessCore.Tests`: one failure on the full run. "Diagnose" in German now also matches
  "Info & Diagnose", so its count went to 2. After fixing that case, the SettingsIndex tests pass.
- The Windows app type-checks with the stub targets: Build succeeded.

## Risks

- **Swift is uncompiled.** I checked each API the new code uses against its declaration, but only CI will build it.
- **Column balance is unmeasured** until a snapshot run writes `layout.txt`. Keys & modes' left column (Dictation
  shortcut and Modes) is now the long one. General's right column depends on Links being open in snapshots.
- **New cuts:** text that moved pages may count as a new cut against the baseline's names. Press Return now appears on
  `*-keys`, and Diagnostics and Links on `*-general`, in de and fr.
- **Ask on a lone modifier hasn't been tried on a device.** This covers the hold, the release, typing through it, Alt's
  menu on Windows, and right ⌥ for accented letters on macOS.
- **Merge conflicts are likely** with WO-103/104 (`SettingsWindow`, the popover's landings) and WO-106 (`HomePage`).
