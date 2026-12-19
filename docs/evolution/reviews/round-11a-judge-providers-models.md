# Round 11a judge: Providers and Models ("quiet sheet", PR #95)

Pictures: `r11shots/pr-95/{macos,windows}/{en-light,en-dark,de-light,de-dark,zh-light,zh-dark}/` (settings-, narrow-,
wide-, bottom-providers, warning-models) and macOS `en-light-live`, against `shots/pr-92/...` (2.15.0) and the liked
General mockup (`research/round11-general-liked.png`). Code read at `wt-r11` HEAD 1465847.

## Scores (2.15.0 → round 11a)

| Page | Looks mac | Looks Win | Usability mac | Usability Win | Verdict |
|---|---|---|---|---|---|
| Providers | 7.5 → **7.5** | 7.0 → **7.5** | 7.5 → **7.5** | 7.0 → **7.0** | KEEP, polish |
| Models | 7.5 → **8.0** | 6.5 → **8.0** | 7.5 → **8.0** | 6.5 → **8.0** | KEEP |

## Models: is it simple now?

Yes. The owner's "cluttered" complaint is answered. 2.15.0 had a pipeline hero card, three card groups with row icons,
a level segment on its own line and a scroll. Now the page is a title, two short steps (model row with its mark, then
Engine, Spoken language, More options; model row, Clean up with AI, More options) and one Spending row. It fits a
960×660 window in every language (`*/settings-*-models.png`). The model row carries provider and live price
("OpenRouter · In $0.825 · Out $4.13 / 1M tokens"). Each More options summary says what's inside ("Backup:
deepseek-v4.1-flash · Automatic host"). That reads like Typeless/Superwhisper's settings sheet. Windows' old hero
defects (truncated nodes, half-size Voice glyph, clipped German combo) are gone, because the hero is gone. Windows and
macOS now match nearly pixel for pixel (both content columns 640 wide, the same row order, the same strings, and
"Automatisch erkennen" whole on both).

Every setting is still reachable. I checked this in code (`ModelsPage.swift` `speechSection`/`sttMore`/`cleanUpSection`/
`polishMore`/`SpendLimitSection`). The settings: Engine (Provider/On-device), model + provider via Change, Spoken
language, host or entered price, backup switch, Backup provider, Backup model ID, backup price/host, on-device when
offline + its model download, clean-up strength, monthly limit + amount + progress. **No picture shows an open More
options fold, the Change picker, On-device engine or the spending limit switched on.** Those states are judged from code only.

What works: one left edge for labels and models (mark at 262, row titles at 262 when there's no mark); hairlines on top
of every row, none doubled; the sample sentence sits under Clean up with AI without its own hairline (right); calm light
mode; segmented strength control right-aligned like every other control; the trailing "API keys are in Providers" fills
the title row like History's filter.

## Providers

The 17-tile grid became one list: Your providers (OpenRouter open when it lacks a key, with API Key/Paste, Base URL,
Get an API key, Remove, Test), On this computer or your own server (On-device → Models), Add a provider (one row per
provider, what it does under the name, Add on the right). Much quieter than 2.15.0's tiles and four tinted group
headers, and German fits everywhere (`*/de-*/narrow-de-providers.png`, `bottom-de-providers.png`). A set-up provider
collapses to a single row with "✓ Key set ›" (`en-dark`), which is exactly the brief. It loses half a point against
Models because the long Add list is fifteen identical grey pills beside fifteen coloured monograms. That column of
buttons is now the loudest thing on any settings page.

## MUST-FIX

M1. **Both, Providers: the masked key in the subtitle truncates and repeats the status.**
`macos/de-dark/narrow-de-providers.png`: "Für Spracherkennung und Bereinigung verwendet · s…"; Windows same picture:
"…verwendet · sk-or-v1-…"; en: "Used for speech-to-text and clean-up · sk-or-v1-…lder" next to "✓ Key set". Code:
macOS `ProvidersPage.swift` `subtitle` (~line 233, `"\(usage) · \(key)"`); Windows `ProvidersPage.cs` ~line 344
(`_usage.Text = … $"{UsageLine()} · {masked}"`). Fix: subtitle = usage only. Put the tail in the status ("✓ Key
…a1b2"), or leave it to the open row's field.

M2. **macOS, Providers: "Get an API key" is a filled button with an icon; Windows (and brief §2) has a text link.**
`macos/en-light/settings-en-providers.png` (grey pill at 278–406) vs `windows/en-light/settings-en-providers.png` (plain
grey text). Code: `ProvidersPage.swift` `actions`: the `Link` picks up the section's sheet button style. Fix: give the
Link `.buttonStyle(SheetLinkButtonStyle(style: .detail))` (as Remove has), keep the small arrow at secondary colour.

M3. **Windows, Providers: API Key and Base URL fields don't share a left edge.** `windows/en-light/settings-en-providers.png`:
key field 598–836, URL field 665–902; `windows/de-light/narrow-de-providers.png`: 474 vs 565. macOS starts both at
the same x. Code: `ProvidersPage.cs` `BuildDetails` + `ShapeField` (both `Width = FieldWidth` 240; Paste follows the
key, a collapsed Reset follows the URL). Fix: give both rows' trailing a 2-column Grid (field `*` with `MinWidth 240`,
button `Auto`) of the same total width, URL field spanning both columns while Reset is collapsed, so the two fields begin
together and the URL runs to the edge as on macOS.

M4. **Both, Models: the strength sample still stutters (round-9 M6, still open).** Every `settings-*-models.png`: "~~um
so~~ So I think we should~~, uh,~~ ship it Friday."; de "~~ähm, also ich~~ Ich denke…". Cause: the word diff treats
"so"/"So" and "ich"/"Ich" as different words. Code: macOS `Components.swift` `strengthSampleRaw`/`StrengthSample`
(~line 886); Windows `UI/Components.cs` ~line 1023 and its sample renderer. Fix: match words case-insensitively and show
the cleaned casing: "~~um~~ So I think we should~~, uh,~~ ship it Friday."; "~~ähm, also~~ Ich denke, wir
sollten~~, äh,~~ Freitag releasen." (zh is already fine).

M5. **macOS: the content column moves 9 pt between a page that scrolls and one that doesn't.** `macos/en-dark/settings-en-providers.png`
(left edge 262, right 902) vs `macos/en-dark/settings-en-models.png` (271/911); wide: Providers 582 vs Models 591. The
centring uses the scroll view's clip width, which shrinks by the legacy scroller when the page overflows. Users with
"Show scroll bars: Always" or a mouse will see every page switch jolt. Windows is steady (273 on both). Code: the page
scaffold's centring in `DesignSystem.swift` (`PageScaffold`/`SheetColumnsLayout` offered width). Fix: centre the
column against the outer (pre-scroller) width, or always reserve the scroller gutter, so every page has one left edge.

M6. **Both, Models: two stacked warning cards are the heaviest thing on the page, and they aren't "flat".**
`*/en-light/warning-en-models.png`: two full-width tinted boxes with amber borders (≈100 pt) before the first step.
Windows fills them cream. The brief (§1) asks for a tinted hairline box or a left rule without fill. Code: macOS `ModelsPage.swift`
~line 45–55 (`Banner` per provider); Windows `ModelsPage.cs` ~line 254–268. Fix: one banner listing all of them
("OpenRouter and Groq have no API key yet", one "Add keys" that opens Providers), or no banner at all and the
warning on the step's own model row (amber "No API key" as the detail line, "Add key" beside Change). Either way, no fill.

M7. **Both, Providers: the Custom provider's mark is still a blank grey "C" (round-9 M5, still open).**
`*/bottom-*-providers.png`: the only unhued, letter-only mark in the list. Code: macOS `ProviderMark`/`Monogram`;
Windows `Components.cs` `Monogram.Make`. Fix: a glyph (`curlybraces` / Segoe `` Code) on the neutral fill at the
same strength as the others.

## Nice-to-haves

N1. **Providers: quieter Add list.** Replace the fifteen grey "Add" pills with a text action ("Add", secondary) or a
"+" that appears on hover, with the whole row clickable. Or show the four recommended and a "Show all providers"
fold, as the competitor research's model lists do. This is the step to 8+.
N2. **Providers: local providers in their own section.** Ollama, LM Studio and Custom sit under Add a provider with the
subtitle "On this computer or your own server · No key", the title of the section above, which holds only On-device.
Put their Add rows in that section (brief §4: "Local/on-device as its own section").
N3. **Models: Engine above the model row.** Engine decides what the model row is (a provider model vs On-device), so
reading model then engine is backwards. Or drop the Engine row and make On-device a choice in Change's picker.
N4. **Models: picture the hidden states.** Add CI scenarios for an open More options fold (both steps, backup on), the
Change picker, Engine = On-device, and the spending limit on. The folds still use the old Backup provider +
Backup model ID pair (round-9 D1, not done). Without pictures nobody can judge whether an open fold looks like the rest.
N5. **Both: the Base URL in monospace** reads heavier and larger than the key field beside it. Use the 12 pt mono
(macOS `TextStyle.detail.font().monospaced()`, Windows FontSize 12) or the regular face.
N6. **Wide windows:** both pages are one 640 pt column with 480 pt empty on each side at 1600 wide
(`macos/en-light/wide-en-*.png`). Acceptable for lists. Providers could take two columns on wide (Your providers + local
left, Add list right), as General does.
N7. **Parity details:** Windows "Recommended" has no star (macOS has an outline star); Windows "Add provider" has a
chevron, macOS doesn't; On-device's glyph is a laptop on macOS and a drive on Windows. The "Models" link on the On-device
row and "API keys are in Providers" look like plain text: give them a trailing "›".

## Keep or redo

- **Models: KEEP.** It's the clearest page in the app now and the answer to "cluttered". Fix M4 and M6, then N3 and N4.
- **Providers: KEEP and polish.** M1–M3, M7, then N1/N2 to calm the Add list.
