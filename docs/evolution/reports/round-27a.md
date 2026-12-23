# Round 27, batch A: modes know who is speaking, and Try it shows a result you can judge

Orders WO-186 and WO-187 of round 27, on `claude/round-27a`. No version bump. WO-186's core part is one commit; the apps'
part of both orders is a second one, because they change the same files (`SessionController`, `ModeEditor`, the strings) and
half of it wouldn't build.

Swift isn't built on this machine: the macOS code and its tests are reviewed by hand only, and CI is their first compile.
The Windows app is type-checked, not run. No picture was looked at, so what follows about layout comes from the code.

## WO-186: About me

- Style has the card **About me** after AI clean-up: your name, how you sign off (it keeps its lines), what you do. The
  core's `AboutMe` holds the limits (80, 160, 240), cleans the text and builds the `<about_me>` block with its rules.
- A mode's request (also a redo's, the backup's and one started ahead of time) and Ask's carry it. A clean-up, an edit and a
  translation don't.
- It's in the settings file and the sync folder (its own collection, a field each), in the search, and behind "About me ›"
  beside the mode editor's Instruction.

| Acceptance | Result |
|---|---|
| `about-me-cases.json`: empty, name only, all three, too long, control characters, tags in a value | pass on Windows, written for macOS |
| Empty: Ask's request | the same as before, byte for byte |
| Empty: a mode's request | 3.22.0's plus the placeholder rule, held by the SHA-256 of the message without that rule |
| A change drops a request started ahead of time | pass on Windows, written for macOS |
| Search: name, signature, sign off, and translations | 10 new shared cases pass on Windows |

Where it differs from the order or from before:

- **The placeholder rule is in every mode's prompt**, also with About me empty: "Never write a placeholder such as
  “[Name]”". That was the likely fault of our own "Email reply" example.
- **The row says "Your name", not "Name".** The key "Name" is already a mode's name, and its translations (Russian
  "Название") are wrong for a person.
- Two existing search cases changed: "about" now finds About me first and then About & diagnostics; "name" finds the new row
  too. The Chinese case searches 你的名字.

## WO-187: Try it

- The result stands in a quiet box with Copy at its top right, selectable, at most 12 lines and then scrolling with faded
  edges. Under it: the model, the time and the cost.
- **The cost shows only when every request has its usage and a price**, so a part is never shown as the whole.
- On Style, "What clean-up changed" is folded under it, with History's own marks, counts and bounded comparison, worked out
  off the main thread. The pictures show it open.
- While another trial runs the last result stays, dimmed. If that one fails, the old result goes and the reason shows, as
  before.
- A mode's editor has the mode's name as its title, following the field, "New mode" while it's empty.

| Acceptance | Result |
|---|---|
| A trial's cost reaches its answer | pass on Windows, written for macOS |
| `keys-mode-try-en`, `style-try-en` | the same two pictures, with a cost and (Style) the changes; no new picture, no count changed; not seen yet |

**`test_a_trial_goes_nowhere_but_its_page` changed.** It forbade any use of the clipboard in `TryIt`, and the order asks for
Copy. It now requires exactly one copy, directly in Copy's press, and forbids the rest as before. The help text says so too.

## Checks

| Check | Result |
|---|---|
| `python3 i18n/check.py`, twice | 1199 strings, 7 languages, 0 problems |
| `dotnet test windows/tests/TypelessCore.Tests` | 879 passed, 0 failed, 10 skipped (the performance ones, as before) |
| `scripts/ci` unittests | 179 passed |
| Windows app type-check | 0 errors; 4 warnings that were there before |
| `git diff --stat 37c3fe74 --` both `Prompts`, both `AudioRecorder` | empty |

## For the merge

Small changes in files of other batches:

- **Batch B's:** `ShortcutPage.cs`, the two lines that show the editor's title.
- **Batch C's:** `HistoryPage.swift` / `.cs` (the comparison's drawing is no longer private), `SettingsWindow.swift` and
  `SettingsPage.cs` (a title beside the way back), `scripts/ci/test_checks.py` (the test above).
- **Shared:** `DesignSystem.cs` (`EditorFade.Around` takes a `ScrollViewer` too), `KeptVersionsSheet.swift` /
  `KeptVersionsDialog.cs` (a field's name), `UISnapshots.swift` (the sample's cost and changes).
- `TranslationsJSON.swift` is generated: after merging `strings.json`, run `i18n/check.py` rather than merging it by hand.

## What to look at in CI's pictures

- `style-*`: the page is one card longer, so what stood at the bottom moves down.
- `keys-mode-*`: the title beside "‹ Keys & modes", most of all in the narrow German ones, where it may be cut.
- `narrow-de-*` of Style: the three fields beside German's longer titles.
