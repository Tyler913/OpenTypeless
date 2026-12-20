# Round 13b judge: PR 100 (WO-50..56, WO-58), every module, both apps

*Judge 13b, 2026-12-20. Pictures: `ci-screenshots` branch `pr-100/{macos,windows}/…` ("Pictures of pr-100 at 180f464",
run 50559739506, CI green on both). Code read at `claude/judge-13b` = PR 100's head `180f464`. Every page seen at
`default-*` (1180 × 760, new), `settings-*` (960 × 660), `narrow-*` (860 × 540), `wide-*` (1600 × 1000, now on
Windows too), `crowded-*`, `bottom-*`, en/de/fr/zh, light/dark, new-user and `-used`, plus onboarding, panel,
Scratchpad, and Windows' `trimmed.txt` for every scenario. Perf tables read from the build jobs' logs.*

Same scale as 13a: 10 is better than anything on the market, 5 is the average competitor. Conservative: a score drops
for anything the owner would see in a week of daily use. **WO-55 matters for the scores.** Windows' two-column pages
and the 1180 × 760 default size are pictured for the first time. They show bugs that already shipped in 3.0.x but were
never seen (the Send key and Clean up with AI rows below). These are not regressions in PR 100's code. They count
anyway, because the owner sees them.

## Scores (PR 100 vs 3.0.1)

| Module | macOS | Δ | Windows | Δ | Main evidence |
|---|---|---|---|---|---|
| Home | 8.25 | +0.25 | 7.5 | 0 | Fixed: spend caption wraps ("Speech $0.23 · / Clean-up $0.14", `*/en-light-used/default-en-home.png`); streak said once; Activity grid centred. **New at default:** mode tile titles cut: "Auswahl bea…", "Meinen Stil l…", "Live-Vorsch…" (`*/de-light/default-de-home.png`), "Modifier la s…", "Aperçu en di…", "Apprendre…" (`macos/fr-light/default-fr-home.png`). On Windows even English is cut: "Learn my s…" (`windows/en-light/default-en-home.png`, trimmed.txt). Windows fr narrow still cuts the spend caption: "Nettoyage 0,14 $…" (`windows/fr-dark/narrow-fr-home.png`). Get started's first item is cut at every size in de/fr/zh ("Kein API-Schlüssel für Ope…", "还没有配置 OpenRouter 的 API Key" trimmed at wide too) |
| General | 8.75 | +0.25 | 8.25 | +0.25 | Columns balanced: mac default left ends 722, right 720 (`macos/en-light/default-en-general.png`). Windows' two columns are pictured for the first time and are clean (`windows/en-light/default-en-general.png`). "Check now" is still jammed against its switch on both |
| Shortcut | 8.5 | +0.5 | 7.0 | −0.5 | Footnote now under Dictation shortcut on both; Windows' AltGr note is a caption. **Windows Send key row broken at default and wide, in every language:** en "Sen / d / key" (`windows/en-light/default-en-shortcut.png`), de "Sen/det/ast/e" (`windows/de-light/default-de-shortcut.png`). fr shows a 270 px card with no title at all, just the segments floating in the middle (`windows/fr-light/default-fr-shortcut.png`), and "Touch/e/d'envo/i" at 1600 (`windows/fr-light/wide-fr-shortcut.png`). mac: "Nicht festgel…" on Undo last insertion (de default) |
| Vocabulary & Style | 8.25 | +0.75 | 7.75 | +0.75 | Strikes stop at the words on both (zoomed: "~~um so~~ I", "should~~,~~ ~~uh,~~ ship", `*/en-light/crowded-en-style.png`). The 60-term vocabulary and the learned terms are bounded with search. Export ⌄ is the same on both apps. Left: mac learned-term delete is a filled ⊗ beside the vocabulary's ×; Windows "Before/After" labels sit above the sample's baseline |
| Apps | 8.25 | +0.25 | 7.75 | +0.25 | 24 profiles bounded (`*/en-light/crowded-en-apps.png`); bundle ID in tertiary on the Remove row. With one fold open in the tall list only ~2.5 other rows show (by design; acceptable) |
| Providers | 8.25 | +0.75 | 7.75 | +0.75 | The 16-row add list is bounded with search (`*/en-light/default-en-providers.png`); Deepgram glyph tile; On-device "Models ›"; no mid-glyph clip in de narrow. Left: the Base URL is ellipsized at **every** size, even 1600 ("https://open…ter.ai/api/v1" mac, "https://openrouter.ai/api/…" Windows; trimmed.txt lists it in wide/default/narrow/crowded). The field is fixed-width with empty space beside it. On macOS the add list ends exactly on a row boundary (7 × 48 = 336 of 340), so nothing says 9 more providers are below |
| Models | 8.5 | 0 | 7.75 | −0.25 | ⓘ on Clean-up on both. **"Clean up with AI" breaks mid-word** when its segments take the row: mac fr "Nettoy / er avec / l'IA" (`macos/fr-light/default-fr-models.png`), Windows fr "Ne/tto/yer/av/ec/l'IA" (`windows/fr-light/default-fr-models.png`), Windows de "Mit KI bereinig / en" (`windows/de-light/default-de-models.png`). English wraps to two lines on both. Onboarding still picks gemini-3.1-flash-lite while Settings defaults to 3.8-flash (WO-57 not done). Spending closes under Clean-up on mac but under Speech on Windows (same content; measured balance differs) |
| History | 8.0 | +1.0 | 7.75 | +0.75 | mac Delete is red in light and dark (`macos/en-light-used/wide-en-history.png`, `settings-en-history.png`); retention reads "〰 1 month" with the full line as tooltip at 960; long dictations compare (WO-50: Hirschberg past 2M cells, nil only past 400M; shared fixture with checksums passes on both suites); title-case buttons fixed ("Transcribe file…") |
| Scratchpad / panel / search | 7.75 | +0.25 | 7.75 | +0.25 | Panel Recent joins with " · " on both (`*/en-dark/popover-en.png`). mac Scratchpad is pictured with its title bar and toolbar (`macos/*/scratchpad-*.png`). The "on" tile ring still reads as focus |
| Onboarding | 8.25 | +0.25 | 8.0 | +0.5 | Step 4 cards equal height (en and de, `macos/*/onboarding-*-4.png`); Windows step 1 card hugs its two lines (`windows/*/onboarding-*-1.png`) |
| HUD | 8.0 | 0 | 8.0 | 0 | Untouched. Still no no-sound warning (WO-59) |
| Performance | 8.0 | +0.5 | 8.0 | +0.5 | CI perf (10,000 seeded dictations): UI-thread launch 35.8 ms mac / 18.0 ms win (budget 150); rest in background 293 / 405 ms. A keystroke's search is **42.2 ms on mac** against 4.9 ms on Windows: over the order's 30 ms acceptance, and the budget was relaxed to 60 ms in `5c1d4b36`. It runs off the main thread, so it isn't felt. Index build 921 ms mac vs 168 ms win. Windows logs "newest 6 in 86 ms" for 6 dictations (fixed start-up cost, `windows/en-light-used-data/logs`) |
| Accuracy / LLM quality | 7.0 | 0 | 7.0 | 0 | No change (WO-57 not in this PR) |
| Feature completeness | 7.5 | 0 | 7.5 | 0 | Search ignoring accents/width in History is a small gain; no new feature |

Averages: macOS 8.09 (13a: 7.7), Windows 7.70 (13a: 7.4).

## Work orders: claims checked

| WO | Claim | Verdict |
|---|---|---|
| 50 | Long dictations compare; ≤ 2M cells byte-identical | **Holds** (code + shared fixture green on both CI suites). No long-dictation picture exists. That would be a nice-to-have `history-long` snapshot |
| 51 | No block grows without bound | **Holds** on Providers, Vocabulary, Learned terms, Snippets, Apps (`crowded-*` both apps). Weak spot: macOS list end gives no "more" cue (see SF-3) |
| 52 | Delete legible; captions never "…"; streak once; panel " · "; retention subject | **Holds**, except "no '…' in tile captions in every language": Windows fr narrow still cuts the spend caption (MF-4) |
| 53 | Footnote, AltGr caption, strike runs, URL clip, strings, Deepgram, ⓘ, bundle ID | **Holds.** The URL is no longer clipped mid-glyph, but it is now always ellipsized (SF-1) |
| 54 | Columns within 24 pt; sibling cards equal | **Holds** for General (2 px), onboarding 4, Home Activity. Apps/Providers can't meet it by moving sections, as the report says |
| 55 | Windows wide ≥ 1400; default-* on both; mac Scratchpad chrome; trimmed.txt | **Holds** (window-sizes.txt: 1600 × 1000 client 1584 × 992; trimmed.txt in every scenario and in the summary). HUD glass is still not pictured (T3 half-done) |
| 56 | History launch/search fast at 10,000 | **Holds** for launch. The search keystroke on mac is 42 ms, not < 30 ms; the budget was moved to 60 ms instead (SF-6) |
| 58 | One form of address per language | **Holds**: `check.py` 0 problems, with the new lint. My own regex over de finds no mid-sentence Sie/Ihr |

No regression from 3.0.1 found in pages that were pictured before: nothing that was right got worse. Everything
below is either newly visible through WO-55's pictures or left over.

## MUST-FIX (before or right after merging PR 100)

1. **Row titles collapse beside wide segmented controls (Windows, every language; macOS fr).** Windows
   `windows/src/OpenTypeless/UI/DesignSystem.cs` `CardRow`: the text column is `*` and the trailing column `Auto`, so a
   wide `SegmentedChoice` takes everything and the title wraps per letter. You see it in Shortcut › Send key
   (`ShortcutPage.cs:450-473`, en/de/fr/zh at default and wide; in fr the title vanishes and the card is 270 px tall)
   and in Models › Clean up with AI (`ModelsPage.cs:644-652`, de/fr). macOS: `ModelsPage.swift:256-258`
   (`CardRow` + `SheetSegmented`) breaks "Nettoyer" mid-word in fr.
   Fix: never break inside a word. In `CardRow`, give the text column a `MinWidth` equal to the title's longest word
   (measure it once, or ~120 DIP). When `trailing.DesiredSize.Width + MinWidth > available`, move the trailing control
   to a second grid row, left-aligned under the title. On macOS, wrap the row's trailing in
   `ViewThatFits(in: .horizontal) { HStack { title; segments } ; VStack(alignment: .leading) { title; segments } }`, or
   do the same in `CardRow` when its trailing is a `SheetSegmented`.
   Acceptance: no title in `*/{en,de,fr,zh}-*/default-*-{shortcut,models}.png` or `wide-*` wraps inside a word. Add a
   check to `run_snapshots.py`: a CardRow title whose rendered line count exceeds its word count fails (Windows can
   log it beside trimmed.txt).
2. **Home mode tile titles cut at the default window.** macOS `Components.swift:307`
   (`Text(title).textStyle(.headline).lineLimit(1)`): de/fr cut 3 of 4 titles at 1180. Windows `Components.cs:201`
   `ModeTile` cuts even "Learn my style" in English (trimmed.txt: `default-en-home.png`, `wide-de-home.png`,
   `wide-fr-home.png`, so even at 1600).
   Fix: allow the title two lines (`lineLimit(2)` + `fixedSize(vertical)`, Windows `MaxLines = 2`, `TextWrapping.Wrap`),
   and let `TileGrid` (`HomePage.swift:465`) and its Windows twin go 2 × 2 when a measured title still doesn't fit in two
   lines. Windows should also use the compact switch (no "Off" label margin) as macOS does.
   Acceptance: trimmed.txt has no mode title; none of `*/default-*-home.png` / `wide-*-home.png` has "…" on a tile.
3. **Version is still 3.0.1.** PR 100 adds bounded lists with search (WO-51), the column-balance layout (WO-54) and
   History's background load and search (WO-56). By the owner's rule that is a **minor**: bump to **3.1.0** in
   `macos/scripts/build-app.sh` and `windows/Directory.Build.props`, plus the changelog/loop log, before merging.
4. **Windows Home spend caption still cut in fr narrow** ("Voix 0,23 $US · / Nettoyage 0,14 $…",
   `windows/fr-dark/narrow-fr-home.png`; WO-52's acceptance says no "…" in any language). `Pages/HomePage.cs`
   `StatColumn` caption `MaxLines = 2`: in the four-across row, at 860, the second line doesn't fit. Fix: `MaxLines = 3` for
   the spend caption only, or format the amounts without the "US" suffix in the caption (the tile's figure already
   says "$US").

## SHOULD-FIX

1. **Base URL always ellipsized** (both apps, every size, `*/*/{wide,default,narrow}-*-providers.png`, trimmed.txt).
   `ProvidersPage.swift` `addressRow` / `Pages/ProvidersPage.cs` `AddressFace`: let the field take the row's free width
   (min today's width, max ~360) so the default `https://openrouter.ai/api/v1` shows whole at 1180 and up. The API key
   field can stay narrow.
2. **Get started's first item cut at every size** in de/fr/zh ("Kein API-Schlüssel für Ope…", "Aucune clé API pour
   Open…", "还没有配置 OpenRouter 的 API Key"). The checklist column is fixed-width beside a short headline. Allow two lines,
   or widen the column when the headline is short.
3. **macOS bounded lists give no "more below" cue when the cap lands on a row boundary.** `list.maxHeight` 340 vs
   48 pt rows (`macos/en-light/default-en-providers.png`: Gemini's row ends on the card edge, fade barely visible).
   Cap at a half row (e.g. `maxHeight = 6.5 × rowHeight`, computed) or put a count in the header ("16 providers").
4. **macOS OpenRouter subtitle cut at default** ("Used for speech to text and…", `macos/en-light/default-en-providers.png`)
   and de/fr Windows provider captions (trimmed.txt `default-de-providers.png` ×3). Allow two lines in the provider
   row's caption.
5. **"Check now" jammed against its switch** (General › Updates, both apps; from 13a). Add `Sheet.ControlGap`.
6. **macOS History search keystroke 42 ms vs Windows 4.9 ms** on the same 10,000 records. The budget was relaxed from
   30 to 60 ms (`5c1d4b36`). It's off the main thread, but a 9× gap suggests the Swift scan (`memmem` over the UTF-8
   buffer plus the binary search per hit, or the `Set` of IDs) does extra work, e.g. bridging or copying the buffer per
   query. Profile and restore the 30 ms budget. The index build is also 921 ms vs 168 ms.
7. **Spending closes under different columns on the two apps** (Models, same English content: mac right, Windows left,
   `*/en-dark/default-en-models.png`). Measured heights differ by platform. Pin `last` sections that have a natural
   home (Spending belongs under Clean-up) or accept, but say so in `DESIGN.md`.
8. **Windows "Before/After" labels sit above the sample's baseline** (`windows/*/crowded-en-style.png`, Style and
   Models): align them on the first baseline.
9. **macOS learned-term delete (filled ⊗) vs vocabulary delete (×)** on the same page (`macos/en-light/crowded-en-style.png`).
   Use one glyph.
10. **HUD glass still unpictured** (T3 second half). Add a live-run `hud-*` capture over a fixed busy wallpaper.
11. **Snapshot gap:** no picture of a long History comparison (WO-50). Seed one 3,000-character zh dictation with
    clean-up changes into the `-used` data and capture `history-long`.
12. **Panel "on" tile ring reads as focus** (from 13a, unchanged).

## Next orders (suggested)

- WO-63 (patch): MF-1 + MF-2 + MF-4, both apps, with the word-break check in CI. Then bump the version (MF-3) and
  merge.
- Keep WO-57 (long-dictation eval, one default model) and the features WO-59..62 in the queue as planned.
