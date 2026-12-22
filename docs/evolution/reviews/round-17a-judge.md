# Round 17a judge: 3.17.0 (main `2db760bd`, PR 120), both apps

*Judge 17a, 2026-12-22. Pictures: the `ci-screenshots` branch, `pr-120/{macos,windows}/…`. Its `SOURCE.txt` is commit
`f48f03b7` (run 51042306925), the last commit of PR 120 (`2db760bd` is the merge). I read both `summary.md` files, every
scenario's `squeezed.txt` / `clipped.txt` / `wordbreaks.txt` counts, and the `sidebar.txt` / `layout.txt` of en-light.
I looked at these pictures on both apps:*
- *Keys & modes: `default-{de,fr}-keys` (light), `default-zh-keys` (Windows light), `narrow-fr-keys` (dark),
  `wide-de-keys` (Windows), `keys-modes-open-en` (macOS);*
- *`default-de-recording` (Windows), `default-fr-recording` (macOS), `default-de-general` (macOS dark),
  `default-fr-general` (Windows), `default-zh-ai` (macOS light, Windows dark), `default-en-ai` (Windows),
  `narrow-de-ai` (macOS), `default-fr-style` (macOS dark), `default-zh-apps` (both), `links-fr` (macOS light, Windows
  dark), `search-fr` (Windows dark), `settings-fr-home` (Windows);*
- *Home: `narrow-de-home` (dark, both), `narrow-fr-home` (macOS), en-light-used `wide-en-home` and `default-en-home`;*
- *History, en-light-used: `default-en-history`, `narrow-en-history`, `narrow-de-history-long`; `narrow-en-history`
  (Windows en-dark);*
- *`onboarding-fr-4` (light, both), `onboarding-de-4` (Windows dark), `onboarding-zh-4` (macOS light);
  `popover-zh-ask` (Windows dark), `popover-de` (macOS dark), `scratchpad-zh` (macOS dark);*
- *HUD: `hud-finishing` in en-light, fr-dark (macOS) and de-light, fr-dark (Windows); `hud-recording`, `hud-spending`
  (fr), `hud-answer-long` (Windows zh), `hud-answer-followup-listening` (macOS de).*

*I read the code at `claude/judge-17a` (= main, 3.17.0). Local checks:*
- *`dotnet test windows/tests/TypelessCore.Tests`: 752 passed, 9 skipped, 0 failed (16b: 744).*
- *`python3 i18n/check.py`: 1052 strings, 7 languages, 0 problems.*
- *`scripts/ci` unittests: 136 passed.*
- *`New cut lines`: "none" on both apps, against `main` (53e13a01). Unexpected `trimmed.txt` 0 everywhere. `squeezed.txt`
  is empty everywhere except Windows fr (4 lines, all allowed in `trim-allow.txt`, see below). `clipped.txt` is empty
  everywhere, but on macOS that is partly because the side check is off (see "Allowances").*
- *WO-102 (the Ask eval) still hasn't run.*

The scale is the same as 13a–16b. A 10 is better than anything on the market, and a 5 is the average competitor. Scores
are conservative: a score drops for anything the owner would see in a week of daily use. Δ is against **16b** (3.16.0),
and the rows are the same.

## Scores (3.17.0 vs 16b)

| Module | macOS | Δ | Windows | Δ | Main evidence |
|---|---|---|---|---|---|
| Home | 9.25 | +0.25 | 9.0 | +0.25 | **Better:** the speed unit wraps whole under its figure, "146 / Wörter/Min." (`*/de-dark/narrow-de-home.png`). **Still:** at wide the mode tiles are 3 × 2 and about 390 wide, the name at one end and the chevron about 300 away (`*/en-light-used/wide-en-home.png`) |
| Recording & text + General | 9.25 | +0.25 | 9.25 | +0.25 | The new "End hands-free after a pause" row sits in While recording, whole in every language ("Freihändig nach einer Pause beenden · Aus", `windows/de-light/default-de-recording.png`; two lines in French on macOS, `macos/fr-light/default-fr-recording.png`). Windows' "Maximale Aufnahmedauer" number box is 140 wide for "20 Min.", against macOS' compact stepper |
| Keys & modes | 9.25 | +0.25 | 9.0 | +0.5 | **MF-1 and MF-3 are closed.** Translate's line reads on one line, "Sprich in jeder Sprache; die Übersetzung wird eingefügt", with the keys under it (`windows/de-light/default-de-keys.png`); "Non défini" is whole (`macos/fr-light/default-fr-keys.png`). **New:** rows of one family now take different layouts side by side. In `macos/en-light/keys-modes-open-en.png`, Edit selection keeps its keys beside the line and Translate, the next row, stacks them. A stacked row's switch and chevron follow the keys mid-row (x≈700 in `windows/de-light/wide-de-keys.png`), while Live preview's switch, two rows down, is at the card's edge (x≈862). "Letzte Einfügung widerrufen" wraps to two lines with about 150 px free beside it (both apps, `default-de-keys`) |
| Words + Style | 9.5 | 0 | 9.5 | 0 | Unchanged and good (`macos/fr-dark/default-fr-style.png`) |
| Apps | 9.0 | 0 | 8.5 | 0 | Unchanged. **Found:** an app's summary names its spoken language in that language inside a Chinese sentence, "整理：标准 · English · 自定义整理偏好" (`*/zh-*/default-zh-apps.png`; `AppsPage.swift:584`, `AppsPage.cs:663` use `nativeName`). That's the WO-111 rule, missed in one place |
| AI providers: keys | 9.25 | 0 | 8.75 | 0 | Unchanged. On Windows the gap between the title and the key banner is still about 64 px, against about 40 pt on macOS (`windows/en-light/default-en-ai.png`, title baseline y≈63, banner top y≈127). This was 16b's small item 8, and it wasn't ordered into a WO |
| AI providers: models & spend | 9.25 | 0 | 8.75 | 0 | Unchanged |
| History | 9.75 | +0.25 | 9.75 | +0.25 | **SF-3 is closed.** At the minimum size the detail gets the whole width, under "‹ Verlauf", and a Chinese dictation runs about 22 characters a line instead of 10 (`*/en-light-used/narrow-de-history-long.png`). **Gap:** no picture shows the *list* at the minimum, because a snapshot always opens the detail (`HistoryPage.swift:41-43`, `detailAlone = UISnapshots.active`). A user meets the list first |
| Scratchpad / panel / search / sidebar | 9.25 | +0.5 | 9.25 | +0.5 | The sidebar is measured and fits "Enregistrement et texte" at the minimum (`macos/fr-dark/narrow-fr-keys.png`). The panel keeps "→ 英语" and "→ Englisch" whole on their own line (`windows/zh-dark/popover-zh-ask.png`, `macos/de-dark/popover-de.png`). Nit: the Scratchpad's list wraps "Call Sam back about / the contract." at about 150 in a 210 column (`macos/zh-dark/scratchpad-zh.png`) |
| Onboarding | 8.75 | +0.25 | 8.5 | +0.25 | **MF-2 is closed.** The French "More" line is whole and fits (`windows/fr-light/onboarding-fr-4.png`). **Still:** on Windows the link "À régler dans Touches et modes ›" is drawn in the body's ink, because Windows' accent *is* ink (`Brand`), so it doesn't read as a link (sampled: RGB 35,35,38, the same as "Demander"). Windows' gesture cards keep their text 140–155 wide in 190-wide cards, so French runs to 4 lines. macOS fits the same lines in 3 at about 175. That's the allowance in `trim-allow.txt` |
| HUD | 9.5 | +0.25 | 9.25 | 0 | **New, good:** "Finishing…" with a closing ring on the stop button (`*/hud-finishing.png`). French "80 %" is whole (`*/fr-*/hud-spending.png`). **Windows:** "Wird beendet…" goes *inside* the capsule, so the capsule grows from about 50 to 85 tall in the last second, and the ring is a thin dark line on the grey stop button (`windows/de-light/hud-finishing.png`). The long answer, scrolled, cuts its top line flat with no fade (`windows/zh-light/hud-answer-long.png`) |
| Performance | 9.25 | 0 | 8.5 | 0 | Unchanged for users. CI: the macOS performance step's release build is now about 5 minutes (304 s), and its timeout was raised to 10 instead of making it faster (`macos.yml:79-84`). Latency still isn't measured (WO-102) |
| Accuracy / LLM quality | 7.75 | 0 | 7.75 | 0 | Unchanged. WO-102 hasn't run |
| Feature completeness | 9.75 | 0 | 9.75 | 0 | Auto-finish after a pause closes the Superwhisper / Aqua Voice gap. Custom modes are the one big gap left (planned below) |

Averages: macOS **9.20** (16b: 9.05, +0.15), Windows **8.96** (16b: 8.82, +0.14).

## What improved since 16b

- **Keys & modes holds with long chords** (WO-110). The rule now asks about the line too (`RowFit.stacks(…lineNeed:)`,
  `lineMin` 240), and no mode line is a word wide in any language. The recorder chips keep their size.
- **One name for a translation target** (WO-111): "→ Englisch", "→ 英语", "en anglais" (`links-fr`, both apps).
- **Onboarding's last line wraps whole** (WO-112), and the side-after keycaps stand on two lines ("Alt / rechts",
  `windows/de-dark/onboarding-de-4.png`).
- **The probes see more** (WO-113): a measured sidebar, the stat figures, and `squeezed.txt` / `clipped.txt` in the gate.
- **History at the minimum** (WO-114): one pane at a time, with "‹ History" and Esc / ⌘[ to go back.
- **Hands-free ends itself after a pause** (WO-115): Off · 2 s · 3 s · 5 s, default Off, with "Finishing…" in the last
  second.

## Does the structure hold with long content?

**Yes, now in every language I looked at.** The pattern 16b named (fixed-width things first, text gets what's left) is
fixed where it hurt. What's left is a **family consistency** problem rather than a cut:
- Each mode row decides on its own whether to stack. So English Keys & modes has Edit selection inline and Translate
  stacked, one above the other (`macos/en-light/keys-modes-open-en.png`). Chinese Windows has Ask inline and the next two
  stacked (`windows/zh-light/default-zh-keys.png`). It reads as two designs in one card.
- A stacked row puts its switch and chevron right after the keys, so the switches in one card stand in two columns.
- Custom modes would add up to six more rows to this card, so the rule must be settled first (WO-123).

**Bounded lists:** unchanged and all bounded. History has its own scroller, and the one-pane mode doesn't change that.
Custom modes are capped at 6 by design.

## Allowances and the side check: do they hide anything?

**`scripts/ci/trim-allow.txt`** (4 lines + 1 old one):
- `narrow-fr-home.png  Voix*Nettoyage*` (WO-63). It still reads whole, "Voix 0,26 $US · / Nettoyage / 0,15 $US". **Fine.**
- `onboarding-fr-4.png` × 3, the gesture lines at 140–155 wide (Windows only, `windows/fr-light/squeezed.txt`). **It
  hides a real but small problem:** Windows pads the card's text about 25 px a side, so a French line wraps to 4 lines
  where macOS takes 3 (`macos/fr-light/onboarding-fr-4.png`). It's not the window that's too narrow. Give the text the
  card's width less 12 a side and the three lines go (WO-119). Then delete the allowance.
- `settings-fr-home.png  Pour les longues dictées*`, Home's hands-free tip at the settings size, 3 lines at 146. It
  reads whole, and the tips stack under 160. **Fine as an allowance.** The tip's wording should also mention the pause
  stop once it's on, but that's copy, not a cut.

**The macOS FitProbe side check** (`FitProbe.swift:158-161`, turned off in `2f0a1046`). The reason holds: SwiftUI keeps
hidden pages and onboarding steps laid out, so their frames reached past pictures they aren't in. **But turning it off
means macOS can no longer see a horizontal line wider than its window,** which is exactly 16b's MF-2 on Windows. Today
no macOS picture I looked at has one, so nothing is hidden *yet*. With custom-mode names and a new editor coming, this is
the check that would catch a cut, so it should come back scoped to what's drawn (WO-118). Until then, only Windows
guards that class of cut.

## Issues ranked by impact

1. **Keys & modes' Modes card mixes two layouts, and its switches stand in two columns** (both apps, more on Windows).
   - Edit selection inline above Translate stacked (`macos/en-light/keys-modes-open-en.png`).
   - Ask inline, then Edit selection and Translate stacked (`windows/zh-light/default-zh-keys.png`).
   - In a stacked row the switch is mid-row, about 160 px left of Live preview's (`windows/de-light/wide-de-keys.png`).
   - It's the page's main card, and custom modes will add rows to it.
   - **Fix (WO-123):** the chord rows decide together, so if one stacks, all stack. A stacked row keeps its keys at the
     text's edge, and its switch and chevron at the card's trailing edge.
2. **Custom modes are missing** (feature). They're the last big competitor gap: Superwhisper's custom modes and Wispr
   Flow's styles. The modes family is now stable enough to take them (WO-124, WO-125).
3. **macOS can't see a line wider than its window** (CI). The side check is off (see above). **Fix (WO-118).**
4. **CI health: a flaky test and a 5-minute release build.**
   - `sharedReuseCases` failed once on arm64 with `sentEarly.count` 7 vs 6. The likely cause is the "backup" case: a
     slow runner passes `HedgedPolish.defaultHedgeDelay` (0.55 s), so the hedge also sends the backup request, to the
     same `EarlyPolishServer`. Or a retry (`PartRequest.send`, `maxAttempts: 2`) does. Then the server has seen 7 requests
     for 6 parts. The Windows twin has the same assertion (`EarlyPolishTests.cs:196`). **Fix (WO-116).**
   - `scripts/perf.sh` runs `swift test -c release`, which builds all 76 test files with whole-module optimisation, to
     run one file. **Fix (WO-117).**
5. **Windows onboarding: the link doesn't look like one, and the gesture lines run to 4 lines** (`windows/fr-light/onboarding-fr-4.png`).
   **Fix (WO-119).**
6. **Apps' summary names a language in its own language** ("· English ·" in Chinese, both apps). **Fix (WO-120).**
7. **No picture of History's list at the minimum size.** The CI can't see the one-pane list a user meets first.
   **Fix (WO-125, which owns `HistoryPage` and `UISnapshots` this round).**
8. **Small, Windows:** the AI providers title-to-banner gap (64 vs 40), the 140-wide number box for "20 Min.", the
   finishing capsule growing taller, and its faint ring (WO-121, WO-122).
9. **Small, both:** Home's wide tiles (390 wide for two short lines, open since 16b), the Scratchpad list's early wrap,
   the HUD long answer's flat top edge, "Letzte Einfügung widerrufen" wrapping with room to spare, and "Tap once:
   hands-free" not mentioning the pause stop when it's on (WO-122, WO-123, WO-125).

## Claims checked (3.17.0)

| WO | Claim | Verdict |
|---|---|---|
| 110 | Mode rows stack under `lineMin`; chips keep their size | **Holds.** No squeezed line in any language. The layout it produces is inconsistent across the family (issue 1) |
| 111 | One name for a translation target, kept whole after "→" | **Holds** on the panel, Keys & modes, Links and Home. Apps' summary (spoken language, not a target) still uses `nativeName` (issue 6) |
| 112 | Onboarding line wraps, centred; accent link; two-line keycaps | **Holds** for the wrap and the keycaps. **Half** for the link on Windows: it *is* the accent, but Windows' accent is ink, so it reads as body text |
| 113 | Probe-blind cuts fixed; `squeezed.txt` / `clipped.txt` gate | **Holds**, with the macOS side check off (see above) |
| 114 | History at the minimum: compact list, then one pane | **Holds** for the detail. The list pane isn't in any picture |
| 115 | Hands-free ends after a pause; "Finishing…" and a ring | **Holds** on both apps (`hud-finishing.png`). The Windows capsule grows taller for it |

## 16b issues: status

| 16b | Issue | Status |
|---|---|---|
| MF-1 | Windows mode lines squeezed to a word a line | **Fixed** (`windows/de-light/default-de-keys.png`) |
| MF-2 | Windows onboarding "More" line clipped in French; link not a link | **Partly fixed:** the clip is fixed, but the link still reads as body text on Windows |
| MF-3 | macOS recorder chips cut to "Non…" | **Fixed** (`macos/fr-light/default-fr-keys.png`) |
| 4 | Language names in their own language in sentences | **Fixed** for targets. **Still open** in Apps' spoken-language summary |
| 5 | Probe-blind cuts (sidebar row, stat unit, panel breaks, "80 %") | **Fixed**, all four |
| 6 | History at the minimum size | **Fixed** (detail). List-pane picture missing |
| 7 | Home's wide tiles 390 wide | **Still open** (optional in 16b) |
| 8 | Windows AI providers gap; German / French keycaps edge to edge | **Keycaps fixed. Gap still open** |

## Competitors: what's worth adding

- **Your own modes** (Superwhisper's custom modes, Wispr Flow's styles), planned as this round's feature (WO-124,
  WO-125).
  - A named instruction ("Reply as email", "Bullet notes", "Prompt for an AI") with its own hold key, at most 6.
  - Each mode is a row in Keys & modes › Modes, a tile on Home, and one "Your modes" tile on the panel.
  - It gets its own prompt file, so `Prompts.*` stays byte-identical.
- **Subtitles from a file** (MacWhisper's SRT / VTT): later. It needs segment timings from the provider.
- **A mode per app**, so a custom mode is chosen automatically in Mail: after custom modes have shipped and been used.

## MUST-FIX

None blocks a release. 3.17.0 is sound.

## SHOULD-FIX (round 20)

1. The modes family has one layout (WO-123), before custom modes are added to it.
2. The macOS side check comes back, scoped to what's drawn (WO-118).
3. CI: `sharedReuseCases` made deterministic (WO-116), and the perf build made faster (WO-117).
4. Windows onboarding: the link and the gesture text width, then delete the 3 allowances (WO-119).
5. Apps' summary language name (WO-120), and the Windows and small details (WO-121, WO-122).

## Version

- Batch A (tests and CI) alone is a **patch**.
- Batch B (UI details) alone is **3.17.1**, because it has no new feature. By the owner's rule a UI change is a minor,
  so call it **3.18.0** if it ships with C.
- Batch C (custom modes) is a feature: **3.18.0**.
- Nothing is a major.
- WO-102 (the eval, needs the owner's key) stays parked.
