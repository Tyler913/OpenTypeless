# Round 32, batch B: hands-free ends at the press, and the small list

Orders WO-221 and WO-223, on `claude/round-32b`. No version bump, no new pictures, one string changed (seven languages).

Swift isn't built on this machine: CI is its first compile. The Windows app was type-checked, not run. **No picture and no bench was
taken here, so both orders have open items** (the table at the end).

## WO-221: hands-free ends at the press again

What a hands-free dictation waits because a mode of one's own is set up, from the press that ends it:

| | Before | After |
|---|---|---|
| A pause of 0.3 s or more before the press | the press's length + 100 ms | nothing: the audio is already out, and stands however long the key is held |
| A pause begun just before it | the same | sent ahead while the key is down |
| Speech right up to it | the same | 100 ms from the press, when the audio ends in 100 ms of quiet; else until it does, or 100 ms after the release |

- **Nothing is cut at the press**, unlike the order. A word's soft end can come up to 0.3 s after its last loud sound, below what
  counts as speech; cut there, it would be missing and nobody could tell. The tail sent ahead (which was there) gives most of the
  gain without that.
- So a digit has nothing to throw away: the recording runs through. A test compares the audio sent, sample by sample, with a digit
  and without.
- **The second look** found the parts that decide sound, and made two of them stricter:
  - *The key's click.* While the press waits, a short sound near it isn't taken for speech. That was up to 90 ms, as long as a very
    short word ("a", "嗯"); now 60 ms, starting within 180 ms of the press. Anything longer is sent.
  - *The end of a word.* One 30 ms frame of quiet was enough to stop; a "t" or "k" closes the mouth that long in the middle of a
    word. Now it takes 100 ms.
  - What's left: a word of 60 ms or less, by itself, after a pause and right at the press, would be taken for the click.
- The longer quiet costs up to 70 ms in the third row, never more than before.

## WO-223: the small list

| | What changed |
|---|---|
| macOS prompts | One component (`FieldPrompt`) draws what an empty field says, on every field; VoiceOver still reads it. No field has a system prompt or title any more, and the token test forbids both |
| German panel | The caption's room was measured 8 too wide: a spacer at the tile's end took it. The spacer is gone, so the text has the 102 it's chosen for |
| General's "?" | Always there on the sync row; what's shared is a list, one line each. Both apps |
| The sample | Longer than three lines, its middle goes and the last line stays, each line cut by itself. A mode notes its starter as its instruction first changes, so the sample is there after reopening |
| Every "?" | In the secondary colour (macOS 5.3:1 in Light by its values, 5.9 in Dark), on Windows too |
| Windows, Home's tiles | Our switch, then the arrow, as Keys & modes. The arrow is part of the tile's button |
| "Förmliche E-Mail-Antwort" | Three keys or more stand 16 closer in all on Windows: about 166 for a name that needs about 161 |
| "While you speak" | A "+" between its keys, on screen and in the help |
| Model | Ask, Edit selection and Translate say "Model"; Dictate keeps "Clean-up model" |

- **New checks in the picture** (`check_snapshots.py`, each with a unit test): a prompt 4.5 to 6.5:1 and a "?" at least 3:1, in every
  macOS picture that has one; what has room for one line stands on one (`ONE_LINE`), on both apps. The run's summary has the
  prompts' and the faintest "?"'s contrast, and the lines' heights.
- **`docs/DESIGN.md`**, "What the pictures measure", has the rule about open items.
- **A field more in a mode:** `starter`, kept and synced as the others. An older version leaves it in the sync folder as it is.
- The "Try it here" box on macOS has the fill of the other fields now, since its prompt is measured against it; the model picker's
  search field too has the sheet's look.

## Checks

| | Result |
|---|---|
| `dotnet test` (core) | 989 passed, 0 failed, 15 skipped (opt-in) |
| Windows app, type-check | 0 errors |
| `scripts/ci` unit tests | 213 passed |
| `test_design_tokens.py` | 40 passed |
| `i18n/check.py` | 1289 strings, 0 problems |
| Swift build and tests | **not run** (CI only) |

`Prompts.*` and `AudioRecorder*` are untouched.

## Open until measured

| What | Limit | Measured |
|---|---|---|
| macOS: every prompt, Light and Dark ("Prompts" in the summary) | 4.5 to 6.5:1 | |
| macOS: every "?" (the faintest is in the same section) | 3:1 | |
| macOS: "Fn + ⇧ → Englisch" in `popover-de.png` ("On one line") | 22 tall | |
| Windows: "Förmliche E-Mail-Antwort" in `popover-en-modes.png` and `keys-custom-modes-full-en.png` | 30 tall | |
| Windows: Home's tiles in `wide-en-home.png`, `-de-`, `-fr-`: switch, then arrow, no title cut | by eye | |
| Press to request, key held 100 ms (`press_to_request`), both apps; then fill in `measure-budgets.json` | 130 ms | |
| By hand on macOS: typing Chinese through an input method hides the prompt at the first letter | by eye | |

## When merging

- Batch A edits the same files in places: `SessionController.*` (here only the press and the release), `HistoryPage.swift` (here only
  the search field), `check_snapshots.py` and `strings.json`.
- A new `TextField` or `SecureField` from another batch with a title or `prompt:` fails the token test: give it `.fieldPrompt`.
- `CustomModes.Starter` has an `id` first; one made elsewhere by position needs it.
