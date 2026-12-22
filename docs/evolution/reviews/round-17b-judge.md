# Round 17b judge: 3.18.0 (main `61ceded9`, PR 121), both apps

*Judge 17b, 2026-12-22. Pictures: the `ci-screenshots` branch, `pr-121/{macos,windows}/…`. Its `SOURCE.txt` is commit
`991629a1` (run 51088625457), the last commit of PR 121 (`61ceded9` is the merge). I read both `summary.md` files, every
scenario's `squeezed.txt` / `clipped.txt` counts, Windows fr's `squeezed.txt` in full, and the en-light-used
`layout.txt`. I looked at these pictures:*
- *Your modes: `keys-custom-modes-en` (en-light, both), `keys-custom-modes-de` (Windows de-light, macOS de-dark),
  `narrow-de-keys-custom-modes` (macOS de-dark), `keys-custom-mode-edit-en` and `keys-custom-modes-full-en` (en-light,
  both), `hud-custom` (en-light, both), `history-custom-en` (en-light-used, both), `popover-de` (macOS de-dark),
  `popover-zh` (Windows zh-dark);*
- *Keys & modes: `default-de-keys` (macOS de-light), `default-zh-keys` (Windows zh-light), `wide-de-keys` (Windows
  de-light);*
- *Home: `wide-en-home`, `default-en-home`, `narrow-en-home` (en-light-used), `default-de-home` (Windows de-dark);*
- *History: `narrow-en-history-list` (en-light-used, both);*
- *`onboarding-fr-4` (Windows fr-light and fr-dark, macOS fr-light); `scratchpad-en` (macOS), `scratchpad-zh` (Windows
  zh-dark); `default-en-ai` (Windows); `default-zh-apps` (Windows zh-light);*
- *HUD: `hud-finishing` (en-light, both), `hud-answer-long` (macOS en-light; Windows en-light, de-dark, fr-light,
  zh-light), `hud-answer` (Windows en-light), `hud-answer-followup` (Windows de-dark), and 3.17.0's Windows
  `pr-120/windows/en-light/hud-answer-long.png` to compare.*

*I read the code at `claude/judge-17b` (= main, 3.18.0) and the three batch reports (`reports/WO-116-118-report.md`,
`WO-119-122-report.md`, `WO-123-125-report.md`). Facts from CI:*
- *`New cut lines`: "none" on both apps, against `main` (2db760bd). Unexpected `trimmed.txt` 0 everywhere. Every
  `wordbreaks.txt` and `clipped.txt` is empty. `squeezed.txt` is empty on macOS. On Windows it has 2 lines in fr-light and
  2 in fr-dark (see "The gate").*
- *macOS' side check is **still off**. WO-118 turned it back on, and `48b279db` turned it off again
  (`FitProbe.swift:183-187`).*
- *The perf build took about 253 s against WO-117's 150 s target. The step's timeout is still 10 minutes
  (`macos.yml:86`).*
- *Three timing limits were raised during the merge (`RaceBillingTests.swift`, `CleanupDiffTests.cs`,
  `WriteQueueTests.cs`). WO-102 (the Ask eval) still hasn't run.*

The scale is the same as 13a–17a. A 10 is better than anything on the market, and a 5 is the average competitor. Scores
are conservative: a score drops for anything the owner would see in a week of daily use. Δ is against **17a** (3.17.0),
and the rows are the same.

## Scores (3.18.0 vs 17a)

| Module | macOS | Δ | Windows | Δ | Main evidence |
|---|---|---|---|---|---|
| Home | 9.25 | 0 | 8.75 | −0.25 | **New, both:** at wide the mode tiles are capped at 320 and sit at the left. The grid ends at x≈1306 while every card above ends at x≈1514, so there's a 200-px hole at the right of the page's last block (`*/en-light-used/wide-en-home.png`). **Windows:** the three columns aren't equal: 237, 250 and 304 wide (Dictate 310–547, Ask 565–815, Edit selection 833–1137). The grid is left-aligned with a `MaxWidth` and no `Width`, so its star columns size to their content, and it measures its columns from its own shrunken width (`HomePage.cs:757-768`) |
| Recording & text + General | 9.25 | 0 | 9.25 | 0 | Windows' maximum-recording box is compact now (WO-121) |
| Keys & modes | 9.5 | +0.25 | 9.25 | +0.25 | **MF-1 of 17a is closed.** The chord rows stack together, and every switch is in one column (x≈641 macOS, x≈621 Windows, `keys-custom-modes-en.png`), Live preview's included. **New:** the custom rows make the left column 934 tall against 532 on the right on macOS, and 955 against 581 on Windows (`en-light-used/layout.txt`). With 6 modes the Modes card runs past a screen and a half while the right column ends at y≈310 (`keys-custom-modes-full-en.png`). **Windows:** the instruction editor shows only the first paragraph of a three-paragraph instruction (`keys-custom-mode-edit-en.png`; macOS shows all three). The row highlight starts after the glyph, at x≈314, not at the row's edge (`New mode`, and Email reply's open header) |
| Words + Style | 9.5 | 0 | 9.5 | 0 | Unchanged |
| Apps | 9.25 | +0.25 | 8.75 | +0.25 | **WO-120 holds:** "整理：标准 · 英语 · 自定义整理偏好" (`windows/zh-light/default-zh-apps.png`) |
| AI providers: keys | 9.25 | 0 | 9.0 | +0.25 | **WO-121 holds:** on Windows the banner's top is about 41 px under the title's baseline (`windows/en-light/default-en-ai.png`) |
| AI providers: models & spend | 9.25 | 0 | 8.75 | 0 | Unchanged |
| History | 9.75 | 0 | 9.75 | 0 | **17a item 7 is closed:** `narrow-en-history-list.png` shows the compact list, uncut, on both apps. A custom record has its "Email reply" chip (`history-custom-en.png`). **But** its comparison is still titled "What clean-up changed". It was Email reply that changed the text, not clean-up |
| Scratchpad / panel / search / sidebar | 9.5 | +0.25 | 9.5 | +0.25 | "Call Sam back about the contract." takes one line (both apps). The panel has one "Deine Modi · 3 / In „Tasten & Modi“ festlegen" tile and keeps its height (`macos/de-dark/popover-de.png`, `windows/zh-dark/popover-zh.png`) |
| Onboarding | 8.75 | 0 | 8.75 | +0.25 | **WO-119 holds** for the link: "À régler dans Touches et modes ›" is blue in light and cyan in dark (`windows/fr-*/onboarding-fr-4.png`), and every gesture line is at most 3 lines. **Still:** the middle card's line wraps at 146 in a card about 196 wide, and it's still listed in `squeezed.txt` (see "The gate"). The step's "More:" line doesn't mention your modes (both apps) |
| HUD | 9.5 | 0 | 8.5 | −0.75 | **macOS:** the long answer fades at its top ("18. Close the window." half faded, `macos/en-light/hud-answer-long.png`). **Windows regression:** the long answer's body is **blank** in every scenario I opened. The question, the scroll bar and the buttons are there, but no text (`windows/{en-light,de-dark,fr-light,zh-light}/hud-answer-long.png`). 3.17.0 showed lines 18–30 (`pr-120/windows/en-light/hud-answer-long.png`). WO-122 draws the fade as a `LinearGradientBrush` text foreground with `Absolute` mapping (`AskCard.cs`, `Fade()`), and it paints the visible lines clear. Short answers are unaffected (`hud-answer.png`). Finishing is a notice of its own now, and the capsule keeps its height (`windows/en-light/hud-finishing.png`). **Both:** the badge cuts a name inside a word, "Förmliche E-M…" (`hud-custom.png`) |
| Performance | 9.25 | 0 | 8.5 | 0 | Unchanged for users. CI: the perf build is 253 s, not under 150 s (WO-117 half done). Three Linux and Intel timing limits were raised from 10 s or 2 s to 30 s. See "Timing flakes" below for a likelier cause than thread-pool starvation |
| Accuracy / LLM quality | 7.75 | 0 | 7.75 | 0 | Your modes have a golden prompt (`custom-mode-prompt-cases.json`), with the instruction as data. There's still no eval (WO-102) |
| Feature completeness | 10.0 | +0.25 | 9.75 | 0 | **Your modes** close 17a's one big gap (Superwhisper's custom modes, Wispr Flow's styles): 6 named instructions, starters, keys, a fallback to the clean-up, export and import, search, and History. On Windows the editor drops all but an instruction's first paragraph, so the feature isn't whole there yet. What's left is choosing a mode **by app**, and **running a past dictation again through a mode** (below) |

Averages: macOS **9.27** (17a: 9.20, +0.07), Windows **8.98** (17a: 8.96, +0.02).

Windows' gain is small because a regression (the blank long answer) and a probable data-loss bug (the editor) cancel
most of what the round fixed.

## What improved since 17a

- **Your own modes** (WO-124, WO-125). The engine keeps `Prompts.*` byte-identical (`git diff` is empty), sends the
  instruction as data, falls back to the clean-up, and caps the list at 6. The screens cover every place a mode should
  be: the Keys & modes rows, Home's tiles, the panel tile, History's chip, and search.
- **One layout for the modes family** (WO-123). The chord rows stack together, and the switches stand in one column in
  every language I opened (`windows/zh-light/default-zh-keys.png`, `macos/de-light/default-de-keys.png`).
  "Letzte Einfügung widerrufen" takes one line.
- **Details:** Apps' language name (WO-120), Windows' AI providers gap and number box (WO-121), the Windows onboarding
  link (WO-119), the Scratchpad list's width, macOS' fade on the long answer, and Windows' finishing notice (WO-122).
- **The tests:** `sharedReuseCases` counts parts, not requests (WO-116). The perf budgets are a target of their own
  (WO-117, not yet fast).

## Does the structure hold with long content?

**Mostly. Two new proportion breaks came with the feature, and both are in pages a user sees every day.**
- **Keys & modes is now one long column.** With 3 modes the left column is 1.76× the right one (934 / 532). With 6
  modes, "Your modes" is the last third of a single card that has 12 rows, with no heading of its own. The page's
  `ColumnBalance` (WO-54, `testdata/column-balance-cases.json`) exists to put a closing section under the shorter column,
  but your modes aren't a section, so it can't move them.
- **Home's mode grid no longer meets the page's right edge** at wide (`wide-en-home.png`). Every block above runs the
  column's full width, and the last one stops 200 px short. On Windows its columns are unequal as well.
- **Bounded lists:** all bounded. Your modes are capped at 6, and Home has at most 12 tiles in 4 rows. History's list,
  the Scratchpad's notes, Words, and Apps scroll in their own scrollers. The `crowded-*` pictures are unchanged.

## The gate: what it can and can't see

- **It's relative to the last run.** A `squeezed.txt` / `clipped.txt` line fails the run only if it's **new** against
  the baseline. So when the merge deleted the three `onboarding-fr-4.png` allowances, the line that's still there passed
  anyway, because the baseline had it: "Pour les longues dictées — appuyez à nouveau pour terminer" (3 lines at 146,
  `windows/fr-*/squeezed.txt`). An allowance deleted, or never written, is invisible once a line is in a baseline. The
  gate should hold every line to `trim-allow.txt`, whatever the baseline has (WO-127).
- **It can't see a blank text.** All four audits measure fit (cut, squeezed, clipped, broken), and a text drawn in a
  clear brush fits perfectly. That's how Windows' blank long answer passed every check. A cheap check on the pictures
  catches it: the answer's band must have ink in it (WO-127).
- **macOS still can't see a line wider than its window.** WO-118 used `onAppear` / `onDisappear`, and SwiftUI still
  reported texts from steps and pages that aren't drawn (`onboarding-en-1`, `narrow-de-history-long`). A probe needs to
  know **which picture it belongs to**, not whether it appeared (WO-126).

## Timing flakes: a likelier cause

The three raised limits share one thing: **the coverage leg.** `ci.yml` runs `dotnet test` four times (en-US, de-DE,
tr-TR, zh-CN), and **only en-US collects coverage** (`coverage: true`, `--collect "XPlat Code Coverage"`). Coverlet
instruments every line of `TypelessCore`, so tight loops run many times slower.
- `CleanupDiffTests`' 4,000-character diff took 0.24 s locally and 10.6 s on "3.18.0's en-US run" (commit `7db66ba6`).
- `WriteQueueTests.FlushWritesEverythingToDisk` timed out on "3.18.0's en-US run" (commit `991629a1`).
- That's not thread-pool starvation in the tests. The `MockServer` collection is already serial, and I found no
  sync-over-async in the suite.

**`WriteQueue.Flush` does have a real weakness, though.** It waits on the pool's worker (`Task.Run(Drain)`) to start
instead of writing what's left itself. At quit, a busy pool can make the app's 2 s budget lose a write. The fix is to
have Flush drain on its own thread (WO-129).

RaceBilling's failure was on macOS Intel, beside a running suite. Its 30 s wait still returns as soon as the request is
in, so it's harmless, but it isn't explained either.

## Allowances

`scripts/ci/trim-allow.txt` has 2 lines:
- `narrow-fr-home.png  Voix*Nettoyage*` (WO-63) still reads whole. **Fine.**
- `settings-fr-home.png  Pour les longues dictées*` is fine as an allowance, as 17a said.

The Windows `onboarding-fr-4.png` line has **no** allowance, and it passes only because it's in the baseline (see "The
gate"). It's a real 146-wide line in a 196-wide card. WO-119 asked for the card's width less 12 a side (about 172), and
the line still wraps at 146.

## Issues ranked by impact

1. **Windows: a long Ask answer is blank** (regression, MUST-FIX).
   - It shows in every scenario (`windows/*/hud-answer-long.png`). The user asks a question with a long answer and sees
     an empty card with a scroll bar.
   - Cause: `AskCard.cs` `Fade()` sets the answer's `Foreground` to an `Absolute` `LinearGradientBrush` running from 0
     to the text's height. WinUI maps a text brush per line, not over the whole block, so the stops land clear.
   - **Fix (WO-130):** the text keeps a plain brush, and the fade is two gradient overlays from the card's fill, or a
     composition mask. A picture check makes sure it can't come back.
2. **Windows: the mode editor keeps only an instruction's first paragraph** (MUST-FIX, probable data loss).
   - `ShortcutPage.cs:308-315` sets `Text` before `AcceptsReturn = true` in the object initializer. A WinUI `TextBox`
     that is single-line when its `Text` is set drops everything after the first line break, and `keys-custom-mode-edit-en.png`
     shows exactly that.
   - `instructionBox.TextChanged` calls `Save()`, which writes the box's text to the mode. So opening a mode's fold can
     save the cut instruction.
   - The same initializer order is in `AppsPage.cs:446-449` (per-app preferences), `StylePage.cs:1063-1066` (snippet
     expansions, which can be multi-line, e.g. the sample "daily heading" `"## {date}\n- "`), `StylePage.cs:1242-1245`
     (the Style editors) and `OnboardingWindow.cs:798-801`.
   - **Fix (WO-131, and C's WO-135 for `AppsPage.cs`).**
3. **Keys & modes is lopsided once you have modes** (UI structure). The left column is 1.76× the right one, and your
   modes have no heading or count of their own. **Fix (WO-133):** "Your modes · 3 of 6" becomes its own section, a closing
   section that `ColumnBalance` places.
4. **Home's mode grid stops short of the page, and Windows' columns are unequal** (both apps, wide). **Fix (WO-132).**
5. **The gate passes an old line with no allowance, and can't see a blank text** (CI). **Fix (WO-127).**
6. **macOS can't see a line wider than its window** (CI, open since 3.17.0). **Fix (WO-126):** probes scoped to the
   picture's page or step.
7. **CI health.** The perf build is 253 s (WO-128). The en-US coverage leg runs the timing tests under instrumentation
   (WO-129).
8. **Small, both:**
   - the HUD badge cuts inside a word ("Förmliche E-M…");
   - History calls a mode's comparison "What clean-up changed";
   - onboarding's "More:" doesn't name your modes;
   - Windows' row highlight leaves out the glyph;
   - the macOS instruction editor cuts its last visible line flat, where the HUD answer fades.

   (WO-133, WO-134, WO-136.)

## Claims checked (3.18.0)

| WO | Claim | Verdict |
|---|---|---|
| 116 | `sharedReuseCases` counts parts, waits for quiet, fails on timeout | **Holds** (no failure in this run; the report's 50-run counts are the evidence) |
| 117 | Perf build under 150 s, timeout back to 6 min | **Half.** It's its own target, but the build is about 253 s and the timeout stays 10 |
| 118 | macOS side check back, scoped to what's shown | **Not held.** It's off again (`48b279db`) |
| 119 | Windows link in link colour; gesture lines as wide as their card | **Link holds.** The lines are at most 3, but the middle one still wraps at 146 of about 196 and is still listed |
| 120 | Apps names a spoken language in the UI's language | **Holds** |
| 121 | Windows AI providers gap; compact number box | **Holds** |
| 122 | Scratchpad width; long-answer fade; Windows finishing notice; ring colour | **macOS holds. Windows:** finishing and ring hold, but the fade **blanks the answer** (issue 1) |
| 123 | Modes family has one layout; switches in one column | **Holds** |
| 124 | Your modes, engine | **Holds** on the evidence (cases, golden prompt, `Prompts.*` untouched). The Windows editor bug is in WO-125's screen, not the engine |
| 125 | Your modes, screens and pictures | **Holds on macOS. Windows:** the editor drops lines, and Home's tiles are unequal. The manual make / edit / delete / undo steps weren't done (report) |

## 17a issues: status

| 17a | Issue | Status |
|---|---|---|
| 1 | Modes card mixes two layouts | **Fixed** |
| 2 | Custom modes missing | **Shipped** (with issue 2 above on Windows) |
| 3 | macOS side check | **Still open** |
| 4 | Flaky `sharedReuseCases`; slow perf build | **Test fixed. Build still slow** |
| 5 | Windows onboarding link and gesture lines | **Link fixed. One line still squeezed** |
| 6 | Apps' language name | **Fixed** |
| 7 | No picture of History's list at the minimum | **Fixed** |
| 8 | Windows small details | **Fixed** (gap, box, capsule height, ring) |
| 9 | Small, both | **Home tiles:** capped, but now short of the page (issue 4). **Scratchpad and macOS fade:** fixed. **"Tap once" line:** fixed |

## Competitors: what's worth adding

- **A mode per app** (Superwhisper's per-app auto-activation). Apps › an app › "Mode": your Mail profile runs
  "Email reply" on the dictation key. The engine and the Apps page are ready (WO-135).
- **Run a past dictation again as a mode** (Superwhisper's re-process, MacWhisper's re-run with a prompt). History's
  Redo menu already has "at another strength" and "translated". A "As a mode ▸ Email reply…" entry reuses the custom
  mode run on the record's raw transcript, and keeps both versions (WO-136).
- **Subtitles from a file** (MacWhisper's SRT / VTT): still later. It needs segment timings.

## MUST-FIX

1. Windows' blank long answer (WO-130).
2. Windows' multi-line text boxes that drop lines (WO-131, with WO-135's `AppsPage.cs` hunk).

Both are small, and they could ship on their own as **3.18.1** ahead of the rest.

## SHOULD-FIX (round 21)

1. The gate holds every line to the allow file and checks pictures for ink (WO-127). macOS' side check comes back,
   scoped by picture (WO-126).
2. Keys & modes: your modes as their own balanced section (WO-133). Home's grid meets the page's edge (WO-132).
3. Perf build and the coverage leg (WO-128, WO-129).
4. The two competitor features (WO-135, WO-136).

## Version

- Batch A (gate, CI, tests, WriteQueue) alone is a **patch**.
- Batch B (the two MUST-FIXes plus UI) is **3.18.1** if only WO-130 and WO-131 go. With WO-132 to WO-134 it's a UI change,
  so **3.19.0**.
- Batch C (a mode per app, redo as a mode) is a feature: **3.19.0**.
- Nothing is a major.
- WO-102 (the Ask eval) stays parked for the owner's key.
