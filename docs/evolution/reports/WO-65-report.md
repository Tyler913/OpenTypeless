# WO-65 report: round 13c must-fix 1–3 and should-fix 1–9

Branch `claude/wo-65`, from `7f109a28` (Judge 13c). Version impact: **patch** (fixes only; SF-8 adds a subtitle line, and
SF-7 adds one count to the import preview). It is meant for 3.2.1, or to be folded into PR 101 before it merges.

## What changed

| Item | Change | Files |
|---|---|---|
| MF-1 panel check | The On tile's `checkmark.circle.fill` is no longer a child of the title's `HStack`. On macOS it is now `.overlay(alignment: .topTrailing)` on the whole tile, at 11 pt semibold, `padding(Space.xs)` from the corner, not hit-testable. The title column gets the tile's full width back, so "Bereinigung" needs no break. Windows matches: the check spans both grid columns, aligned Right/Top with a margin of −(S−XS), −(M−XS), so it sits 4 px inside the tile's corner. The button's `VerticalContentAlignment` is now `Stretch`, so the corner stays the tile's corner when the row grows (the glyph and text still center themselves). | `macos/…/MenuPopover.swift` `PanelModeTileFace`, `windows/…/UI/PopoverWindow.cs` `ModeTile` |
| MF-1 report | **Not done.** SwiftUI `Text` frames can't be reached from an `NSHostingView` snapshot without the accessibility tree or a layout model. That isn't simple, so I skipped it as the order allowed. Suggest a follow-up (WO-66). | — |
| MF-2 pairs twice | Word mode (`asWords`) now also keeps the written side's keys and every place where the heard keys occur inside them, but only when the written side is longer. Rule (both cores): a match of the heard side at `i` is skipped when, for some such offset `k`, the written keys match at `i−k` with the same whole-word test at Latin edges. The skipped place is "already written": its whole range is claimed, so no other pair can take part of it. Case-only pairs (github → GitHub) have no offsets and work as before. Snippets (`asWords: false`) are unchanged. | `Snippets.swift` / `Snippets.cs` (`matches`/`Matches` factored out of `found`, plus `alreadyWritten`/`AlreadyWritten`) |
| MF-2 cases | 8 new replace cases. Latin: "ask Jim Smith" stays (count 0) with the shared `jim → Jim Smith` + `Jim → James` pairs, any case, `Code → Claude Code` / `Studio → Visual Studio` already written, heard alone next to the written side, and "jim smithers", which isn't a whole-word written side, so it is replaced. CJK: 通义 → 通义千问 already written and alone, and `code → Claude Code` inside Chinese both ways. The new test `replacingTwiceIsReplacingOnce` / `ReplacingTwiceIsReplacingOnce` runs over **every** replace case. For each, `replace(replace(x)) == replace(x)`, and the second pass counts 0. The one exception is "searched once, no chains" (`alpha → beta`, `beta → gamma`), marked `"idempotent": false`, because a chain is not idempotent by design. Without the fix, the Windows suite fails both tests (checked). | `testdata/vocabulary-entry-cases.json`, `VocabularyEntryTests.swift/.cs` |
| MF-3 list cut | `ListCut.leastPart` goes from 0.35 to **0.45** on both. "mixed heights" now cuts back into the 6th row (291.2). Two Vocabulary cases were added. In rows 50, 50, 45 × 10 with a 340 max, the 8th row would show only 15 pt (33 %), so the list ends at 55 % of the 7th row (304.75), through its text. The list can't grow past its maximum to cut the 8th row instead. With a 346 max, 47 % of the 8th row shows, and the list keeps that. | `ListCut.swift/.cs`, `testdata/list-cut-cases.json` |
| SF-1 Lower | After setting the lowered volume, both apps read it back. If the device took a different value, they save that value (macOS `Change.lowered`, Windows marker line 4 via the new `WriteLowered`). `isStillLowered` / `IsStillLowered` tolerance goes from 0.02 to **0.005**. Shared cases: 0.303 counts as still lowered; 0.31, 0.32 (one key step) and 0.28 don't. | `OutputMute.swift`, `Audio/OutputMute.cs`, `OtherAudio.swift/.cs`, `testdata/other-audio-cases.json` |
| SF-2 Pause | `Resume` checks each remembered session that still reads Playing or Changing again every 100 ms, with one shared 1 s budget across all sessions. It resumes a session only once it reads Paused. | `windows/…/Audio/OutputMute.cs` |
| SF-3 "$US" | In the split legend, each label and each amount stays whole (no-break spaces inside each one), joined by an ordinary space. "Nettoyage / 0,14 $US" can now wrap after the label. | `windows/…/UI/Pages/HomePage.cs` `SplitLegend` |
| SF-4 proposals | `proposedPair` / `ProposedPair` return nil when the heard side's Latin words (lowercased) share a word with the term's words **and** include a word the term doesn't have ("esbuild one" → esbuild, "winui one" → WinUI). The order's literal rule ("any heard word equals the term") would also have rejected the shared case github → GitHub (`pair: true`). So case-only fixes and terms that add words (Jim → Jim Smith) are still offered. 3 new proposal cases. | `CorrectionLearner.swift/.cs`, `testdata/vocabulary-entry-cases.json` |
| SF-5 arrows | `AppImport.add` counts a heard or written side holding any of `VocabularyEntry.arrows` as `unusable`, the same as a comma. The preview text now says "holding a comma, line break or arrow". | `AppImport.swift/.cs` |
| SF-6 case-only | Only sides that are exactly the same (scalar/ordinal) become a plain term. `github → GitHub` stays a pair. The shared Wispr fixture's `"Kubernetes","kubernetes"` row is now `Kubernetes → kubernetes`, which is what that file asks for. New inline case: `C->D`, `x,y=>z`, `A → B,b` give unusable 3; `github,GitHub` gives a pair; `same,same` gives a term. | `AppImport.swift/.cs`, `testdata/app-import-cases.json` |
| SF-7 same heard | `ImportPlan.sameHeard` / `SameHeard` (defaults to 0). A pair whose heard side, as `SnippetExpander.key` compares it (any case, full width, spaces), is already corrected by an existing pair or an earlier added one is left out and counted. This also applies to typing a pair into the field. The preview line is "Left out, the same heard form is already corrected (yours is kept): N". The "left out" conditions now include `sameHeard`. New shared plan case. | `VocabularyTransfer.swift/.cs`, both `StylePage`s, `testdata/export-cases.json`, `ExportTests.swift/.cs` |
| SF-8 caption | Other audio subtitle. macOS: "Lower volume: to 30 % while you speak". Windows: "Lower volume: to 30 % · Pause: apps in the volume flyout". | both `GeneralPage`s |
| SF-9 | The WO-62 row is in LOOP-LOG's Round 14 table, and the version line now says three new features. | `docs/evolution/LOOP-LOG.md` |

i18n: 3 new keys and 1 key replaced (the unusable line), each with 7 translations (German uses du, French vous). The
`TranslationsJSON.swift` file was regenerated.

## Tests run here

- `dotnet test windows/tests/TypelessCore.Tests`: 648 passed, 9 skipped, 0 failed.
- `python3 i18n/check.py`: 898 strings, 0 problems.
- `python3 scripts/ci/test_design_tokens.py`: OK.
- `(cd scripts/ci && python3 -m unittest discover -p 'test_*.py')`: 116 tests OK.
- Swift and WinUI weren't built here.

## Build risks

- Swift: `Pattern` now has an explicit init. The closure in `substitute` calls `Self.keys(of:)` because a local `keys`
  shadows it. `VocabularyTransfer.plan` calls `Self.heardKey` inside `compactMap` and names its local `pairKey`, so it
  doesn't shadow the function. `ImportPlan.init` has a defaulted `sameHeard`, so existing calls still compile.
- C#: Windows `Pattern` changed from a positional record to a class, and it's only used inside `Snippets.cs`.
  `ImportPlan` gains an optional positional `SameHeard = 0`, and `with { Added = [], Known = 0 }` still works. The
  WinUI check uses negative margins. If WinUI ever clipped the button's content, the glyph would lose 4 px at the
  corner. The CI pictures will show it.
- Pictures to check: `macos/{de,fr}-*/popover-*.png` ("Bereinigung" whole, the check in the corner), Windows popover,
  both `crowded-en-style.png` (the cut goes through a row's text, and the "Always replace" arrow is gone for "esbuild
  one"/"winui one"), `windows/fr-dark/narrow-fr-home.png`, both `default-*-general.png` (the new subtitle; watch for
  de/fr trimming on Windows).
