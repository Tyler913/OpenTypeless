# Round 33a: WO-217a, six places

*Step 1 of round 33, both platforms and the shared core. Pictures: `../research/4.0/` 03, 04, 05. WO-218a (tokens, stage, list and
detail) ran beside it in another worktree.*

## What changed

**The sidebar** has six places on both: Home, History, Modes, Words, Apps, Settings (`SettingsPlace`), one list with no labels. Symbols are
outlines with no tile and no hue; the chosen one is ink on macOS, filled on Windows with the accent bar as before. The search is on top with
its shortcut in the empty field (⌘K; "Search · Ctrl+K"). The foot is one line: the state (the app's tile at rest on macOS, a dot
otherwise) and the version. It leads to what's missing, else to Home. 208 wide, on macOS wider when a name in one of the languages needs it.

**Settings** has the tabs General, Recording & text, AI providers; **Words** has Words and You (today's Style page). `PlaceHead` on both
draws the place's name and the tabs over the page. It stays as a tab is chosen, so the tab keeps the focus and only the chosen tab's page is
built. A tab with a setup issue has the warning dot, as its place has in the sidebar. **Modes** is today's Keys & modes page.

**Names.** `SettingsPages` in both cores: `home, history, modes, words, words/you, apps, settings/general, settings/recording, settings/ai`,
and `modes/<dictate|ask|edit|translate|keys|a mode's ID>`. Old names lead on: `keys` and `shortcut` to `modes/keys` (they were asked for to
set a key), `style` to `words/you`, `vocabulary` to `words`, `recording`, `general`, `ai`, `providers`, `models` to their tabs, `settings`
to its first tab. A link to a mode lands on its page.

**Search.** Every entry is re-paged; three new ones for the project's links. The second line has at most two steps ("Settings › AI
providers"; tab › section where a tab has two rows of one name; place › section elsewhere). Both apps draw the core's path.

**Shortcuts.** ⌘1…⌘6 / Ctrl+1…6 open the places (the View menu says them). ⌘K / Ctrl+K always focuses the sidebar's search; ⌘F / Ctrl+F as
before (History's own on History). ⌘, now opens the place Settings; before it opened the window on its last page.

**About & diagnostics** (Settings › General) has the three links of the old foot, a row each.

**Icons on Windows:** `layer` and `options` were added to the app's icon font (`make-icon-font.py`), for Modes and Settings.

**Pictures and checks.** Files take the page's raw value with a `-`: `default-de-settings-ai.png`, `narrow-en-words-you.png`; `keys-…`
pictures are `modes-…`. `UISnapshots`, `FitProbe`, `TrimAudit`, `check_snapshots.py` and `test_checks.py` follow. `BASELINE_RENAMES` maps 3.25's
picture names to the new ones, so the first run compares a renamed picture with its old self: a cut that was there isn't new, a cut
that's new fails. `trim-allow.txt`, `run_measurements.py` and `readme_images.py` name nothing that moved.

## Decided while working

- **Words and You are tabs,** not halves side by side: at 860 wide neither half has room, and today's pages are each written for a whole
  column. Step 2 may put them side by side where it's wide enough.
- **A tab's page is as wide as its head.** AI providers, Words and You were 720 and centred; under a head as wide as the frame they looked
  adrift, and changing tabs moved the left edge.
- **AI providers' "?" and Add provider** stood beside its title, which the head has now. They end the page's first line, after the spend.
- **The Windows foot keeps its dot at rest:** the app's mark is in the title bar.

## Accepted

| | |
|---|---|
| Six places, the search with its shortcut, the foot | done on both |
| Every older name, link, result, notification, `SetupIssue` | shared cases: `settings-page-cases.json` (places, pages, links, a row for every line of the README's table, every moved row), `settings-search-cases.json` with the path shown |
| Page switching as fast | one tab's page is built at a time; not measured here (CI's `words_open`, `history_open`, `settings_open`) |
| Pictures for each tab | every size, in every scenario |

## Checks

| Check | Result |
|---|---|
| `i18n/check.py` | 1289 strings, 0 problems |
| `test_design_tokens.py` | passes |
| `dotnet test` TypelessCore.Tests | 991 passed, 15 skipped (as before), 0 failed |
| Windows app type-check | compiles, no new warnings |
| `scripts/ci` unit tests | 214 pass |

**Not checked here:** Swift doesn't build on this machine; the macOS code was read through, not compiled. No picture of either app has been
looked at: `PlaceHead`, the foot and the search field's hint need eyes on CI's first run, in German and French at `narrow-*`.

## Left

- `HueTile` (macOS) and the GitHub logo assets of the old foot have no use left. Not removed, since `Components.swift` was WO-218a's.
- Comments in `DesignSystem.swift` and `.cs` and DESIGN.md's paragraphs on the sheet and on modes still say "Keys & modes" (WO-218a's files).
- README's pictures and text show 3.x until 4.0's are taken.
