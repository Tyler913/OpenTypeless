# Round 19b judge: 3.21.0 (branch head `bdcef674`, PR 123), both apps

*Judge 19b, 2026-12-23. Pictures: the `ci-screenshots` branch, `pr-123/{macos,windows}/…`. Its `SOURCE.txt` is commit
`42801f7b` (run 51197357557). The head I judge differs from it only by a CI gate fix and a picture-only fix. I read about
70 pictures, and these are the ones the scores rest on:*
- *Home: `default-en-home`, `wide-en-home` (en-light-used, both), `default-de-home` (macOS de-dark), `narrow-fr-home`
  (Windows fr-dark);*
- *Keys & modes: `default-en-keys`, `keys-custom-mode-context-en` (en-light-used, both, the second one enlarged),
  `narrow-de-keys-custom-modes` (de-dark, both), `wide-fr-keys` (macOS fr-light), `default-zh-keys` (Windows zh-light),
  `bottom-en-keys` and `keys-custom-modes-full-en` (macOS), `keys-custom-mode-edit-en` (Windows);*
- *History: `default-en-history`, `history-redone-en` (both), `history-long-en`, `history-conversation-en`,
  `narrow-de-history-long` (macOS), `history-long-end-en`, `narrow-en-history` (Windows);*
- *Apps: `apps-mode-en` (both), `default-en-apps` (macOS), `crowded-en-apps` (Windows). AI providers: `default-zh-ai`,
  `crowded-en-ai` (macOS), `default-de-ai` (Windows de-dark);*
- *Recording & text, Words, Style and General: one or more on each app, in en, zh, de and fr;*
- *the panel: `popover-{en,de,zh,fr}` on both, `popover-en-recording` on both, `popover-en-ask` (Windows);*
- *the HUD: `hud-answer-long`, `hud-custom`, `hud-recording`, `hud-answer`, `hud-finishing`, `hud-error` (both);*
- *`onboarding-de-4` (macOS), `onboarding-fr-4` (Windows), `scratchpad-zh` (macOS), `scratchpad-de` (Windows),
  `search-zh` (Windows).*

*I read the code of rounds 22 to 24 where a claim or a picture led me, and `reviews/round-18b-judge.md` and
`round-19a-judge.md` for the rest. What I ran: `python3 i18n/check.py` (1140 strings, 7 languages, 0 problems), the
`scripts/ci` unittests (164 pass), and `PerformanceTests` in Release with `OPENTYPELESS_PERF=1` (9 pass, every budget
met). **I didn't run the full `TypelessCore.Tests` suite.** Facts from CI:*
- *Unexpected trimmed 0, clipped 0, word breaks 0. The only squeezed lines are the two allowed Windows French ones.*
- *The macOS pictures come from the Intel Mac, because GitHub had no arm64 runner. **So this run has no `*-live` picture
  and no macOS performance number.** macOS' Performance score is carried over, not measured.*
- *Every macOS `popover-*.png` that lists modes is shifted, so its left side is cut. The cause is the snapshot's own text
  probe, it's already fixed, and I don't mark it down.*

The scale is the same as 13a–18a. A 10 is better than anything on the market, and a 5 is the average competitor. Scores
are conservative: a score drops for anything the owner would see in a week of daily use. Δ is against **18a** (3.19.0),
and the rows are the same.

## Scores (3.21.0 vs 18a)

| Module | macOS | Δ | Windows | Δ | Main evidence |
|---|---|---|---|---|---|
| Home | 9.5 | 0 | 9.25 | 0 | **WO-139 moved the band, it didn't remove it.** The month row now meets the title, but the empty space is under the grid: about 58 px on macOS and about 70 px on Windows (`default-en-home.png`), about 92 px in `macos/de-dark/default-de-home.png`, 45–50 px at wide |
| Recording & text + General | 9.25 | 0 | 9.25 | 0 | Unchanged. Small: Windows' number boxes draw the number about 3 px above its unit ("100 mots/min", `default-fr-general.png`) |
| Keys & modes | 9.25 | −0.5 | 9.0 | −0.5 | **The page is crowded, and the new rows made it worse.** It has six sections. "New mode" is at y≈735 of 760 on macOS and off-screen on Windows (`default-en-keys.png`). A mode's editor unfolds in a column about 400 wide and runs off the page. The Model value is cut in the middle on macOS ("Same as clean-up…i-3.1-flash-lite)", `keys-custom-mode-context-en.png`). Windows puts Model on the left under its label while Context is on the right |
| Words + Style | 9.5 | 0 | 9.5 | 0 | Unchanged |
| Apps | 9.5 | +0.25 | 9.25 | +0.25 | **WO-141 holds:** the summary reads "Email reply · English · Own preferences", and the fallback rows say "If “Email reply” can't run" (`apps-mode-en.png`). **Still:** an open app has 8 rows, two of them fallback-only |
| AI providers: keys | 9.25 | 0 | 9.0 | 0 | Unchanged |
| AI providers: models & spend | 9.25 | 0 | 8.75 | 0 | Unchanged |
| History | 9.75 | 0 | 9.75 | 0 | **WO-142 and 163 hold:** versions can be copied and put back (`history-redone-en.png`), and Export is one submenu. Long comparisons are folded, bounded and have "1 of 5" (`history-long-*`). **Still:** what clean-up changed starts closed on every dictation, under "Earlier versions · 2" (issue 8). The pictures open both, so they hide that |
| Scratchpad / panel / search / sidebar | 9.5 | 0 | 9.25 | −0.25 | **WO-154 and 160 hold:** the panel lists your modes with their keys and says "In Mail: Email reply". **But Windows' panel can open too short:** `en-light-used/popover-en.png` is 637 tall with a scroll bar and hides Recent's three rows, where the other seeded English panels are 724 |
| Onboarding | 9.0 | +0.25 | 9.25 | +0.25 | **WO-138 holds:** "Deine Modi" and "Vos modes" are named, and the hole above the button is about 70 px, not 140 (`onboarding-de-4.png`, `onboarding-fr-4.png`) |
| HUD | 9.25 | −0.25 | 9.25 | −0.25 | The pictures are as good as before. **But the capsule of a redo shows ✕ and ■ that do nothing** (issue 3). This is older than 3.21.0. It matters more now, because a mode on a file can take up to 300 s |
| Performance | 9.25 | 0 | 8.75 | 0 | macOS wasn't measured this run. Windows' Core budgets all pass on Linux. `RedoVersions.display` has the least room: 1.67 ms of 5 |
| Accuracy / LLM quality | 7.75 | 0 | 7.75 | 0 | No eval yet (WO-102 parked). A mode's larger model should have helped here, but see issue 1 |
| Feature completeness | 9.75 | −0.25 | 9.75 | −0.25 | Context, subtitles and timed exports close three named gaps. **The per-mode model, as shipped, mostly doesn't deliver** (issue 1), so I take back a quarter |

Averages: macOS **9.27** (18a: 9.30, −0.04), Windows **9.13** (18a: 9.18, −0.05).

The small loss is honest. Rounds 22 to 24 added many things that work, and I found no lost data and no crash. But most of
the additions landed on a page that was already full, and one of the headline features is defeated by a default.

## What improved since 18a

- **Apps tells the truth** about what runs with a mode set, and the app's preferences reach the mode (WO-141).
- **History keeps up to three earlier versions** that can be copied and put back (WO-142), and drawing a long one is
  cheap while it's folded (WO-164).
- **A mode can take context, and can run on a transcribed file** (WO-145, WO-152). Its requests start ahead of time, with
  a cap of three (WO-144, WO-155).
- **Files export as subtitles and as timestamped text** (WO-153, WO-159, WO-162), from one Export submenu (WO-163).
- **The panel shows your modes**, their keys, and what runs in the app in front (WO-154, WO-160).
- **The instruction box grows** and shows the whole sample (WO-137).

## Issues ranked by impact

1. **A mode's own model mostly doesn't answer (WO-161, both apps, MUST-FIX).**
   - `CustomModes.run` calls `HedgedPolish.run` without a `hedgeDelay`, so the default of 0.55 s applies
     (`CustomModes.swift:399-401`, `HedgedPolish.swift:47`, `HedgedPolish.cs:43`). That number was measured for
     flash-lite models, as its own comment says.
   - The backup is on by default (`Settings.swift:34-36`) and keeps its own model (`CustomModes.routes`,
     `CustomModes.swift:346-353`).
   - So a larger or a reasoning model, the reason to choose one at all, is raced by the fast backup after 0.55 s. The
     first stream to start wins. The chosen model then loses and is billed anyway.
   - That it *usually* loses is my reading of the code and the defaults. I didn't measure it against live models.
   - A long file has the same problem in every mode, because a long prompt starts slowly. WO-158's longer first-token
     deadline rarely matters, since the backup has already won. **Fix: WO-165.**
2. **Keys & modes is crowded and doesn't lead with what matters (both, UI structure).**
   - "How it works" repeats onboarding and the panel, and it takes the top-right corner. Your modes start at the fold.
   - "Modes" and "Your modes" are two lists in two columns, while Home and the panel show one family.
   - Live preview is a recording switch, and Learn my style is only a link to Style.
   - A mode's row in the two-column layout is about 85 tall, against 49 in one column.
   - The editor never says which apps run the mode. Only the Apps page knows. **Fix: WO-169, WO-170.**
3. **A redo can't be stopped, and its capsule pretends it can (both).**
   - At idle, a redo shows the working capsule with ✕ and ■ (`HUD.swift:652-670`). Both call `escapePressed`, and
     `DictationSession.escape` in `.idle` only drops a waiting paste (`DictationSession.swift:253-256`,
     `DictationSession.cs:365-370`). The redo's task has no handle (`SessionController.swift:2909`), and Windows passes
     `CancellationToken.None` (`SessionController.Automation.cs:236-240`).
   - Until it ends, `redoing` blocks every other redo and "Use this version". **Fix: WO-167.**
4. **The Model pop-up is an endless menu (both).** `ModelsPage.models(of:speech:settings:)` gives every chat model, and
   OpenRouter has hundreds. They all go in one flat menu with no search. The snapshots can't show it, because the list is
   empty there. The searchable picker of AI providers already exists. **Fix: WO-171.**
5. **A mode's model isn't tied to its provider (both).** `selectPolishProvider` (`Settings.swift:594-599`) changes the
   clean-up's provider and leaves `mode.model`. After a switch from OpenRouter to Anthropic, each dictation in that mode
   asks Anthropic for an OpenRouter ID, fails and falls back. Nothing in the editor warns. An exported settings file
   carries the ID too. **Fix: WO-166.**
6. **Windows' panel can open too short** (evidence above). The log shows one render for that opening. My inference is
   that the second placement in `PopoverWindow.Open` (`:170-183`) can measure before Recent's rows have their templates.
   **Fix: WO-175.**
7. **Two messages send people to the wrong page (both).** "Links are off — turn them on in Settings → Keys & modes"
   (`SessionController.swift:3084-3085`, `SessionController.Automation.cs:389-390`), but Links has been in General since
   WO-105. And every timeout says "took too long to **start** answering … choose a faster **clean-up** model", also when
   the answer stalled halfway and when the mode has its own model. **Fix: WO-168.**
8. **History makes you open the comparison again for every dictation (both).** What clean-up changed is what the owner
   reads. In the app it starts closed (`showChanges = UISnapshots.active`, `HistoryPage.swift:1080`; Windows
   `HistoryPage.cs:2672`), and the detail is made anew for each record (`.id(record.id)`, `:232`), so nothing is
   remembered. It also comes after "Earlier versions", which is for rare days. The pictures open both, so no picture
   shows what people see. **Fix: WO-174.**
9. **Home's Activity band** is still there, under the grid. The weeks come from the width alone, so the width always
   decides the square. **Fix: WO-172.**
10. **An open app on the Apps page is long** (8 rows), and no picture shows the list as it really opens, with every app
    closed. **Fix: WO-173.**
11. **The README and the FAQ are out of date.** The README has no Ask, no modes of your own, no modes per app, no redo,
    no subtitles, no sync folder and no links. The FAQ names pages that no longer exist ("the Shortcut page", "the Models
    page", "General → Updates") and a log of 2 MB, while the app keeps a folder with one file a day. **Fix: WO-168.**
12. **Small, not ordered on their own:** the macOS panel's Translate glyph (two bubbles) isn't Keys & modes' (one), and
    the number boxes on Windows, above.

## Does the structure hold?

- **Do related settings live together?** Mostly. The exceptions are all on Keys & modes: Live preview belongs with
  recording, and Learn my style belongs with Style, where it already is.
- **Does a new user find the main things?** Home, the panel and onboarding: yes. On Keys & modes, a new user finds the
  dictation key at once, but not that they can make a mode of their own.
- **What can go out of sight without losing a feature?** The three "How it works" rows, as one line under the key. The
  fallback rows of an app that runs a mode. The Learn my style link.
- **Are lists bounded?** Yes, with one exception: the mode's Model menu (issue 4). Modes stop at 6, versions at 3, the
  panel fits the screen, and app profiles scroll in their own box.
- **Do long texts hold?** Yes. A long comparison in History is folded, numbered and bounded, and the page stays readable.

## The gate: what it can and can't see

- **WO-156's ink band proves nothing.** It covers both columns of the page (`INK_BANDS`, `check_snapshots.py:1031`). I
  painted over the Context and Model rows and measured again: 3.22 % on macOS and 2.51 % on Windows, against a limit of
  0.5 %. It would pass with both rows blank. Bands around the pop-ups alone drop to 0.00 % when blanked, and they have to
  be different on each app. **WO-176.**
- **No gate sees a panel that's cut at its side.** The side check looks at probed texts, and only the card backgrounds,
  icons and key caps were cut. I tried this rule on all 72 panel pictures: in each row of pixels, the 8 columns just
  inside each side must be one colour (max − min grey ≤ 10). It flags 21: the 20 shifted macOS panels and Windows' short
  panel with its scroll bar. The other 51 pass. **WO-176.**
- **A value cut on purpose isn't reported.** macOS' "Same as clean-up…i-3.1-flash-lite)" is a middle cut of a pop-up's
  value, and no list has it. WO-171 removes the cause.
- **Performance and the live pictures exist only on arm64** (`macos.yml:81`, `:171`). The jobs run side by side, so the
  Intel job can't know that arm64 got no runner. **WO-176** lets Intel measure on every run, with wider limits.
- **Windows' 5 ms budget for `RedoVersions.display`** holds at 1.67 ms here, about 3× room, where the other budgets have
  4× to 100×. It's the likeliest to flake. One frame, 16 ms, is the limit that matters to a user. **WO-176.**

## Claims checked (WO-137 to WO-164)

| WO | Claim | Verdict |
|---|---|---|
| 137 | The instruction box shows the whole sample | **Holds** (`windows/…/keys-custom-mode-edit-en.png`) |
| 138 | Onboarding names your modes, no hole | **Holds** (about 70 px are left) |
| 139 | Activity fills its card | **Partly.** The band is under the grid now |
| 140 | A missing platform keeps its baseline | **Holds** by reading |
| 141 | Apps says what runs | **Holds** (`apps-mode-en.png`) |
| 142, 146 | Versions, with pictures | **Holds** (`history-redone-en.png`) |
| 143 | Previews join lines well | **Holds** ("Hi Sam, The launch…") |
| 144, 155, 157 | Requests ahead of time, at most 3, context read once | **Holds** by reading |
| 145, 149 | A mode on a file | **Holds** by reading. It can't be stopped (issue 3) |
| 147, 148, 150 | Kept text, a failed early request, no dead menu | **Holds** by reading |
| 151 | Each platform keeps its own time | **Holds** (`SOURCE.txt`) |
| 152 | Context for a mode | **Holds** (the row in both pictures) |
| 153, 159, 162 | Subtitles, no drift, timestamps | **Holds** by reading and shared cases |
| 154, 160 | The panel's modes | **Holds** on macOS. On Windows the panel can open too short (issue 6) |
| 156 | A picture and a band for Context | **Partly.** The picture is there, the band proves nothing |
| 158 | A longer first-token deadline, and a message that says so | **Partly.** The backup answers first, and the message covers other timeouts |
| 161 | Each mode can use its own model | **Doesn't hold in use** (issues 1, 4, 5). The setting is stored and sent |
| 163 | One Export submenu | **Holds** by reading |
| 164 | Long versions drawn cheaply | **Holds** (1.67 ms on Linux) |

`Prompts.*` stays out of every order below, as before.

## Competitors: what's worth adding

- **Superwhisper** puts a mode in its own editor. It has the instruction, pairs of spoken input and expected output, and
  three context checkboxes: application, copied text and selected text
  (https://superwhisper.com/docs/modes/custom). Its modes can also switch on by app
  (https://superwhisper.com/docs/modes). Our modes have most of this, but the apps are on another page. **WO-170** brings
  them together. Examples per mode are a good later step.
- **MacWhisper** has speaker recognition and prompts beside a transcript
  (https://macwhisper-site.vercel.app/release_notes.html, which looks like a third-party copy of its notes). Speaker
  labels are the largest gap left for files. It needs a model decision first, so I don't order it.
- **Typeless** says that Cancel can stop any action since 1.6.0
  (https://www.apkmirror.com/apk/typeless/typeless-ai-voice-keyboard/typeless-ai-voice-keyboard-1-6-0-release/).
  **WO-167.**
- **Wispr Flow** groups its styles by kind of app
  (https://alternativeto.net/news/2025/10/wispr-flow-introduces-personalized-text-formatting-by-app-type). Our profiles
  per app cover this.
- **Aqua Voice** has a dictionary, replacements, custom instructions and context from the app in front
  (https://aquavoice.com/guide). We have the first three. Context from the screen stays a "later", for privacy.

I read most of these through search summaries, not in the apps themselves.

## MUST-FIX

1. A mode's own model answers, and the backup steps in only when it fails (WO-165). It costs money and gives the wrong
   model's answer without saying so. If 3.21.0 isn't released yet, this order is worth taking before the tag. It's small.

## SHOULD-FIX (round 25)

1. Keys & modes becomes one clear page, and a mode gets its own editor (WO-169, WO-170, WO-171).
2. A redo can be stopped (WO-167). A mode's model knows its provider (WO-166).
3. Windows' panel is as tall as its content (WO-175).
4. The comparison comes first in History and stays as you left it, and Apps' folds are short (WO-174, WO-173). Home's
   Activity fills its card (WO-172).
5. The messages, the README and the FAQ say the right thing (WO-168).
6. The gate sees a cut panel and a blank row, and Intel measures (WO-176).

## Version

Round 25 is a **minor: 3.22.0**. It changes how a page is built and how a mode runs. WO-165 to WO-168 alone would be a
patch (3.21.1). Nothing here is a major: the pages, the settings and the way dictation works stay. WO-102 stays parked.
See `../work-orders/round-25.md`.
