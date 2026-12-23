# Round 21 judge: 3.23.0 (rounds 27 and 28 together), both apps

*Judge 21, 2026-12-23. Same scale and rows as 20b. Δ is against 20b (3.22.0).*

**In short:** macOS **9.41** (+0.03), Windows **9.27** (+0.07). The structure is clearly better. There are **two must-fixes**:
a sync folder deletes the mode an app profile runs, and Enter in the model picker can save a model that doesn't exist.

## 1. What I looked at and ran

**Pictures** (CI's of 3.23.0, 3.22.0 beside them for Keys & modes, Style and the ring), in light and dark, en, zh, de and
fr, narrow, default and wide, though not every combination: Home, History (short, long, narrow, deleted, conversation),
Keys & modes (with none, three and six modes), the pages of Dictate, Ask, Edit selection and Translate, a mode with
examples and Try it, New mode's chooser, the model picker, Recording & text, Words (crowded, starred, a snippet), Style with
About me, Apps, AI providers, General with sync, the panel in its states, onboarding, the Scratchpad's search, and the
capsule. Small flaws were cropped and measured. Names below are in `en-light-used` unless I say otherwise.

**Ran:**

| Check | Result |
|---|---|
| `dotnet test` on `TypelessCore.Tests` | 905 passed, 0 failed, 13 skipped (the opt-in ones) |
| The performance tests, Release, `OPENTYPELESS_PERF=1` | 12 passed: every budget is met on this Linux machine |
| `scripts/ci` unittests | pass |
| `python3 i18n/check.py` | 1231 strings, 7 languages, 0 problems |
| `git diff origin/main` over `Prompts.*` and `AudioRecorder*` | empty |
| A small program against the Windows core, for must-fix 1 | shows the loss (below). It isn't committed |

**Not checked:** no Swift or WinUI build runs here, no app was run, and no request went to a model. So what follows about
behaviour is *by reading*, except must-fix 1. The Windows pictures are from a build that still crashed as it quit
(`summary.md`: three scenarios "exited with 3221225477"). I read both fixes but have no picture or run of them. The
capsule's real window is now of another kind (a context menu's), so one look at it on a real Windows is worth having.

## 2. Scores

| Module | macOS | Δ | Windows | Δ | Why |
|---|---|---|---|---|---|
| Home | 9.75 | +0.25 | 9.25 | 0 | What held macOS back is gone: Recent's time and length can be read. On Windows they already could |
| Recording & text + General | 9.5 | 0 | 9.5 | 0 | Unchanged. General's sync line doesn't say that About me goes to the folder too (issue 4) |
| Keys & modes | 9.75 | +0.25 | 9.5 | +0.25 | Dictate is a mode, all rows are in sight, the tiles are gone. Not more: Ask, Edit selection and Translate open nearly empty pages, and Ask's says one sentence twice (issue 3) |
| Words + Style | 9.5 | 0 | 9.5 | 0 | One count, quick long lists, a quieter Style. Against it: the star can only be found with a right-click (issue 5), and on macOS an example looks like a value you typed (issue 6) |
| Apps | 9.25 | −0.25 | 9.25 | 0 | Sync deletes an app's mode (must-fix 1). It isn't new, but nobody had seen it. Windows' chevrons in one column make up for it there |
| AI providers: keys | 9.5 | 0 | 9.5 | +0.25 | Windows' Paste stands at the edge now, and its notice has the panel's yellow |
| AI providers: models & spend | 9.25 | 0 | 8.75 | 0 | The picker with names, makers, prices and "Used lately" is worth a quarter, and Enter takes it back (must-fix 2) |
| History | 9.75 | 0 | 9.75 | 0 | Windows' long text ends in a fade and has segments. Nothing here that the row didn't already count |
| Scratchpad / panel / search / sidebar | 9.75 | +0.25 | 9.5 | +0.25 | What 20b held against it is gone: "Click to copy" can be read, and Windows' note preview ends in "…". Recent comes first in the panel. Its height is the same: 693 and 744 with three modes |
| Onboarding | 9.25 | 0 | 9.25 | 0 | One way on, equal margins. Step 3 without a key is still a notice over an empty page |
| HUD | 9.5 | 0 | 9.5 | +0.25 | Windows' ring starts at the top (`hud-finishing.png`). Its edge is still stepped in the picture |
| Performance | 9.25 | 0 | 8.75 | 0 | Long word lists no longer cost N², and the core's budgets pass. Nobody has measured a real window or the wait after a dictation |
| Accuracy / LLM quality | 8.25 | +0.25 | 8.25 | +0.25 | A mode knows your name and learns from examples, and your hardest words go first. No output has been measured, the examples' rule works against a sign-off (issue 2), and a mode's answer isn't checked (issue 7) |
| Feature completeness | 9.5 | −0.25 | 9.5 | −0.25 | Examples, About me and starred words are real. But three competitors now have meeting notes with speakers, two have drawing on the screen, and our modes don't sync |

Averages: macOS **9.41** (20b: 9.38, **+0.03**), Windows **9.27** (20b: 9.20, **+0.07**).

## 3. MUST-FIX before 3.23.0 is merged

### 1. A sync folder deletes the mode an app runs (both apps, data loss)

- **What happens:** you set Mail to run "Email reply" (Apps › Mail › Mode). With a sync folder on, the next sync takes that
  setting away on this same computer. No second computer is needed. The app goes back to plain clean-up without a word.
- **Why:** `knownFields("profiles")` lists seven fields and leaves out `modeID` (`SyncFolder.swift:194`,
  `SyncFolder.cs:88`). `plan` cuts every value to the known fields (`localPart`), sees a difference, and `applySynced`
  rebuilds the profiles from the cut values (`Settings.swift:1131-1141`, `AppSettings.cs:1812`).
- **Evidence:** the Windows core, one profile, an empty folder:
  ```
  before: {"name":"Outlook","instructions":"","modeID":"mode-1","windowsApp":"outlook.exe"}
  live:   {"name":"Outlook","instructions":"","windowsApp":"outlook.exe"}
  ModeId after: null
  ```
  macOS has the same code, by reading. It has been so since a mode per app came (3.19.0, WO-135), so it isn't 3.23.0's
  regression. It is a silent loss, though, and this version makes modes the centre of the app.
- **Fix:** add `"modeID"` to both lists. A test on both sides makes a profile with *every* field set, plans a sync with an
  empty folder and expects the same profile back, so the next new field can't be forgotten.
- **Getting it back:** the folder's file and the saved state still hold the lost `modeID` (`overlay` keeps it). Once, on the
  first sync after the update, a profile without a mode takes the one in its saved state, if that mode still exists here.
  Without this step the fix itself would read the loss as a change you made and send it on. The price: a mode you took
  off yourself since then comes back once, because the two can't be told apart.

### 2. Enter in the model picker saves a model that doesn't exist (both apps)

- **What happens:** the picker now shows `gemini-3.1-flash-lite`. Type that, or just `gemini`, press Enter, and exactly those
  letters are saved as the model (`ModelPicker.swift:59`, `onSubmit { use(typed) }`; `ModelPicker.cs`, the field's
  `KeyDown`). OpenRouter's ID is `google/gemini-3.1-flash-lite`. As far as I know it refuses the short one; I didn't send a
  request. The mode or every clean-up then fails or runs on the backup.
- **Why now:** until 3.22.0 the rows showed the whole ID, so typing what you saw worked. A part of a name failed then too.
- **Fix:** a function in `ModelChoices`, used by both: a whole ID as typed wins, then a model whose short name it is (if only
  one has it), then the first row the search shows. Only when nothing matches is the text taken as it is. "Use “…”" stays
  for an ID you mean literally. Shared cases go into `model-choice-cases.json`.

Neither needs a new picture. Nothing else I found has to hold the merge.

## 4. Issues ranked by impact

*After the two above.*

1. **Modes don't sync, and an app's profile points at them (both apps, feature).**
   - Vocabulary, snippets, app settings, About me and stars travel. The modes don't, nor their examples (`SyncFolder.collections`).
     With must-fix 1 done, an app's mode arrives on the second computer as "deleted".
   - WO-188 and its report say the order travels with sync. It doesn't.
   - **Fix:** a collection `modes`, one entry a mode by its ID, with name, instruction, examples, context, model and its
     provider, on/off and order. Its key and its apps stay per computer. An older app keeps a collection it doesn't know.

2. **The examples' rule can take the sign-off away (both apps, text quality).**
   - Our own picture shows an example that ends "Best, Sam" (`keys-mode-examples-en.png`). The rule sent with it says
     "never put their facts, names or numbers into the result" (`ModeExamples.swift`, `rule`), and About me may be empty.
     Then the model is told to copy the form and leave out the name that is the form. What it does isn't measured.
   - **Fix:** in the rule: "The way the speaker greets and signs off, their own name included, is part of the form: keep it."
     The shared cases hold the text.

3. **Three built-in mode pages are nearly empty, and Ask repeats itself (both apps, structure).**
   - `keys-ask-en.png`: "Hold and ask a question; the answer shows above the capsule", and right under it "Hold it and ask a
     question; the answer shows above the capsule to insert, copy…" (`Hotkey.swift:146` and `157`). Edit selection and
     Translate say their line twice too, in other words.
   - Two short cards stand over 400 px of nothing. The model that answers isn't there, though Dictate's page has it.
   - **Fix:** one line of how it's used, then *what you say → what you get* as Dictate has it (Ask: a question and its
     answer; Edit selection: a selection, an instruction and the result; Translate: a sentence in two languages). "How it
     runs" gets the clean-up model with "AI providers ›". The rest of the help goes behind the "?".

4. **General doesn't say what the sync folder gets (both apps, privacy).**
   - "Shares vocabulary, snippets and app settings with your other computers. No keys." Since this version your name, how you
     sign off and what you do go there too, and before it the clean-up preferences and the style note.
   - **Fix:** "Shares your words, snippets, app settings and Style page with your other computers. No keys." With modes
     synced, "your modes" too. The whole list goes behind a "?".

5. **"Always get this right" is hidden (both apps).**
   - It's in a right-click menu, and only the "?" beside Vocabulary says so. On macOS the keyboard alone can't reach it (28b's report
     says so).
   - Starred words also start 24 px further right than the others (`crowded-en-words.png`).
   - **Fix:** a star column at every row's start: filled when on, an outline under the pointer and with the keyboard's focus.
     All words then stand on one edge.

6. **macOS draws an example as if you had typed it.**
   - About me's "What you do" shows "For example: product design" at 9.7:1, and "How you sign off" beside it at 5.3:1
     (`default-en-style.png`, measured; dark is the same). It looks like a value of yours. The missing key's "Paste API
     key" has the same dark prompt (`macos/de-light/narrow-de-ai.png`).
   - **Why:** `sheetField` sets the primary colour, which the `prompt` takes too (`ModelsPage.swift:517`, `AboutMeCard.swift:65`).
   - **Fix:** every `prompt:` is `Text(…).foregroundStyle(Sheet.secondary)`, and a token test finds one that isn't. The two
     fields' text insets differ by 5 px as well.

7. **A mode's answer goes in unchecked (both apps, text quality).**
   - `CustomModes.fallback` refuses only an empty or a cut-off answer (`CustomModes.swift:520`). "Here's your email:", a
     result in quotation marks or a code fence, a "[Name]", a tag of our prompt, or "I'm sorry, I can't…" all go in at the
     cursor. The prompt asks for none of these, but nothing looks.
   - **Fix:** see WO-205. Take off what's certain, and warn about the rest. Never change words.

8. **New mode's chooser cuts every line (both apps).**
   - "Turn what I said into a reply email: a g…", "Turn what I said into short bullet points, one a…": the same first five
     words six times, and the part that tells them apart is cut (`keys-new-mode-en.png`, the same in the rows of
     `fr-light/default-fr-keys.png`).
   - **Fix:** a line of at most 40 characters written for each: "Greeting, short paragraphs, sign-off".

9. **Small things:**
   - Prices say "$1.5" beside "$0.25" (`keys-mode-model-picker-en.png`), while `ModelChoices`' own comment promises "$1.50".
   - Windows' trial sample has no cost, so its picture shows a line without one (`UISnapshots.cs:1029`). The app has the code.
   - The panel is as tall as before (693 on macOS, 744 on Windows; 716 and 769 with six modes), and Windows breaks "Right Alt +
     Shift → English" onto two lines.
   - An example with only one field filled is kept but never sent, and nothing says so.
   - Windows' "Older versions kept" draws one button as wide as half the dialog.
   - The model picker rebuilds its list when a price arrives, which on Windows loses the scroll position (`ModelPicker.cs`,
     `Filter`), by reading.
   - With About me empty, nothing on a mode's page says that a sign-off will lack your name. "About me ›" could say "Add
     your name ›" then.

*Read and found right:* the examples' and About me's tags are taken out until none is left, on both sides; the block and
the rules are the same text in Swift and C#; a redo, the backup and a request started ahead carry About me and the examples;
neither is logged; a blank mode that's left is settled once; a star goes with its word and comes back with Undo, also through
sync; `BoundedList.Set` keeps the rows that stay the same.

## 5. The orders' claims

| WO | Claim | Result |
|---|---|---|
| 186 | About me for modes and Ask, never for clean-up | **Holds** by reading and in the shared cases. General's sync line doesn't mention it (issue 4) |
| 187 | A result you can judge, a title | **Holds** (`keys-mode-try-en.png`). The cost isn't in Windows' picture |
| 188 | A chooser, nothing made until you pick, an order | **Holds**, but its lines are cut (issue 8), and the order doesn't sync, because modes don't |
| 189 | A picker that helps you choose | **Partly:** it does, until you press Enter (must-fix 2) |
| 190 | Quick lists, one count | **Holds:** 61 and 61, "1 not in use". The core's budgets pass; drawing isn't measured |
| 191 | Windows' drawing flaws | **Holds:** the ring, the fade, the notices, the segments and the note preview, all in pictures |
| 192 | Quiet text you can read | **Holds** for what it names. The reverse slipped in on macOS (issue 6) |
| 193 | The small list | **Holds.** Recent is under the status, three modes and "All modes ›". The 540-high sidebar shows General in the narrow pictures |
| 194 | Dictate is the first mode, one kind of page | **Holds**, every row in sight in four languages. Three of the pages have little to show (issue 3). Back's scroll position is by reading |
| 195 | Examples teach a mode | **Holds** technically. The rule about names needs a word (issue 2) |
| 196 | Starred words first | **Holds** by reading and in the cases. Hard to find (issue 5) |
| 197 | The slow History was CI's own | **Holds:** `narrow-de-history-long` took 1.5 s on macOS (10 to 32 s before) and 2.0 s on Windows |
| 198 | Round 27 read again | **Holds:** it found a real compile error. It missed must-fix 2, which is round 27's |

## 6. Competitors

*From their own changelogs, read through summaries and not in the apps. I found no 2026 notes of Typeless
(https://www.typeless.com/help/release-notes/macos came back empty) or Willow. MacWhisper's
(https://macwhisper-site.vercel.app/release_notes.html) have no dates, so I claim nothing new for these three.*

| Who | What's new | Do we have it? | Worth adding |
|---|---|---|---|
| Superwhisper 3.9 (Dec 16–19, https://superwhisper.com/changelog) | A mode picker with search and "Make active"; modes as tabs; Draw on the screen | Modes by key and app; no switching while you speak | **Yes:** switch the mode from the capsule (WO-207) |
| Superwhisper 3.5.2, 3.8 (Dec 3 and 14) | Dictation starts almost at once with Bluetooth headphones | "Keep microphone ready" does it, off by default | Only a hint when a Bluetooth microphone starts slowly. `AudioRecorder*` is off limits, so not now |
| VoiceInk 2.20–2.30 (Sep 19 – Dec 8, https://github.com/Beingpax/VoiceInk/releases) | Failed pastes stay on the clipboard; double-tap shortcuts; mode duplication; website detection; Quick History; direct typing for remote desktops | The Scratchpad catches what has nowhere to go; the panel's Recent; modes per app, not per website | **Yes:** duplicate a mode, and a mode per website. Double-tap later |
| Aqua (Nov 10 – Dec 22, https://aquavoice.com/changelog) | Avalon 2.0 (fillers, numbers, self-corrections); Pen; Notetaker with speakers | Clean-up does the first | See below |
| Wispr Flow (Nov 24 – Dec 18, https://wisprflow.ai/whats-new) | Canto-2 for hard names; Linux; continuous dictation on iOS; meeting notes that separate decisions from discussion | Starred words; the "Meeting notes" example | **Yes, cheap:** our Meeting notes example should separate what was decided from what was only discussed |

**Speakers in a transcribed file** are now in three of the seven apps. Without a server of ours it's possible, since some speech
providers return speakers with the owner's own key. It needs a choice of provider and a sample file, so I put it last in round
31. Drawing on the screen and joining live calls conflict with how carefully this app asks for context, so I leave them out.

## 7. Proposal: rounds 29 to 31

*If the must-fixes land in 3.23.0, round 29 starts as it stands. Usual constraints. WO-102 stays parked.*

### Round 29: what you set up follows you, and every mode shows what it does

| WO | Goal | Files | Verified by |
|---|---|---|---|
| **A: WO-199** | Modes sync, with their examples, model and order, and General says all that's shared (issues 1, 4). Keys stay per computer | `SyncFolder.*`, `Settings.swift`, `AppSettings.cs`, `KeptVersions*`, `GeneralPage.*`, `sync-cases.json` | New shared cases: join, rename, reorder, delete, an older app, a dangling app profile, every field round-trips |
| **A: WO-200** | A star column in Words, at every row's start, for pointer, keyboard and screen reader (issue 5) | The Words half of both `StylePage`s | `crowded-*-words`: all words on one edge; a row test |
| **B: WO-201** *(bold: look and structure)* | **Every mode's page shows "What you say → What you get".** Ask, Edit selection and Translate get a sample like Dictate's, a mode of your own shows its first example or the last trial, and the text shrinks to one line and a "?" (issue 3). One component on both apps, at most 140 px high, the same place on all five pages | `ModePage.*`, `ModePages.cs`, `ShortcutPage.*`, `Hotkey.swift` and its twin, `UiLines.*` | `keys-ask/edit/translate/dictate-en`, `-de` narrow; no sentence twice; no cut line |
| **B: WO-202** | New mode's lines say what each example gives (issue 8); "Duplicate" in a mode's menu; Meeting notes separates decided from discussed | `CustomModes.*` (starters), `ModeList.*`, the chooser in `ShortcutPage.*` | `keys-new-mode-en`, `default-fr-keys`; no line cut in seven languages; cases for the copy's name |
| **C: WO-203** | The examples' rule keeps greeting and sign-off (issue 2); an example with one field filled says it isn't used; "Add your name ›" while About me is empty | `ModeExamples.*`, both `ModeExamplesSection`s, both `ModeEditor`s | `mode-examples-cases.json`; without examples the request stays byte for byte |
| **C: WO-204** | macOS prompts in the secondary colour with a test (issue 6), and issue 9's small list | `ModelsPage.*`, `AboutMeCard.swift`, `UsageFormat.*`, `PopoverWindow.cs`, `test_design_tokens.py` | `default-*-style`, at most 6.5:1 for a prompt; `popover-*` |

### Round 30: text you don't have to check, and measured speed

| WO | Goal | Files | Verified by |
|---|---|---|---|
| **A: WO-205** *(text quality)* | **A mode's answer is looked at before it goes in** (issue 7). Certain wrappers come off (one code fence or pair of quotation marks round all of it that wasn't asked for, our own tags). A likely fault goes in with a quiet note, "Check: a number is missing": a number or starred word that was said and is gone, a "[Name]", a refusal, an opening such as "Here's". No words are changed. Never for an instruction that asks for such a thing | new `ModeAnswerCheck.*` (both cores), `CustomModes.*`, `SessionController.*`, the HUD's existing notice | At least 60 shared cases in en, zh, de and fr, half of them right answers that must pass untouched |
| **A: WO-206** | A quality bench that needs no key: recorded answers in `testdata/` run through all of our own steps (clean-up guards, joining, snippets, words, WO-205) with a score a language. A key adds live answers later (WO-102) | `testdata/quality/`, tests on both sides, `scripts/ci/` | The score is in CI's summary and may not fall |
| **B: WO-207** | Switch the mode while you speak: the capsule names the mode when it isn't Dictate, and the dictation key with 1–6 picks another. The text already said counts | `HudWindow.*`, `HUD*.swift`, `Hotkey.*`, `SessionController.*` (after A) | Core cases; one new `hud-mode` picture; the other `hud-*` unchanged |
| **C: WO-208** *(performance)* | **Budgets for what you wait for.** From release to the request sent: at most 30 ms. From the last token to the text handed to the paste: at most 50 ms. Both p95 over 30 runs against the fake provider. In the live apps: Settings opens in 300 ms, Words with 1,000 words in 150 ms, a keystroke in its find field in 16 ms | `run_dictation.py`, `fake_provider.py`, a `--measure-ui` run in both apps, `BoundedList` where it fails | Three runs to set the numbers, then CI fails 25 % over on Apple silicon and x64. The first run is report only |

### Round 31: reach

| WO | Goal | Files | Verified by |
|---|---|---|---|
| **A: WO-209** | A mode or app setting for a website ("mail.google.com"), read only from the browser in front, only while such a rule exists, never logged | `AppProfiles.*`, `AppsPage.*`, `FocusProbe.*` | Cases for addresses; a picture; the log test |
| **B: WO-210** | Home and onboarding's empty states: step 3 without a key shows what it will look like instead of an empty page, and Home offers "Teach a mode" once after the tenth dictation | `Onboarding.*`, `HomePage.*` | `onboarding-*-3`, `default-*-home` |
| **C: WO-211** | "Speaker 1 / 2" in a transcribed file, names you can change, exported in the subtitles. **First a decision by the owner:** which provider. Off for the others | `FileTranscriber.*`, `ApiClient.*`, `HistoryPage.*`, `Subtitles.*` | Cases with recorded answers; a live try needs a key |

## Version

With the two must-fixes 3.23.0 can go out: it's a better app than 3.22.0 on both sides, and its structure should stay as it
is now. Round 29 is a minor (3.24.0), because modes start to sync.
