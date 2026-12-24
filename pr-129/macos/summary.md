### Native UI rendering smoke test

English + Chinese + German + French × light + dark, and en-light-used (English, light, with the sample data the dark ones have); 9 scenarios, 73–118 images each: every Settings page at the one-column size, at the size the app opens at (1180 × 760, `default-*`), at the minimum (`narrow-*`) and wide (`wide-*`, on Windows at least 1400 px at 1x), each captured after resizing one window, with every fold closed as a user first sees it (as `layout.txt` measures the columns), and the sidebar checked to fit over its foot (`sidebar.txt`); the pages are Home, History, Modes, Words, You, Apps, General, Recording & text and AI providers; AI providers with clean-up on a provider that has no key, the pipeline's warning beside a step that is set up (`warning-*`); in English and German the long pages scrolled to their end too, their folds open (`bottom-*`), each checked to differ from its first screen; finding a setting, the search with its results (`search-*`) and Recording & text landed on Microphone › Input device in the middle of the page (`landed-*`, checked to differ from its first screen and its end); in German and French General's links at the minimum size, the fold open and its header at the top (`links-*`), checked the same way against the page's `narrow-*` picture; in English Words, Apps and AI providers wide with far more in their lists than anyone starts with (`crowded-*`), so every list is seen bounded; in en-light-used History wide on a dictation of about 3,000 characters that clean-up rewrote, its first screen, its comparison at the end and the comparison after Next (`history-long-*`), and in German at the minimum, its summary at the top (`narrow-de-history-long`), then a three-turn Ask conversation and the Questions chip on (`history-conversation`, `history-filter-questions`). This does not test clicks or compare visual baselines. A contact sheet per scenario (`contact-<scenario>.png`) is at the root of the snapshots artifact.

All 746 images decoded and contained visible content.


#### Live (best effort)

en-light-live, en-dark-live, en-light-used-live: captured by the window server, 53 images each: real Liquid Glass, and every titled window (Settings, onboarding, the Scratchpad) as the key window of the active app. The app waits for that before each capture, and every Settings picture must have a red close button. The HUD is borderless and never key; `hud-glass.png` is its real Liquid Glass over a fixed busy backdrop, and `hud-answer-live.png` the Ask card in its own real panel, never key (WO-90); `popover-live.png` is the real panel under a status item; `search-en.png` is a query typed into the real window's search field while it has the focus, `landed-en.png` that window landed on Microphone › Input device (checked to differ from Recording & text's first screen), and Home and History are also taken from the real window resized to its minimum and wide (`narrow-*`, `wide-*`), and every page at the size the window opens at, 1180 × 760 (`opening-*`, the README's pictures); en-light-used-live has the sample data, so History and Home are seen in use in light. The app leaves any of these out, reported missing here, rather than capture it in the background. A window that isn't key fails the run; anything else here is reported, not required.

All 159 images decoded and contained visible content, every titled window key.


#### Time per picture

From the picture before it, the slowest 3 of each scenario; one of more than 15 s fails an off-screen scenario. The first one's has the app's launch in it and never fails. All of them are in each scenario's `picture-times.txt`.

- **en-light**: 88 in 71 s; `scratchpad-en.png` 2.7 s, `scratchpad-search-en.png` 2.4 s, `modes-own-en.png` 2.2 s
- **en-dark**: 88 in 69 s; `scratchpad-en.png` 2.3 s, `scratchpad-search-en.png` 2.3 s, `modes-own-en.png` 2.3 s
- **zh-light**: 73 in 48 s; `scratchpad-zh.png` 2.3 s, `modes-own-zh.png` 2.1 s, `words-snippets-zh.png` 1.7 s
- **zh-dark**: 73 in 49 s; `scratchpad-zh.png` 2.3 s, `modes-own-zh.png` 2.2 s, `words-snippets-zh.png` 1.8 s
- **de-light**: 79 in 56 s; `scratchpad-de.png` 2.3 s, `modes-own-de.png` 2.1 s, `words-snippets-de.png` 1.7 s
- **de-dark**: 79 in 58 s; `scratchpad-de.png` 2.3 s, `modes-own-de.png` 2.3 s, `words-snippets-de.png` 1.8 s
- **fr-light**: 74 in 48 s; `modes-own-fr.png` 2.4 s, `scratchpad-fr.png` 2.3 s, `words-snippets-fr.png` 1.8 s
- **fr-dark**: 74 in 50 s; `scratchpad-fr.png` 2.3 s, `modes-own-fr.png` 2.2 s, `words-snippets-fr.png` 1.7 s
- **en-light-used**: 118 in 94 s; `scratchpad-en.png` 2.3 s, `history-long-next-en.png` 2.3 s, `scratchpad-search-en.png` 2.3 s
- **en-light-live**: 53 in 68 s; `landed-en.png` 2.7 s, `search-en.png` 2.0 s, `popover-live.png` 1.7 s
- **en-dark-live**: 53 in 69 s; `landed-en.png` 2.8 s, `search-en.png` 2.1 s, `popover-live.png` 1.8 s
- **en-light-used-live**: 53 in 68 s; `landed-en.png` 2.7 s, `search-en.png` 2.1 s, `popover-live.png` 1.8 s


#### New cut lines (WO-91)

Each off-screen scenario's unexpected `trimmed.txt` lines and its `wordbreaks.txt` lines, against the previous run's: compared with ci-screenshots/main/macos (commit 8a390d485d207a58a36ebc4354048436f0183087, run 51537725770): 36 files; a new one fails the run unless `scripts/ci/trim-allow.txt` allows it. Every `squeezed.txt` and `clipped.txt` line fails unless `trim-allow.txt` allows it, whether the baseline has it or not (WO-127).

- none


#### Trimmed text (macOS, report only)

Every probed `Text` (`FitProbe.swift`: settings rows, the panel's and Home's mode tiles and Recent rows, the Apps rows, the Models details, History's rows, the Scratchpad's notes, the HUD's notices) that needs more height than its frame at its width, so it is cut off, in each off-screen picture, from the app's `trimmed.txt` (the whole list is in each scenario's folder of the snapshots artifact; at most 40 unexpected and 3 expected ones are shown here per scenario). Expected: the texts tagged `expected`, dictation previews, which are meant to be cut.

- **en-light**: 0 trimmed, 25 expected
  - Trimmed (unexpected): 0
  - Trimmed (expected: dictation previews): 25
    - `modes-own-en.png`: Turn what I said into a reply email: a greeting, short paragraphs and a sign-off. · Keep my points in their order, in a friendly, professional tone. Don't add facts I didn't say, and keep every name, date and number exactly as I said them. · If I mention an attachment, say it's attached. If I ask a question, put it in its own paragraph near the end. · Sign off with “Best,” and my first name.
    - `modes-own-en.png`: Transforme ce que j’ai dit en notes de réunion : résumé, décisions, puis actions (qui, quoi, quand).
    - `modes-own-en.png`: Förmliche E-Mail-Antwort
    - … and 22 more in `en-light/trimmed.txt`
- **en-dark**: 0 trimmed, 77 expected
  - Trimmed (unexpected): 0
  - Trimmed (expected: dictation previews): 77
    - `default-en-home.png`: Weekly sync notes. The onboarding flow is done, the billing migration is on track, and the search rewrite needs one more week.
    - `default-en-home.png`: Förmliche E-Mail-Antwort
    - `settings-en-home.png`: Förmliche E-Mail-Antwort
    - … and 74 more in `en-dark/trimmed.txt`
- **zh-light**: 0 trimmed, 8 expected
  - Trimmed (unexpected): 0
  - Trimmed (expected: dictation previews): 8
    - `modes-own-zh.png`: Turn what I said into a reply email: a greeting, short paragraphs and a sign-off. · Keep my points in their order, in a friendly, professional tone. Don't add facts I didn't say, and keep every name, date and number exactly as I said them. · If I mention an attachment, say it's attached. If I ask a question, put it in its own paragraph near the end. · Sign off with “Best,” and my first name.
    - `modes-own-zh.png`: Transforme ce que j’ai dit en notes de réunion : résumé, décisions, puis actions (qui, quoi, quand).
    - `modes-own-zh.png`: Förmliche E-Mail-Antwort
    - … and 5 more in `zh-light/trimmed.txt`
- **zh-dark**: 0 trimmed, 52 expected
  - Trimmed (unexpected): 0
  - Trimmed (expected: dictation previews): 52
    - `default-zh-home.png`: Weekly sync notes. The onboarding flow is done, the billing migration is on track, and the search rewrite needs one more week.
    - `default-zh-home.png`: Förmliche E-Mail-Antwort
    - `settings-zh-home.png`: Förmliche E-Mail-Antwort
    - … and 49 more in `zh-dark/trimmed.txt`
- **de-light**: 0 trimmed, 8 expected
  - Trimmed (unexpected): 0
  - Trimmed (expected: dictation previews): 8
    - `modes-own-de.png`: Turn what I said into a reply email: a greeting, short paragraphs and a sign-off. · Keep my points in their order, in a friendly, professional tone. Don't add facts I didn't say, and keep every name, date and number exactly as I said them. · If I mention an attachment, say it's attached. If I ask a question, put it in its own paragraph near the end. · Sign off with “Best,” and my first name.
    - `modes-own-de.png`: Transforme ce que j’ai dit en notes de réunion : résumé, décisions, puis actions (qui, quoi, quand).
    - `modes-own-de.png`: Förmliche E-Mail-Antwort
    - … and 5 more in `de-light/trimmed.txt`
- **de-dark**: 0 trimmed, 56 expected
  - Trimmed (unexpected): 0
  - Trimmed (expected: dictation previews): 56
    - `default-de-home.png`: Weekly sync notes. The onboarding flow is done, the billing migration is on track, and the search rewrite needs one more week.
    - `default-de-home.png`: Förmliche E-Mail-Antwort
    - `settings-de-home.png`: Förmliche E-Mail-Antwort
    - … and 53 more in `de-dark/trimmed.txt`
- **fr-light**: 0 trimmed, 14 expected
  - Trimmed (unexpected): 0
  - Trimmed (expected: dictation previews): 14
    - `default-fr-modes.png`: Répond au-dessus de la capsule
    - `default-fr-modes.png`: Modifier la sélection
    - `settings-fr-modes.png`: Répond au-dessus de la capsule
    - … and 11 more in `fr-light/trimmed.txt`
- **fr-dark**: 0 trimmed, 57 expected
  - Trimmed (unexpected): 0
  - Trimmed (expected: dictation previews): 57
    - `default-fr-home.png`: Weekly sync notes. The onboarding flow is done, the billing migration is on track, and the search rewrite needs one more week.
    - `default-fr-home.png`: Förmliche E-Mail-Antwort
    - `settings-fr-home.png`: Förmliche E-Mail-Antwort
    - … and 54 more in `fr-dark/trimmed.txt`
- **en-light-used**: 0 trimmed, 142 expected
  - Trimmed (unexpected): 0
  - Trimmed (expected: dictation previews): 142
    - `default-en-home.png`: Weekly sync notes. The onboarding flow is done, the billing migration is on track, and the search rewrite needs one more week.
    - `default-en-home.png`: Förmliche E-Mail-Antwort
    - `settings-en-home.png`: Förmliche E-Mail-Antwort
    - … and 139 more in `en-light-used/trimmed.txt`


#### Broken inside a word (macOS, report only)

Every probed `Text` (`FitProbe.swift`) whose widest word is wider than its frame, so a line broke inside the word, measured by SwiftUI in the text's style, from the app's `wordbreaks.txt` (at most 40 are shown here per scenario).

- **en-light**: 0 broken
- **en-dark**: 0 broken
- **zh-light**: 0 broken
- **zh-dark**: 0 broken
- **de-light**: 0 broken
- **de-dark**: 0 broken
- **fr-light**: 0 broken
- **fr-dark**: 0 broken
- **en-light-used**: 0 broken


#### Squeezed text (macOS)

Every wrapped text of 3 lines or more in a block under 160 px / pt wide: a line squeezed into a narrow column beside its controls, one word a line, from the app's `squeezed.txt`. A new one fails the run (with `--baseline`) unless `scripts/ci/trim-allow.txt` allows it (at most 40 are shown here per scenario).

- **en-light**: 0
- **en-dark**: 0
- **zh-light**: 0
- **zh-dark**: 0
- **de-light**: 0
- **de-dark**: 0
- **fr-light**: 0
- **fr-dark**: 0
- **en-light-used**: 0


#### Clipped text (macOS)

Every text clipped without an ellipsis: one that doesn't wrap and is narrower than its text, or one whose frame runs out past the picture's left or right edge (button labels, sidebar rows and stat units included), from the app's `clipped.txt`. A new one fails the run (with `--baseline`) unless `scripts/ci/trim-allow.txt` allows it (at most 40 are shown here per scenario).

- **en-light**: 0
- **en-dark**: 0
- **zh-light**: 0
- **zh-dark**: 0
- **de-light**: 0
- **de-dark**: 0
- **fr-light**: 0
- **fr-dark**: 0
- **en-light-used**: 0


#### Allowances (macOS)

The lines of `scripts/ci/trim-allow.txt` that matched no unexpected `trimmed.txt`, `wordbreaks.txt`, `squeezed.txt` or `clipped.txt` line in any off-screen scenario of this run. The file is shared by both apps: delete a stale line once the other app's summary lists it as stale too.

- stale: `narrow-fr-home.png` `Voix*Nettoyage*` (The month's split under the spend figure in the narrowest stat column (WO-63: ListLine.WrappingBetweenItems wraps it between whole items, "Voix 0,26 $US ·" / "Nettoyage" / "0,15 $US"); it reads whole, and the stat strip keeps four columns at the minimum by design)
- stale: `settings-fr-home.png` `Pour les longues dictées*` (Home's three tips at the settings size in French: the hands-free tip is 3 lines at 146, just under the 160 the tips stack at (RowFit.ColumnsFit counts the card's padding, the audit the text's own width); reads whole)


#### Ink (macOS)

The texts that must be seen, and the share of their place with ink (pixels 60 or more from its median grey; blank under 0.5%). A blank or missing text fails the run (`--ink-gate`).

- **en-light**: `hud-answer-long.png` inked (7.58%), `hud-answer.png` inked (10.05%), `modes-own-en.png` the instruction (“Turn what I said into a reply email…”) inked (15.45%)
- **en-dark**: `hud-answer-long.png` inked (9.74%), `hud-answer.png` inked (12.59%), `modes-own-en.png` the instruction (“Turn what I said into a reply email…”) inked (17.12%)
- **zh-light**: `hud-answer-long.png` inked (7.58%), `hud-answer.png` inked (10.05%)
- **zh-dark**: `hud-answer-long.png` inked (9.74%), `hud-answer.png` inked (12.59%)
- **de-light**: `hud-answer-long.png` inked (7.58%), `hud-answer.png` inked (10.05%)
- **de-dark**: `hud-answer-long.png` inked (9.74%), `hud-answer.png` inked (12.59%)
- **fr-light**: `hud-answer-long.png` inked (7.58%), `hud-answer.png` inked (10.05%)
- **fr-dark**: `hud-answer-long.png` inked (9.74%), `hud-answer.png` inked (12.59%)
- **en-light-used**: `hud-answer-long.png` inked (7.58%), `hud-answer.png` inked (10.05%), `modes-own-en.png` the instruction (“Turn what I said into a reply email…”) inked (15.45%), `modes-custom-mode-context-en.png` the instruction (“Turn what I said into a reply email…”) inked (15.45%), `modes-custom-mode-context-en.png` the Context row's value (“Selected text…”) inked (13.16%), `modes-custom-mode-context-en.png` the Model row's value (“Same as clean-up…”) inked (20.81%), `history-redone-en.png` the first earlier version (“Tell Sam the launch moved to Thursday, and ask whether…”) inked (23.18%)


#### On one line (macOS)

The texts with room for one line, how tall they're drawn and the most one line is; over it the run fails.

- **en-light**: “Fn + ⇧ → English” 14 of 22, “Förmliche E-Mail-Antwort” 16 and 17 of 30
- **en-dark**: “Fn + ⇧ → English” 14 of 22, “Förmliche E-Mail-Antwort” 16 and 17 of 30
- **zh-light**: “Fn + ⇧ → 英⁠语” 14 of 22
- **zh-dark**: “Fn + ⇧ → 英⁠语” 14 of 22
- **de-light**: “Fn + ⇧ → Englisch” 14 of 22
- **de-dark**: “Fn + ⇧ → Englisch” 14 of 22
- **fr-light**: “Fn + ⇧ → anglais” 14 of 22
- **fr-dark**: “Fn + ⇧ → anglais” 14 of 22
- **en-light-used**: “Fn + ⇧ → English” 14 of 22, “Förmliche E-Mail-Antwort” 16 and 17 of 30


#### Prompts (macOS)

What an empty field says, its contrast to the field as drawn: 4.5 to 6.5, or the run fails. The faintest “?” with it: at least 3.

- **en-light**: “Click here, hold Fn and say something” 5.3, “Add or find a word…” 5.3, “Your own rules for clean-up, one per line” 5.3, “For example: product design” 5.3, “For example: Best, Sam” 5.3, “e.g. “Use a more formal tone”” 5.3, “Paste your API key” 5.3, “Search snippets” 5.3, “Search apps” 5.3, “Search providers” 5.3, “Search dictations” 5.3, “Search or type a model ID” 5.2, “Your words will appear here…” 5.3; 89 “?”, the faintest 4.1
- **en-dark**: “Search dictations” 5.9, “For example: Best, Sam” 5.9, “Your own rules for clean-up, one per line” 5.9, “For example: product design” 5.9, “Add or find a word…” 5.9, “e.g. “Use a more formal tone”” 5.9, “Search snippets” 5.9, “Search apps” 5.9, “Search providers” 5.9, “Search or type a model ID” 6.0, “Paste your API key” 5.9, “Your words will appear here…” 5.9; 95 “?”, the faintest 4.2
- **zh-light**: “点这里，按住 Fn 说一句话” 5.3, “你自己的整理规则，每行一条” 5.3, “例如：祝好，小林” 5.3, “添加或查找词…” 5.3, “例如：产品设计” 5.3, “例如：「语气正式一些」” 5.3, “粘贴 API Key” 5.3, “搜索听写内容” 5.3; 68 “?”, the faintest 4.1
- **zh-dark**: “搜索听写内容” 5.9, “添加或查找词…” 5.9, “例如：产品设计” 5.9, “你自己的整理规则，每行一条” 5.9, “例如：祝好，小林” 5.9, “例如：「语气正式一些」” 5.9, “粘贴 API Key” 5.9, “你说的话会出现在这里…” 5.9; 74 “?”, the faintest 4.2
- **de-light**: “Hier klicken, Fn gedrückt halten und etwas sagen” 5.3, “Zum Beispiel: Produktdesign” 5.3, “Deine eigenen Regeln für die Bereinigung, eine pro Zeile” 5.3, “Wort hinzufügen oder suchen…” 5.3, “Zum Beispiel: Viele Grüße, Jana” 5.3, “z. B. „Einen förmlicheren Ton verwenden“” 5.3, “API-Schlüssel einfügen” 5.3, “Diktate durchsuchen” 5.3; 73 “?”, the faintest 4.1
- **de-dark**: “Diktate durchsuchen” 5.9, “Zum Beispiel: Produktdesign” 5.9, “Wort hinzufügen oder suchen…” 5.9, “Deine eigenen Regeln für die Bereinigung, eine pro Zeile” 5.9, “Zum Beispiel: Viele Grüße, Jana” 5.9, “z. B. „Einen förmlicheren Ton verwenden“” 5.9, “API-Schlüssel einfügen” 5.9, “Deine Worte erscheinen hier…” 5.9; 79 “?”, the faintest 4.2
- **fr-light**: “Cliquez ici, maintenez Fn et dites quelque chose” 5.3, “Vos propres règles de nettoyage, une par ligne” 5.3, “Par exemple : Cordialement, Camille” 5.3, “Par exemple : design de produits” 5.3, “Ajouter ou chercher un mot…” 5.3, “p. ex. « Adopte un ton plus formel »” 5.3, “Collez votre clé API” 5.3, “Rechercher des dictées” 5.3; 68 “?”, the faintest 4.1
- **fr-dark**: “Rechercher des dictées” 5.9, “Par exemple : design de produits” 5.9, “Ajouter ou chercher un mot…” 5.9, “Vos propres règles de nettoyage, une par ligne” 5.9, “Par exemple : Cordialement, Camille” 5.9, “p. ex. « Adopte un ton plus formel »” 5.9, “Collez votre clé API” 5.9, “Vos mots apparaîtront ici…” 5.9; 74 “?”, the faintest 4.2
- **en-light-used**: “Search dictations” 5.3, “Add or find a word…” 5.3, “For example: product design” 5.3, “Your own rules for clean-up, one per line” 5.3, “For example: Best, Sam” 5.3, “e.g. “Use a more formal tone”” 5.3, “Search snippets” 5.3, “Search apps” 5.3, “Search providers” 5.3, “Search or type a model ID” 5.2, “Paste your API key” 5.3, “Your words will appear here…” 5.3; 142 “?”, the faintest 4.1


#### Sidebar flicker burst (report only)

The settings window opened from the real menu-bar panel (twice: made, then reopened), the sidebar captured about every 16 ms from 0.25 s before the click to 1.5 s after it; times are from the click. A swing is a frame whose mean per-pixel luminance difference from the one before is at least 4 (or whose mean moved 3); a reversal is a swing back within a few frames. `-legacy` is 2.14.1's behaviour, for comparison. Frames, `frames.csv`, `states.csv`, `analysis.csv` and `burst.log` are in `<run>/flicker/`.

**en-dark-flicker**
- mode: WO-36
- strip: `flicker-en-dark-flicker.png`
- open 1: 26 frames at about 24 fps, mean luminance 26–26; 0 swings, 0 reversals: **steady**
  - swings: none
  - states: -225 ms start: active=1, visible=0, key=0, first_responder=, highlight=, table_style=, resets=0, panel=1; +42 ms active 1→0, panel 1→0; +402 ms active 0→1, visible 0→1, key 0→1, first_responder →SwiftUIOutlineListView, highlight →-1, table_style →3, resets 0→1
- open 2: 23 frames at about 19 fps, mean luminance 26–26; 0 swings, 0 reversals: **steady**
  - swings: none
  - states: -230 ms start: active=1, visible=0, key=0, first_responder=SwiftUIOutlineListView, highlight=-1, table_style=3, resets=1, panel=1; +231 ms visible 0→1, key 0→1, panel 1→0

**en-dark-flicker-legacy**
- mode: legacy (2.14.1's probe and order)
- strip: `flicker-en-dark-flicker-legacy.png`
- open 1: 22 frames at about 30 fps, mean luminance 25–27; 0 swings, 0 reversals: **steady**
  - swings: none
  - states: -238 ms start: active=1, visible=0, key=0, first_responder=, highlight=, table_style=, resets=0, panel=1; +35 ms active 1→0, panel 1→0; +767 ms active 0→1, visible 0→1, key 0→1, first_responder →SwiftUIOutlineListView, highlight →-1, table_style →3, resets 0→1
- open 2: 37 frames at about 32 fps, mean luminance 27–27; 0 swings, 0 reversals: **steady**
  - swings: none
  - states: -227 ms start: active=1, visible=0, key=0, first_responder=SwiftUIOutlineListView, highlight=-1, table_style=3, resets=1, panel=1; +278 ms visible 0→1, key 0→1, panel 1→0

**en-light-flicker**
- mode: WO-36
- strip: `flicker-en-light-flicker.png`
- open 1: 28 frames at about 28 fps, mean luminance 234–234; 0 swings, 0 reversals: **steady**
  - swings: none
  - states: -217 ms start: active=1, visible=0, key=0, first_responder=, highlight=, table_style=, resets=0, panel=1; +53 ms active 1→0, panel 1→0; +474 ms active 0→1, visible 0→1, key 0→1, first_responder →SwiftUIOutlineListView, highlight →-1, table_style →3, resets 0→1
- open 2: 33 frames at about 28 fps, mean luminance 234–234; 0 swings, 0 reversals: **steady**
  - swings: none
  - states: -234 ms start: active=1, visible=0, key=0, first_responder=SwiftUIOutlineListView, highlight=-1, table_style=3, resets=1, panel=1; +236 ms visible 0→1, key 0→1, panel 1→0

