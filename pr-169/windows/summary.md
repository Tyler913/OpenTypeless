### Native UI rendering smoke test

Quick, as for a pull request: en-light, zh-dark, de-light (main draws the rest); 3 scenarios, 76–92 images each: every Settings page at the one-column size, at the size the app opens at (1180 × 760, `default-*`), at the minimum (`narrow-*`) and wide (`wide-*`, on Windows at least 1400 px at 1x), each captured after resizing one window, with every fold closed as a user first sees it (as `layout.txt` measures the columns), and the sidebar checked to fit over its foot (`sidebar.txt`); the pages are Home, History, Modes, Words, You, Apps, General, Recording & text and AI providers; AI providers with clean-up on a provider that has no key, the pipeline's warning beside a step that is set up (`warning-*`); in English and German the long pages scrolled to their end too, their folds open (`bottom-*`), each checked to differ from its first screen; finding a setting, the search with its results (`search-*`) and Recording & text landed on Microphone › Input device in the middle of the page (`landed-*`, checked to differ from its first screen and its end); in German and French General's links at the minimum size, the fold open and its header at the top (`links-*`), checked the same way against the page's `narrow-*` picture; in English Words, Apps and AI providers wide with far more in their lists than anyone starts with (`crowded-*`), so every list is seen bounded; in en-light-used History wide on a dictation of about 3,000 characters that clean-up rewrote, its first screen, its comparison at the end and the comparison after Next (`history-long-*`), and in German at the minimum, its summary at the top (`narrow-de-history-long`), then a three-turn Ask conversation and the Questions chip on (`history-conversation`, `history-filter-questions`). This does not test clicks or compare visual baselines. A contact sheet per scenario (`contact-<scenario>.png`) is at the root of the snapshots artifact.

All 249 images decoded and contained visible content.


#### Time per picture

From the picture before it, the slowest 3 of each scenario; report only here. The first one's has the app's launch in it and never fails. All of them are in each scenario's `picture-times.txt`.

- **en-light**: 92 in 93 s; `shortcut-ask-set-en.png` 2.6 s, `general-sync-kept-en.png` 2.5 s, `words-snippets-en.png` 2.0 s
- **zh-dark**: 76 in 75 s; `general-sync-kept-zh.png` 2.4 s, `words-snippets-zh.png` 2.0 s, `modes-own-zh.png` 1.7 s
- **de-light**: 81 in 77 s; `general-sync-kept-de.png` 2.4 s, `words-snippets-de.png` 2.0 s, `modes-own-de.png` 1.7 s


#### New cut lines (WO-91)

Each off-screen scenario's unexpected `trimmed.txt` lines and its `wordbreaks.txt` lines, against the previous run's: compared with ci-screenshots/pr-160/windows (commit bacf6bb49523c586dbdff15a2a22f83327c3a1c2, run 53283692945), claude/night-random, main had none: 12 files; a new one fails the run unless `scripts/ci/trim-allow.txt` allows it. Every `squeezed.txt` and `clipped.txt` line fails unless `trim-allow.txt` allows it, whether the baseline has it or not (WO-127).

- none


#### Trimmed text (Windows, report only)

Every `TextBlock` whose text is cut off with "…" (`IsTextTrimmed`) in each picture, from the app's `trimmed.txt` (the whole list is in each scenario's folder of the snapshots artifact; at most 40 unexpected and 3 expected ones are shown here per scenario). Expected: the texts tagged `expected`, dictation previews, which are meant to be cut. The wide window's real size is from `window-sizes.txt`.

- **en-light**: 0 trimmed, 23 expected — wide-en-home: asked 1600 × 1000 DIP; window 1600 × 1000 px, client 1584 × 992 px
  - Trimmed (unexpected): 0
  - Trimmed (expected: dictation previews): 23
    - `modes-own-en.png`: Turn what I said into a reply email: a greeting, short paragraphs and a sign-off. · Keep my points in their order, in a friendly, professional tone. Don't add facts I didn't say, and keep every name, date and number exactly as I said them. · If I mention an attachment, say it's attached. If I ask a question, put it in its own paragraph near the end. · Sign off with “Best,” and my first name.
    - `modes-own-en.png`: Transforme ce que j’ai dit en notes de réunion : résumé, décisions, puis actions (qui, quoi, quand).
    - `modes-own-en.png`: Förmliche E-Mail-Antwort
    - … and 20 more in `en-light/trimmed.txt`
- **zh-dark**: 0 trimmed, 58 expected — wide-zh-home: asked 1600 × 1000 DIP; window 1600 × 1000 px, client 1584 × 992 px
  - Trimmed (unexpected): 0
  - Trimmed (expected: dictation previews): 58
    - `default-zh-home.png`: Weekly sync notes. The onboarding flow is done, the billing migration is on track, and the search rewrite needs one more week.
    - `settings-zh-home.png`: 我想在设置页加一个 toggle，用户可以在 light mode 和 dark mode 之间切换，默认跟随 system。
    - `settings-zh-home.png`: A few things for the release: Update the changelog · Tag the build · Post the notes in the channel
    - … and 55 more in `zh-dark/trimmed.txt`
- **de-light**: 0 trimmed, 7 expected — wide-de-home: asked 1600 × 1000 DIP; window 1600 × 1000 px, client 1584 × 992 px
  - Trimmed (unexpected): 0
  - Trimmed (expected: dictation previews): 7
    - `modes-own-de.png`: Turn what I said into a reply email: a greeting, short paragraphs and a sign-off. · Keep my points in their order, in a friendly, professional tone. Don't add facts I didn't say, and keep every name, date and number exactly as I said them. · If I mention an attachment, say it's attached. If I ask a question, put it in its own paragraph near the end. · Sign off with “Best,” and my first name.
    - `modes-own-de.png`: Transforme ce que j’ai dit en notes de réunion : résumé, décisions, puis actions (qui, quoi, quand).
    - `modes-own-de.png`: Förmliche E-Mail-Antwort
    - … and 4 more in `de-light/trimmed.txt`


#### Broken inside a word (Windows, report only)

Every wrapped `TextBlock` with a word wider than the block itself, so a line broke inside the word ("Sen / d / key"), measured in the block's font, from the app's `wordbreaks.txt` (at most 40 are shown here per scenario).

- **en-light**: 0 broken
- **zh-dark**: 0 broken
- **de-light**: 0 broken


#### Squeezed text (Windows)

Every wrapped text of 3 lines or more in a block under 160 px / pt wide: a line squeezed into a narrow column beside its controls, one word a line, from the app's `squeezed.txt`. A new one fails the run (with `--baseline`) unless `scripts/ci/trim-allow.txt` allows it (at most 40 are shown here per scenario).

- **en-light**: 0
- **zh-dark**: 0
- **de-light**: 0


#### Clipped text (Windows)

Every text clipped without an ellipsis: one that doesn't wrap and is narrower than its text, or one whose frame runs out past the picture's left or right edge (button labels, sidebar rows and stat units included), from the app's `clipped.txt`. A new one fails the run (with `--baseline`) unless `scripts/ci/trim-allow.txt` allows it (at most 40 are shown here per scenario).

- **en-light**: 0
- **zh-dark**: 0
- **de-light**: 0


#### Ink (Windows)

The texts that must be seen, and the share of their place with ink (pixels 60 or more from its median grey; blank under 0.5%). A blank or missing text fails the run (`--ink-gate`).

- **en-light**: `hud-answer-long.png` inked (7.85%), `hud-answer.png` inked (10.62%), `modes-own-en.png` the instruction (“Turn what I said into a reply email…”) inked (14.97%)
- **zh-dark**: `hud-answer-long.png` inked (9.88%), `hud-answer.png` inked (12.96%)
- **de-light**: `hud-answer-long.png` inked (7.85%), `hud-answer.png` inked (10.62%)


#### On one line (Windows)

The texts with room for one line, how tall they're drawn and the most one line is; over it the run fails.

- **en-light**: “→ English” 16 of 22, “Förmliche E-Mail-Antwort” 19 of 30
- **zh-dark**: “→ 英⁠语” 15 of 22
- **de-light**: “→ Englisch” 16 of 22
