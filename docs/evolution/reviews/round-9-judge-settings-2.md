# Round 9 judge: Providers, Models and the onboarding

Judge: strict visual design. Scale 1–10, where 5 is the average competitor (Wispr Flow, Superwhisper, VoiceInk, Typeless) and 10 is the best on the market (Raycast, Linear, 1Password, macOS System Settings at its best).

Pictures: `shots/main/{macos,windows}/<scenario>/`. I looked at en-light-used most closely, plus en-light, en-dark, en-light-live (macOS, key window), de-light, zh-light, fr-dark, the `narrow-*` and `bottom-*` shots, and onboarding 1–4 on both platforms.

## Scores

| Page | macOS | Windows |
|---|---|---|
| Providers | **6.0**: clean and native, with a good card/list split. But it is a form of 18 identical grey letter tiles, and the provider you actually use looks no different from the 17 you don't. | **5.5**: same structure. Adds a Base URL field that stops short of the Paste column, and a bare "• Not set" dot. Two screens of identical **Add** buttons. |
| Models | **5.0**: the owner is right that it is cluttered. Rows stack three controls each (provider picker over model field plus a list button), the right column's left edges are ragged, and the backup expands into three more rows. It reads as a config file. | **4.5**: the same clutter, plus a two-option Engine dropdown (macOS has a segmented control), a cryptic "≡ ⌄" split button, a Host icon that reads as a phone, and a yellow InfoBar wedged between sections. |
| Onboarding | **6.5**: warm gradient, clear four steps, good empty-key state. But step 1 is a text list, step 2 shows raw model IDs, step 3 is mostly empty space, and step 4 repeats step 1's hero. | **6.0**: the same. Body text is lighter and smaller, the AltGr note floats mid-page, and the focused fields' underlines look heavy against the soft gradient. |

Neither page reaches the bar set by Raycast's AI settings or 1Password's integrations, where every provider has its logo, a status and a single "model" control. That is the gap between 5–6 and 8.

## Problems, ranked

1. **Every model row stacks three controls**
   - Shots: `macos/en-light-used/settings-en-models.png`, `windows/en-light-used/settings-en-models.png`.
   - Each Model row puts a provider pop-up above a free-text model ID field and a list button. The pickers in the right column have different widths. On macOS they start at about x = 615, 578, 570 and 578, so the column has no left edge. On Windows the small provider combo floats above a wide text box, and the "≡ ⌄" button doesn't say what it does.
   - Fix: one control per step. A single "model chip" button shows the provider mark, the model name and its price, and opens a searchable picker (popover on macOS, flyout on Windows) grouped by provider, with price and speed columns, as Raycast's AI model picker does. Typing a custom ID becomes the picker's last row ("Use ‘…’"). That turns three controls into one and gives the column a single right-aligned edge.

2. **The backup is expanded inline, so Clean-up grows to seven rows**
   - Shot: `*/en-light-used/bottom-en-models.png`.
   - "Backup when slow or failing" opens Backup provider, Backup model ID and a second Host directly in the card. These are the same controls again, indented, with no grouping. This is most of the clutter the owner feels.
   - Fix: make Backup a drill-in row like Fallbacks: "Backup · deepseek-v4.1-flash ›" opens a sub-page or sheet holding the switch, the model chip and the host. Put Host itself behind the model chip's popover or an "Advanced routing" drill-in, since few people touch it.

3. **Speech to text and Clean-up use two patterns for the same idea**
   - Shots: `settings-en-models.png`, both platforms.
   - Speech to text has a Fallbacks drill-in. Clean-up has a toggle with its own disclosure chevron, plus a chevron that sits next to a switch. The same concept, "what happens when it fails", looks different in each section.
   - Fix: both sections get the same skeleton: Engine/Mode, Model chip, one setting specific to the step (Spoken language, or Style level), and a "When it fails ›" drill-in.

4. **Providers show identical grey letter tiles**
   - Shots: `*/en-light-used/settings-en-providers.png`, `bottom-en-providers.png`, `zh-light/settings-zh-providers.png`.
   - The tiles are O, O, G, S, M, Z, D, A, A, M, V, O, L, C. Two A's (Anthropic, Alibaba), two M's and three O's look like unfinished placeholders. This is the main thing that makes the page look cheaper than Raycast's or Arc's integrations lists.
   - Fix: real brand marks drawn as monochrome template glyphs (one SVG per provider, tinted in the secondary ink so they stay calm and match the "no coloured tiles" rule). Keep the letter only for Custom.

5. **A configured provider shows no state**
   - Shot: `macos/en-light-used/settings-en-providers.png`, and the same on Windows.
   - The key comes from the environment, but the field shows the placeholder "sk-or-v1-…", there is no status pill, Remove is disabled, and the only clue is a two-line caption. The live shot, with no key, shows "Not set", so the page has a pill for bad news only.
   - Fix: a quiet status in the header in every state, for example "✓ Connected · from environment" or "✓ Key saved · tested 2 min ago", and a masked key ("sk-or-…a3f2") in the field. Shorten the caption to "From OPENROUTER_API_KEY" behind the row's **?**.

6. **The Add list takes over the Providers page**
   - Shots: `settings-en-providers.png`, then `bottom-en-providers.png`.
   - The one provider in use takes a quarter of the first screen. The rest is two screens of 17 identical rows, each with an Add button, which repeats what the **Add provider** menu at the top already offers.
   - Fix: keep the configured cards as the page. Put the catalogue under one "Add a provider" section drawn as a compact grid of logo tiles (four per row, name under each, grouped by capability with small captions). Or move it into a sheet with search, as macOS Internet Accounts and 1Password do.

7. **The missing-key warning floats between sections**
   - Shots: `macos/en-light-live/settings-en-models.png`, `macos/de-light/settings-de-models.png`, `windows/de-light/settings-de-models.png`.
   - "OpenRouter has no API key yet / Add key" is its own card between Speech to text and Clean-up. On Windows it is a full-width yellow InfoBar. It belongs to neither section and splits the page.
   - Fix: show it on the affected model chip as a warning glyph plus "No key", with the fix button in the row. Or put one banner under the page title. Never between sections.

8. **Prices wrap and read as noise**
   - Shots: `macos/en-light-used/narrow-en-models.png` ("In $0.825 · Out $4.13 / 1M tokens" wraps to 3 lines), `de-light/settings-de-models.png` on both platforms ("Eingabe $0.825 · Ausgabe $4.13 / 1 Mio. Tokens").
   - Speech to text's caption is just "As billed", which says nothing.
   - Fix: move price into the model chip's picker, where it can be compared. Under the row, show at most a short "$0.83 / $4.13 per M", or this month's actual spend for that step, which is more useful. Drop "As billed".

9. **Windows field alignment and typefaces don't match**
   - Shot: `windows/en-light-used/settings-en-providers.png` (also `narrow-en-providers.png`).
   - The Base URL box ends about 8 px left of the Paste button's right edge, while the API key box plus Paste fills the column. The URL is in a heavy monospace while the key is not, so the two fields look as if they come from different apps.
   - Fix: run the URL box to the column's right edge, as macOS does, and use a lighter mono weight or size that matches the key field's metrics.

10. **Onboarding step 2 speaks in model IDs and mixes two kinds of choice**
    - Shot: `*/en-light-used/onboarding-en-2.png` (also `zh-light`, `fr-dark`).
    - A first-time user sees "microsoft/mai-transcribe-2" and "google/gemini-3.1-flash-lite". The five equal tiles put "On-device · No key", which means no provider at all, among four providers. The tiles are text-only.
    - Fix: brand marks on the tiles. Plain names in the summary ("Transcription: Microsoft MAI", "Clean-up: Gemini Flash-Lite", with the ID behind a **?**). On-device moves out of the row to a secondary choice under the key field: "No key? Use on-device recognition".

11. **Onboarding steps 1 and 4 repeat each other, and step 1 is a text wall**
    - Shots: `onboarding-en-1.png`, `onboarding-en-4.png`, both platforms. `windows/de-light/onboarding-de-1.png` shows it worst.
    - Both steps use the same big icon and a three-item list. Step 1's third item is three lines about API keys and OpenRouter, which step 2's subtitle then repeats. On step 1 the list is left-aligned under a centred hero, with an awkward indent.
    - Fix: step 1 shows, rather than tells. Run a looping 3-second animation of the real capsule: an amber waveform while "speaking", then the text landing with the crimson caret. Under it, one line and the Continue button. Step 4 shows the real shortcut keycap and where the app lives in the menu bar or tray, not the hero icon again.

12. **Onboarding step 3 is mostly empty, and its hint isn't laid out consistently**
    - Shots: `macos/en-light-used/onboarding-en-3.png`, `macos/fr-dark/onboarding-fr-3.png` (hint left-aligned over two lines, while English is centred), `windows/en-light-used/onboarding-en-3.png` (the AltGr warning floats centred in the middle of the page).
    - The Fn keycap is small (about 48 × 36), the bottom third is empty, and a static shot shows no feedback.
    - Fix: a large keycap that visibly goes down while held, a waveform in the box while recording, and a success state ("That's it, 12 words in 1.4 s") that turns Continue into the primary action. Put the layout caveat in one consistent caption style, centred, directly under the keycap.

Smaller issues:
- Windows Models: Engine is a dropdown with two options. Use a segmented `SelectorBar` or radio buttons, to match macOS.
- Windows Host uses `Glyphs.Server`, which renders like a phone at 20 px. Use a stacked-server or "network" glyph.
- macOS captures that aren't the key window show switches that are on with a grey track (`en-light-used`, `en-dark` Models), easy to misread as off next to the spending limit that is off. The live shot is correct, so this is a capture artifact, but judge switches only from `*-live`.

## Bold ideas

1. **Models as a pipeline, with an inspector.** At the top of Models, draw the actual pipeline as one horizontal strip: 🎙 → [Speech to text chip] → [Clean-up chip] → ✎ text. Each chip shows the provider mark, the model name and this month's cost and median latency. Clicking a chip selects it, and the page below becomes that step's inspector: model picker, language or style, "When it fails ›", host. Only one step's settings are on screen at a time, which halves the visible rows without removing a single setting. Borrowed from Apple Shortcuts' action flow, Raycast AI's model picker, and Superwhisper's "mode" cards.

2. **Providers as Accounts.** Model it on macOS Internet Accounts and 1Password's integrations page.
   - Each configured provider is a rich card: logo, name, a status line ("Connected · tested 2 min ago · $3.21 this month · used by Speech to text and Clean-up"), masked key, and Test and Remove behind a "…" menu.
   - "Add provider" opens a sheet with a search field and a logo grid, grouped by capability, with a "Recommended" badge on OpenRouter and "No key needed" on Ollama and LM Studio.
   - The page's resting state is short and confident instead of a 17-row catalogue.

3. **Onboarding that demos and then lets you dictate.** Wispr Flow and Superwhisper win their first minute by showing the magic.
   - Step 1 is an animated capsule demo.
   - Step 3 embeds the real HUD capsule inside the window, and ends with a before-and-after card: what you said, raw, struck through, next to the cleaned text, with the crimson caret.
   - Keep the warm amber gradient, but let it react, glowing amber while recording. This would become the brand's signature moment, which the static pages don't have today.
