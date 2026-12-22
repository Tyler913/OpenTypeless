# Round 16a judge: 3.15.0 (main `2ab72bf9`, PR 118), both apps

*Judge 16a, 2026-12-22. Pictures: the `ci-screenshots` branch, `pr-118/{macos,windows}/…`. Its `SOURCE.txt` is commit
`48533648` (run 50979607886), which has the same content as main (`2ab72bf9` is the merge). I read both `summary.md`
files, and every scenario's `trimmed.txt`, `wordbreaks.txt` and `layout.txt`. I looked at these pictures on both apps:*
- *every `default-en-*` page in en-light, and `narrow-en-{general,keys,ai}`;*
- *`bottom-en-{keys,ai}`, `wide-en-general` (macOS), `search-en`, `landed-en`, `popover-en`, `onboarding-en-{3,4}`;*
- *en-light-used: `default-en-home`, `wide-en-home`, `history-conversation-en`, `history-filter-questions-en`;*
- *`default-de-general`, `narrow-de-keys`, `default-en-keys` dark, and the Get started ring zoomed in on both apps;*
- *for comparison, 3.13.2's `main/*/en-light/narrow-en-general.png`.*

*I read the code at `claude/judge-16a` (= main, 3.15.0). Local checks:*
- *`dotnet test windows/tests/TypelessCore.Tests`: 742 passed, 9 skipped, 0 failed.*
- *`python3 i18n/check.py`: 1047 strings, 0 problems.*
- *`New cut lines`: "none" on both apps, against `main` (e4abab12).*
- *WO-102 (the Ask eval) still hasn't run, so Ask answers have still never been measured.*

The scale is the same as 13a–15b. A 10 is better than anything on the market, and a 5 is the average competitor. Scores
are conservative: a score drops for anything the owner would see in a week of daily use. Δ is against **15b** (3.13.2).
The pages were regrouped, so each row of the table maps to its old row: Shortcut → Keys & modes; General → Recording &
text + General; Vocabulary & Style → Words + Style; Providers and Models → the two halves of AI providers. That keeps the
averages comparable.

## Scores (3.15.0 vs 15b)

| Module | macOS | Δ | Windows | Δ | Main evidence |
|---|---|---|---|---|---|
| Home | 8.75 | +0.25 | 8.5 | +0.25 | **Better:** Ask is on Home now. Every mode tile has a "›" to its row, and once you've dictated, the legend is one line with "How it works ›" (`*/en-light-used/wide-en-home.png`). The Windows ring has a track, faint but there (`windows/en-light/default-en-home.png`). **Still wrong:** at 1600 Home stays in the 960 column, with about 210 pt empty on the left, so the six tiles are never 6 × 1. Ask's caption "Set a key ›" sits beside the tile's own "›", so the tile shows two chevrons |
| Recording & text + General | 8.75 | 0 | 8.75 | 0 | **Better:** Recording & text is the best-balanced page in the app: 405 / 413 pt (`macos/en-light/layout.txt`), and everything on it is about dictating. **Still wrong:** General is now three short cards, 170 / 304 pt, and the window under them is empty (`macos/en-light/wide-en-general.png`). Diagnostics sits inside "Updates". "Press Return after inserting" (Recording & text, `GeneralPage.swift:102`) and the Send key (Keys & modes, `ShortcutPage.swift:399-413`) do the same job and override each other (`SessionController.swift:1903-1912`), yet they sit on two pages |
| Keys & modes | 8.75 | 0 | 8.5 | 0 | **Better:** Ask is beside the dictation key, and Translation and Live preview live here now. **Still wrong:** the modes aren't one family on the page. They're four separate sections, and the names differ: Home's "Edit selection" is "Edit selected text by voice › Command mode" here (`ShortcutPage.swift:600-605`). Ask is still **Not set** by default, and there's no quick key picker for it. Links, a power-user feature, takes the right column. The page is the longest in the app (938 pt, Windows 1007). CI measures its columns with the Links fold open, which nobody else sees: it's closed by default (`ShortcutPage.swift:475`) |
| Words + Style | 9.5 | +0.25 | 9.5 | +0.25 | The 15b 3:1 hole is gone. Words is one column holding its bounded lists, and Style gives strength its only home, with before/after (`*/en-light/default-en-{words,style}.png`). Style is short but complete |
| Apps | 9.0 | 0 | 8.5 | 0 | Unchanged apart from being one column |
| AI providers: keys | 9.0 | 0 | 8.5 | 0 | The Providers ↔ Models ping-pong is gone. "Add key" now lands on the card on the same page. But the page is 2½ screens. Adding a provider is offered twice, as the title's **Add provider** menu and the "Add a provider" list, and the list is a scroller inside the page's scroller (`*/en-light/bottom-en-ai.png`) |
| AI providers: models & spend | 9.0 | +0.25 | 8.5 | +0.25 | The duplicate strength control is gone: it's "Strength: Standard ›" now (`default-en-ai.png`). Spending covers the whole pipeline, but it's the last card at the very bottom, and nothing near the top says what this month cost or whether a limit is set |
| History | 9.5 | +0.25 | 9.5 | +0.25 | WO-97 and WO-99 hold. On a question, the bar's Copy is the answer, with a "Copy question" link. There are filter chips. The three-turn conversation lists its turns with the current one marked. Over 1300 the page takes the full width, with the list at 340 (`*/en-light-used/history-{conversation,filter-questions}-en.png`). **Nits:** "Follow-up to: …" now repeats the conversation shown under it and is always cut. The footer's "· 111 KB" is all of History's size, even when only questions are shown |
| Scratchpad / panel / search / **sidebar** | 8.0 | −0.25 | 8.0 | −0.5 | **MF-1: at the minimum window size, the sidebar no longer fits.** On macOS, "App" and General run under the status chip, and the app's name is cut to "OpenTypel…". On Windows, AI providers and General are hidden behind the chip, including the page that's selected (`*/en-light/narrow-en-general.png`, `*/de-light/narrow-de-keys.png`). 3.13.2 fit (`main/*/en-light/narrow-en-general.png`). **MF-2:** the Windows group labels are as big and heavy as the pages (`windows/en-light/default-en-general.png`). On macOS, search results wrap "Recording & / text › Microphone" over 3 lines (`macos/en-light/search-en.png`). **Better:** the panel has an Ask tile |
| Onboarding | 8.25 | 0 | 8.25 | 0 | The strings name the new pages ("Settings → AI providers"). The last page ends at "Start dictating" and never mentions the other modes (Ask, Translate, Edit selection), so they're only found on Home |
| HUD | 9.25 | +0.25 | 9.25 | +0.25 | 15b MF-2 is closed. Pressing Ask to follow up keeps the card, dimmed, with "Listening…". A slip brings it back as it was, and "Following up · question 2" isn't cut (`*/en-light/hud-answer-followup{,-listening}.png`) |
| Performance | 9.0 | 0 | 8.25 | 0 | 15b MF-1 is closed. The race is capped at 4 and billed as answer or estimate (`RaceBilling.swift`, shared `race-billing-cases.json`), and early clean-up builds its keys off the main/UI thread. The eval wasn't re-run, so latency after WO-95 isn't measured. New: History counts kinds and filters the whole list on every body update, inside a `GeometryReader`, so this runs on every frame of a live resize (`HistoryPage.swift:40-42`) |
| Accuracy / LLM quality | 7.75 | 0 | 7.75 | 0 | Unchanged. WO-102 hasn't run |
| Feature completeness | 9.75 | +0.25 | 9.75 | 0 | New: History filters and conversations, the Ask tile, and the follow-up card. Windows was already at 9.75 |

Averages: macOS **8.88** (15b: 8.79, +0.09), Windows **8.68** (15b: 8.63, +0.05).

## Does the new structure work for daily use?

**Mostly, yes.** Measured against 15b's goals:
- **One home per setting:** done for strength. Not yet for Send key vs Press Return (SF-2).
- **Words and Style apart:** done, and both read well.
- **Recording out of General:** done, and it's a good page.
- **Providers + Models:** done, but long (SF-5).
- **History full width:** done.

Search for an old title still lands. "models", "providers", "shortcut", "Vocabulary & Style" and 快捷键 are shared cases.
The old deep links map (`SettingsPages.swift:12-17`, `settings-page-cases.json`), and the Fix buttons land on the new
pages (`HomePage.swift:173-187`). ⌘1…⌘9 and Ctrl+1…9 follow the nine pages exactly (`AppDelegate.swift:254-261`,
`SettingsWindow.xaml.cs:430-460`).

Four things hold it back:

1. **The sidebar paid for the labels and doesn't fit any more (MF-1, MF-2).**
   - It has three labels for groups of 5, 1 and 1. "AI" heads one page, and "App" heads one page.
   - On Windows each label is a 40 px row in body type, so it reads as a tenth page.
   - Together they push the list past the minimum height on both apps.
   - System Settings labels nothing. It separates groups with space. Windows 11 Settings has no labels.
   - **Fix:** keep "Dictation" as the only label. Put AI providers and General in a last group with no label, apart by
     the group gap. Draw the label small and secondary on Windows, as macOS does.
2. **Keys & modes is a list of sections, not the modes family.**
   - Home shows six modes as peers. Keys & modes spreads them over four sections with other names, and the help and
     Links take the right column.
   - **Fix:** one **Modes** section at the top: a row per mode, with its glyph, name (Home's names), one line, its key
     chip and its switch. Each mode's options go in a fold under its row (translation target, the edit key).
   - Ask gets Common keys, as the dictation key has, so setting it is one click.
   - Links move to General.
   - That also balances both pages: General gets a second real section, and Keys & modes loses its longest card.
3. **General is too thin, and grouped by accident** ("Diagnostics" under "Updates"). With Links, and "About &
   diagnostics" as its own card, it's a real App page.
4. **AI providers is long.**
   - It's right to have one page. But spending is at the very end, and "Add a provider" is in two places.
   - **Fix:** a one-line spend summary under the title ("This month $0.41 · No limit ›"), landing on Spending. Fold the
     Add-a-provider list by default, with its count, since the title's menu adds directly.

**Consistency between the apps is good.** Same order, same groups, same layouts (`layout.txt` matches within a few
pt), same landings. The only visible split is the sidebar label style (MF-2).

**Empty space:**
- General at every size.
- Home at wide (it stays at 960).
- Style at wide. That's fine, it's short and single.

**Onboarding into the new pages:** the flow is fine, but it doesn't hand over. After "You're all set" nothing says there
are more modes. Add one line on the last page: "More: Ask · Translate · Edit selection — set them up in Keys & modes ›"
(SF-7).

## Claims checked

| WO | Claim | Verdict |
|---|---|---|
| 95 | Race billed as answer or estimate, cap 4, keys off the main thread | **Holds** in code (`RaceBilling.swift`, `SegmentedPolish.runParts`) and in shared cases. Latency isn't re-measured (WO-102) |
| 96 | The card stays during a follow-up and comes back after a slip | **Holds** (`hud-answer-followup-listening.png`, `AskConversation.after` cases) |
| 97 | Copy answer, the count footer, the chip, the ring track, token-safe previews, Variables insert | **Holds**. The ring track is faint on both apps but present |
| 98 | One home for strength, Ask as a mode, help once | **Holds** for strength and Ask. Modes as one family on the *settings* side doesn't (see above) |
| 99 | Chips, conversations, full width | **Holds** on both apps |
| 100 | Sidebar regrouped, old names map, small-caps labels | **Mostly holds.** The mapping is complete and tested. **The labels aren't small on Windows (MF-2), and the sidebar overflows at the minimum size (MF-1)**, the risk the WO-100 report itself named |
| 101 | Two columns only for peers; CI column check | **Holds**: every two-column page is under 2.5×. But Keys & modes is measured with its Links fold open (SF-6), and the rule passes a short two-column page like General that would read better single |

## MUST-FIX (3.15.1, patch)

**MF-1: The sidebar doesn't fit at the minimum window size (both apps).**
- **macOS:** the status chip and About line are a `safeAreaInset` with no background (`SettingsWindow.swift:405-413`).
  - At 860 × 540 the list runs under them: "App" and General are drawn under "Needs setup", and the version line sits
    on General (`macos/en-light/narrow-en-general.png`, `macos/de-light/narrow-de-keys.png`).
  - The scroller also takes width, so the name is cut to "OpenTypel…".
- **Windows:** the `PaneFooter` (`SettingsWindow.xaml.cs:104`) covers the last items. At 844 × 531, AI providers and
  General can't be seen at all, even when General is the page shown (`windows/en-light/narrow-en-general.png`).
- 3.13.2 fit on both (`main/*/en-light/narrow-en-general.png`). The two extra labels (each about 32 pt on macOS and
  40 px on Windows) are what pushed it over.
- **Fix (WO-103):**
  - "Dictation" is the only label. AI providers and General form a last, unlabelled group.
  - On Windows, the label is caption size and secondary, and items are 36 px, as in Windows 11 Settings.
  - On macOS, the inset gets the sidebar's opaque surface, so nothing can draw under it.
  - The snapshot tools write `sidebar.txt` (the last page row's bottom and the footer's top) at every size and in
    every language. `check_snapshots.py` fails when they overlap.

**MF-2: The Windows group labels look like pages (Windows).**
- `SettingsWindow.xaml.cs:437` adds a bare `NavigationViewItemHeader { Content = title }`. Its default style is 14 px,
  semibold-looking, a 40 px row, and the same colour as the items.
- So "Dictation", "AI" and "App" read as three more pages. macOS draws them as small grey section labels
  (`windows/en-light/default-en-general.png` vs `macos/en-light/default-en-general.png`). This is the owner's own
  finding.
- **Fix (WO-103):** content is a `TextBlock` in the Caption role, `Ui.Secondary`, left-aligned with the item text, and
  the header's row is at most 28 px. Same as macOS's `Section` header: the same size relative to the items, and the same
  colour token.

## SHOULD-FIX

1. **Modes are one family on Home but not in Settings.**
   - Keys & modes has four sections with different names: "Edit selected text by voice › Command mode" vs Home's "Edit
     selection" (`ShortcutPage.swift:600-605`, `Components.swift:389`).
   - Ask is still Not set by default, with no common-keys picker.
   - Links take the right column.
   - (WO-105)
2. **Send key and "Press Return after inserting" are one job on two pages.** The Send key wins
   (`SessionController.swift:1903-1912`), and neither row says so. Put both in Keys & modes › "Finish and send", with
   one line saying the Send key takes over when it's set. Apps keeps its per-app override. (WO-105)
3. **General is thin and mis-grouped.** Diagnostics is under "Updates" (`GeneralPage.swift:345`). Give it an "About &
   diagnostics" card, and move Links here from Keys & modes. (WO-105)
4. **Home doesn't use the window at wide sizes** (`HomePage.swift:33`, `PageFrame.maxWidth`). Over 1300, take the width
   as History does: the hero and stats at most 1200, the mode tiles 6 × 1. Ask's "Set a key ›" loses its own "›"
   (`Components.swift:408`), because the tile already has one. (WO-106)
5. **AI providers is 2½ screens.** Add a spend line under the title that lands on Spending. Fold "Add a provider" by
   default, with its count, since the title's **Add provider** menu adds directly. (WO-107)
6. **CI measures states nobody sees, and its summary is stale.**
   - `layout.txt` measures Keys & modes with the Links fold open (`ShortcutPage.swift:475`,
     `linksOpen = UISnapshots.active`). Measure `default-*` with folds closed, and open them only in `bottom-*` /
     `links-*`.
   - `summary.md` still describes "Shortcut", "Models", "Vocabulary & Style" and "General landed on a row far down".
   - The column rule should also say that a page under one screen tall is `.single`.
   - (WO-104)
7. **Onboarding doesn't lead into the modes.** The last page gets one line of the other modes, linking to Keys & modes.
   (WO-108)
8. **Small landings:**
   - The panel's Ask "Set a key ›" opens Keys & modes without landing on the Ask row (`MenuPopover.swift:160`). Home's
     does land.
   - The panel's **Fix** opens the page and doesn't land (`MenuPopover.swift:251`). Home's lands on the anchor.
   - macOS search results wrap the page name mid-name ("Recording & / text › Microphone"). Keep the page name whole (no
     break inside it) and wrap only at " › ".
   - Search shows two plain "Microphone" results (the permission and the section). Title the permission row's index
     entry "Microphone permission".
   - (WO-104)
9. **History nits.**
   - Hide "Follow-up to: …" when the Conversation section is shown under the answer, because it says the same thing,
     cut.
   - The footer's size is of all History: under a chip, say "· 111 KB in all", or drop it.
   - Count kinds and filter only when the records, the search or the chip change, not on every body update inside the
     `GeometryReader` (`HistoryPage.swift:40-42`). Do the same in the Windows twin (`HistoryPage.cs:714`).
   - (WO-104; the performance part is WO-109)

## Version

- MF-1, MF-2 and the detail fixes (WO-103, WO-104) → **3.15.1**, patch: they're fixes to what 3.15.0 promised.
- The modes family on Keys & modes, General and AI providers rebalanced, Home full width, the onboarding hand-off and
  the History memo (WO-105…109) → **3.16.0**, minor: they move rows and add small UI.
- Nothing here is a major: the model and the flows stay.
- WO-102 (the eval, needs the owner's key) is still open.
