# WO-19: 2.11.0's Settings additions, finished, and the pages below the fold, seen

*Judge, 2026-12-11. Round 4, batch 1 (in parallel with WO-20 and WO-21). Main dimensions: E3 Settings pages (7.5 at the
round-4 baseline), F1 Information architecture (7.0), F2 Accessibility (5.75), I2 Test coverage (8.5), J1 Docs
accuracy (7.25). One Worker, both platforms. Audit: `../research/audit-round4.md`, findings 2, 3, 5 and 6.*

## Why

1. **Providers became a catalogue.** 2.11.0 lists every provider not set up under "Other providers": 14–17 identical
   rows (`SettingsPages.swift:803-813`, `Pages/ProvidersPage.cs:66-82`), each repeating one of four capability lines
   (`capabilityLine`, `SettingsPages.swift:859-863`, `ProvidersPage.cs:126-131`; "Clean-up only" eight times), none
   with a mark, and the set-up cards above them have no mark either. On macOS the row's **Add** is regular size where
   every other row button is small. The page's **?** still says "Only the providers you've set up are listed"
   (`SettingsPages.swift:789-790`, and the same in Windows' page help); DESIGN.md:237 says Add provider sits "under
   the cards on Windows".
2. **Links take over the Shortcut page.** Ten rows of summary + monospaced link + copy button
   (`SettingsPages.swift:664-722`, `Pages/ShortcutPage.cs:250-297`): on Windows ten cards, each with the same ↗ glyph.
   Every copy button is named "Copy link", so VoiceOver and Narrator read ten identical buttons. macOS's ✓ never
   clears (`copied` is never reset). At the minimum width the summary and the link fight for one line (estimate).
   DESIGN.md:230 documents `redo-last?strength=`; the parser reads `cleanup=` (`TypelessCore/Automation.swift:68`).
3. **The capsule names the wrong page**: "turn it on in Settings → Shortcuts" (`SessionController.swift:2057`,
   `Session/SessionController.Automation.cs:295`); the page is "Shortcut" on both.
4. **CI has never seen any of this.** Every Settings picture is the page's first screen (`check_snapshots.py:52-76`),
   so the Links section, Other providers, General's Settings file and Updates, Style's lower sections, Models' spending
   and Apps' lower rows have never been captured. The seeded dictations are text only (`run_snapshots.py:46`), so
   History's detail never shows Re-transcribe and the recording menu: the row WO-20 is fixing.

The reference: macOS System Settings → Internet Accounts (accounts you have, then a short list of services to add, each
with its mark) and Windows 11 Settings' expander cards (a header row that opens onto child rows).

## What "done" looks like

1. **Providers, both platforms.**
   - **A mark on every provider**: a 28 × 28 monogram tile (the Apps page's: `AppMonogram` in `AppsPage.swift:201`,
     `Monogram` / `MonogramLetter` in `AppsPage.cs:378`) before the name, on every set-up `ProviderCard` header and on
     every row of the list below. Make the Apps one shared (`internal`, or a small `ProviderMark` that calls it); same
     letter rule, same tile, same colour on both platforms. Hidden from accessibility (the name is read already).
   - **The list grouped**: "Other providers" becomes the `ProviderGroup` sections in the Add menu's order, each under
     its own section title (`ProviderGroup.title` / `GroupTitle`: "Speech-to-text and clean-up", "Clean-up", "Speech to
     text", "On this computer or your own server"). A group with nothing left to add isn't shown. **No capability line
     on the rows** (the group says it); the local providers keep one line saying they need no key only if the group
     title doesn't already say it.
   - macOS: the rows' Add buttons `.controlSize(.small)`; each Add keeps (macOS: gains) the accessible name "Add
     <provider>". Windows keeps one card per row (Windows Settings' own convention) under each group title.
   - The title's Add provider menu stays (the page is long; it's the shortcut at the top).
   - `ProviderCard`'s header padding on the tokens: `Space.l` horizontal, `Space.m` vertical (from 14 / 11), its
     `HStack` spacing `Space.m`. Windows' header the same in DIP.
   - The page help rewritten for 2.11.0, on both: what the cards above are, that the providers below can be added with
     Add, and where keys are kept (keep the existing key sentence). DESIGN.md §Providers' "The page." bullet updated.
2. **Links, both platforms.**
   - The switch "Let links start dictation" stays a row of its own.
   - The ten links go **behind one disclosure** under it, collapsed by default: macOS a `DisclosureGroup` in the
     section's card; Windows a WinUI 3 `Expander` (Microsoft.UI.Xaml.Controls) laid out as one card, header "Links for
     Shortcuts and scripts" with the count ("10") at its end, its content the rows separated by dividers (not ten
     cards). **No per-row glyph.**
   - Each row: the summary in `body`, the link **under** it in monospaced `caption`, secondary, selectable (macOS
     `.textSelection(.enabled)`, Windows `IsTextSelectionEnabled`), and the copy button at the end, vertically centred.
     Nothing on the row may truncate at the minimum width in de or fr: the summary wraps, the link wraps at any
     character if it must.
   - Copy buttons' accessible names **"Copy link: <summary>"**, ten distinct names; the tooltip stays "Copy link".
   - macOS's ✓ clears after the same time as Windows' (1.5 s; WO-20 introduces the shared token: use a local
     constant with a `// WO-20: Motion.feedback` comment, the orchestrator swaps it at merge if WO-20 lands first).
   - In the snapshots the disclosure is **open** (a snapshot-only flag, as other pages already have).
   - DESIGN.md's links bullet says `cleanup=` with the strengths the parser takes.
3. **The capsule's message**: "Settings → Shortcut" in English, and the other languages' page name exactly as the
   sidebar shows it. These two lines are the only lines of the two SessionController files you touch.
4. **Below the fold, seen in CI, both platforms.**
   - A new picture `bottom-{lang}-{page}.png`: the page at the default size, scrolled to its end, for
     `BOTTOM_PAGES = ("general", "shortcut", "providers", "style", "models", "apps")`, in the scenarios whose language
     is in `BOTTOM_LANGUAGES = ("en", "de")` (light and dark), not in the `--live` run. macOS: scroll the page's
     scroll view to its end before capturing (the page's own `ScrollViewReader` anchor or the enclosing
     `NSScrollView`'s clip view); Windows: `ScrollViewer.ChangeView(null, ScrollableHeight, null, true)`, then wait one
     layout pass.
   - `check_snapshots.py`: the inventory and contact sheets include them; a new check that each `bottom-*` picture
     **differs** from its `settings-*` picture (mean absolute difference of the greyscale pixels ≥ 2.0, both at the same
     size), so a capture that didn't scroll fails; macOS heights checked as `settings` (660). Unit tests for the new
     check in `test_checks.py` (a pair that differs passes, an identical pair fails, a missing one fails).
   - `run_snapshots.py`: the newest seeded dictation gets a recording, a 2-second silent 16 kHz mono 16-bit PCM
     `audio.wav` written with Python's `wave` module into its `Sessions/<id>/` folder, plus whatever its
     `session.json` needs for both apps to treat it as having a recording (read `DictationRecord` on both). The History
     pictures then show Re-transcribe and the recording menu.
   - `DEVELOPMENT.md`'s CI paragraph names the new pictures.

## Files owned

- macOS: `SettingsPages.swift` (**only** `ProvidersPage`, `ProviderCard`, `capabilityLine`, `LinksSection` and the
  providers' page help), `AppsPage.swift` (the monogram's visibility only), `UISnapshots.swift`, and the two HUD-string
  lines in `SessionController.swift` (`:2057` only).
- Windows: `UI/Pages/ProvidersPage.cs`, `UI/Pages/ShortcutPage.cs` (the Links section only), `UI/Pages/AppsPage.cs`
  (the monogram's visibility only), `UI/UISnapshots.cs`, and `Session/SessionController.Automation.cs:295` only.
- `scripts/ci/run_snapshots.py`, `check_snapshots.py`, `test_checks.py`; `DEVELOPMENT.md` (the CI paragraph).
- `docs/DESIGN.md`: the Providers "The page." bullet and the links bullet only.
- `i18n/strings.json`: append only.
- **Not**: `DesignSystem.*`, `Glyphs.cs`, `HistoryPage.*`, `HomePage.*`, `PopoverWindow.cs`, `MenuPopover.swift`,
  `FocusProbe.swift`, `TextInserter.swift`, `History.*`, `UsageStore.*`, any other part of the SessionController files
  (and nothing near lines 150–900 of `SessionController.swift`: PR #85's warm-microphone work), `AudioRecorder`.

## Plan

1. `git merge --ff-only` the round-4 branch the orchestrator names. Read this order and the audit's findings 2, 3, 5, 6.
2. Snapshots first (`bottom-*`, the recording), so the review sees the rest. Then Providers on both, then Links on
   both, then the capsule line and DESIGN.md. Commit after each platform.
3. Strings: every new or changed string with its 8 translations (append to `i18n/strings.json`, then
   `python3 i18n/check.py`; never hand-edit the generated `TranslationsJSON.swift`).
4. Checks: `python3 i18n/check.py`; `python3 scripts/ci/test_design_tokens.py`; `cd scripts/ci && python3 -m unittest
   discover -p 'test_*.py'`; `dotnet test` where .NET exists; prompts' SHA-256 unchanged. **Never run the app or
   `build-app.sh`.**
5. Report: `docs/evolution/reports/WO-19-report.md`: what changed per platform, the de/fr width arithmetic for a link
   row at the minimum size, and a **compile-risks** list per platform (the shared monogram's visibility; `Expander`
   in a code-built page; the snapshot scroll on each).

## Acceptance (checkable from code and `check_snapshots.py`; from the pictures if the Judge can get them)

1. Both builds green; all checks pass; `check_snapshots.py` lists `bottom-*` for 6 pages × 2 languages × 2 themes per
   platform and the new difference check passes in CI; its unit tests exist and pass.
2. `grep -c capabilityLine` in the macOS list and `CapabilityLine(` in the Windows list: 0 uses in the rows (the
   function may go); four group titles drawn from `ProviderGroup`; a monogram on every card header and row on both.
3. Ten copy buttons with ten distinct accessible names on both; the Links rows inside one `DisclosureGroup` /
   `Expander`; no `OpenInNew` glyph in `ShortcutPage.cs`'s link rows; macOS's ✓ clears.
4. No raw 14 / 11 / 10 paddings in `ProviderCard`; the page help no longer says "Only the providers you've set up are
   listed"; DESIGN.md says `cleanup=` and describes the 2.11.0 page.
5. The History seeded scenarios hold one `audio.wav`; the History pictures (if seen) show Re-transcribe.
6. The capsule's text says "Shortcut" in all 8 languages (as the sidebar does).

## Expected score moves

E3 7.5 → **7.75** (grouped, marked providers; links behind one disclosure). F1 7.0 → **7.25** (help and capsule copy
right, the link list where you expect it). F2 5.75 → **6.0** (ten distinct names; selectable links). I2 8.5 → **8.75**
(below the fold and a recording in CI, with a check that the scroll happened). J1 7.25 → **7.5** (DESIGN.md right
again). Σ +0.5 + 1.0 + 1.0 + 0.75 + 0.5 = **+3.75**.
