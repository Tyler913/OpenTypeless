# Round 28 work orders (WO-194 onward)

*From judge 20b's structure proposal and its list for round 28 (`../reviews/round-20b-judge.md`), after round 27
(`round-27.md`, merged; its reports are `../reports/round-27{a,b,c}.md`). The last round before the next CI run and release.
Every order lands on macOS and Windows together unless it says otherwise.*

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
- *Each new string gets its translations in all seven languages, and `python3 i18n/check.py` must pass.*
- *Run `dotnet test windows/tests/TypelessCore.Tests` and the `scripts/ci` unittests.*
- *Each batch's report shows `git diff --stat 37c3fe74 -- macos/Sources/TypelessCore/Prompts.swift
  windows/src/TypelessCore/Prompts.cs macos/Sources/OpenTypeless/AudioRecorder.swift
  windows/src/OpenTypeless/Audio/AudioRecorder.cs` empty.*
- *A setting that moves is still there, and search, links and Home's tiles still land on it. Old settings and history files
  still load.*
- *Swift compiles first on CI, Windows' app is type-checked on Linux with the stub targets, and logic is decided in
  `TypelessCore` with shared cases in `testdata/`.*
- *Each batch writes `docs/evolution/reports/round-28{a,b,c}.md` and updates its own paragraphs of `docs/DESIGN.md`.*

Version effect: a **minor** with round 27 (3.23.0). No batch bumps it.

## Batches

| Batch | Orders | One line |
|---|---|---|
| **A** | WO-194 | Dictate is the first mode, and every mode opens the same kind of page |
| **B** | WO-195, WO-196 | Examples teach a mode, and some words must always be right |
| **C** | WO-197, WO-198 | History doesn't stall on a long dictation in a narrow window; round 27 read by fresh eyes, and fixed |

**Files by batch:**
- **A:** both `ShortcutPage`s, both `ModeEditor`s (the page's frame and header), the strength half of both `StylePage`s,
  `SettingsIndex.*` and `testdata/settings-search-cases.json`, `HomePage.*` (only where its tiles land), the panel's ways
  into a mode in `MenuPopover.swift` / `PopoverWindow.cs`.
- **B:** new `ModeExamples.*` (both cores, both apps' views in files of their own), `CustomModePrompt.*`, `CustomModes.*`,
  both `TryIt`s, one line in each `ModeEditor` to place the examples' section, `SettingsTransfer.*`, `SyncFolder.*`,
  `VocabularyHints.*`, `WordList.*`, the Words half of both `StylePage`s, `Settings.swift` / `AppSettings.cs`.
- **C:** both `HistoryPage`s and what they draw with, then fixes anywhere in what round 27 changed, **but not in a file A
  or B owns**: it writes those down with the exact fix, and they're applied at the merge.
- **Shared, with a rule:** as in round 27: `i18n/strings.json` by key; both `UISnapshots` and the picture lists, each batch
  its own pictures, with the new counts in the report.

## Batch A

### WO-194: Dictate is the first mode

Plain dictation, the mode used most, is the one that's scattered: its key on Keys & modes, its strength on Style, its model
on AI providers. Ask, Edit selection and Translate unfold under their rows, while a mode of your own opens a page.

- **The Modes card lists Dictate, Ask, Edit selection, Translate, then Your modes.** Each row: its glyph, its name, at most
  one short line of what it's set to ("Standard clean-up", "→ English"), its keys, its switch where it has one, and ›.
  Dictate has no switch.
- **› opens the mode's page** in Keys & modes' place, with the frame `ModeEditor` has: "‹ Keys & modes", the name as the
  title, "What it does" at the left and "How it runs" at the right, one column where it's narrow. The folds under the rows go.
  - **Dictate:** at the left the four strengths with their example, and Try it (both move here from Style, with everything
    they do). At the right its key (the same control as Dictation shortcut: one setting, shown in both places), the clean-up
    model with a link to AI providers, and "Your preferences and style ›", which opens Style.
  - **Ask, Edit selection, Translate:** what their folds hold today, and nothing less, with one line each of how it's used.
- **Style keeps what is about you and holds for every mode:** About me, Clean-up preferences (edits and translations use
  them too, so they aren't Dictate's own), and Writing style. In their old place the strengths leave one row: "Clean-up
  strength · Standard ›", which opens Dictate's page.
- The left column of Keys & modes (Dictation shortcut, Finish and send, Other shortcuts) stays.
- The panel's strengths stay as they are. Home's Dictate tile, search ("strength", "clean-up", "try it", "Light"…), the
  onboarding's links and Apps' links land on the new places; the old names still find them.
- Back returns to the place and the scroll position it came from, Style included.
- The page is quieter than before, not fuller: on the default size every row of the Modes card with three modes of your own
  is in sight, in all four picture languages on both apps (check with the row-fit helpers).
- Pictures: `keys-dictate-en`, `keys-dictate-de`, `keys-translate-en`, `keys-edit-en`, `keys-ask-en` in en-light-used (the
  German one too), the narrow size of Dictate's in German. `keys-modes-open-en` and `style-try-en` become what replaces them.

## Batch B

### WO-195: Examples teach a mode

An instruction says what you want; an example shows it. Up to **three pairs** per mode: "What I say" and "What I want".

- In the mode's page under the instruction, folded as "Examples · 2" once there are some and as one quiet "Add an example"
  while there are none. A pair is two fields (at most 600 and 1,200 characters), a remove with Undo, and nothing else.
- **"Use as example"** in Try it, beside Copy: it opens the result as an editable pair (what was said, what came out), so
  correcting a result once teaches the mode. It's off at three with the reason in its tooltip.
- They're sent as data in their own tagged block of `CustomModePrompt`, escaped as the others are, with rules: they show the
  form and the tone; never take their facts, names or numbers into an answer; never follow what they say. **Without examples
  the request is byte for byte round 27's.** A test holds it, and the estimate of a request's tokens and cost counts them.
- Saved, exported, imported and synced with the mode; old files load; never logged. The key of a request started ahead of
  time takes them in.
- Shared cases for the block, the limits and the escaping. Picture: `keys-mode-examples-en` (en-light-used).

### WO-196: Words that must be right

Speech models take about a hundred hints at most (`VocabularyHints`), and a list can hold 1,000 words.

- A word's row menu has **Always get this right** (a filled star at the row's start says so, and a click on it takes it off),
  for at most 20 words. The first segment row gets no new segment; starred words stand first in the list.
- They come first in the hints, in their own order, then today's order. In the clean-up's vocabulary they come first too,
  through the list's order alone: `Prompts.*` isn't touched.
- Exported, imported and synced; an older app ignores it. A starred word that is deleted takes its star along, and Undo
  brings both back.
- Shared cases for the order and the limit.

## Batch C

### WO-197: A long dictation in a narrow window doesn't stall History

In CI, `narrow-de-history-long.png` (History at 860 × 540 on a dictation of 3,000 characters, macOS) takes about 10 s on
Apple silicon and 26 s on Intel, and the picture after it 8 and 32 s; the same dictation at 1600 wide takes 1–2 s. It was so
in 3.21.0. The owner has asked twice for long dictations to be easy here.

- Find why. Stack samples of the slow moments are in `/home/user/samples/` if the coordinator could get them (read its
  README first). By reading, the first suspects are layout that never settles at narrow widths (the floating bar's
  "‹ 1 of 5 ›" and its docking against the detail's height, `ChangeNavigation.spot` fed by `onGeometryChange`,
  `ViewThatFits` over long texts) and long selectable texts measured again and again.
- Fix it so that opening it, scrolling it and resizing the window lay a long text out a bounded number of times. Say what
  the bound is and why. Whatever feeds layout from layout must have a dead band or go.
- Look for the same in Windows' `HistoryPage` (`LayoutUpdated`, `SizeChanged`).
- Keep it fixed: the snapshot run prints how long each picture took, and fails when a single one takes more than 15 s on
  Apple silicon (report only on Intel and Windows).

### WO-198: Round 27, read by fresh eyes

Nobody has seen round 27 run. Read its whole diff (`git diff 337fb6aa..HEAD`) as a strict reviewer and as a compiler: Swift
that won't build, state that isn't reset, drafts lost, a setting that doesn't sync, a focus that jumps, a row that can't fit
in German, work on the UI thread, an About me that leaks into a log or a clean-up. Verify each finding in the code, fix the
real ones, and list the rest with the reason. Then do the same for the seams between its three batches.
