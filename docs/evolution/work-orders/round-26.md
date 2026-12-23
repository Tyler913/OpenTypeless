# Round 26 work orders (WO-177 onward)

*Judge 20a, 2026-12-23, from `../reviews/round-20a-judge.md` (round 25's code, read before its first build, and 3.21.0's
pictures of the pages no recent round has touched). Every order lands on macOS and Windows together unless it says
otherwise.*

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

*The usual rules apply too:*
- *Each new string gets its translations, and `python3 i18n/check.py` must pass.*
- *Run `dotnet test windows/tests/TypelessCore.Tests` and the `scripts/ci` unittests.*
- *Each batch's report shows `git diff --stat 37c3fe74 -- macos/Sources/TypelessCore/Prompts.swift
  windows/src/TypelessCore/Prompts.cs macos/Sources/OpenTypeless/AudioRecorder.swift
  windows/src/OpenTypeless/Audio/AudioRecorder.cs` empty.*
- *A setting that moves is still there, and its old place in search, links and Home's tiles still lands on it. A row that
  gets a new name is still found by its old one. Old settings and history files still load.*
- *Nothing here needs a local Swift or WinUI build. Swift compiles first on CI, Windows' app is type-checked on Linux
  with the stub targets (`-t:Compile`), and logic is decided in `TypelessCore` with shared cases in `testdata/`.*
- *Each batch writes its report as `docs/evolution/reports/round-26{a,b,c}.md`, with the acceptance values and what
  wasn't done, and updates its own paragraphs of `docs/DESIGN.md`.*

Version effect (owner's rule): a small fix is a **patch**, a new feature or a UI fix is a **minor**, and a whole-UI or
logic overhaul is a **major**. **Round 26 is a minor.** The release merge sets the version. No batch bumps it.

Still parked: **WO-102** (the Ask and follow-up eval; it needs the owner's key), WO-77 and WO-87 (both behind an eval).

## Batches

| Batch | Release alone | Orders | Kind | One line |
|---|---|---|---|---|
| **A** | minor (WO-177 alone: patch) | WO-177 (**first**), WO-178 | fix / **feature** | Round 25's loose ends, then "Try it": a mode or a clean-up setting tried on your own last dictation |
| **B** | minor | WO-179, WO-180, WO-181 | **UI structure** | Words is one list, Style and the snippet editor explain themselves, AI providers asks two questions instead of six |
| **C** | minor | WO-182, WO-183, WO-184, WO-185 | UI | The panel holds still, onboarding tells the truth, General and Recording & text are tidier, Scratchpad notes can be found |

WO-177 is small. If 3.22.0 isn't tagged yet, take it first, on its own.

**Files by batch:**
- **A:** both `ModeEditor`s, both `ModelPicker`s, both `ShortcutPage`s, `HedgedPolish.*`, `CustomModes.*`, both
  `SessionController`s, `SettingsWindow.swift` / `SettingsWindow.xaml.cs` (the sidebar click only), both `AppsPage`s (only
  to share the app chooser), new `TryIt.swift` / `UI/TryIt.cs` and new `TrySample.*` (both cores),
  `testdata/custom-mode-cases.json`, new `testdata/try-sample-cases.json`, their tests.
- **B:** both `StylePage`s, `Settings.swift` / `Services/AppSettings.cs` (vocabulary and learned terms only), new
  `WordList.*` (both cores) with `testdata/word-list-cases.json`, `SettingsComponents.swift` and the strength sample in
  `Components.cs`, both `AIProvidersPage`s, `ProvidersPage`s and `ModelsPage`s.
- **C:** `MenuPopover.swift` / `PopoverWindow.cs`, `Onboarding.swift` / `OnboardingWindow.cs`, both `GeneralPage`s, the
  number box in `DesignSystem.cs`, `ScratchpadWindow.*`, `Scratchpad.*` (both cores), `scripts/ci/*`.
- **Shared, with a rule:**
  - `i18n/strings.json`: add by key, never reorder, merge by key. Regenerate the built translation files at the merge.
  - `SettingsIndex.*`, `testdata/settings-search-cases.json`: each batch changes only its own pages' entries.
  - Both `UISnapshots` and the picture lists in `check_snapshots.py` / `test_checks.py`: each batch adds its pictures in
    one block of its own. C owns every other line of `scripts/ci`.
  - `ModelsPage.swift:368`: A adds the one word `nonisolated`; the rest of the file is B's.

**Notes for the merge:**
- WO-178 adds one line to each `StylePage` (the trial, as the last thing in the AI clean-up section). B owns the rest of
  the file and leaves that place free. If they conflict, keep B's page and put A's line back.
- WO-180 changes the sample's drawing on Style, WO-183 the sample on onboarding's first step. They share only the strings,
  which neither changes.

---

## Batch A: round 25's loose ends, and Try it

### WO-177 — Round 25 compiles cleanly, and a mode's editor loses nothing (fix, first)

**Why** (`../reviews/round-20a-judge.md`, parts 1 and 2)
1. `ModeEditor.swift:418` and `:424`: `ModeModel.init` isn't isolated and calls `ModelsPage.shortName`, a main-actor
   function. It may be an error on the first build.
2. The editor saves the name and the instruction only together, and only when both are valid. With a taken or empty name,
   everything written in the instruction is lost on leaving, without a word.
3. A mode's own model that breaks after its first token is never replaced by the backup, though the app promises it.
4. "Another app…" leaves the editor for Apps, with no way back.
5. A click on Keys & modes in the sidebar does nothing while an editor is open.
6. The picker ticks nothing when the mode's model is another provider's. Windows counts UTF-16 units, not characters. On
   macOS, `ModelLists.forget()` doesn't stop a load under way. The race's timing test is tight for a slow runner.

**Done looks like**
1. `nonisolated static func shortName(` at `ModelsPage.swift:368`. Nothing else in the function changes. If CI reports
   other errors in round 25's Swift, they're fixed here.
2. **Each field is kept by itself.** `CustomModes` gets one function (both cores, shared cases) that returns the mode with
   every field that is valid now and the old value for one that isn't. The editor saves that on every keystroke. A field
   that isn't valid keeps what was typed for as long as the app runs, so coming back shows it again with its reason. When
   the person leaves with such a field, the page says it once, in the foot where Undo stands: "Name kept as “Email reply”".
3. With no race, a failure of the own model **after** its first token starts the backup too. The broken stream's text
   goes, and the backup's text shows from its beginning (in C#, `leader` has to be let go). The broken request is billed
   as a cancelled one is. In a race nothing changes, and a cancelled run still starts nothing. When the backup can answer,
   it's asked before the same model is asked a second time.
4. "Another app…" opens the chooser that Apps' **Add app** opens (the running apps, then one from disk), in the editor.
   The app chosen gets a profile with this mode and nothing else changed, and shows as a chip.
5. A click on the page's own name in the sidebar closes the editor as Back does. Without an editor, it does nothing, as
   today.
6. The picker ticks "Same as clean-up" whenever the clean-up's model is the one that runs. The counters use
   `TextMetrics.CharacterCount`. A load that ends after `forget()` stores nothing. The race test compares which request
   started first, or uses a server slow enough for two seconds of delay on the runner.

**Must stay:** a valid mode is saved as it's typed; Delete with Undo; the clean-up's own race and its 0.55 s; the backup's
notice once per mode and launch; the billing of a stopped redo.

**Acceptance:** shared cases for item 2 (taken, empty and too long, for each field and both at once). Core tests on both
apps for item 3: a server that breaks after two tokens, with a backup (its text only, both billed) and without (the
error). A count of an emoji name equal on both apps. The macOS and Windows builds pass on CI.

**Kind / size:** fix, M. **Version:** patch.

### WO-178 — Try it: a mode or a clean-up setting on your own last dictation (feature)

**Why**
- Writing a mode's instruction or a clean-up rule is guesswork. The only way to see what it does is to dictate again, or
  to redo a record in History, which changes that record and the clipboard.
- Wispr Flow shows one example under its Polish instructions, refreshed by a click, and tells you to test a custom
  transform in another app ([docs](https://docs.wisprflow.ai/articles/8068950331-how-to-use-transforms-beta)).
  Superwhisper has example pairs per mode ([docs](https://superwhisper.com/docs/modes/custom)). On those pages, neither
  tries a mode on what you said yourself.

**Done looks like**
- One component, **Try it**, at the end of a mode's left side (under the instruction) and in Style's AI clean-up section:
  a text field with your **last dictation as it was said**, a button **Try it**, and under it the result at reading size.
  A small line says what ran and how long it took: "gemini-3.1-flash-lite · 1.2 s".
- The field can be edited or replaced. `TrySample` (both cores, shared cases) picks what it starts with: the newest
  finished dictation with a transcript of at most 2,000 characters, never a file, an Ask question or an edit of a
  selection. With none, or while History is off, it's the page's own sample sentence. The text is cut at 2,000 characters.
- **Nothing is sent until the button is pressed**, and nothing runs by itself after a change. A result that belongs to an
  older instruction, strength or rule is drawn in the secondary colour with "Changed since — try again".
- It runs what a dictation would: a mode through `customAnswer`, the clean-up through `polish`, with the vocabulary, the
  preferences, the learned style and the backup. It uses no app profile. **A mode's context isn't read**: when the mode
  uses the selected text or the clipboard, the line says "Tried without the selected text".
- The result goes nowhere: not to the clipboard, not to History, not into another app. Its text and the instruction are
  never logged. Its cost counts in the month's spend, as a stopped redo's does.
- While it runs, the button is **Stop**, and Esc stops it (before it closes the editor). A dictation started meanwhile
  goes first: the trial goes on without the capsule. Leaving the page stops it.
- An error is said under the button in the words the app already has. Without a key, the button is off and the line links
  to AI providers.

**Must stay:** redo in History as it is; the prompts; the capsule's pictures; the editor's box of 12 lines on a window of
the default size (the trial may be below the fold there).

**Acceptance:** shared `try-sample-cases.json` (a file, a question, too long, only failed ones, none, History off). A test
on each app that a trial adds no record, leaves the clipboard, and adds its cost. New pictures `keys-mode-try-en` and
`style-try-en` with a fixed result (no request in the snapshots), and `narrow-de-keys-mode-try` with nothing cut.

**Kind / size:** feature, L. **Version:** minor.

---

## Batch B: Words, Style and AI providers

### WO-179 — Words is one list (UI structure, with a bug)

**Why** (`crowded-en-words.png`, both apps)
- A learned word is in the vocabulary and in "Learned" under Spelling, so two lists of the same kind fill the window.
- ✕ in the first list takes a learned word out of the vocabulary only. It stays under "Learned", and `learn()` then skips
  it, so it never works again though the page still shows it (`StylePage.swift:730`, `Settings.swift:809`,
  `AppSettings.cs:1401`).
- With 60 words you see six and a half, and nothing says that the add field also searches.

**Done looks like**
- **One Vocabulary card.** A learned word is an ordinary row with "learned Dec 10 · heard as “storybook one”" under its
  name; a replacement keeps "replaces “TypeList”". `WordList` (both cores) builds the rows, newest first, one per word.
- ✕ on any row does one thing: the word is gone from both places, and a learned one isn't learned again (today's
  `forget`), with Undo for all of it. A learned word that is missing from the vocabulary (the old bug) shows as a row with
  **Add back**, so nobody's list changes by itself.
- The field says **Add or find a word…**. While you type, the list shows what matches; Return adds; "No match. Return adds
  “…”" when there's none.
- From 12 words on, small segments over the list: **All · Learned · Replacements**, each with its count. The list may be
  up to twelve rows tall instead of about seven.
- The offer to always replace a misheard form stays on its row.
- "Use text around the cursor" and "Learn from my corrections" are the last two rows of the same card, under the list.
  The Spelling section goes. Import, Export and the count stay in the card's foot.
- In Chinese the section is called 词汇表, not "专有名词 / 词汇表".

**Must stay:** the stored settings and sync files as they are; import and export, with the misheard forms in the CSV; ⌘Z
and Ctrl+Z; landings on both switches, and on "Spelling" from an old link; a pasted list goes in at once.

**Acceptance:** shared `word-list-cases.json` (both lists, only one, a pair, different case, the old bug, the filters). A
test on each app that ✕ on a learned word clears both places and Undo restores both. `crowded-en-words` shows one list,
the switches and the beginning of Snippets in the window of 1600 × 1000.

**Kind / size:** UI structure and fix, L. **Version:** minor.

### WO-180 — Style's example is a finished sentence, and a snippet's fields have names (UI)

**Why** (`default-zh-style.png`, `words-snippets-zh.png`)
- "After" shows the dropped words struck through, so the finished sentence can't be read as one.
- A filled snippet editor is two grey boxes without labels, with a list of variables taller than the text it's for. Its
  Save is green on macOS and black on Windows.

**Done looks like**
- **Style:** on the *Before* line the words that go are struck in the tertiary colour. The *After* line is the finished
  sentence alone, in the primary colour, one size larger. With Off, the two lines are the same and nothing is struck. All
  four strengths stay visible as segments, and the card doesn't change its height between them.
- **Snippet editor:** the fields are labelled **When I say** and **Insert**, in the detail role over each field. Under
  Insert the variables are small chips ({date}, {time}, {weekday}, {clipboard}, {cursor}) on one or two lines; a click puts
  one at the caret, as today's list does, and the tooltip explains it. The full list, with formats and "{{", opens from
  "All variables".
- Under the chips, one live line shows what would be inserted now: "Today is 23 December 2026." {clipboard} shows as the
  word "clipboard" there and isn't read.
- Save has the same look on both apps: the sheet's prominent button. Import and Export have the same two arrows on both.

**Must stay:** every variable and custom formats; the strengths' lines and sentences; `CleanupDiff`; History's comparison
as it is.

**Acceptance:** `default-<lang>-style` and `words-snippets-<lang>` on both apps, with no cut text in four languages at the
narrow width. The preview line comes from the app's own `SnippetExpander` with a test that the clipboard isn't read. The
sample's accessibility label still says the whole sentence.

**Kind / size:** UI, M. **Version:** minor.

### WO-181 — AI providers asks two questions: which models, and which keys (UI structure)

**Why** (`default-zh-ai.png`, `crowded-en-ai.png`, `bottom-en-ai.png`)
- A missing key is said four times, and the place to paste it is below, cut off at the window's edge on Windows.
- Providers can be added in three places. The page has six sections. "Engine: Provider" explains nothing. Four unused
  providers warn in amber. The clean-up's strength is a row without a control.

**Done looks like**
- **The banner is where you paste.** "OpenRouter needs a key to work", with the field, **Paste** and "Get a key ↗" in it.
  A valid paste is checked as Test does, and the banner says "✓ Works" for a moment and goes. With two keys missing it has
  a line for each. The provider's own row then stays closed.
- **Four sections:** Speech to text, Clean-up, **Providers**, Spending. Providers lists the ones you use or set up, local
  ones and On-device included, and ends with one row, "**More providers** · Ollama · Groq · OpenAI · …", which opens the
  rest in place: "On this computer or your own server" first, then the cloud ones, with one search field over them. **Add
  provider** at the title opens and scrolls to that row, instead of a second menu.
- "Engine" becomes **Where it runs** (在哪里转写), with *Online* (在线服务商) and *On this Mac* / *On this PC* (这台 Mac / 这台电脑).
- "Clean up with AI" becomes **Strength** (整理强度) with its value and › as a control of normal size that lands on Style.
- "Add key" is amber only for a provider that something uses. For the others it's plain secondary text.
- For a provider with a fixed address, the address is one closed row, "Address: standard ›". For your own server it stays
  open.

**Must stay:** every option under More options, the backup's settings, prices, Remove with Undo, Test, keys never shown or
logged; the landing of every Fix button (the banner's field takes the focus); search for "Engine", "Base URL" and "Add a
provider"; the sidebar's dot and Home's list of what's missing.

**Acceptance:** `default-<lang>-ai` shows the key field, both models and the first provider without scrolling at 1180 × 760.
`bottom-en-ai` shows Providers and Spending together. `crowded-en-ai` has no amber on an unused provider.
`providers-removed-en`, `warning-<lang>-ai` updated on both apps. The layout check passes (one column).

**Kind / size:** UI structure, L. **Version:** minor.

---

## Batch C: the panel, onboarding, General and the Scratchpad

### WO-182 — The panel holds still, and its tiles say what they are (UI)

**Why** (`popover-*.png`)
- The panel shrinks when a recording starts: 673 to 649 on macOS, 724 to 697 on Windows, 762 to 735 to 719 in French on
  Windows. Every tile moves under the pointer.
- macOS shrinks the French hint to 80 % and still cuts it (`MenuPopover.swift:531`).
- The tiles run 1, 2, 2, 1, and actions and settings look alike.

**Done looks like**
- **The hold card has one height in every state**, the height it has at rest with today's figures. While you record and
  while it works, the figures' line stays, dimmed; only the live line changes. The panel's height is equal in all four
  pictures of a language.
- The hint is never scaled. It takes a second line when it needs one, on both apps, and breaks after "·".
- **Four actions two by two:** Ask, Edit selection, Translate, and Live preview in the same tiles as now. **Clean-up is a
  row across the panel with its four strengths as segments**, chosen with one click. In German and French the segments go
  under the title when they don't fit beside it.
- With no mode of your own, "Your modes · 0" is a quiet line, "New mode ›". With modes, the list stays as it is.
- Translate has one glyph everywhere: the one of Keys & modes on that app.

**Must stay:** Ask's click and "Set a key"; the switches; the warnings with Fix, the update row, the month's spend; WO-160's
mark and list limits; WO-175's measuring; Recent's three rows; keyboard and VoiceOver order.

**Acceptance:** `check_snapshots.py` compares the heights of `popover-<lang>`, `-recording` and `-processing` and fails on a
difference over 1. No text of the panel is scaled or cut in the four languages. A click on a strength changes the same
setting as Style's segments (a test on each app's binding).

**Kind / size:** UI, M. **Version:** minor.

### WO-183 — Onboarding promises what the app does, and every step has one frame (UI)

**Why** (`onboarding-zh-{1..4}.png`, `onboarding-fr-4.png`)
- Step 1 shows the Polished sample, which changes the meaning a little ("可以周五发布"). The app starts with Standard.
- Windows draws the whole spoken line grey, so the kept words look struck out.
- Step 3 without a key shows a key and a box that can't work. Its notice is grey on macOS and yellow on Windows.
- Step 4's cards end 12 to 16 from the window's edge, where the other steps keep 44, and its title is 60 lower.

**Done looks like**
- Step 1 uses the Standard sample. Kept words are in the primary colour, dropped ones tertiary and struck, on both.
- All four titles start at the same height, and every step keeps 44 at each side.
- **Step 4's gestures are three rows in one card**: the key at the left, its name and one line beside it. Long languages
  then need no wider frame, and the step no longer needs its own padding.
- **Step 3 without a key** puts the way out first: the same notice on both apps, in the place of the box, with **Add a
  key** and, where on-device recognition is ready to use, **Try on this Mac / PC**, which dictates once with on-device
  recognition and changes no setting. Without either, the main button is "Continue without trying".
- Step 3 shows a missing permission before the box, since nothing works without it.

**Must stay:** four steps, Skip and Set up later; the key saved where it is today; the hand-over to the modes in one line
(WO-108, WO-138); the strike animation, and none with Reduce Motion.

**Acceptance:** `onboarding-<lang>-{1..4}` on both apps: title tops equal within 2, content inside 44, nothing in
`squeezed.txt` or `trimmed.txt`. A new picture `onboarding-en-3-permission`. A test that a try on the device leaves the
engine setting as it was.

**Kind / size:** UI, M. **Version:** minor.

### WO-184 — General and Recording & text without the leftovers (UI)

**Why** (`default-zh-general.png`, `default-zh-recording.png`)
- The version and its updates are in two cards, and one row has a button and a switch.
- Two granted permissions hold the best place of the page.
- Windows: an empty line under "Other audio", and numbers 3 px above their unit in both number boxes.

**Done looks like**
- **Updates** starts with "**OpenTypeless 3.22.0** · Up to date, checked 14:32" and the one button that fits (Check now,
  Download…, Restart to update). "Check automatically" is a row of its own with its switch. What's new stays under them.
  **Diagnostics** keeps its row and buttons; its card loses the Version row.
- **Permissions** is one row while everything is allowed: "Permissions · ✓ All allowed ›", which opens the two rows. When
  one is missing, the card is open as today, with Grant….
- **Other audio** says only what the current choice does: nothing for Keep playing, "To 30% while you speak" for Lower,
  "Apps in the volume flyout" for Pause. The rest is behind its "?".
- Windows: the row is as tall as its text (the height is measured with the text's real width), and the number, its unit
  and the arrows share one centre line, within 1 px.

**Must stay:** the landings "Microphone permission", "Accessibility permission", "Version" and "Check for updates" (the
fold opens for the first two); Skip this version, Release notes and manual updates; the "quit unexpectedly" line; the
column balance check.

**Acceptance:** both pages in four languages on both apps, and `narrow-*`. A probe or a test holds the number box: number
and unit centres within 1 px. No row is taller than its text needs by more than its padding.

**Kind / size:** UI, M. **Version:** minor.

### WO-185 — Notes in the Scratchpad can be found (UI)

**Why** (`scratchpad-zh.png`)
- Nothing finds a note among many. "Earlier" holds yesterday's notes too, so each of them has to say it.
- Windows has New note over the note instead of over the list, and tighter lines than macOS.

**Done looks like**
- **A search field over the list** from eight notes on, or as soon as ⌘F / Ctrl+F is pressed. It matches the whole text,
  as History's does, ignoring case, accents and width; the matching line shows under the title. Esc clears it, then leaves
  it. ↓ goes into the list.
- Groups **Today, Yesterday, Previous 7 days, Earlier**, decided in `Scratchpad` (both cores, shared cases). Under
  Yesterday a note shows only its time.
- Windows: New note stands over the list with the same glyph as macOS (a pencil on a sheet), and the note's lines are as
  far apart as macOS' (about 1.5).
- Beside "Edited 23:57" the note says its length: "Edited 23:57 · 128 words" ("128 字" in Chinese, counted as Home counts
  words).

**Must stay:** ⌘N / Ctrl+N, Undo for a deleted note, a blank note dropped on leaving, dictation into a note, the note's file
format and sync.

**Acceptance:** cases in `scratchpad-cases.json` for the groups (midnight, a week, another time zone) and the search
(accents, full width, Chinese, a match on the third line). New picture `scratchpad-search-en` on both apps with twelve
notes. A list of 500 notes filters in under 16 ms in the core test of each app.

**Kind / size:** UI, M. **Version:** minor.
