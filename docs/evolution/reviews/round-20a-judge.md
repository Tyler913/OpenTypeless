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
