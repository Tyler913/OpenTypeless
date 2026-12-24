### Native UI rendering smoke test

English + Chinese + German + French × light + dark, and en-light-used (English, light, with the sample data the dark ones have); 9 scenarios, 73–115 images each: every Settings page at the one-column size, at the size the app opens at (1180 × 760, `default-*`), at the minimum (`narrow-*`) and wide (`wide-*`, on Windows at least 1400 px at 1x), each captured after resizing one window, with every fold closed as a user first sees it (as `layout.txt` measures the columns), and the sidebar checked to fit over its status chip (`sidebar.txt`); the pages are Home, History, Keys & modes, Recording & text, Words, Style, Apps, AI providers and General; AI providers with clean-up on a provider that has no key, the pipeline's warning beside a step that is set up (`warning-*`); in English and German the long pages scrolled to their end too, their folds open (`bottom-*`), each checked to differ from its first screen; finding a setting, the search with its results (`search-*`) and Recording & text landed on Microphone › Input device in the middle of the page (`landed-*`, checked to differ from its first screen and its end); in German and French General's links at the minimum size, the fold open and its header at the top (`links-*`), checked the same way against the page's `narrow-*` picture; in English Words, Apps and AI providers wide with far more in their lists than anyone starts with (`crowded-*`), so every list is seen bounded; in en-light-used History wide on a dictation of about 3,000 characters that clean-up rewrote, its first screen, its comparison at the end and the comparison after Next (`history-long-*`), and in German at the minimum, its summary at the top (`narrow-de-history-long`), then a three-turn Ask conversation and the Questions chip on (`history-conversation`, `history-filter-questions`). This does not test clicks or compare visual baselines. A contact sheet per scenario (`contact-<scenario>.png`) is at the root of the snapshots artifact.

All 745 images decoded and contained visible content.


#### Time per picture

From the picture before it, the slowest 3 of each scenario; report only here. The first one's has the app's launch in it and never fails. All of them are in each scenario's `picture-times.txt`.

- **en-light**: 89 in 97 s; `keys-mode-try-en.png` 3.9 s, `general-sync-kept-en.png` 3.0 s, `shortcut-ask-set-en.png` 2.9 s
- **en-dark**: 89 in 98 s; `keys-mode-try-en.png` 3.1 s, `shortcut-ask-set-en.png` 2.8 s, `general-sync-kept-en.png` 2.8 s
- **zh-light**: 73 in 74 s; `general-sync-kept-zh.png` 2.8 s, `words-snippets-zh.png` 2.2 s, `narrow-zh-keys-custom-modes.png` 2.0 s
- **zh-dark**: 73 in 75 s; `general-sync-kept-zh.png` 2.5 s, `words-snippets-zh.png` 2.3 s, `history-question-zh.png` 2.0 s
- **de-light**: 79 in 78 s; `general-sync-kept-de.png` 2.7 s, `narrow-de-keys-mode-try.png` 2.1 s, `words-snippets-de.png` 2.0 s
- **de-dark**: 79 in 79 s; `general-sync-kept-de.png` 3.0 s, `words-snippets-de.png` 2.3 s, `narrow-de-keys-custom-modes.png` 2.1 s
- **fr-light**: 74 in 73 s; `general-sync-kept-fr.png` 2.7 s, `words-snippets-fr.png` 2.0 s, `narrow-fr-keys-custom-modes.png` 1.9 s
- **fr-dark**: 74 in 75 s; `general-sync-kept-fr.png` 2.8 s, `words-snippets-fr.png` 2.1 s, `narrow-fr-keys-custom-modes.png` 1.9 s
- **en-light-used**: 115 in 152 s; `keys-mode-try-en.png` 4.2 s, `keys-mode-examples-en.png` 3.6 s, `general-sync-kept-en.png` 3.2 s


#### New cut lines (WO-91)

Each off-screen scenario's unexpected `trimmed.txt` lines and its `wordbreaks.txt` lines, against the previous run's: compared with ci-screenshots/main/windows (commit dbcb8add746737821ba9941b1027188f33f75cc4, run 51442167935): 36 files; a new one fails the run unless `scripts/ci/trim-allow.txt` allows it. Every `squeezed.txt` and `clipped.txt` line fails unless `trim-allow.txt` allows it, whether the baseline has it or not (WO-127).

- none


#### Trimmed text (Windows, report only)

Every `TextBlock` whose text is cut off with "…" (`IsTextTrimmed`) in each picture, from the app's `trimmed.txt` (the whole list is in each scenario's folder of the snapshots artifact; at most 40 unexpected and 3 expected ones are shown here per scenario). Expected: the texts tagged `expected`, dictation previews, which are meant to be cut. The wide window's real size is from `window-sizes.txt`.

- **en-light**: 0 trimmed, 1 expected — wide-en-home: asked 1600 × 1000 DIP; window 1600 × 1000 px, client 1584 × 992 px
  - Trimmed (unexpected): 0
  - Trimmed (expected: dictation previews): 1
    - `scratchpad-search-en.png`: Would move the launch to spring.
- **en-dark**: 0 trimmed, 40 expected — wide-en-home: asked 1600 × 1000 DIP; window 1600 × 1000 px, client 1584 × 992 px
  - Trimmed (unexpected): 0
  - Trimmed (expected: dictation previews): 40
    - `default-en-home.png`: Weekly sync notes. The onboarding flow is done, the billing migration is on track, and the search rewrite needs one more week.
    - `settings-en-home.png`: 我想在设置页加一个 toggle，用户可以在 light mode 和 dark mode 之间切换，默认跟随 system。
    - `settings-en-home.png`: A few things for the release: Update the changelog · Tag the build · Post the notes in the channel
    - … and 37 more in `en-dark/trimmed.txt`
- **zh-light**: 0 trimmed, 1 expected — wide-zh-home: asked 1600 × 1000 DIP; window 1600 × 1000 px, client 1584 × 992 px
  - Trimmed (unexpected): 0
  - Trimmed (expected: dictation previews): 1
    - `scratchpad-zh.png`: Send the weekly update to the team and mention the new launch date.
- **zh-dark**: 0 trimmed, 37 expected — wide-zh-home: asked 1600 × 1000 DIP; window 1600 × 1000 px, client 1584 × 992 px
  - Trimmed (unexpected): 0
  - Trimmed (expected: dictation previews): 37
    - `default-zh-home.png`: Weekly sync notes. The onboarding flow is done, the billing migration is on track, and the search rewrite needs one more week.
    - `settings-zh-home.png`: 我想在设置页加一个 toggle，用户可以在 light mode 和 dark mode 之间切换，默认跟随 system。
    - `settings-zh-home.png`: A few things for the release: Update the changelog · Tag the build · Post the notes in the channel
    - … and 34 more in `zh-dark/trimmed.txt`
- **de-light**: 0 trimmed, 0 expected — wide-de-home: asked 1600 × 1000 DIP; window 1600 × 1000 px, client 1584 × 992 px
  - Trimmed (unexpected): 0
  - Trimmed (expected: dictation previews): 0
- **de-dark**: 0 trimmed, 36 expected — wide-de-home: asked 1600 × 1000 DIP; window 1600 × 1000 px, client 1584 × 992 px
  - Trimmed (unexpected): 0
  - Trimmed (expected: dictation previews): 36
    - `default-de-home.png`: Weekly sync notes. The onboarding flow is done, the billing migration is on track, and the search rewrite needs one more week.
    - `settings-de-home.png`: 我想在设置页加一个 toggle，用户可以在 light mode 和 dark mode 之间切换，默认跟随 system。
    - `settings-de-home.png`: A few things for the release: Update the changelog · Tag the build · Post the notes in the channel
    - … and 33 more in `de-dark/trimmed.txt`
- **fr-light**: 0 trimmed, 0 expected — wide-fr-home: asked 1600 × 1000 DIP; window 1600 × 1000 px, client 1584 × 992 px
  - Trimmed (unexpected): 0
  - Trimmed (expected: dictation previews): 0
- **fr-dark**: 0 trimmed, 36 expected — wide-fr-home: asked 1600 × 1000 DIP; window 1600 × 1000 px, client 1584 × 992 px
  - Trimmed (unexpected): 0
  - Trimmed (expected: dictation previews): 36
    - `default-fr-home.png`: Weekly sync notes. The onboarding flow is done, the billing migration is on track, and the search rewrite needs one more week.
    - `settings-fr-home.png`: 我想在设置页加一个 toggle，用户可以在 light mode 和 dark mode 之间切换，默认跟随 system。
    - `settings-fr-home.png`: A few things for the release: Update the changelog · Tag the build · Post the notes in the channel
    - … and 33 more in `fr-dark/trimmed.txt`
- **en-light-used**: 0 trimmed, 73 expected — wide-en-home: asked 1600 × 1000 DIP; window 1600 × 1000 px, client 1584 × 992 px
  - Trimmed (unexpected): 0
  - Trimmed (expected: dictation previews): 73
    - `default-en-home.png`: Weekly sync notes. The onboarding flow is done, the billing migration is on track, and the search rewrite needs one more week.
    - `settings-en-home.png`: 我想在设置页加一个 toggle，用户可以在 light mode 和 dark mode 之间切换，默认跟随 system。
    - `settings-en-home.png`: A few things for the release: Update the changelog · Tag the build · Post the notes in the channel
    - … and 70 more in `en-light-used/trimmed.txt`


#### Broken inside a word (Windows, report only)

Every wrapped `TextBlock` with a word wider than the block itself, so a line broke inside the word ("Sen / d / key"), measured in the block's font, from the app's `wordbreaks.txt` (at most 40 are shown here per scenario).

- **en-light**: 0 broken
- **en-dark**: 0 broken
- **zh-light**: 0 broken
- **zh-dark**: 0 broken
- **de-light**: 0 broken
- **de-dark**: 0 broken
- **fr-light**: 0 broken
- **fr-dark**: 0 broken
- **en-light-used**: 0 broken


#### Squeezed text (Windows)

Every wrapped text of 3 lines or more in a block under 160 px / pt wide: a line squeezed into a narrow column beside its controls, one word a line, from the app's `squeezed.txt`. A new one fails the run (with `--baseline`) unless `scripts/ci/trim-allow.txt` allows it (at most 40 are shown here per scenario).

- **en-light**: 0
- **en-dark**: 0
- **zh-light**: 0
- **zh-dark**: 0
- **de-light**: 0
- **de-dark**: 0
- **fr-light**: 1
  - `settings-fr-home.png`: Pour les longues dictées — appuyez à nouveau pour terminer (3 · 146)
- **fr-dark**: 1
  - `narrow-fr-home.png`: Voix 0,23 $US · Nettoyage 0,14 $US (3 · 79)
- **en-light-used**: 0


#### Clipped text (Windows)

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


#### Allowances (Windows)

The lines of `scripts/ci/trim-allow.txt` that matched no unexpected `trimmed.txt`, `wordbreaks.txt`, `squeezed.txt` or `clipped.txt` line in any off-screen scenario of this run. The file is shared by both apps: delete a stale line once the other app's summary lists it as stale too.

- none stale


#### Ink (Windows)

The texts that must be seen, and the share of their place with ink (pixels 60 or more from its median grey; blank under 0.5%). A blank or missing text fails the run (`--ink-gate`).

- **en-light**: `hud-answer-long.png` inked (7.85%), `hud-answer.png` inked (10.62%), `keys-custom-mode-edit-en.png` the instruction (“Turn what I said into a reply email…”) inked (12.09%)
- **en-dark**: `hud-answer-long.png` inked (9.66%), `hud-answer.png` inked (13.00%), `keys-custom-mode-edit-en.png` the instruction (“Turn what I said into a reply email…”) inked (14.82%)
- **zh-light**: `hud-answer-long.png` inked (8.05%), `hud-answer.png` inked (10.58%)
- **zh-dark**: `hud-answer-long.png` inked (9.88%), `hud-answer.png` inked (12.96%)
- **de-light**: `hud-answer-long.png` inked (7.85%), `hud-answer.png` inked (10.62%)
- **de-dark**: `hud-answer-long.png` inked (9.66%), `hud-answer.png` inked (13.00%)
- **fr-light**: `hud-answer-long.png` inked (7.85%), `hud-answer.png` inked (10.62%)
- **fr-dark**: `hud-answer-long.png` inked (9.66%), `hud-answer.png` inked (13.00%)
- **en-light-used**: `hud-answer-long.png` inked (7.85%), `hud-answer.png` inked (10.62%), `keys-custom-mode-edit-en.png` the instruction (“Turn what I said into a reply email…”) inked (12.09%), `keys-custom-mode-context-en.png` the instruction (“Turn what I said into a reply email…”) inked (12.09%), `keys-custom-mode-context-en.png` the Context row's value (“Selected text…”) inked (18.05%), `keys-custom-mode-context-en.png` the Model row's value (“Same as clean-up…”) inked (15.93%), `history-redone-en.png` the first earlier version (“Tell Sam the launch moved to Thursday, and ask whether…”) inked (15.94%)


#### On one line (Windows)

The texts with room for one line, how tall they're drawn and the most one line is; over it the run fails.

- **en-light**: “+ Shift → English” 16 of 22, “Förmliche E-Mail-Antwort” 19 of 30
- **en-dark**: “+ Shift → English” 16 of 22, “Förmliche E-Mail-Antwort” 19 of 30
- **zh-light**: “+ Shift → 英⁠语” 15 of 22
- **zh-dark**: “+ Shift → 英⁠语” 15 of 22
- **de-light**: “+ Shift → Englisch” 16 of 22
- **de-dark**: “+ Shift → Englisch” 16 of 22
- **fr-light**: “+ Shift → anglais” 16 of 22
- **fr-dark**: “+ Shift → anglais” 16 of 22
- **en-light-used**: “+ Shift → English” 16 of 22, “Förmliche E-Mail-Antwort” 19 of 30
