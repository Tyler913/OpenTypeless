# Round 24, batch A report: WO-157, WO-158, WO-161

Branch `claude/round-24a`, based on `1017a28d` (judge 19a, round-24 orders). Batch A of `../work-orders/round-24.md`:
modes in the session. Nothing is pushed, and the version isn't bumped: rounds 23 and 24 ship together as 3.21.0, and
the release merge sets it. Batch A alone is a **minor**, because WO-161 is a feature.

Swift can't be built here, so **CI is the first compile of every Swift change**. The Windows app was type-checked on
Linux with the stub targets (`-t:Compile`). It has 0 errors and the same 4 warnings as `1017a28d`, which I built
side by side: `SessionController.cs:2206` CS8602, `Components.cs`, `OnboardingWindow.cs` and `AppsPage.cs` CS0108. There
is no new warning.

`git diff --stat d2fae933 -- macos/Sources/TypelessCore/Prompts.swift windows/src/TypelessCore/Prompts.cs
macos/Sources/OpenTypeless/AudioRecorder.swift windows/src/OpenTypeless/Audio/AudioRecorder.cs` prints nothing.
`CustomModePrompt.*` isn't touched.

Commits:
- `5112dad6`: WO-158.
- `14ef5902`: WO-157.
- `ccdbdc22`: WO-161, plus WO-157's help string.
- `e96e3241`: the shared cases and tests for all three.
- This report.

Only the last commit was type-checked and tested. The earlier commits are split by order and may not build on their own.

## WO-157: a mode's context is read once, and no request starts ahead of time before it's in (`14ef5902`)

**The shared rule**
- `CustomModes.speculates(spend:started:contextReady:)` is false while `contextReady` is false. The new argument
  defaults to true, so older calls behave as before. It's in both apps.
- Each session passes `modeContextReady(for:)` / `ModeContextReady`. It is true for a mode with no context and for the
  clipboard. For the selection, it is true once the read's task has finished, with or without text.
- The flags sit next to `modeSelection` / `_modeSelection`: `modeSelectionDone` / `_modeSelectionDone`. Swift sets it at
  the end of the read's `Task`. Windows sets it in the read's `finally`, only if the read is still the current one. A new
  recording and `dropModeContext` reset it.

**At a pause**
- The check comes before the WO-155 limit, so a skipped pause doesn't count toward the 3.
- The note "mode request ahead of time waits for the selection" is written once per dictation
  (`modeSelectionWaitNoted` / `_modeSelectionWaitNoted`).

**The clipboard is read once, as the recording starts**
- The read at stop and the read at each pause are gone. Pauses (`speculativeModeContext`) and release
  (`releasedModeContext`) both use `modeClipboard` / `_modeClipboard`.
- The one remaining read in each session's mode-context code:
  - `macos/Sources/OpenTypeless/SessionController.swift:890`:
    `modeClipboard = NSPasteboard.general.string(forType: .string)`
  - `windows/src/OpenTypeless/Session/SessionController.cs:1016`:
    `if (custom.Context == ModeContext.Clipboard) _modeClipboard = ClipboardSnapshot.ReadText();`
- The grep also finds one other read in each file, in the snippet variables (`{clipboard}`, WO-94):
  `SessionController.swift:2465` and `SessionController.cs:2728`. Neither is mode-context code.

**Windows disposal**
- The new `CancelModeSelectionRead()` cancels the selection read's token source and disposes it with
  `DisposeWhenDone(_modeSelectionRead, cancel)`. It is never disposed while `SelectedText.Read` can still use it.
- `ReadModeSelection` and `DropModeContext` both call it.

**The help (in `ccdbdc22`, with the other strings)**
- Both `ShortcutPage`s now say: "The selected text or the clipboard's text goes to the clean-up provider (and its
  backup, when one is set) with the instruction, as reference. It's read as you start dictating; a redo sends none."
- It replaces the old key in `i18n/strings.json` in place, in all 7 languages.

**Acceptance**
- `custom-mode-cases.json` → `speculationSpend` has 6 `contextReady` cases. Not ready gives false at `started` 0 and 2.
  Ready gives true at 0 and 2, false at 3 (the limit), and false near the spend limit. An absent `contextReady` reads as
  true. Both `CustomModeTests` read it.
- `ProfileModeRunTests.ASelectionThatComesLateStartsNoRequestAhead` / `aSelectionThatComesLateStartsNoRequestAhead`,
  both apps:
  - two pauses before the selection is in start nothing;
  - the third pause, after it's in, starts one;
  - release adopts it (`ModeSpeculation.adopts`, answered);
  - the server sees one request in all, with the selection in its system message exactly once.

## WO-158: a mode on a long file gets a first-token deadline that fits its prompt (`5112dad6`)

**The deadline**
- `CustomModes.firstTokenTimeout(transcript:) = min(45, 10 + tokenEstimate / 1000)` seconds, with integer division
  (`Int` in Swift, `int` in C#).
- `HedgedPolish.run` gains a defaulted `firstTokenTimeout:`, set to `APIClient.polishFirstTokenTimeout` /
  `ApiClient.PolishFirstTokenTimeout`, which stays 10. It is passed on to `polish(… firstTokenTimeout:)` for each route.
- `CustomModes.run`, which every mode's request goes through, passes it. The clean-up's own requests don't change.

**The message**
- `redoFailure(modeName:isFile:fallback:timedOut:)`: on a file that timed out, it says "“X” took too long to start
  answering — try again, or choose a faster clean-up model".
- A request with no answer makes `CustomModes.run` throw, so a timeout reaches `runRedo` / `RunRedo` in their `catch`.
  There, a mode on a file whose error is `APIError.timeout` / `ApiException.IsTimeout` shows the new message.
  - Swift: `SessionController.swift:2954`.
  - Windows: `SessionController.Automation.cs:248`.
- The result path also passes `timedOut` from the first part's error (`SessionController.swift:2973`,
  `SessionController.Automation.cs:267`). In practice that error is nil there.
- Anything else keeps WO-149's messages.

**Acceptance**
- `custom-mode-cases.json` → `modeFirstToken`, the same on both apps:

  | Transcript | Seconds |
  |---|---|
  | 20 characters | 10 |
  | 999 tokens | 10 |
  | 3,999 Latin characters (1,000 tokens) | 11 |
  | 96,000 Latin characters | 34 |
  | 60,000 CJK characters | 45 (the cap) |

  A sweep also checks that the deadline stays between 10 and 45.
- `redoFailure` cases:
  - a file that timed out → the new message;
  - a dictation that timed out → "Couldn't run";
  - a file cut off → WO-149's message;
  - a dictation cut off → "Couldn't run";
  - a file that failed → "Couldn't run".

  Swift also checks the English wording.
- `ALongTranscriptsModeWaitsLongerForItsFirstToken`, both apps, uses **the full 11-s delay**, not a scaled case:
  - The fake server's new delay hook holds its answer for 11 s.
  - The transcript is 250 copies of the dictation, about 2,437 tokens, so its deadline is 12 s.
  - The mode's request is answered.
  - The same request through `HedgedPolish.run` with the default 10-s deadline times out.
  - The two run at once, so the test takes about 11 s.
  - On Windows it carries `[Trait("Category","Timing")]`. Swift has no such trait, so it always runs, in the
    `.serialized` suite.

## WO-161: each mode can use its own model (`ccdbdc22`)

**Core, both apps**
- `CustomMode.model: String?` / `Model`. Nil means the clean-up's model.
- Swift's `init(from:)` and Windows' `Decode` read a value that isn't a string, or is blank, as nil, and trim the rest
  (`keptModel` / `KeptModel`).
- It's saved under `"model"` only when set. Swift's synthesized `encode` leaves out nil, and Windows' `Encode` writes it
  only when it is set. A mode without one is saved as before.
- `kept` / `Kept`, `updateCustomMode` (`Settings.swift`) and `UpdateCustomMode` (`AppSettings.cs`) keep it, trimmed.
- `CustomModes.route(… model:)` sets `options.model`, and drops that route's OpenRouter `modelInfo` / `host`, only when
  the model differs.
- `CustomModes.routes(primary:backup:mode:…)` dresses both routes with the instruction, the app's preferences and the
  context. Only the primary asks for the mode's model; the backup keeps the backup model.
- `ModeSpeculation` gains `model`, and `reuses` compares it.

**Session, both apps**
- `customRoutes` / `CustomRoutes` builds the primary route with `keptModel(mode.model) ?? polishModel` through the
  session's own `route(…)`. That gives the right host and metadata for the mode's model. The backup is built with the
  backup model. Both then go through `CustomModes.routes`.
- The release key and the pause key both carry the model, so a request ahead of time with another model isn't taken
  over.
- Release notes `mode model: <id>` when the mode has one.
- The route builder is unchanged in one respect: it still throws `missingAPIKey` when the clean-up provider has no
  key, so a mode never asks another provider. A model the provider doesn't have fails as any model would, and WO-124's
  fallback to the clean-up goes in.

**Pricing and Usage follow the model actually sent**
- `HedgedPolish` records the answering route's `options.model`:
  - `HedgedPolish.swift:123` (cancelled) and `:128` (answered);
  - `HedgedPolish.cs:136` and `:138`.
- The ledger prices each billed request by that model:
  - `SessionController.swift:2619` (`add(request.usage, provider: request.provider, model: request.model)`) and
    `:3067` (redo);
  - `SessionController.cs:2905`;
  - `SessionController.Automation.cs:370` (`ChargeRedo`) the same way.

**Keys & modes › a mode's fold**
- A **Model** row sits under Context, as one row: a pop-up, and for Other… a 160-pt model ID field beside it.
- The pop-up's items:
  - "Same as clean-up (<short name>)", using `ModelsPage.shortName` / `ShortName`;
  - the clean-up provider's models;
  - "Other…".
- The models come from the Models page's own loader, now static and shared: `ModelsPage.models(of:speech:settings:)` /
  `ModelsPage.LoadModels(settings, id, speech)`. There is no second list. In snapshots it returns nothing, as before.
- A stored model the provider doesn't list is shown first, as it's stored.
- Choosing Other… fills the field with the mode's model. A blank Other… saves as none.
- The help: "The model this mode's requests use. It must be one the clean-up provider has."
- macOS adds "Model" to the fold's `foldRows`.
- On Windows the pop-up is `MinWidth = 200`, `MaxWidth = 360` instead of a fixed 200. "Same as clean-up
  (gemini-3.1-flash-lite)" is about 40 characters and would be clipped at 200.

**Strings**
- 3 new keys, every language filled: "Same as clean-up ({0})", the Model help, and WO-158's message.
- WO-157's help is replaced in place.
- "Model", "Model ID" and "Other…" already existed.
- `TranslationsJSON.swift` is regenerated.

**Acceptance**
- `custom-mode-cases.json` → `modeModel`:
  - decode and encode of five saved modes: set, none, blank, a number, and one with spaces and a context. The models read
    are `big, nil, nil, nil, openai/gpt-5-mini`, and the encoded keys show `"model"` only where it's set;
  - `routes`: none, a model, a blank model, a model with no backup, and the clean-up's own model named. The primary
    sends the mode's model, and the backup always sends its own.
  - Three `speculation` cases: the same model reuses; a model changed meanwhile, or another model, doesn't.

  Both apps read these.
- `AModesOwnModelIsTheOneSent`, both apps: a mode with `model: "big"` sends `"model":"big"`, and one without sends the
  clean-up's `"m"`. The fake server records each request's `model`.

**The picture**
- `keys-custom-mode-context-en.png` (both) should now show the Model row under Context. It isn't verified here: there
  is no local render.
- WO-156's ink band (`0.28, 0.58, 0.97, 0.95`) covers the instruction box, the Context row and now the Model row, so it
  doesn't need to move. Judge 19a §8 asks for it to be narrowed to the Context row once there's a picture to measure:
  still next round.
- I expect no new `squeezed.txt` / `clipped.txt` line, because the fold is open only in English pictures and the Windows
  pop-up grows to fit. CI confirms it.

## Checks run (Linux)

- `python3 i18n/check.py`, run twice: the first run regenerated `TranslationsJSON.swift` and reported it; the second
  gave `1134 strings, 7 languages, 0 problems`.
- `python3 scripts/ci/test_design_tokens.py`: OK, 32 tests.
- `(cd scripts/ci && python3 -m unittest discover -p 'test_*.py')`: OK, 162 tests.
- `dotnet test windows/tests/TypelessCore.Tests`: passed 812, failed 0, skipped 9 (the performance tests), the Timing
  case included.
- Windows type-check (`-t:Compile`): 0 errors, the same 4 warnings as the base.

## CI risks

- **First Swift compile** of everything here. The places to watch:
  - `CustomModeFold`'s new `@State`s, `.task(id:)` and `SheetPopUp` with `ForEach` over `[String]`;
  - `switch` on `String` against `static let` patterns;
  - `if case .timeout? = result.parts.first?.error`;
  - `ModelsPage.models(of:speech:settings:)` called from another view's `.task`;
  - the URLProtocol's delayed `respond` (the same pattern as `PipelineTests`).
- **Swift timing**: `aLongTranscriptsModeWaitsLongerForItsFirstToken` takes about 11 s and has 1 s of slack (the 11-s
  delay against a 12-s deadline). A very slow runner could see the mode's request time out too.
- **macOS pop-up value**: `SheetPopUp` cuts a value over 34 characters in the middle, so "Same as clean-up
  (gemini-3.1-flash-lite)" shows as "Same as clean-up…i-3.1-flash-lite)". That's by design and drawn whole, not trimmed by layout,
  but it's worth a look on the picture.
- **Windows pop-up width**: it grows with its value now. A very long model ID in real use stops at 360.
- **Merge**: `i18n/strings.json` changed by key: 3 added at the end, and one replaced in place. `TranslationsJSON.swift`
  is generated from it, so after merging B and C, run `python3 i18n/check.py` again and commit the regenerated file.
- **Files outside the batch list**: `ModelsPage.swift` and `ModelsPage.cs`. They are touched only so the Model row
  shares the Models page's loader. They aren't in batch B's or C's list.

## Not done

- WO-156's ink band isn't narrowed (judge 19a §8: next round, once there's a picture).
- Nothing else in batch A was skipped.
