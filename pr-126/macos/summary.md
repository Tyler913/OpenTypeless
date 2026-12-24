### Native UI rendering smoke test

English + Chinese + German + French × light + dark, and en-light-used (English, light, with the sample data the dark ones have); 9 scenarios, 72–112 images each: every Settings page at the one-column size, at the size the app opens at (1180 × 760, `default-*`), at the minimum (`narrow-*`) and wide (`wide-*`, on Windows at least 1400 px at 1x), each captured after resizing one window, with every fold closed as a user first sees it (as `layout.txt` measures the columns), and the sidebar checked to fit over its status chip (`sidebar.txt`); the pages are Home, History, Keys & modes, Recording & text, Words, Style, Apps, AI providers and General; AI providers with clean-up on a provider that has no key, the pipeline's warning beside a step that is set up (`warning-*`); in English and German the long pages scrolled to their end too, their folds open (`bottom-*`), each checked to differ from its first screen; finding a setting, the search with its results (`search-*`) and Recording & text landed on Microphone › Input device in the middle of the page (`landed-*`, checked to differ from its first screen and its end); in German and French General's links at the minimum size, the fold open and its header at the top (`links-*`), checked the same way against the page's `narrow-*` picture; in English Words, Apps and AI providers wide with far more in their lists than anyone starts with (`crowded-*`), so every list is seen bounded; in en-light-used History wide on a dictation of about 3,000 characters that clean-up rewrote, its first screen, its comparison at the end and the comparison after Next (`history-long-*`), and in German at the minimum, its summary at the top (`narrow-de-history-long`), then a three-turn Ask conversation and the Questions chip on (`history-conversation`, `history-filter-questions`). This does not test clicks or compare visual baselines. A contact sheet per scenario (`contact-<scenario>.png`) is at the root of the snapshots artifact.

All 734 images decoded and contained visible content.


#### Live (best effort)

en-light-live, en-dark-live, en-light-used-live: captured by the window server, 52 images each: real Liquid Glass, and every titled window (Settings, onboarding, the Scratchpad) as the key window of the active app. The app waits for that before each capture, and every Settings picture must have a red close button. The HUD is borderless and never key; `hud-glass.png` is its real Liquid Glass over a fixed busy backdrop, and `hud-answer-live.png` the Ask card in its own real panel, never key (WO-90); `popover-live.png` is the real panel under a status item; `search-en.png` is a query typed into the real window's search field while it has the focus, `landed-en.png` that window landed on Microphone › Input device (checked to differ from Recording & text's first screen), and Home and History are also taken from the real window resized to its minimum and wide (`narrow-*`, `wide-*`), and every page at the size the window opens at, 1180 × 760 (`opening-*`, the README's pictures); en-light-used-live has the sample data, so History and Home are seen in use in light. The app leaves any of these out, reported missing here, rather than capture it in the background. A window that isn't key fails the run; anything else here is reported, not required.

All 156 images decoded and contained visible content, every titled window key.


#### Time per picture

From the picture before it, the slowest 3 of each scenario; one of more than 15 s fails an off-screen scenario. The first one's has the app's launch in it and never fails. All of them are in each scenario's `picture-times.txt`.

- **en-light**: 88 in 74 s; `scratchpad-search-en.png` 2.6 s, `scratchpad-en.png` 2.6 s, `keys-custom-modes-en.png` 2.3 s
- **en-dark**: 88 in 72 s; `scratchpad-en.png` 2.4 s, `scratchpad-search-en.png` 2.4 s, `keys-custom-modes-en.png` 2.3 s
- **zh-light**: 72 in 49 s; `scratchpad-zh.png` 2.4 s, `keys-custom-modes-zh.png` 2.3 s, `words-snippets-zh.png` 1.8 s
- **zh-dark**: 72 in 52 s; `keys-custom-modes-zh.png` 2.4 s, `scratchpad-zh.png` 2.3 s, `words-snippets-zh.png` 1.9 s
- **de-light**: 78 in 58 s; `scratchpad-de.png` 2.4 s, `keys-custom-modes-de.png` 2.2 s, `words-snippets-de.png` 1.8 s
- **de-dark**: 78 in 61 s; `keys-custom-modes-de.png` 2.5 s, `scratchpad-de.png` 2.4 s, `words-snippets-de.png` 2.0 s
- **fr-light**: 73 in 49 s; `scratchpad-fr.png` 2.4 s, `keys-custom-modes-fr.png` 2.2 s, `words-snippets-fr.png` 1.8 s
- **fr-dark**: 73 in 50 s; `scratchpad-fr.png` 2.3 s, `keys-custom-modes-fr.png` 2.3 s, `words-snippets-fr.png` 1.8 s
- **en-light-used**: 112 in 97 s; `keys-custom-modes-en.png` 2.4 s, `scratchpad-en.png` 2.4 s, `scratchpad-search-en.png` 2.3 s
- **en-light-live**: 52 in 70 s; `landed-en.png` 2.9 s, `search-en.png` 2.3 s, `popover-live.png` 1.8 s
- **en-dark-live**: 52 in 71 s; `landed-en.png` 2.9 s, `search-en.png` 2.4 s, `popover-live.png` 1.9 s
- **en-light-used-live**: 52 in 69 s; `landed-en.png` 2.9 s, `search-en.png` 2.3 s, `narrow-en-history.png` 1.7 s


#### New cut lines (WO-91)

Each off-screen scenario's unexpected `trimmed.txt` lines and its `wordbreaks.txt` lines, against the previous run's: compared with ci-screenshots/main/macos (commit 762e06976212b6e37e6141b993276305dc2198d4, run 51299706942): 36 files; a new one fails the run unless `scripts/ci/trim-allow.txt` allows it. Every `squeezed.txt` and `clipped.txt` line fails unless `trim-allow.txt` allows it, whether the baseline has it or not (WO-127).

- none


#### Trimmed text (macOS, report only)

Every probed `Text` (`FitProbe.swift`: settings rows, the panel's and Home's mode tiles and Recent rows, the Apps rows, the Models details, History's rows, the Scratchpad's notes, the HUD's notices) that needs more height than its frame at its width, so it is cut off, in each off-screen picture, from the app's `trimmed.txt` (the whole list is in each scenario's folder of the snapshots artifact; at most 40 unexpected and 3 expected ones are shown here per scenario). Expected: the texts tagged `expected`, dictation previews, which are meant to be cut.

- **en-light**: 0 trimmed, 3 expected
  - Trimmed (unexpected): 0
  - Trimmed (expected: dictation previews): 3
    - `scratchpad-en.png`: Send the weekly update to the team and mention the new launch date.
    - `scratchpad-search-en.png`: Send the weekly update to the team and mention the new launch date.
    - `scratchpad-search-en.png`: Would move the launch to spring.
- **en-dark**: 0 trimmed, 40 expected
  - Trimmed (unexpected): 0
  - Trimmed (expected: dictation previews): 40
    - `default-en-home.png`: Weekly sync notes. The onboarding flow is done, the billing migration is on track, and the search rewrite needs one more week.
    - `settings-en-home.png`: 我想在设置页加一个 toggle，用户可以在 light mode 和 dark mode 之间切换，默认跟随 system。
    - `settings-en-home.png`: A few things for the release: Update the changelog · Tag the build · Post the notes in the channel
    - … and 37 more in `en-dark/trimmed.txt`
- **zh-light**: 0 trimmed, 1 expected
  - Trimmed (unexpected): 0
  - Trimmed (expected: dictation previews): 1
    - `scratchpad-zh.png`: Send the weekly update to the team and mention the new launch date.
- **zh-dark**: 0 trimmed, 34 expected
  - Trimmed (unexpected): 0
  - Trimmed (expected: dictation previews): 34
    - `default-zh-home.png`: Weekly sync notes. The onboarding flow is done, the billing migration is on track, and the search rewrite needs one more week.
    - `settings-zh-home.png`: 我想在设置页加一个 toggle，用户可以在 light mode 和 dark mode 之间切换，默认跟随 system。
    - `settings-zh-home.png`: A few things for the release: Update the changelog · Tag the build · Post the notes in the channel
    - … and 31 more in `zh-dark/trimmed.txt`
- **de-light**: 0 trimmed, 1 expected
  - Trimmed (unexpected): 0
  - Trimmed (expected: dictation previews): 1
    - `scratchpad-de.png`: Send the weekly update to the team and mention the new launch date.
- **de-dark**: 0 trimmed, 35 expected
  - Trimmed (unexpected): 0
  - Trimmed (expected: dictation previews): 35
    - `default-de-home.png`: Weekly sync notes. The onboarding flow is done, the billing migration is on track, and the search rewrite needs one more week.
    - `settings-de-home.png`: 我想在设置页加一个 toggle，用户可以在 light mode 和 dark mode 之间切换，默认跟随 system。
    - `settings-de-home.png`: A few things for the release: Update the changelog · Tag the build · Post the notes in the channel
    - … and 32 more in `de-dark/trimmed.txt`
- **fr-light**: 0 trimmed, 1 expected
  - Trimmed (unexpected): 0
  - Trimmed (expected: dictation previews): 1
    - `scratchpad-fr.png`: Send the weekly update to the team and mention the new launch date.
- **fr-dark**: 0 trimmed, 34 expected
  - Trimmed (unexpected): 0
  - Trimmed (expected: dictation previews): 34
    - `default-fr-home.png`: Weekly sync notes. The onboarding flow is done, the billing migration is on track, and the search rewrite needs one more week.
    - `settings-fr-home.png`: 我想在设置页加一个 toggle，用户可以在 light mode 和 dark mode 之间切换，默认跟随 system。
    - `settings-fr-home.png`: A few things for the release: Update the changelog · Tag the build · Post the notes in the channel
    - … and 31 more in `fr-dark/trimmed.txt`
- **en-light-used**: 0 trimmed, 65 expected
  - Trimmed (unexpected): 0
  - Trimmed (expected: dictation previews): 65
    - `default-en-home.png`: Weekly sync notes. The onboarding flow is done, the billing migration is on track, and the search rewrite needs one more week.
    - `settings-en-home.png`: 我想在设置页加一个 toggle，用户可以在 light mode 和 dark mode 之间切换，默认跟随 system。
    - `settings-en-home.png`: A few things for the release: Update the changelog · Tag the build · Post the notes in the channel
    - … and 62 more in `en-light-used/trimmed.txt`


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

- **en-light**: `hud-answer-long.png` inked (7.58%), `hud-answer.png` inked (10.05%), `keys-custom-mode-edit-en.png` the instruction (“Turn what I said into a reply email…”) inked (15.64%)
- **en-dark**: `hud-answer-long.png` inked (9.74%), `hud-answer.png` inked (12.59%), `keys-custom-mode-edit-en.png` the instruction (“Turn what I said into a reply email…”) inked (17.26%)
- **zh-light**: `hud-answer-long.png` inked (7.58%), `hud-answer.png` inked (10.05%)
- **zh-dark**: `hud-answer-long.png` inked (9.74%), `hud-answer.png` inked (12.59%)
- **de-light**: `hud-answer-long.png` inked (7.58%), `hud-answer.png` inked (10.05%)
- **de-dark**: `hud-answer-long.png` inked (9.74%), `hud-answer.png` inked (12.59%)
- **fr-light**: `hud-answer-long.png` inked (7.58%), `hud-answer.png` inked (10.05%)
- **fr-dark**: `hud-answer-long.png` inked (9.74%), `hud-answer.png` inked (12.59%)
- **en-light-used**: `hud-answer-long.png` inked (7.58%), `hud-answer.png` inked (10.05%), `keys-custom-mode-edit-en.png` the instruction (“Turn what I said into a reply email…”) inked (15.64%), `keys-custom-mode-context-en.png` the instruction (“Turn what I said into a reply email…”) inked (15.64%), `keys-custom-mode-context-en.png` the Context row's value (“Selected text…”) inked (13.16%), `keys-custom-mode-context-en.png` the Model row's value (“Same as clean-up…”) inked (20.81%), `history-redone-en.png` the first earlier version (“Tell Sam the launch moved to Thursday, and ask whether…”) inked (23.18%)


#### Sidebar flicker burst (report only)

The settings window opened from the real menu-bar panel (twice: made, then reopened), the sidebar captured about every 16 ms from 0.25 s before the click to 1.5 s after it; times are from the click. A swing is a frame whose mean per-pixel luminance difference from the one before is at least 4 (or whose mean moved 3); a reversal is a swing back within a few frames. `-legacy` is 2.14.1's behaviour, for comparison. Frames, `frames.csv`, `states.csv`, `analysis.csv` and `burst.log` are in `<run>/flicker/`.

**en-dark-flicker**
- mode: WO-36
- strip: `flicker-en-dark-flicker.png`
- open 1: 24 frames at about 35 fps, mean luminance 31–31; 0 swings, 0 reversals: **steady**
  - swings: none
  - states: -229 ms start: active=1, visible=0, key=0, first_responder=, highlight=, table_style=, resets=0, panel=1; +34 ms active 1→0, panel 1→0; +781 ms active 0→1, visible 0→1, key 0→1, first_responder →SwiftUIOutlineListView, highlight →-1, table_style →3, resets 0→1
- open 2: 35 frames at about 36 fps, mean luminance 31–31; 0 swings, 0 reversals: **steady**
  - swings: none
  - states: -225 ms start: active=1, visible=0, key=0, first_responder=SwiftUIOutlineListView, highlight=-1, table_style=3, resets=1, panel=1; +531 ms visible 0→1, key 0→1, panel 1→0

**en-dark-flicker-legacy**
- mode: legacy (2.14.1's probe and order)
- strip: `flicker-en-dark-flicker-legacy.png`
- open 1: no frames
  - states: -241 ms start: active=1, visible=0, key=0, first_responder=, highlight=, table_style=, resets=0, panel=1; +56 ms active 1→0, panel 1→0; +2007 ms active 0→1, visible 0→1, key 0→1, first_responder →SwiftUIOutlineListView, highlight →-1, table_style →3, resets 0→1
- open 2: 14 frames at about 30 fps, mean luminance 32–32; 0 swings, 0 reversals: **steady**
  - swings: none
  - states: -236 ms start: active=1, visible=0, key=0, first_responder=SwiftUIOutlineListView, highlight=-1, table_style=3, resets=1, panel=1; +929 ms visible 0→1, key 0→1, panel 1→0

**en-light-flicker**
- mode: WO-36
- strip: `flicker-en-light-flicker.png`
- open 1: 23 frames at about 38 fps, mean luminance 230–230; 0 swings, 0 reversals: **steady**
  - swings: none
  - states: -219 ms start: active=1, visible=0, key=0, first_responder=, highlight=, table_style=, resets=0, panel=1; +34 ms active 1→0, panel 1→0; +855 ms active 0→1, visible 0→1, key 0→1, first_responder →SwiftUIOutlineListView, highlight →-1, table_style →3, resets 0→1
- open 2: 36 frames at about 30 fps, mean luminance 230–230; 0 swings, 0 reversals: **steady**
  - swings: none
  - states: -223 ms start: active=1, visible=0, key=0, first_responder=SwiftUIOutlineListView, highlight=-1, table_style=3, resets=1, panel=1; +307 ms visible 0→1, key 0→1, panel 1→0

