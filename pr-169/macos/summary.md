### Native UI rendering smoke test

Quick, as for a pull request: en-light, zh-dark, de-light (main draws the rest); 3 scenarios, 76–92 images each: every Settings page at the one-column size, at the size the app opens at (1180 × 760, `default-*`), at the minimum (`narrow-*`) and wide (`wide-*`, on Windows at least 1400 px at 1x), each captured after resizing one window, with every fold closed as a user first sees it (as `layout.txt` measures the columns), and the sidebar checked to fit over its foot (`sidebar.txt`); the pages are Home, History, Modes, Words, You, Apps, General, Recording & text and AI providers; AI providers with clean-up on a provider that has no key, the pipeline's warning beside a step that is set up (`warning-*`); in English and German the long pages scrolled to their end too, their folds open (`bottom-*`), each checked to differ from its first screen; finding a setting, the search with its results (`search-*`) and Recording & text landed on Microphone › Input device in the middle of the page (`landed-*`, checked to differ from its first screen and its end); in German and French General's links at the minimum size, the fold open and its header at the top (`links-*`), checked the same way against the page's `narrow-*` picture; in English Words, Apps and AI providers wide with far more in their lists than anyone starts with (`crowded-*`), so every list is seen bounded; in en-light-used History wide on a dictation of about 3,000 characters that clean-up rewrote, its first screen, its comparison at the end and the comparison after Next (`history-long-*`), and in German at the minimum, its summary at the top (`narrow-de-history-long`), then a three-turn Ask conversation and the Questions chip on (`history-conversation`, `history-filter-questions`). This does not test clicks or compare visual baselines. A contact sheet per scenario (`contact-<scenario>.png`) is at the root of the snapshots artifact.

All 249 images decoded and contained visible content.


#### Time per picture

From the picture before it, the slowest 3 of each scenario; one of more than 15 s fails an off-screen scenario. The first one's has the app's launch in it and never fails. All of them are in each scenario's `picture-times.txt`.

- **en-light**: 92 in 76 s; `scratchpad-en.png` 2.6 s, `scratchpad-search-en.png` 2.5 s, `scratchpad-empty-en.png` 2.3 s
- **zh-dark**: 76 in 53 s; `scratchpad-zh.png` 2.4 s, `modes-own-zh.png` 2.3 s, `words-snippets-zh.png` 1.9 s
- **de-light**: 81 in 59 s; `scratchpad-de.png` 2.4 s, `modes-own-de.png` 2.3 s, `words-snippets-de.png` 2.0 s


#### New cut lines (WO-91)

Each off-screen scenario's unexpected `trimmed.txt` lines and its `wordbreaks.txt` lines, against the previous run's: compared with ci-screenshots/pr-161/macos (commit 90fcb7fb54202bc522a977fe0e324bae41b18a50, run 53286953683), claude/night-random, main had none: 12 files; a new one fails the run unless `scripts/ci/trim-allow.txt` allows it. Every `squeezed.txt` and `clipped.txt` line fails unless `trim-allow.txt` allows it, whether the baseline has it or not (WO-127).

- none


#### Trimmed text (macOS, report only)

Every probed `Text` (`FitProbe.swift`: settings rows, the panel's modes, Home's mode tiles, their Recent rows, the Apps rows, the Models details, History's rows, the Scratchpad's notes, the HUD's notices) that needs more height than its frame at its width, so it is cut off, in each off-screen picture, from the app's `trimmed.txt` (the whole list is in each scenario's folder of the snapshots artifact; at most 40 unexpected and 3 expected ones are shown here per scenario). Expected: the texts tagged `expected`, dictation previews, which are meant to be cut.

- **en-light**: 0 trimmed, 27 expected
  - Trimmed (unexpected): 0
  - Trimmed (expected: dictation previews): 27
    - `narrow-en-settings-ai.png`: Speech to text · OpenRouter
    - `modes-own-en.png`: Turn what I said into a reply email: a greeting, short paragraphs and a sign-off. · Keep my points in their order, in a friendly, professional tone. Don't add facts I didn't say, and keep every name, date and number exactly as I said them. · If I mention an attachment, say it's attached. If I ask a question, put it in its own paragraph near the end. · Sign off with “Best,” and my first name.
    - `modes-own-en.png`: Transforme ce que j’ai dit en notes de réunion : résumé, décisions, puis actions (qui, quoi, quand).
    - … and 24 more in `en-light/trimmed.txt`
- **zh-dark**: 0 trimmed, 58 expected
  - Trimmed (unexpected): 0
  - Trimmed (expected: dictation previews): 58
    - `default-zh-home.png`: Weekly sync notes. The onboarding flow is done, the billing migration is on track, and the search rewrite needs one more week.
    - `settings-zh-home.png`: 我想在设置页加一个 toggle，用户可以在 light mode 和 dark mode 之间切换，默认跟随 system。
    - `settings-zh-home.png`: A few things for the release: Update the changelog · Tag the build · Post the notes in the channel
    - … and 55 more in `zh-dark/trimmed.txt`
- **de-light**: 0 trimmed, 10 expected
  - Trimmed (unexpected): 0
  - Trimmed (expected: dictation previews): 10
    - `narrow-de-settings-ai.png`: Spracherkennung · OpenRouter
    - `narrow-de-settings-ai.png`: Bereinigung · OpenRouter
    - `modes-own-de.png`: Turn what I said into a reply email: a greeting, short paragraphs and a sign-off. · Keep my points in their order, in a friendly, professional tone. Don't add facts I didn't say, and keep every name, date and number exactly as I said them. · If I mention an attachment, say it's attached. If I ask a question, put it in its own paragraph near the end. · Sign off with “Best,” and my first name.
    - … and 7 more in `de-light/trimmed.txt`


#### Broken inside a word (macOS, report only)

Every probed `Text` (`FitProbe.swift`) whose widest word is wider than its frame, so a line broke inside the word, measured by SwiftUI in the text's style, from the app's `wordbreaks.txt` (at most 40 are shown here per scenario).

- **en-light**: 0 broken
- **zh-dark**: 0 broken
- **de-light**: 0 broken


#### Squeezed text (macOS)

Every wrapped text of 3 lines or more in a block under 160 px / pt wide: a line squeezed into a narrow column beside its controls, one word a line, from the app's `squeezed.txt`. A new one fails the run (with `--baseline`) unless `scripts/ci/trim-allow.txt` allows it (at most 40 are shown here per scenario).

- **en-light**: 0
- **zh-dark**: 0
- **de-light**: 0


#### Clipped text (macOS)

Every text clipped without an ellipsis: one that doesn't wrap and is narrower than its text, or one whose frame runs out past the picture's left or right edge (button labels, sidebar rows and stat units included), from the app's `clipped.txt`. A new one fails the run (with `--baseline`) unless `scripts/ci/trim-allow.txt` allows it (at most 40 are shown here per scenario).

- **en-light**: 0
- **zh-dark**: 0
- **de-light**: 0


#### Ink (macOS)

The texts that must be seen, and the share of their place with ink (pixels 60 or more from its median grey; blank under 0.5%). A blank or missing text fails the run (`--ink-gate`).

- **en-light**: `hud-answer-long.png` inked (7.58%), `hud-answer.png` inked (10.05%), `modes-own-en.png` the instruction (“Turn what I said into a reply email…”) inked (15.55%)
- **zh-dark**: `hud-answer-long.png` inked (9.74%), `hud-answer.png` inked (12.59%)
- **de-light**: `hud-answer-long.png` inked (7.58%), `hud-answer.png` inked (10.05%)


#### On one line (macOS)

The texts with room for one line, how tall they're drawn and the most one line is; over it the run fails.

- **en-light**: “→ English” 14 of 22, “Förmliche E-Mail-Antwort” 16 and 17 of 30
- **zh-dark**: “→ 英⁠语” 14 of 22
- **de-light**: “→ Englisch” 14 of 22


#### Prompts (macOS)

What an empty field says, its contrast to the field as drawn: 4.5 to 6.5, or the run fails. The faintest “?” with it: at least 3.

- **en-light**: “Click here and try it” 6.1, “For example: product design” 6.1, “Add or find a word…” 6.1, “For example: Best, Sam” 6.1, “Your own rules for clean-up, one per line” 6.1, “e.g. “Use a more formal tone”” 6.1, “Paste your API key” 6.1, “Search snippets” 5.4, “Search apps” 5.4, “Search providers” 5.4, “Search dictations” 5.0, “Search or type a model ID” 5.8, “Your words will appear here…” 6.1; 84 “?”, the faintest 4.1
- **zh-dark**: “搜索听写内容” 5.6, “例如：产品设计” 6.3, “例如：祝好，小林” 6.3, “添加或查找词…” 6.3, “你自己的整理规则，每行一条” 6.3, “例如：「语气正式一些」” 6.3, “粘贴 API Key” 6.3, “你说的话会出现在这里…” 6.3; 74 “?”, the faintest 5.2
- **de-light**: “Klick hier und probier es aus” 6.1, “Wort hinzufügen oder suchen…” 6.1, “Deine eigenen Regeln für die Bereinigung, eine pro Zeile” 6.1, “Zum Beispiel: Viele Grüße, Jana” 6.1, “Zum Beispiel: Produktdesign” 6.1, “z. B. „Einen förmlicheren Ton verwenden“” 6.1, “API-Schlüssel einfügen” 6.1, “Diktate durchsuchen” 5.0; 69 “?”, the faintest 4.1
