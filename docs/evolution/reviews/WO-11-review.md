# WO-11 review: every page at every window size

*Judge, 2026-12-05. Diff `da9adb2..d9f57c3` (Part M merge `dd61b6d`, Part W merge `d9f57c3`). CI on `d9f57c3`: macOS
run 47502695656 and Windows run 47502697314, both green. I downloaded all four snapshot artifacts (macOS arm64 and x64,
Windows x64 and arm64) to `scratchpad/judge/r2-wo11/`. I compared macOS and Windows side by side for Home, History,
Providers, Models, Style, General, Shortcut, Apps, onboarding steps 1–3 and the Scratchpad, in en, de, fr and zh, at the
narrow, default and wide sizes.*

## Verdict: REVISE (Part W only; three small Windows fixes)

Part M is accepted as it stands. Part W is right in nearly every row. But the new narrow pictures show three Windows
texts that are cut at the minimum width while macOS shows them whole. Finding 1 fails acceptance 7 outright. Findings 2
and 3 are the same kind of fault, so I'm sending them back now rather than holding them for a later round.

### Findings (Part W)

1. **The dictation shortcut's card clips its subtitle mid-glyph** (R13). This is acceptance 7.
   - In `narrow-fr-*-shortcut.png` the line ends at "…pour les mains libres", and "· Échap pour annuler" is lost under
     the "Enregistrer un raccourci" button. `narrow-de-*-shortcut.png` ends at "Esc bric".
   - Cause: `ShortcutPage.cs:115-117`. Both lines are `Ui.Text(…)` with no wrap, and they sit in a star column next to
     an `Auto` button.
   - Fix: let the subtitle wrap (`wrap: true`), as macOS does in the same picture.
   - While you're on those two lines, give them the Body / Caption roles instead of the raw 13.5 / 12. WO-13 would
     otherwise have to touch them.
2. **Home's subtitle loses its end on Windows only.**
   - In `narrow-fr-*-home.png` it reads "Appuyez une fois pour les mains libres · Échap pour an…", which drops how to
     cancel. macOS wraps the same line onto two.
   - Cause: `HomePage.cs:218`, `tip.TextTrimming = CharacterEllipsis`.
   - Fix: wrap instead.
3. **A Home stat value is cut on Windows only.**
   - In `narrow-de-*-home.png` the speaking speed reads "146 Wörter/M…". macOS scales the figure
     (`HomePage.swift`, `StatCell`, `minimumScaleFactor(0.5)`) and shows "146 Wörter/Min." whole.
   - Cause: the stat cell's value (`HomePage.cs:357`) has an ellipsis.
   - Fix: give it the same treatment as R2, a `Viewbox` with `StretchDirection.DownOnly` that keeps the figure whole.
     The caption can keep its two lines.

To pass on re-review: CI is green, and none of the three is cut in `narrow-{en,zh,de,fr}-{light,dark}-{home,shortcut}`
on both Windows architectures.

## What I checked, and what passed

| # | Acceptance | Result |
|---|---|---|
| 1 | CI, checks | ✔ CI is green on all four builds. Locally at `ab5269c`: `swift build` OK, `swift test` **508 tests in 58 suites** passed, `i18n/check.py` 0 problems, `test_design_tokens.py` OK. The `scripts/ci` tests: 62 OK, but only with a realpath `TMPDIR`. With the `/var` symlink, two tests fail, which Part M reports was already the case at `da9adb2`. No `Prompts.*` file is in the diff. |
| 2 | R1 heatmap at three sizes | ✔ Measured in every dark Home picture: 4 languages × 3 sizes × 4 builds. The gap from the last amber pixel to the Activity card's outer edge is 19–27 px, which means within 16 of the inner edge. No amber pixel lies past the card. Fewer weeks at narrow than at default. The new list in the Activity card puts today's week last. |
| 3 | R2 Windows headline | ✔ Code: `HomePage.cs:208-216`, a `Viewbox` with `DownOnly` placed left. In `narrow-fr-*-home` the line "Maintenez [Droite Alt] et parlez" is whole and stays clear of the button. It didn't need to scale at 844 px. **The missing 0.7 floor is accepted**: below that the text would be clipped, which is worse. |
| 4 | R3 Spend | ✔ macOS uses `ViewThatFits` (`HomePage.swift:500-540`): "Diesen Monat" is stacked over "$0.12" and the amounts are full size. On Windows the label wraps whole and the amount keeps its role. Nothing is cut, in de or zh. |
| 5 | R4 / R5 History | ✔ The rule is the same on both platforms (`WindowLayout.swift`; `HistoryPage.cs:28-35`). Narrow: the list is 238–240 on both, and the Changes view is whole. macOS wide (1600): the list is about 340, and the text, Changes and Copy row end within 680 of the pane's leading edge. Both caps include the 16 padding, so the platforms agree. **Windows wide could not be seen**: the runner's 1024 × 720 work area clamps the window to 1044 × 788 (`window-sizes.txt`) even with `PreferredMaximumWidth`. The 340 and 680 caps are therefore accepted on the code (`HistoryPage.cs:115-129, 1016-1044`). Not blocking. |
| 6 | R6 Scratchpad | ✔ Code: macOS uses `centreColumn` with an inset of max(14, (w − 720)/2), set on frame change. Windows uses padding max(20, ⌊(w − 720)/2⌋) on `SizeChanged`, with the box and its scroll bar spanning the pane. The deviation (padding rather than a `MaxWidth` box) is accepted, for the reason given: the caret stays in view and clicks still land. `scratchpad-*` at the default size is unchanged on both. |
| 7 | R7 / R8 / R13 at the minimum | ✘ **Findings 1–3.** Everything else passes in `narrow-{en,zh,de,fr}-*` on both platforms: <ul><li>Long Windows row titles fit or wrap (`TitleLine`, `DesignSystem.cs:627-641`).</li><li>The model ID field narrows to about 180 on both.</li><li>The provider label column fits "Clé API", "URL de base" and "Basis-URL".</li><li>Page headers and History's toolbar fit in fr ("Transcrire un fichier…").</li></ul> |
| 8 | R9 / R10 / R11 | ✔ Code: <ul><li>`WindowHelpers.SizeToWorkArea` / `CenterInWorkArea` (`:92-122`) clamp the size and keep the title bar on screen, and are used by all three windows.</li><li>Every onboarding step is wrapped in `Scrolling(…)` with the footer outside it (`OnboardingWindow.cs:229-237`).</li></ul> Pictures: the caption under the Windows onboarding step 2 ("Du kannst sie jederzeit…", "Vous pouvez les changer…") is visible without scrolling, in de and fr. On Windows step 3 in fr, the AltGr footnote now continues below the fold, where it can be scrolled to rather than clipped: expected. |
| 9 | Parity | ✔ The numbers (32 % / 240 / 340, 680, 720, 180 / 140, label column ≥ 92 / 96) are the same on both platforms. The three findings are the exceptions. |

**Snapshot harness: ✔**
- Every settings capture follows a resize in one window on both platforms (`UISnapshots.swift` `save(_:sizes:)`;
  `UISnapshots.cs:63-95`).
- The macOS live run keeps its old set, and that is tested.
- The narrow and wide width rules hold: macOS 860 / 1600, Windows 844 / 1028. Windows wide only just clears the
  ≥ 1000·s rule. That rule catches a resize that was ignored, but it can't prove a wide layout. I accept this as the
  runner's limit.
- fr-light and fr-dark are rendered on both platforms. The inventory has 32 pictures per scenario.

## Notes (non-blocking)

- `test_checks.py` `test_inventory_matches_both_apps` still checks only the macOS names. Part M asked for
  `UISnapshots.cs` to be added once Part W merged. WO-14 touches `test_checks.py`, so it should add that.
- `ModelField` subscribes to its row's `SizeChanged` on `Loaded` and never unsubscribes. The two are in the same tree,
  so nothing leaks in practice. An `Unloaded` handler would be tidier.
- `FieldRow`'s label went from 12 pt medium to the Caption token. That is fine, and it is one less raw size for WO-13.
- On macOS the off-screen light switches still look grey. This is the inactive-window rendering known since WO-09, not
  WO-11.

## Score moves: held until the revision is accepted

On acceptance I will record:
- E2 6.5 → 7.25
- E7 5.75 → 6.25
- E6 6.75 → 7.0
- I2 7.75 → 8.25
- E3 6.25 → 6.5
- F2 4.75 → 5.0
- J2 7.5 → 7.75

That is about +0.06, taking the overall from 6.349 to about 6.41.

## Revision `a8f151b`: ACCEPT

Windows run 47504339269 is green on x64 and arm64. I checked `narrow-{en,zh,de,fr}-{light,dark}-{home,shortcut}`
(844 px), all 16 pictures on x64 and spot-checked them on arm64. The only arm64 difference is the keyboard focus
rectangle on the selected sidebar item.

| Finding | Fix | In the pictures |
|---|---|---|
| 1 `ShortcutPage.cs:115-117` subtitle clipped | Both lines are `Ui.Text(…, wrap: true)` | fr and de wrap whole, ending "…Échap pour annuler" and "…Esc bricht ab"; en and zh stay on one line |
| 2 `HomePage.cs:218` tip ellipsis | `wrap: true` | fr puts "Échap pour annuler" on a second line, with no ellipsis in any language |
| 3 `HomePage.cs:357` stat ellipsis | Value in a `Viewbox` (`Stretch.Uniform`, `DownOnly`, left-aligned) | "146 Wörter/Min." is whole, and en, zh and fr are unchanged in size |

Part M was already accepted, so **WO-11 is accepted.** The score moves held above are recorded in the scorecard:

| Dimension | Before | After |
|---|---:|---:|
| E2 | 6.5 | 7.25 |
| E7 | 5.75 | 6.25 |
| E6 | 6.75 | 7.0 |
| I2 | 7.75 | 8.25 |
| E3 | 6.25 | 6.5 |
| F2 | 4.75 | 5.0 |
| J2 | 7.5 | 7.75 |

The weighted sum goes from 634.875 to 641.125, so the overall goes from **6.349 to 6.411**. The non-blocking notes above
still apply; WO-14 owns the first one, the Windows names in `test_inventory_matches_both_apps`.
