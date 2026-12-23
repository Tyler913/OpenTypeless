# Round 28, batch B: examples teach a mode, and the words that must be right come first

Orders WO-195 and WO-196 of round 28, on `claude/round-28b`, one commit each. No version bump.

Swift isn't built on this machine: the macOS code and its tests are reviewed by hand only, and CI is their first compile.
The Windows app is type-checked, not run. No picture was looked at, so what follows about layout comes from the code.

## WO-195: examples teach a mode

- A mode's page has the fold **Examples** under its instruction: up to three pairs of "What I say" (600 characters) and
  "What I want" (1,200), each removed with Undo. The views are files of their own (`ModeExamplesSection`); each `ModeEditor`
  has one line changed.
- **Try it** has "Use as example" beside Copy, for modes only. It's off at three examples, with the reason in its tooltip.
- The examples go to the clean-up as data in their own tagged block, with rules, and the estimate counts them. A request
  started ahead of time is dropped when they change. They're never logged.

| Acceptance | Result |
|---|---|
| `mode-examples-cases.json` (limits, blanks, tags in a text, the request) | pass on Windows, written for macOS |
| Without examples, the request byte for byte round 27's | held by SHA-256s made by round 27's own code (`7fcbab59`) |
| Old modes load; export and import keep the examples | pass on Windows, written for macOS |
| Picture `keys-mode-examples-en` | added in both apps and both lists; not seen yet |

Differs from the order:

- **Examples don't sync, because modes don't.** Custom modes aren't in the sync folder at all, so a mode's examples travel
  in the settings file only. Syncing modes would be a feature of its own. DESIGN.md said otherwise and is corrected.
- The byte-for-byte reference is `7fcbab59`, not `37c3fe74`, which has no About me yet.

## WO-196: words that must be right

- A word's row menu has **Always get this right**, with a check mark, for at most 20 words; past that it's off and says why.
  A filled star stands at the row's start, and a click takes it off. Starred words stand first in the list, in the order
  they got their stars. There's no new segment.
- They come first in the hints and in the clean-up's vocabulary, before the snippets' triggers, through the list's order
  alone. The vocabulary's "?" explains it in two sentences.
- They're exported and imported (`starredVocabulary`) and synced (a collection of their own, `starred`).
- A deleted word takes its star along, and Undo brings both back. In the sync folder this also holds when an older version
  deleted the word. Past 20, stars from other computers stay in the file until there's room.

| Acceptance | Result |
|---|---|
| `starred-words-cases.json`: limit, order in the list and in the hints, on and off, delete and Undo | pass on Windows, written for macOS |
| 4 new cases in `sync-cases.json`, 1 in `settings-transfer-cases.json` | pass on Windows, written for macOS |
| Without a star the hints are as before | shared case |

Worth knowing:

- The words' own CSV and text export doesn't carry the stars.
- After a star is put on by keyboard on Windows, the focus goes to the row now at the word's old place, as after a removal,
  so the list doesn't jump to its top.
- On macOS the row menu needs a right-click; VoiceOver has it as an action on the row's ✕. There's no way to it from the
  keyboard alone.
- **The Windows icon font has one more icon**, the star. `make-icon-font.py` first wrote the committed font byte for byte,
  then the new one. The constant was added to `Glyphs.cs` by hand, because the script would also bring back four unused
  constants that were taken out.
- `ShortcutPage.CentreGlyph` (Windows) is `internal` now, so a word's star centres as a mode's glyph does.

## Pictures

- New: `keys-mode-examples-en.png`, in `en-light-used` only: one more in the English `used` inventory.
- Changed: `crowded-<lang>-words` and `crowded-<lang>-words-undo` show two starred words at the top of the list. The mode's
  picture with Try it shows the new button; Style's Try it is as it was.
- `hud-*` isn't touched.

## Checks

| Check | Result |
|---|---|
| `python3 i18n/check.py`, twice | 1226 strings, 7 languages, 0 problems (18 new) |
| `python3 scripts/ci/test_design_tokens.py` | 38 tests, OK |
| `dotnet test windows/tests/TypelessCore.Tests` | 904 passed, 0 failed, 12 skipped (performance and long comparisons, as before) |
| Windows app type-check | 0 errors |
| `python3 -m unittest discover` in `scripts/ci` | 187 tests, OK |
| Swift build and tests | **not run here** |

`git diff --stat 37c3fe74 -- macos/Sources/TypelessCore/Prompts.swift windows/src/TypelessCore/Prompts.cs
macos/Sources/OpenTypeless/AudioRecorder.swift windows/src/OpenTypeless/Audio/AudioRecorder.cs` prints nothing.

## Merging

- Batch A: `StylePage` (only the Words half and the row's menu here), the one line in each `ModeEditor`, `TryIt`,
  `UISnapshots`, `i18n/strings.json`.
- After merging, run `python3 i18n/check.py` again: it writes `TranslationsJSON.swift` from the merged strings.
