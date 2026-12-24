# Round 33, batch W2: Home, Words with You, the three Settings tabs, History and Apps on Windows (WO-218)

Branch `claude/v4-w2`. Nobody has seen these pages run: the app doesn't start here, so heights and widths are computed and the
pictures are CI's to make.

## The README's rows

| Row | State | Where |
|---|---|---|
| Hold and speak, Time saved, 30 days, Open Scratchpad | done | Home's stage band; the crimson rule under the figure is gone |
| Words, speed, dictations, spend with its period | done | four rows under Activity, in its card |
| Activity, streaks | done | 16 weeks; "Less … More" is in the tooltip |
| Recent | done | beside Activity, six, two lines each, the newest at the caret, a mode's name where one ran |
| Tiles for the modes | done, but not as written | the strip at the foot (`ModeStrip`); see "Decided otherwise" |
| Edit selection's and Translate's switches | gone from Home | on the mode's page (W1) |
| Live preview | done | Settings › Recording & text › While recording |
| Learn my style | done | Words › You |
| First run, teach a mode, prices missing, permissions | done | the band with its checklist, Try it here and the tips; the notices over the band; Teach a mode and the prices under the two cards |
| History | done | same place; the transcript and the text on the stage's two sides, a question and its answer too |
| Apps | look only | Step 1's cards and grid; nothing else changed (the orders' decision 5) |
| Vocabulary; Import, Export, count; learn and context switches; Snippets | done | Words, left: transfer on the title's line, the count in the segments (alone under the segments' threshold), one line of switches under the list, ✕ on pointing or with the keyboard, and in the row's menu |
| About me; Learn my writing style; clean-up preferences | done | You, one card beside Words |
| Clean-up strength (a link) | gone from You | Modes › Dictate |
| Recording & text | done (Step 1) | the same rows in the same two columns; missing permission: its row with Grant… first on the left |
| The two models, Change | done | `PipelineStage`, in the voice's order |
| Where it runs, language, strength, backup, offline, host, price, download | done | two columns under it, one a step |
| Providers | done | left; "Add provider" is its last row, instead of a button and a row |
| A key is missing | done | over the stage |
| Spending | done | right: the month, its split, the limit, Prices |
| General, both rows | done (Step 1) | with the three links under About & diagnostics |

## Decided otherwise

- **The strip has rows instead of scrolling sideways.** More modes than fit stand in rows of nearly one length: nothing is out of
  sight, and a mouse without a tilting wheel scrolls sideways badly. M2's `HomeLayout.Strip` scrolls; its other numbers (340, 720, six
  rows) are the ones used here.
- **Words and You side by side** from 820 of page width (the window as it opens has 892); the tabs go then, as both are in sight. At
  960 and at the minimum the tabs stay, one half at a time. So `default-*-words` and `default-*-words-you` show the same page.
- **Words' stage shows the list's own words** (`WordSample`, M2's), not the picture's sentence; without a misheard form, the example.
- **History:** a transcript over 400 letters (200 Chinese characters) isn't put on the stage, since the page would open on what was
  said instead of what went in; it stays under "What clean-up changed". A text nothing changed stands there alone.
- **No "learned Dec 20"** under the style note: that date isn't stored. The section labels stay 20 in, as in Step 1.

## Allocations on opening

- Every row made its "?" with a flyout, an icon tile and a landing highlight; now each is made when it shows.
- General and Recording & text each built both pages (some 25 rows, 6 pop-ups) and showed half: each builds its own.
- Home's 112 squares and 30 bars were an element and a brush each; they're one shape a colour.
- Not measured: CI's `measure` run has to say what it brings.

## Core written here

- `RowFit.StripColumns`, `RowFit.ActivityCard`, `ActivityCardCell` with tests: keep beside M2's `HomeLayout`, or fold in.
- `WordSample.cs`, `WordSampleTests.cs`, `word-sample-cases.json`: copies of M2's files; take M2's.

## At the merge

- **`test_checks.py` `test_inventory_matches_both_apps` fails on this branch alone**: the checks and Windows declare Words, You and AI
  providers two-column, macOS doesn't yet. `SettingsWindow.swift` needs `case .modes, .words, .you, .recording, .general, .ai: return
  .twoColumn` and `case .apps: return .single` (with that, the test passes; tried and put back). If macOS keeps one column there, the
  lists in `check_snapshots.py` need a platform.
- `SettingsIndex` still says "More providers", "Backup provider", "Backup model ID" and "Limit"; Windows leads them to the new rows.
- `i18n/strings.json`: "Heard" and "Written" are M2's word for word; keep one of each.
- `docs/DESIGN.md`: one new block after "What you say, what you get". The long paragraphs on Home, Models and Providers describe
  3.25 in places; I left them, since M2 edits the same lines. They should go at the merge.
- `Stage`: `said` may be null (what's written alone), and `GotTitle`. The Modes pages aren't affected.
- No new snapshot names. Pictures that change a lot: `*-home`, `*-words*`, `*-settings-ai`, `*-history`, `crowded-*-words*`.

## Checks

- `i18n/check.py`: 1302 strings, 0 problems. `test_design_tokens.py`: 40 pass.
- `dotnet test`: 1007 pass, 0 fail, 15 skipped (the performance ones, as always here).
- Windows app type-check: 0 errors, the 3 warnings it had.
- `scripts/ci` tests: 214 run, 1 fails, the one above.

## Not done

- Nothing was run or seen. To look at first: the crimson lines under Words' stage (placed from the text's own rectangles), the actions
  that show on pointing, the way across AI providers' stage in German, and `history-redone`'s first earlier version, which has moved
  down by some 90 px and should still be above the bar.
