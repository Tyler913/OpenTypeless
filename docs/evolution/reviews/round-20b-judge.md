# Round 20b judge: 3.22.0 (rounds 25 and 26 together), both apps

*Judge 20b, 2026-12-23. Pictures: the CI run of 3.22.0, `{macos,windows}/<scenario>/*.png`, beside 3.21.0's. I looked at
every page of both apps in light and dark, in en, zh, de and fr, at the default, narrow and wide sizes, though not every
combination: the mode editor, its picker and Try it, Words, Apps open and closed, AI providers and the missing-key banner,
History (what changed, redone, long, conversation, question, deleted), Home, the panel in its four states, onboarding
1–4, the Scratchpad and its search, General with sync and the kept versions, the HUD in light and dark, and macOS' live
pictures. Small flaws were measured on crops. Picture names below are in `en-light-used` unless I say otherwise.*

*What I ran:*
- *`dotnet test` on `TypelessCore.Tests`: 872 passed, 0 failed, 10 skipped (the performance tests, which skip themselves);*
- *the performance tests in Release with `OPENTYPELESS_PERF=1`: 9 passed, so every budget is met on Linux;*
- *the `scripts/ci` unittests: 179 passed; `python3 i18n/check.py`: 1192 strings, 7 languages, 0 problems;*
- *`git diff --stat bdcef674 HEAD` over `Prompts.*` and `AudioRecorder*`: empty.*

*What I couldn't check: no Swift or WinUI build runs here, nothing was tried in a running app, no request was sent to a
model, and the pictures hold no timings, so Performance isn't measured. "By reading" below means only that.*

*Two Windows flaws were fixed after the pictures and aren't counted: Activity's last column on Home, and the key caps on
onboarding's step 4.*

The scale and the rows are 19b's. A 10 is better than anything on the market, and a 5 is the average competitor. Δ is
against 19b (3.21.0).

## Scores (3.22.0 vs 19b)

| Module | macOS | Δ | Windows | Δ | Why |
|---|---|---|---|---|---|
| Home | 9.5 | 0 | 9.25 | 0 | **WO-172 holds:** Activity fills its card. It isn't worth more yet: Recent's time and length on macOS are #BDBDBD on white, about 1.9:1 (`default-en-home.png`) |
| Recording & text + General | 9.5 | +0.25 | 9.5 | +0.25 | **WO-184 holds:** Windows' numbers stand on their units' line, the empty line is gone, and both pages fit one screen |
| Keys & modes | 9.5 | +0.25 | 9.25 | +0.25 | **WO-169 to 171 hold:** one Modes card, a full-width editor, a searchable picker. Not more, because six example tiles stay for good beside your own modes, and "New mode" doesn't do what its line says (issue 2) |
| Words + Style | 9.5 | 0 | 9.5 | 0 | One bounded list with segments is clearly better (WO-179). Against it: "All 61" stands over "60 terms", and every word is a live row, rebuilt at each change (issues 4 and 8) |
| Apps | 9.5 | 0 | 9.25 | 0 | The fallback rows are one line now (WO-173). The chevrons aren't in one column (9 px off on Windows, 2–3 px on macOS) |
| AI providers: keys | 9.5 | +0.25 | 9.25 | +0.25 | **WO-181 holds:** a missing key is pasted where the page says it's missing. In a narrow Windows window, Paste ends about 14 px short of the edge |
| AI providers: models & spend | 9.25 | 0 | 8.75 | 0 | Four clear sections. A model is still a bare ID, without its price or speed |
| History | 9.75 | 0 | 9.75 | 0 | **WO-174 holds:** what changed comes first and stays as you left it. In a narrow Windows window a long text is cut through a line above the bar (issue 3; it was so in 3.21.0) |
| Scratchpad / panel / search / sidebar | 9.5 | 0 | 9.25 | 0 | Up: search, day groups and word counts (WO-185), and the panel keeps one height (WO-182). Down: Windows cuts a note's preview without "…" (issue 3), and "Click to copy" is hard to read on both |
| Onboarding | 9.25 | +0.25 | 9.25 | 0 | **WO-183 holds:** one frame, an honest sample, a way on without a key. Windows was a quarter ahead for what macOS has now, and its notice is a stronger yellow than the panel's |
| HUD | 9.5 | +0.25 | 9.25 | 0 | **WO-167 holds by reading:** ✕, ■ and Esc stop a redo. On Windows that is offset by a ring that starts at 9 o'clock, not at the top (issue 3) |
| Performance | 9.25 | 0 | 8.75 | 0 | Carried over, not measured. Core budgets pass. The Words list is a new cost, larger on Windows |
| Accuracy / LLM quality | 8.0 | +0.25 | 8.0 | +0.25 | A mode's own model really answers now (WO-165), and Try it shows the result on your own words (WO-178). There's still no measured output, and a mode can't know who is speaking (issue 1) |
| Feature completeness | 9.75 | 0 | 9.75 | 0 | 19b's gap (the mode's model) is closed. Competitors moved too: meetings, speaker labels, on-screen context |

Averages: macOS **9.38** (19b: 9.27, +0.11), Windows **9.20** (19b: 9.13, +0.07).

## What improved since 19b

- **Keys & modes is one page you can read.** The keys are on the left, one Modes card is on the right, and a mode opens in
  its own editor with its key, apps, context and model in one place.
- **Try it** runs a mode on your last dictation. It writes no record, touches no clipboard and counts its cost.
- **Words is one list** with All, Learned and Replacements, bounded, with a fade and Undo. A removed learned word stays
  forgotten, also through sync.
- **AI providers** has four sections, no amber on something unused, and the key field in the banner.
- **The panel holds one height** in its four states, and clean-up strength takes one click.
- **The Scratchpad** is searchable. macOS' and Windows' note lists have day groups.
- **History** leads with the comparison. Long ones are still folded and bounded.
- **Layouts hold in de, fr and zh**, narrow and wide. CI lists nothing newly cut, and only the two allowed French lines on
  Windows are squeezed.

## Issues ranked by impact

1. **A mode doesn't know who is speaking, so it can't sign an email (both apps, text quality).**
   - A mode gets its instruction, the app's preferences, the vocabulary and the context. It doesn't get the clean-up
     preferences, the learned style or a name (`SessionController.swift:1901-1903` and `customRoutes`, 1920-1933, which
     sends `instructions: ""`).
   - Our own "Email reply" example asks for a sign-off, and the pictures' instruction says "Sign off with “Best,” and my
     first name" (`UISnapshots.swift:877-880`). The prompt's rules say to add no name that wasn't spoken
     (`CustomModePrompt.swift`, `rules`). So the likely results are a missing name, a "[Name]" placeholder or an invented
     one. I didn't send a request, so which one is unsure. That the name isn't there is certain.
   - **Fix:** "About me" in Style: Name, How you sign off, and one line about your work. It goes to modes and Ask as data
     in its own tagged block of `CustomModePrompt` (and Ask's own request), only when it's filled in. `Prompts.*` isn't
     touched. With it empty, the prompt stays byte for byte today's.

2. **Keys & modes: the examples never leave (both apps, structure).**
   - Six tiles stay under your modes until you have six, and "Email reply" is offered beside your own Email reply. A click
     then makes "Email reply 2" (`ShortcutPage.swift:619-635`, `641-652`; `default-en-keys.png`,
     `shortcut-ask-set-en.png`).
   - "New mode · Start from an example, or a blank one" makes a blank mode at once (`ShortcutPage.swift:608-639`).
   - Leaving after a click by mistake leaves a mode you didn't want.
   - **Fix:** with at least one mode, no tiles. New mode opens a small choice: Blank, the six examples with one line each
     (one you already have is marked), and nothing is made until you pick. With no mode the examples stay as rows.
   - Ask's "Not set" menu stands about 70 px left of the other rows' ends, with nothing after it. Put it at the edge.

3. **Windows draws four things wrong, all small and all easy to see.**
   - **A note's preview is cut without "…"**: "Would move the launch to" (`scratchpad-search-en.png`). The text sits in a
     horizontal StackPanel, which gives it endless width, so its trimming never runs (`ScratchpadWindow.cs:676-685`).
     **Fix:** a Grid with an Auto and a star column. The list of the same pattern is below.
   - **A long History text is cut through the middle of a line** above the docked bar (`narrow-de-history-long.png`). The
     fade is collapsed when the bar docks (`HistoryPage.cs`, `_dockBar`, about 2966-2972). **Fix:** keep the list's 24 px
     fade there.
   - **The capsule's ring starts at 9 o'clock.** At the same 0.6, `hud-finishing.png` starts at the top on macOS and at the
     left on Windows, and `hud-working.png` is the same. The code turns the ellipse by −90° because it "starts at three
     o'clock" (`HudWindow.cs`, `ProgressArc`, `RotationAngleInDegrees = -90`). The pictures say it already starts at the
     top. **Fix:** no rotation. This changes two locked HUD pictures, so an order has to allow it. The edge also looks
     stepped, which may only be how the snapshot draws it.
   - **Paste isn't at the card's edge** when the banner has two rows: its right end is at about x 777, "Get a key ↗" above it at
     790 and the rows below at 785 (`windows/fr-light/narrow-fr-ai.png`, the same in de, zh and en). **Fix:** right-align it in its
     column (`MissingKeysBanner.cs`, `LayOut`).

4. **Lists build every row, and Windows does it at quadratic cost (performance).**
   - `BoundedList.Add` calls `Apply`, which goes over all rows, so N rows cost about N²/2 visits (`DesignSystem.cs`,
     `BoundedList.Add` and `Apply`). `DrawTerms` clears and adds every word again for each segment click, each removal and
     each added word (`StylePage.cs:458-471`).
   - The vocabulary may hold 1000 terms (`VocabularyTransfer.swift:40`): about 500,000 visits, on the UI thread, each
     setting WinUI properties. At 60 terms nobody notices. At several hundred I expect a visible stall. **I didn't
     measure it.**
   - Neither app virtualizes: macOS uses a plain `VStack` in the scroll view and measures each row
     (`DesignSystem.swift:2180-2196`).
   - **Fix:** a batch add on Windows that applies once, and a removal that takes out one row. On macOS a `LazyVStack` past
     about 60 rows, with the height of the unmeasured ones estimated. Add a budget for 1000 terms.

5. **Text that says something is too faint.**
   - macOS uses `.tertiary` for Home Recent's time and length (`HomePage.swift:1426-1428`), the panel's "Click to copy"
     (`MenuPopover.swift:391`), a caption in History (`HistoryPage.swift:2621`) and an app's ID (`AppsPage.swift:597`):
     about 1.9:1 on white in Home's picture.
   - The sidebar's "Dictation" label is as faint. Windows' "Click to copy" is about 3.3:1.
   - **Fix:** the secondary colour for each, and tertiary only for decoration. A CI check of the colour pairs would hold it.

6. **Try it doesn't let you judge the result** (`keys-mode-try-en.png`).
   - The result stands 4–8 px under the button, without a box, without Copy and without what you said beside it.
   - **Fix:** a quiet box like History's, "What you said" folded over it, Copy, and the time and cost in one line.
   - The editor's page has no title: the mode's name is only in the Name field. Put it beside "‹ Keys & modes".

7. **The model picker shows bare IDs** (`keys-mode-model-picker-en.png`). Nobody can choose between 60 of them. **Fix:** a
   price per million tokens where the provider's list gives it, "used now", and the last few used on top. "Fast" only
   from this computer's own measured times.

8. **Small things:**
   - "All 61" over "60 terms", then 60 over 59 (`crowded-en-words.png`, `crowded-en-words-undo.png`): a learned word that's
     missing from the vocabulary is in one count only. Say "60 terms · 1 not in use", or count both the same way.
   - Chevrons: x 1029 against 1038 on Windows (Apps' "Clean-up and layout", AI providers' "More options"), 1052 against
     1054–1056 on macOS.
   - French mixes apostrophes: 31 strings have a straight one, 229 a curly one (`i18n/strings.json`). "Style d'écriture" is
     a title. `check.py` can hold this.
   - Onboarding: Skip starts 40 px from the left and Continue ends 28 px from the right. On step 3 without a key, Skip and
     "Continue without trying" do the same thing.
   - Windows, narrow French Home: "Ouvrir le bloc-notes" is indented 12 px from its text by the button's padding.
   - Windows' History has an underlined tab for "Changes / Raw transcript", where the rest of the app and macOS use
     segments (`history-deleted-en.png`).
   - The panel is tall with three modes (744 on Windows, 693 on macOS), and Recent, its most used part, is at the bottom.
   - macOS at its smallest height: the sidebar doesn't fit, so General is out of sight, and with a mouse a heavy scroll
     bar shows (`macos/en-light-used-live/narrow-en-home.png`).
   - A learned word corrected again doesn't come back into the vocabulary by itself (`Settings.swift:815-817`).
   - One sample word in both apps' snapshots looks like a real person's name. A made-up one is safer in public pictures.

### Other places with the clipping patterns

*Trimmed text in a horizontal StackPanel (never trims, only clips):*
- `ScratchpadWindow.cs:676-685`: **confirmed in a picture.**
- `HistoryPage.cs:2378-2384`, `FileName`: a long file name on a transcribed file. Certain by reading, no picture has a
  long name.
- `SettingsWindow.xaml.cs:530-541`, the status chip: a long status in German or French. Likely, no picture shows it.
- `SettingsPage.cs`, about 161, a page's title with its "?": only at very narrow widths. Unlikely.

*A child too wide for its fixed column (what broke Activity):* I read every fixed `GridLength` in `UI/`.
`PopoverWindow.cs:1014` and `HomePage.cs:1512` hold an icon of the same or a smaller size, and `MissingKeysBanner.cs:279` sets
its width from a measurement. **I found no further case.** The two known ones are `HomePage.cs:2086-2089` and
`OnboardingWindow.cs:1221`.

## Does the structure hold?

**The sidebar does.** Nine pages, in the order of use, and round 25 fixed the one that had grown over its limits. I
wouldn't move pages again. What I'd change is one level lower, and it's bold but bounded:

**Dictation becomes the first mode, and every mode opens the same editor.**
- Today plain dictation is set in four places: its key in Keys & modes, its strength in the panel and Style, its
  preferences in Style, its model in AI providers. A mode of your own has all of that in one editor. The mode used most
  is the one that's scattered.
- The Modes card lists Dictate, Ask, Edit selection, Translate, then yours, each with a key and a ›. Dictate's editor has its
  key, Clean-up (Off, Light, Standard, Polished), Preferences, Model (with a link to AI providers) and Try it.
- Style keeps what is about *you* and holds for every mode: About me, the learned style, the example. Words stays.
- The panel puts Recent right under the status, then strength, then the modes folded to their first three.
- Nothing is removed. Old search terms, links and tiles land on the new places, as WO-169 did.
- **Risk:** it moves settings people know. So do it after round 27's fixes, in a round of its own, with pictures first.

## Claims checked

| WO | Claim | Result |
|---|---|---|
| 165, 166 | A mode's model answers and belongs to its provider | **Holds** by reading, on both. The backup answers only after a failure |
| 167 | A redo can be stopped | **Holds** by reading: ✕, ■ and Esc |
| 168 | Messages and docs name today's pages | Not checked again |
| 169 | One Modes card | **Holds** (`default-en-keys.png`). Its examples stay too long (issue 2) |
| 170, 177 | A full-width editor that keeps each field | **Holds**, the drafts by reading |
| 171 | A searchable picker | **Holds** |
| 172 | Activity fills its card | **Holds**, with the later Windows fix |
| 173 | Four main settings, the rest in one line | **Holds** |
| 174 | Changes first, remembered | **Holds** in pictures, remembering by reading |
| 175, 182 | The panel fits and keeps one height | **Holds:** 744 in all four states on Windows |
| 176 | CI sees a cut panel; Intel measures | The gates' tests pass. I saw no timings |
| 178 | Try it leaves no record | **Holds** by reading: no record, clipboard or capsule, and the spend is counted |
| 179 | One list, and forgetting is real | **Holds** by reading, sync and import included. The count disagrees (issue 8) |
| 180 | A finished example, named fields | **Holds** |
| 181 | A key pasted in the banner | **Holds.** Misaligned in a narrow Windows window |
| 183 | One frame, and the same notice | **Partly:** Windows' notice is a different yellow from the panel's warning |
| 184 | Tidied pages | **Holds** |
| 185 | Search, day groups, length | **Holds.** Windows cuts the preview (issue 3) |

## Competitors: what's worth adding

*From Superwhisper's changelog and a third-party tracker of Wispr Flow's releases, read through summaries and not in the
apps. I found no dated 2026 notes for Typeless, Aqua Voice, VoiceInk or MacWhisper, so I claim nothing new for them.*

| Who | What | Smallest useful version here |
|---|---|---|
| Superwhisper 3.9.0, 3.9.1 (https://superwhisper.com/changelog) | A searchable mode picker with drag to reorder | Reorder your modes with a drag or a menu. The panel shows them in that order. We have no reordering today |
| Superwhisper 3.4.0 | Double-tap shortcuts | One more choice for a mode's key: double-tap a modifier. It mustn't slow the single tap of the dictation key |
| Superwhisper, custom modes; a third party says it sends pairs of input and output (unverified) | Examples in a mode | Up to three pairs per mode, "What I say" and "What I want", as data. "Use as example" in Try it after you correct a result |
| Superwhisper 3.0 and Wispr's Notetaker (https://releases.sh/wispr-flow/overview) | Speaker labels and meetings | Only "Speaker 1 / 2" on a transcribed file, renameable, with a provider that returns them. Not live meetings |
| Superwhisper 3.9.0, "Draw" | What's on the screen as context | Nothing yet: it conflicts with how carefully we ask for context |
| Wispr's Canto-2 | Hard names: 41% to 69% right, by its own account | "Always get this right" on up to 20 words, sent first in the hints. Speech models take 100 at most (`VocabularyHints.swift:37`), so order matters |

## MUST-FIX

**None.** I found no crash, no lost data, no leaked key and nothing that stops a dictation. The issues above are real, and
3.22.0 is better than 3.21.0 with all of them.

If another build is made before the tag anyway, take two small fixes from issue 3 with it: the Scratchpad preview and the
banner's Paste button.

## SHOULD-FIX (round 27)

1. **About me** for modes and Ask (issue 1).
2. **New mode offers the examples**, and they leave the page once you have a mode (issue 2).
3. **Windows' four drawing flaws**, and the other two trimmed texts (issue 3). `hud-working` and `hud-finishing` may change on
   Windows only.
4. **Lists that stay quick with 1000 words**, with a budget in CI (issue 4).
5. **Readable secondary text**, with a contrast check (issue 5).
6. **Try it shows a result you can judge**, and the editor names its mode (issue 6).
7. **The model picker shows prices and recent models** (issue 7).
8. **The small list** (issue 8): one word count, chevrons in one column, French apostrophes with a check, onboarding's
   margins and its double button, segments in Windows' History.

## What round 28 could hold

- **The structure above:** Dictate as the first mode, one editor for all, and the panel with Recent first.
- **Examples per mode**, fed from Try it, and **reordering modes**.
- **Words that must be right**, first in the hints.
- **Speaker labels for files**, after a decision on which provider gives them.
- Two of these four are enough for one round. The structure should go first, because the others live in its editor.

## Version

3.22.0 can go out as it is. Round 27 is a **minor (3.23.0)**, because About me changes what a mode sends. Items 3 to 5
alone would be a patch.
