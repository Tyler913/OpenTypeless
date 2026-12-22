# Round 16b judge: 3.16.0 (main `53e13a01`, PR 119), both apps

*Judge 16b, 2026-12-22. Pictures: the `ci-screenshots` branch, `pr-119/{macos,windows}/…`. Its `SOURCE.txt` is commit
`a65d82f5` (run 51004438672), the last commit of PR 119 (`53e13a01` is the merge). I read both `summary.md` files and
the `sidebar.txt` / `layout.txt` of en-light. I looked at these pictures on both apps:*
- *`default-*-keys` in en, de, fr (light) and zh (dark); `narrow-de-keys`, `narrow-fr-keys` (macOS dark), `wide-en-keys`,
  `keys-modes-open-en`, `shortcut-ask-set-de`, `bottom-de-keys`;*
- *`default-en-{home,general,ai}`, `default-de-recording`, `default-en-words` (dark), `default-fr-style`,
  `default-fr-apps` (macOS dark), `crowded-en-{words,apps}`, `bottom-en-{ai,words}`, `narrow-fr-ai`, `links-fr`
  (macOS light, Windows dark);*
- *en-light-used: `wide-en-home`, `default-en-{ai,history}`, `narrow-en-history`, `narrow-de-history-long`,
  `history-conversation-en`, `history-filter-questions-en`; `narrow-de-home` (dark);*
- *`onboarding-*-4` in en, de, fr, zh; `popover-en`, `popover-de` (dark), `popover-zh-{ask,recording,processing}`;
  `search-de`; `scratchpad-en` (dark);*
- *the HUD set (`hud-answer`, `-long`, `-followup`, `-error`, `-spending`, `-preview`, `-nosound`, `-learned`) in de-light
  (Windows) and fr-dark (macOS).*

*I read the code at `claude/judge-16b` (= main, 3.16.0). Local checks:*
- *`dotnet test windows/tests/TypelessCore.Tests`: 744 passed, 9 skipped, 0 failed.*
- *`python3 i18n/check.py`: 1057 strings, 7 languages, 0 problems.*
- *`New cut lines`: "none" on both apps, against `main` (2ab72bf9). Every unexpected `trimmed.txt` and `wordbreaks.txt`
  count is 0. As the issues below show, that's because the probes don't reach every cut, not because there are none.*
- *WO-102 (the Ask eval) still hasn't run, so Ask answers have still never been measured.*

The scale is the same as 13a–16a. A 10 is better than anything on the market, and a 5 is the average competitor. Scores
are conservative: a score drops for anything the owner would see in a week of daily use. Δ is against **16a** (3.15.0),
and the rows are the same.

## Scores (3.16.0 vs 16a)

| Module | macOS | Δ | Windows | Δ | Main evidence |
|---|---|---|---|---|---|
| Home | 9.0 | +0.25 | 8.75 | +0.25 | **Better:** at 1600 Home uses a centred 1200 column, so the hero, stats and Recent fill the window (`*/en-light-used/wide-en-home.png`). Ask's "Set a key" has lost its second "›". **Still:** six-across modes was reverted on purpose in 3.16.0 (`HomePage.swift:37`, it cut German and French), so at wide the tiles are 3 × 2 and 390 pt wide, with the name at one end and the chevron about 300 pt away. On macOS, `narrow-de-home` cuts the speed unit to "Wörter/M…" |
| Recording & text + General | 9.0 | +0.25 | 9.0 | +0.25 | SF-2 and SF-3 are closed. General has Links and About & diagnostics, at 359 / 392 px (`windows/en-light/layout.txt`). "Press Enter after inserting" sits under the Send key in Finish and send, with the line "When you end with the send key, it's pressed instead" (`*/en-light/default-en-keys.png`) |
| Keys & modes | 9.0 | +0.25 | 8.5 | 0 | **Better:** one Modes section in Home's order and with Home's names, each mode with its glyph, line, chord, switch and fold. Ask has Common keys (`*/en-light/default-en-keys.png`, `keys-modes-open-en.png`). **Windows MF-1:** Translate's line is squeezed into a column about 70 px wide, one word per line: "Sprich / in / jeder / Sprache; die / Übersetzung / wird / eingefügt" (`windows/de-light/default-de-keys.png`). French is seven lines (`windows/fr-light/default-fr-keys.png`). Ask and Edit selection wrap to 3 lines. **macOS:** in French, More shortcuts' chips are cut to "Non…" (`macos/fr-light/default-fr-keys.png`, MF-3) |
| Words + Style | 9.5 | 0 | 9.5 | 0 | Unchanged and good. Both lists are bounded with 60 terms (`crowded-en-words.png`) |
| Apps | 9.0 | 0 | 8.5 | 0 | Unchanged. The crowded list is bounded, and has search (`windows/en-light/crowded-en-apps.png`) |
| AI providers: keys | 9.25 | +0.25 | 8.75 | +0.25 | SF-5 half closed: "Add a provider" is one folded row, "14 more providers · OpenAI · Groq · SiliconFlow · …" (`windows/en-light/bottom-en-ai.png`). The page is about 2 screens instead of 2½. On Windows the gap between the title and the key banner is about 65 px, against about 40 pt on macOS (`default-en-ai.png`) |
| AI providers: models & spend | 9.25 | +0.25 | 8.75 | +0.25 | The spend line is under the title: "This month $0.41 · No limit ›" (`windows/en-light-used/default-en-ai.png`), and it's hidden while there's no spend |
| History | 9.5 | 0 | 9.5 | 0 | 16a's nits are closed: no "Follow-up to" over the conversation, "3 questions · 111 KB in all" under a chip (`macos/en-light-used/history-filter-questions-en.png`). **Still:** at the minimum size the list takes 260 px and the reading pane 270 px, so a Chinese dictation runs about 10 characters a line (`windows/en-light-used/narrow-de-history-long.png`) |
| Scratchpad / panel / search / **sidebar** | 8.75 | +0.75 | 8.75 | +0.75 | **MF-1 and MF-2 from 16a are closed.** All nine pages fit over the chip at 860 × 540 / 844 × 531 in every language (`sidebar.txt`, `*/de-light/narrow-de-keys.png`). Windows' "Dictation" label is small and grey. macOS search wraps only at " › " (`macos/de-light/search-de.png`). **New/remaining:** at the minimum size the macOS sidebar cuts "Enregistrement et te…" (`macos/fr-dark/narrow-fr-keys.png`). Windows' panel breaks "英 / 语" inside the word (`windows/zh-dark/popover-zh-ask.png`), and macOS' leaves "→" at the end of a line ("Fn + ⇧ → / Englisch", `macos/de-dark/popover-de.png`) |
| Onboarding | 8.5 | +0.25 | 8.25 | 0 | **Better:** the last step says "More: Ask · Translate · Edit selection — Set them up in Keys & modes ›" (`*/en-light/onboarding-en-4.png`). **Windows MF-2:** in French the line is wider than the window and clipped on both sides: "lus :" on the left, and the "›" is gone on the right (`windows/fr-light/onboarding-fr-4.png`). On Windows the link is plain text, not accent-coloured as on macOS. In German and French the keycaps "Alt rechts" / "Alt droite" fill the cap edge to edge (`windows/de-dark/onboarding-de-4.png`) |
| HUD | 9.25 | 0 | 9.25 | 0 | Unchanged and good. Nit: French "80 / %" breaks between the number and the sign (`macos/fr-dark/hud-spending.png`) |
| Performance | 9.25 | +0.25 | 8.5 | +0.25 | WO-109 holds: History counts and filters through `HistoryListMemo` (`HistoryKinds.swift` / `.cs`) when the records, search or chip change, not on every body update. Latency still isn't measured (WO-102) |
| Accuracy / LLM quality | 7.75 | 0 | 7.75 | 0 | Unchanged. WO-102 hasn't run |
| Feature completeness | 9.75 | 0 | 9.75 | 0 | Nothing new for users in 3.16.0. It was a structure release. See "Competitors" for what's worth adding |

Averages: macOS **9.05** (16a: 8.88, +0.17), Windows **8.82** (16a: 8.68, +0.14).

## What improved since 16a

- **The sidebar fits, and it's quiet** (WO-103). "Dictation" is the only label. Windows' label is a caption in
  secondary colour. The footer has the sidebar's surface. `sidebar.txt` and the CI check now guard it at every size and
  in every language.
- **Keys & modes is the modes family** (WO-105). It's the biggest structural win of the round: the same six modes, in
  the same order and under the same names as Home, one row each, with options folded under the row.
- **Finish and send** puts the two send keys together and says which one wins. That was 16a's only "two homes for one
  job" problem.
- **General is a real App page** with Links and About & diagnostics.
- **AI providers is shorter**, and spend is visible at the top (WO-107).
- **Home at wide** (WO-106), the **onboarding hand-off** (WO-108), and **History memoised** (WO-109).
- **The small landings hold** (WO-104). The panel's Ask "Set a key" and Fix land on their row. Search titles the
  permission rows "Microphone permission" etc. (`search-de.png`: "Mikrofonberechtigung").

## Does the structure hold with long content?

**Mostly. Where it doesn't, it's always the same pattern:** a row of fixed-width things (chord + language + switch +
chevron; a recorder chip; a line of inline links; a sidebar row) takes its full width first, and the text gets whatever
is left, however little.

- `RowFit.stacks` (`RowFit.swift:61`, `RowFit.cs:80`) checks only the **title**: "Übersetzen" fits, so the controls stay
  beside it, and the **line** under the title is left about 70 px. macOS gets away with it because its chord is shorter
  ("Fn + ⇧" vs "Alt rechts + Shift"), not because its rule is better. In German, macOS' Ask line already wraps to three
  lines (`macos/de-light/default-de-keys.png`).
- The macOS `ShortcutChip` has no `fixedSize`, so in a narrow right column it's the chip that gives: "Non…"
  (`ShortcutPage.swift:941-972`).
- Windows' onboarding "More" line is a horizontal panel that doesn't wrap, so it clips.
- None of these appear in `trimmed.txt` or `wordbreaks.txt`. Those probes cover settings rows' titles, tiles and
  previews. They don't cover a line wrapping to one word per line, a button's label, the sidebar's rows, a stat's unit,
  or a panel wider than its window. **The CI gate needs a "squeezed" check** (WO-113), or the next language or long chord
  will bring these back.

**Bounded lists:** every list is bounded: vocabulary, learned terms (about 7 rows), snippets, apps (with search),
providers (folded, with a count), Links (a fold of 10), History (a list with its own scroller), the HUD's long answer (a
scroller). Nothing grows without limit.

## Issues ranked by impact

1. **MF-1 (Windows): Keys & modes › Modes squeezes each mode's line into a word-wide column.**
   - Translate in German is 7 lines of one or two words, and in French 7 lines (`windows/de-light/default-de-keys.png`,
     `windows/fr-light/default-fr-keys.png`). In English it's "Speak / any / language; the / translation / goes in"
     (`windows/en-light/default-en-keys.png`).
   - Ask and Edit selection are 3 lines in German. It's the same at 1600, because the page stays at 960 and Modes is in
     the left column (`windows/en-light/wide-en-keys.png`).
   - This is the page's main section, and it reads worst exactly where it matters.
   - **Fix (WO-110):** stack on the line's need too, as well as the title's. When the line would get less than
     `RowFit.lineMin` (about 240 px / pt, a shared constant), the chord, switch and chevron go under the title and line,
     at the text's leading edge. On both apps, through the shared `RowFit` and its cases. macOS already stacks Common
     keys this way (`macos/de-light/default-de-keys.png`, "Häufige Tasten").
2. **MF-2 (Windows): onboarding's last step clips its "More" line in French, and its link isn't a link.**
   `windows/fr-light/onboarding-fr-4.png`: "lus : Demander · Traduire · Modifier la sélection — À régler dans Touches et
   modes" with both ends cut. The Keys & modes link is in the body colour on Windows, while macOS draws it as a link in
   the accent colour. **Fix (WO-112):** a wrapping line, centred, with the link a `HyperlinkButton` in the accent colour
   that keeps "›" with its last word.
3. **MF-3 (macOS): More shortcuts' recorder chips are cut in French**: "Non…" for "Non défini"
   (`macos/fr-light/default-fr-keys.png`, the same in fr-dark). The chip shrinks before the title wraps.
   **Fix (WO-110):** `ShortcutChip` keeps its size (`.fixedSize()`), and the title wraps.
4. **Language names are in their own language inside sentences** (both apps).
   - Links: "Traduire la dernière dictée en English" (`*/fr-*/links-fr.png`).
   - Keys & modes' chord: "→ English" in German and French (`*/de-light/default-de-keys.png`).
   - Meanwhile the macOS panel says "→ Englisch" and Windows' says "→ 英语" (`popover-de.png`, `popover-zh-ask.png`).
   - So one target has two names on two surfaces. `chosenLanguage` / `Target` use `nativeName` on purpose, and that's
     right **in the picker's list** (as macOS' language menus do), but not in a sentence or a chord.
   - **Fix (WO-111).**
5. **Cuts the probes don't see** (macOS mainly).
   - The sidebar's "Enregistrement et te…" at the minimum size (`macos/fr-dark/narrow-fr-keys.png`).
   - Home's speed unit "Wörter/M…" (`macos/de-dark/narrow-de-home.png`).
   - Windows' panel breaks "英 / 语"; macOS' panel leaves "→" at a line end.
   - French "80 %" splits at the space (HUD spending).
   - **Fix (WO-113):** the fixes, plus the squeezed / clipped probes in CI.
6. **History at the minimum size reads in a 270 px pane** (both apps). The list keeps 260. At the minimum, the list
   should narrow to 220 and the pane take the rest, or the list should give way to the pane with a back chevron, as Mail
   does at small widths (`windows/en-light-used/narrow-de-history-long.png`). (WO-114)
7. **Home's mode tiles at wide are 390 wide for two short lines** (`*/en-light-used/wide-en-home.png`). Not wrong, but
   loose. Cap a tile's width at about 320, and centre the grid in the column, or keep the chevron and switch next to the
   text. Low priority (folded into WO-113 as an option, not required).
8. **Small:** the Windows AI providers title-to-banner gap (65 px vs 40 pt), and the German / French keycaps filled edge to
   edge in onboarding (WO-112).

## Competitors: what's worth adding

The app already has what Wispr Flow, Superwhisper and Aqua Voice sell on:
- clean-up with strength;
- per-app profiles;
- vocabulary that learns;
- snippets;
- command / edit-selection mode;
- Ask;
- translation;
- file transcription (MacWhisper);
- History with diffs;
- a usage dashboard.

What's still missing and worth it:

- **Hands-free that ends itself** (Superwhisper and Aqua Voice stop on silence). Today a hands-free dictation only ends
  on a second tap, Esc, or the maximum length. Tap once, talk, stop talking: after N seconds of silence (off, 2, 3 or 5 s)
  it finishes and inserts. The HUD shows a short "Finishing…" ring in the last second, so a pause to think can be saved by
  speaking. It's small, it's on-device (`VoiceActivity` already exists on both apps), and it's useful every day.
  **WO-115.**
- **Your own modes** (Superwhisper's custom modes, and Wispr Flow's styles): a named instruction with its own chord
  ("Reply as email", "Bullet notes"), at most 6, each a row in Keys & modes › Modes and a tile on Home. It's the natural
  next step for the modes family, but it touches the same files as MF-1, so it's planned for the round after (not
  ordered here).
- **Subtitles from a file** (MacWhisper): SRT / VTT export of a transcribed file. It needs segment timings from the
  provider, so it's later.

## Claims checked (3.16.0)

| WO | Claim | Verdict |
|---|---|---|
| 103 | Sidebar fits; one quiet label; `sidebar.txt` check | **Holds** on both apps, at every size and in every language. The name isn't cut. One sidebar *row* is still cut in French on macOS (issue 5) |
| 104 | Landings, search titles, path wrap, folds closed in `default-*`, History chip / foot | **Holds** |
| 105 | Modes family; Finish and send; General gains Links and About | **Holds** structurally. The mode rows' layout fails with long chords on Windows (MF-1) |
| 106 | Home wide: 1200 column, modes 6 × 1 | **Half.** The column holds. Six across was withdrawn in the merge (`HomePage.swift:37`, for German and French), and the LOOP-LOG line still says "modes 6 × 1 across" |
| 107 | Spend line; Add a provider folded | **Holds** |
| 108 | Onboarding hand-off | **Holds** on macOS. On Windows it clips in French (MF-2) |
| 109 | History memo | **Holds** in code (`HistoryListMemo` on both apps) |

## MUST-FIX (3.16.1, patch)

- **MF-1 (Windows, and the rule on both):** mode rows stack their controls when the line would be squeezed (WO-110).
- **MF-2 (Windows):** the onboarding "More" line wraps rather than clipping, and the link looks like one (WO-112).
- **MF-3 (macOS):** the recorder chips keep their size (WO-110).

## SHOULD-FIX

1. One name for a translation target in sentences and chords: the UI language's name (WO-111).
2. Probe-blind cuts: the sidebar row, the stat unit, the panel's breaks, French "80 %". Plus a squeezed / clipped
   check in CI (WO-113).
3. History at the minimum size (WO-114).
4. LOOP-LOG's 3.16.0 WO-106 line should say "modes 3 × 2 in the column" (WO-113 fixes the doc).

## Version

- WO-110…WO-114 are fixes and small UI corrections: **3.16.1** if shipped alone.
- WO-115 (hands-free stops on silence) is a feature, so with it the release is **3.17.0**.
- Nothing is a major.
- WO-102 (the eval, needs the owner's key) stays parked.
