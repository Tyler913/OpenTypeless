# Round 25 work orders (WO-165 onward)

*Judge 19b, 2026-12-23, from `../reviews/round-19b-judge.md` (3.21.0's pictures and code: macOS 9.27, Windows 9.13).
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
- *Each new string gets its translations, and `python3 i18n/check.py` must pass.*
- *Run `dotnet test windows/tests/TypelessCore.Tests` and the `scripts/ci` unittests.*
- *Each batch's report shows `git diff --stat bdcef674 -- macos/Sources/TypelessCore/Prompts.swift
  windows/src/TypelessCore/Prompts.cs macos/Sources/OpenTypeless/AudioRecorder.swift
  windows/src/OpenTypeless/Audio/AudioRecorder.cs` empty.*
- *A setting that moves is still there, and its old place in search, links and Home's tiles still lands on it. Old
  settings and history files still load.*
- *Nothing here needs a local Swift or WinUI build. Swift compiles first on CI, Windows' app is type-checked on Linux
  with the stub targets (`-t:Compile`), and logic is decided in `TypelessCore` with shared cases in `testdata/`.*
- *Each batch writes its report as `docs/evolution/reports/round-25{a,b,c}.md`, with the acceptance values and what
  wasn't done.*

Version effect (owner's rule): a small fix is a **patch**, a new feature or a UI fix is a **minor**, and a whole-UI or
logic overhaul is a **major**. **Round 25 is 3.22.0, a minor.** The release merge sets `macos/scripts/build-app.sh` and
`windows/Directory.Build.props`. No batch bumps the version.

Still parked: **WO-102** (the Ask and follow-up eval; it needs the owner's key), WO-77 and WO-87 (both behind an eval).

## Batches

| Batch | Release alone | Orders | Kind | One line |
|---|---|---|---|---|
| **A** | patch | WO-165 (**must**), WO-166, WO-167, WO-168 | fix / docs | Modes in the session: the model you chose answers, belongs to its provider, a redo can be stopped, and the messages and docs are right |
| **B** | minor | WO-169, WO-170, WO-171, WO-172 | **UI structure** | Keys & modes is one clear page, a mode has its own editor with a searchable model, and Home's Activity fills its card |
| **C** | minor | WO-173, WO-174, WO-175, WO-176 | UI structure / fix / CI | Apps' short fold, History's comparison first, Windows' panel as tall as its content, and a gate that sees all of it |

WO-165 is small. If 3.21.0 isn't tagged yet, take it first, on its own.

**Files by batch:**
- **A:** both `SessionController`s and `SessionController.Automation.cs`; `Settings.swift` (`selectPolishProvider`,
  loading), `Services/AppSettings.cs`; `CustomModes.*`, `HedgedPolish.*`, `DictationSession.*` (both cores); the key tap's
  "keep this Esc" check; `testdata/custom-mode-cases.json`, `session-cases.json`, `settings-transfer-cases.json`;
  `CustomModeTests`, `CustomModeRunTests`, `HedgedPolishTests`, `ProfileModeRunTests`, `DictationSessionTests`; the
  READMEs, `docs/FAQ.md`, `docs/DESIGN.md`.
- **B:** both `ShortcutPage`s; new `ModeEditor.swift` / `UI/Pages/ModeEditor.cs`; both `ModelsPage`s and new
  `ModelPicker.swift` / `UI/ModelPicker.cs`; both `GeneralPage`s (Recording & text › While recording); both `HomePage`s;
  `Components.swift` / `Components.cs` (`HomeMode`'s landings); `RowFit.*`, `SettingsIndex.*`, `SettingsPages.*`; new
  `ModeApps.*` (both cores); `testdata/row-fit-cases.json`, `settings-page-cases.json`, `settings-search-cases.json`, new
  `mode-apps-cases.json`, and their tests.
- **C:** both `AppsPage`s, both `HistoryPage`s, `PopoverWindow.cs`, `scripts/ci/*`, `macos.yml`, `macos/scripts/perf.sh`,
  `macos/PerfBench`, `PerformanceTests.cs`, `FitProbe.swift`, `TrimAudit.cs`.
- **Shared, with a rule:**
  - `i18n/strings.json`: add by key, never reorder, merge by key. Regenerate the built translation files at the merge.
  - Both `UISnapshots` and the picture list in `check_snapshots.py` / `test_checks.py`: B adds its mode editor and model
    picker pictures in the custom-mode block, C adds its Apps picture in the Apps block and changes how `default-<lang>-history` opens. C owns every other line of
    `scripts/ci`.

**Notes for the merge:**
- A adds `CustomMode.modelProvider` with a default, so B's code builds without it. B's editor needs one line from A:
  `CustomModes.model(of:provider:)` (WO-166). B writes the editor's row against a local helper of the same name and
  shape, and the merge deletes the helper.
- The picture name `keys-custom-mode-context-en.png` stays. B redraws it (the new editor), and C's gate finds its two
  rows by their text, so nobody has to agree on positions.

---

## Batch A: modes in the session

### WO-165 — A mode's own model answers; the backup is for a failure (fix, MUST-FIX)

**Why** (`../reviews/round-19b-judge.md`, issue 1)
- `CustomModes.run` (`CustomModes.swift:396-403` and its C# twin) calls `HedgedPolish.run` without a `hedgeDelay`. The
  default is 0.55 s (`HedgedPolish.swift:47`, `HedgedPolish.cs:43`), a number measured for flash-lite.
- The backup is on by default and keeps its own fast model (`CustomModes.routes`). So a larger or reasoning model chosen
  for a mode is raced after 0.55 s, normally loses, and is billed.
- A long file starts slowly in any mode, so its request is raced too, and WO-158's deadline rarely counts.

**Done looks like**
- `HedgedPolish.run` can start the backup in two ways: after a delay (today's), or **only when the primary fails** (an
  error, or its first-token deadline). Name it as you like. The clean-up's own calls don't change.
- **A mode whose own model applies** (`CustomModes.model(of:provider:)`, WO-166) uses the second way. Its first-token
  deadline is at least 20 s (`max(20, today's value)`), because the person chose a model that may think first.
- **Every other mode** keeps the race, with a delay that grows with the prompt:
  `min(5, 0.55 + max(0, tokenEstimate − 1,000) / 4,000)` seconds. Under 1,000 tokens it's 0.55, exactly as today. The
  4,000 is my estimate and not a measurement, so keep it as one named constant with that said in its comment.
- **When the backup answers for a mode with its own model, the person learns it.** A notice after the text is in says
  "“Meeting notes” ran on the backup model: its own didn't answer". Show it once per mode for each launch, so an outage
  doesn't nag. History's "Clean-up model" shows the model that answered, as today.
- The retry (`maxAttempts: 2`) stays. A request ahead of time (WO-144) uses the same routes and the same rule, so release
  can still adopt it. At most 3 of them, as today.

**Must stay:** the clean-up's hedge and its numbers, `race-billing-cases.json`, WO-148's and WO-155's rules, and the
session log without any instruction or text.

**Acceptance** (fake server, both apps)
- A mode with its own model whose first token comes after 2 s: its answer is used, and **the backup gets 0 requests**.
- The same with a 500, with a 404 (an unknown model) and with a deadline missed (use a short deadline in the test): the
  backup answers, and the primary's usage is counted once.
- A mode without its own model, a short transcript and a primary that takes 2 s: the backup starts at 0.55 s, as today.
- `custom-mode-cases.json` gets `hedgeDelay` cases at 0, 1,000, 3,000 and 24,000 tokens: 0.55, 0.55, 1.05 and 5.
- `CustomModeRunTests` and `HedgedPolishTests` cover it. If Windows has no `HedgedPolishTests`, put the cases in
  `CustomModeRunTests`.

**Kind / size** fix · M. **Version** patch.

### WO-166 — A mode's model belongs to its provider (fix)

**Why** (issue 5)
- `selectPolishProvider` (`Settings.swift:594-599`) changes the clean-up's provider and leaves `mode.model`. The mode then
  asks the new provider for the old one's model ID, fails, and falls back, on every dictation. Nothing says why.
- The settings file carries the ID to another computer, which may use another provider.

**Done looks like**
- `CustomMode.modelProvider: String?`, written when a model is chosen and only then. `CustomModes.model(of:provider:)`
  gives the mode's model when its provider is the clean-up's, and otherwise nil. Every place that reads `mode.model` to
  send a request uses it.
- When the provider differs, the mode runs on the clean-up's model. Its choice is kept, so switching back brings it back.
- A mode saved by 3.21.0 has a model and no provider. On the first load it gets the provider the clean-up has then. An
  imported or synced file without the field is treated in the same way.
- The editor says it (B draws it, WO-171): "claude-… is OpenRouter's. Clean-up uses Anthropic now, so this mode uses the
  clean-up's model."

**Must stay:** old settings files load on both apps, and a mode with no model writes no new field. An unknown provider ID
in a file is kept as it is and never crashes.

**Acceptance**
- `custom-mode-cases.json`: same provider, another one, none stored, an unknown one. Both apps.
- `settings-transfer-cases.json`: a 3.21.0 file round-trips, and a mode without a model is byte for byte as before.
- A test through `ProfileModeRunTests`: after a provider switch, the request carries the clean-up's model and nothing
  fails.

**Kind / size** fix · S. **Version** patch.

### WO-167 — A redo can be stopped (fix)

**Why** (issue 3)
- A redo at idle shows the working capsule with ✕ and ■ (`HUD.swift:652-670`). Both do nothing: `escapePressed` ends in
  `DictationSession.escape`, which in `.idle` only drops a waiting paste (`DictationSession.swift:253-256`,
  `DictationSession.cs:365-370`).
- The redo's task has no handle (`SessionController.swift:2909`), and Windows passes `CancellationToken.None`
  (`SessionController.Automation.cs:236-240`). A mode on a long file can take up to 300 s. During that time no other redo
  and no "Use this version" works.

**Done looks like**
- The redo's task is kept (macOS), and it gets a `CancellationTokenSource`, disposed after use (Windows).
- While a redo's capsule shows at idle, ✕, ■ and Esc stop it. The key tap keeps that one Esc from the app in front, as it
  does for the Ask card (WO-80). When no redo's capsule shows, Esc goes through, as today.
- Stopped: the entry is unchanged, nothing is copied, the capsule goes at once, and `redoing` is false right away. What
  the stopped request may have cost is counted, with the estimate a cancelled race already uses.
- A dictation started during a redo takes the capsule, as today. Esc then belongs to the dictation, and the redo goes on.
- An answer that arrives after the stop is dropped. It never changes the entry or the clipboard.

**Must stay:** the `hud-*` pictures, Esc in every other state (`session-cases.json`), and a redo of a clean-up that ends
before anyone can react.

**Acceptance**
- Shared cases: Esc at idle with a redo's capsule (stops it, key kept), without one (goes through), with an Ask card over
  it (the card closes first), and during a recording (the dictation's).
- A test with a fake server that never answers: stop, then a second redo starts at once and ends well. On both apps.
- The report names file and line of every way into the stop: ✕, ■ and Esc.

**Kind / size** fix · M. **Version** patch.

### WO-168 — The messages, the README and the FAQ say the right thing (fix, docs)

**Why** (issues 7 and 11)
- "Links can't start dictation — turn it on in Settings → Keys & modes" and "Links are off — turn them on in Settings →
  Keys & modes" (`SessionController.swift:3084-3085`, `SessionController.Automation.cs:389-390`). Links has been in
  **General** since WO-105.
- "took too long to start answering … choose a faster clean-up model" is shown for every timeout: also when the answer
  stalled halfway, and when the mode has its own model.
- The README has no Ask, no modes of your own, no modes per app, no redo, no subtitles, no sync folder and no links.
  `docs/FAQ.md` names "the Shortcut page", "the Models page" and "General → Updates", and a log of 2 MB.
  `docs/DESIGN.md:334` describes an older Home.

**Done looks like**
- Both Links messages name General, in every language, and use that page's own name in that language.
- The timeout message is "“X” took too long to answer — try again, or choose a faster model for it" when the mode's own
  model applies, and "… or choose a faster clean-up model" when it doesn't.
- **A guard:** a Core test finds every string that says "in Settings → …" and checks that the page exists in
  `SettingsIndex`. The two Links strings are also checked against the page their row is on.
- **README:** the Features list gets Ask, your own modes (per app, with context and a model), redo with earlier versions,
  subtitles and timestamped text, the sync folder, and links. The shortcuts table gets Ask and the modes' keys. One short
  line each, and nothing in the README gets longer than it needs. All 9 READMEs say the same.
- **FAQ:** the page names of today, "About & diagnostics", and the real log rule, read from `AppLog`.
- **DESIGN.md:** Home's order and the link to How it works, as they are after round 25.
- The README's pictures come from the live arm64 run. If this round has one, refresh them with `readme_images.py`. If it
  doesn't, leave them and say so in the report.

**Acceptance**
- The guard test fails when either Links string is put back.
- `grep -rn "Shortcut page\|Models page\|General → Updates" README* docs/FAQ.md` finds nothing.
- `python3 i18n/check.py` passes.

**Kind / size** fix and docs · M. **Version** patch.

---

## Batch B: a clear Keys & modes, and Home

### WO-169 — Keys & modes is one clear page, with one list of modes (UI structure)

**Why** (issue 2; the owner asks for a clearer structure again and again)
- `default-en-keys.png` (en-light-used, both): six sections. "How it works" repeats onboarding and the panel, and has the
  top-right corner. "New mode" is at y≈735 of 760 on macOS and off-screen on Windows.
- "Modes" and "Your modes" are two lists in two columns, though Home and the panel show one family.
- Live preview is about recording. Learn my style is only a link to Style.
- "More shortcuts" changes column with the number of modes.

**Done looks like**
- **Left column: the keys.**
  1. **Dictation shortcut**, first, as today. How it works becomes its foot: one compact line with key caps, "Hold to
     talk · Tap for hands-free · Esc cancels". It keeps the `How it works` anchor, so Home's link and search land on it.
  2. **Finish and send.**
  3. **More shortcuts**, always here.
- **Right column: one Modes card.**
  1. Ask, Edit selection and Translate, one row each: glyph, name, key, switch. Their options open as today.
  2. A quiet heading in the same card, "Your modes · 3 of 6". Under it, one row for each mode, **about 48 tall**: glyph,
     name, its key, its switch, and ›. One quiet second line only when it says something: "In Mail, Outlook".
  3. New mode, and next to it the starters. With no modes, the card says in one line what a mode is, and shows the
     starters as buttons.
- **Live preview moves** to Recording & text › While recording. The Learn my style link goes, because the setting is on
  Style. Home's tiles, the panel, search and old links to both still land on the right row.
- One "Common keys" list, not two.
- In the one-column layout, the order is Dictation shortcut, Modes, Finish and send, More shortcuts.

**Must stay:** every key, switch and option. Undo after deleting a mode. The limit of six. The key conflict messages.
Reordering, if there is any today.

**Acceptance**
- In `default-<lang>-keys.png`, on both apps and in all four languages, the page shows the dictation shortcut, all three
  built-in modes, and with sample data at least the first two modes of your own and the top of New mode, **without
  scrolling**. The report gives the y of New mode (before: about 735).
- `layout.txt`: the taller column is at most 1.3 times the other with 0, 3 and 6 modes.
- `settings-page-cases.json`: `keys/Modes/Live preview`, `shortcut/How it works` and every other old address land.
  `settings-search-cases.json`: "live preview", "how it works", "new mode" and "learn my style" land.
- No new line in `trimmed.txt`, `squeezed.txt`, `clipped.txt` or `wordbreaks.txt`.

**Kind / size** UI structure · L. **Version** minor.

### WO-170 — A mode opens in its own editor, which says where it runs (UI structure)

**Why** (issue 2)
- The fold opens in a column about 400 wide and holds Name, Instruction, Context, Model, Key and Delete. It runs off the
  page (`keys-custom-mode-context-en.png`, both), and an instruction is the longest text anyone writes in Settings.
- Which apps run a mode is only on the Apps page. Superwhisper's modes switch on by app
  (https://superwhisper.com/docs/modes).

**Done looks like**
- A click on a mode's row (or New mode, or a starter) shows the editor in the page's place, at the page's full width,
  with "‹ Keys & modes" at the top. Esc and the platform's Back key go back, with the focus on the row it came from.
  A mode is still saved as it's typed. There is no Save button.
- **Left, about 60 %:** Name and the instruction box, tall enough for about 12 lines before it scrolls.
- **Right:** On, Key, **Runs in**, Context, Model (WO-171), then Delete at the foot. The labels are on the left, and the
  values on the right edge, the same on both apps.
- **Runs in** lists the apps whose profile names this mode, as small chips with ✕, at most 6 and then "and 2 more ›",
  which opens Apps. "Add app ›" offers the apps that already have a profile. One that runs another mode says so: "Mail ·
  now Email reply". "Another app…" opens Apps. ✕ sets that profile's mode back to the clean-up and removes nothing else.
- Under the minimum width the two sides stack, with the instruction first.
- The rule (which apps, in which order, what add and remove do) is in `ModeApps` in both cores, on the profiles as they
  are. The profile's file format doesn't change.
- Deleting goes back to the page, where Undo waits as today.

**Must stay:** every field the fold has, its help texts and its limits. `Mode deleted` on Apps still works with Undo.

**Acceptance**
- `mode-apps-cases.json`: none, one, eight apps, an app that runs another mode, a deleted app. Both apps.
- `keys-custom-mode-edit-en.png` and `keys-custom-mode-context-en.png` show the editor at the default size with **every
  row visible and no page scroll bar**. New: `narrow-<lang>-keys-mode-editor.png` in the four languages.
- `settings-search-cases.json`: "Your modes" still lands on the list, and "New mode" on its row.
- The report says where the focus goes on open, on Back and after Delete, on both apps.

**Kind / size** UI structure · L. **Version** minor.

### WO-171 — A mode's model is chosen in the searchable picker, and never cut (UI)

**Why** (issue 4)
- The Model pop-up holds every chat model of the provider in one flat menu (`ModelsPage.swift:428`,
  `ShortcutPage.swift:1422`, `ShortcutPage.cs` `ModelBox`). OpenRouter has hundreds. The snapshots don't show it, because their list is empty.
- macOS cuts the value in the middle: "Same as clean-up…i-3.1-flash-lite)" (`keys-custom-mode-context-en.png`). Windows
  puts the box on the left, under its label.
- The list is fetched each time a fold opens.

**Done looks like**
- The picker of AI providers › Models (`ModelsPage.swift:643-745`, and Windows' around `ModelsPage.cs:958-1070`) becomes
  a shared view: `ModelPicker`. AI providers looks and works exactly as before.
- In the mode's editor, its first row is "Same as clean-up", with the clean-up's model as a quiet second line. Then the
  search field, the bounded list, and "Use “…”" for an ID that isn't listed.
- The row's value is short: "Same as clean-up", or the model's name without its provider. The full ID is a second line or
  the tooltip. If a value has to be cut, it's cut at its end and the gate sees it.
- The list is fetched when the picker opens, not with the editor, and kept while Settings is open.
- When WO-166 says that the model belongs to another provider, the row shows that one sentence under it.

**Must stay:** typing an ID by hand, no key in any picture or log, and AI providers' pictures.

**Acceptance**
- New `keys-mode-model-picker-en.png` (both), with a fake list of 60 models. It shows the search field, a bounded list and
  the first row.
- `default-<lang>-ai.png` looks the same as before.
- No "…" in the middle of a value in `keys-custom-mode-context-en.png`, on both apps.

**Kind / size** UI · M. **Version** minor.

### WO-172 — Home's Activity fills its card (UI polish)

**Why** (issue 9)
- WO-139 closed the band above the months and left it under the grid: about 58 px (`macos/en-light-used/default-en-home.png`),
  92 px (`macos/de-dark/default-de-home.png`), about 70 px on Windows, and 45–50 px at wide.
- `RowFit.activityGrid` takes the weeks from the width alone at the least square (11). So the width always decides the
  square, and the height is never used.

**Done looks like**
- With a height to go by, **the height chooses the square**: the square that seven rows ask for, from 11 to 18. Then the
  weeks are as many as fit at that square, 4 to 53. Then the square grows a little so that the grid reaches the card's
  right edge, but never past what the height gives.
- Without a height (stacked under the figures) nothing changes.
- By my arithmetic, 560 × 170 with a month row of 16 gives 25 weeks at about 18.2 (now 37 at 11.4), and Windows' 540 × 170
  with 20 gives 24 weeks at about 18.3 (now 36 at 11.2). About half a year stays in sight.
- If anything is left under the grid, it's at most 24 px at the default size and at wide.

**Must stay:** the legend, the bubble, today's ring, the summary for VoiceOver and Narrator, and the height of the row (the
grid never makes the card taller).

**Acceptance**
- `row-fit-cases.json` → `activityGrid`: the changed cases with both numbers, and the stacked ones as they are. Both apps.
- The report measures the space under the grid in `default-en-home`, `default-de-home` and `wide-en-home` on both apps.

**Kind / size** UI polish · S. **Version** minor.

---

## Batch C: Apps, History, the panel and the gate

### WO-173 — An app's settings fit in one look (UI structure)

**Why** (issue 10)
- An open app has 8 rows, in a list that scrolls inside itself (at most 560 tall), so one open app hides the others
  (`apps-mode-en.png`, both). With a mode set, two of the rows matter only when the mode can't run.
- The page starts with every app closed (`AppsPage.swift:23`), but every picture opens the first one. So no one has
  checked the page as it really opens.

**Done looks like**
- An open app shows first what people change: **Mode, Spoken language, Press Return (Enter), Clean-up preferences**.
- Under them is one closed line, "Clean-up and layout ›", with its values in words: "Standard · as the app does". With a
  mode set, it says "If “Email reply” can't run: Standard". A click opens the same rows as today.
- The line starts open when one of its rows differs from the default and no mode is set, so a choice is never hidden.
- A closed row stays as it is: icon, name, and one line that says what runs (WO-141).

**Must stay:** every row and choice, WO-141's words, Undo after removing an app, the bounded list.

**Acceptance**
- An open app is at most about 330 tall at the default size, in all four languages (the report gives before and after).
- New picture `apps-closed-en.png` (both): the list with every app closed.
- `apps-mode-en.png` shows the open app and at least two closed ones under it.
- Search for "layout" or "strength" opens the app's line and lands on the row.

**Kind / size** UI structure · M. **Version** minor.

### WO-174 — History shows what changed first, and keeps it open if you left it open (UI structure)

**Why** (issue 8)
- What clean-up changed is what people read in History. In the app it starts **closed on every dictation**
  (`HistoryPage.swift:1080`, `showChanges = UISnapshots.active`; Windows `HistoryPage.cs:2672`). The detail is made anew
  for each record (`.id(record.id)`, `:232`), so opening it once doesn't help with the next one.
- It comes after "Earlier versions · 2" (`HistoryPage.swift:1236-1248`, `HistoryPage.cs:2660-2672`), which is for the rare
  day when something went wrong.
- The pictures open both (`history-redone-en.png`), so none shows what people see.

**Done looks like**
- The order is: the text (and the answer or the conversation), what clean-up changed, "Before snippets", "Earlier versions
  · 2", then the details.
- **The comparison's open or closed state is remembered**, for every dictation and after a restart. It starts open for
  someone who never touched it. It's a view state on this computer: no switch in Settings, not in the settings file.
- The versions always start closed, on one line that says when the newest is from: "Earlier versions · 2 · last 10:52".
- After "Use this version" the text at the top is in sight.
- "‹ 1 of 5 ›" still counts only the comparison's changes.

**Must stay:** Copy and Use this version, dimmed during a redo; the bounds of WO-150 and WO-164; long comparisons folded
and compared off the main thread, as in `history-long-en.png`; selecting a dictation as fast as today.

**Acceptance**
- `history-redone-en.png` shows the comparison above the versions. The snapshot keeps the versions open, so that they're
  still checked, and the gate finds the first version's text at its new place (WO-176).
- `default-en-history.png` is captured **as the app starts**: the comparison open and the versions closed.
- Going down the list with the arrow keys through ten dictations of several thousand characters each doesn't hold up the
  page: each one's text is there at once, and its comparison follows. The report gives the times it measured or says that
  it couldn't measure them.

**Kind / size** UI structure · S. **Version** minor.

### WO-175 — Windows' panel is always as tall as its content (fix, Windows)

**Why** (issue 6)
- `windows/en-light-used/popover-en.png` is 340 × 637 with a scroll bar, and Recent's three rows are out of sight. The
  other seeded English panels are 724 tall. The log shows one render for that opening.
- My inference, not proven: `PopoverWindow.Open` (`:170-183`) places the window at once and once more at Low priority, and
  the second measure can come before Recent's rows have their templates.

**Done looks like**
- First find out whether the inference is right, and write what you found in the report.
- While the panel is open, a change in its content's height places it again (the content's `SizeChanged`, or a new
  measure after the first layout). It stops when the height is the same twice, so it can't loop.
- The panel is never taller than the work area. Only then does it scroll.
- It doesn't jump where a person can see it: the first visible frame has the final height, or the edge at the tray stays
  still.

**Must stay:** the panel on macOS, WO-160's fit to small screens, and the time it takes to open. The other panel pictures
stay as they are.

**Acceptance**
- `windows/*/popover-en*.png`: Recent's rows are whole and there's no scroll bar, in every scenario. WO-176's side rule
  passes on them all.
- The snapshot log names the measured and the placed height for each opening, and they are equal.
- Where a stub or a Core rule can test "place again until steady", it does.

**Kind / size** fix · S. **Version** patch.

### WO-176 — The gate sees a cut panel and a blank row, and Intel measures (CI)

**Why** (`../reviews/round-19b-judge.md`, "The gate")
- WO-156's band covers half the page: with both rows painted over, it still has 3.22 % and 2.51 % ink against 0.5 %.
- A panel drawn 20 px to the left passed, because only backgrounds, icons and key caps were cut.
- `macos.yml` measures speed and takes the live pictures only on arm64 (`:81`, `:171`). This run got no arm64 Mac, so it
  has neither.
- `RedoVersions.display` has a budget of 5 ms and takes 1.67 ms here. The other budgets have far more room.

**Done looks like**
- **The panel's sides.** In every `popover-*.png` that isn't live, each row of pixels is one colour in the 8 columns just
  inside each side (max − min grey ≤ 10). A row that isn't fails, and the error gives the side and the first row. On this
  run's 72 panels, that flags exactly the 20 shifted macOS ones and Windows' short one.
- **Rows by their text.** The probes already know each text and its place. The app writes the rectangles of the texts in
  the pictures the ink check lists, and the check looks for ink inside a **named text's** rectangle: "Selected text" and
  the Model row's value in `keys-custom-mode-context-en.png`, and the first version's text in `history-redone-en.png`. A
  text that isn't found fails, too. The HUD's bands stay as they are.
- **Intel measures.** The x64 job runs `perf.sh` with its limits multiplied (`OPENTYPELESS_PERF_SCALE`, 2.5 to start),
  prints its table, and fails only past those. arm64 keeps the real budgets. When only Intel ran, the summary says so.
- **Intel tries the live pictures** as best effort: a failure there is a warning and never blocks. First read why
  `--live` is arm64-only today. If there's a real reason, write it into the workflow and leave this part out.
- **The budget of `RedoVersions.display` is 16 ms** (one frame), and macOS' PerfBench measures the same thing.

**Must stay:** every rule that's there today, `check_gate.py`'s rule for a missing runner, and the arm64 budgets. This
order adds rules and loosens only that one number, with this reason.

**Acceptance**
- `test_checks.py`: a drawn panel that's fine, one shifted by 20 px, one with a scroll bar; a named text with ink, blank,
  and missing.
- The report runs the side rule on `pr-123`'s pictures and gives the count (21 of 72), then on this round's (0).
- The Context row's proof: with the pop-up painted over, the check fails on both apps.
- The Intel job's added time is in the report. It stays inside the job's own time limits.

**Kind / size** CI · M. **Version** none.

---

## Next round, not ordered

- **Try a mode on the last dictation** from its editor, with the result beside the text (needs the session and the editor
  at once, so after this round).
- **Examples in a mode:** what was said and what should come out, as Superwhisper has
  (https://superwhisper.com/docs/modes/custom).
- **Start a mode from the panel's row.**
- **A mode with a provider of its own**, not only a model.
- **Speaker labels on a transcribed file.** The largest gap to MacWhisper. It needs a decision about the model first.
- **Fewer requests ahead of time for a mode with its own model**, if the costs in History show that it matters.
- **Small:** one Translate glyph on macOS, and Windows' number boxes 3 px too high over their unit.
