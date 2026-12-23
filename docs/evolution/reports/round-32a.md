# Round 32, batch A: WO-219

*2026-12-23, on `claude/round-32a`. Nothing here was seen running: the Swift compiles on CI only and was read through as a
compiler would, and Windows was type-checked on Linux. No model was asked.*

## WO-219: the check stays silent when in doubt

**What changed**
- **A refusal** counts only when the answer keeps no content word of what was said. "Could you please provide" and its like in
  the other languages count only when they ask for the text, the transcript or the like. All seven rows of the judge's table
  are cases and pass in silence.
- **A starred name** is there when one part of it is: "Hi Mira,", "Miras Zahlen", 王总 or 老王 for 王建国, 田中様, 김 대리님. A starred word
  that isn't a name of several parts ("Claude Code" in "the code") stays as strict as it was.
- **Numbers:** Chinese digit by digit, 幺 for 1, any grouping ("138 0013 8000"), hours as minutes and the other way round, days,
  weeks and years too, "19 dollars 99" as $19.99, "quarter to 8", "halb 9" and 差一刻8点 as times.
- **Quotation marks are one kind:** said as "…" and written as “…”, they stay.
- **The note names what's missing:** "Check: 45 is missing", "Check: Mira Lindqvist is missing". A name wider than 24 characters
  (a Chinese one counts as two) is cut in its middle. The log still has only the kind.
- **A click opens History** on that entry, its comparison open: "Check: 45 is missing · Show", and all of the capsule is the
  button. It stands for 5 s (3 before), since there's something to click now. The search and the chip that would hide the entry
  go. A comparison opened this way isn't remembered as the user's choice; closing it by hand is.
- Try it and History name it too. History keeps the name with the entry (`modeMissing`); entries from before keep the old line.

**Where it differs from the order**
- The order lets no refusal count where the instruction asks for a polite text. Taken word for word, "I'm sorry, but I can't
  fulfill that request." would go in unseen in exactly the modes most used. There a refusal still counts when it names the
  task or asks for the text, the answer keeps no content word, and the speaker declined nothing themselves.
- "1 hour 20" written as "70 minutes" names the 20, not "1 hour 20".

**Cases:** 260 answers (145 before), 97 of the 115 new ones right answers, 33 of those in Chinese, and 18 faults; 6 more for the
marks that come off; 7 for the note. No older case was removed; the only change to one is the name of what it misses, added to 8.

**Pictures:** one new one in every scenario, `hud-check.png` (a long German word, cut). The other `hud-*` pictures should be
pixel-identical. It isn't looked at yet: it's made on CI.

## Checks

| Check | Result |
|---|---|
| `python3 i18n/check.py` | 1291 strings, 7 languages, 0 problems (2 new: "Check: {0} is missing", "Show") |
| `python3 scripts/ci/test_design_tokens.py` | 40 passed |
| `dotnet test windows/tests/TypelessCore.Tests` | 982 passed, 15 skipped (the timed ones), 0 failed |
| Windows type-check | No errors; 4 warnings, none in new code |
| `scripts/ci` unittests | 211 passed, with the counts of expected pictures raised by one |

## Not done
- Seeing it run. First on both systems: a click on the note while another app has the keyboard; History already open on another
  entry; the window at its smallest, where the list and the entry go one at a time.
- The Swift core and the Swift app haven't been compiled, nor have the Swift tests run.
- A mode's real answers: the cases are written by hand.
