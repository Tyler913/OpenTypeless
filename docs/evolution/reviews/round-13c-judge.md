# Round 13c judge: PR 101 (3.2.0: WO-60, WO-61, WO-62, WO-64), every module, both apps

*Judge 13c, 2026-12-20. Pictures: `ci-screenshots` branch `pr-101/{macos,windows}/…` ("Pictures of pr-101 at 9d678e4",
run 50567004640, CI green on both). These were taken before WO-62, so the import isn't pictured (its dialogs aren't
pictured anyway, see the WO-62 report). Code read at `claude/judge-13c` = PR 101's head `25dead8` (WO-62 included).
Perf tables come from the build jobs' logs: macOS arm64 job 156030136637, Windows x64 job 156030136659. Compared with
`pr-100/` (3.1.0 base `e02900e`).*

Same scale as 13a/13b: 10 is better than anything on the market, 5 is the average competitor. Conservative: a score
drops for anything the owner would see in a week of daily use. The deltas are against **13b's scores**. That review
scored PR 100 before WO-63, so the deltas also hold WO-63's fixes (Windows Send key, Home mode tiles, Base URL,
"Nettoyer avec l'IA"). These pictures show them for the first time.

## Scores (PR 101 vs 13b)

| Module | macOS | Δ | Windows | Δ | Main evidence |
|---|---|---|---|---|---|
| Home | 8.5 | +0.25 | 8.0 | +0.5 | Mode titles take two lines: "Auswahl / bearbeiten", "Meinen Stil / lernen" (`*/de-light/default-de-home.png`). trimmed.txt has no mode title. Left: Windows fr narrow breaks **inside "$US"**: "Nettoyage 0,14 $U / S" (`windows/fr-dark/narrow-fr-home.png`; the only entry in summary.md "Broken inside a word"; already there in pr-100) |
| General | 8.75 | 0 | 8.25 | 0 | Other audio pop-up sits in While recording, the same as Capsule position on both (`*/en-light/default-en-general.png`; fr "Autres sons · Continuer la lecture" fits). It has no caption, so "Lower" says nothing about 30 %. "Check now" is still close to its switch |
| Shortcut | 8.5 | 0 | 8.0 | +1.0 | Windows Send key: the title stays whole and the segments sit below it, in every language (`windows/fr-light/default-fr-shortcut.png`, 0 word breaks in summary.md) |
| Vocabulary & Style | 8.5 | +0.25 | 8.25 | +0.5 | Pairs read well: "Claude / replaces “克劳德”" (`*/en-light/crowded-en-style.png`). Learned rows show the "Always replace" arrow. Windows Before/After now sit on the sample's baseline (SF-8 holds). **But** the vocabulary list's bottom shows a 16 pt blank sliver of the next row, not a cut row (zoomed, both apps), so the "more below" cue doesn't read here (MF-3). The arrow is offered for "esbuild one" → esbuild, which would delete "one" (SF-4). Import menu not pictured |
| Apps | 8.25 | 0 | 7.75 | 0 | Unchanged. Windows de/fr subtitles still trimmed (`default-de-apps.png`: "Eigene Einstellungen für eine App, etwa sofort senden in Slack") |
| Providers | 8.75 | +0.5 | 8.25 | +0.5 | The add list ends partway through "Google Gemini" on both (`*/en-light/default-en-providers.png`, SF-3 holds here). Base URL shown whole: "https://openrouter.ai/api/v1" |
| Models | 8.75 | +0.25 | 8.25 | +0.5 | "Nettoyer avec l'IA" stays one title with the segments below (`macos/fr-light/default-fr-models.png`). No word breaks on Windows |
| History | 8.5 | +0.5 | 8.25 | +0.5 | The 2,915-character Chinese dictation compares in full: "Removed 266 words", fillers struck to the end (`*/en-light-used/history-long-end-en.png`). The owner's "too long to compare" is gone and now pictured |
| Scratchpad / panel / search | 7.5 | −0.25 | 8.0 | +0.25 | The On tile is tinted with a check and no longer looks focused (`*/en-dark/popover-en.png`, SF-12 holds). **Regression (macOS):** the check takes width from the title, so German breaks it mid-word, "Bereinigun / g" (`macos/de-light/popover-de.png`, `macos/de-dark/popover-de.png`; pr-100 shows "Bereinigung" whole). MF-1. Windows de/fr: "Während du spr…" trimmed (from before) |
| Onboarding | 8.25 | 0 | 8.0 | 0 | Untouched |
| HUD | 8.0 | 0 | 8.0 | 0 | Untouched. Still no no-sound warning (WO-59) |
| Performance | 8.75 | +0.75 | 8.0 | 0 | macOS keystroke search went from **42.2 to 2.8 ms**, and the index from **921 to 83.8 ms** (10,000 dictations; 30 ms budget restored). Windows: 3.9 ms keystroke, 160 ms index, 10.8 ms UI-thread launch. The rest of both tables is unchanged and within budget |
| Accuracy / LLM quality | 7.25 | +0.25 | 7.25 | +0.25 | Heard → written pairs fix names in code, after clean-up. Only +0.25 and not the +0.5 asked for: a pair whose written side holds its heard side is applied **twice** whenever clean-up already followed the hint (MF-2) |
| Feature completeness | 8.0 | +0.5 | 8.25 | +0.75 | Pairs, Other audio (Lower/Mute, plus Pause on Windows), import from Wispr Flow / VoiceInk / Aqua Voice with a preview. The Mac has no Pause (reasoned in the report; Superwhisper keeps an edge) |

Averages: macOS **8.30** (13b: 8.09), Windows **8.04** (13b: 7.70).

## Work orders: claims checked

| WO | Claim | Verdict |
|---|---|---|
| 60 | Pairs parsed and stored as "heard → written"; Latin whole word, CJK substring, case/width folded; one pass; written side sent as hint; History shows it | **Holds** for the parse/replace cases (42 shared cases) and in the pictures. **Fails idempotence**: applied after a clean-up that was *told* the pair (`misheardHints`), "jim → Jim Smith" turns the clean-up's "Jim Smith" into "Jim Smith Smith" (MF-2). The shared case "first of two pairs for the same words" uses exactly this pair |
| 61 | Keep/Lower/Mute on both, Pause on Windows; migration old on → Mute; restore exactly once on every exit | **Holds** in code: every exit goes through `stopCapture`/`StopCapture` (release, tap, Esc, error via `FailRun`, quit, plus `restoreLeftover` at launch and quit). The saved change is cleared before it is undone. The migration table is shared. Risks: a quantized volume is never restored (SF-1), Pause on a very short recording may never resume (SF-2), and the 0.02 tolerance equals one Windows volume-key step (SF-1) |
| 62 | Three formats read from documented layouts; malformed files refused; preview before saving | **Holds** in code. Bad JSON, a wrong format or version, a JSON `true` version, a BOM (`VocabularyTransfer.decode`) and files over 10 MB are refused or handled. On Windows every exception is caught in `ReadAppImportFile`. The plan is rebuilt when Import is clicked, so a stale preview can't double-add. Gaps: terms with an arrow are re-parsed into pairs, case-only corrections are flattened, and the heard side isn't checked against existing pairs (SF-5…7). Not pictured |
| 64 | macOS search 9× faster; lists end mid-row; Windows Before/After baseline; panel tile; long-dictation pictures | **Search: holds and beats the claim** (15× / 11×). **Baseline, tile and long pictures hold.** **Mid-row cut holds only for 48 pt rows**: in the Vocabulary list only the top padding of the next row shows (MF-3). The tile change caused the macOS de regression (MF-1) |

## MUST-FIX

1. **macOS panel: the On tile's check breaks the German title mid-word ("Bereinigun / g").**
   `macos/Sources/OpenTypeless/MenuPopover.swift` `PanelModeTileFace` (lines ~489–511). The `checkmark.circle.fill` is an
   `HStack` child after `Spacer(minLength: 0)`, so it takes about 20 pt from the title, and `lineLimit(2)` +
   `fixedSize(vertical)` then wraps inside the word. Fix: take the check out of the `HStack` and draw it as
   `.overlay(alignment: .topTrailing) { if isOn { Image(systemName: "checkmark.circle.fill")… .padding(Space.s) } }`. Give
   the title column a matching trailing inset only when that still lets the longest word fit, or drop to `.caption`
   size for the glyph. Windows `PopoverWindow.cs` `ModeTile` should get the same treatment, so the two stay the same.
   Acceptance: `macos/{de,fr}-*/popover-*.png` show "Bereinigung" whole. Add a macOS word-break report like Windows'
   `wordbreaks.txt` (measure each wrapped `Text` in the panel and pages with `NSString.size(withAttributes:)` per word
   against its frame width), or at least a panel-only check in `run_snapshots.py`.
2. **Heard → written pairs apply twice when the written side contains the heard side.**
   `macos/Sources/TypelessCore/Snippets.swift` `SnippetExpander.substitute(…, asWords: true)` and its twin
   `windows/src/TypelessCore/Snippets.cs` `Substitute`. The clean-up gets the pair as a misheard hint, so its text often
   already says "Jim Smith", and the replace then makes "Jim Smith Smith". The same goes for "Code → Claude Code" and
   "Studio → Visual Studio". Fix: in word mode, before claiming a match at `i`, check the folded keys of the written side.
   For each place `k` where the heard keys occur inside the written keys, test whether `units[i-k ..< i-k+writtenKeys.count]`
   equals the written keys. If it does, skip the match (it's already written). Add shared cases to
   `testdata/vocabulary-entry-cases.json`: "ask Jim Smith" with `jim → Jim Smith` stays the same (count 0), and the
   idempotence rule `replace(replace(x)) == replace(x)` over every replace case (assert it in both test suites).
3. **Bounded lists still end on blank space in the Vocabulary (and any 44–50 pt list).**
   `macos/Sources/TypelessCore/ListCut.swift` / `windows/src/TypelessCore/ListCut.cs`. With `leastPart = 0.35`, the
   vocabulary's 45 pt rows show 16 pt of the next row, which is only its top padding, so nothing says there are 53 more
   terms (`*/en-light/crowded-en-style.png`, zoomed). Fix: make the accepted range 0.45…0.75 (`leastPart = 0.45`), so the
   cut always goes through the next row's text, which starts about 13 pt down. Update `testdata/list-cut-cases.json`,
   adding a 50, 50, 45 × 5 rows / 340 case that must cut through the 8th row's text.
   Acceptance: in `crowded-en-style.png` on both apps, the row under Neovim shows its text cut through.

## SHOULD-FIX

1. **Lower: store what the device really took, and tighten the tolerance.** macOS `OutputMute.lowerNow` saves the
   computed `lowered`. A device with coarse volume steps reads back something else, so `isStillLowered` is false and the
   volume **never comes back** after every dictation. Read `mainVolume` back after setting it and save that. Do the
   same on Windows `LowerNow` (`GetMasterVolumeLevelScalar` after `Set…`). Then make `OtherAudio.isStillLowered` use
   0.005 instead of 0.02 on both. One Windows volume-key press is exactly 0.02, so a press during recording can land
   inside the tolerance and be undone.
2. **Windows Pause on a short recording.** `OutputMute.Resume` skips sessions that aren't `Paused` yet. An app that
   answered `TryPauseAsync` true but hasn't switched state by the time a ~0.5 s recording stops is never resumed. When a
   remembered session is still `Playing` or `Changing`, wait up to ~1 s on `PlaybackInfoChanged` (or poll at 100 ms),
   and then only resume it if it reaches Paused.
3. **Windows fr spend caption breaks inside "$US"** (`windows/fr-dark/narrow-fr-home.png`, pre-existing from 3.1.0).
   `UI/Pages/HomePage.cs`: the caption's items are joined with no-break spaces, so "Nettoyage 0,14 $US" is one
   unbreakable run wider than the column. Keep the no-break space only between the amount and its currency, and let the
   line break after the label ("Nettoyage / 0,14 $US").
4. **Don't offer "Always replace" when the heard side holds the term.** `CorrectionLearner.proposedPair`
   (`macos/Sources/TypelessCore/CorrectionLearner.swift` ~269, Windows twin). "esbuild one" → esbuild and "winui one" →
   WinUI are offered (`*/en-light/crowded-en-style.png`), and accepting would delete "one" from later dictations.
   Return nil when any folded Latin word of `heard` equals the folded term (or a word of it). Add the case to the
   shared proposal cases.
5. **WO-62: an imported term holding an arrow turns into a pair.** `AppImport.add` (both) appends a plain term such as
   `C->D`, or a heard side holding `=>`, and `VocabularyEntry` later re-parses it as a pair ("C → D"). Count entries whose
   heard or written side contains any of `VocabularyEntry.arrows` as `unusable`, the same as commas.
6. **WO-62: case-only corrections are flattened.** `add` turns `github → GitHub` into the plain term "GitHub". WO-60
   handles case fixes (shared case "case from the right side"), and such pairs are common in VoiceInk replacements.
   Keep them as pairs, and drop only exact-same pairs.
7. **WO-62/WO-60: a pair whose heard side is already mapped elsewhere is added silently.** `VocabularyTransfer.plan`
   compares whole entries, so importing `jim → James` next to an existing `jim → Jim Smith` adds a pair that never
   applies (the first wins). Count it as "same heard form already corrected (yours is kept)" in the preview.
8. **Other audio has no caption.** Add one line under the row: "Lower: to 30 % while you speak", and on Windows "Pause:
   apps in the volume flyout".
9. **LOOP-LOG's Round 14 table lacks WO-62.** Add the row (feature) before merging PR 101.
10. Carried over: HUD glass unpictured (13b SF-10); "Check now" spacing (13b SF-5); Windows de/fr Apps subtitles and
    panel "Während du spr…" trimmed; WO-59 no-sound warning; WO-57 long-dictation eval.

## Next orders (suggested)

- WO-65 (patch, 3.2.1 or folded into PR 101 before merge): MF-1, MF-2, MF-3, SF-1, SF-4. All are small and have shared
  test cases.
- WO-66: SF-2, SF-3, SF-5…8, plus a macOS word-break report (MF-1's acceptance).
- Then WO-59 (no-sound warning) and WO-57.
