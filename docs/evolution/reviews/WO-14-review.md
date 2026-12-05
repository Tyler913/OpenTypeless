# WO-14 review: accessibility follow-ups, History on tokens, panel states in CI

**Verdict: REVISE, one item (the Windows onboarding tile row).** Reviewed at merge `1e235de`
(`git diff 979b87f 1e235de`). Both CI runs are green:

- macOS run 47520978435
- Windows run 47520980799

Everything else is accepted. The E5 and E7 moves are recorded now. The F2 move is held until the tile row is fixed.

## Acceptance

| # | Check | Result |
|---|---|---|
| 1 | CI green; fixtures identical on both platforms; lint with History strict | Pass. `test_design_tokens.py` passes with `HistoryPage.{swift,cs}` strict. Both platforms run the 9 `spoken` cases and the 6 `activity-summary` cases. |
| 2 | Windows tiles: `SelectionItem`, arrow keys, same look | Semantics pass; look fails (**R1**). `RadioButton` items in a `RadioButtons` group named "Connect a provider", with `PositionInSet`/`SizeOfSet`, give `SelectionItem`, arrow-key choice and a single Tab stop. The template has no accent fill and no circle, and the ring and card fill are as before. |
| 3 | Changes label is the spoken summary; heatmap is one element | Pass. macOS: `HistoryPage.swift:636-638` and `HomePage.swift` (`.accessibilityElement(children: .ignore)` plus the label). Windows: `HomePage.cs` `SummaryHost`, whose peer is an Image with the summary as its name and no children; the legend texts are `Raw` one by one. Keyboard users get the summary from the "?" beside the legend. |
| 4 | `popover-{en,zh,de,fr}-{recording,processing}` on both platforms; x64 = arm64; no blue | Pass. Recording shows an amber pill and amber bars; processing shows a crimson pill and a crimson arc at a fixed angle, on both platforms, light and dark. No popover picture has a pixel that is B>170, B−R>90 and B−G>40. x64 and arm64 differ only by the arm64 focus rectangle (Windows, already in the base `popover-*.png`), the Recent list's clock times (macOS dark), and antialiasing (≤24 levels, macOS light). |
| 5 | `settings-*-history.png`: layout unchanged apart from type (WO-11 run vs now) | Pass. macOS is the same apart from the tokens. On Windows the list previews and detail text grow to 14 px Body, so previews wrap a word earlier and the list shows about half a row less. The layout is unchanged and nothing is clipped, at default or narrow (de, zh). |

## R1: the Windows provider tile row no longer fills its width (`OnboardingWindow.cs:461-472`)

I measured `onboarding-en-light-2.png` and `-dark-2.png` against the WO-11 run (x64):

| | Tile row (x) | Tile width | Gap | Tile top (y) |
|---|---|---|---|---|
| Before (WO-11) | 44 → 580, flush with the key card below (44 → 580) | 101 | 8 | 164 |
| Now | 44 → **572** | 100 | **7** | **172** |

The row now ends 8 px short of the cards' right edge, and the whole step sits 8 px lower. Every language shows this
(see de-dark). It is the risk the report named.

- **The gap is 7, not 8:** the `RadioButtonsColumnSpacing` set on the group is not read. The template's
  `ColumnMajorUniformToLargestGridLayout` is not a `FrameworkElement`, so its `{ThemeResource}` resolves against the app's
  resources, not the control's. The `SizeChanged` width assumes 8.
- **The extra 8 px above** is most likely the group's empty header row, `RadioButtonsTopHeaderMargin`.

**Fix (likely; CI must confirm):**

1. In `windows/src/OpenTypeless/App.xaml`, add both values as plain resources in `Application.Resources`, right after
   `</ResourceDictionary.ThemeDictionaries>` (:68). This group is the only `RadioButtons` in the app.
   ```xml
   <x:Double x:Key="RadioButtonsColumnSpacing">8</x:Double>
   <x:Double x:Key="RadioButtonsRowSpacing">0</x:Double>
   ```
2. In `OnboardingWindow.cs:464-465`, replace the two `choices.Resources[…]` lines with
   `choices.Resources["RadioButtonsTopHeaderMargin"] = new Thickness(0);`.

**Check:** in `onboarding-en-light-2.png` the tiles run from x 44 to 580 (±1) with 8 px gaps, and the tile top is at
y 164 (±1).

**If that is not enough:** fall back to the report's own option, the same `RadioButton` tiles in the old star-column
`Grid` with `XYFocusKeyboardNavigation` and `TabFocusNavigation = Once`. Keep `PositionInSet`/`SizeOfSet`.

## The worker's flagged items

| Item | Ruling |
|---|---|
| (a) `RadioButtons` spacing | See R1. |
| (b) Windows History type 12–13 → 14 px | Accepted (acceptance 5). This is the token scale working as intended. |
| (c) New popover state pictures | Accepted (acceptance 4). They also show the WO-06 states for the first time, which releases E5's held half. |
| (d) macOS tiles not one group | **Apply directly.** In `macos/Sources/OpenTypeless/Onboarding.swift`, after `.fixedSize(horizontal: false, vertical: true)` at line 364 (the tile `HStack`), add `.accessibilityElement(children: .contain)` and `.accessibilityLabel(L("连接服务商", "Connect a provider"))`. The tiles keep `.isSelected`. |
| (e) Files outside the owned set | Accepted. `MenuPopover.swift` and `PopoverWindow.cs` only route state reads through a snapshot-only `snapshotState ?? controller.state`, plus a "still" flag. In the app it is always nil, so nothing changes. The two `OnboardingWindow.cs` key-field lines stop arrow keys from moving focus to the key box. The new `ActivitySummary` core and fixture are what the order asked for, since the busiest weekday is more than a sum. |
| (f) New shared cases | Accepted. The `spoken` cases cover fillers, a capital-only change, added and changed words, punctuation only, a Chinese run with Chinese labels, the cap, everything removed and both empty. The `ActivitySummary` cases include ties and future days. |

## Notes (non-blocking)

1. Over the cap the spoken list ends "twelve, …." — a separator before the ellipsis and a full stop after it. "twelve…"
   would read more cleanly. This is cosmetic; screen readers mostly skip it.
2. The `ActivitySummary` French reading, "surtout le mardi", is as the report says. Day names are nominative in every
   language.
3. The WO-13 follow-up `daf4a92` matches the ruling line for line: macOS `.processing` → `Brand.caret`; Windows
   `Tint.Voice`/`Tint.Caret` and the status switch. Its CI (macOS 47522190880, Windows 47522193009) was still running
   at the time of this review.

## Score moves

**Recorded now:**

| Dimension | Before | After | Weight | Weighted change | Why |
|---|---:|---:|---:|---:|---|
| E5 | 6.0 | 6.5 | 1.5 | +0.75 | The recording and processing states are now seen in CI. |
| E7 | 6.25 | 6.5 | 1 | +0.25 | History on tokens. |

The weighted sum goes from 650.125 to 651.125, so the overall goes from 6.501 to **6.511**.

**Held for R1:**

| Dimension | Before | After | Weight | Weighted change |
|---|---:|---:|---:|---:|
| F2 | 5.0 | 5.75 | 4 | +3.0 |

That would take the overall to **6.541**. Whether F2 can go above 6 still depends on the owner's VoiceOver and Narrator
pass; the report lists what to listen for.

## Revision `f1791c4`: ACCEPT

**CI.** Both workflows are green:

- macOS run 47522732052.
- Windows run 47522734191, on its second attempt. The first attempt failed only on arm64, in "Dictate through the
  packaged app". That dictation had already passed ("exactly as spoken"). What failed was the fake provider: Python
  crashed at interpreter shutdown while printing a `ConnectionError` traceback from a daemon thread.

**The test-harness fix `840a796` is right.** `Server.handle_error` in `scripts/ci/fake_provider.py` now returns quietly
for `ConnectionError`. That covers a reset, an aborted connection and a broken pipe: the app hanging up on a backup
request or a cancelled clean-up. Any other error is still reported. `socketserver` calls `handle_error` inside the
`except`, so `sys.exc_info()` is valid there.

**R1, measured in `onboarding-*-2.png` (x64, en/zh/fr light, en/de dark):**

| | Before WO-14 | WO-14 merge | `f1791c4` |
|---|---|---|---|
| Tile top | 164 | 172 | **164** ✓ |
| Gap | 8 | 7 | **8** ✓ |
| Row right edge (card edge is 580) | 580 | 572 | **576** |

The App.xaml spacing and the header margin both took effect. The 4 px left at the right edge is the rounding down in
the tile width: `floor((536 − 32) / 5)` is 100, which leaves 4 px. The old star-column `Grid` divided it exactly. This
is a quarter of what it was and is visible only next to the card edge, so I accept the order and release F2.

**Follow-up to apply directly.** In `windows/src/OpenTypeless/UI/OnboardingWindow.cs:471`, drop the `Math.Floor`:

```cs
var width = Math.Max(0, (e.NewSize.Width - Space.S * (count - 1)) / count);
```

The layout's columns are as wide as the widest tile, so with 100.8 px tiles the row ends exactly at the card edge, and
layout rounding snaps the pixels.

**(d) macOS.** The tile `HStack` is now one VoiceOver group named "Connect a provider", and each tile keeps
`.isSelected`.

**Score move released:**

| Dimension | Before | After | Weight | Weighted change |
|---|---:|---:|---:|---:|
| F2 | 5.0 | 5.75 | 4 | +3.0 |

The weighted sum goes from 651.125 to 654.125, so the overall goes from 6.511 to **6.541**. F2 can go above 6 only
after the owner's VoiceOver and Narrator pass.
