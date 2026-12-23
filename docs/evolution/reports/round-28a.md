# Round 28, batch A: WO-194

*2026-12-23, on `claude/round-28a`. Nothing here was seen running: the Swift compiles on CI only, Windows was type-checked on
Linux, and the sizes below are worked out from 3.22.0's pictures.*

## What changed

- **The Modes card** lists Dictate, Ask, Edit selection, Translate, then Your modes. A row has its glyph, its name, at most
  one line ("Standard clean-up", "→ English"), its keys, its switch (Edit selection, Translate, your modes) and a ›. The folds
  are gone.
- **Every mode opens the same page** (`ModePage` on both apps; `ModeEditor` uses it too): "‹ Keys & modes", the name, What it
  does, How it runs, one column where narrow.
  - *Dictate:* the four strengths with their example and Try it (moved, not rewritten); its key, the same control as
    Dictation shortcut (Record, Reset, the ready-made keys, refusals and cautions); the clean-up model with "AI providers ›";
    "Your preferences and style ›".
  - *Ask, Edit selection, Translate:* what the folds held (switch, switch key and its clash, the languages with Other…, the
    whole help), with one line of how it's used. Ask's help was behind its row's "?"; it stands on its page.
- **Style** has one row, "Clean-up strength · Standard ›". AI providers' Strength row opens the same place.
- **Landings.** An anchor whose section is a built-in mode's name opens its page: Home's tiles, the panel's Ask, search's
  "Clean-up strength" and "Try it here", links on Style and AI providers. Home's and the panel's tiles of your modes open the
  editor. Search for a mode by name still lands on its row.
- **Back** returns to the rows, Home, Style or AI providers at the scroll position they had, on the row it was opened from.
  From search or the panel it goes to the rows. A click on Keys & modes in the sidebar always goes to the rows.
- **Search.** "strength", "light", "standard", "ai clean-up", "clean-up", "try it", "dictate" find the new places, and so do
  Style's old title in all nine languages. In Chinese "AI 整理" lists an app's "用 AI 整理文字" first: its title holds the words.
- The panel's strengths, the left column of Keys & modes and Apps are as they were.

## Acceptance

| Asked | Value |
|---|---|
| Every row in sight with three modes of your own, default size | The card gains one row of about 48. 3.22.0's card with the six examples still under it ended at 638 of 751 (Windows, de) and 583 of 760 (macOS, de), so New mode's row now ends near 545 and 490. zh, en and fr were shorter or equal |
| No row stacks its keys | Eight new cases in `row-fit-cases.json` (en, zh, de, fr on both apps): all inline |
| No setting lost | `settings-page-cases.json`: every old key has a home; three now lead to `keys/Dictate/Clean-up strength` |

The widths in the row-fit cases are read off 3.22.0's pictures; Dictate's own, which no picture shows yet, are estimates with
more than 100 to spare. `keys-custom-modes-*` will show the real ones.

## Pictures

New, in en-light-used: `keys-dictate-en`, `keys-ask-en`, `keys-edit-en`, `keys-translate-en`, `keys-dictate-de`,
`narrow-de-keys-dictate`. Gone: `keys-modes-open-en`, `style-try-en` (their places are `keys-translate-en` and
`keys-dictate-en`). The English inventory without the used ones goes from 86 to 84 (as `test_checks.py` counts it); en-light-used
adds 20 instead of 14.

## Checks

| Check | Result |
|---|---|
| `i18n/check.py`, twice | 1,213 strings, 7 languages, 0 problems |
| `test_design_tokens.py` | 38 passed; the three new files are in its strict list |
| `test_settings_index.py` | 12 passed |
| `dotnet test` (core) | 888 passed, 12 skipped (the performance ones, as before), 0 failed |
| `scripts/ci` tests, all | 187 passed |
| Windows app type-check | 0 errors; the 4 warnings are in code this doesn't touch |
| Swift | not compiled here |

`git diff --stat 37c3fe74 -- …Prompts.swift …Prompts.cs …AudioRecorder.swift …AudioRecorder.cs`: empty

## For the merge

- **Batch B.** `ModeEditor`'s frame and columns are `ModePage` now, so its body differs where the Examples line goes (the
  instruction's section itself didn't move). `ModeEditor.swift`'s initializer has a new `backTo:`. I left both `TryIt`s alone:
  their comments still name "Style's AI clean-up" and `style-try`.
- **Everyone, Windows:** `PageBase.Land` and `LandOnOwn` take a `SettingsAnchor`; `SettingsAnchor` has `Opens`.
- **Picture counts** in `test_checks.py` (84) will conflict with another batch's.

## Not done, and what to look at in CI

- Back's scroll position isn't tested: it needs a running window. On macOS it's the riskiest part (`PageScroll` puts the
  page back over up to 0.25 s while its rows are laid out).
- `keys-dictate-de` and its narrow twin are the likeliest to trip the cut and squeeze gates: long German in a 40 % column.
