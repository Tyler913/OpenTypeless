# WO-18: History and Scratchpad that read as finished, and the onboarding's provider row (Windows regression)

*Judge, 2026-12-06. Round 3, batch 1 (in parallel with WO-16 and WO-17). Main dimensions: E7 History & Scratchpad
(6.25 at the round-3 baseline), E6 Onboarding (6.5), I3 Cross-platform parity (7.75). One Worker, both platforms.
Audit: `../research/ui-audit-round3.md`, findings 2, 7, 8 and 10.*

## Why

1. **Windows onboarding step 2 is broken in 2.9.0.** In all 16 `win/*/onboarding-*-2.png` (x64 and arm64, four
   languages, two themes) the fifth provider, "OpenAI", wraps onto a row of its own (`win/en-light/onboarding-en-2.png`
   x 45–144, y 228–289), the order differs from macOS (OpenRouter, OpenAI, Groq, SiliconFlow, On-device), and the
   models card is pushed under the footer. Cause: `b379e58` dropped `Math.Floor` at `OnboardingWindow.cs:471`; five
   unrounded widths plus four 8 px gaps exceed the row after layout rounding, and the `RadioButtons` uniform layout
   wraps the last item, column-first.
2. **History's empty state whispers** (`mac/en-light-live/settings-en-history.png`: a 30 pt glyph, a 13 pt title, two
   lines, no action, in a 660 × 500 void) while its toolbar shows **"Zero KB"** and a disabled export button
   (`win/en-light/settings-en-history.png`: "0 B"). Apple's `ContentUnavailableView` and Linear's empty states give
   one icon, one title, one line and **one action**.
3. **In use, the toolbar leads with storage** ("25 KB ⌄" first, Transcribe File… last;
   `mac/en-dark-live/settings-en-history.png` x 596–928), and **the diff glues words**: "Um, ~~let's~~Let's"
   (x 530–624, y 347; Windows x 539–627, y 351).
4. **The Scratchpad isn't on the tokens on macOS**: 13 pt medium, 11, 14 semibold, **11.5** and a **14 pt** editor
   (`ScratchpadWindow.swift:242, 246, 261, 331, 389`), where DESIGN.md says the editor is `reading` (15 pt, 6 pt
   leading); Windows' editor is 14 px (`ScratchpadWindow.cs:255`). Its selected note is the same #1A1A1E slab as the
   sidebar (`mac/en-light-live/scratchpad-en.png` y 77–117).
5. **The dark onboarding wash is brown** (#322B1E at the top-left of `mac/en-dark-live/onboarding-en-1.png`,
   #332C20 on Windows), and the onboarding's key field and try-it box draw a 2 pt ink ring at 60 % that reads as a heavy
   grey border (`mac/en-light-live/onboarding-en-2.png` x 56–518, y 254–278; `onboarding-en-3.png` x 44–596,
   y 206–346).

## What "done" looks like

1. **Windows provider row** (`OnboardingWindow.cs:446-475`): five tiles in **one row**, in the macOS order, filling
   the key card's width. Compute tile widths so they can never sum over the row: in physical pixels,
   `floor(((W − 8·4) · scale) / 5) / scale`, with the remainder (0–4 px) given back so the row still ends within 2 px
   of the key card's edge (e.g. add it to the last tile, or centre the row). Keep the `RadioButtons` semantics from
   WO-14 (arrow keys, one tab stop, Narrator "OpenRouter, Recommended, selected, 1 of 5"). If the group's uniform
   layout still wraps at some scale, set `MaxColumns = 5` *and* make the column-first order irrelevant (one row), or
   replace its `ItemsPanel` with a 5-column `Grid`. Report what you did and test at scale 1, 1.25 and 1.5 by reasoning
   through the arithmetic in the report.
2. **History empty state, both platforms** (`HistoryPage.swift:~30-45`, `HistoryPage.cs:~380-395`): built like
   `ContentUnavailableView` (macOS may use it directly):
   - the symbol (`waveform.badge.mic` / the Fluent equivalent) at **40 pt / px**, tertiary;
   - "No dictations yet" in **`title2`** (20);
   - "Hold {key} and talk. Every dictation is kept here." and the drop line in `body`, secondary, centred, max 420 wide;
   - a standard bordered button **"Transcribe File…"** (the toolbar's action) 16 pt under them.
   - **While History is empty, the storage chip and the export button are hidden**; the toolbar shows only
     Transcribe File….
3. **Toolbar order in use, both platforms:** Transcribe File… **first**, export second, storage **last**; storage as a
   borderless menu (`.menuStyle(.borderlessButton)` / a `DropDownButton` with the subtle style) with the drive symbol
   and the size, so it reads as status. Same menu items as now.
4. **The diff's word gap, both platforms** (`HistoryPage.swift` `attributed`, `:734-749`; `HistoryPage.cs:681-700`):
   rendering only. When a removed run doesn't end in whitespace and the next run doesn't start with whitespace, append
   one **unstruck, unhighlighted** space after the removed run. `CleanupDiff.{swift,cs}`, its fixture and the spoken
   summary don't change; Copy copies the cleaned text as now.
5. **Scratchpad on the tokens, both platforms**: `// design-tokens: strict` on `ScratchpadWindow.swift` and
   `ScratchpadWindow.cs`; list title `headline`, date `caption`, the "Scratchpad" header `headline`, "Edited …"
   `caption`, the "No note selected" state `body` with its symbol at `IconSize.hero`, the editor **`reading`** (macOS
   15 pt with 6 pt line spacing on the `NSTextView`'s paragraph style; Windows 15 px, `LineHeight` 21). macOS list
   selection drawn like WO-17's sidebar: radius 8, **`Brand.ink` at 8 % light / white at 10 % dark**, the title in
   `.primary` (inline values; WO-17 owns the sidebar, you own this list). Windows' list keeps its native selection.
6. **Onboarding, both platforms:**
   - the wash in dark mode: `voiceFill` at **5 %** fading to clear over **180** pt / px (light unchanged: 7 % over 220)
     (`Onboarding.swift:155-158`, `OnboardingWindow.cs:245-265`);
   - macOS fields (the key field, the try-it box): the same look as WO-16/WO-17 — 1 pt `Color.primary` at 10 % at rest,
     focused a 1.5 pt `Brand.ink` at 35 % ring plus a 3 pt outer halo of `Brand.ink` at 8 % — and no scroller in the
     empty try-it box. Windows keeps its native `TextBox` focus.
7. **DESIGN.md:** the History/Scratchpad lines (toolbar order, empty state), the Scratchpad section's editor size if it
   says otherwise, and the onboarding bullet's wash numbers.

No new strings are expected: the empty state's button reuses "Transcribe File…" (already translated). Any string
you do add gets its 8 translations (append).

## Files owned

- `macos/Sources/OpenTypeless/HistoryPage.swift`, `ScratchpadWindow.swift`, `Onboarding.swift`.
- `windows/src/OpenTypeless/UI/Pages/HistoryPage.cs`, `windows/src/OpenTypeless/UI/ScratchpadWindow.cs`,
  `windows/src/OpenTypeless/UI/OnboardingWindow.cs`.
- `docs/DESIGN.md`: the onboarding bullet of §UI, the History lines in §Clean-up's "What clean-up changed" if the gap
  is described there, and §Scratchpad; `i18n/strings.json` (append).
- **Not** `CleanupDiff.*` and its fixture, `DesignSystem.*`, `HomePage.*`, `SettingsWindow*`, `SettingsPages.swift`,
  `AppsPage.*`, `UISnapshots.*`, the snapshot scripts.

## Plan

1. `git merge --ff-only` the round-3 branch the orchestrator names. Read this order, the audit's findings 2, 7, 8, 10,
   WO-14's review (the tile row's history) and WO-08's (the diff).
2. Windows tile row first (it's a regression on a first-run screen), then History on both, then the Scratchpad, then
   the onboarding wash and fields. Commit after each platform.
3. Checks: `python3 i18n/check.py`; `python3 scripts/ci/test_design_tokens.py` (the two Scratchpad files now strict);
   `scripts/ci` tests; `dotnet test windows/tests/TypelessCore.Tests` where .NET exists (the CleanupDiff tests must
   pass unchanged); prompts' SHA-256 unchanged. **Never run the app or `build-app.sh`.**
4. Report: `docs/evolution/reports/WO-18-report.md`, with the tile-width arithmetic and a **compile-risks** list per
   platform.

## Acceptance (the Judge checks the CI pictures)

1. Both builds green; checks pass; `grep -c "\.system(size:" macos/Sources/OpenTypeless/ScratchpadWindow.swift` is 0
   apart from `token-exempt` lines, and no raw `FontSize` in `ScratchpadWindow.cs`.
2. **Tile row:** all 16 `win/*/onboarding-*-2.png`: five tiles on one row, in the order OpenRouter, OpenAI, Groq,
   SiliconFlow (硅基流动), On-device; the last tile's right edge within **2 px** of the key card's right edge; the
   first tile's left edge on the card's left edge (±1); the models card's second row ("Clean-up") fully above the
   footer in en.
3. **History empty:** `mac/en-light-live`, `mac/en-light`, `win/en-light` (+ zh/de/fr light) `settings-*-history.png`
   and `narrow-*-history.png`: a 40 pt symbol, a 20 pt title, the lines and a "Transcribe File…" button under them;
   **no storage chip and no export button** in the toolbar.
4. **History in use:** `en-dark` (+ `en-light-used` once WO-16 lands): toolbar order Transcribe File…, export,
   storage; in the Changes view a visible space between the struck "let's" and "Let's" (at least 3 px of row
   background between the strike's end and the highlight's start).
5. **Scratchpad:** `scratchpad-en.png` both platforms, light and dark: editor text visibly larger than the list text
   (15 vs 13 pt; cap height ≥ 11 px at 1×); macOS selected note fill luminance 215–240 in light, 50–75 in dark.
6. **Onboarding:** `mac/en-dark-live/onboarding-en-1.png` and `win/en-dark/onboarding-en-1.png` top-left pixel
   (x 40, y 5) no browner than #2A2620 (R − B ≤ 12); macOS `onboarding-en-2/3.png` field rings no darker than #B4B4B6
   (light) and no scroller in the empty try-it box.
7. Parity: History (empty and in use), the Scratchpad and step 2 compared mac/Windows side by side.

## Expected score moves

E7 6.25 → **7.0** (an empty state with an action, a toolbar that leads with the action, a clean diff, a Scratchpad on
the type scale). E6 6.5 → **7.25** (the Windows row fixed, a clean dark wash, calm fields). I3 7.75 → **8.0** (tile
order and the editor size match). About **+0.06** overall.
