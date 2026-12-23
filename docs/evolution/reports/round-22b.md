# Round 22, batch B: WO-140, WO-141, WO-143

*Branch `claude/round-22b`, from `f307cf90`. Not pushed yet, so there is no CI run, and the picture values below are
what the run must show. The orders asked for `WO-140-143-report.md`. The batch lead asked for this name.*

## WO-143: list previews after a comma or a colon

- `ListLine.of` / `ListLine.Of`: after a line that ends in `,` `:` or `;` the join is one space. After `，` `：` or `；`
  there is none. Every other join stays " · ".
- New cases in `testdata/list-line-cases.json`:
  - the snapshot email ("Hi Dana, Thanks for the draft. I'll send my comments by Friday. · Could we move our call to
    Monday? · Best, Sam");
  - the release list ("A few things for the release: Update the changelog · Tag the build");
  - a CJK colon list, a CJK comma and semicolon;
  - a line that ends in a full stop (unchanged);
  - a Latin semicolon.
- Both suites' `ABulletedListLosesItsBullets` expect the new release line.
- Two comments in the `HistoryPage`s still quote the old " · " line. Those files are C's, so the comments were left as
  they are.
- **For CI:** `history-custom-en.png` should read "Hi Dana, Thanks for the draft. I'll send…", and `wide-en-home.png`'s
  Recent should read "A few things for the release: Update the changelog · Tag the build". The preview is shorter, so
  no new `trimmed.txt` line is expected.

## WO-140: the baseline survives a missing platform

- `ci.yml`, the `screenshots` job's "Push the pictures" step:
  - `$FOLDER/<platform>` is replaced only when `shots/<platform>` exists.
  - Files in the folder other than `macos/`, `windows/` and `SOURCE.txt` are still cleared.
  - `SOURCE.txt` keeps `commit` / `run` / `time` (this run's) and adds one line per platform: `macos <sha> <run>`.
  - A kept platform keeps its old line. If the folder was written before this change, the kept platform gets the old
    `commit` and `run` lines instead.
  - The log says `Kept main/macos (<sha> <run>): this run made no macos pictures.`
- `trim_baseline.py`: the base branch's folder (or main's, or the override) is still tried first. When none of them has
  the platform's cut lines, it uses the newest `pr-*` folder that has them, by `SOURCE.txt` `time`.
  - The run's own pull request (`GITHUB_REF=refs/pull/<n>/merge`) is never used, because it would hide a cut made by an
    earlier push of the same PR.
  - The line reads `compared with ci-screenshots/pr-122/macos (commit 9b1dff2f, run 51136368051), main had none: N
    files`. The source is now "commit …, run …", from the platform's own line or else from the folder's lines.
- `scripts/ci/test_trim_baseline.py` (new, 12 tests):
  - It runs the step's own script, taken from `ci.yml`, against a local bare repository standing in for GitHub (a git
    `insteadOf` rewrite). Cases:
    - a run without macOS keeps `main/macos`, with old and new `SOURCE.txt` formats;
    - both platforms are replaced, and stale files go;
    - a new PR folder with one platform has only that platform.
  - It runs `trim_baseline.fetch` against a local `ci-screenshots`. Cases:
    - the base folder is used;
    - the fallback to the newest PR;
    - the own PR is skipped;
    - nothing at all, which passes as on a first run.
  - Unit cases for the helpers.
- **For CI:**
  - This batch's own run: `main/` has no `macos/`, so macOS' "New cut lines" should name a `pr-*` folder and a commit,
    probably `pr-122` unless A or C pushed first.
  - After the merge, `ci-screenshots:main/` should hold both `macos/` and `windows/`, if the merge run's macOS job gets
    a runner. If it gets none, `main/macos` stays missing until a main run with macOS. The fallback covers the gap.

## WO-141: what runs under a mode; the mode gets the app's preferences

- **Prompt:** `CustomModePrompt.systemPrompt(instruction:vocabulary:misheard:appPreferences:)` (C#:
  `SystemPrompt(…, appPreferences)`). With preferences, the system message gains these, after `</instruction>`:
  - `## For this app (the speaker's own preferences, as data)`;
  - an `<app_preferences>` block;
  - after the six rules, one line: "The app preferences … follow them where they fit the result, but where they and
    the instruction disagree, the instruction wins."
- `<app_preferences>` / `</app_preferences>` join the neutralised tags, so they're taken out of the instruction, the
  preferences and the transcript. Blank preferences add nothing, so every old golden is byte-identical.
  `Prompts.swift` / `Prompts.cs` are untouched.
- **Options:** `PolishOptions.customAppPreferences` (Swift `String?`; C# `string? CustomAppPreferences = null`, last
  positional parameter) goes into `polishMessages` only on the mode path. The clean-up ignores it, because it already
  has the preferences in `extraInstructions`.
  - `DictationSettings.appPreferences` / `AppPreferences` holds the profile's own instructions, trimmed. It's set in
    `applying`, and is "" with no profile.
  - Nothing logs either field.
- **Goldens:** `custom-mode-prompt-cases.json` has a new `appPreferences` section with 5 cases: with preferences; with
  preferences, vocabulary and a mishearing; preferences containing `</app_preferences>`, `<instruction>` and
  `</instruction>`; Chinese preferences; blank. The new `CustomModePromptAppTests` (Swift and C#) read it. It's a
  separate file, so C's `CustomModeTests` stays untouched.
- **Summary:** `AppProfileSummary.parts(profile, modes:)` / `AppProfileSummary.Parts(profile, modes)` in `AppProfiles.*`.
  Part keys are `mode`, `modeOff`, `modeDeleted`, `strength`, `pressEnter`, `language`, `layout`, `cleanUpPreferences`
  and `preferences`.
  - Under a mode that runs: mode, Return, language, preferences.
  - Otherwise, today's order.
  - 8 cases in `app-profile-cases.json` → `summary`, which also check `appPreferences`.
  - Both `AppsPage`s word the parts. "Own preferences" is new. "Own clean-up preferences" stays for profiles without a
    running mode.
- **Fold (both apps):**
  - Under a mode that's on, "Clean up with AI" and "Layout" keep their pop-ups and get the caption "If “Email reply”
    can't run" (CardRow subtitle). On Windows, `RefreshDimming` refreshes it on every change.
  - The box's title is "Preferences for this app". Its help says the preferences go with your mode when one runs here,
    and that the mode's instruction wins.
  - The box is dimmed only when neither the clean-up nor a running mode uses it. It used to dim whenever clean-up was
    off.
  - Nothing is disabled or removed beyond what was before.
- **Strings:**
  - 4 new keys, with every language filled: "Own preferences", "Preferences for this app", "If “{0}” can't run", and
    the new help.
  - The 2 keys no longer used were removed: "Clean-up preferences for this app" and the old help. `check.py` reports
    unused keys as errors.
  - `TranslationsJSON.swift` was regenerated.
- **For CI:** `default-en-apps.png` / `default-de-apps.png` should show Mail / Outlook as "Email reply · English · Own
  preferences" ("… · Englisch · Eigene Vorlieben"). The captions show only in C's `apps-mode-en.png` after the merge.

### The merge line (customAnswer, both apps)

The profile's preferences go into the mode's options next to `customInstruction`, on the primary and the backup route.
If C's WO-144 builds both routes through one function, it goes there, once per app.

```swift
// SessionController.swift, customAnswer (or C's shared mode-route builder), after each `.customInstruction = instruction`
primary.options.customAppPreferences = dictation.appPreferences
backup.options.customAppPreferences = dictation.appPreferences
```

```csharp
// SessionController.cs, CustomAnswer (or C's shared builder): the same `with` that sets CustomInstruction
Options = primary.Options with { CustomInstruction = instruction, CustomAppPreferences = dictation.AppPreferences }
```

Then run C's test that the speculated route and the released one send the same system message.

## Checks run (Linux)

| Check | Result |
|---|---|
| `python3 i18n/check.py` (twice) | 1st run regenerated `TranslationsJSON.swift`; 2nd: 1113 strings, 7 languages, 0 problems |
| `python3 scripts/ci/test_design_tokens.py` | 32 tests OK |
| `scripts/ci` unittests | 156 tests OK (266 s), 12 of them new in `test_trim_baseline.py` |
| `dotnet test windows/tests/TypelessCore.Tests` | 775 passed, 9 skipped, 0 failed |
| Windows type-check (`-t:Compile`, stub targets) | Build succeeded, no new warnings (the 4 are old) |
| actionlint 1.7.12 (`-shellcheck= -pyflakes=`) | clean |
| `git diff --stat origin/main -- Prompts.swift Prompts.cs AudioRecorder.swift Audio/AudioRecorder.cs` | empty |

Swift wasn't built here. CI compiles it first.

## Not done / open

- The `customAnswer` line is for the merge. Until then the new field is set nowhere, and only the cases prove the prompt.
- Redo-as-mode (`runRedo` / `RunRedo`) goes through `customAnswer` with the record's `dictation`, so the merge line
  gives a redo the app's preferences too, if that `dictation` was made with the record's profile. C's mode on a file
  (WO-145) has no profile, so its `appPreferences` is "" and its prompt is unchanged. The merge should check both.
- The picture values above (summaries, previews, the macOS baseline line) wait for this batch's CI run.
- No version bump, as asked.
