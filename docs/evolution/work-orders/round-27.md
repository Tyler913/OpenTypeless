# Round 27 work orders (WO-186 onward)

*From judge 20b's review of 3.22.0's pictures and code (`../reviews/round-20b-judge.md`: macOS 9.38, Windows 9.20). Round
28 follows before CI runs, so a later round builds on this one. Every order lands on macOS and Windows together unless it
says otherwise.*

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
- *Each batch writes `docs/evolution/reports/round-27{a,b,c}.md` and updates its own paragraphs of `docs/DESIGN.md`.*

Version effect: a **minor**. No batch bumps it.

## Batches

| Batch | Orders | One line |
|---|---|---|
| **A** | WO-186, WO-187 | Modes know who is speaking, and Try it shows a result you can judge |
| **B** | WO-188, WO-189, WO-190 | New mode offers the examples, the model picker helps you choose, long word lists stay quick |
| **C** | WO-191, WO-192, WO-193 | Windows' drawing flaws, readable quiet text, the small list |

**Files by batch:**
- **A:** `CustomModePrompt.*`, `CustomModes.*`, `AskCommand.*`, both `SessionController`s, `Settings.swift` /
  `AppSettings.cs` (About me only), `SettingsTransfer.*` (About me only), the Style half of both `StylePage`s, both
  `TryIt`s, both `ModeEditor`s, new `AboutMe.*` (both cores) with `testdata/about-me-cases.json`.
- **B:** both `ShortcutPage`s, both `ModelPicker`s, `ModelsPage.*` (only where the picker's data comes from), the Words
  half of both `StylePage`s, `WordList.*`, the bounded list in both `DesignSystem`s, `Settings.swift:815` (a learned word
  corrected again) and its twin.
- **C:** everything else it needs: `HistoryPage.*`, `HudWindow.cs`, `SettingsWindow.*`, `HomePage.*`, `MenuPopover.swift` /
  `PopoverWindow.cs`, `AppsPage.*`, `AIProvidersPage.*`, `Onboarding.swift` / `OnboardingWindow.cs`, `i18n/check.py`,
  colours in both `DesignSystem`s, `scripts/ci/*`.
- **Shared, with a rule:** `i18n/strings.json`: add by key, never reorder. `SettingsIndex.*` and
  `testdata/settings-search-cases.json`: only your own pages' entries. Both `UISnapshots` and the picture lists: add yours
  beside the page's others, and state the new counts in the report. `ModeEditor`'s model row belongs to A, but B may change
  what the picker shows. C doesn't touch a file of A's or B's: it lists what it found there in its report.

## Batch A

### WO-186: About me

A mode never gets the speaker's name, yet our own "Email reply" example asks for a sign-off, so the likely result is a
missing, bracketed or invented name (`SessionController.swift:1901-1933`, `CustomModePrompt`'s rules).

- Style gets a card "About me": **Name**, **How you sign off** (one or two lines, such as "Best,\nSam") and **What you do**
  (one line). Each is optional. A caption says where it's used: "Your modes and Ask use this. Clean-up doesn't."
- Limits: 80, 160 and 240 characters, decided in the new `AboutMe` type in both cores, which also trims, drops control
  characters and builds the block.
- It goes to a mode's request and to Ask as data, in its own tagged block with the same escaping as the other blocks, with
  a line of rules: use it only where the instruction or the request calls for it; never add facts that aren't in it or in
  what was said; without a name, leave the name out and never write a placeholder.
- **With About me empty the request is byte for byte today's**, except that the placeholder rule may be added to a mode's
  own prompt if you judge it helps (say so in the report). A test holds it.
- It's part of settings export, import and folder sync, as the clean-up preferences are. It's never logged.
- Try it uses it as a real run does. The speculative (ahead-of-time) key takes it in, so a change isn't answered with an
  old result.
- Search finds it by "name", "signature", "sign off" and their translations. The mode editor's Instruction has a small, quiet
  link "About me ›" beside it.
- Shared cases: empty, name only, all three, too long, control characters, tag characters in a value.

### WO-187: Try it shows a result you can judge

`keys-mode-try-en.png`: the result stands 4–8 px under the button without a box, a Copy or what was said.

- The result sits in a quiet box like History's, `Space.M` under the button, selectable, with Copy at its top right and
  one line under it: the model, the time and the cost where it's known. A long result is bounded to about 12 lines and
  scrolls. The same on Style.
- "What changed" (Style only, where the result is a clean-up) shows the same marks as History, folded, using the existing
  bounded comparison. A mode's result is a rewrite, so it doesn't get one.
- Trying again keeps the last result dimmed until the new one comes, so the page doesn't jump.
- The mode editor's page has a title: the mode's name beside "‹ Keys & modes", following the Name field as it's typed
  ("New mode" while it's empty).
- Pictures: the existing `keys-mode-try-en` and `style-try-en`.

## Batch B

### WO-188: New mode offers the examples

- With no mode of your own, the page shows the examples as it does today.
- With at least one, the example tiles leave the page. **New mode** opens a small chooser on the row (macOS a popover,
  Windows a flyout): "Blank mode", then the six examples with a line each; one whose name you already use says "Added".
- **Nothing is made until you pick**, and picking opens the editor. A blank mode that's left without a name and an
  instruction isn't kept.
- Your modes can be reordered: Move up and Move down in the row's context menu, a drag where the platform's list gives it
  cheaply, and an accessible action. The order is the array's, so the panel, Apps and History's menu follow it. With
  settings sync, the order travels as the array does today.
- Ask's "Not set" menu stands about 70 px left of the other rows' ends. Its control ends where theirs do.
- Picture: `keys-new-mode-en.png` (en-light-used), the chooser open.

### WO-189: A model picker that helps you choose

`keys-mode-model-picker-en.png`: bare IDs only.

- Each row: the short name in the row's font, the maker's logo if we have it (`ModelLogo`), the ID in the tooltip and to
  VoiceOver / Narrator, and at the end the price in and out per million tokens where the provider's list gives it (the
  same source and format as AI providers' clean-up row). No price: nothing, not a zero.
- Sections: "Same as clean-up" (today's), **Used lately** (the last three models a mode or the clean-up used with this
  provider, from what the app already stores), then the rest. Search goes over all of them.
- The rows stay lazy, and opening the picker does no work on the UI thread beyond drawing.

### WO-190: Word lists that stay quick, and one count

- Windows' `BoundedList.Add` applies the bounds for every row it gets, so N words cost N²/2. Give it a batch add that
  applies once, and make a removal take out one row. `DrawTerms` only builds what's shown.
- Build rows only for what can be seen in both apps once there are more than about 60 (macOS `LazyVStack`, Windows an
  `ItemsRepeater` or pages of rows as you scroll). Keyboard, VoiceOver / Narrator, the fade and the scroll memory stay.
- The limit is 1,000 words: measure the core's part (filter, sort, kinds) with a budget test in `PerformanceTests` on both
  sides, and state by reading what the view does per keystroke in the find field.
- One count: the segment and the line under the list agree ("60 terms · 1 not in use" or the same number in both).
- A learned word that was removed from the list by an app-side cleanup and is corrected again comes back
  (`Settings.swift:815-817`). **One you removed yourself stays forgotten** until you type it: WO-179's promise.

## Batch C

### WO-191: Windows draws four things wrong

- History: a long text is cut through the middle of a line above the docked bar (`narrow-de-history-long.png`): keep the
  24 px fade there.
- The capsule's ring starts at 9 o'clock (`HudWindow.cs`, `ProgressArc`): it starts at 12, as macOS'. **Check in the
  pictures first** (`hud-finishing.png` on both). `hud-working` and `hud-finishing` may change on Windows, nothing else in
  them.
- Text in a horizontal StackPanel is clipped instead of trimmed: `HistoryPage.cs`, `FileName`; `SettingsWindow.xaml.cs`,
  `StatusChip`. Use an Auto and a star column. Look through `UI/` for any other. A test in `scripts/ci` that finds a
  `TextTrimming` text added to a horizontal StackPanel is welcome if it's reliable.
- The missing-key notice's yellow is the panel's warning yellow in both places.
- History's "Changes / Raw transcript" uses segments, as macOS and the rest of the app do.

### WO-192: Quiet text you can read

- Text that says something uses the secondary colour, not the tertiary one: Home Recent's time and length, the panel's
  "Click to copy", History's caption, an app's ID, the sidebar's "Dictation". Both apps; look for the rest.
- Tertiary stays for decoration and placeholders. Informative text has at least 4.5:1 on its own ground, in light and
  dark. A test computes it from the tokens' values.

### WO-193: The small list

- One column for the chevrons and controls at a card's right edge, on both apps (Windows x 1029 against 1038, macOS 1052
  against 1054–1056).
- French: one apostrophe (’) everywhere, and `i18n/check.py` holds it. Texts compared or sent as data keep theirs.
- Onboarding: Skip's left and Continue's right margin are the same. On the try step without a key there's one way on, not
  two buttons that do the same.
- Windows' narrow French Home: "Ouvrir le bloc-notes" lines up with the text beside it.
- macOS at its smallest height: every page of the sidebar is in sight at 540 high, with a slightly tighter row there
  only. If that can't be done without touching the normal height, say why.
- The panel: Recent, its most used part, comes right under the status; then the modes, clean-up strength and the rest.
  With more than three modes of your own it shows three and "All modes ›". Both apps, one height in every state as WO-182
  has it.

## What round 28 holds

Dictate as the first mode with the same editor as the others, examples per mode (fed from Try it), and words that must be
right first in the hints. `ModeEditor` and `ShortcutPage` grow there, so keep this round's parts small and separable.
