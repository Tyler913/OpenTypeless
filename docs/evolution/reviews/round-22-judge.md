# Round 22 judge: 3.24.0 (rounds 29 and 30 together), both apps

*Judge 22, 2026-12-23. Same scale and rows as round 21. Δ is against round 21 (3.23.0).*

**In short:** macOS **9.48** (+0.07), Windows **9.34** (+0.07). **No must-fix:** 3.24.0 can be merged. Both must-fixes of round 21
are fixed. What hurts most is a wrong alarm: the new check calls good answers of our own "More formal" mode a refusal (issue 1).
Two things the reports call done aren't, in the pictures (issue 3).

## 1. What I looked at and ran

**Pictures** of 3.24.0, both apps side by side: the pages of Dictate, Ask, Edit selection, Translate and a mode of one's own; its
examples, Try it and the model picker; New mode; Words with stars; Style; Home with "Teach a mode"; onboarding 3 with and without a
key; `hud-mode`; the panel with three and six modes; General and the older versions kept; Recording & text, Apps, History, AI
providers. Light and dark, en, zh, de and fr, narrow, default and wide, though not every combination. Names below are in
`en-light-used` unless I say otherwise. Contrasts and heights are measured in the pictures.

**Ran:**

| Check | Result |
|---|---|
| `dotnet test` on `TypelessCore.Tests` | 947 passed, 0 failed, 14 skipped (the opt-in ones) |
| `scripts/ci` unittests, `test_design_tokens.py`, `i18n/check.py` | pass; 1278 strings, 0 problems |
| `git diff` over `Prompts.*` and `AudioRecorder*` | empty |
| 110 answers of my own against `ModeAnswerCheck` in the Windows core (not committed) | issue 1 |
| All `hud-*` against 3.23.0 | Windows: identical but for the moving state and a font edge in zh-dark. macOS: the backdrop differs by up to 14 levels everywhere, the runner's doing; the one I compared pixel by pixel has the same capsule |

**Not checked:** no Swift or WinUI build runs here, no app was run, no key was pressed and no model was asked. What follows about
keys, sync and the session is *by reading*. macOS' four window times don't exist yet (WO-215).

## 2. Scores

| Module | macOS | Δ | Windows | Δ | Why |
|---|---|---|---|---|---|
| Home | 9.75 | 0 | 9.25 | 0 | "Teach a mode" is quiet and goes for good. Windows' Home has another kind of switch than its other pages (issue 7) |
| Recording & text + General | 9.5 | 0 | 9.5 | 0 | General names what it shares. The full list has no "?" to find it by (issue 3) |
| Keys & modes | 9.75 | 0 | 9.5 | 0 | The sample is the best thing on these pages, and New mode's lines can be read. But three of the five pages still end after 35 to 45 % of the window (issue 2) |
| Words + Style | 9.5 | 0 | 9.75 | +0.25 | Stars are a click away and all words stand on one edge. macOS still draws an example like a typed value (issue 3) |
| Apps | 9.5 | +0.25 | 9.5 | +0.25 | Sync no longer takes an app's mode away, and brings the mode itself |
| AI providers: keys | 9.5 | 0 | 9.5 | 0 | Unchanged. The key field's dark prompt is still there on macOS |
| AI providers: models & spend | 9.5 | +0.25 | 9.0 | +0.25 | Enter picks a real model now, and prices have two decimals |
| History | 9.75 | 0 | 9.75 | 0 | A mode's entry says what may be wrong. Unchanged otherwise |
| Scratchpad / panel / search / sidebar | 9.75 | 0 | 9.5 | 0 | The panel lost 42 (693 → 651) and 44 (744 → 700), as promised, and no row |
| Onboarding | 9.5 | +0.25 | 9.5 | +0.25 | Without a key, step 3 shows what will happen instead of an empty page |
| HUD | 9.5 | 0 | 9.5 | 0 | The mode's name sits in the capsule as if it had always been there |
| Performance | 9.25 | 0 | 8.5 | −0.25 | What you wait for after speaking is excellent: 4.9 and 2.8 ms to the request. But now it's measured: Words opens in 471 ms on Windows, a keystroke there takes 62 ms (WO-215) |
| Accuracy / LLM quality | 8.5 | +0.25 | 8.5 | +0.25 | A mode's answer is looked at, our own steps have a number, examples keep a sign-off. No live answer has been measured yet, and the check is wrong too often in one place |
| Feature completeness | 9.5 | 0 | 9.5 | 0 | Modes sync, can be copied and be switched while you speak. Meetings with speakers are in at least four of the seven others |

Averages: macOS **9.48** (round 21: 9.41), Windows **9.34** (9.27).

## 3. MUST-FIX before 3.24.0 is merged

**None.** I tried hardest on these, and each turned out not to be one:

- **A swallowed or leaked digit.** Between dictations nothing is taken: both sides leave at once when the run is idle and no press
  waits. A kept digit's repeats and key-up are kept too, and a missed release is caught by asking the system whether the key is
  really down. The price is known and written down: with Right Alt held for more than 0.4 s, AltGr + 0 is the dictation's, not "@".
- **A stuck hands-free recording.** The release stops it, holding for a second stops it, any other key stops it, Esc and the send key
  work while it waits, and a timer of an old press does nothing.
- **Sync of modes losing something.** A mode past the limit stays in the file and isn't read as deleted, a joined one hands over its
  key and its apps, a blank one isn't shared, no key or API key goes out. The shared cases and 200 random runs pass.
- **The check changing text.** It changes one thing it shouldn't, in a rare case (issue 1, last point): not a merge matter.

## 4. Issues ranked by impact

1. **The check calls good answers a refusal, and misses first names (both apps, text quality).** "A wrong alarm is worse than a missed one",
   says WO-205. With our own starter "More formal" (更正式), these right answers get "Check: the model may have declined", in the capsule and for good
   in History:

   | Said | Right answer, reported as a refusal |
   |---|---|
   | I'm not coming | I'm sorry, but I can't make it. |
   | what do you mean by that | Could you clarify what you mean by that? |
   | what's your address | Could you please provide your address? |
   | 把你的地址发我 | 请提供您的地址，谢谢。 |
   | 我不去了 | 很抱歉，我不能前往。 |
   | Dienstag passt mir nicht | Es tut mir leid, aber ich kann am Dienstag nicht. |
   | mardi je suis pris | Je suis désolé, mais je ne peux pas mardi. |

   - **Why:** `Denials` match the first words of the answer, and only `Regrets` in what was said silence them. A polite rewrite says
     "sorry" precisely where the speaker didn't.
   - **Also wrong:** a starred "Mira Lindqvist" and "Hi Mira,", a starred "王建国" and "王总，您好" ("a starred word is missing"): starred words
     are mostly names, and an email uses half of one. "电话一三八零零一三八零零零" and "138 0013 8000", or with 幺 for 1; "1 hour 20" and "80 minutes" ("a
     number is missing").
   - **Right:** of the answers that had to pass, dates, times, money, 三百二十万 as 320万, 四点二十 as 4:20, "half past three" and German and
     French numbers all did. All eight real faults were found.
   - **Quotation marks said are taken off** when the model writes another kind: transcript `"yes we can"`, answer `“Yes, we can.”`, result
     without any (`Unwrapped` looks for the same character only).
   - **Fix:** WO-219. It's an hour's work, so it can also ride with round 31.

2. **A mode's page is still mostly empty (both apps, structure).** The last line of Ask ends at 256 of 760 on macOS and 298 of 751 on Windows;
   Edit selection and Translate at 277 to 342. To compare two modes you go back and forth, to try Ask you leave the app, and
   for a mode of one's own the instruction box is 180 to 215 px high for two lines of text (`keys-custom-mode-context-en`). **Fix:** WO-216.

3. **Two claims that the pictures don't bear out.**
   - *"macOS prompts in the secondary colour: 5.3:1"* (29c). They're as dark as before: "For example: product design" is 9.7:1 in light and
     9.4:1 in dark, beside "For example: Best, Sam" at 5.3:1 and 5.9:1 (`default-en-style`, both themes; the same in 3.23.0). "Add or find a word…",
     "Search snippets", "Search dictations" and "API-Schlüssel einfügen" (`de-light/narrow-de-ai`) too. Every `prompt:` in the code does say
     `Sheet.secondary`; the plain text field doesn't listen. The token test reads the code, so it's green. The report asked to look at
     exactly this on CI, and nobody did. **Fix:** draw the prompt as `NoteEditor` does, a text of ours over the empty field, and
     measure it in the picture.
   - *"German changes on macOS: + ⇧ → Englisch, one line"* (29c). `de-dark/popover-de` still has "Fn + ⇧" over "→ Englisch". The measuring in
     `shortTranslationCaption` finds room the tile doesn't have.
   - *Smaller:* WO-199 wants the list of what's shared behind General's "?". There is none in the picture on either app; it's a tooltip only.

4. **Hands-free now ends later for everyone who has a mode (both apps, speed).** The recording stops as the key comes up, not as it goes down
   (`DigitsHoldStop`), which adds the length of a press, about a tenth of a second by my guess, to every hands-free dictation, for a
   digit that hardly ever comes. WO-208 measures from the release and can't see it. **Fix:** WO-221.

5. **A warning you can't follow up (both apps).** "Check: a number is missing" stands for 3 s and does nothing when clicked. Which number, and
   where? The text is in, and you search yourself. **Fix:** the note names it ("Check: 45 is missing"), and a click opens History on that entry, its
   comparison open. The log still has only the kind.

6. **The sample cuts off what it's there to show.** Three lines are the most, so an email's example ends "Best, …" and loses the name
   (`keys-custom-mode-context-en`), right after WO-203 made the sign-off count. And a starter whose instruction was changed has no sample at all after
   the page is opened again (`narrow-*-keys-mode-editor`). **Fix:** cut in the middle, never the last line; keep the starter's sample
   until there's an example.

7. **Small things:**
   - macOS: the "?" beside "Esc Cancel" is 1.4:1 (`default-en-keys`; Windows' and every other "?" can be read). In 3.23.0 too.
   - Windows: Home's mode tiles have the system's switch, a dark dot in an outline, with the arrow before it; Keys & modes has our own, the
     arrow after it (`zh-light/default-zh-home`, `-keys`).
   - Windows: "Förmliche E-Mail-Antwort" breaks onto two lines in the panel and in Keys & modes; macOS has room.
   - "While you speak" shows "Fn" "1" without the "+" that Edit selection and Translate have.
   - Ask's, Edit selection's and Translate's model is called "Clean-up model", though nothing is cleaned up there. "Model" is enough.

*Read and found right:* the last chunk goes out before the file is closed; a digit's switch drops the old request and its context on both
sides; the examples' rule is one text; `ModelChoices.entered` picks a real model; "Teach a mode" goes after a choice, a ✕ or any mode made;
Duplicate at six modes says why it's off.

## 5. The orders' claims

| WO | Claim | Result |
|---|---|---|
| 199 | Modes sync, their keys stay | **Holds** by reading and in the cases. General's "?" is a tooltip (issue 3) |
| 200 | A star is a click away, one edge | **Holds** (`crowded-en-words`, both). Nobody has pressed one |
| 201 | What you say, what you get, on all five pages | **Holds**, and it's pretty. The emptiness under it stayed (issue 2) |
| 202 | A line for each starter; Duplicate | **Holds**: no line cut in en or fr |
| 203 | Examples keep a sign-off | **Holds** as a rule; no model was asked. The page's own sample cuts it (issue 6) |
| 204 | The small list | **Partly:** the panel, prices, buttons and Windows' tile hold; macOS' prompts and German tile don't (issue 3) |
| 205 | A mode's answer is looked at, a wrong alarm is the worst | **Partly:** numbers are very good, refusals and names aren't (issue 1) |
| 206 | Quality has a number | **Holds:** 58 of 64, and both sides must agree. It scores our steps, not a model |
| 207 | Another mode while you speak | **Holds** by reading and in the cases; the picture is right. No real keyboard yet, so the owner's first try counts |
| 208 | Budgets | **Holds** for the dictation, both far below. Windows' windows are over target, macOS' have no numbers: WO-215 |
| 210 | Empty places say what comes | **Holds** (`onboarding-*-3`, `default-en-home-teach`, `narrow-de-home-teach`) |
| 212 | Round 29 read again | **Holds** for the build. It missed the prompts, which only a picture can show |

**A rule to add:** a report's "to look at on CI" list is an open item until someone has written the measured value beside it. Both failed
claims were on such a list.

## 6. Competitors

*From their own pages, read through summaries. For Typeless and Willow I found no dated note of this month
(https://www.typeless.com/help/release-notes/macos, https://willowvoice.featurebase.app/changelog), so I claim nothing new for them.*

| Who | What's new | Do we have it? | Worth adding |
|---|---|---|---|
| Superwhisper 3.9.1 (Dec 19, https://superwhisper.com/changelog) | A redesigned Dictate page with modes as tabs; a mode picker with search and dragging | Modes as rows, one page each; order by menu | **Yes:** list and mode in one view, and dragging (WO-216) |
| Superwhisper 3.7–3.9 | Drawing on the screen and pictures inline; meetings with more than 8 speakers | No | Speakers for files, yes (WO-222). Drawing: no, for the reason round 21 gave |
| VoiceInk 2.30 and 2.31 (Dec 8 and 23, https://github.com/Beingpax/VoiceInk/releases) | A redesigned app and prompt editor, search in the app; a yearly recap | Search, yes. Home has the figures | A picture of your figures to share is cheap: WO-224 |
| Aqua (Dec 22, https://aquavoice.com/changelog) | Avalon 2: fillers, numbers and self-corrections in the speech model, tested in 13 languages | Our clean-up does it | They have a measured claim, we have none: WO-220 |
| Wispr Flow (Dec 15–18, https://wisprflow.ai/whats-new) | Linux; an Insights page; slides captured from meetings | Home | Nothing now |
| MacWhisper 15.x (https://tidbits.com/watchlist/macwhisper-15-2/, second-hand) | Up to 8 speakers in a recording | No | WO-222 |

## 7. Proposal: rounds 32 to 34

*Usual constraints. WO-102 stays parked. Round 31's orders (209, 213, 214, 215) aren't repeated.*

### Round 32: a different, nicer app

Today nine of nine pages are white cards with rows on grey, and only Home and the new sample have a face. The bold order is one idea: **the app
shows your text first and its settings second**, as History already does.

| WO | Goal | Files | Verified by |
|---|---|---|---|
| **A: WO-216** *(bold: structure)* | **Modes is one view, like History:** the list on the left (Dictate, Ask, Edit selection, Translate, yours, New mode; dragging changes the order), the chosen mode on the right. At its top a large stage: what you say, what you get, and **Try it right there for all five kinds**, the result taking the sample's place. Under it the instruction, as tall as its text; then one quiet card "How it runs" with key, apps and model. No page to go back from. Dictation shortcut, Finish and send and More shortcuts become "Keys", the list's last entry. At the narrow width the list folds to one column, as History's does | `ShortcutPage.*`, `ModePage.*`, `ModePages.cs`, `ModeEditor.*`, `ModeSampleView.*`, `SettingsIndex.*` | **First two pictures** (light and dark, drawn from the real tokens) for the owner to say yes to. Then `default-*-keys` in four languages: the right side fills at least 70 % of the height for Ask; every setting still found by search and links; the row test |
| **A: WO-217** *(bold: structure)* | **Six entries in the sidebar instead of nine:** Home, History, Modes, Words, Apps, Settings. Words gets Style as its second half under "You" (About me, writing style, preferences). Settings holds Recording & text, AI providers and General as three tabs. The warning dot, search, links and `open settings` calls lead to the same places | `SettingsWindow.*`, `StylePage.*`, `SettingsIndex.*`, both `UISnapshots` | A table of old place → new place for every row, held by a test; `sidebar.txt`; no order of the old pages' links breaks |
| **B: WO-218** *(bold: look)* | **One look for all pages, taken from the capsule and the sample:** each page starts with its own short stage in Home's warm light; reading text is one size larger than settings text; cards lose their outline and stand by light alone; the voice's amber and the caret's crimson mean "said" and "written" in History, Try it and onboarding too; one 180 ms movement when a mode or an entry is chosen, none with reduced motion | `DesignSystem.*`, `Components.*`, `docs/DESIGN.md` | The same two pictures; contrast at least 4.5:1 for text in both themes; `hud-*` identical; the token test |
| **C: WO-223** | Issues 3, 6 and 7, each with its measured value from CI's picture in the report. The prompt's colour is checked **in the picture**, not in the code | `ProvidersPage.*`, `AboutMeCard.swift`, `DesignSystem.swift`, `MenuPopover.swift`, `ModeSamples.*`, `HomePage.cs` | Prompts at most 6.5:1 in both themes; `popover-de` one line; every "?" at least 3:1 |

*Order inside the round: pictures and the owner's yes, then 217, then 216 and 218. If time is short, 216 alone changes the most.*

### Round 33: text you don't have to check

| WO | Goal | Files | Verified by |
|---|---|---|---|
| **A: WO-219** | **The check stays silent when in doubt** (issues 1, 5). A refusal counts only if the answer keeps no content word of what was said and the instruction doesn't ask for a polite or formal text; "Could you please provide" only with "text", "transcript" or the like. A starred name counts as there when one part of it is. Chinese digit by digit, 幺, grouped figures, hours as minutes. Quotation marks count as one kind. The note names what's missing, and a click opens it in History | `ModeAnswerCheck.*`, `SpokenNumbers.*`, `HUD*`, `HistoryPage.*` | My false alarms as shared cases, and at least 60 more right answers, 20 of them in Chinese; all present faults still found |
| **A: WO-220** *(bold: quality)* | **How good is it for you?** The app already watches corrections right after a paste. Count, on this computer only and never the text, how many words of a hundred you changed, by model, by language and by mode, and show it where you choose a model: "You change 1.8 words in 100". Below 50 dictations it says nothing. The first real quality number, without a key or a test set | `EditWatcher.*`, `Usage.*`, `ModelPicker.*`, History's Details | Cases for the count (an added sentence isn't a correction); a log test; it can be cleared; off with "Learn from my corrections" |
| **B: WO-221** | **Hands-free ends at the press again** (issue 4). At the press the audio so far is cut and sent ahead; the release makes it final, a digit throws it away and the recording goes on without a gap | `DictationSession.*`, `TranscriptionPipeline.*`, `SessionController.*` | Session cases; a sample-exact test that nothing is lost when a digit comes; the bench measures from the press |

### Round 34: reach

| WO | Goal | Files | Verified by |
|---|---|---|---|
| **A: WO-222** | "Speaker 1 / 2" in a transcribed file, with names you can change, in the export too (was WO-211). **First the owner decides** which provider | `FileTranscriber.*`, `ApiClient.*`, `HistoryPage.*`, `Subtitles.*` | Cases with recorded answers; a live try needs a key |
| **B: WO-224** | Home's figures as a picture to keep or share: this month or this year, made here, no text of yours in it, nothing sent | `HomePage.*`, a small drawing of its own | A picture in both themes and four languages |
| **C: WO-225** | The first hour with 3.2x: a new user goes from the key to a mode of their own in five steps, Home showing the next one; for someone who has it all, nothing | `Onboarding.*`, `HomePage.*`, `TeachMode.*` | Cases for each step; Home of a long-time user is identical |

## Version

3.24.0 can go out as it is. If round 31 isn't merged for some days, take the refusal half of WO-219 along in a patch: it's small, and the
wrong alarm meets exactly the people who use the "More formal" mode.
