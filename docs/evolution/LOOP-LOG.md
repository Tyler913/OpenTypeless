# 自循环改动日志 (self-improvement loop log)

Started Dec 19, 2026 at Tyler's request: score the app, fix, re-score, add features, keep going. Each round below lists
its score, what changed, the version it became and the PR.

Version rule (Tyler, Dec 19): a small bug fix is a patch (3.0.x); a new feature, or UI fixes and polish, is a minor
(3.x.0); a complete UI rebuild is a major (x.0.0).

Baseline: 3.0.1 (main `d0017b6`).

## Round 13 (plan)

Owner's notes of Dec 19:

1. Blocks that "show all / show more" grow without bound and break the page's proportions. Providers' add list (it
   could hold 10 000 providers) is the clearest case.
2. Many small UI bugs, which can't be seen without using the app.
3. History "What clean-up changed" gives up on long dictations ("too long to compare"); a few thousand characters
   should still compare.
4. Better looks overall (structure and detail), performance, accuracy, LLM output quality, and features other
   dictation apps have that are worth doing.

Orders:

- WO-50: long dictations compare in History (both cores, shared fixture).
- WO-51: bounded lists: no block grows without limit (both apps).
- Judge 13a: score 3.0.1 from the code and the CI pictures, list the next orders.

### Judge 13a (done)

- Scores 3.0.1 (macOS / Windows): Home 8.0/7.5, General 8.5/8.0, Shortcut 8.0/7.5, Vocabulary & Style 7.5/7.0,
  Apps 8.0/7.5, Providers 7.5/7.0, Models 8.5/8.0, History 7.0/7.0, Scratchpad/panel 7.5/7.5, Onboarding 8.0/7.5,
  HUD 8.0/8.0, Performance 7.5/7.5, Accuracy 7.0/7.0, Features 7.5/7.5. Review: `reviews/round-13a-judge.md`.
- Next orders: `work-orders/round-13.md`, WO-52..58 (fixes, pictures, performance, eval, locale), WO-59..62 (no-sound
  warning, correction pairs, media pause, import from other apps).

### Judge 13b (PR 100: WO-50..56, WO-58)

- Scores (macOS / Windows, Δ vs 13a): Home 8.25/7.5 (+0.25/0), General 8.75/8.25 (+0.25/+0.25), Shortcut 8.5/7.0
  (+0.5/−0.5), Vocabulary & Style 8.25/7.75 (+0.75/+0.75), Apps 8.25/7.75 (+0.25/+0.25), Providers 8.25/7.75
  (+0.75/+0.75), Models 8.5/7.75 (0/−0.25), History 8.0/7.75 (+1.0/+0.75), Scratchpad/panel 7.75/7.75 (+0.25/+0.25),
  Onboarding 8.25/8.0 (+0.25/+0.5), HUD 8.0/8.0, Performance 8.0/8.0 (+0.5/+0.5), Accuracy 7.0/7.0, Features 7.5/7.5.
  Averages 8.09 / 7.70. Review: `reviews/round-13b-judge.md`.
- Every order's claim holds; no regression from 3.0.1. WO-55's new default-size and Windows two-column pictures expose
  shipped bugs: row titles broken per letter beside segmented controls (Windows Send key / Clean up with AI, mac fr),
  Home mode titles cut at 1180. Must-fix: those two, Windows fr narrow spend caption, version bump to 3.1.0.

### What landed in 3.1.0 (PR 100)

| Order | What changed | Kind |
|---|---|---|
| WO-50 | History compares long dictations: old table up to 2M cells (same output), Hirschberg split above, cap 400M cells (two ~20,000-character texts, ~1 s off the UI thread) | fix |
| WO-51 | `BoundedList` on both apps: Providers (yours + add), vocabulary, learned terms, snippets, app profiles scroll inside their panel past ~7 rows, with search from 9 rows; `crowded-*` pictures | UI |
| WO-52 | macOS History Delete visible in light mode; Home spend caption wraps between items; streak shown once; panel Recent rows drop "- " bullets (shared `ListLine`); History retention keeps its subject when narrow | fix |
| WO-53 | Shortcut footnote under the right section; strike-through only on words; Base URL never clipped mid-glyph; hyphenation and sentence case; Deepgram glyph; ⓘ on Models' Clean-up; Apps bundle ID quieter | fix |
| WO-54 | Closing sections go under the shorter column (`ColumnBalance`); General re-split; even onboarding cards; Home Activity grid centred | UI |
| WO-55 | CI pictures: Windows wide really 1600, `default-*` at 1180 × 760 on both, macOS Scratchpad chrome, Windows `trimmed.txt` | CI |
| WO-56 | History at 10,000 dictations: newest 200 read on the UI thread, the rest in the background; search index off the main thread with debounce (Windows 4 ms a keystroke, macOS ~40 ms) | perf |
| WO-58 | German uses du everywhere (19 strings); `i18n/check.py` lints the form of address per language | fix |
| WO-63 | Judge 13b must-fixes: a row's control drops under its title instead of breaking the title per letter (`RowFit`); Home tiles' titles on two lines, 2 × 2 when narrow; fr spend caption; Base URL grows to 360; Get started and provider captions two lines; Spending pinned under Clean-up; one delete glyph | fix |
| CI fixes | macOS `self.` in UsageStore; Windows History type-initializer deadlock with the parallel read; snapshot summary encoding on Windows; search budget 60 ms | fix |

Version: **3.1.0** (UI fixes and polish, bounded lists, faster History: a minor by the owner's rule).

Next: WO-60 (heard → written pairs, branch `claude/wo-60`, ready) in its own PR; then WO-59 (no-sound warning),
WO-61 (pause media), WO-57 (long-dictation eval, needs an API key), Judge 13b should-fixes 3, 6, 8, 10–12.

3.1.0 merged as PR 100 (Dec 20). The owner pushes the `3.1.0` tag (pushes of tags are refused from here).

## Round 14 (3.2.0, PR 101)

| Order | What changed | Kind |
|---|---|---|
| WO-60 | Vocabulary takes "heard → written" pairs (`TypeList → Typeless`, `克劳德 → Claude`), applied after clean-up (or on the raw text with clean-up off), Latin whole-word and CJK substring, case-insensitive; CSV `replaces` column; learned terms offer "Always replace"; written side still sent as a hint | feature |
| WO-61 | General › While recording › Other audio: Keep playing / Lower / Mute on both, Pause on Windows (system media sessions; resumes only what it paused). macOS has no reliable public way to pause only what's playing, so no Pause there. Migrates the old mute switch | feature |
| WO-62 | Vocabulary › Import from Wispr Flow (dictionary CSV, snippets JSON), VoiceInk (dictionary JSON) and Aqua Voice (txt/csv/tsv/json), each read only from its documented layout; malformed files refused; a preview of what's added, already there and left out before anything is saved | feature |
| WO-64 | macOS History search 9× faster (SIMD scan instead of memmem, hand-folded ASCII/CJK), 30 ms budget back; bounded lists end mid-row so more rows are visible; Windows Before/After on the baseline; panel "on" tile no longer looks focused; a 2,900-character Chinese dictation pictured with its comparison | fix/perf |
| WO-65 | Judge 13c fixes: panel "on" check in the corner (German title whole); a pair no longer applies twice when clean-up already wrote its written side (idempotent, shared cases); lists cut through a row's text; Lower restores on coarse-step devices; Windows Pause waits for apps to pause before resuming; fr "$US" kept whole; no "Always replace" for forms that add words; safer imports (arrows, case-only pairs, same heard form reported); Other audio caption | fix |

Version: **3.2.0** (three new features).

Judge 13c (PR 101 before WO-62/65): macOS 8.09 → 8.30, Windows 7.70 → 8.04 (`reviews/round-13c-judge.md`).

3.2.0 merged as PR 101 (Dec 20).

## Round 15 (3.3.0, PR 102)

| Order | What changed | Kind |
|---|---|---|
| WO-59 | The capsule says "No sound from {device} · Change" when nothing above the voice floor has come in 3 s into a recording; it clears at the first sound and never returns in that recording. Change cancels the recording and opens General › Microphone › Input device. `hud-nosound.png` on both apps; the other HUD pictures unchanged | feature |
| WO-66 | Windows de/fr Apps rows, panel captions and status line wrap instead of trimming; "Check now" a bordered button with the same gap on both; macOS snapshot run writes `trimmed.txt`/`wordbreaks.txt` like Windows (report only); `hud-glass.png` in live runs | UI/CI |

Version: **3.3.0** (a new feature, UI touch-ups).

## Round 16 (plan, from 3.3.0)

### Judge 14a (done)

- Scores 3.3.0 (macOS / Windows, Δ vs 13c): Home 8.5/8.0, General 8.75/8.25, Shortcut 8.5/8.0, Vocabulary & Style
  8.75/8.5 (+0.25/+0.25), Apps 8.5/8.0 (+0.25/+0.25), Providers 8.5/8.0 (−0.25/−0.25, fresh find: Remove deletes the
  key with no Undo), Models 8.5/8.25 (−0.25/0), History 8.25/8.25 (−0.25/0, macOS list has no keyboard), Scratchpad/
  panel 8.0/8.25 (+0.5/+0.25), Onboarding 8.25/8.0, HUD 8.5/8.25 (+0.5/+0.25), Performance 8.75/8.0, Accuracy 7.5/7.5
  (+0.25), Features 8.25/8.5 (+0.25). Averages **8.39 / 8.13**. Review: `reviews/round-14a-judge.md`.
- WO-65's SF-3 fix missed the Home tile caption: Windows fr narrow still breaks "$U / S".
- Orders: `work-orders/round-14.md`, WO-67…72 (fixes, can run in parallel), WO-73 (eval, was WO-57), WO-74 (early
  clean-up for long dictations), WO-75 (ask by voice), WO-76 (sync folder), WO-77 (code-aware names, behind an eval).

### What landed (3.4.0, PR 103)

| Order | What changed | Kind |
|---|---|---|
| WO-67 | Amounts never break inside ("0,14 $US"); macOS Models price on two lines; "30%" without a space in en/zh/ja/ko (linted); Windows row titles no longer leave one word alone because of the hidden "?"; 8 px warning dot; AltGr notes only when an installed layout has AltGr | fix |
| WO-68 | Undo for removing vocabulary terms, learned terms, snippets and app profiles (8 s foot, ⌘Z / Ctrl+Z); one ✕ style; shared `UndoableRemoval` + `UndoFoot` | UI |
| WO-69 | History from the keyboard (↑/↓, Home/End, ⌘C/Ctrl+C, ⌫/Delete, Space plays); Delete moves the dictation to a trash with "Dictation deleted · Undo" instead of a dialog; files go for good after 8 s, the next delete or quit | UI |
| WO-70 | "No sound from Realtek Audio" (device names stripped of "Microphone (…)", ®, ™ before any cut); panel Translate tile shows its keys; Scratchpad note titles on two lines | fix |
| WO-71 | Providers › Remove has a 10 s Undo, the key is deleted only after it; API Key and Base URL aligned; "Paste your API key" placeholder; a saved key shown as "•••• 3f9a ✓ Saved" | fix |

Version: **3.4.0** (Undo across the app, keyboard History, fixes).

3.4.0 merged as PR 103 (Dec 20). WO-74 (early clean-up while recording) is held on `claude/wo-74`: it only helps when a
provider limits concurrent requests (4.5 s → 1.8 s in the test, no change otherwise) and it changes how every long
transcript is split, so it waits for the long-dictation eval (WO-73, needs an OpenRouter key).

## 3.4.1 (PR 104): Judge 14b fixes

Judge 14b scored 3.4.0 at macOS 8.50 / Windows 8.29 (`reviews/round-14b-judge.md`) and found a data loss.

| Order | What changed | Kind |
|---|---|---|
| WO-79 | History deletes stack: a second delete no longer makes the first permanent, each has its own 8 s, Undo restores newest first; Windows ignores Delete auto-repeat (holding Delete wiped several); a dictation being recorded or processed can't be deleted; ⌘Z by character, not key position (⌘W on AZERTY/QWERTZ was swallowed); ⌘Z after adding a term undoes the removal; History and Providers take ⌘Z / Ctrl+Z page-wide; picking a provider whose removal is pending cancels it; Windows Providers swaps one row instead of redrawing; Windows Undo glyph drawn | fix |

Version: **3.4.1**.

3.4.1 merged as PR 104 (Dec 20).

## 3.5.0 (PR 105): one Undo

| Order | What changed | Kind |
|---|---|---|
| WO-78 | One Undo on Vocabulary & Style, Apps, History and Providers: 10 s everywhere, one `UndoNote` look (arrow, message, ·, accent Undo), verb-first wording ("Removed “Neovim”", "Deleted 3 dictations"), ⌘Z / Ctrl+Z page-wide through one `PageUndoKeys`, a stack per page; an Undo lasts its 10 s across page switches and window close, ends only by time or quit (DESIGN.md); `providers-removed-en.png` | UI |

Version: **3.5.0** (UI change across four pages).

3.5.0 merged as PR 105 (Dec 20).

## 3.6.0: sync folder, clearer CI pictures

| Order | What changed | Kind |
|---|---|---|
| WO-76 | Sync folder (General › Settings file, off by default): vocabulary with heard→written pairs, learned and forgotten terms, snippets, app profiles, extra instructions and style note shared through one `OpenTypeless-sync.json` in iCloud Drive / OneDrive / Dropbox, same format on Mac and Windows; newest change per entry wins, the loser kept in `replaced`; tombstones 180 days; atomic writes; cloud conflict copies merged in; unreadable files kept aside; waits while any Undo is open; never API keys. Shared `testdata/sync-cases.json` | feature |
| WO-72 | CI: live wide windows sized to the screen with the right-way-round size message; macOS fit probes on Home/History/Scratchpad/HUD rows; expected trims (dictation previews) listed apart from real ones on both apps | CI |

Version: **3.6.0** (new feature).

3.6.0 merged as PR 106 (Dec 20).

## 3.7.0: Ask by voice

| Order | What changed | Kind |
|---|---|---|
| WO-75 | Ask shortcut (Shortcut › More shortcuts, off by default; panel tile only once set): hold and speak a question, the answer streams into a card above the capsule with Insert, Copy and Open in Scratchpad, Esc closes; nothing inserted automatically; a selection becomes the question's subject; clean-up provider and model; History "Question" badge and Answer section; SHA-pinned `baseAskPrompt`, `eval/ask-cases.json`; `hud-answer.png` | feature |

Version: **3.7.0** (new feature).

3.7.0 merged as PR 107 (Dec 20).

## 3.8.0: Judge 14c fixes

Judge 14c scored 3.7.0 at macOS 8.63 / Windows 8.41 (`reviews/round-14c-judge.md`, orders in `work-orders/round-15.md`).

| Order | What changed | Kind |
|---|---|---|
| WO-80 | The Ask card closes when you type or click elsewhere (after 1 s), or after 120 s idle; only Esc itself is swallowed. Shared `AskCardDismissal` + `testdata/ask-dismiss-cases.json` | fix |
| WO-81 | Ask answers keep commands whole ("--hard"), command lines monospaced, whole answer scrolls, hint in the header, bigger Windows ✕, no cut German/French hint; `hud-answer-long.png` | UI |
| WO-82 | Sync: folder switch mid-sync can't carry old tombstones, Windows state saved in order, macOS file-change syncs not cancelled, vocabulary limit on merge ("N terms over the limit not added") | fix |
| WO-83 | Windows: keyboard focus goes to the next row's ✕ after a removal, back to the row after Undo, so Ctrl+Z keeps working | fix |
| WO-84 | Subtitles on the Ask and Sync rows; pictures of Ask set, the panel's Ask tile, a History question, sync on; Windows snippet previews counted as expected trims | UI/CI |

Version: **3.8.0** (UI fixes).

3.8.0 merged as PR 108 (Dec 20).

## 3.9.0: long History comparisons, kept sync versions

| Order | What changed | Kind |
|---|---|---|
| WO-85 | History "What clean-up changed" for long dictations (over 3 paragraphs or 400 words): only changed paragraphs shown, "› n paragraphs unchanged" opens in place, "12 changes in 9 of 14 paragraphs · Previous · Next" (also `[` / `]`), at most 40 changed blocks then "Show N more changes"; worked out off the main thread. Shared `testdata/diff-blocks-cases.json`; `history-long-next-en.png` | feature/UI |
| WO-86 | Sync row: "N older versions kept · Show" opens a bounded list (50 newest, fixed-height scroll) with Use this / Dismiss, choices sync; the computer's name is written to the sync file so a version says where it came from; `general-sync-kept-<lang>.png` | feature |

Version: **3.9.0** (new features).

3.9.0 merged as PR 109 (Dec 20), after two CI build fixes (a merged-in local named `names` clashed with the folder listing on both apps).

## 3.10.0: Judge 15a fixes

Judge 15a scored 3.9.0 at macOS 8.64 / Windows 8.52 (`reviews/round-15a-judge.md`, orders in `work-orders/round-16.md`).

| Order | What changed | Kind |
|---|---|---|
| WO-89 | Sync row: the status line runs under the title and buttons (up to 3 lines, whole words), a Review… button opens kept versions, Windows shows a short folder path ("OneDrive › OpenTypeless") with the full path in the tooltip | UI fix |
| WO-90 | Ask card: the question wraps to 2 lines, an esc keycap replaces "Esc to close", scrolling keeps the card open, the answer follows its end while streaming; History's Answer shows commands monospaced with a Copy link; macOS Insert uses the ink fill; `hud-answer-live.png` | UI fix |
| WO-91 | Shorter German/French (and es/pt/ru) subtitles; Scratchpad long titles counted as expected; CI now fails a picture run on any new unexpected cut or broken word against the base branch's pictures (`trim_baseline.py`, `trim-allow.txt`) | fix/CI |
| WO-92 | Dismiss on a kept version never overrides a newer edit from the other computer; enabled buttons in pictures; Windows kept list shows 4 and keeps focus | fix |

Version: **3.10.0** (UI fixes).

## 3.11.0: the three held branches, then the project stops

Tyler (Dec 20): finish the branches that were left unmerged and ship them as 3.11.0, no new features, no new scoring.

| Order | What changed | Kind |
|---|---|---|
| WO-93 | History's long comparison: "‹ 2 of 5 ›" on the floating bar, so the navigation stays on screen while scrolling; the summary wraps | UI |
| WO-94 | Snippet variables ({date}, {time}, {weekday}, {clipboard}, {cursor}) filled in at insert time; the caret goes back to {cursor} after the paste | feature (built in round 16) |
| WO-74 | A long dictation's settled parts are cleaned up while still recording (from 60 s, not near the spend limit, at most 1 + 25 % stale requests); the split keeps parts of about 300 words from the start so early answers match the release split | perf |

WO-74 changes how transcripts of three or more parts (over ~600 words) are split, so the long-dictation eval (WO-73)
was built for this release (`eval/polish-long.json`, `--segmented` on both command lines) and Tyler ran it on his Mac on
Dec 20 with `google/gemini-3.1-flash-lite` ($0.05): 4 of 14 pass once four over-narrow checks are fixed, 0.99 s median.
In 10 of 14 one part went in as spoken (its fillers kept) because the per-part guards rejected its answer: "copied" 7,
"unrelated" 3, "answered" 1. That happens in the two-part cases too, whose split WO-74 leaves exactly as it was, so it
comes from the reference text around each part and its guards (on main before WO-74), not from the new split; WO-74
merged. Open for later: a part whose answer uses the start of the next part (a correction across the seam) is taken
for copying. Version: **3.11.0**.

3.11.0 merged as PR 111 (Dec 20). Its WO-94 was the core and insert-time part only; the editor side finished after it.

## 3.12.0: snippet variables in the editor

| Order | What changed | Kind |
|---|---|---|
| WO-94 (rest) | Variables show as tokens in snippet previews; the snippet editor has a "? Variables" list; Windows editor footer wraps its duplicate-trigger warning; `style-snippets-<lang>.png`; the first crowded snippet uses `{date}`; DESIGN.md and README mention variables | UI |

Version: **3.12.0** (UI addition).

## 3.12.1: a long dictation's part is cleaned up even when its answer leaned on the parts around it

Tyler (Dec 20, after 3.11.0; built on 3.12.0): bugs and improvements are welcome again, a version at a time. First, the open item from the
long-dictation eval: in 10 of 14 cases one part went in as spoken because its answer, given the ends of the parts around
it as reference, was rejected (copied 7, unrelated 3, answered 1). Now such a part is asked again on its own, as parts
were before they had a reference, and that answer goes through the guards as usual; the first one is billed with the
rest. A correction across the seam then stays in the next part, as spoken. Both apps (`SegmentedPolish.retriedAlone` /
`RetriedAlone`), with the tests changed to match; `--segmented` now writes each part's answer, and any set aside, to the
private output. Tyler ran the eval on this branch (Dec 20, flash-lite, $0.06): **11 of 14 pass** (was 1 of 14).
11 parts were asked again on their own, and none of them went in as spoken for the reference any more. Left: two
structured-layout cases where the part asked again came back as a compact list that keeps under 55% of the words
(summarised, the guard is right: it drops what the speaker said), and `long-en-standup` keeps a plan the speaker
withdrew. English kept 0.958 (was 0.996): "X of f" became "X(f)", "N plus one" "N+1", which is right; before, those
parts went in as spoken. Total p50 1.78 s (was 0.99 s): a part asked again waits for a second request. Version:
**3.12.1** (bug fix).

## 3.13.0: ask a follow-up

WO-88 (round 15). Ask pressed while an answer is on the card asks a follow-up: the request carries the conversation so
far (the newest 3 questions and answers, each answer cut at 2,000 characters, `AskCommand.earlierTurns` with shared
cases in `testdata/ask-followup-cases.json`) as earlier user and assistant turns before the question as ever. Asked with
no answer on the card, it starts afresh. The card shows "Following up: <first question>" above the question, and History
gives each follow-up a "Follow-up to: <first question>" chip (`askThread`, the first question's ID). The system prompt is
unchanged; an earlier question goes in its block without the reminder (`Prompts.askEarlierQuestion`). `eval/ask-cases.json`
gains 8 follow-ups (en, zh, de, fr; one with two turns before it), run with `--ask`; `hud-answer-followup.png` on both
apps. Version: **3.13.0** (feature).

## 3.13.1: one default clean-up model

WO-73 (was WO-57) asked for one OpenRouter default for onboarding and Settings. Onboarding set
`google/gemini-3.1-flash-lite`; Settings, a provider switch and a fresh install without onboarding started from
`google/gemini-3.8-flash`, which no eval has measured. Now both use flash-lite: it has the most checks passed and the
fastest p90 of the measured models, the current prompt and the hedge delay were tuned on it, and it is the model Tyler's
long-dictation runs used. Onboarding reads the provider defaults, so the two can't drift apart again; the reason is in
eval/README.md ("Default model"). Someone who never picked a clean-up model and set up OpenRouter without onboarding
moves to flash-lite. Both apps. Version: **3.13.1** (fix).


## 3.13.2: a long dictation's part asked again doesn't wait for a second request

Tyler (Dec 21) on 3.12.1's eval: latency is the app's lifeline, why did it go up? Only dictations over 400 words (parts)
changed: a part whose answer with the parts around it was set aside (copied, answered, unrelated) was asked again on its
own only after that answer had come back, so the dictation waited for two requests in a row. Total p50 went from 0.99 s
to 1.78 s with 11 parts asked again in 14 cases. Short dictations go in one request and were never affected.

Now each such part is also asked on its own 0.1 s after the request with its neighbours (so that one is ahead of it at a
provider that takes a few at a time). The first answer is used when it passes, and the second request is cancelled, or
never sent when the first was back within 0.1 s; when it's set aside or fails, the answer on its own is already there.
Not for a part whose answer was sent for while the speaker talked (`EarlyPolish.holds`), and not with a model on this
computer (Ollama, LM Studio), which answers one request at a time: those are asked again after, as before. Measured with
a fake provider that takes 1 s a request: a part asked again now lands in about 1.1 s instead of 2 s or more
(`aPartAskedAgainWaitsForOneRequestNotTwo` / `APartAskedAgainWaitsForOneRequestNotTwo`). A long dictation's fresh parts
cost about twice as much at release (a cancelled request isn't in Spend). Both apps. Version: **3.13.2** (fix).

3.13.2 also takes out code nothing used any more (both apps, no change in behaviour): AskCommand's maximum selection
length, VocabularyEntry.isPair, the Home heatmap's first-run caption (never set), and on Windows a settings row's
Below slot, Brand.OnInkBrush, UndoFootModel.CurrentId and TranscriptionLatency's delay getters. A sweep by name over
both apps found no more; design tokens that only one place reads stay, since both apps pin the same set.

## 3.15.0: Judge 15b batches A, B and C

Tyler (Dec 22): keep the loop going, batch changes into fewer CI runs. Judge 15b scored 3.13.2 at macOS 8.79 / Windows 8.63
(`reviews/round-15b-judge.md`, orders in `work-orders/round-17.md`, batches A–D).

| Order | What changed | Kind |
|---|---|---|
| WO-95 | A long dictation's extra (race) requests are billed, cancelled or unused alike, so Spend, Home's month and the limit count them; at most 4 extra requests at once; early clean-up's request keys built off the main/UI thread; History timing shows "extra requests: N". Shared `testdata/race-billing-cases.json` | fix |
| WO-96 | Pressing Ask for a follow-up keeps the card ("Listening…", earlier answer dimmed); a follow-up that ends without an answer brings the card back as it was; "Following up · question N"; `hud-answer-followup-listening.png` | UI fix |
| WO-97 | History Copy / ⌘C on a question copies the answer; footer "6 dictations · 1 question"; the follow-up chip selects the first question; Windows chip cut emoji-safe; Windows Get started ring has a track; snippet previews never cut inside a `{token}`; Variables list inserts at the caret | UI fix |

| WO-98 | Each setting has one home: clean-up strength only on Vocabulary & Style (Models links to it); the modes are one family on Home (Dictate, Ask, Edit selection, Translate, Live preview, Learn style, each with "›" to its settings); Ask tile in the popover/tray; Ask moved next to the dictation shortcut; Home's "How it works" shown once as one line after the first dictation | UI |
| WO-99 | History: filter chips by kind (All · Dictations · Questions · Edits · Translations · Files) with counts, Ask conversations shown as one thread under the answer, the page uses the window's width above 1300 pt; `history-conversation-en.png`, `history-filter-questions-en.png` | UI |

Batches A and B ship together in one CI run (Tyler asked for fewer, bigger runs). Race-billing tests were made
independent of runner speed after the first CI run (macOS x64 freezes ~28 s; the tests now count requests, not seconds).

| WO-100 | Sidebar regrouped: Home, History · Dictation (Keys & modes, Recording & text, Words, Style, Apps) · AI (AI providers = Providers + Models + Spending) · App (General); every setting keeps one home; old links, deep links, search titles, Fix buttons and notifications land on the new pages (`testdata/settings-page-cases.json`) | UI |
| WO-101 | Two columns only where the halves are peers (Keys & modes, Recording & text, General); Words, Style, Apps and AI providers are one centred column; CI checks column balance from `layout.txt` | UI/CI |

3.14.0 never merged on its own: its PR's macOS arm64 job got no GitHub runner twice, so batch C joined it and the
three batches ship as one release.

Version: **3.15.0** (UI regrouping, fixes).

## 3.16.0: Judge 16a fixes and structure

3.15.0 merged as PR 118 (Dec 22). Judge 16a scored 3.15.0 at macOS 8.88 / Windows 8.68 (`reviews/round-16a-judge.md`,
orders in `work-orders/round-18.md`, batches A and B shipped together in one CI run).

| Order | What changed | Kind |
|---|---|---|
| WO-103 | The sidebar fits at the minimum size: one quiet "Dictation" group label, shorter rows and footer, the footer on the sidebar's surface; CI checks `sidebar.txt` (last row over the status chip) | UI fix/CI |
| WO-104 | Panel's Ask "Set a key" and Fix land on their row; search titles the permission rows ("Microphone permission"); the result path never breaks inside a page name; snapshots measure folds closed (Links open only for `links-*`); History's follow-up chip and "in all" foot | fix |
| WO-105 | Keys & modes has one Modes section (Ask, Edit selection, Translate, Live preview, Learn my style, options folded under each row); Finish and send gathers the send keys; General gains Links and About & diagnostics; Ask may be a lone right-hand modifier | UI |
| WO-106 | Home uses a wide window (centred 1200 column, modes 3 × 2 in the column (six across withdrawn: it cut German and French)); the menu-bar panel's tiles are Home's list in Home's order | UI |
| WO-107 | AI providers is shorter: a spend line under the title linking to Spending, "Add a provider" folded with its count | UI |
| WO-108 | Onboarding's last step points to the other modes ("More: Ask · Translate · Edit selection", set up in Keys & modes) | UI |
| WO-109 | History counts and filters once per change, not per redraw (`HistoryListMemo`, both apps) | performance |

Merged with the Links fold kept on General (WO-105) and closed by default in the snapshots (WO-104); the sidebar's
"Report an issue" tooltip now points to About & diagnostics.

Version: **3.16.0** (UI changes and fixes).

## 3.17.0: Judge 16b fixes and auto-finish after a pause

3.16.0 merged as PR 119 (Dec 22). Judge 16b scored 3.16.0 at macOS 9.05 / Windows 8.82 (`reviews/round-16b-judge.md`,
orders in `work-orders/round-19.md`, batches A, B and C shipped together as one release).

| Order | What changed | Kind |
|---|---|---|
| WO-110 | Mode rows stack when the line beside their control would get under 240 (`RowFit.lineMin`); recorder chips keep their size | fix |
| WO-111 | One name for a translation target: a shared 9 × 9 table names it in the app's language, kept whole after "→", on the panel, Keys & modes, Links and Home | fix |
| WO-112 | Onboarding's last line wraps, centred, between whole pieces; its link is an accent link; side-after keycaps on two lines | fix |
| WO-113 | Cuts the probes missed (measured sidebar width, French "80 %", stat figures); CI checks `squeezed.txt` and `clipped.txt` | fix/CI |
| WO-114 | History reads at the minimum size: a compact list, then one pane at a time with "‹ History" | UI |
| WO-115 | Hands-free ends itself after a pause (Off · 2 s · 3 s · 5 s, default Off): "Finishing…" and a closing ring in the last second, speaking again keeps recording | feature |

Merged with Home's Translate tile naming its target as the panel does (`chordCaption` with the localised name), and
WO-113's temporary `trim-allow.txt` lines for WO-110 removed now that WO-110 is in.

Version: **3.17.0** (new feature: hands-free ends itself after a pause; UI fixes).

## 3.18.0: Your own modes, and judge 17a fixes

3.17.0 merged as PR 120 (Dec 22). Judge 17a scored 3.17.0 at macOS 9.20 / Windows 8.96 (`reviews/round-17a-judge.md`,
orders in `work-orders/round-20.md`, batches A, B and C shipped together as one release).

| Order | What changed | Kind |
|---|---|---|
| WO-116 | `sharedReuseCases` counts the parts sent early (by route), waits until the fake server is quiet, and fails on a timeout | fix (CI) |
| WO-117 | The macOS performance budgets are their own test target (`TypelessCorePerfTests`); only it and TypelessCore are optimised, and the build is timed | fix (CI) |
| WO-118 | macOS checks a probed text against the picture's sides again, only for probes that are shown and frames in the picture | fix (CI) |
| WO-119 | Windows onboarding: the link in the system's link colour, the gesture lines as wide as their card | fix |
| WO-120 | Apps names a spoken language in the app's language ("英语", "Englisch"), native names in the list | fix |
| WO-121 | Windows: AI providers' title gap (the empty spend line collapsed), Maximum recording's compact number box | fix |
| WO-122 | Scratchpad's list 256 wide; the long answer fades at its scrolled edges; Windows' "Finishing…" a notice of its own; the finishing ring in the level bars' colour | UI |
| WO-123 | The modes family has one layout: its rows stack together or not at all, every switch in one column | UI |
| WO-124 | Your own modes, the engine: up to 6 named instructions on keys ⌃⌥1–6 (Ctrl+Alt), sent as data, falling back to the clean-up | feature |
| WO-125 | Your own modes, the screens: Keys & modes rows and "+ New mode" with starters, Home tiles, the panel's "Your modes · N", History's chip, search | feature + UI |

Merged with A's WO-118 self-test reverted, the three stale `onboarding-fr-4.png` lines in `trim-allow.txt` removed
(WO-119 fixes them), Windows' `hud-finishing.png` cut to the window's region (the capsule and "Finishing…" apart, as on
screen; the other HUD pictures unchanged), and the macOS Scratchpad snapshot fallback at the new sidebar width.

Version: **3.18.0** (new feature: your own modes; UI fixes).

## 3.19.0: A mode per app, redo as a mode, and judge 17b fixes

3.18.0 merged as PR 121 (Dec 22). Before it merged, CI timing failures on the en-US leg loosened three test limits
(RaceBilling, CleanupDiff, WriteQueue); WO-129 takes those back. Judge 17b scored 3.18.0 at macOS 9.27 / Windows 8.98
(`reviews/round-17b-judge.md`, orders in `work-orders/round-21.md`). Batches A, B and C ship together as one release.

| Order | What changed | Kind |
|---|---|---|
| WO-126 | macOS side check back on, scoped to the page or onboarding step in each picture and to texts laid out for it | fix (CI) |
| WO-127 | Every squeezed and clipped line needs an allowance, stale allowances are listed, and an ink check fails pictures whose text area is empty (both apps) | fix (CI) |
| WO-128 | The perf build compiles only TypelessCore and the budgets (`macos/PerfBench`); timeout back to 6 minutes | fix (CI) |
| WO-129 | Timing tests run outside the coverage run with their original limits; `WriteQueue.Flush` writes on its caller's thread instead of waiting on the pool | fix |
| WO-130 | Windows: a long Ask answer is drawn again (the fade is two overlays, not a text brush) | fix (regression) |
| WO-131 | Windows multi-line boxes keep their line breaks (`AcceptsReturn` before `Text`); opening a fold never saves; a Linux guard test | fix (data) |
| WO-132 | Home's mode grid spans the column, up to 4 equal columns, full rows first | UI |
| WO-133 | "Your modes · N of 6" is its own section; Keys & modes columns balance; highlights include the icon; the macOS instruction editor fades at its edges | UI |
| WO-134 | The HUD badge cuts at a word ("Förmliche…"); Windows onboarding's gesture lines use the card's width | fix |
| WO-135 | A mode per app: Apps › an app › Mode runs one of your modes on the dictation key in that app | feature |
| WO-136 | Redo a past dictation as one of your modes (History and panel menus, `redo-last?mode=`); every redo keeps the text it replaced | feature |

Merged with `MultilineTextBoxTests`' AppsPage exception removed (WO-135 fixes it) and the ink gate on for Windows too.
A's WO-126 self-test proved the side check on the first run (its line showed in macOS `clipped.txt`, scoped to
onboarding-4) and is reverted; the `onboarding-fr-4.png` allowance, stale on both apps after WO-134, is deleted. The
first run was green on every job; the perf build took 98 s (it was 253 s). The run after the clean-up (29d889c2) was
green except macOS arm64, which got no runner twice (0 steps, cancelled after 15 minutes); arm64 built the same app code
green on 17c41508. Checked in the pictures: Windows' long answer is drawn, the sample Outlook profile reads "Email
reply · …" in the seeded scenarios, the German badge reads "Förmliche…", and Home's modes fill the wide column.

Version: **3.19.0** (new features: a mode per app, redo as a mode; UI fixes).

## 3.20.0: Kept versions, modes on files, a mode ahead of time, and judge 18a fixes

3.19.0 merged as PR 122 (Dec 22). Judge 18a scored 3.19.0 at macOS 9.30 / Windows 9.18 (`reviews/round-18a-judge.md`,
orders in `work-orders/round-22.md`, batch reports in `reports/round-22{a,b,c}.md`). Batches A, B and C ship together.

| Order | What changed | Kind |
|---|---|---|
| WO-137 | A mode's instruction box grows with its text, 4 to 12 lines; Windows fades and pads its edges | UI |
| WO-138 | Onboarding's last step names Your modes (a link to Keys & modes › Your modes) and sits centred above its button | UI |
| WO-139 | Home's Activity grid sits under its title and sizes from the card's height as well as its width | UI |
| WO-140 | The screenshots job replaces only the platforms it has; the cut baseline falls back to the newest `pr-*` folder | fix (CI) |
| WO-141 | Under a mode, Apps says what runs and what applies "If the mode can't run"; the app's preferences go with the mode as data | fix + UI |
| WO-142 | Redo keeps up to 3 earlier versions, each with Copy and "Use this version"; old `redoneFrom` records load | feature |
| WO-143 | List previews join after a comma or colon with a space ("Hi Dana, Thanks…") | fix |
| WO-144 | A mode's request starts when the speaker pauses; if it fails, the clean-up starts at once | performance |
| WO-145 | Run one of your modes on a transcribed file (up to 60,000 characters) | feature |
| WO-146 | New pictures `apps-mode-en.png` and `history-redone-en.png`, with an ink band | CI |

Merged with WO-141's preferences wired into the one place every mode's request is built (`CustomModes.route(…,
appPreferences:)`, from `customRoutes`' `dressed`), with a test on both apps that they ride after the instruction and that
a profile with none sends the same message as before.

Version: **3.20.0** (new features: kept versions, modes on files; UI fixes; performance).

3.20.0 was not released on its own: PR 123's run was green except macOS arm64, which got no runner (three tries), and
Tyler asked for several rounds per CI run. It ships inside 3.21.0.

## 3.21.0: Context and a model per mode, subtitles, timed exports, and two code-review rounds

Two rounds judged from the code, without pictures or scores (`reviews/round-18b-judge.md` → `work-orders/round-23.md`,
`reviews/round-19a-judge.md` → `work-orders/round-24.md`; batch reports `reports/round-23{a,b,c}.md`, `round-24{a,b,c}.md`).
Rounds 22, 23 and 24 share one CI run.

| Order | What changed | Kind |
|---|---|---|
| WO-147 | Transcribing a file again keeps the text it had as an earlier version | fix |
| WO-148 | A mode request that failed during a pause is sent again at release | fix |
| WO-149, WO-158 | A mode on a file is limited by estimated tokens (24,000), gets time that fits its length, and says why when it's cut off or too slow | fix |
| WO-150 | History: no empty ⋯ menu, "Use this version" waits for a running redo, long versions scroll in a box | fix |
| WO-151 | Each platform's pictures keep their own time in the CI baseline | fix (CI) |
| WO-152 | A mode can take the selected text or the clipboard as context | feature |
| WO-153, WO-159 | SRT and VTT subtitles from a transcribed file; short cues join and no cue drifts more than 1 s past its part | feature |
| WO-154, WO-160 | The panel lists your modes with their keys, says what the app in front runs, and fits the screen | UI |
| WO-155, WO-157 | At most 3 mode requests ahead of time per dictation, none before the mode's context is in; the context is read once | performance, cost |
| WO-156 | New picture `keys-custom-mode-context-en.png` | CI |
| WO-161 | Each mode can use its own model | feature |
| WO-162 | Export a transcribed file as text or Markdown with timestamps | feature |
| WO-163 | History's ⋯ menu has one Export submenu | UI |
| WO-164 | Long kept versions draw from a short preview while folded | performance |

At the merge, the screenshots job also learned to take the Intel job's macOS pictures when arm64 made none. After the
first run: the macOS suites that time a fake server run by themselves (`scripts/test.sh`), the panel shows whole mode
names, and "CI passed" no longer waits for an arm64 Mac GitHub has no runner for, when everything else passed (Tyler's
choice; a release tag still needs both Macs).

Version: **3.21.0** (new features and UI fixes; includes 3.20.0).

3.21.0 was scored after its merge by judge 19b: macOS **9.27**, Windows **9.13** (`reviews/round-19b-judge.md`). The small
loss came from a crowded Keys & modes, and from a mode's own model that the backup usually beat.

## 3.22.0: Clearer pages, a mode's own editor, and Try it

Two rounds in one CI run. Round 25 came from judge 19b's scores (`work-orders/round-25.md`), and round 26 from a review of
round 25's code and of the pages no recent round had touched (`reviews/round-20a-judge.md` → `work-orders/round-26.md`).
Batch reports: `reports/round-25{a,b,c}.md`, `round-26{a,b,c}.md`.

| Order | What changed | Kind |
|---|---|---|
| WO-165, WO-166 | A mode's own model answers, with the backup only for a failure, and it belongs to its provider | fix |
| WO-167 | A redo can be stopped with ✕, ■ or Esc | fix |
| WO-168 | Messages, README and FAQ name today's pages and features | fix, docs |
| WO-169 | Keys & modes: the keys on the left, one Modes card on the right | UI |
| WO-170, WO-171 | A mode opens in its own full-width editor, with the apps it runs in and a searchable model picker | UI |
| WO-172 | Home's Activity fills its card | UI |
| WO-173 | An open app shows its four main settings, the fallback ones in one line | UI |
| WO-174 | History shows what changed first and remembers whether it's open | UI |
| WO-175 | Windows' panel is as tall as its content | fix |
| WO-176 | CI sees a panel cut at its side and a blank row, and Intel measures performance too | CI |
| WO-177 | The mode editor keeps each field by itself, so a taken name no longer loses the instruction | fix |
| WO-178 | Try it: a mode or a clean-up setting on your own last dictation, with no record kept | feature |
| WO-179 | Words is one list; removing a learned word really forgets it | UI, fix |
| WO-180 | Style's example is a finished sentence, and a snippet's fields have names | UI |
| WO-181 | AI providers has four sections, and a missing key is pasted in the banner | UI |
| WO-182 | The panel keeps one height, French's hint is readable, clean-up strength takes one click | UI |
| WO-183 | Onboarding: an honest sample, one frame for every step, a way on without a key | UI |
| WO-184 | General and Recording & text tidied, Windows' number boxes included | UI |
| WO-185 | Scratchpad: search, day groups and a note's length | feature |

At the merge, Windows' Scratchpad editor went back from a rich edit box to a plain text box: 4 px of line spacing weren't
worth changing how typing, undo and input methods work there.

Version: **3.22.0** (UI fixes and features).

3.22.0 was scored on its pictures by judge 20b: macOS **9.38**, Windows **9.20** (`reviews/round-20b-judge.md`), with nothing
that had to be fixed before it. Its last CI runs also fixed checks that measured the runner more than the app: a first-token
wait and an early clean-up's wait on Intel, a panel photographed while it grew, and a time limit for the biggest snapshot
scenario.

## 3.23.0: Dictate is a mode, modes know you, and examples teach them

Two rounds in one CI run. Round 27 came from judge 20b's list (`work-orders/round-27.md`), and round 28 from its proposal for
the structure (`work-orders/round-28.md`). Batch reports: `reports/round-27{a,b,c}.md`, `round-28{a,b,c}.md`.

| Order | What changed | Kind |
|---|---|---|
| WO-186 | About me: your name, how you sign off and what you do, for your modes and Ask | feature |
| WO-187 | Try it shows its result in a box with Copy, the cost and what clean-up changed; the editor names its mode | UI |
| WO-188 | New mode offers the examples in a chooser, and modes can be put in order | UI, feature |
| WO-189 | The model picker shows names, makers and prices, and the models used lately | UI |
| WO-190 | Word lists stay quick with 1,000 words, and there is one count | performance |
| WO-191 | Windows: the capsule's ring starts at the top, long texts end in a fade, trimmed texts end in "…" | fix |
| WO-192 | Quiet text is readable: at least 4.5:1 everywhere, held by a test | UI |
| WO-193 | Recent comes first in the panel, chevrons stand in one column, French has one apostrophe | UI |
| WO-194 | Dictate is the first mode, and every mode opens the same kind of page | UI structure |
| WO-195 | Up to three examples teach a mode, also straight from Try it | feature |
| WO-196 | Up to 20 words that must be right go first to the speech model | feature |
| WO-197 | History lays a long text out once per width; CI measures each picture's time | performance, CI |
| WO-198 | Round 27 read again before its first build: a compile error and a late picture fixed | fix |

WO-197's 10 to 30 s in CI were the snapshot run's own: a stack sample showed it tearing down dozens of finished pages at
once. The app didn't stall there.

The first CI runs found a crash that wasn't new, only met for the first time. Every time the recording capsule's window or the
tray menu's was made, the Windows App SDK released its title bar's buttons twice (microsoft/WindowsAppSDK, issue 6981, open).
The write to freed memory mostly went unnoticed; here it ended the app as it quit. My first fix (the border and the title bar
taken off in one step instead of two) was wrong, and the new CI check said so: `run_snapshots.py --page-heap` runs a scenario
that stops at such a write wherever it is. A small probe then ran eight ways of making such a window on a real Windows: the one
that fails is `SetBorderAndTitleBar(false, false)` itself, and the SDK's presenter for context menus doesn't. Both windows use
that now.

A second one was behind it, and it's the one that ended the app: the panel, the capsule, the Ask card and the tray menu's window
were only ever hidden, never closed, and what they hold was told of the shutdown after it was freed. The app closes them before
it exits now. Nothing was lost by it: everything is saved before that point.

Judge 21 (`reviews/round-21-judge.md`) scored it **macOS 9.41, Windows 9.27** (3.22.0: 9.38 and 9.20) and had two things
fixed before the merge. A sync folder took the mode off an app's profile (since 3.19.0): it's kept now, and one lost earlier
comes back at the first sync. And Return in the model picker saved a short name as it was typed: it takes the model meant.

Version: **3.23.0** (new features and a clearer structure; no setting is gone).

## Round 29 and 30 (Dec 23, 2026): 3.24.0

Two rounds, one version, one CI run. Orders: `work-orders/round-29.md`, `work-orders/round-30.md`.

| WO | What | Kind |
|---|---|---|
| WO-199 | Your modes, with their examples and their order, go through the sync folder; keys stay on each computer | feature |
| WO-200 | A star at the start of every word, a click away | UI |
| WO-201 | Every mode's page opens on what you say and what you get | UI |
| WO-202 | New mode says what each example gives; a mode can be duplicated; Meeting notes separates decided from discussed | feature |
| WO-203 | Examples keep your greeting and sign-off; a half-filled one says it isn't used | fix |
| WO-204 | An empty field's example no longer looks typed; prices with two decimals; a shorter panel | fix |

| WO-205 | A mode's answer is looked at before it goes in: a wrapper comes off, a missing number is named; no word is changed | text quality |
| WO-206 | Quality has a number that needs no key: 64 made-up recordings through our own steps, 58 exactly right | quality, CI |
| WO-207 | 1 to 6 pick another mode while you speak, 0 goes back; the capsule names it | feature |
| WO-208 | What you wait for is measured in CI: release to request, last token to paste, Settings, Words, History (report only at first) | performance, CI |
| WO-210 | Empty places say what comes; Home offers "Teach a mode" once | UI |
| WO-212 | Round 29 read again before its first build | fix |

The quality bench paid for itself on its first run: joining two parts lost a space after "¿" ("listo.¿Lo") and doubled a mark
("Friday.,"), and clean-up's tidying took code fences off a mode that was asked for code. All three are fixed. Six recordings
still come out wrong and stay counted; a clean-up that opens with "Here is the cleaned text:" is the likeliest of them.

Found on the way: two computers that each kept a different older version of the same thing handed them back and forth at every
sync. They agree on the newest now.

3.23.0's last CI run was stopped with everything passed so far: an Intel Mac takes 32 to 35 minutes and the job's limit was
35. It's 55 now; each step keeps its own.

Version: **3.24.0** (new features; no setting is gone).

Judge 22 (`reviews/round-22-judge.md`) scored 3.24.0 **macOS 9.48, Windows 9.34** (3.23.0: 9.41 and 9.27), without a must-fix. CI's
first measurements: a dictation's own waits are far inside their budgets (Windows 2.8 ms and 0.3 ms at the 95th percentile, macOS
4.9 and 1.5); Words with 1,000 words took Windows 471 ms to open, against 150 wanted.

## Round 31 and 32 (Dec 23, 2026): 3.25.0

Orders: `work-orders/round-31.md`, `work-orders/round-32.md`.

| WO | What | Kind |
|---|---|---|
| WO-209 | Settings for a website, read only while there is one and never kept; its Return is pressed only on that site still | feature |
| WO-213 | "Here is the cleaned text:" and quotation marks round a clean-up no longer land in the text | text quality |
| WO-214 | Spacing decided in one place: Japanese without, Chinese beside Latin with | text quality |
| WO-215 | Long lists build only the rows near the view; macOS' window is measured too | performance |
| WO-219 | The check of a mode's answer stays silent when in doubt, names what's missing, and a click shows it | text quality |
| WO-221 | Hands-free ends at the press again, also with modes set up | performance |
| WO-223 | Judge 22's small list; prompts, "?" and one-line texts are now measured in the pictures | UI |

The quality bench: the first 64 recordings went from 58 to 63 right; with 20 new ones it's 83 of 84.

`research/4.0/` has pictures of what 4.0.0 would look like (WO-216 to 218): Modes as one view, six entries in the sidebar, one
look. The owner decides on them.

Version: **3.25.0** (new features; no setting is gone).

## Round 33 (Dec 24, 2026): 4.0.0, the last of the loop

The owner said yes to the pictures in `research/4.0/`, and asked to stop after this version. Orders: `work-orders/round-33.md`.

| WO | What | Kind |
|---|---|---|
| WO-217 | Six places instead of nine: Home, History, Modes, Words, Apps, Settings; every older link, name and search result leads on | structure |
| WO-216 | Modes as one view: the list on the left, the mode on the right, Try it for all five kinds, the order by dragging, "Asked lately" | structure |
| WO-218 | One look: the stage (what you say, what you get), cards by light, Home, Words beside You, AI providers as the way your voice takes | UI |

CI's first pictures found: Windows closed as the list of modes was shown a second time (an element with two parents); Home's strip of
modes on macOS scrolled with nothing to say so (it takes a second line now, as Windows); Apps stood on edges of its own.

A read of the code before release found: a mode on macOS' Home opened the mode chosen last rather than itself; a snippet being
written was lost as the window was made wider or narrower; "‹ Modes" in a small window left a key being recorded; and a few
smaller ones on both. All fixed.

Not done, and open for later: speakers in files (WO-222, needs a provider), the Ask bench (WO-102, needs a key), corrections per 100
words by model (WO-220), Home's figures as a picture (WO-224), the first week (WO-225).

Version: **4.0.0** (the whole interface; no setting and no feature is gone).
