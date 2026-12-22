# WO-98 report: one home per setting, modes as one family, help once

Branch `claude/wo-98`. Both apps. No feature removed. `Prompts.swift` / `Prompts.cs`, `AudioRecorder*`,
`scripts/readme_images.py` and every `HistoryPage*` are untouched. No new pictures.

## What changed

### Strength has one home (SF-1)
- **Models → Clean-up** (`ModelsPage.swift`, `ModelsPage.cs`): the segmented strength control and its sample sentence
  are gone. In their place is a read-only row, still titled "Clean up with AI" so search and old anchors land on it.
  Its end is a link, "Strength: Standard ›" (`UiLines.strengthSummary` / `UiLines.StrengthSummary`), whose tooltip
  says "Set on Vocabulary & Style". It lands on Vocabulary & Style's AI clean-up section (`UiLines.strengthAnchor`).
- The section's help no longer says "(also on Vocabulary & Style)". It now says "…is its strength, set on Vocabulary &
  Style; an app can have its own on the Apps page." All 7 translations are updated.
- macOS's `StrengthSample` was only used there, so it's deleted. Windows' `StrengthText.Sample` is still used by
  `StylePage`.
- Unchanged: the Apps per-app override, and the popover's Clean-up tile (a quick switch, as the judge's §2.1 says).

### Modes are one family (SF-2)
- **`HomeMode`** (`Components.swift`, `Components.cs`) has six cases: `dictate, ask, editSelection, translate,
  livePreview, learnStyle`. Dictate and Ask have no switch (`switches` / `Switches()`), because their key is the
  setting.
  - Captions: Dictate says "Hold Fn". Ask shows its keys, or "Set a key ›" when it has none.
  - `HomeMode.anchor` / `HomeMode.Anchor()` holds every tile's landing. Ask lands on Shortcut › Dictation shortcut ›
    Ask.
- **`ModeTile`**:
  - Every tile now has a small "›" before the switch, and it's counted in `minWidth`.
  - The switch is optional: a `Binding<Bool>?` on macOS, `switches: false` on Windows.
  - macOS lights the tile when a landing names it (a `LandingTarget` on Home › Modes › row).
  - On Windows, `PageBase.LandOnOwn` is a new virtual hook. `HomePage` overrides it to bring the tile into view and
    focus it (`ModeTile.FocusBody`).
- **Home's grid** (`TileGrid` / `HomePage.TileColumns`): it uses only column counts that fill every row (for six tiles:
  6, then 3, then 2). It falls back to 2 across under 760 or when 3 across would be narrower than `minCell`. That gives
  3 × 2 at the opening size (1180) and wide, and 2 × 3 at the minimum.
- **Shortcut page**: Ask's row moved out of "More shortcuts" into "Dictation shortcut". It sits after the dictation
  key's own rows (Start dictating, Common keys, and on macOS the Fn hint) and keeps its one-line "what it does"
  (`rowLine`). "More shortcuts" lists the other three actions. A refused Ask key shows its banner under the Dictation
  section.
- **Command mode's help** now ends with "To ask about anything, selected or not, use Ask (its own key)." Its behaviour
  is unchanged.
- **Menu-bar panel / tray popover**:
  - Ask is a full-width tile above the 2 × 2 switches, always shown. With a key, a click asks hands-free (the old band
    button's action). Without one, it says "Set a key ›" and opens the Shortcut page.
  - The Ask band button is removed, since the tile replaces it.
  - The tile is an action, not a switch: it never takes the "on" fill, and VoiceOver and Narrator say no On or Off.

### Help once (Structure §2.3)
- Home in use (after the first dictation): one caption line follows the mode tiles, "Hold Fn to talk · tap for
  hands-free · Esc cancels · How it works ›". The link lands on Shortcut › How it works.
  - macOS: a text plus a link button.
  - Windows: one `TextBlock` with an inline `Hyperlink`, so German wraps rather than being cut.
- Before the first dictation, the three-column tips are unchanged. The Shortcut page keeps the full legend, and the
  popover keeps its hint line.

### Search and links
- `SettingsIndex` (both, same order) has three new entries: `section home/Modes`, `row home/Modes/Ask`, and
  `row shortcut/Dictation shortcut/Ask`.
- Two new shared cases in `testdata/settings-search-cases.json`: "ask" (en) → `home/Modes/Ask` first, at least 2
  results; "提问" (zh) → `home/Modes/Ask` first, exactly 2.
- No titles were renamed, so every existing entry, search result and anchor lands where it did:
  - "Clean up with AI" is still a row on Models.
  - "AI clean-up" is still the Style section.
  - "More shortcuts" is still a section.
- `opentypeless://settings` takes no page, so it's unaffected.

### Docs
- `docs/DESIGN.md`: the Strength paragraph names its one home, and the Home paragraph describes the six modes, the grid,
  the "›" tiles, the legend line and the popover's Ask tile.
- The snapshot tools' comments about `popover-<lang>-ask.png` are updated.

## Tests run (all passed)
- `python3 i18n/check.py`: 0 problems; `TranslationsJSON.swift` was regenerated. German uses du.
- `python3 scripts/ci/test_design_tokens.py`: OK.
- `(cd scripts/ci && python3 -m unittest discover -p 'test_*.py')`: 128 tests, OK.
- `dotnet test windows/tests/TypelessCore.Tests`: 734 passed, 9 skipped, 0 failed.
- The Windows app's C# type-check (`-t:Compile` with the stubs): Build succeeded.
- Swift can't build here: CI is the check.

## Risks and open points
- **6 × 1 "wide" doesn't happen.** Home's column is capped at 960 pt, and six tiles there would be about 146 pt each.
  The glyph, insets, "›" and switch take about 130 pt of that, so `minCell` correctly keeps 3 × 2. Getting 6 × 1 would
  need Home to take the full window width (judge §2.5), which isn't in WO-98.
- **Popover Ask tile when no key is set.** The WO says the tile shows "Set a key ›". The orchestrator's brief said "once
  its shortcut is set". I followed the WO, so `popover-en.png` (no key) shows the Ask tile as the acceptance requires.
  If it should only appear once a key is set, it's a one-line condition in each popover.
- **Pictures will change:** `default-*-home`, `popover-*`, `*-shortcut`, `*-models` and the `wide-` / `narrow-`
  variants. `hud-*` pictures aren't touched by any of this code.
- **Cut gate:** watch the de/fr captions in the popover's full-width tile, and the Models link "Stärke: Standard ›"
  (one line in `SheetLinkButtonStyle`). Both are short.
- **Windows AltGr note:** the note on More shortcuts still counts Ask's key when deciding whether to show (it covers
  every action's shortcut).
