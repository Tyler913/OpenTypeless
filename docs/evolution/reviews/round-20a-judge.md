# Review 20a: the code of round 25 (3.22.0), before its first build

*A code-only round: no new pictures and no scores. I read the whole diff of round 25 (`git diff origin/main...HEAD`,
WO-165 to WO-176) with its orders, its three reports and the Settings parts of `docs/DESIGN.md`. I ran `i18n/check.py`
(1158 strings, 7 languages, no problem) and `dotnet test windows/tests/TypelessCore.Tests` (843 passed, 10 skipped, none
failed). Swift isn't available here, so nothing below about Swift comes from a build. The pictures used in part 3 are the
ones of 3.21.0 (PR 123).*

## Part 1: will the Swift compile?

**I found no definite compile error.** I compared every new call with the declaration it reaches: argument labels and
order, access across the TypelessCore module, `self.` in closures, exhaustive switches, optionals, removed declarations
that something still uses, private names used from another file, members declared twice by the merge, and tests that use
changed signatures.

### One suspicious line, worth fixing before the first CI run

1. **`macos/Sources/OpenTypeless/ModeEditor.swift:418` and `:424`.** `struct ModeModel` isn't isolated, and its `init`
   calls `ModelsPage.shortName`, a static function of a `View` (`ModelsPage.swift:368`), so a main-actor function. In
   Swift 5 mode this is probably a warning, because `View`'s isolation is `@preconcurrency`, but it's the only call of its
   kind in the app and it may be an error. Exact fix: write `nonisolated static func shortName(` at
   `ModelsPage.swift:368`, as `AppMonogram.letter` (`AppsPage.swift:383`) already does. The function only works on a
   string, so nothing else changes.

### Looked at twice, believed fine

- `AppProfileFold` has a static function and an instance property with the same name (`cleanUpLine`, `defaultStrength`,
  `AppsPage.swift` about 511-540 and 708-714). Swift allows it, as one is reached through the type.
- The nested functions `cancelled(_:)` and `missedItsDeadline` in `HedgedPolish.swift` capture mutable locals. They are
  used in the same task only.
- The regex literal `#/…/#` in `SettingsIndexTests` works in Swift 5 mode.
- `PerfBench` uses only public names, as it imports TypelessCore without `@testable`.

### Snapshots

- The names in `scripts/ci/check_snapshots.py` and the pictures both apps write agree, in both directions, for the new
  ones: `narrow-<lang>-keys-mode-editor`, `keys-custom-mode-edit-en`, `keys-mode-model-picker-en`,
  `keys-custom-modes-full-en`, `keys-custom-mode-context-en`, `apps-mode-en`, `apps-closed-en` and `history-redone-en`.
- `textrects.txt`: the list of pictures that must record text is the same on both apps, and each text the gate asks for is
  recorded by both (the instruction, "Selected text", "Same as clean-up", the first earlier version).
- I found nothing that would crash or hang the snapshot run.

## Part 2: bugs and rough edges in round 25's behaviour

### Bugs, worst first

1. **Text typed in a mode's editor is dropped without a word (both apps, SHOULD-FIX, data).** `save()`
   (`ModeEditor.swift`, "Keeping it") and `Save()` (`UI/Pages/ModeEditor.cs:209`) keep the name and the instruction
   together, and only when both are valid. Clear the name, or give it another mode's, then write three paragraphs of
   instruction: the page says "This name is taken" under the text, and Back, Esc, a click in the sidebar, closing the
   window or quitting loses all of it. The same happens the other way round while the instruction is empty or too long.
   Leaving a **valid** mode is fine: each keystroke is saved, and Delete offers Undo. → WO-177.
2. **A mode's own model that starts and then breaks doesn't get the backup (both cores, SHOULD-FIX).** In
   `HedgedPolish.run`, `winner == index` throws at once, and without a race (`hedgeDelay == nil`) the backup starts only
   for a failure before the first token (C#: `HedgedPolish.cs`, "The chosen stream broke mid-way"). A transient error is
   sent a second time to the same model, and then the person gets the error, although WO-165 and the README promise the
   backup when the model fails. → WO-177.
3. **"Another app…" under Runs in ends in a dead end (both apps).** It leaves the editor for Apps, and nothing leads back.
   Only apps that already have a profile are offered, so the first app of a new mode always takes this road. → WO-177.
4. **A click on "Keys & modes" in the sidebar does nothing while a mode's editor is open (both apps).** The page is
   already the selected one, so neither app reports a change. People expect it to go back to the page. → WO-177.
5. **The model picker ticks nothing when the mode's model belongs to another provider (both apps).** The row's note says
   whose model it is, but the open list doesn't show that the clean-up's model is the one that runs. → WO-177.
6. **Windows counts characters differently from its own check.** `ModeEditor.cs:203-204` count `Text.Length` (UTF-16),
   while `CustomModes.Validate` and macOS count characters. A name with emoji says "26 / 24" and is still accepted.
   → WO-177.
7. **macOS: closing Settings while a model list is loading keeps that list.** `ModelLists.forget()` returns early while
   `lists` is empty, and the load stores its answer afterwards. It costs nothing but an old list. → WO-177.

### CI

- The timing tests of WO-165 are tight for a slow Intel runner: `aModeWithoutItsOwnModelRacesTheBackup` expects a start
  between 0.5 and 1.9 s against a server that waits 2 s, on both apps. Compare the order of the events, or give the server
  5 s. → WO-177.
- The Intel job now builds and runs the performance tests (about 3 to 4 minutes by the report's estimate, with a limit of
  10) in a job of 35 minutes whose snapshot step also has more pictures. I expect it to fit. Watch its first run.

### Read, and right

Stopping a redo (the numbered runs, the meter that bills a stopped one, who gets Esc, Windows' hook), the backup's notice
once per mode and launch, the model's provider when 3.21.0's settings are loaded or imported, Windows' panel (it can't loop:
at most 8 measures), History's comparison left open and its 120 ms pause, the Apps fold and landings in it, Activity's grid
chosen by height, focus and Back in both editors, and `docs/DESIGN.md`'s column rule (batch B's report still lists it as
open, but the merge wrote it). `python3 -m unittest` in `scripts/ci` passes.

## Part 3: what would make the app nicer

I read the 3.21.0 pictures with the eye of someone who opens the page for the first time, in Chinese first and then in
German, French and English. File names are under `pr-123/{macos,windows}/<scenario>/`. The general picture: the pages are
tidy, and each is calm, but several say the same thing two to four times, and a few still show the app's machinery instead
of the person's question.

### AI providers (`default-zh-ai`, `crowded-en-ai`, `bottom-en-ai`)

- **A missing key is said four times in one window, and none of them is the place to paste it.** The amber banner at the
  top, the amber dot in the sidebar, "Needs setup" at its foot, and the provider's open row. The banner's button only
  scrolls to the key field, which in the Windows picture is cut off at the window's bottom.
- **There are three ways to add a provider on one page**: the button at the title, the section "On this computer or your
  own server" with its Add rows, and the section "Add a provider · 14 more providers". The page has six sections for two
  questions: which models, and which keys.
- **"Engine: Provider" (转写方式：服务商) says nothing** to someone who doesn't know the code. The question is where the
  speech is recognised: online or on this computer.
- **"Clean up with AI" isn't a setting there.** Its row has only a small grey link, "Strength: Standard ›".
- **"⚠ Add key" in amber stands on every provider without a key**, also on those nothing uses (four in `crowded-en-ai`).
  When everything warns, nothing does.
- **Base URL is on show for OpenRouter**, whose address nobody changes.

### Words (`default-zh-words`, `crowded-en-words`, `words-snippets-zh`)

- **There are two lists of words, and they overlap.** A learned word goes into the vocabulary *and* stays in "Learned"
  under Spelling. In `crowded-en-words` the two lists fill the window and the snippets are two screens down.
- **That's also a bug.** ✕ in the Vocabulary list takes the word out of the vocabulary only (`StylePage.swift:730`). It
  still stands under Spelling as learned, `learn()` (`Settings.swift:809`) then skips it as already known, and so it never
  comes back into the vocabulary, although the page still shows it as learned.
- **The add field also searches the list, and nothing says so.** With 60 terms the person sees six and a half rows and no
  way to find one. The learned list has a search field of its own.
- The section's Chinese title is "专有名词 / 词汇表": two names for one list.
- **The snippet editor has no labels.** Once filled, "today line" and "Today is {date}. {cursor}" are two grey boxes that
  nobody explains, and its list of variables is taller than the text it's for. Save is green on macOS and black on Windows.

### Style (`default-zh-style`)

- **"After" shows the words that are gone.** The line named 整理后 still has "嗯那个" and "呃，" in it, struck through. What a
  person wants to see is the finished sentence; what was dropped belongs on the "Before" line.
- The sample is always the same sentence, and it doesn't show what one's own preferences or learned style do. Nobody can
  see the effect of "一行一条规则" without dictating again. This is the best place for a real trial (WO-178).

### Recording & text, General (`default-zh-recording`, `default-zh-general`)

- **Windows: "其他声音" has an empty line under it.** The row keeps room for a second line that isn't there, on the page the
  person sees. Its description ("调低音量：降到 30% · 暂停：音量弹出框里的应用") explains two choices that aren't chosen.
- **Windows: the number stands about 3 px above its unit** in both number boxes ("20 分钟", "100 字/分钟").
- **Permissions take the best place for "✓ Allowed ✓ Allowed".** Once granted they're the least useful rows on the page.
- **The version is in a different card from the updates.** "Check automatically · Not checked yet · [Check now] · switch"
  puts a button and a switch in one row, and "Version" has a row of its own two cards below.

### The panel (`popover-*`)

- **It changes height under the pointer.** The hold card loses its second line when a recording starts. In the pictures the
  whole panel goes from 673 to 649 on macOS and from 724 to 697 on Windows (French Windows: 762, 735, then 719 while it
  works), so every tile below moves as you speak.
- **The French hint is tiny and still cut on macOS** (`fr-dark/popover-fr`): "Appuyez une fois pour les mains libres ·
  Échap pour…" (`MenuPopover.swift:531`, scaled to 80 % on one line). Windows wraps it, which is right.
- **The tiles run 1, 2, 2, 1**: Ask alone across the panel, then two pairs, then Your modes. Three of them are things to
  do and two are settings, and they all look alike. The clean-up strength, the setting people change most, takes a click
  and a menu.
- Translate has two bubbles as its glyph in macOS' panel and one everywhere else.

### Onboarding (`onboarding-zh-{1..4}`, `onboarding-fr-4`)

- **The sample promises a change of meaning.** "周五发吧" becomes "我觉得我们可以周五发布。" That's the Polished sample, while the
  app starts with Standard, which writes "我觉得我们周五发吧。"
- **Windows draws the whole spoken line grey**, so the words that stay look struck out like the fillers. macOS keeps them
  dark.
- **Step 3 without a key is a dead end:** a large Fn key and an empty box invite you to try, and a grey bar under them
  says it can't work. The bar is yellow on Windows.
- **Step 4 leaves the frame.** Its three cards reach 12 to 16 from the window's edge, where the other steps keep 44, and
  its title is 60 lower than theirs, so the last step jumps.

### Scratchpad (`scratchpad-zh`)

- There's no way to find a note.
- **Windows puts New note over the note**, where macOS has it over the list, and gives the text less room between lines.
- "Yesterday" isn't a group, though each of its notes says 昨天. A single "Earlier" at the top of a list says nothing.

### Search and the HUD

Settings search is good on both: the right results in the right order, with where they are. I'd leave it. The capsules are
calm and right on Windows. The macOS pictures don't draw the system's glass, so its capsules can't be judged from them; I
ask for no change there.

### Competitors

- **Wispr Flow** shows an example under its Polish instructions and refreshes it with "See Updates" after a change
  ([docs](https://docs.wisprflow.ai/articles/8068950331-how-to-use-transforms-beta)). A custom transform is still tested
  "on selected text in another app". It moved Auto Cleanup from Settings to Style, and lets you star the most important
  dictionary words ([what's new](https://wisprflow.ai/whats-new)).
- **Superwhisper** lets a mode have 2 to 3 example pairs of spoken input and AI output
  ([docs](https://superwhisper.com/docs/modes/custom)); that page describes no way to run a mode on a past recording. Its
  3.9 (December 2026) redesigned the Dictate page "with modes as tabs, tunable per app", and 3.5 has a Polish picker of
  Light, Standard and Heavy and a simpler Home ([changelog](https://superwhisper.com/changelog)).
- **MacWhisper, Aqua Voice, Typeless:** I found nothing newer than review 19b lists, and claim nothing here.

So a trial on **your own last dictation**, in the mode's editor and on Style, goes one step past both: it answers "what
will this do to the way *I* talk?" before anything is dictated. That's WO-178. Example pairs per mode stay a good later
step, since a trial is what tells you that you need one.

## Orders

WO-177 to WO-185 in `../work-orders/round-26.md`. **MUST before 3.22.0 ships:** the first item of WO-177 if CI refuses the
line. **SHOULD:** the rest of WO-177, then WO-179 (it fixes a bug too) and WO-181. Round 26 is a minor.
