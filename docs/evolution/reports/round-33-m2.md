# Round 33, batch M2: WO-218 on macOS

*Home, Words with You, Settings' three tabs, the look of History and Apps, and both cores for what they need.
Written without a Mac: no Swift here was compiled, no picture was looked at. CI says both.*

## What changed

- **Home** (`HomePage.swift`, new `HomeCards.swift`). Once it's in use: the band (no crimson rule: crimson means "written"), the
  notice of requests with no price right under it, **Recent** (six, two lines each, the newest at the caret) beside **Activity**
  (heatmap, then four figures; the spend's period on its row), Teach a mode, the strip of modes, each opening `modes/<id>`. More than
  six scroll sideways. The first run keeps its stage, Try it here and the three tips.
- **Words with You** (`StylePage.swift`, `AboutMeCard.swift`: `YouCard`). The stage shows up to three of the user's own words as heard
  and as written (`WordSample`). Under it Vocabulary and Snippets, and You at 332 on the right. From a column of 820
  (`Sheet.twoColumnsFrom`; the window at 1180 has 908) both stand side by side and **the tabs go**, since there's nothing to choose;
  below it the tabs stay, a page each. Why: at 588 two halves would leave the vocabulary 230. A link to either still lands on its part.
- **AI providers** (`AIProvidersPage.swift`, `ModelsPage.swift`, `ProvidersPage.swift`, new `ModelFlow.swift`). The way from Your voice to
  At the cursor with the two models on it; Speech to text beside Clean-up; Providers (Add provider its last row) beside Spending (this
  month and its split, the limit, Prices). Clean-up's backup is a pop-up on its own row. A missing key's banner is over the stage. The
  line with the month's spend and the Add button is gone: Spending and the list's last row say it.
- **General, Recording & text, Apps** follow from the shared parts (labels on the panel's edge); no code of theirs changed.
- **History**: a dictation, file or translation whose text differs from its transcript has the two on the stage (Heard, Written). A
  long transcript is folded at six lines with Show all, because at 1180 the detail is under 600 and the stage stacks: the text
  must stay in sight. Edits and questions keep the text alone.
- **Shared** (`DesignSystem.swift`): `SheetPairs`; `CardSection.accessory` and `.fills`, its label and footer on the panel's edge;
  `BoundedList.rowHeight`; `SheetLinkButtonStyle(glyph:leading:)`. Gone, unused: `StatTile`, `ModeTile`, `SpendSummaryLine`, `ProvidersAddButton`.

## A keystroke in Words

What one rebuilt in 3.25.0: every row in sight with its measuring, and for each learned word a question to the system's spelling checker
per misheard form. Now the field belongs to the list alone, so nothing else of the page draws; rows and counts are made once per change of
the words; rows have one height and aren't measured; a row that stays isn't drawn again (`Equatable`); the spelling checker is asked when the
pointer or keyboard comes to a row; the filter compares UTF-8 bytes. **Not measured**: CI's `measure` has the figure
(target 16 ms; it was 70, p95 127), and "Words opens" (target 150 ms; it was 201).

## Core written here (W2 finds both sides)

| | macOS / Windows | Shared cases |
|---|---|---|
| `HomeLayout`, `SpendPeriod` | `HomeLayout.swift` / `HomeLayout.cs` | `testdata/home-page-cases.json` |
| `WordSample` | `WordSample.swift` / `WordSample.cs` | `testdata/word-sample-cases.json` |

## The README's table

| Row | |
|---|---|
| Sidebar rows (tile, search, status, links, warning dot) | done in step 1, untouched |
| Home: Hold Fn, time saved, 30 days, Scratchpad | done, the band |
| Home: words, speed, dictations, spend with its period | done, four rows in Activity |
| Home: Activity, streaks; "Less … More" | done, the legend's meaning in its "?" |
| Home: Recent | done |
| Home: tiles; the switches of Edit selection and Translate | done, the strip; switches in Modes (M1) |
| Home: Live preview; Learn my style | in Recording & text and the panel; in You |
| Home: first run, teach a mode, prices missing, permissions | done |
| History | done; everything else in its place |
| Apps | done, the look only (question 5) |
| Words: vocabulary; import and export; the two switches; snippets | done |
| Style: About me; learned style; preferences | done, You |
| Style: clean-up strength (a link) | gone from You as the table says; Modes › Dictate, and AI providers' Strength › |
| Recording & text | done, the same rows |
| AI providers: models; where, language, strength, backup, offline, host, price, download | done |
| AI providers: providers; missing key; spending | done |
| General: both rows | done, the same rows |

Not as drawn: "learned Dec 20" under the learned style (no date is stored); the Speech card of a model has no price (OpenRouter bills it per
request).

## Checks

| | |
|---|---|
| `i18n/check.py`, twice | 0 problems |
| `test_design_tokens.py` | 40 passed |
| `dotnet test` (Windows core, the shared cases) | 1000 passed, 15 skipped (the performance tests, as always here) |
| `unittest discover` in `scripts/ci` | 214 passed |
| Windows app, compile only | 0 errors |
| Swift build and tests, pictures, budgets | **not run**: CI only |

## For the merge

- `HomeCards.swift`, `ModeStrip.symbol(of:)` returns "sparkles" for a mode of one's own: M1's `ModeIcon` goes there.
- `CardSection`'s label and footer moved to the panel's edge on every page, M1's too.
- New pictures: none; `words` and `words-you` show the same two halves where it's wide. `settings-ai` and the two of Words stay `single` in
  `layout.txt`: `SheetPairs` isn't `SheetColumnsLayout`.
- The settings index still says "More providers" for the row that reads Add provider, so old links hold on both platforms.
- New strings (all seven languages) are in `i18n/strings.json`, each beside a related one; `TranslationsJSON.swift` is generated: take
  either side and run `i18n/check.py`.
- `docs/DESIGN.md`: two bullets of its own after **How it runs**; one sentence changed in Home, About me, Words' one list, Hue tiles and AI
  providers.

## Look at first in CI's pictures

German and French in You's card (332 wide), the two switches under the vocabulary (a row each where they don't fit), the model cards'
second line, and AI providers at `narrow-*`.
