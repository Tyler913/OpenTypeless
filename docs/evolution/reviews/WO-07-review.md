# WO-07 review: onboarding brand pass and parity

*Judge, 2026-12-04. Diff `fa50eee..2a41118`, report `docs/evolution/reports/WO-07-report.md`. The Worker started
from `4e56c68`, without WO-09. CI for `2a41118`, which carries WO-07 and WO-09, is running.*

## Verdict: ACCEPT-PENDING-SNAPSHOTS (code: no blocking defects; the macOS build is the main risk)

Checked on Linux (`2a41118`):
- `dotnet test`: 535 passed, 6 skipped.
- `i18n/check.py`: 674 strings, 0 problems. Two keys were appended with all languages, and `TranslationsJSON` was
  regenerated.
- `scripts/ci` and `test_design_tokens.py` pass, with both onboarding files strict.
- The prompts are unchanged.
- Files touched: the two onboarding files, the allowed `Palette.Brand*` deletion in `DesignSystem.cs`, the onboarding
  line of `DESIGN.md`, and `strings.json` (appended).
- `grep BrandStart|BrandEnd|Palette.Brand` across `windows/` is empty (criterion 5).

## Findings
1. **Binding-note row closed, and it already meets WO-09.**
   - `accentColor` no longer appears in `Onboarding.swift`.
   - The selected provider tile is no longer an accent slab with a `.white.opacity(0.85)` caption. Chosen, it keeps
     the card fill and gets a 2 pt `Brand.ink` ring, and its caption turns `Brand.ink`.
   - In dark mode that is near-white on the dark card fill, about 13:1.
   - The link is ink with its ↗ glyph.
   - The only things still drawn in the system accent are the prominent Continue / Start buttons and the field focus
     rings. Under WO-09's amended criterion those are mid grey `#757579` with a white label in dark mode, which is
     intended.
2. **Motion.** Step changes and the dot use `Motion.emphasized` / `Motion.standard`, and none with Reduce Motion. On
   Windows the dot width animation is skipped with animation effects off. The mark draws finished in snapshots.
3. **Swift risks.**
   - The `AnyShapeStyle(HierarchicalShapeStyle.secondary)` ternary and the `"\(name), \($0)"` label are ordinary.
   - `Text + Text` with `.font(TextStyle.caption.font())` follows the old pattern.
   - Only the macOS build can settle these. A red build is a REVISE.

## Rulings on the three deviations
1. **On-device footer reads "Use on-device recognition": accepted.**
   - It says what the button does when the choice changes what "continue" means.
   - It matches Windows, which the order said to keep.
   - It reuses an existing string, so nothing goes unused.
2. **Mark drawn at 128 on the 128 tile: accepted.**
   - The order's "96" meant the visible mark inside the tile. `VoiceBars` lays the mark out in tile units, like
     `AppTile`, so `size: 128` is what makes the finale identical to the app icon.
   - O4 checks the result, not the number.
3. **Windows tiles as `ToggleButton`s: accepted, with a round-2 note.**
   - The checked look is re-keyed: the card fill at rest, neutral control fills on hover and press, and the ink ring.
     So there is no accent slab, and Narrator hears the state.
   - The control type is not ideal. Narrator will say "toggle button, on", and arrow keys don't move between tiles.
   - The idiomatic pattern for one-of-five is a `RadioButtons` / `ListView` selection, which exposes
     `SelectionItem`, and macOS already uses `.isSelected`.
   - This is not a blocker, because the state is announced and clicking a chosen tile keeps it chosen.
   - **Round 2:** move the Windows tiles to a selection control with the same look.

(The icon-size deviation, a 20 pt SF Symbol and a 24 px Fluent glyph, follows the order's per-platform lines: fine.)

## Tail fix (one small commit after WO-08 merges; extends WO-09 flag 3)
- `Color.accentColor` → `Brand.ink` in `HistoryPage.swift` and `SettingsPages.swift:658`, then the grep from WO-09 §2.
- `DesignSystem.swift`: the doc comments on `Brand` and on `ink` should stop calling ink "the app accent". It is the
  macOS accent only in light mode.
- `docs/DESIGN.md`:
  - "Less on the page": replace "ink … is the app accent" and "(the onboarding's in the accent colour)" with ink.
    Add that the macOS system accent is `accent.system`.
  - The HUD bullet: "tinted with the accent colour" and "an accent circle" are now ink on macOS (WO-09's HUD lines),
    and on Windows the accent is ink.

## Pending snapshots (CI for `2a41118`; compare with `scratchpad/phaseA/`)

| # | PNG | Must show (blocking: O1–O4) |
|---|---|---|
| O1 | `snapshots-{macos-arm64,macos-x64,windows-x64}/*/onboarding-*-{1..4}.png` | **No system-blue or violet pixel** (B > 200, R < 110, G < 150) in any scenario. At the top centre, a faint warm wash (R ≥ G > B). An ink capsule for the current dot. |
| O2 | `…/*/onboarding-*-2.png` | **Five equal tiles** on both platforms. OpenRouter with a 2 pt **ink ring** on the card fill, and "Recommended" in ink, with no filled slab. On macOS, **no** separate on-device button row. In de, "Auf dem Gerät" and "Ohne Schlüssel" are not clipped. Step 2 fits the window. |
| O3 | `…/*/onboarding-*-3.png` | A solid keycap, then the text box, **then** the API-key notice, then the Fn / AltGr hint. Nothing pushed past the footer. |
| O4 | `…/*/onboarding-*-4.png` | The 128 tile with the **amber bars and crimson caret drawn complete** (amber and crimson pixels present), **no green** (no G > 150 with R < 100 and B < 100), then "You're all set" and three tip **rows**. |
| O5 | `…/*-dark/onboarding-*-{1,4}.png` (macOS) | "Continue" / "Start dictating" mid grey (about `#757579`) with a white label (WO-09's amended criterion 2). On Windows, the ink AccentButton with a dark label. |
| O6 | `…/{zh,de}-*/onboarding-*-*.png` | No clipped caption. The Windows tile names wrap onto two lines rather than clip. |

## Re-score on ACCEPT
- E6 5.0 → 7.0.
- G1 +0.5: On-device is a first-class tile on both platforms.
- I3 +0.5: the same five tiles and card, and strict tokens on both platforms.
- E1 +0.5: the retired violet is gone.
- If the Windows tiles stay `ToggleButton`s, F2 gets nothing from this order. The round-2 selection control would
  count there.

## Snapshot verdict: REVISE, one Windows layout defect (fix scheduled in WO-10, item 6) (CI `2a41118`: macOS run 47272413284, Windows run 47272417414, both green)

The Swift compiles, and the macOS build is green.

| Check | Result |
|---|---|
| O1 | ✔ There are **0** blue or violet pixels in every `onboarding-*` picture: macOS arm64 and x64, Windows x64 and arm64, all six scenarios. The wash at the top centre is warm: light `#FFF8ED` (Windows `#F3ECE1`), dark `#322B1E`. |
| O2 | ✔ Five equal tiles on both platforms. OpenRouter has the ink ring on the card fill, with an ink "Recommended" / "Empfohlen". macOS has no on-device button row. |
| O3 | ✔ The keycap, then the box, then the API-key notice, then the Fn hint. |
| O4 | ✔ The mark is drawn complete: about 1,700 amber and 980 crimson pixels on every platform, and **0** green. |
| O5 | ✔ The dark macOS buttons are mid grey with a white label. Windows has the ink AccentButton. |
| O6 | ✗ **Windows, de: step 2 overflows.** In `snapshots-windows-{x64,arm64}/de-light/onboarding-de-2.png` the subtitle takes three lines and "Auf dem Gerät" wraps to two. The model card's bottom is then cut off by the footer, and the "Du kannst sie jederzeit…" caption is gone. This is a regression from phase A, which showed the whole card and its caption. en and zh fit, en with about 8 px to spare. macOS de fits. |

**Is it release-blocking?** No: nothing is lost that the user needs, and **Weiter** works. But every German Windows
user sees it on first run, so I recommend landing WO-10 before 2.8.0. I'll accept WO-07 once WO-10's
`onboarding-de-2.png` shows the caption. The scores on acceptance stay as stated above.

Round-2 notes, not blocking:
- On Windows the zh display title (连接服务商) mixes glyph weights, which is a CJK fallback in the Display role.
- The Providers page's "Get an API key" link and the Fn-hint globe are still system blue on macOS. They are outside
  the onboarding files.

## Final verdict: ACCEPT (O6 fixed by WO-10; PR CI on `a8dac19` (run 47274437533), all green)

**O6, Windows de step 2.** The x64 and arm64 pictures are pixel-identical. The model card is now **complete** above
the footer. The "Du kannst sie jederzeit…" caption is inside the new `ScrollViewer`, so it is reachable by
scrolling rather than cut off.

That fixes the defect: nothing is clipped or unreachable any more. I accept it, although WO-10's criterion asked for
the caption to be visible without scrolling. **Round 2:** make the German step fit unscrolled, with a shorter
subtitle or a tighter tile row.

en is **better**: the caption now has room to spare. zh is unchanged, and macOS is unaffected.

Re-score: **E6 5.0 → 7.0, G1 5.0 → 5.5, I3 7.5 → 8.0, E1 5.5 → 6.0.**
