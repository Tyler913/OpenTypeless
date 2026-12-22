# Round 18a judge: 3.19.0 (main `2b5f0789`, PR 122), both apps

*Judge 18a, 2026-12-22. Pictures: the `ci-screenshots` branch, `pr-122/{macos,windows}/…`. Its `SOURCE.txt` is commit
`9b1dff2f` (run 51136368051), the last commit of PR 122 (`2b5f0789` is the merge). I read both `summary.md` files, every
scenario's `squeezed.txt` / `clipped.txt` count, both `en-light-used/layout.txt`, and `scripts/ci/trim-allow.txt`. I looked
at these pictures:*
- *Keys & modes: `default-en-keys`, `keys-custom-modes-en`, `keys-custom-modes-full-en`, `keys-custom-mode-edit-en`
  (en-light-used, both; the edit box cropped and enlarged), `narrow-de-keys-custom-modes` (de-dark, both),
  `default-fr-keys` (Windows fr-light), `wide-fr-keys` (macOS fr-light), `default-zh-keys` (macOS zh-light);*
- *Apps: `default-en-apps` (en-light-used, both), `default-de-apps` (de-dark, both), `default-zh-apps` (Windows zh-light),
  `narrow-en-apps` (macOS en-light-used);*
- *Home: `wide-en-home` (both), `default-en-home` and `narrow-en-home` (Windows en-light-used), `default-de-home`
  (de-dark, both);*
- *History: `history-custom-en` (both), `default-en-history` (Windows);*
- *HUD: `hud-answer-long` (en-light, both), `hud-custom` (en-light and de-dark, both);*
- *`popover-de` (macOS de-dark), `popover-zh` (Windows zh-light), `scratchpad-de` (de-dark, both), `onboarding-fr-4`
  (Windows fr-light), `onboarding-de-4` (macOS de-dark).*

*I read the code at `claude/judge-18a` (= main, 3.19.0): the WO-135 and WO-136 commits (`31ed7c0e`, `f0ccbb61`,
`11bdab99`) in full, both `WriteQueue`s, `WriteQueueTests.cs`, the `ci.yml` screenshot job and timing legs. **There are no
batch reports for round 21** in `docs/evolution/reports/` (the newest is `WO-123-125-report.md`); the LOOP-LOG entry is
the only account of what was checked. Facts from CI:*
- *`New cut lines`: "none" on both. Unexpected `trimmed.txt` 0 everywhere; every `wordbreaks.txt` and `clipped.txt` is
  empty. `squeezed.txt` is empty on macOS. On Windows it has the two allowed lines (fr-light `settings-fr-home.png`,
  fr-dark `narrow-fr-home.png`).*
- *Ink: every listed picture is inked on both apps (Windows `hud-answer-long.png` 7.85 % in en-light; it was blank).*
- *macOS' New-cut-lines step says "no folder of main on ci-screenshots has macos cut lines: the gate passes as on a first
  run". `ci-screenshots:main/` holds only `windows/` (see "The gate").*
- *The perf build took 98 s (LOOP-LOG), down from 253 s. `git diff 61ceded9 HEAD` of `Prompts.*` and `AudioRecorder*` is
  empty.*

The scale is the same as 13a–17b. A 10 is better than anything on the market, and a 5 is the average competitor. Scores
are conservative: a score drops for anything the owner would see in a week of daily use. Δ is against **17b** (3.18.0),
and the rows are the same.

## Scores (3.19.0 vs 17b)

| Module | macOS | Δ | Windows | Δ | Main evidence |
|---|---|---|---|---|---|
| Home | 9.5 | +0.25 | 9.25 | +0.5 | **WO-132 holds:** at wide the mode grid's right edge meets the Recent card's (x≈1514 macOS, x≈1508 Windows, `wide-en-home.png`). Windows' three columns are equal (`default-en-home.png`). **Still, both:** at the default size the Activity card has a band about 50 px tall between its title and the month row, and the grid sits low in its card (`*/de-dark/default-de-home.png`) |
| Recording & text + General | 9.25 | 0 | 9.25 | 0 | Unchanged |
| Keys & modes | 9.75 | +0.25 | 9.5 | +0.25 | **WO-133 holds:** "Your modes · 3 of 6" is its own section, and the columns are 820 / 701 (macOS) and 832 / 764 (Windows, `en-light-used/layout.txt`; they were 934 / 532 and 955 / 581). Windows' highlight now takes in the glyph (`keys-custom-modes-en.png`). **WO-131 holds:** Windows' editor keeps the line breaks. **Still:** both instruction boxes are about 5 lines tall, so the sample's third paragraph is out of sight. macOS fades the 6th line. Windows cuts "them" in half against the box's bottom edge, with no fade and no padding (`keys-custom-mode-edit-en.png`, enlarged) |
| Words + Style | 9.5 | 0 | 9.5 | 0 | Unchanged in the pictures. Windows' snippet box got WO-131's fix, but no picture shows a multi-line expansion |
| Apps | 9.25 | 0 | 9.0 | +0.25 | **New:** the Mode row comes first in the fold, and Mail / Outlook read "Email reply · Clean-up: Standard · English · Own clean-up preferences" (`default-en-apps.png`, both). **But** once a mode is set, the mode's request ignores the profile's strength, layout and clean-up preferences (`customAnswer` sends `instructions: ""`). The rows stay live, and the summary lists them as if they applied (issue 1). No picture shows a fold with a mode chosen. Windows +0.25 for WO-131's preferences box |
| AI providers: keys | 9.25 | 0 | 9.0 | 0 | Unchanged |
| AI providers: models & spend | 9.25 | 0 | 8.75 | 0 | Unchanged |
| History | 9.75 | 0 | 9.75 | 0 | **17b's title is fixed:** "What “Email reply” changed" (`history-custom-en.png`, both). **But** "Before the redo" keeps only the last version, and each redo overwrites it (`redoneFrom`). It can't be copied as a whole or put back, and no picture shows it (issue 2). **Small:** a list preview joins lines after a comma or colon with " · ", so it reads "Hi Dana, · Thanks for the draft." and "for the release: · Update" (both apps, History and Home's Recent) |
| Scratchpad / panel / search / sidebar | 9.5 | 0 | 9.5 | 0 | Unchanged. The panel's context menu gets an "As a mode" section with every mode that's on (macOS), up to 6 more items |
| Onboarding | 8.75 | 0 | 9.0 | +0.25 | **WO-134 holds on Windows:** the fr gesture lines aren't listed any more (`onboarding-fr-4.png`). **Still, both:** "More:" names Ask, Translate and Edit selection, but not your modes. Step 4 also leaves a gap of about 140 px between that line and the button (`onboarding-de-4.png`, `onboarding-fr-4.png`) |
| HUD | 9.5 | 0 | 9.5 | +1.0 | **WO-130 holds:** Windows draws lines 18–30, with "18." faded at the top (`windows/en-light/hud-answer-long.png`), as macOS does. **WO-134 holds:** "Förmliche…" on both (`hud-custom.png`) |
| Performance | 9.25 | 0 | 8.75 | +0.25 | **WO-129:** Windows' `Flush` writes on its caller's thread at quit. I read it and found no ordering or double-write bug, and the busy-pool test runs alone in its own collection. **New cost:** a profile's mode now runs on every dictation in that app. A mode never starts ahead of time (`speculationChanged` and `settledChanged` skip it), and when it fails, the clean-up starts only after the failure. So a dictation in Mail waits for a whole request after the key is released, or two after a failure (issue 4) |
| Accuracy / LLM quality | 7.75 | 0 | 7.75 | 0 | No eval yet (WO-102 parked) |
| Feature completeness | 10.0 | 0 | 10.0 | +0.25 | **A mode per app** and **redo as a mode** close 17b's two named gaps (Superwhisper's per-app modes and re-processing). Windows' editor keeps every paragraph now. What's left: a mode on a **transcribed file** (MacWhisper's prompts on a transcript; `RedoMenu.applies` excludes files) |

Averages: macOS **9.30** (17b: 9.27, +0.03), Windows **9.18** (17b: 8.98, +0.20).

Windows' gain is most of 17b's loss coming back. Both MUST-FIXes (the blank answer and the dropped paragraphs) hold, and
Home's equal columns land. macOS' gain is small because the new feature brings a new confusion on the Apps page.

## What improved since 17b

- **Both 17b MUST-FIXes hold.** Windows' long answer is drawn and faded (WO-130), and every multi-line Windows box keeps
  its line breaks, with a Linux guard test (WO-131).
- **Keys & modes has a balanced structure** (WO-133). Your modes are a section with a count, and the left column is
  1.17× the right one (was 1.76×).
- **Home's mode grid** fills the column at every size, with equal columns on Windows (WO-132).
- **A mode per app** (WO-135): a Mode row first in each profile, fallback to the clean-up when the mode is deleted or
  off, and "Mode deleted" kept in the pop-up so Undo can bring the mode back.
- **Redo as a mode** (WO-136), with the comparison titled by the mode's name.
- **The gate** (WO-127): absolute squeezed / clipped rules, stale allowances listed, and an ink check that would have
  caught 3.18.0's blank answer. macOS' side check is back, scoped by picture (WO-126). The perf build is 98 s (WO-128).
  The timing tests run outside coverage with their original limits (WO-129).

## Does the structure hold with long content?

**Yes, with one proportion left over and one new soft spot.**
- **Keys & modes balances** with 0, 3 and 6 modes (`wide-fr-keys`, `default-en-keys`, `keys-custom-modes-full-en`).
  With 6, the right column is longer (it now holds Your modes), but by less than a card.
- **Bounded lists:** all bounded. Your modes are capped at 6. App profiles scroll in their own 560-pt list, with a fade
  on the cut row ("Terminal", `default-*-apps.png`). Redo's "Before the redo" is one text, not a list. If it grows into
  versions (WO-142), it must be capped.
- **The instruction box is too short for the instructions it holds.** The sample is three paragraphs and about 7 lines
  at the box's width, but the box shows 5. An instruction is the one long text a user writes in Settings. It should grow
  to fit, up to a cap, and only then scroll (WO-137).
- **Home's Activity card** doesn't use its height at the default size: there's a ~50 px band above the months (both apps,
  de-dark). It's the one proportion break left on Home (WO-139).

## The gate: what it can and can't see

- **macOS has had no baseline since 3.18.0's merge.** `ci-screenshots:main/` holds only `windows/` (`main/SOURCE.txt` is
  `61ceded9`). The `screenshots` job does `rm -rf "$FOLDER"` and copies only the artifacts it could download
  (`ci.yml:218-220`). So a main run whose macOS arm64 job got no runner (LOOP-LOG: "0 steps, cancelled after 15 minutes")
  wiped `main/macos`. Since then, macOS' relative rule for `trimmed.txt` and `wordbreaks.txt` has compared against
  nothing. It still passes only because every count is 0. Squeezed and clipped lines are absolute now (WO-127), so only
  the relative half is blind (WO-140).
- **The two Windows French allowances show in one theme each.** `settings-fr-home.png` is squeezed in fr-light only, and
  `narrow-fr-home.png` in fr-dark only. A theme shouldn't change a layout. Both are allowed and read whole, so this is a
  note: if it moves, the absolute rule will say so.
- **The ink check works** (WO-127). It found Windows' blank answer on this batch's first run, and every band is inked
  now.

## Correctness: WO-129, WO-135, WO-136

- **`WriteQueue.Flush` (both apps):** correct as far as I can read it.
  - One write is in flight at a time, because `Drain` waits while `_inFlight` is set.
  - Writes stay in order (`TakeNext` takes the oldest), each happens once, and `Cancel` still waits for the write in
    flight, whoever writes it.
  - `Flush` is called only at quit (`AppDelegate.swift:206`, `App.xaml.cs:157/266`, `TrayIcon.cs:183`), so writing on the
    UI thread there costs nothing new.
  - `FlushWritesEvenWhenThePoolIsBusy` starves the pool, but its collection has `DisableParallelization = true`, so it
    doesn't slow other tests.
- **A mode per app (WO-135): one product bug, no crash or data bug.**
  - The bug: `customAnswer` (`SessionController.swift:1758-1774`, and its C# twin) builds the route with
    `instructions: ""` and ignores the strength and the layout. So with a mode set, the profile's "Clean up with AI",
    "Layout" and "Clean-up preferences for this app" matter only when the mode can't run. The fold shows them as live,
    and `AppProfileFold.summary` lists them (`AppsPage.swift:582-595`). A user who writes "Sign off as Sam" in Mail's
    preferences, next to Email reply, never sees it happen (WO-141).
  - The session wiring is sound. The mode is read at release, a translate or edit chord takes the recording from it,
    and switching back gives it back. The badge is set at start (`SessionController.swift:855`), and speculative and
    early clean-ups are skipped.
  - The order asked for an automation test through `SessionController`. What shipped, `ProfileModeRunTests`, repeats the
    session's steps in Core. The session's own wiring is untested on both apps.
- **Redo as a mode (WO-136): correct, but thin.**
  - The mode is re-read when the menu item runs and again in `runRedo`. A deleted or switched-off mode leaves the record
    unchanged and says so. A failed answer does the same.
  - `record.translation = …` resets `mode` before `mode = "custom"` is set, so a translation redone as a mode doesn't
    keep "translate".
  - **But `redoneFrom` holds one version.** A second redo overwrites the first, so the dictation's original output is
    lost after two redos. There's also no "use this version" action. The order asked for "Kept versions, as other redos
    do", but no such list existed, and what shipped is one disclosure with selectable text (WO-142).
  - `redo-last?mode=` takes an ID **or a name**, so a link can run any mode that's on. That's the same trust as today's
    `redo-last?cleanup=`, so it's fine.

## Allowances

`scripts/ci/trim-allow.txt` has 2 lines. Both are still matched on Windows and listed as stale on macOS, as the file's
rule expects (one app's stale line is kept while the other app still matches it). **Fine.**

## Issues ranked by impact

1. **Apps: with a mode set, three rows and the summary describe settings that don't apply** (both apps, UI structure).
   Strength, layout and per-app preferences are fallback-only under a mode, but they look live. **Fix (WO-141):** the
   summary names what runs. Under a mode, those rows say what they're for ("If Email reply can't run"), and the mode
   gets the per-app preferences as context, which is what a user would expect.
2. **Redo keeps one earlier version, which a second redo overwrites, and it can't be put back** (both apps). **Fix
   (WO-142):** up to 3 earlier versions (bounded), each with Copy and "Use this version". A picture shows it.
3. **The macOS baseline is gone** (CI): a missing artifact wipes a platform's folder on `ci-screenshots`. **Fix (WO-140).**
4. **A profile mode always waits for a whole request after the key is released** (performance). The speculative
   clean-up skips modes, and a failed mode's fallback starts only after the failure. **Fix (WO-144):** a mode's request
   starts when the speaker pauses, under the clean-up's speculation rules.
5. **The instruction box is 5 lines tall, and Windows cuts its last line flat** (Keys & modes). **Fix (WO-137).**
6. **Home's Activity card has a ~50 px empty band** at the default size (both). **Fix (WO-139).**
7. **Onboarding's last step doesn't name your modes** and has a ~140 px hole above its button. **Fix (WO-138).**
8. **List previews read "Hi Dana, · Thanks"** (History and Home's Recent, both). **Fix (WO-143).**
9. **A mode can't run on a transcribed file**: the competitor gap left (MacWhisper). **Fix (WO-145).**
10. **Process:** no batch reports for round 21; WO-135's session wiring has no test through the session. WO-146 adds the
    two pictures the feature lacks (a fold with a mode, the redone record).

## Claims checked (3.19.0)

| WO | Claim | Verdict |
|---|---|---|
| 126 | macOS side check back, scoped by picture | **Holds** on the evidence: every macOS `clipped.txt` is empty, and LOOP-LOG says the self-test line showed scoped to onboarding-4 and was reverted. No report gives the line |
| 127 | Absolute squeezed / clipped rule, stale list, ink gate | **Holds** (both summaries; ink on for both) |
| 128 | Perf build ≤ 150 s, timeout 6 min | **Holds** (98 s, LOOP-LOG) |
| 129 | Timing tests off coverage at original limits; `Flush` on the caller's thread | **Holds** (`ci.yml:125-152`, `WriteQueue.cs`; read, no bug found) |
| 130 | Windows long answer drawn, faded | **Holds** (`windows/*/hud-answer-long.png`) |
| 131 | Windows multi-line boxes keep line breaks; a guard test | **Holds** (`keys-custom-mode-edit-en.png` shows two paragraphs and the start of a third) |
| 132 | Home's grid to the edge, equal columns | **Holds** (`wide-en-home.png`, `default-en-home.png`) |
| 133 | Your modes a section; columns within 25 %; highlight; macOS fade | **Holds** (820 / 701 and 832 / 764; fade visible on macOS) |
| 134 | Whole-word badge; Windows gesture line | **Holds** ("Förmliche…"; not in `squeezed.txt`) |
| 135 | A mode per app | **Holds in function.** The fold and summary mislead once a mode is set (issue 1). The session-level automation test wasn't written, and `ProfileModeRunTests` copies the session's steps in Core instead |
| 136 | Redo as a mode; title by mode | **Holds**, with one version kept, not "Kept versions" (issue 2). No picture shows the menu or "Before the redo" |

## 17b issues: status

| 17b | Issue | Status |
|---|---|---|
| 1 | Windows blank long answer | **Fixed** |
| 2 | Windows boxes drop lines | **Fixed** |
| 3 | Keys & modes lopsided | **Fixed** |
| 4 | Home grid short of the edge, unequal | **Fixed** |
| 5 | Gate passes old lines, can't see blank | **Fixed** |
| 6 | macOS side check | **Fixed** |
| 7 | Perf build, coverage leg | **Fixed** |
| 8 | Small, both | **Badge, History title, highlight, macOS fade: fixed.** Onboarding's "More:" still doesn't name your modes |

## Competitors: what's worth adding

- **A mode on a transcribed file** (MacWhisper runs a prompt on a transcript; Superwhisper processes files with a mode).
  "Notes de réunion" on an hour of meeting audio is the case modes are best at, and the path exists: a file record has a
  transcript, and redo-as-mode runs one request. It needs a length cap and a clear message past it (WO-145).
- **Per-app preferences reach the mode** (Wispr Flow's per-app styles apply on top of the style you pick). Covered by
  WO-141.
- **Later:** the panel's Your modes tile could list the modes and say which one the front app runs. Subtitles from a
  file (SRT / VTT) still need segment timings.

## MUST-FIX

None. Nothing in 3.19.0 loses data or breaks a screen.

## SHOULD-FIX (round 22)

1. The Apps fold and summary say what runs under a mode, and the mode gets the app's preferences (WO-141).
2. Redo keeps a few versions that can be put back (WO-142).
3. The CI baseline survives a missing platform (WO-140).
4. A mode starts ahead of time, as the clean-up does (WO-144).
5. UI detail: the instruction box (WO-137), Activity's band (WO-139), onboarding's last step (WO-138), list previews
   (WO-143).
6. The competitor feature: a mode on a transcribed file (WO-145), and the pictures (WO-146).

## Version

- Batch A (UI detail: Keys & modes, onboarding, Home) is a UI change: **minor**.
- Batch B (CI baseline, Apps' truthful fold, list previews) changes what a mode sends (the per-app preferences), so it's
  a **minor**. Without WO-141 it's a patch.
- Batch C (versions, a mode on files, a mode started ahead of time, pictures) adds features: **minor**.
- Together: **3.20.0**. Nothing is a major. WO-102 (the Ask eval) stays parked for the owner's key.
