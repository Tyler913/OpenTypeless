# Round 19 work orders (WO-110 onward)

*Judge 16b, 2026-12-22, from `../reviews/round-16b-judge.md` (3.16.0). Every order lands on macOS and Windows together
unless it says otherwise. The usual rules apply:*
- *Each new string gets its translations, and `python3 i18n/check.py` must pass.*
- *Run `dotnet test windows/tests/TypelessCore.Tests`.*
- *`Prompts.swift` / `Prompts.cs` stay byte-identical.*
- *No feature or setting is removed.*
- *Every old anchor, deep link and search title still lands (`testdata/settings-page-cases.json`, `settings-search-cases.json`).*
- *The CI pictures are the evidence, and that includes `trimmed.txt`, `wordbreaks.txt`, `layout.txt` and `sidebar.txt`.*

Version effect (owner's rule): fix-only is a **patch**. UI changes or a feature are a **minor**. A whole-UI or logic
rethink is a **major**, and nothing here is one.

**Fewer, bigger CI runs.** Each batch is built on its own branch, and its orders are committed one by one. Don't push
between orders. Run the Linux checks locally (`dotnet test`, `i18n/check.py`, the `scripts/ci` unittests,
`test_design_tokens.py`), then push once. The three batches don't share source files, so they can run in parallel and
merge in any order. They meet only in `i18n/strings.json`: add keys, never reorder, and merge by key. If they land
together, they ship as one 3.17.0.

Still parked: WO-102 (the Ask and follow-up eval; needs the owner's key), WO-77 and WO-87 (both behind an eval).

## Batches

| Batch | Release alone | Orders | Kind | One line |
|---|---|---|---|---|
| **A** | 3.16.1 | WO-110, WO-111 | fix | Keys & modes holds with long chords and languages; one name for a translation target |
| **B** | 3.16.1 | WO-112, WO-113, WO-114 | fix / UI | Onboarding's last line wraps; cuts the probes miss, and a CI check for them; History at the minimum size |
| **C** | 3.17.0 | WO-115 | feature | Hands-free ends itself after a silence |
| **D** | none (eval) | WO-102 (round 17) | eval | Unchanged; owner's machine |

**Files by batch (no overlap):**
- **A:**
  - `RowFit.swift`, `RowFit.cs`, `testdata/row-fit-cases.json`;
  - `DesignSystem.swift` (`RowLayout`), `DesignSystem.cs` (`CardRow`);
  - `ShortcutPage.swift` (with its `LinksSection`), `ShortcutPage.cs`, `LinksSection.cs`, `TranslationSection.cs`;
  - `Translation.swift`, `Translation.cs`, and a new `testdata/translation-name-cases.json`;
  - `MenuPopover.swift`, `PopoverWindow.cs`.
- **B:**
  - `Onboarding.swift`, `OnboardingWindow.cs`;
  - `SettingsWindow.swift` (the sidebar only), both `HomePage`s, both `HistoryPage`s;
  - `FitProbe.swift`, `UISnapshots.swift`, `UISnapshots.cs`, `TrimAudit.cs`;
  - `scripts/ci/check_snapshots.py`, `scripts/ci/test_checks.py`, `scripts/ci/trim-allow.txt`;
  - `docs/DESIGN.md`, `docs/evolution/LOOP-LOG.md`.
- **C:**
  - both `GeneralPage`s (Recording & text);
  - both `SessionController`s (and `SessionController.Automation.cs`);
  - `AudioRecorder.swift`, `Audio/AudioRecorder.cs`;
  - `VoiceActivity.swift`, `VoiceActivity.cs`, and a new `testdata/silence-stop-cases.json`;
  - `Settings.swift`, `Services/AppSettings.cs`;
  - both `SettingsIndex`es, with `settings-search-cases.json`;
  - `HUD.swift`, `HudModel.cs`, `HudWindow.cs`.
- **All:** `i18n/strings.json`, by key.

Note for B: WO-113's new "squeezed" check would fail on today's `default-de-keys` (Windows). If B's CI runs before A
has merged, list those pictures (`*/default-{de,fr}-keys`, `narrow-*-keys`) in `trim-allow.txt` with a pointer to WO-110. A's merge removes the entry.

---

## Batch A: Keys & modes holds with long content

### WO-110 — Mode rows stack when their line would be squeezed; recorder chips keep their size (fix, MF-1, MF-3)

**Why**
- On Windows, Translate's line is squeezed into a column about 70 px wide, one word per line:
  - German: "Sprich / in / jeder / Sprache; die / Übersetzung / wird / eingefügt" (`pr-119/windows/de-light/default-de-keys.png`);
  - French: 7 lines (`fr-light/default-fr-keys.png`);
  - English: 5 lines (`en-light/default-en-keys.png`);
  - the same at 1600 (`en-light/wide-en-keys.png`).
- Ask and Edit selection wrap to 3 lines in German on both apps.
- The cause: `RowFit.stacks` (`RowFit.swift:61`, `RowFit.cs:80`) is asked only about the **title's** need. A short
  title ("Übersetzen") "fits", so the chord, language, switch and chevron stay beside it, and the line under it gets
  what's left.
- On macOS, More shortcuts' `ShortcutChip` has no `fixedSize`. In French its "Non défini" is cut to "Non…", while the
  row's title has room to wrap (`pr-119/macos/fr-light/default-fr-keys.png`, `ShortcutPage.swift:941-972`).

**Done looks like**
- **The rule.** `RowFit` gets `lineMin` (240, the same number on both apps) and an overload
  `stacks(width:lead:trailing:need:lineNeed:)`. It stacks when the room beside the controls is under the title's need,
  **or** under `min(lineNeed, lineMin)`, where `lineNeed` is the line's one-line width (a short line never forces a
  stack).
  - macOS: `RowLayout` measures the line with a third probe, as it does the title.
  - Windows: `CardRow.MeasureOverride` measures the line with `TextFit.Width`.
  - Rows without a line behave exactly as now.
- **Stacked mode rows:** the trailing group (chord, language, switch, chevron) sits under the line, at the text's leading
  edge, `Space.s` below. The glyph stays centred on the title and line, not on the whole row.
- **More shortcuts (macOS):** `ShortcutChip` is `.fixedSize()`. The title wraps instead (as on Windows).
- **Cases:** `testdata/row-fit-cases.json` gains the German / French / English Translate and Ask rows at the default and
  minimum widths, as measured. Both test suites read it.

**Acceptance**
- `default-de-keys.png`, `default-fr-keys.png`, `narrow-de-keys.png` and `wide-en-keys.png` on Windows: no mode line
  wraps to more than 2 lines. Translate's controls are under its line wherever its line would be under 240.
- macOS `default-fr-keys.png` shows "Non défini" whole.
- English `default-en-keys.png` on macOS is unchanged, apart from Translate if it stacks.
- WO-113's squeezed check passes on every `*-keys` picture.

**Kind / size** fix · M. **Files** `RowFit.swift`, `RowFit.cs`, `testdata/row-fit-cases.json`,
`DesignSystem.swift` (`RowLayout`), `DesignSystem.cs` (`CardRow`), both `ShortcutPage`s (`ModeRow`, `ShortcutChip`),
their tests.

### WO-111 — One name for a translation target (fix, SF-1)

**Why**
- A target has two names on two surfaces.
- In sentences and chords it's in its own language:
  - Links: "Traduire la dernière dictée en English" (`pr-119/*/fr-*/links-fr.png`);
  - Keys & modes: "→ English" in German and French.
- The panel localises it: "→ Englisch" (`macos/de-dark/popover-de.png`), "→ 英语" (`windows/zh-dark/popover-zh-ask.png`).

**Done looks like**
- `TranslationLanguage` gets `localizedName(in:)`, the UI language's name for it (English → "anglais", "Englisch",
  "英语"), from a shared table in `Translation.swift` / `.cs`, checked by `testdata/translation-name-cases.json`.
- Picker lists keep `nativeName` (each language in its own name, as system language menus show them). The pop-up's
  closed value uses the localised name.
- Every sentence and chord uses the localised name:
  - Links' "Translate the last dictation into …" (`LinksSection` on both apps);
  - Keys & modes' chord;
  - the panel's tile.
- "Other…" with a typed name still shows the typed name.
- **The panel's tile:** the chord and its target never break inside a word. The target is one unbreakable run, and "→"
  stays with the target ("Right Alt + Shift / → English"), not at the end of a line (`MenuPopover.swift`,
  `PopoverWindow.cs`).

**Acceptance**
- `links-fr.png` reads "… en anglais".
- `default-de-keys.png` reads "→ Englisch" on both apps.
- `popover-zh-ask.png` (Windows) doesn't break "英语".
- `popover-de.png` (macOS) has no "→" at a line end.

**Kind / size** fix · S. **Files** `Translation.swift`, `Translation.cs`, `testdata/translation-name-cases.json`, both
`ShortcutPage`s (the chord and `LinksSection` on macOS), `LinksSection.cs`, `TranslationSection.cs`, `MenuPopover.swift`,
`PopoverWindow.cs`, `i18n/strings.json`.

Batch A alone: **3.16.1**.

---

## Batch B: the cuts the probes miss

### WO-112 — Onboarding's last line wraps, and its link is a link (fix, MF-2)

**Why**
- On Windows, in French, the "More: Ask · Translate · Edit selection — Set them up in Keys & modes ›" line is wider than
  the window. It's clipped at both ends: "lus :" on the left, and no "›" on the right
  (`pr-119/windows/fr-light/onboarding-fr-4.png`).
- The link is in the body colour on Windows, and in the accent colour on macOS.
- The German and French keycaps ("Alt rechts", "Alt droite") fill the cap edge to edge (`de-dark/onboarding-de-4.png`).

**Done looks like**
- **The line** wraps, centred, within the page's text width:
  - Windows: a `WrapPanel`-style layout (or `RichTextBlock`) in place of the horizontal `StackPanel`;
  - macOS: the same rule, for when the line gets longer.
- **The link** is accent-coloured with a hover underline on Windows (`HyperlinkButton` styled as macOS' link). Its "›"
  stays with its last word.
- **The keycap** fits its label with at least `Space.s` padding. Where it can't, the label goes on two lines ("Alt" over
  "rechts", as English's "Alt" over "Right").

**Acceptance**
- `onboarding-fr-4.png` and `onboarding-de-4.png` on both apps, light and dark: the whole line shows, the link is
  accent-coloured, and the keycaps have clear padding.
- WO-113's clipped check passes on every onboarding picture.

**Kind / size** fix · S. **Files** `Onboarding.swift`, `OnboardingWindow.cs`.

### WO-113 — Cuts the probes miss, and a CI check that sees them (fix + CI, SF-2)

**Why**
- Every count in `trimmed.txt` and `wordbreaks.txt` is 0, yet the pictures show cuts:
  - the macOS sidebar's "Enregistrement et te…" at the minimum size (`pr-119/macos/fr-dark/narrow-fr-keys.png`);
  - Home's speed unit "Wörter/M…" (`macos/de-dark/narrow-de-home.png`);
  - French "80 / %" split at the space (`macos/fr-dark/hud-spending.png`);
  - the Windows key lines squeezed to one word per line (WO-110), and the clipped onboarding line (WO-112).
- The probes cover row titles, tiles and previews. They don't cover buttons, sidebar rows, stat units, lines wrapped to
  one word, or a panel clipped by its window.

**Done looks like**
- **The fixes:**
  - The macOS sidebar is wide enough for its longest page name in every UI language at the minimum window (measured
    from the names, with `SettingsWindow`'s ideal and minimum sidebar width, as Windows does already). The pane gives
    the width.
  - Home's stat unit wraps under the number rather than being cut (both apps).
  - Numbers and their units / "%" are joined by a no-break space in French. That's a string-level rule in the
    formatters, so `i18n/strings.json` isn't touched beyond the existing keys.
- **CI, `squeezed.txt`.** Both snapshot tools write every wrapped text block of 3 lines or more whose width is under 160
  px / pt, with its picture, text and width. `check_snapshots.py` fails on a new one, through `trim-allow.txt` as for cut
  lines. `test_checks.py` gets a passing case and a failing one.
- **CI, `clipped.txt`.** Every text block, and every button label, sidebar row and stat unit (probed as `FitProbe` /
  `TrimAudit` do rows), whose ideal width is more than its frame, or whose frame leaves the window's bounds. Same
  failure rule.
- **Docs:**
  - LOOP-LOG's 3.16.0 WO-106 line says "modes 3 × 2 in the column (six across withdrawn: it cut German and French)".
  - `docs/DESIGN.md` gets the line rule from WO-110 and the two checks.
- **Optional (judge's note, not required):** cap a Home mode tile at about 320 at wide and centre the grid, so the
  chevron isn't 300 pt from the name (`*/en-light-used/wide-en-home.png`).

**Acceptance**
- `narrow-fr-keys.png` (macOS) shows "Enregistrement et texte" whole.
- `narrow-de-home.png` shows "Wörter/Min." whole on both apps.
- `hud-spending.png` (fr) keeps "80 %" together.
- `squeezed.txt` and `clipped.txt` exist for every off-screen scenario.
- The summary lists them. They're empty once A has merged (until then, only `*/*/default-{de,fr}-keys` and
  `narrow-*-keys` are allowed, with a pointer to WO-110).

**Kind / size** fix + CI · M. **Files** `SettingsWindow.swift` (sidebar width), both `HomePage`s (stat unit),
`FitProbe.swift`, `UISnapshots.swift`, `UISnapshots.cs`, `TrimAudit.cs`, `scripts/ci/check_snapshots.py`,
`scripts/ci/test_checks.py`, `scripts/ci/trim-allow.txt`, `docs/DESIGN.md`, `docs/evolution/LOOP-LOG.md`.

### WO-114 — History reads at the minimum size (UI, SF-3)

**Why**
- At 860 × 540 / 844 × 531 the list keeps 260 and the reading pane gets about 270, so a Chinese dictation is 10
  characters a line, and the action bar covers the diff (`pr-119/windows/en-light-used/narrow-de-history-long.png`,
  `narrow-en-history.png`).

**Done looks like**
- Under a pane width of 360 (the rule lives in `HistoryKinds`, so both apps share it, with cases), the list narrows to
  220. If the pane is still under 360, the list and the pane share the page one at a time:
  - selecting a row shows the pane full width, with a "‹ History" back button at its top-left;
  - Esc or ⌘[ / Alt+Left goes back.
- The action bar sits below the content's last line, never over it, while the pane scrolls.
- At default and wide sizes nothing changes.

**Acceptance**
- `narrow-en-history.png` and `narrow-de-history-long.png` on both apps show the pane at 360 or more (or full width with
  a back button).
- `default-*-history` and `wide-*-history` are unchanged.
- The landing on a History record from Home's Recent still selects and shows it.

**Kind / size** UI · M. **Files** both `HistoryPage`s, `HistoryKinds.swift` / `.cs` (the width rule) and its cases.

Batch B alone: **3.16.1**.

---

## Batch C: a competitor feature

### WO-115 — Hands-free ends itself after a silence (feature)

**Why**
- Superwhisper and Aqua Voice end a recording when you stop talking.
- Here, a hands-free dictation (tap once) only ends on a second tap, Esc, or the maximum length (20 min). So after a
  long thought you have to reach for the key, and a forgotten one records 20 minutes of a room.
- `VoiceActivity` already measures speech on both apps (`VoiceActivity.swift`, `VoiceActivity.cs`).

**Done looks like**
- **Setting:** Recording & text › While recording › **"End hands-free after a pause"**, with Off · 2 s · 3 s · 5 s
  (default **Off**, so nothing changes for existing users).
  - Its line: "Stops and inserts when you stop talking."
  - A search entry for it.
  - It sits in a card that's balanced today (`layout.txt` Recording 367 / 434), so it goes in the right column's While
    recording card.
- **Behaviour:** only in hands-free, never in hold-to-talk.
  - The stop starts after the first speech, so it never fires before you've said anything.
  - It's measured on the recorder's level frames with `VoiceActivity`'s threshold. The rule lives in TypelessCore
    (`SilenceStop.shouldStop(levels:frame:after:)`) and is checked by `testdata/silence-stop-cases.json` on both apps:
    breaths, a cough, keyboard noise and music under the threshold don't count as speech.
  - When it stops, it's an ordinary stop: clean-up, insert, Send key and History, as a second tap would.
  - **In the last second** the HUD's stop button shows a closing ring and the word "Finishing…". Speaking again cancels
    it. Esc still cancels the whole dictation.
- **Logs:** "stop (silence 3.0 s)" in the session note, as other stops are noted.
- **Not now:** no change to Ask or Edit selection (they're hold modes), and no auto-stop in hold-to-talk.

**Acceptance**
- Unit cases pass on both apps.
- A new CI picture `hud-finishing.png` (both apps, en and de) shows the ring and "Finishing…" uncut.
- `default-*-recording` shows the new row in every language with no squeezed or clipped line (WO-113's checks).
- With the setting Off, the session notes and timings in the existing automation tests are unchanged.

**Kind / size** feature · M. **Files** both `GeneralPage`s, both `SessionController`s (and
`SessionController.Automation.cs`), `AudioRecorder.swift`, `Audio/AudioRecorder.cs`, `VoiceActivity.swift` /
`.cs` (or a new `SilenceStop` beside it), `testdata/silence-stop-cases.json`, `Settings.swift`,
`Services/AppSettings.cs`, both `SettingsIndex`es and `settings-search-cases.json`, `HUD.swift`, `HudModel.cs`,
`HudWindow.cs`, `i18n/strings.json`.

Batch C: **3.17.0** (a feature).

---

## Next round (not ordered)

- **Your own modes** (Superwhisper's custom modes, Wispr Flow's styles):
  - a named instruction with its own chord, at most 6;
  - each one a row in Keys & modes › Modes and a tile on Home.
  - It's planned after WO-110 has merged, because it touches `ShortcutPage` and `HomePage`.
- **Subtitles from a file** (MacWhisper's SRT / VTT): it needs segment timings from the provider.
- **WO-102** still parked. It needs the owner's key.
