# Round 29, batch A: WO-199 and WO-200

*2026-12-23, on `claude/round-29a`. Nothing here was seen running: the Swift compiles on CI only, and Windows was type-checked
on Linux.*

## WO-199: your modes are on your other computers too

**What changed**
- The sync folder has a collection `modes`, one entry a mode by its ID: name, instruction, examples, context, model with its
  provider, on or off. Its key stays on each computer.
- **The order is a collection of its own, `modeOrder`**, not a field of each mode as the order had it. As a field, moving a
  mode on one computer and editing it on another would be two versions of one thing, and one of them would be lost.
- **The same example on two computers becomes one.** An ID is random and made with the mode, so they're two modes with one name
  and one instruction. The ID that sorts first stays, whatever order the computers sync in. It has the newer one's settings and
  what only the other had (examples, a model). The other's app profiles, place and key follow it.
- **Same name, different instruction:** both stay, one as "Email reply 2".
- **Past six** the rest wait in the file, the newest come first, and General says "1 mode over the limit of 6 not added". A
  blank mode being written holds a place and isn't shared until it has an instruction.
- **An edit on both:** the older one is in Older versions kept as "Mode “Email reply”". Each line shows what differs, from
  shortly before the difference. "Use this" on a deleted mode is off while there are six, and its tooltip says why.
- **General's line** is the order's, with the whole list behind its "?".
- An open editor shows what a sync brought. A text being typed is never replaced.
- The log has counts only.

**A bug that was there before:** two computers that each kept a different older version beside the same change passed them back
and forth at every sync, for every collection. They now agree on the newest.

**Worth knowing**
- On a first sync the other computer's modes stand before one's own in the order.
- A History entry of a mode that became another's still names the old ID.
- An older app leaves both new collections in the file as they are.

**Files of other batches, touched lightly:** both `ModeEditor`s (following a sync), `KeptVersionsDialog.cs` (a title, two
lines, and the first button in a panel that carries its tooltip).

## WO-200: a star is a click away

- Every vocabulary row starts with a star column 16 wide and 8 from the word: filled, an outline (pointer on the row, keyboard
  on the star), or out of sight. A word that isn't in the vocabulary has an empty column. All words stand on one edge.
- It's a toggle named "Always get “Kubernetes” right". With 20 taken the others are off, and the tooltip says why. The menu's
  entry stays. The help behind Vocabulary's "?" says to star a word, not to right-click it.
- **How the list doesn't jump:** the word goes to the top at once and the list keeps its scroll position. Exactly one row
  moves. Put on, nothing below the star pressed moves; taken off, nothing above it does. The keyboard stays at that place, on
  the star of the row there now, or the nearest that does something. This is `WordList.starAt`, held by six shared cases.
- macOS' `BoundedList` remembers every made row's height, so a row that comes up from below doesn't change where a long list
  ends for a frame. Its signature is as it was.

## Checks

| Check | Result |
|---|---|
| `python3 i18n/check.py` | 1235 strings, 7 languages, 0 problems |
| `python3 scripts/ci/test_design_tokens.py` | 38 passed |
| `dotnet test windows/tests/TypelessCore.Tests` | 914 passed, 13 skipped (the timed ones, as always without `OPENTYPELESS_PERF`) |
| Windows type-check | No errors; 4 warnings, none in this batch's files |
| `scripts/ci` unittests | 193 passed |
| Shared cases | 20 for modes in `sync-cases.json`, 1 for the older bug, 6 for key slots, 5 for the kept lines; 6 for stars |
| Every field comes back whole | By reflection on both platforms |
| Any order of syncing ends the same | 200 random runs of several computers (Windows' tests only) |
| 1,000 words while typing | Passed its 8 ms budget (`OPENTYPELESS_PERF=1`) |
| Swift | Not built here |

## Pictures

No new ones; the counts are as they were. To look at:
- `crowded-en-words`, `crowded-en-words-undo`: two filled stars, and JetBrains' outline drawn as focused.
- `general-sync-kept-*`: its second row is a mode now, in place of Slack's setting.
- `general-*`: the row's longer line, longest in Russian, German and Portuguese.
- Every picture of Words: the words stand 24 further in.

## Not done

- Nobody has pressed a star or synced a mode on a real computer: the hover, the focus ring, VoiceOver, Narrator and the scroll
  position after a star are read from the code only.
- `README.md` still says "Your words, snippets and settings stay the same": it could name the modes at the release.
