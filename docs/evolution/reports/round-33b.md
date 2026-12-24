# Round 33, step 1, batch b: the tokens and the shared parts (WO-218a)

On `claude/v4-stage`, both platforms. No version bump, no new strings, no prompt touched, no feature removed.

Swift isn't built on this machine: CI is its first compile. The Windows app was type-checked, not run. **No picture was taken here**, so
what only a picture shows is in the table at the end.

## What changed

- **The grid.** A page's column stands 32 in from the sides (was 40), a card's content 20 (was 16), 16 to 24 between parts (as it was).
- **Cards by light** on macOS: `CardSurface` (the shadow there was, and half a point of light round it; one point in Dark), new token
  `card.lift`. An outline only under Increase Contrast. Windows keeps its hairline. What floats over a page keeps its edge.
- **`text.stage`**: 17, with 8 between lines (Windows 17 px on 29 px lines).
- **One motion of a choice**, 180 ms: `Motion.choice` / `Motion.ShowChoice`. History's detail has it on both, tabs (`SheetSegmented`) on
  macOS. None with reduced motion, nor in the pictures.
- **The warning's colour** in Light is `#8A6700` (was `#A87E00`, 3.26 to 3.72:1).
- **`Stage`** on both. It takes `ModeSampleView`'s place (that view is gone; the files keep their names): every mode page shows its sample
  on it now, a card of its own over the rows' (`CardSection`'s `lead` / `Lead`). The onboarding's example is the stage unframed, as it
  looked. Home's band takes its wash from the same place (`StageWash`).
- **`ListDetail`** on both, taken from History, and **History is on it**: same widths, folding, keys and screen reader order.
  `HistoryPaneLayout` is `ListDetailLayout` in both cores, with Modes' widths beside History's.
- **`RunsCard`** on both. No page uses it yet.
- `docs/DESIGN.md`: new paragraphs for the ground, the stage, list and detail, How it runs; the old sizes, the outlined cards and the line
  from mark to mark are out.

A mode of one's own shows up to three lines of what's said (was one): beside each other, one line would leave the left side empty.

## Contrast, computed from the tokens (at least 4.5:1)

| | Panel | Page | Control's fill | The stage's warmest corner |
|---|---|---|---|---|
| Text, Light / Dark | 17.0 / 14.1 | 15.5 / 15.6 | 14.9 / 11.9 | 15.9 / 10.6 |
| Quiet text, Light / Dark | 6.1 / 7.0 | 5.5 / 7.8 | 5.4 / 5.9 | 5.7 / 5.3 |
| Warning, Light / Dark | 5.2 / 11.7 | 4.7 / 12.9 | 4.6 / 9.9 | (a triangle only) |

`test_design_tokens.py` now holds the quiet text to it on the stage too, and the warning on the first three.

## How to build with it

The names are the same on both; each file's doc comment has an example to copy.

| | macOS | Windows |
|---|---|---|
| The stage | `Stage(state:hint:line:note:) { said } got: { } button: { } actions: { }` | `new Stage(said, got, button:, actions:) { Hint }`, then `.State`, `.Line`, `.Note`, `.Problem` |
| What's said, what's written | `StageSaid`, `StageText(_, isStale:)` | `Stage.Said`, `Stage.Text`, long ones in `Stage.Bounded` |
| Try it's field and button | `StageField(text:label:)`, `StageButtonStyle()` | `Stage.Field`, `Stage.InkButton` |
| A mode's sample | `FixedModeSample`, `OwnModeSample` | the same |
| A stage over a section's rows | `CardSection(title:, lead: AnyView(…))`, with its own room under it | `CardSection.Lead` |
| List and detail | `ListDetailFrame.panes(page:list:)`, `ListDetail(…)`, `ListDetailKeys` on the list | `new ListDetail(list, detail, title, widths)`, `InstallKeys(this)`, `ShowDetail()` |
| How it runs | `RunsCard { RunsRow { … }; RunsRow(wide: true) { … } }` | `new RunsCard()`, `.Add(row, wide: true)` |
| A choice | `.animation(Motion.choice, value: selected)` | `Motion.ShowChoice(element)` |

- **The stage needs a card 600 wide** to have its sides beside each other. In today's left column (about 506) it stacks. On Modes, with
  `ListDetailLayout.modes` (a list of 232), it gets about 612 at 1180 × 760. Give it the whole detail, not a column of it.
- The stage is a card: never among a `CardSection`'s rows. Nothing else on its page is amber or crimson.
- Try it is `sample` until the button is pressed, `running`, then `result` or `error`. While it runs keep the old words in: they're dimmed.
- In a `RunsCard` leave the `CardDivider`s out: every row has its own line. Landings work as before.
- macOS: take the panes from the page's own width in a `GeometryReader`, as `HistoryPage` does, not from a measured one.
- The hint and Try it's name in the examples may not be in `i18n/strings.json` yet: add them with their seven languages.

## Checks

| | |
|---|---|
| `dotnet test` (the core) | 993 passed, 0 failed, 15 skipped (the timing tests, as before) |
| `scripts/ci` unit tests | 213 passed |
| `i18n/check.py` | 1291 strings, 0 problems |
| Windows app, type-check | no errors, the 4 warnings there were |
| Swift | read through line by line, not compiled. That found one real clash (the onboarding had a `Stage` of its own; now `StepsWash`) |

## To look at on CI

| What | Expected |
|---|---|
| Every settings page | the content 20 in from a card's edge and the column a little wider; nothing newly cut |
| A mode's page, Light and Dark | the stage stacked, warm at its top left; on macOS no outline round any card, but the card still parts from the page |
| `history` pictures | the same frame; the panes up to 16 wider, from the grid |
| `hud-*` | the same, pixel by pixel |
| The onboarding's example | as it was |

## Not done

- The stage side by side and `RunsCard` are in no picture until step 2 puts them on a page.
- Windows' segments (`SegmentedChoice`) switch at once, as before.
