# Round 29 work orders (WO-199 onward)

*From judge 21 (`../reviews/round-21-judge.md`, its issues 1 to 9 and its proposal), after 3.23.0. The first of two rounds that
go out in one version (3.24.0) with one CI run. Every order lands on macOS and Windows together.*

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

*The usual rules apply too: new strings in all seven languages (`python3 i18n/check.py`); `dotnet test
windows/tests/TypelessCore.Tests` and the `scripts/ci` unittests; Swift compiles first on CI and Windows' app is type-checked on
Linux; logic is decided in `TypelessCore` with shared cases in `testdata/`; a setting that moves is still found by search and
links; each batch writes `docs/evolution/reports/round-29{a,b,c}.md` and updates its own paragraphs of `docs/DESIGN.md`.*

| Batch | Orders | One line |
|---|---|---|
| **A** | WO-199, WO-200 | Your modes follow you to your other computers, and a star is a click away |
| **B** | WO-201, WO-202 | Every mode's page shows what you say and what you get |
| **C** | WO-203, WO-204 | Examples keep your sign-off, and the small things judge 21 found |

**Files by batch:**
- **A:** `SyncFolder.*`, `FolderSync.*`, `KeptVersions*`, `GeneralPage.*`, `Settings.swift` / `AppSettings.cs`, the Words half of
  both `StylePage`s, `WordList.*`, `testdata/sync-cases.json`.
- **B:** `ModePage.swift` / `ModePages.cs`, both `ShortcutPage`s, `DictateStrength.cs`, `Hotkey.swift` and its twin, `UiLines.*`,
  `CustomModes.*` (the starters), `ModeList.*`, both `ModeEditor`s (only to place the sample and Duplicate).
- **C:** `ModeExamples.*`, both `ModeExamplesSection`s, both `ModelsPage`s, `ProvidersPage.*`, both `AboutMeCard`s,
  `MissingKeysBanner.*`, both `ModelPicker`s, `ModelChoices.*`, `UsageFormat.*`, `MenuPopover.swift` / `PopoverWindow.cs`,
  `KeptVersionsDialog.cs` (its buttons only), `scripts/ci/test_design_tokens.py`, one line in each `ModeEditor` ("Add your name").
- **Shared, with a rule:** `i18n/strings.json` by key, never reordered; both `UISnapshots` and the picture lists, each batch its
  own pictures, with the new counts in the report.

## Batch A

### WO-199: Your modes are on your other computers too

Vocabulary, snippets, app settings, About me and stars go through the sync folder. The modes don't, nor their examples, so an
app's mode arrives on the second computer as "deleted".

- A collection `modes`: one entry a mode, found by its ID, with name, instruction, examples, context, its model and that model's
  provider, on or off, and its place in the order. **Its key stays on each computer** (the keyboards differ), and so does what
  the platform doesn't have. A mode that arrives has no key and is on or off as it was.
- Two computers that each made modes: both keep theirs, up to the limit of modes; what's over it stays in the file and out of
  the app, as with the vocabulary, and General says so in the way it does for words. The starters made on both computers
  ("Email reply" twice, the same instruction) become one: decide how by reading how IDs are made, and hold it in cases.
- An edit on two computers: the newer wins, the other is kept as "Older versions kept" keeps it, with the mode's name.
- An older app leaves a collection it doesn't know as it is. A deleted mode is a tombstone; a profile that points at it runs the
  clean-up, as today.
- General's line says all that's shared: "Shares your words, snippets, modes, app settings and Style page with your other
  computers. No keys.", the whole list behind its "?".
- Shared cases: join, rename, reorder, delete, an edit on both, an older app, the limit, a profile with a mode, every field
  coming back whole (as `aProfileComesBackWhole` does for profiles, with reflection, so the next field can't be forgotten).
- A mode's instruction and examples are never logged; what the sync logs stays counts.

### WO-200: A star is a click away

"Always get this right" is only in a right-click menu, macOS' keyboard can't reach it, and starred words stand 24 px further
right than the others.

- Every row of the vocabulary starts with a star of one width: filled for a starred word, an outline under the pointer and with
  the keyboard's focus, nothing visible otherwise. All words stand on one edge.
- It's a toggle for pointer, keyboard and screen reader ("Always get “Kubernetes” right", on or off). At 20 it's off with the
  reason in its tooltip. The menu's entry stays.
- A word being starred moves to the top as today, without the list jumping under the pointer: say how in the report.
- The 1,000 words' budget holds. Pictures: `crowded-*-words` (their stars and one outline drawn as focused).

## Batch B

### WO-201: What you say, what you get (the bold one)

Dictate's page shows what it does with a sentence. Ask, Edit selection and Translate have two short cards over 400 px of
nothing, and Ask says one sentence twice.

- **One component on all five kinds of page,** at the same place at the top of "What it does": **What you say** over **What you
  get**, two quiet lines of text with a small arrow or a hairline between, at most 140 high, the difference visible (a struck
  filler, a translation, an answer). It's the page's face: spend care on type, spacing and both themes.
  - Dictate: its Before and After, following the strength chosen, as now.
  - Ask: a question and its answer. Edit selection: a selection, what's said, the result. Translate: a sentence in the
    interface's language and the same in the language it translates into (for the sample languages we have; else English).
  - A mode of your own: its first complete example; without one, its last trial while the page is open; without either, for a
    starter its own line of sample, and for a blank mode nothing.
- **How it's used** is one line, said once. The rest of today's help goes behind the "?" beside the heading, all of it.
- "How it runs" gets the clean-up model with "AI providers ›" where that model answers (Ask, Edit selection, Translate), as
  Dictate's page has it.
- The samples are fixed strings in all seven languages, made up, no real names or brands beyond those used already.
- Pictures: `keys-ask/edit/translate/dictate-en`, `keys-dictate-de`, `narrow-de-keys-dictate`, and a new
  `narrow-de-keys-ask`. No sentence twice on a page, nothing cut.

### WO-202: The chooser says what each example gives

- Each starter gets a line of its own, at most 40 characters in English and one line in all seven languages at the chooser's
  width: "Greeting, short paragraphs, sign-off". It replaces the cut instruction in the chooser and in the rows under New mode.
- **Duplicate** in a mode's menu (and in VoiceOver's and Narrator's actions): a copy after it, "Email reply 2", everything but the
  key, which would clash. Off at the limit with the reason.
- The "Meeting notes" starter separates what was decided from what was only discussed (as Wispr Flow's notes do). Modes made
  from it before stay as they are.
- Cases for the copy's name and its place. Pictures: `keys-new-mode-en`, `default-fr-keys`.

## Batch C

### WO-203: Examples keep your greeting and your sign-off

The rule sent with the examples says never to put their names into the result. An example that ends "Best, Sam" is there to teach
just that.

- The rule adds: how the speaker greets and signs off, their own name included, is part of the form and stays; every other name,
  fact and number in an example still never goes into a result. One text on both apps, held by the shared cases. **Without
  examples the request stays byte for byte today's.**
- An example with one field filled says under it, quietly, that it isn't used until the other is.
- While About me is empty, "About me ›" on a mode's page says "Add your name ›", with the reason in its tooltip: a sign-off
  needs it.

### WO-204: The small list

- **macOS draws a field's example as dark as something typed** (9.7:1 against 5.3:1 beside it): every `prompt:` is in the
  secondary colour, and `test_design_tokens.py` finds one that isn't. About me's fields start their text on one line.
- Prices have two decimals from ten cents up: "$1.50", as `ModelChoices` promises (and wherever `UsageFormat.rate` is drawn;
  say where).
- The model picker keeps its scroll position when a price arrives (Windows, `Filter`).
- Windows' trial sample has its cost, as macOS'. "Older versions kept" draws its buttons as wide as their text.
- The panel: "Right Alt + Shift → English" on one line on Windows, in all seven languages (shorten what's shown, the whole in the
  tooltip). See whether the panel's height with three modes (693 and 744) can lose 40 without losing a row; say how, or why not.
- *Also from reading:* anything else you find in your files that is plainly wrong. Fix it and say so.
