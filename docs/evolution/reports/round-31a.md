# Round 31, batch A: WO-209

*2026-12-23, on `claude/round-31a`. Nothing here was seen running: the Swift compiles on CI only, and Windows was
type-checked on Linux. No real browser was asked for its address yet, on either system.*

## WO-209: settings for a website

**What changed**
- **Apps has a second row, Add website.** It opens one field that takes "mail.google.com" or a pasted address and keeps the
  host. What's wrong is said under the field. A site's card is an app's, with a globe and the host. It sets all an app's does.
- **Which settings a dictation gets:** the website's (the longest rule that fits, subdomains included), else the browser's own,
  else none.
- **What is read, and when.** The browser is asked only while there is a website in the list, only when it's a browser the code
  knows, and once, as the recording starts. macOS reads the window's `AXDocument`, else the outermost page's `AXURL`, through
  the Accessibility access the app has. Windows reads the outermost page's address in UI Automation, else the address field
  (Chromium's and Firefox's), never while it has the focus. No new permission, no Apple events.
- **The deadline is 0.3 s, and the start doesn't wait for it.** The recording runs on with the browser's settings, off the main
  thread. An answer in time is taken up, one that's late is dropped. The spoken language changes only while nothing has been sent for
  transcription. A mode picked by digit meanwhile stays.
- **What is kept:** the host, in memory, until the settings are picked. The log says "a website's settings". History names no
  profile. The host isn't sent. The "?" says so in two sentences.
- **It syncs and is exported** with the apps' profiles.

**An older app**
- In the sync folder the websites are a collection of their own, `sites`. An older app leaves a collection it doesn't know in
  the file as it is.
- In an exported file, or after going back a version, the entry stays in the list as an app called `site:mail.google.com`. No
  bundle ID and no executable has a colon, so it never runs for an app.

**Worth knowing**
- **Another tab at the release:** the text goes only into the same browser, else to the clipboard, but it can go into another
  site there. Return isn't pressed then: the address is read a second time before it (added at the merge), and where it's
  another page or the browser doesn't say, the text stays unsent.
- A retry right after a failure has the website's settings, from memory. One from History later has the usual ones, since the
  record can't say it was a website's. The mode is kept, as always.
- A history entry can show the website's mode by name, as for an app's.
- The panel's "In Chrome: …" line still tells the browser's own settings.
- `docs/DESIGN.md` said a browser's address needs the Automation permission. That's so for Apple events only; corrected.
- "https://gmail" is accepted (an address can be one word, as on a company's network); "gmail" alone is refused.

## Checks

| Check | Result |
|---|---|
| `python3 i18n/check.py` | 1289 strings, 7 languages, 0 problems (11 new) |
| `python3 scripts/ci/test_design_tokens.py` | 40 passed |
| `dotnet test windows/tests/TypelessCore.Tests` | 959 passed, 14 skipped (the timed ones) |
| The new tests in German | 31 passed |
| Windows type-check | No errors; 4 warnings, none in new code |
| `scripts/ci` unittests | 210 passed |
| Shared cases | `website-cases.json`: hosts (international names, ports, IPv4, localhost, "file:", nothing), which rule wins, when a browser is asked. `sync-cases.json`: 7 more, an older app and a deleted mode among them |

**Pictures** (en-light-used, both apps): `apps-website-en.png`, a website open; `apps-website-error-en.png`, the field with an
error. Not looked at yet: they're made on CI.

## Not done
- Trying it in real browsers. Best first: Chrome, Safari and Firefox on macOS (Chrome may not give its page tree until something
  asks for it, so the first dictation may go by Chrome's own settings), Chrome, Edge and Firefox on Windows.
- The README's feature list doesn't name it (eight languages; for the release).
