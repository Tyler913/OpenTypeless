# Round 11b judge: Providers and Models ("quiet sheet", PR #95 after the 11a fixes)

Pictures: `r11b/pr-95/{macos,windows}/{en-light,en-dark,en-light-used,de-light,de-dark,zh-dark,fr-light}/` (settings-,
narrow-, wide-, bottom-providers, warning-models), against `r11shots/pr-95/...` (11a) and `shots/pr-92/...` (2.15.0),
and the liked General mockup. Code read at `wt-r11` HEAD 3176c9b.

## Scores (2.15.0 → 11a → 11b)

| Page | Looks mac | Looks Win | Usability mac | Usability Win | Verdict |
|---|---|---|---|---|---|
| Providers | 7.5 → 7.5 → **8.5** | 7.0 → 7.5 → **8.0** | 7.5 → 7.5 → **8.0** | 7.0 → 7.0 → **7.5** | KEEP |
| Models | 7.5 → 8.0 → **8.5** | 6.5 → 8.0 → **8.5** | 7.5 → 8.0 → **8.5** | 6.5 → 8.0 → **8.5** | KEEP |

## 11a must-fixes: status

| # | Item | Status | Evidence |
|---|---|---|---|
| M1 | Masked key in the subtitle | **Fixed** both | Subtitle is usage only. Status reads "✓ Key …lder" (`en-dark/settings-en-providers.png`, both). |
| M2 | macOS "Get an API key" filled pill | **Fixed** | Text link with ↗ (`macos/en-light/settings-en-providers.png`). |
| M3 | Windows key/URL fields on different left edges | **Fixed** | Both start at 625 (`windows/en-light/settings-en-providers.png`) and at 590 (`windows/de-light/narrow-de-providers.png`). The URL field runs to the edge. |
| M4 | Strength sample stutter | **Fixed** both | "~~um so~~ I think we should~~, uh,~~ ship it Friday."; de "~~ähm, also~~ Ich denke…" (`*/de-dark/settings-de-models.png`). |
| M5 | macOS column shifts 9 pt between scrolling and non-scrolling pages | **Fixed** | Title left edge is 262 on every Providers/Models picture, 456 on wide. Windows is 275 everywhere. |
| M6 | Two filled warning cards | **Fixed** both | One banner, "OpenRouter and Groq have no API key yet · Add keys" (`*/en-light/warning-en-models.png`). A pixel sample inside the box gives the page colour (251,251,250 / 21,21,21), so it has a hairline and no fill. |
| M7 | Blank grey "C" for Custom | **Fixed** both | `</>` glyph on the neutral tile, the same as On-device. |

11a nice-to-haves also done: N1 (Add is quiet "+ Add" text, no column of pills), N2 (Ollama, LM Studio and Custom
moved into "On this computer or your own server"), N5 (Base URL in detail-size mono). Not done: N3 (Engine still
under the model row), N4 (no pictures of open More options, the Change picker, On-device engine or the spending limit
switched on), N6 (wide is still one 640 column), and most of N7.

## Providers

What works: the page now reads as three short lists with one rhythm. Your providers, then local, then Add. Each row has
its mark, name and usage on one left edge, and the action on the right edge. With the pills gone, the Add list is
quiet: the coloured monograms are the only colour, and that's right because they identify the provider. The open
OpenRouter row (API Key + Paste, Base URL, Get an API key · Remove · Test) is tidy on both platforms, and its fields
now line up on Windows. German fits at 860 on both (`*/de-light/narrow-de-providers.png`, `windows/de-dark/bottom-de-providers.png`).
Hairlines are single throughout, and no row is doubled or missing one. Light mode is as calm as dark.

### MUST-FIX

P1. **Windows: a disabled text link looks enabled (Remove).** `windows/en-light/settings-en-providers.png`: "Remove" is
drawn at the same grey (107,107,107) as "Get an API key" and "Models". But it's disabled (`ProvidersPage.cs` ~line
394, `_remove.IsEnabled = !inUse && _settings.IsSetUp(_id)`), so a click does nothing. macOS dims it to (193,193,192)
(`macos/en-light/settings-en-providers.png`). Cause: `Sheet.Link` in `UI/DesignSystem.cs` (~line 357) sets an explicit
`SecondaryBrush` on the label TextBlock, so the button's disabled visual state never reaches the text. Fix: in `Link`,
hook `IsEnabledChanged` and set the label's foreground to the tertiary/disabled brush (or `Opacity = 0.45`) while it's
disabled. This fixes every disabled sheet link on every page, not only Remove.

### Nice-to-haves

- **Parity leftovers (N7):** Windows "Recommended" has no outline star, and Windows "Get an API key" has no ↗. Windows
  "Add provider" shows a chevron and macOS doesn't (pick one: both open a menu, so both get the chevron, or neither).
  On-device is a laptop on macOS and a drive on Windows. The "Models" text on the On-device row still reads as plain
  text: give it a trailing "›" on both.
- **macOS narrow de:** the Base URL field is a few points too narrow at 860 and cuts the last glyph mid-letter
  ("…/api/v▏", `macos/de-light/narrow-de-providers.png`). Windows fits. Truncate the unfocused value with a tail
  ellipsis, or let the field take the space Paste leaves on the key row.
- "✓ Key …lder" can read like a cut word with CI's placeholder key. Real keys end in hex, so this is cosmetic. "Key ••a1b2"
  or "Key ends a1b2" would never look truncated.
- Wide (N6): one 640 column with ~460 pt empty on each side (`macos/en-light/wide-en-providers.png`). Acceptable for a
  list. Two columns (Your providers + local left, Add right) would match General.

## Models

What works: this is still the clearest settings page. Each step is a short list (model row with mark and live price,
Engine, Spoken language, More options with a summary), there's one Spending row, and a footnote. The warning is now one flat
line that names every provider without a key, with a single "Add keys". It no longer outweighs the steps. The sample
sentence is now correct in en, de and fr and has no stutter. Windows and macOS match in order, sizes and strings. The one
difference, "On-device when offline" vs "Offline needs the speech model", is state: both apps choose by whether the
offline model is present (`ModelsPage.swift` `sttMoreSummary`, `ModelsPage.cs` ~line 193), and CI's Windows has no model.
German and French fit at 860 on both, and the segmented strength control doesn't clip.

### MUST-FIX

None.

### Nice-to-haves

- **Strike runs into the next word:** the strike line covers the trailing space and touches the next word, so it
  reads "um so‑I" and "should, uh,‑ship" (zoom of every `settings-*-models.png`). Strike only the removed words and
  leave the joining space unstruck (macOS `Components.swift` `StrengthSample`, Windows `UI/Components.cs` sample renderer).
- **N4 still open:** add CI scenarios for both More options folds open (backup on), the Change picker, Engine =
  On-device, and the spending limit on. Those states have never been judged in the new look.
- **N3:** Engine decides what the model row means, so put Engine first, or make On-device a choice inside Change.
- Windows default (944×651) doesn't show the Spending row in full. "Fits one screen" (commit 1465847) is true on macOS
  only, and there is no bottom-models picture. Add one for Windows, or tighten the title's top space.

## Cross-page note (not scored here)

The macOS title sits ~14 pt below the window top (`*/settings-en-*.png`). The mockup has much more air above
"General", and Windows has ~24 px under its title bar. That's the shared scaffold, so the General judge owns it, but it shows most on
these two pages because they start straight with a list.

## Keep or redo

- **Providers: KEEP.** Fix P1 (a real defect: a dead link that looks live). Then the parity nits.
- **Models: KEEP.** No must-fix. Next: picture the hidden states (N4).
