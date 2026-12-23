# Review 20a: the code of round 25 (3.22.0), before its first build

*A code-only round: no new pictures and no scores. I read the whole diff of round 25 (`git diff origin/main...HEAD`,
WO-165 to WO-176) with its orders, its three reports and the Settings parts of `docs/DESIGN.md`. I ran `i18n/check.py`
(1158 strings, 7 languages, no problem) and `dotnet test windows/tests/TypelessCore.Tests` (843 passed, 10 skipped, none
failed). Swift isn't available here, so nothing below about Swift comes from a build. The pictures used in part 3 are the
ones of 3.21.0 (PR 123).*

## Part 1: will the Swift compile?

**I found no definite compile error.** I compared every new call with the declaration it reaches: argument labels and
order, access across the TypelessCore module, `self.` in closures, exhaustive switches, optionals, removed declarations
that something still uses, private names used from another file, members declared twice by the merge, and tests that use
changed signatures.

### One suspicious line, worth fixing before the first CI run

1. **`macos/Sources/OpenTypeless/ModeEditor.swift:418` and `:424`.** `struct ModeModel` isn't isolated, and its `init`
   calls `ModelsPage.shortName`, a static function of a `View` (`ModelsPage.swift:368`), so a main-actor function. In
   Swift 5 mode this is probably a warning, because `View`'s isolation is `@preconcurrency`, but it's the only call of its
   kind in the app and it may be an error. Exact fix: write `nonisolated static func shortName(` at
   `ModelsPage.swift:368`, as `AppMonogram.letter` (`AppsPage.swift:383`) already does. The function only works on a
   string, so nothing else changes.

### Looked at twice, believed fine

- `AppProfileFold` has a static function and an instance property with the same name (`cleanUpLine`, `defaultStrength`,
  `AppsPage.swift` about 511-540 and 708-714). Swift allows it, as one is reached through the type.
- The nested functions `cancelled(_:)` and `missedItsDeadline` in `HedgedPolish.swift` capture mutable locals. They are
  used in the same task only.
- The regex literal `#/…/#` in `SettingsIndexTests` works in Swift 5 mode.
- `PerfBench` uses only public names, as it imports TypelessCore without `@testable`.

### Snapshots

- The names in `scripts/ci/check_snapshots.py` and the pictures both apps write agree, in both directions, for the new
  ones: `narrow-<lang>-keys-mode-editor`, `keys-custom-mode-edit-en`, `keys-mode-model-picker-en`,
  `keys-custom-modes-full-en`, `keys-custom-mode-context-en`, `apps-mode-en`, `apps-closed-en` and `history-redone-en`.
- `textrects.txt`: the list of pictures that must record text is the same on both apps, and each text the gate asks for is
  recorded by both (the instruction, "Selected text", "Same as clean-up", the first earlier version).
- I found nothing that would crash or hang the snapshot run.

## Part 2: bugs and rough edges in round 25's behaviour

### Bugs, worst first

1. **Text typed in a mode's editor is dropped without a word (both apps, SHOULD-FIX, data).** `save()`
   (`ModeEditor.swift`, "Keeping it") and `Save()` (`UI/Pages/ModeEditor.cs:209`) keep the name and the instruction
   together, and only when both are valid. Clear the name, or give it another mode's, then write three paragraphs of
   instruction: the page says "This name is taken" under the text, and Back, Esc, a click in the sidebar, closing the
   window or quitting loses all of it. The same happens the other way round while the instruction is empty or too long.
   Leaving a **valid** mode is fine: each keystroke is saved, and Delete offers Undo. → WO-177.
2. **A mode's own model that starts and then breaks doesn't get the backup (both cores, SHOULD-FIX).** In
   `HedgedPolish.run`, `winner == index` throws at once, and without a race (`hedgeDelay == nil`) the backup starts only
   for a failure before the first token (C#: `HedgedPolish.cs`, "The chosen stream broke mid-way"). A transient error is
   sent a second time to the same model, and then the person gets the error, although WO-165 and the README promise the
   backup when the model fails. → WO-177.
3. **"Another app…" under Runs in ends in a dead end (both apps).** It leaves the editor for Apps, and nothing leads back.
   Only apps that already have a profile are offered, so the first app of a new mode always takes this road. → WO-177.
4. **A click on "Keys & modes" in the sidebar does nothing while a mode's editor is open (both apps).** The page is
   already the selected one, so neither app reports a change. People expect it to go back to the page. → WO-177.
5. **The model picker ticks nothing when the mode's model belongs to another provider (both apps).** The row's note says
   whose model it is, but the open list doesn't show that the clean-up's model is the one that runs. → WO-177.
6. **Windows counts characters differently from its own check.** `ModeEditor.cs:203-204` count `Text.Length` (UTF-16),
   while `CustomModes.Validate` and macOS count characters. A name with emoji says "42 / 40" and is still accepted.
   → WO-177.
7. **macOS: closing Settings while a model list is loading keeps that list.** `ModelLists.forget()` returns early while
   `lists` is empty, and the load stores its answer afterwards. It costs nothing but an old list. → WO-177.

### CI

- The timing tests of WO-165 are tight for a slow Intel runner: `aModeWithoutItsOwnModelRacesTheBackup` expects a start
  between 0.5 and 1.9 s against a server that waits 2 s, on both apps. Compare the order of the events, or give the server
  5 s. → WO-177.
- The Intel job now builds and runs the performance tests (about 3 to 4 minutes by the report's estimate, with a limit of
  10) in a job of 35 minutes whose snapshot step also has more pictures. I expect it to fit. Watch its first run.

### Read, and right

Stopping a redo (the numbered runs, the meter that bills a stopped one, who gets Esc, Windows' hook), the backup's notice
once per mode and launch, the model's provider when 3.21.0's settings are loaded or imported, Windows' panel (it can't loop:
at most 8 measures), History's comparison left open and its 120 ms pause, the Apps fold and landings in it, Activity's grid
chosen by height, focus and Back in both editors, and `docs/DESIGN.md`'s column rule (batch B's report still lists it as
open, but the merge wrote it). `python3 -m unittest` in `scripts/ci` passes.
