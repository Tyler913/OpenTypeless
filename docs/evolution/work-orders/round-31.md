# Round 31 work orders (WO-209, WO-213 onward)

*Started while 3.24.0 is in CI; batch C is written once judge 22 has seen it. From judge 21's proposal and the quality bench of
round 30. Every order lands on macOS and Windows together.*

**The constraints, for every order:**
- API keys are secrets: never log them, and use obviously fake keys in snapshots;
- Don't touch AudioRecorder*;
- Prompts.swift and Prompts.cs stay byte-identical;
- hud-* pictures stay pixel-identical unless an order says otherwise;
- No feature is removed;
- Never sync or show API keys;
- A custom mode's instruction is sent as data, and is never logged beyond what history stores;
- mode context (selected text/clipboard) is read only when the mode turns it on, sent as data, never logged.
- WO-102 (the Ask eval) stays parked.
- Never disable or skip tests.

*The usual rules apply too: new strings in all seven languages (`python3 i18n/check.py`); `dotnet test
windows/tests/TypelessCore.Tests`, once as it is and once under `LANG=de_DE.UTF-8 LC_ALL=de_DE.UTF-8` for new tests that show
figures (`EnglishUi`), and the `scripts/ci` unittests; Swift compiles first on CI and Windows' app is type-checked on Linux; logic
is decided in `TypelessCore` with shared cases in `testdata/`; each batch writes `docs/evolution/reports/round-31{a,b}.md` and
updates its own paragraphs of `docs/DESIGN.md`.*

## Batch A

### WO-209: Settings for a website

Mail, a chat and a code review are all "Chrome" to the app. Someone who writes mail in a browser can't have what an app's
profile gives them (a mode, a style, Return, a language).

- **Add app** on Apps gets a second way in: **Add website**, one field that takes "mail.google.com" or a pasted address and keeps
  the host ("https://mail.google.com/mail/u/0" becomes "mail.google.com"; "www." comes off; no path, no port, no user). A site's
  card is an app's card with a globe and the host; everything a profile can set, it can set. A rule for "google.com" also counts
  for its subdomains; the longest one that fits wins. Bad input says why under the field.
- A dictation in a browser takes the site's profile if there is one, else the browser's own, else none.
- **Read only when it's needed:** the address is asked for only while at least one website rule exists, only for a known browser
  in front (Safari, Chrome, Edge, Brave, Arc, Vivaldi, Opera, Firefox and their beta builds as far as the code knows them), once
  as the recording starts, off the main thread, with a deadline that never holds up the start (say which). On macOS through the
  Accessibility the app has already (the web area's URL or the window's document), **no new permission and no Apple events**; on
  Windows through UI Automation. Where a browser gives nothing, the browser's profile is used, and nobody is told off.
- Only the host is kept, for this dictation, in memory. **Never logged, never in History, never sent.** A private window is
  treated as any other, for the same reason; the row's "?" says all this in two sentences.
- It syncs and is exported with the apps' profiles. An older app must keep such an entry and not run it for a wrong app: say how.
- Cases: hosts from addresses (IDN, ports, IPv4, localhost, "file:", nothing), which rule wins, a deleted mode, sync with an
  older app. Pictures: Apps with a website, and the field with an error.

## Batch B

### WO-213: A clean-up's extra line doesn't land in the text

The quality bench counts two clean-ups wrong that are likely in real use: one that starts "Here is the cleaned text:", and one
with quotation marks round the whole of it.

- A step of our own after `Prompts.*`' tidying, which stays as it is: **an opening line that hands the text over** comes off when
  it stands alone on the first line (or before a colon and a line break), says "cleaned", "corrected", "transcript", "text" or the
  like in one of the nine languages, and nothing like it was said. **One pair of quotation marks** round the whole comes off when
  the speaker said none. Take the lists and helpers from `ModeAnswerCheck` where they fit, instead of a second set.
- When it can't be told, the text stays as it is. **A word that was said is never lost**: that's worse than an extra line.
- It works on the finished answer and on one that is put together from parts (`SegmentedPolish`), and the live preview doesn't
  flicker: say what the preview shows.
- At least 40 shared cases, half of them texts that must stay (a mail that dictates "Here is the text:", a quotation).
- Renew the bench's baseline and give the score before and after.

### WO-214: The bench's other three

- Japanese: a replaced word or a snippet gets a space next to kana ("Claude に"), which Japanese doesn't write. Decide it in one
  place for snippets, words and joining, for Japanese only; Chinese keeps what it does today, and say what that is.
- Chinese followed by an English part without clean-up is joined without a space, while clean-up puts one in mixed text. Read
  what the tests hold and why, and either make the two agree or say why not.
- Read `docs/evolution/reports/round-30a.md` for the fifth. Leave it if the check has to stay loose.
- Anything else in joining and spacing you find wrong while there, with a recording for each.

## Batch C

### WO-215: The settings window is as quick as its budgets

3.24.0's first measurements (Windows x64, `docs/evolution/reports/round-30c.md` says how): the dictation's own waits are far
inside their budgets (2.8 ms and 0.3 ms at the 95th percentile), the window isn't.

| | Median | p95 | Target (p95) |
|---|---:|---:|---:|
| Words opens (1,000 words) | 471 ms | 691 ms | 150 ms |
| A keystroke in Words' find field | 62 ms | 488 ms | 16 ms |
| Settings opens | 113 ms | 478 ms | 300 ms |
| History opens (5,000 dictations) | 121 ms | 443 ms | 300 ms |

- **Find out what takes the time** before changing anything: which part is rows, which is page, which is a first use of a control,
  and whether the p95 is one run of ten (a collection, a first use) or spread. The report has the breakdown.
- Windows: a list builds only the rows near the view, everywhere `BoundedList` is used, Apps included, and re-uses them as it's
  filtered. Nothing about how it looks changes, nor its keyboard, its Undo, its star, its screen reader ("12 of 1,000").
- A keystroke filters without building what isn't seen; the work behind it is off the UI thread or small enough not to matter.
- **macOS gave no numbers:** "the settings window didn't come on screen within 5 s". The measuring run is a bare process on a CI
  runner; the snapshot runs that show live windows (`*-live`) do get theirs. Read how they do, fix it, and read the macOS code
  for the same costs (a list of 1,000 rows, a filter on each keystroke).
- The fences (`scripts/ci/measure-budgets.json`) stay off until the next run has numbers for both.
