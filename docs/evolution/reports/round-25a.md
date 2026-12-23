# Round 25, batch A: the chosen model answers, and a redo can be stopped

Orders WO-165, WO-166, WO-167 and WO-168 of [round-25.md](../work-orders/round-25.md), on `claude/round-25a`. One commit
per order, plus a small one that finishes WO-167. No version bump.

Swift isn't built on this machine. The macOS code and its tests are reviewed by hand only, and CI is their first compile.
Neither app was run, so what follows about the capsule comes from the code and the Core tests.

## WO-165: a mode's own model answers, and the backup only when it fails

- `HedgedPolish.run` takes no hedge delay (`nil` / `null`): the backup then starts only once the primary has failed, by an
  error or by missing its first-token deadline.
- A mode whose own model applies runs that way, with `max(20, today's)` seconds to its first token. Every other mode races
  the backup after `min(5, 0.55 + max(0, tokens − 1,000) / 4,000)`. The 4,000 is `promptTokensPerSecond`, commented as an
  estimate. The clean-up's own 0.55 s and `race-billing-cases.json` are unchanged.
- The capsule says "“Meeting notes” ran on the backup model: its own didn't answer" after the text is in, once per mode for
  as long as the app runs (`ModeBackupNotices`). It isn't said when the backup is the same model.
- **Found on the way:** a request is also cut after 25 s without a byte. That would have cut every deadline over 25 s for a
  provider that sends no keep-alive. For a deadline longer than the clean-up's 10 s, the idle limit is now at least as
  long.

| Acceptance (fake server, Windows; the same tests are written for macOS) | Result |
|---|---|
| Own model, first token after 2 s | its answer is used, the backup gets 0 requests |
| Own model answers 500, 404 | the backup answers; own model asked once |
| Own model misses its deadline (1 s in the test) | the backup answers; own model counted once, at the estimate |
| No own model, short transcript, primary takes 2 s | the backup starts between 0.5 and 1.9 s after the start (set to 0.55) |
| `hedgeDelay` at 0, 1,000, 3,000, 24,000 tokens | 0.55, 0.55, 1.05, 5 |

**Where the order and the code differ:** "the primary's usage counted once" can't hold for a 500 or a 404. A provider
doesn't bill a refused request, and today's rule never counts one, so only the backup is counted there. A missed deadline
is counted, because the prompt was read.

## WO-166: a mode's model belongs to its provider

- `CustomMode.modelProvider`, saved only with a model. `CustomModes.model(of:provider:)` in Swift,
  **`CustomModes.Model(mode, provider)` in C#** (the repo's naming for the same function).
- A model with no provider gets the clean-up provider of the moment the modes are read, at load and at import, and is saved
  so. An unknown provider is kept as it is, and its mode uses the clean-up's model.
- `updateCustomMode` / `UpdateCustomMode` stamp the provider when the model changes, so an editor that only sets `model`
  is right. `CustomModes.choosing(_:from:for:)` / `Choosing(model, provider, mode)` sets both, for choosing the same ID
  again from another provider.
- Shared cases: `custom-mode-cases.json` → `modelProvider` (same, another, none stored, unknown, load, edit) and two
  3.21.0-shaped files in `settings-transfer-cases.json`. The mode without a model is compared byte for byte.
- `ProfileModeRunTests`: after a provider switch the request carries the clean-up's model and nothing fails. Switched back,
  it carries the mode's own.
- Two limits. A 3.21.0 settings file that doesn't name its clean-up provider (one left at the default) gets the importing
  computer's. The sync folder doesn't carry modes, today as before.

## WO-167: a redo can be stopped

Every way into the stop:

| Way | macOS | Windows |
|---|---|---|
| ✕ | `HUD.swift:654` → `SessionController.swift:257` → `:654` | `UI/HudWindow.cs:510` → `SessionController.cs:311` → `:769` |
| ■ | `HUD.swift:668` → the same | `UI/HudWindow.cs:547` → the same |
| Esc | `AppDelegate.swift:43` → `SessionController.swift:637` → `:645` | `App.xaml.cs:98` → `SessionController.cs:744` → `:755` |
| The stop | `SessionController.swift:2914` (`stopRedo`) | `SessionController.Automation.cs:150` (`StopRedo`) |

`opentypeless://cancel` goes through `escapePressed` too, so it also stops a redo.

- The stop ends the redo at once, cancels its request, hides the capsule and lets the next redo start. `RedoRuns` numbers
  each redo, so an answer that comes back for a stopped one is dropped before it reaches the entry or the clipboard.
- What was sent counts toward this month's spend: answers as reported, cancelled requests at the estimate a cancelled race
  already uses (`RequestMeter`). It isn't added to the entry's cost, because the entry stays as it was.
- With an Ask card over the capsule, Esc closes the card first. A click on the redo's own ✕ or ■ stops the redo.
- **Fixed on the way, Windows:** the keyboard hook read "does Esc stop something" after passing Esc on. The UI thread could
  have cleared it by then, and Esc would also have reached the app in front. It's read first now.
- Tests: seven `escapes` cases in `session-cases.json`, and a server that never answers: stop, a second redo starts at once
  and ends well, the first is billed once.

## WO-168: messages, README, FAQ

- Both Links messages name General, by that page's own name in all nine languages.
- The timeout message has its two forms, "choose a faster model for it" and "choose a faster clean-up model".
- **The guard** (`SettingsIndexTests`, both apps) reads the app's sources and the translation table. Every "in Settings →
  …" must name a page in `SettingsIndex`, in every language, and the two Links messages must name the page their row is on.
  I put the "Links are off" message back on Windows and the test failed (`["general", "keys"]`). The other string goes
  through the same check, but I didn't put it back.
- The nine READMEs have the same new lines: Ask, your own modes, redo, subtitles and timestamps, the sync folder, links,
  and two rows in the shortcuts table. The eight translations also named old pages ("Shortcut", "Models", "Vocabulary &
  Style") and lacked the snippets' `{date}` line; they match the English now.
- FAQ: today's page names, General → About & diagnostics, and the log as `AppLog` writes it: a file a day in `logs`, kept 7
  days, at most 5 MB a day.
- DESIGN.md: Home's order and the link to How it works, written as batch B leaves them (Activity fills its card, WO-172; How
  it works is the foot of Dictation shortcut, WO-169), and the modes' new backup rule.
- `grep -rn "Shortcut page\|Models page\|General → Updates" README* docs/FAQ.md` finds nothing.

## Checks

| Check | Result |
|---|---|
| `python3 i18n/check.py` | 1142 strings, 7 languages, 0 problems |
| `python3 scripts/ci/test_design_tokens.py` | 32 tests, OK |
| `dotnet test windows/tests/TypelessCore.Tests` | 834 passed, 0 failed, 10 skipped (the performance tests, which skip themselves as before) |
| Windows app type-check | 0 errors, 4 warnings, none in this batch's code |
| `scripts/ci` unit tests | 164 tests, OK |

The first full `dotnet test` failed `PolishIdleTimeoutIsATimeout`: the idle limit had been raised for the clean-up too. It's
now raised only for the longer deadlines, and the test is unchanged. The commits for WO-166, WO-165 and WO-167 were also
checked on their own: the Windows app type-checks and the suites they touch pass.

`git diff --stat bdcef674 -- macos/Sources/TypelessCore/Prompts.swift windows/src/TypelessCore/Prompts.cs
macos/Sources/OpenTypeless/AudioRecorder.swift windows/src/OpenTypeless/Audio/AudioRecorder.cs` is empty.

## Not done

- **README pictures:** left as they are. There was no live arm64 run here, so `readme_images.py` had nothing to work from.
- **`hud-*` pictures:** not rendered here. No drawing code of the capsule was changed.
- **The editor's sentence** about a model that belongs to another provider is batch B's (WO-171).

## For the merge

- `docs/DESIGN.md`: the Home paragraph is one long line. If batch B edits it too, that line conflicts.
- `i18n/strings.json` and the generated `TranslationsJSON.swift`: after merging, run `python3 i18n/check.py` twice.
- `CustomMode` has a new last parameter, `modelProvider` / `ModelProvider`. B's snapshot modes with a model of their own
  should name the provider, or they count as the current one's.
- B moves settings between pages. The guard then checks its "in Settings → …" messages against the new index.
