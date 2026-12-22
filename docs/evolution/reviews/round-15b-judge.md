# Round 15b judge: 3.13.2 (main `e4abab12`), both apps

*Judge 15b, 2026-12-22. Pictures: `ci-screenshots` branch `main/{macos,windows}/…`. Its `SOURCE.txt` is commit
`e4abab12` (run 50726563529), which is main exactly, so I used it rather than `pr-117` (`b5827eb9`, one commit
behind). I read both `summary.md` files and every scenario's `trimmed.txt` / `wordbreaks.txt`. I looked at every
picture that changed since 15a: `hud-answer-followup`, `style-snippets-en`, `general-sync-kept-en`,
`history-long-end-en`, `history-question-en` and `narrow-de-history-long`. I also looked at a broad sample: every
`default-en-*` page on both apps, `default-en-home` dark with data, `default-fr-home` (Windows), `narrow-en-style`,
`narrow-en-history` (Windows), `wide-en-general` (Windows), `crowded-en-providers` (macOS), `crowded-en-style`
(Windows), `bottom-en-shortcut` (macOS) and both `popover-en`. I read the code at `claude/judge-15b` (= main, 3.13.2).
`dotnet test windows/tests/TypelessCore.Tests`: 723 passed, 9 skipped, 0 failed. `python3 i18n/check.py`: 1011
strings, 0 problems. The long-dictation eval was run by the owner for 3.11.0 and 3.12.1 (`eval/README.md`). The Ask
eval, including the 8 new follow-up cases, has still never been run.*

The scale is the same as 13a–15a. A 10 is better than anything on the market, and a 5 is the average competitor.
Scores are conservative: a score drops for anything the owner would see in a week of daily use. Δ is against **15a**
(3.9.0).

## Scores (3.13.2 vs 15a)

| Module | macOS | Δ | Windows | Δ | Main evidence |
|---|---|---|---|---|---|
| Home | 8.5 | 0 | 8.25 | 0 | Unchanged. The Modes row still has no Ask tile (`Components.swift:353-355`), so the 3.13 headline feature isn't on Home. On Windows, Get started's 2-of-4 ring has no track, so it reads as a broken arc next to the count (`windows/en-light/default-en-home.png`, `Components.cs:661-745`). At 1164 px, "Learn my / style" wraps to 4 lines in its tile |
| General | 8.75 | +0.25 | 8.75 | +0.25 | 15a MF-1 is closed. The sync line runs under the title and the buttons, **Review…** opens the list, and Windows shows "OneDrive › OpenTypeless" with whole words (`*/en-light/general-sync-kept-en.png`). No `general-sync` line is in any `trimmed.txt` or `wordbreaks.txt`. The de/fr cuts are gone (MF-3) |
| Shortcut | 8.75 | +0.25 | 8.5 | 0 | The macOS de/fr cuts are gone. Ask is still under "More shortcuts", **Not set** by default (`default-en-shortcut.png`). Command mode's own help also offers asking about a selection (`ShortcutPage.swift:589`), so there are two ways to ask and the page doesn't say how they differ |
| Vocabulary & Style | 9.25 | 0 | 9.25 | 0 | Variables show as tokens, and the editor has a **? Variables** list (`*/style-snippets-en.png`). But the list is a plain two-column table that you can't click to insert, and at 1600 px the preview cuts "{week…" because the snippet card is half the width. The page is still the most lopsided two-column layout (see Structure) |
| Apps | 9.0 | 0 | 8.5 | 0 | Unchanged |
| Providers | 9.0 | 0 | 8.5 | 0 | Unchanged |
| Models | 8.75 | 0 | 8.25 | 0 | The default model is now one model (`google/gemini-3.1-flash-lite`) for onboarding and Settings, and the page shows it (`default-en-models.png`). The strength control is a duplicate of Vocabulary & Style's (Structure §2) |
| History | 9.25 | +0.25 | 9.25 | +0.25 | WO-93 holds. "‹ 5 of 5 ›" is on the floating bar at the end of the long comparison, with Next off (`*/en-light-used/history-long-end-en.png`), and the de narrow summary wraps (`narrow-de-history-long.png`). The answer is monospaced with its own Copy (`history-question-en.png`). Held at +0.25: on a question, the bar's **Copy** (and ⌘C / Ctrl+C) copies the *question*, not the answer (SF-3). The footer counts questions as "dictations". A follow-up's "Follow-up to:" chip can't be clicked (SF-4) |
| Scratchpad / panel / search | 8.25 | 0 | 8.5 | 0 | The note title is now tagged as an expected cut, so it's no longer reported, but it is still cut. The popover has no Ask tile either |
| Onboarding | 8.25 | 0 | 8.25 | 0 | Reads the provider defaults now, so it can't drift from Settings (`Onboarding.swift:42-44`) |
| HUD | 9.0 | +0.25 | 9.0 | +0.25 | 15a MF-2 is closed. The question has 2 lines, an `esc` keycap, scrolling keeps the card open, a streaming answer follows its end, and Insert is ink-filled on macOS. Follow-ups show "Following up: …" (`*/en-light/hud-answer-followup.png`). That line is cut to one line, as expected, so the first question reads "…to undo the l…". **Pressing Ask to follow up closes the answer at once**, before anything has been said, and a cancelled or too-short follow-up loses both the card and the conversation (MF-2) |
| Performance | 9.0 | +0.25 | 8.25 | +0.25 | WO-74 sends a long dictation's settled parts while the speaker is still talking. 3.13.2 races each part's on-its-own request 0.1 s behind, so a part that's asked again waits about 1.1 s, not 2 s (`aPartAskedAgainWaitsForOneRequestNotTwo`). That's measured with a fake provider only, and the eval wasn't re-run. The race doubles a long dictation's requests, and none of the extra ones is billed (MF-1) |
| Accuracy / LLM quality | 7.75 | +0.25 | 7.75 | +0.25 | Long dictations: **11 of 14** pass (was 4 of 14) with flash-lite (`eval/README.md`, "Long dictations"). Still open: `long-en-standup` keeps the plan the speaker withdrew, two structured cases are summarised, and English kept dropped from 0.996 to 0.958. **Ask answers have never been measured** (the table in `eval/README.md` says "not measured yet"), and neither have the follow-ups |
| Feature completeness | 9.5 | +0.5 | 9.75 | +0.25 | New: snippet variables ({date} {time} {weekday} {date:…} {clipboard} {cursor}), Ask follow-ups with History threads, and early clean-up of long dictations. The kept-versions list can now be reached on macOS (+0.25 held over from 15a) |

Averages: macOS **8.79** (15a: 8.64, +0.15), Windows **8.63** (15a: 8.52, +0.11).

The CI gate from WO-91 is doing its job. `New cut lines` reads "none" on both apps, and every unexpected list is
empty. The small-bug class the owner kept naming in 15a is down to what the pictures can't flag: behaviour (MF-1,
MF-2), meaning (SF-3), and **structure**, which is this round's main finding.

## Claims checked

| WO / release | Claim | Verdict |
|---|---|---|
| 89 | Detail below the row, Review…, Windows short path | **Holds** in `general-sync-kept-en.png` on both apps, with nothing in `trimmed.txt` |
| 90 | 2-line question, esc keycap, scroll counts, follow while streaming, History answer styled, ink Insert | **Holds** (`hud-answer*.png`, `history-question-en.png`) |
| 91 | de/fr shorter, cut gate | **Holds**. The summary's "New cut lines" is "none" against `main` (e174e059) on both apps |
| 92 | Dismiss only re-stamps when the merged entry still has the listed `updatedAt`; buttons enabled | **Holds** (shared cases pass, and the picture shows enabled buttons) |
| 93 | ‹ n of N › on the bar, wrap, `[` to the last shown block | **Holds** in `history-long-end-en.png` ("5 of 5", › off) on both apps |
| 94 | Variables at insert time, tokens in previews, ? Variables | **Holds**. Swift counts graphemes (`SnippetVariables.swift:133-154`) and C# counts text elements (`SnippetVariables.cs:160-181`). Windows backs off when a modifier is held (`TextInserter.cs:194-201`). macOS posts ← with empty flags |
| 74 | Early parts are the release request byte for byte; Esc drops them; answers nobody took are billed | **Holds** (`EarlyPolish.swift:180-210`). `drop` runs from `reset`, `takeDiscardedPolishes` and every error path (`SessionController.swift:1759-1772, 2685`). Early polish is skipped in the speculative path, and anything it sent is billed as thrown away |
| 3.13.0 | Follow-up carries the newest 3 turns, answers cut at 2,000 | **Holds** in the core (`AskCommand.swift:141-159`). The session behaviour has a gap (MF-2) |
| 3.13.1 | One default model | **Holds** (`Providers.swift:137-141`, `Providers.cs:169-176`, `testdata/provider-cases.json`) |
| 3.13.2 | Part asked again in ~1 request; cancelled request not in Spend | **Holds as described, and the description is the problem** (MF-1) |

## MUST-FIX (3.13.3, patch)

**MF-1: A long dictation now sends twice the requests, and Spend counts none of the extra ones (both apps).**
- `SegmentedPolish.swift:437-466` (`raced`) and `SegmentedPolish.cs:485-545` (`Raced`) start the on-its-own request
  0.1 s after every part's request with its neighbours. The only exceptions are a part held by `EarlyPolish` and a
  local model. Almost no first answer is back within 0.1 s, so in practice every fresh part sends two requests at
  release.
- When the first answer is used, the second one is cancelled. If it had already come back (it started only 0.1 s
  later, and a slow first request is exactly when the race matters), its answer is dropped too. Neither request goes
  into `SegmentedPolishResult.parts` or the ledger. In Swift, the implicit cancel-and-await of `async let` returns the
  value nowhere. In C#, `aloneTask.ContinueWith` only disposes it.
- So the Home "This month" figure, Spend and the **monthly spending limit** under-count every long dictation. That's
  up to about half its input tokens, and providers do bill a cancelled stream's prompt. A 10-part dictation also puts
  20 requests on the provider at once, which a rate-limited key (Groq, a free OpenRouter tier) answers with 429s *on
  the first requests too*.
- **Fix (WO-95):**
  - Bill a second answer that came back and wasn't used, as `rejected` already is.
  - Bill a cancelled second request at its prompt's estimated input tokens (`UsageMath`, from the body's length), and
    mark it as an estimate in the timing summary.
  - Send the second request only while the number of requests already out is under `maxParallelAlone` (default 4).
    A part that doesn't get a slot is asked again after, as in 3.12.1.
  - Add a test: 10 parts, a fake provider at 1 s, at most 4 extra requests, and the ledger equals answers plus
    estimates.

**MF-2: Asking a follow-up closes the answer you were reading, and a slip loses the conversation (both apps).**
- `SessionController.swift:628-631` reads `answerShown` and then closes the card as soon as the key goes down. Windows
  does the same at `SessionController.cs:704-707`. So the answer you are following up on disappears before you speak.
- When the follow-up then ends without a question, the card stays closed. That happens when it's too short, empty,
  cancelled with Esc, or refused for a long selection. And because the card is gone, the next Ask starts afresh
  (`:722-724`, `:796-797`). One accidental tap throws the conversation away.
- **Fix (WO-96):** while a follow-up records and transcribes, the card stays open. The earlier answer is dimmed,
  under a "Listening…" line where the question will go. If the follow-up ends without a question, the card comes back
  as it was, with the same turns and the same idle clock. `askConversation` lives until the card closes for a reason
  other than a follow-up. Its Insert / Copy / Scratchpad still apply to the answer on screen, and they're disabled
  while recording.

## SHOULD-FIX

1. **The same setting is in two or three places** (see Structure §2). Clean-up strength is on Models
   (`ModelsPage.swift:255-257`), on Vocabulary & Style (`StylePage.swift:393`) and per app. Its help text even says
   "also on Vocabulary & Style" (`ModelsPage.swift:237`). (WO-98)
2. **Ask can't be found.** It has no tile on Home or the popover (`Components.swift:353-355`). It's Not set by default
   under "More shortcuts". And Command mode's help offers a second way to ask (`ShortcutPage.swift:589`). (WO-98)
3. **On a question, History's main Copy copies the question.** The bar's Copy and ⌘C use `outputText`
   (`HistoryPage.swift:535-537`, `History.swift:146`), which for a question is the question. Only the small link
   beside "Answer" copies the answer. Make the bar's Copy and ⌘C copy the answer on a question, and drop the second
   link (or make it "Copy question"). The footer's "1 dictation" counts questions (`HistoryPage.swift:185-188`,
   `HistoryPage.cs:372`): say "7 items", or "6 dictations · 1 question". (WO-97)
4. **A follow-up's chip can't be clicked, and History doesn't show the conversation.** `HistoryPage.swift:1249-1256`
   and `HistoryPage.cs:1917-1926` build a static chip. Windows cuts the first question with `RawText[..40]`
   (`:1921`), which can split a surrogate pair (an emoji). The chip should open the first question. Its detail, and
   each follow-up's, should list the conversation's turns in order. (WO-99)
5. **Windows Get started.** The ring has no track (`Components.cs:677-686`), so "2 of 4" sits next to a half-arc
   that looks clipped. Draw a track ring under the value, as macOS does. (WO-97)
6. **Snippet variables:** the ? Variables list should insert the token at the caret when clicked. Its token column
   is 128 pt wide for a 13-character longest token, so tighten it. The preview cuts mid-token ("{week…"). Cut before
   a token, never inside one. (WO-97)
7. **The follow-up line is always cut** to one line. Show "Following up · 2nd question" with the first question as
   its tooltip and accessible name, or give it 2 lines when the question is short. (WO-96)
8. **Early clean-up builds each part's request key on the main/UI thread** at every settled update:
   `PartRequest.of` serializes the whole body, vocabulary included, for each part
   (`SessionController.swift:1744-1755`, `SessionController.cs:1904-1914`). It's cheap now, but it grows with
   vocabulary × parts during the longest recordings. Build the keys off the main thread, using the same numbering as
   `onSettled`. (WO-95)
9. **History doesn't use the window at wide sizes.** At 1600 px the list and detail sit in the 960-pt content column
   with about 210 pt empty on the left (`*/en-light-used/history-long-end-en.png`). History is a master-detail tool,
   so it should take the full width the way Mail or Notes do (list 320–360, detail flexible). (WO-99)

## Structure: is there a better-looking, friendlier structure?

**Verdict: yes, and it's a regrouping, not a rethink.** The visual system is consistent and good across both apps:
cards, rows, type, tokens, the sidebar, and master-detail in History. The pictures show no page with a broken
hierarchy. The problems are information architecture. Settings were added where there was room, so the same thing is
in several places and related things are far apart. Fixing that moves rows between pages, merges two pages and splits
one. It changes no flows, components or looks. By the owner's rule that's a **minor** release (3.14.0 for the first
step, 3.15.0 for the second), not a major one. A major change would be a different model, such as one scrolling
Settings page or a separate assistant window. I don't recommend either.

### 1. Per page

| Page | What works | What's wrong in the structure |
|---|---|---|
| Home | In use it's the best page: hero with time saved, stats, heatmap, Recent (`default-en-home.png` dark) | First run stacks four blocks, and the **"Hold to talk · Tap once · Esc" legend repeats** the Shortcut page's "How it works" and the popover's hint line. Modes holds four toggles that each live on a different settings page, and **Ask is missing** |
| History | Master-detail, date groups, bounded comparison, floating bar | No filter by kind (dictations, questions, edits, translations, files), so questions and edits are mixed into one list. Follow-ups aren't threaded. The bar's Copy means a different thing on a question. It doesn't use the window's width |
| General | Clear sections | It's a **grab-bag of 7 sections**: Permissions, Inserting text, Settings file, Updates, Microphone, While recording, Preferences. Four of them are about *dictating* (microphone, while recording, inserting, permissions), and three are about the *app*. Live preview is a dictation mode hidden under "While recording" |
| Shortcut | Recorder, common keys, links bounded under a disclosure | The right column's "How it works" is help text taking a prime column. **Ask is a "More shortcut"**, not a peer of the dictation key. Translate's chord is shown on Vocabulary & Style, not here, although it's a key |
| Vocabulary & Style | Vocabulary, learned terms and snippets are bounded, with search where it matters | Two different jobs on one page: *words* (vocabulary, learned terms, snippets) and *how text reads* (strength, writing style, preferences, translation). The left column is about 3× the right, leaving an empty quadrant at every size (`default-en-style.png`, `style-snippets-en.png`). Translation is a mode, not a style |
| Apps | Profiles with their overrides, recommendations | Fine. The right column is short, and that's acceptable |
| Providers | Bounded "Add a provider" list with search; local providers apart | Keys live here, but what they're *for* (models, prices, spend) is on Models, so the two pages point at each other ("API keys are in Providers"; Models' "Add key" banner) |
| Models | Pipeline as two steps with Change | It repeats the strength control. Spending sits under Clean-up although it covers speech too. The left column is about a third of the right |
| Popover | Compact, the four tiles read well | The same missing Ask. The tiles' captions wrap unevenly on Windows ("Right Alt + Shift / → English") |

### 2. Across pages

1. **One home per setting.** Every control lives in exactly one place. Elsewhere it shows a read-only summary that
   links to that place, as Models' "More options" rows already do.
   - Strength lives on Style. Models shows it as "Standard · change on Style ›".
   - Home's and the popover's mode tiles stay toggles (they're quick switches), but every tile has a "›" to its
     settings row.
2. **Modes are one family.** Dictate, Ask, Edit selection, Translate, Live preview and Learn my style are the
   product's verbs, and today they're spread over four pages. They should be grouped once, on the Shortcut page
   renamed **Keys & modes**: each mode's key, its on/off, and a one-line "what it does". Home's Modes row mirrors that
   group, with Ask included.
3. **Help appears once.** "How it works" lives on Keys & modes, and Home's legend becomes a one-line link to it after
   the first dictation. The popover's hint line stays, because it's in context there.
4. **Two columns only where the halves are peers.**
   - Today every settings page is a two-column masonry, so a page whose sections differ in height leaves a hole
     (Vocabulary & Style, Models) and puts related sections far apart.
   - Rule: two columns when the page has two independent groups of similar height. Otherwise one column at most
     720 pt wide, centred, with the long bounded lists on the left at full height.
   - Measure each page's columns in the snapshot tool, and fail when the column heights differ by more than 2.5×.
5. **Wide windows.** History and Home use the full width. Settings pages keep their reading width.

### 3. Target structure

```
Home                 dashboard · Modes row (6 tiles incl. Ask, each with › to its row)
History              filter chips: All · Dictations · Questions · Edits · Files · conversation threads · full width
— Dictation
Keys & modes         dictation key · common keys · Ask key · Edit selection · Translate (chord + target) ·
                     Live preview · Send key · more shortcuts · links (disclosure) · How it works (once)
Recording            permissions · microphone · while recording · inserting text        (from General)
Words                vocabulary · learned terms · snippets & variables                  (from Vocabulary & Style)
Style                clean-up strength (its only home) · writing style · preferences    (from Vocabulary & Style)
Apps                 unchanged
— AI
AI providers         Models on top (speech, clean-up, Ask uses clean-up), then Keys (your providers, add),
                     then Spending (whole pipeline)                                     (Providers + Models)
— App
General              language · open at login · typing speed · settings file & sync · updates · diagnostics
```

That's 9 sidebar items (8 today), in three labelled groups instead of three unlabelled ones. It's done in two CI
runs:
- **Batch B** (one home per setting, the modes family, help once, the History filters, the column rule) works
  inside today's pages and ships as 3.14.0.
- **Batch C** (Recording out of General, Words/Style split, Providers + Models merged, sidebar groups) moves rows
  between pages and ships as 3.15.0.

Search, `SettingsAnchor` landing, deep links (`opentypeless://settings`) and `UISnapshots` need old page IDs mapped
to new ones, so links people saved keep working.

## Version

MF-1, MF-2 and the detail fixes (WO-95…97) → **3.13.3**. WO-98…99 (one home per setting, modes, History) →
**3.14.0**. WO-100…101 (the page regrouping) → **3.15.0**. WO-102 is an eval run (needs a key) and has no version of
its own.
