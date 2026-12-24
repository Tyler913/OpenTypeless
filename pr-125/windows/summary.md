### Native UI rendering smoke test

English + Chinese + German + French × light + dark, and en-light-used (English, light, with the sample data the dark ones have); 9 scenarios, 71–108 images each: every Settings page at the one-column size, at the size the app opens at (1180 × 760, `default-*`), at the minimum (`narrow-*`) and wide (`wide-*`, on Windows at least 1400 px at 1x), each captured after resizing one window, with every fold closed as a user first sees it (as `layout.txt` measures the columns), and the sidebar checked to fit over its status chip (`sidebar.txt`); the pages are Home, History, Keys & modes, Recording & text, Words, Style, Apps, AI providers and General; AI providers with clean-up on a provider that has no key, the pipeline's warning beside a step that is set up (`warning-*`); in English and German the long pages scrolled to their end too, their folds open (`bottom-*`), each checked to differ from its first screen; finding a setting, the search with its results (`search-*`) and Recording & text landed on Microphone › Input device in the middle of the page (`landed-*`, checked to differ from its first screen and its end); in German and French General's links at the minimum size, the fold open and its header at the top (`links-*`), checked the same way against the page's `narrow-*` picture; in English Words, Apps and AI providers wide with far more in their lists than anyone starts with (`crowded-*`), so every list is seen bounded; in en-light-used History wide on a dictation of about 3,000 characters that clean-up rewrote, its first screen, its comparison at the end and the comparison after Next (`history-long-*`), and in German at the minimum, its summary at the top (`narrow-de-history-long`), then a three-turn Ask conversation and the Questions chip on (`history-conversation`, `history-filter-questions`). This does not test clicks or compare visual baselines. A contact sheet per scenario (`contact-<scenario>.png`) is at the root of the snapshots artifact.

All 722 images decoded and contained visible content.


#### Time per picture

From the picture before it, the slowest 3 of each scenario; report only here. The first one's has the app's launch in it and never fails. All of them are in each scenario's `picture-times.txt`.

- **en-light**: 87 in 100 s; `keys-mode-try-en.png` 4.5 s, `general-sync-kept-en.png` 3.0 s, `shortcut-ask-set-en.png` 3.0 s
- **en-dark**: 87 in 101 s; `keys-mode-try-en.png` 3.4 s, `general-sync-kept-en.png` 3.3 s, `shortcut-ask-set-en.png` 3.1 s
- **zh-light**: 71 in 77 s; `general-sync-kept-zh.png` 3.0 s, `words-snippets-zh.png` 2.3 s, `hud-nosound.png` 2.3 s
- **zh-dark**: 71 in 78 s; `words-snippets-zh.png` 2.9 s, `general-sync-kept-zh.png` 2.6 s, `history-question-zh.png` 2.2 s
- **de-light**: 77 in 78 s; `general-sync-kept-de.png` 2.9 s, `narrow-de-keys-mode-try.png` 2.6 s, `words-snippets-de.png` 2.1 s
- **de-dark**: 77 in 80 s; `general-sync-kept-de.png` 2.8 s, `words-snippets-de.png` 2.3 s, `narrow-de-keys-mode-try.png` 2.1 s
- **fr-light**: 72 in 75 s; `general-sync-kept-fr.png` 2.9 s, `words-snippets-fr.png` 2.1 s, `keys-custom-modes-fr.png` 1.9 s
- **fr-dark**: 72 in 77 s; `general-sync-kept-fr.png` 3.0 s, `keys-custom-modes-fr.png` 2.1 s, `words-snippets-fr.png` 2.1 s
- **en-light-used**: 108 in 144 s; `keys-mode-try-en.png` 4.3 s, `keys-mode-examples-en.png` 3.8 s, `general-sync-kept-en.png` 3.3 s


#### New cut lines (WO-91)

Each off-screen scenario's unexpected `trimmed.txt` lines and its `wordbreaks.txt` lines, against the previous run's: compared with ci-screenshots/main/windows (commit 762e06976212b6e37e6141b993276305dc2198d4, run 51299706942): 36 files; a new one fails the run unless `scripts/ci/trim-allow.txt` allows it. Every `squeezed.txt` and `clipped.txt` line fails unless `trim-allow.txt` allows it, whether the baseline has it or not (WO-127).

- none


#### Trimmed text (Windows, report only)

Every `TextBlock` whose text is cut off with "…" (`IsTextTrimmed`) in each picture, from the app's `trimmed.txt` (the whole list is in each scenario's folder of the snapshots artifact; at most 40 unexpected and 3 expected ones are shown here per scenario). Expected: the texts tagged `expected`, dictation previews, which are meant to be cut. The wide window's real size is from `window-sizes.txt`.

- **en-light**: 0 trimmed, 37 expected — wide-en-home: asked 1600 × 1000 DIP; window 1600 × 1000 px, client 1584 × 992 px
  - Trimmed (unexpected): 0
  - Trimmed (expected: dictation previews): 37
    - `wide-en-keys.png`: Turn what I said into a reply email: a greeting, short paragraphs and a sign-off. Keep my points in their order, in a friendly, professional tone.
    - `wide-en-keys.png`: Turn what I said into short bullet points, one a line, each starting with “- ”. Drop the filler; keep every fact, name and number.
    - `wide-en-keys.png`: Turn what I said into meeting notes in three parts: Summary, Decisions and Action items (who does what, by when, as I said it).
    - … and 34 more in `en-light/trimmed.txt`
- **en-dark**: 0 trimmed, 40 expected — wide-en-home: asked 1600 × 1000 DIP; window 1600 × 1000 px, client 1584 × 992 px
  - Trimmed (unexpected): 0
  - Trimmed (expected: dictation previews): 40
    - `default-en-home.png`: Weekly sync notes. The onboarding flow is done, the billing migration is on track, and the search rewrite needs one more week.
    - `settings-en-home.png`: 我想在设置页加一个 toggle，用户可以在 light mode 和 dark mode 之间切换，默认跟随 system。
    - `settings-en-home.png`: A few things for the release: Update the changelog · Tag the build · Post the notes in the channel
    - … and 37 more in `en-dark/trimmed.txt`
- **zh-light**: 0 trimmed, 26 expected — wide-zh-home: asked 1600 × 1000 DIP; window 1600 × 1000 px, client 1584 × 992 px
  - Trimmed (unexpected): 0
  - Trimmed (expected: dictation previews): 26
    - `wide-zh-keys.png`: 把我说的话写成一封回复邮件：称呼、简短的段落和落款。保留我的要点和顺序，语气友好而专业。
    - `wide-zh-keys.png`: 把我说的话整理成简短的要点：每行一条，以“- ”开头。去掉口头语，保留每个事实、名字和数字。
    - `wide-zh-keys.png`: 把我说的话整理成会议纪要，分三部分：摘要、决定、待办（谁做什么、什么时候，按我说的写）。
    - … and 23 more in `zh-light/trimmed.txt`
- **zh-dark**: 0 trimmed, 37 expected — wide-zh-home: asked 1600 × 1000 DIP; window 1600 × 1000 px, client 1584 × 992 px
  - Trimmed (unexpected): 0
  - Trimmed (expected: dictation previews): 37
    - `default-zh-home.png`: Weekly sync notes. The onboarding flow is done, the billing migration is on track, and the search rewrite needs one more week.
    - `settings-zh-home.png`: 我想在设置页加一个 toggle，用户可以在 light mode 和 dark mode 之间切换，默认跟随 system。
    - `settings-zh-home.png`: A few things for the release: Update the changelog · Tag the build · Post the notes in the channel
    - … and 34 more in `zh-dark/trimmed.txt`
- **de-light**: 0 trimmed, 36 expected — wide-de-home: asked 1600 × 1000 DIP; window 1600 × 1000 px, client 1584 × 992 px
  - Trimmed (unexpected): 0
  - Trimmed (expected: dictation previews): 36
    - `wide-de-keys.png`: Mach aus dem Gesagten eine Antwort-E-Mail: eine Anrede, kurze Absätze und einen Gruß. Behalte meine Punkte in ihrer Reihenfolge, in einem freundlichen, professionellen Ton.
    - `wide-de-keys.png`: Mach aus dem Gesagten kurze Stichpunkte, einen pro Zeile, jeder beginnt mit „- “. Lass Füllwörter weg; behalte jede Tatsache, jeden Namen und jede Zahl.
    - `wide-de-keys.png`: Mach aus dem Gesagten Besprechungsnotizen in drei Teilen: Zusammenfassung, Entscheidungen und Aufgaben (wer was bis wann macht, wie ich es gesagt habe).
    - … and 33 more in `de-light/trimmed.txt`
- **de-dark**: 0 trimmed, 36 expected — wide-de-home: asked 1600 × 1000 DIP; window 1600 × 1000 px, client 1584 × 992 px
  - Trimmed (unexpected): 0
  - Trimmed (expected: dictation previews): 36
    - `default-de-home.png`: Weekly sync notes. The onboarding flow is done, the billing migration is on track, and the search rewrite needs one more week.
    - `settings-de-home.png`: 我想在设置页加一个 toggle，用户可以在 light mode 和 dark mode 之间切换，默认跟随 system。
    - `settings-de-home.png`: A few things for the release: Update the changelog · Tag the build · Post the notes in the channel
    - … and 33 more in `de-dark/trimmed.txt`
- **fr-light**: 0 trimmed, 30 expected — wide-fr-home: asked 1600 × 1000 DIP; window 1600 × 1000 px, client 1584 × 992 px
  - Trimmed (unexpected): 0
  - Trimmed (expected: dictation previews): 30
    - `wide-fr-keys.png`: Transforme ce que j’ai dit en e-mail de réponse : une salutation, des paragraphes courts et une formule de fin. Garde mes points dans leur ordre, sur un ton aimable et professionnel.
    - `wide-fr-keys.png`: Transforme ce que j’ai dit en puces courtes, une par ligne, chacune commençant par « - ». Supprime les mots de remplissage ; garde chaque fait, nom et chiffre.
    - `wide-fr-keys.png`: Transforme ce que j’ai dit en notes de réunion en trois parties : Résumé, Décisions et Actions (qui fait quoi, pour quand, comme je l’ai dit).
    - … and 27 more in `fr-light/trimmed.txt`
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
  - `narrow-fr-home.png`: Voix 0,23 $US · Nettoyage 0,13 $US (3 · 79)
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
