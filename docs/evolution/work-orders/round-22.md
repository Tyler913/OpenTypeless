# Round 22 work orders (WO-137 onward)

*Judge 18a, 2026-12-22, from `../reviews/round-18a-judge.md` (3.19.0). Every order lands on macOS and Windows together
unless it says otherwise. The usual rules apply:*
- *Each new string gets its translations, and `python3 i18n/check.py` must pass.*
- *Run `dotnet test windows/tests/TypelessCore.Tests` and the `scripts/ci` unittests.*
- ***`Prompts.swift` / `Prompts.cs` stay byte-identical, and `AudioRecorder.swift` / `Audio/AudioRecorder.cs` stay
  untouched.** Each batch's report shows `git diff --stat origin/main -- macos/Sources/TypelessCore/Prompts.swift
  windows/src/TypelessCore/Prompts.cs macos/Sources/OpenTypeless/AudioRecorder.swift
  windows/src/OpenTypeless/Audio/AudioRecorder.cs` empty. `CustomModePrompt.*` is **not** `Prompts.*` and may change,
  with its golden cases.*
- *No feature or setting is removed. Every old anchor, deep link and search title still lands.*
- *API keys, instruction text and per-app preferences are never logged.*
- *Nothing here needs a local Swift or WinUI build:*
  - *Swift compiles first on CI;*
  - *Windows' app is type-checked on Linux with the stub targets (`-t:Compile`), as in rounds 19–21;*
  - *the CI pictures and audit files are the evidence.*
- ***Each batch writes its report** in `docs/evolution/reports/WO-<first>-<last>-report.md`: the acceptance values
  (pixel positions, counts, run links) and what wasn't done. Round 21 wrote none.*

Version effect (owner's rule): fix-only is a **patch**. UI changes or a feature are a **minor**. A whole-UI or logic
rethink is a **major**, and nothing here is one. Together the three batches are **3.20.0**.

**Fewer, bigger CI runs.** Each batch is built on its own branch, and its orders are committed one by one. Push once,
after the Linux checks pass. The three batches share no source file. They meet only in `i18n/strings.json`: add keys,
never reorder, and merge by key.

Still parked: **WO-102** (the Ask and follow-up eval; needs the owner's key), WO-77 and WO-87 (both behind an eval).

## Batches

| Batch | Release alone | Orders | Kind | One line |
|---|---|---|---|---|
| **A** | 3.20.0 (minor) | WO-137, WO-138, WO-139 | UI detail / structure | An instruction box that fits its instruction, onboarding's last step names your modes and closes its gap, Home's Activity card fills its height |
| **B** | 3.20.0 (3.19.1 without WO-141) | WO-140, WO-141, WO-143 | CI / UI structure / fix | A baseline that survives a missing platform, an Apps fold that says what runs under a mode (and gives the mode the app's preferences), list previews that don't read "Hi Dana, · Thanks" |
| **C** | 3.20.0 | WO-142, WO-144, WO-145, WO-146 | feature / performance | Redo keeps up to 3 versions you can put back, a mode starts ahead of time, a mode on a transcribed file, and the pictures for both modes features |
| **D** | none (eval) | WO-102 | eval | Unchanged; owner's machine |

**Files by batch (no overlap):**
- **A:**
  - `macos/Sources/OpenTypeless/ShortcutPage.swift`, `windows/src/OpenTypeless/UI/Pages/ShortcutPage.cs` (the
    instruction box in `CustomModeFold` only);
  - `macos/Sources/OpenTypeless/DesignSystem.swift`, `windows/src/OpenTypeless/UI/DesignSystem.cs` (if the box's fit
    helper or the fade overlay lives there);
  - `macos/Sources/OpenTypeless/Onboarding.swift`, `windows/src/OpenTypeless/UI/OnboardingWindow.cs`;
  - `macos/Sources/OpenTypeless/HomePage.swift`, `windows/src/OpenTypeless/UI/Pages/HomePage.cs`, and the heat map's
    shared sizing if it has one (`testdata/row-fit-cases.json` and its readers: A owns them this round).
- **B:**
  - `.github/workflows/ci.yml` (the `screenshots` job only), `scripts/ci/trim_baseline.py`, the new
    `scripts/ci/test_trim_baseline.py`;
  - `macos/Sources/OpenTypeless/AppsPage.swift`, `windows/src/OpenTypeless/UI/Pages/AppsPage.cs`;
  - `macos/Sources/TypelessCore/AppProfiles.swift`, `windows/src/TypelessCore/AppProfiles.cs`,
    `testdata/app-profile-cases.json`;
  - `macos/Sources/TypelessCore/CustomModePrompt.swift`, `windows/src/TypelessCore/CustomModePrompt.cs`,
    `testdata/custom-mode-prompt-cases.json`, `PolishClient.swift` / `PolishClient.cs` (the options field only);
  - `macos/Sources/TypelessCore/ListLine.swift`, `windows/src/TypelessCore/ListLine.cs`, `testdata/list-line-cases.json`.
- **C:**
  - `macos/Sources/OpenTypeless/SessionController.swift`, `windows/src/OpenTypeless/Session/SessionController.cs`,
    `SessionController.Automation.cs`;
  - `macos/Sources/OpenTypeless/History.swift`, `windows/src/OpenTypeless/Services/History.cs`;
  - both `HistoryPage`s, `windows/src/OpenTypeless/UI/RedoMenu.cs`;
  - `macos/Sources/TypelessCore/CustomModes.swift`, `windows/src/TypelessCore/CustomModes.cs`,
    `testdata/custom-mode-cases.json`, the new `RedoVersions` (`TypelessCore`, both apps) and
    `testdata/redo-version-cases.json`;
  - `UISnapshots.swift`, `UISnapshots.cs`, `scripts/ci/check_snapshots.py`, `scripts/ci/test_checks.py` (new picture
    names);
  - `scripts/ci/run_dictation.py`, `scripts/ci/fake_provider.py`, `Automation.swift` / `Automation.cs` (a `--mode`
    flag for the packaged-app run only, if WO-144 takes that route).
- **All:** `i18n/strings.json`, by key.

Notes for the merge:
- WO-141 (B) adds `PolishOptions.customAppPreferences` and its place in the mode's prompt. WO-144 (C) starts a mode's
  request ahead of time with the same route as `customAnswer`, and builds both through one function. Neither batch can
  set the new field from `customAnswer` alone: B doesn't own `SessionController`, and C doesn't have the field. **The
  merge adds that one line** (the profile's preferences into `customAppPreferences`, both apps), then runs C's test that
  the speculated route and the released one send the same system message.
- WO-146 (C) makes `apps-mode-en.png`, a fold with a mode chosen. B's WO-141 is judged on it after the merge. B's own run
  shows the summary (`default-*-apps.png`) and the cases.
- WO-140 changes only how pictures are kept. If C's new pictures land first, nothing changes for them.

---

## Batch A: Keys & modes, onboarding, Home

### WO-137 — The instruction box fits its instruction, and Windows fades its edges (UI)

**Why**
- A mode's instruction is the longest text a user writes in Settings, and the box shows about 5 lines. The sample is
  three paragraphs, about 7 lines at the box's width. Its third paragraph is out of sight on both apps
  (`pr-122/*/en-light-used/keys-custom-mode-edit-en.png`).
- macOS fades the cut line (WO-133). Windows cuts "them" in half against the box's bottom edge, with no fade and no
  bottom padding.

**Done looks like**
- The instruction box's height follows its text: at least 4 lines, **at most 12**, then it scrolls. It grows as the user
  types.
  - macOS: `NoteEditor`'s height from the text's measured height at its width (as `TextField(axis: .vertical)` with
    `lineLimit(4...12)` would, if that's simpler).
  - Windows: `MinHeight` / `MaxHeight` from the line height × 4 / 12, `TextWrapping.Wrap`, the `ScrollViewer` showing
    past 12.
- Windows: the same fade as WO-130's answer, two 12-px overlays from the box's fill to clear, shown only when there's
  more above or below. The text keeps a bottom padding of `Space.S`.
- The Style editors may share it if it's one modifier or helper. They don't have to.

**Acceptance**
- `keys-custom-mode-edit-en.png` (en-light-used, both apps): the sample's three paragraphs are all visible. The box ends
  within one line of its last line (the report gives the box's and the text's y values).
- The ink check still passes for `keys-custom-mode-edit-en.png`. If the box moved out of the ink band
  (`check_snapshots.py:1012`, C's file this round), the report says so, and the merge moves the band.
- No new `squeezed.txt` / `clipped.txt` line. `layout.txt`'s `default-en-keys.png` columns stay within 25 %.

**Kind / size** UI · S. **Files** both `ShortcutPage`s (the `CustomModeFold` box), `DesignSystem.swift` /
`DesignSystem.cs` if a helper goes there.

### WO-138 — Onboarding's last step names your modes and closes its gap (UI)

**Why**
- The last step's "More:" line names Ask, Translate and Edit selection but not your modes, the feature 3.18.0 and
  3.19.0 were about (open since 17b).
- Between that line and "Start dictating" there's a hole of about 140 px, while the cards sit high
  (`pr-122/macos/de-dark/onboarding-de-4.png`, `pr-122/windows/fr-light/onboarding-fr-4.png`).

**Done looks like**
- "More:" gets a fourth item, "Your modes", with the sparkles glyph. It's a link to Keys & modes › Your modes, landed as
  the panel's tile lands (`SettingsAnchor(page: .keys, section: HomeMode.sectionTitle, row: "Your modes")` on macOS, the
  same anchor on Windows). The link "Set them in Keys & modes ›" stays.
  - If the line no longer fits on one line in de / fr, it wraps between whole items (`ListLine.WrappingBetweenItems`),
    never inside one.
- The step's content is centred in the space above the button: the title, cards and More line move down together.
  Every other step is unchanged.

**Acceptance**
- `onboarding-{en,de,fr,zh}-4.png` (both apps, light and dark): "Your modes" is on the More line. The gap between the
  More line's bottom and the button's top is within 40 px of the gap between the dots and the title (the report gives
  both).
- No new `squeezed.txt` / `clipped.txt` line. macOS' side check (WO-126) lists nothing for `onboarding-*-4`.

**Kind / size** UI · S. **Files** `Onboarding.swift`, `OnboardingWindow.cs`, `i18n/strings.json`.

### WO-139 — Home's Activity card fills its height (UI)

**Why**
- At the default size, the Activity card has a band of about 50 px between its title and the month row, and the grid
  sits low in the card (`pr-122/{macos,windows}/de-dark/default-de-home.png`; it's in en too). The card is as tall as
  the stats card beside it, and the grid is sized from the width only.

**Done looks like**
- The grid's cell size comes from **both** the width and the height left under the title:
  `cell = min(fitWidth(weeks), fitHeight(7 rows + month row))`, clamped to today's minimum and a maximum of 16 pt / px.
  The number of weeks still comes from the width.
- The grid is top-aligned under the title with `Space.M`. If height is left over at the maximum cell, it goes under the
  grid, not above it.
- One shared function per app, with cases in `testdata/row-fit-cases.json` (a new `activityGrid` section: card width,
  card height → weeks, cell). A owns that file this round.

**Acceptance**
- `default-de-home.png` and `default-en-home.png` (dark and en-light-used, both apps): the month row's top is at most
  `Space.M` + 4 px under the title row's bottom (the report gives the y values).
- `wide-en-home.png` and `narrow-en-home.png`: the grid shows at least as many weeks as in 3.19.0.
- No new `squeezed.txt` / `clipped.txt` line.

**Kind / size** UI · S. **Files** both `HomePage`s, `testdata/row-fit-cases.json`, its readers in both test suites.

Batch A alone: **3.20.0** (UI changes).

---

## Batch B: the baseline, the Apps fold, list previews

### WO-140 — The CI baseline survives a missing platform (CI)

**Why**
- `ci-screenshots:main/` holds only `windows/`. The `screenshots` job does `rm -rf "$FOLDER"`, then copies only the
  artifacts it could download (`ci.yml:218-220`). A main run whose macOS arm64 job got no runner (LOOP-LOG 3.19.0:
  "0 steps, cancelled after 15 minutes") wiped `main/macos`.
- Since then, macOS' summary says "no folder of main on ci-screenshots has macos cut lines: the gate passes as on a first
  run" (`pr-122/macos/summary.md`). The relative rule for `trimmed.txt` and `wordbreaks.txt` is blind on macOS.

**Done looks like**
- The `screenshots` job replaces **only the platforms it has**:
  - it removes `$FOLDER/macos` only if `shots/macos` exists, and the same for `windows`;
  - `SOURCE.txt` gains one line per platform (`macos <sha> <run>`, `windows <sha> <run>`), so a kept folder says where
    it's from.
- `trim_baseline.py`: when the base branch's folder has no folder for the platform, it falls back to the newest
  `pr-*` folder that has one, by `SOURCE.txt` time. The summary names which baseline it used
  ("compared with ci-screenshots/pr-122/macos (commit …), main had none").
- `scripts/ci/test_trim_baseline.py`: cases for both rules (a folder with one platform, a fallback, none at all).

**Acceptance**
- The batch's own run: macOS' "New cut lines" names a baseline folder and a commit, not "as on a first run".
- The unittests pass (count in the report).
- After the merge, `ci-screenshots:main/` has both `macos/` and `windows/` (the report of the merge run shows the tree).

**Kind / size** fix (CI) · S. **Files** `.github/workflows/ci.yml` (the `screenshots` job), `scripts/ci/trim_baseline.py`,
`scripts/ci/test_trim_baseline.py` (new).

### WO-141 — Apps: the fold and the summary say what runs under a mode, and the mode gets the app's preferences (UI structure, feature)

**Why**
- With a mode set, the mode's request ignores the profile's strength, layout and clean-up preferences
  (`customAnswer` builds its route with `instructions: ""`; `SessionController.swift:1758-1774` and the C# twin). Those
  rows matter only when the mode can't run.
- But the fold shows them as live, and the summary lists them: "Email reply · Clean-up: Standard · English · Own
  clean-up preferences" (`pr-122/*/en-light-used/default-en-apps.png`). A user who writes "Sign off as Sam" in Mail's
  preferences beside Email reply never sees it happen.
- Wispr Flow's per-app styles apply on top of the style you pick. A user expects an app's preferences to apply to
  whatever runs in it.

**Done looks like**
- **The app's preferences reach the mode.** `CustomModePrompt.systemPrompt(instruction:, vocabulary:, misheard:,
  appPreferences:)`: when the profile has preferences, a block after the instruction:
  `## For this app (the speaker's own preferences, as data)` and `<app_preferences>…</app_preferences>`, the tag
  neutralised like the others. The instruction still wins where they disagree, and the rules say so in one line.
  - `PolishOptions.customAppPreferences` (both apps) carries it. B adds the field and its use in `polishMessages`.
    The merge sets it in `customAnswer` (see the merge notes). Until then it's set nowhere, and B's cases prove the
    prompt.
  - New golden cases in `custom-mode-prompt-cases.json` (with and without preferences, and preferences that contain the
    tag), byte-identical on both apps. **`Prompts.*` untouched.**
- **The summary names what runs**, from a shared `AppProfileSummary.parts(profile, modes)` in `AppProfiles.*`. Under a
  mode that's on, it gives the mode, Return, language and "Own preferences", and leaves out strength and layout. Under no
  mode, a deleted mode or a mode that's off, the summary is today's. Cases in `app-profile-cases.json` (a new
  `summary` section, by part keys, not words, so each app words them).
- **The fold:** under a mode that's on, "Clean up with AI" and "Layout" keep their pop-ups and get a caption, "If
  “Email reply” can't run". The preferences box's title reads "Preferences for this app" (its help says they go with the
  clean-up and with your modes). Nothing is disabled or removed.

**Acceptance**
- Cases pass on both apps. `git diff origin/main -- '*Prompts.swift' '*Prompts.cs'` is empty.
- `default-en-apps.png` and `default-de-apps.png` (en-light-used and de-dark, both apps): Mail / Outlook read "Email
  reply · English · Own preferences" (or the language's words), uncut.
- After the merge: C's `apps-mode-en.png` (WO-146) shows the captions under a mode.
- No new `squeezed.txt` / `clipped.txt` line.

**Kind / size** UI + feature · M. **Files** both `AppsPage`s, `AppProfiles.swift`, `AppProfiles.cs`,
`testdata/app-profile-cases.json`, `CustomModePrompt.swift`, `CustomModePrompt.cs`,
`testdata/custom-mode-prompt-cases.json`, `PolishClient.swift` / `PolishClient.cs` (the options field), `i18n/strings.json`.

### WO-143 — List previews don't put " · " after a comma or a colon (fix)

**Why**
- A preview joins a dictation's lines with " · ". After a line that ends in a comma or a colon, it reads "Hi Dana, ·
  Thanks for the draft." and "A few things for the release: · Update the changelog"
  (`pr-122/*/en-light-used/history-custom-en.png`, `wide-en-home.png`'s Recent). That's every email-style dictation,
  which Email reply makes common.

**Done looks like**
- `ListLine` (both apps): when the line before ends in `,` `:` `;` `，` `：` or `；`, the join is a single space (none
  after the CJK ones), not " · ". Every other join is unchanged.
- Cases in `list-line-cases.json`: an email greeting, a list after a colon, a CJK colon, a line that ends in a full stop
  (unchanged).

**Acceptance**
- Cases pass on both apps.
- `history-custom-en.png` (both): the list row reads "Hi Dana, Thanks for the draft. · Could we…". `wide-en-home.png`:
  "A few things for the release: Update the changelog · Tag the build · …".
- No new `trimmed.txt` line beyond the expected previews.

**Kind / size** fix · XS. **Files** `ListLine.swift`, `ListLine.cs`, `testdata/list-line-cases.json`.

Batch B alone: **3.20.0** (WO-141 changes a request and a screen). Without WO-141: **3.19.1**.

---

## Batch C: versions, a mode ahead of time, a mode on a file, pictures

### WO-142 — Redo keeps up to 3 earlier versions, and any of them can be put back (feature)

**Why**
- WO-136 keeps the text a redo replaced as `redoneFrom`, one string. A second redo overwrites it, so after two redos the
  dictation's original output is gone (`SessionController.swift` `runRedo`, `SessionController.Automation.cs` `RunRedo`).
- "Before the redo" is selectable text with no action. A user who tried "As a mode ▸ Email reply" and preferred the
  original has to select and copy it by hand. No picture shows it.

**Done looks like**
- `DictationRecord.earlierVersions: [EarlierVersion]` (`text`, `label`, `at`): newest first, **at most 3**, the oldest
  dropped. The label names what made the text it holds ("Clean-up · Standard", "Email reply", "Translated · German",
  "As said"). A record with `redoneFrom` loads it as one version labelled "Before the redo", and `redoneFrom` is no
  longer written. Old files load.
  - A shared `RedoVersions.push(earlier:, label:, into:)` in TypelessCore (both apps), with cases in
    `testdata/redo-version-cases.json`: push to empty, the cap, the same text twice (not kept), migration from
    `redoneFrom`.
- History's detail: "Earlier versions · 2", a disclosure. Each version is its label, the time and the text (at most 6
  lines, then "Show all"), with **Copy** and **Use this version**.
  - Use this version swaps: the version becomes the record's text (polished, inserted, mode and name as it was made),
    and the text it replaces is pushed as a version. It's copied to the clipboard as a redo's result is, and never
    pasted.
  - Undo isn't needed: swapping back is one click.
- Search finds a record by its current text only, as today.

**Acceptance**
- Unit cases on both apps.
- WO-146's `history-redone-en.png` (en-light-used, both): two versions with their labels and both buttons, uncut.
- An automation-level test where the apps have one (or Core's `ProfileModeRunTests` pattern): redo twice, and the
  original output is still the second version. Use this version restores it.

**Kind / size** feature · M. **Files** `History.swift`, `History.cs`, `SessionController.swift`,
`SessionController.Automation.cs`, both `HistoryPage`s, the new `RedoVersions.swift` / `RedoVersions.cs`,
`testdata/redo-version-cases.json`, `i18n/strings.json`.

### WO-144 — A mode starts ahead of time when the speaker pauses (performance)

**Why**
- Since WO-135, a profile's mode runs on every dictation in that app (Mail, Outlook). The clean-up starts when the
  speaker pauses (`speculationChanged`), and a long one starts early (`settledChanged`). A mode does neither: both skip
  `mode == .custom` and `record.isCustom` (`SessionController.swift:1920-1930`, C# `SpeculationChanged`). So the text
  arrives a whole request after the key is let go, often 1–3 s with an email-length answer.
- When the mode's answer is unusable, the clean-up starts only then, so a failure costs two requests in a row.

**Done looks like**
- `speculationChanged` covers a mode (a key's or a profile's). When the speaker pauses, it starts the mode's request on
  the transcript so far, with **the very route `customAnswer` builds**: one function makes it for both, so WO-141's app
  preferences go with it.
  - At release, `process` takes it over when the laid-out transcript, the mode's id and its instruction are unchanged.
    Otherwise it drops it (counted as discarded, as a speculative clean-up is).
  - Only a transcript under `SegmentedPolish.needsParts`, as for the clean-up. Not near the spend limit
    (`EarlyPolish.allowed`'s spend rule).
  - A mode's request is never sent twice for one pause: a pause on the same transcript reuses the one out.
- On a mode's failure (unusable answer or error), the clean-up starts at once. When a speculative clean-up of the same
  transcript already ran, it's taken over.
- The rule for "take over or drop" is a shared function, `ModeSpeculation.reuses(speculated:, released:)` in
  `CustomModes.*`, with cases in `custom-mode-cases.json` (same, transcript changed, mode changed, instruction edited
  meanwhile, translation chord pressed).
- The session note says `mode request started ahead of time (speaker paused)` and, at release, `… taken over` or
  `… dropped`. `record.timing` gets the time saved ("ahead"), as the clean-up's does, so History's details show it.

**Acceptance**
- Cases pass on both apps.
- **On CI:** `run_dictation.py` runs the packaged app once more with a mode (an automation flag `--mode <id>` for
  `--transcribe-file --realtime`, using the snapshot sample mode, and `fake_provider.py` counting requests by system
  message). The log has "started ahead of time" and "taken over", and the fake provider saw **one** mode request. If
  the realtime path can't pause before its end, the report says so, and the cases are the evidence.
- A test that the speculated route's system message equals the released one's (it runs after B's WO-141 is in, in the
  merge).

**Kind / size** performance · M. **Files** `SessionController.swift`, `SessionController.cs`, `CustomModes.swift`,
`CustomModes.cs`, `testdata/custom-mode-cases.json`, `scripts/ci/run_dictation.py`, `scripts/ci/fake_provider.py`,
`Automation.swift` / `Automation.cs` (the flag).

### WO-145 — Run one of your modes on a transcribed file (feature, competitor)

**Why**
- MacWhisper runs a prompt on a transcript, and Superwhisper processes a file with a mode. Here a transcribed file
  can't be redone at all: `RedoMenu.applies` excludes `isFile` (`HistoryPage.swift:2430`, `RedoMenu.cs`). Yet "Notes de
  réunion" on an hour of meeting audio is exactly what modes are for, and the path exists (one request, the mode's own
  prompt).

**Done looks like**
- A file record's More menu gets "As a mode ▸" with each mode that's on. "Clean up again" and "Translate" stay
  dictation-only, as today.
- The mode runs on the file's transcript, **up to `CustomModes.fileTranscriptLimit` = 60,000 characters** (about an
  hour of speech). Past that, the submenu is disabled with the reason: "This transcript is too long for a mode (about
  60,000 characters at most)". `CustomModePrompt.maxTokens` stays capped at 8,192.
- The result becomes the record's text, the transcript stays as it was, and the earlier text is pushed as a version
  (WO-142). The record keeps `isFile`, its source name and its audio. Its chip shows the mode.
- The HUD shows its working state as a redo does, and the result is copied.
- Billing is as a clean-up request, counted once.

**Acceptance**
- Unit cases in `custom-mode-cases.json` for the limit (under, at, over, CJK counted by characters).
- `Prompts.*` untouched.
- An automation-level test (or Core's `ProfileModeRunTests` pattern): a file record redone as slot 1's mode sends the
  instruction once. Its text is the answer, and the transcript is unchanged.

**Kind / size** feature · S–M. **Files** both `HistoryPage`s, `RedoMenu.cs`, `SessionController.swift`,
`SessionController.Automation.cs`, `CustomModes.swift`, `CustomModes.cs`, `testdata/custom-mode-cases.json`,
`i18n/strings.json`.

### WO-146 — Pictures for a mode per app and for redo (CI evidence)

**Why**
- No picture shows an app profile's fold with a mode chosen, or a redone record. Both 3.19.0 features were judged from
  code alone.

**Done looks like**
- **`apps-mode-en.png`** (en-light-used, both apps): the Apps page with Mail (macOS) / Outlook (Windows) **first** and
  open, its Mode on "Email reply". It uses the sample data for this picture only: `UISnapshots` orders the profiles, and
  `AppsPage` already opens the first one in snapshots.
- **`history-redone-en.png`** (en-light-used, both apps): History on a sample record redone twice (Email reply over a
  clean-up), with "Earlier versions · 2" open (WO-142).
- Both names go into `check_snapshots.py`'s expected pictures for the used scenario, with `test_checks.py` cases.
  `history-redone-en.png` joins the ink check (the versions' band).

**Acceptance**
- Both pictures exist on both apps in `pr-<n>/*/en-light-used/`, and the summary counts them.
- No `squeezed.txt` / `clipped.txt` line for either.

**Kind / size** CI · S. **Files** `UISnapshots.swift`, `UISnapshots.cs`, `scripts/ci/check_snapshots.py`,
`scripts/ci/test_checks.py`.

Batch C: **3.20.0** (features).

---

## Next round (not ordered)

- **The panel's Your modes tile** could list your modes with their keys in a small fold (at most 6), and say which mode
  the app in front runs ("In Mail: Email reply").
- **macOS arm64 runner gap:** two main runs got no arm64 runner (LOOP-LOG 3.19.0). WO-140 keeps the baseline, but
  whether to fall back to the Intel runner for the pictures is the owner's call (the Liquid Glass captures need arm64).
- **Windows' French allowances** show in one theme each (`settings-fr-home` in fr-light, `narrow-fr-home` in fr-dark).
  If either starts showing in both themes or disappears, delete or move its line.
- **Subtitles from a file** (MacWhisper's SRT / VTT): still needs segment timings.
- **WO-102** is still parked. It needs the owner's key.
