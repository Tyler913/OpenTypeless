# WO-13 review: settings pages pass

**Verdict: ACCEPT, with one follow-up.** Reviewed at merge `979b87f` (`git diff d384a02 979b87f`). Both CI runs are green:

- macOS run 47520511395
- Windows run 47520513131

The follow-up is my ruling on the processing colour, item (c) below. It is three small edits, listed at the end, that
the orchestrator can apply directly. It does not hold back the score moves.

## Acceptance

| # | Check | Result |
|---|---|---|
| 1 | CI green; lint with 8 new strict files; numeric parity test | Pass. `test_design_tokens.py`: 18 tests OK locally. `i18n/check.py`: 697 strings, 0 problems. |
| 2 | Raw sizes | Pass. At `979b87f`, `grep -c "\.system(size:"` gives 0 in `SettingsPages.swift` and 0 in `AppsPage.swift`. No `FontSize = n` or numeric `Ui.Text(…, n)` remains in the six Windows pages. No `token-exempt` lines were needed. |
| 3 | Chips in `settings-*-style` and `narrow-*-style`, all languages, both platforms | Pass (zh terms not shown, see note 1). The five sample terms render as outlined chips with a ✕ in en/zh/de/fr, light and dark, at both sizes. Nothing is clipped, and the add field is always visible. Wrapping is correct: on macOS the field fits on the first row at the default size and moves to a second row at narrow; on Windows it moves to a second row at both sizes, because the row has about 145 px left and the field is 180 px. |
| 4 | No system-blue pixel (B>200, R<80, 90<G<150) | Pass. I scanned all 254 `settings-`/`narrow-` pictures of shortcut, providers, style, apps, general, models and history on both platforms with this rule, and again with a looser one (B>170, B−R>90, B−G>40). Neither found a pixel. |
| 5 | Logo vs row icons, `en-light-live` | Pass. The macOS tile edge is at about 30.5 px against the Home icon's 29.3 px; first-run is 22 against 21.3. Both are within 1 pt (1× captures). |
| 6 | Windows Apps rows have icons | Pass. Every row starts with the 28 px fallback app glyph in tertiary colour; the macOS rows use the grey square fallback. The layout matches macOS: icon, name over summary, then chevron. |
| 7 | Chip parity | Pass. Both platforms: ink outline at 40 %, body text, secondary ✕, 8 pt/px spacing. Behaviour is the same on both (Return/Enter, typed separators, paste split, import rules, summary caption). |

## The worker's flagged items

| Item | Ruling |
|---|---|
| (a) Fn banner globe may render multicolour blue | **No.** In `settings-{en,zh}-light-shortcut.png` the globe is neutral ink (darkest pixel 42,42,42; no pixel with saturation above 40). In dark it is the dark ink (228,228,232). Plain `globe` has no multicolour layers. |
| (b) Windows "In progress" still blue (`UI/SettingsPage.cs:139`) | **Real**, but outside the files this order owned. No snapshot has an in-progress record, so the pixel check couldn't catch it. Fixed by the follow-up. |
| (c) Processing: ink (the order) or crimson (DESIGN.md)? | **Crimson; DESIGN.md is right and my order was wrong.** DESIGN.md §UI says "the brand owns two states: amber is the voice (recording), crimson is the caret", and ink is "everything at rest". The menu-bar panel's pill is already crimson while processing, so History should match. The order's "voice / ink roles" was my error; the worker followed it correctly. |
| (d) Windows `PaneHeader` unchanged | **Fine as is.** The tile edge is at about 16 px against the Home icon's 18 px in `win/en-light/settings-en-general.png`. That is within 2 px, and the visible edge includes the tile's shadow. No change needed. |
| (e) Unused vocabulary placeholder string removed | **Accepted.** `check.py` fails on unused strings, and the text areas it labelled are gone on both platforms. Append-only is meant to protect strings still in use and their order, not dead ones. |
| (f) Windows app-icon fallback | Seen in every `*-apps.png` on Windows (see 6). |
| (g) Chips at narrow and wide, en/zh/de/fr | Narrow and default pass (see 3). There is no `wide-*-style` capture, because WO-11 adds wide captures only for home and history. The layout is a flow that can only add room, so this is not a risk. |

## Notes (non-blocking)

1. **zh chips are not seen.** The sample vocabulary is the same five Latin terms in every scenario. A CJK term in the zh
   sample data (`UISnapshots.*`) would close acceptance 3's "zh terms render as chips". This is for whichever order
   next owns the snapshot data.
2. On macOS, the Import / Export buttons under the chips read smaller than the caption around them (a small control
   size). They were like this before WO-13, but they are worth a look in a later pass.
3. `StylePage.importSummary` widened to file-internal: fine.

## Follow-up to apply directly (ruling (c), both platforms)

1. `macos/Sources/OpenTypeless/SettingsPages.swift:2162-2164`. Change the comment to "amber while the voice is taken,
   crimson (the caret) while it's being worked on", and change `case .processing: return Brand.ink` to
   `case .processing: return Brand.caret`.
2. `windows/src/OpenTypeless/UI/DesignSystem.cs:207`. Add `Voice, Caret` to `enum Tint`. In `Palette.Of`, before
   `Tint.Accent =>` (:223), add:
   ```cs
   Tint.Voice => (Brand.VoiceBrush as SolidColorBrush)?.Color ?? Color.FromArgb(255, 0xA8, 0x64, 0x00),
   Tint.Caret => (Brand.CaretBrush as SolidColorBrush)?.Color ?? Color.FromArgb(255, 0xD4, 0x12, 0x39),
   ```
3. `windows/src/OpenTypeless/UI/SettingsPage.cs:139`. Replace `_ => UI.Tint.Blue,` with
   `DictationStatus.Recording => UI.Tint.Voice,` followed by `_ => UI.Tint.Caret,`.

## Score moves

| Dimension | Before | After | Weight | Weighted change |
|---|---:|---:|---:|---:|
| E3 | 6.5 | 7.25 | 2 | +1.5 |
| E1 | 6.0 | 6.5 | 3 | +1.5 |

E3 gets chips, tokens, state colour and the sidebar. E1 gets no raw sizes left in the settings pages and numeric parity
enforced in CI. I3 stays at 8.0.

The weighted sum goes from 647.125 to 650.125, so the overall goes from **6.471 to 6.501**.
