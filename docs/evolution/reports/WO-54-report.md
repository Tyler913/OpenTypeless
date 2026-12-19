# WO-54 report — Even columns and cards with no holes

Branch `claude/wo-54` (on top of WO-51/52/53/55). Swift and WinUI were not built here; CI must build them.

## What changed

1. **`SheetColumns` places its closing sections by measured height** (`DesignSystem.swift` `SheetColumnsLayout`,
   `SettingsPage.cs` `SheetColumns`). The page's own left and right sections stay where the page puts them, because
   moving those would shuffle sections under the pointer when a fold opens (Providers' cards, Shortcut's links, Apps'
   rows). The sections in `last:` / `Last` now go one at a time under whichever column ends higher (left on a tie), not
   always under the left. In one column, and in reading order, they still come last, so the narrow order and the
   keyboard/Narrator order don't change. The rule is a pure function, `ColumnBalance.lanes` / `ColumnBalance.Lanes` in
   TypelessCore on both. Both test suites read `testdata/column-balance-cases.json`: 8 cases, including General's.
   On macOS each `last` section is now its own layout subview (`Group { last }`); left and right are still a VStack each.
2. **General is split again** (both): left Permissions + Inserting text; right Microphone + While recording +
   Preferences; closing Settings file + Updates. The one-column order (P, I, M, W, Pr, S, U) is the same as before. Old
   en-light wide picture, by section: left 120+258 = 402, right 172+258+168 + 2 gaps = 646; S (74) and U (123) both go
   left, giving **647 vs 646** (before: 671 vs 771, 100 apart). Windows has the same sections and row counts (Windows
   rows are 48 tall), so it should even out the same way, and if a language makes a column longer the measured rule
   follows it.
3. **Models**: Spending already closed the page (`last`). It now goes under the shorter column. On the old pictures
   that is Clean-up, so the columns end about 116 apart instead of 158 (estimated).
4. **Onboarding step 4** (macOS): the three `GestureCard`s fill the row's height (`maxHeight: .infinity`, and the HStack is
   `fixedSize(vertical)`), so all three are as tall as Hold to talk. Windows was already equal (Grid + Stretch,
   `windows/en-light/onboarding-en-4.png`).
5. **Onboarding step 1** (Windows): `BeforeAfter` had `MinHeight = 132` on the card itself, which left ~55 empty under
   its two lines. The card now hugs its content and is centred in a 132 control, the way macOS' outer
   `.frame(minHeight:)` does it, so the step doesn't move while the cleaned line slides in.
6. **Home Activity card** (both): the grid is centred vertically in the room under the title (macOS
   `.frame(maxHeight: .infinity)` between the paddings; Windows `VerticalAlignment.Center`). The ~50 pt strip under it is
   gone.
7. **Home "How it works" columns** (both): the icon, title and caption rows now line up across the columns. On macOS each
   title is measured (`onGeometryChange`) and given the tallest title's `minHeight`. On Windows the card is a 3-row grid
   with the hairlines spanning all three rows. The title carries "title. line" for Narrator and the line is Raw, so each
   tip is still one stop. A caption that wraps to two lines next to one-line captions is just how text flows, and is left
   as it is.
8. `docs/DESIGN.md`: the `SheetColumns` rule, General's new split, and the sibling-card rule.

## Acceptance status

- General: 647 vs 646, worked out from the old picture's section heights. It needs the new pictures to confirm. Shortcut
  and Style were already within about 15 pt with the links fold closed.
- **Apps and Providers can't reach ≤ 24 pt by moving whole sections.** Apps is one section per column. Providers has one
  growing section on each side, and WO-51's bounded lists already cap the long one (340/520). Hitting 24 pt there would
  need cards stretched to fill (empty card area) or sections split, and I did neither. Shortcut with the links fold open
  is the same: the fold is the user's choice.
- Onboarding 4 (macOS) and Home's Activity and tips: equal by construction. Needs the next CI pictures for the ±1 px
  check.

## Tests

- `python3 i18n/check.py`: 0 problems. `python3 scripts/ci/test_design_tokens.py`: OK. `scripts/ci` unittest: OK.
- `dotnet test windows/tests/TypelessCore.Tests`: 621 passed, 7 skipped, including the new `ColumnBalanceTests`.
- Swift `ColumnBalanceTests` added (`macos/Tests/TypelessCoreTests`), same cases. Not run here.

## Build risks

- macOS: `Group { last }` inside a custom `Layout` should flatten into one subview per section. That's how SwiftUI layouts
  treat `Group`, but it hasn't been compiled. `onGeometryChange` was already used in `HomePage.swift`.
- Windows: `Grid.Padding`, `Grid.SetRowSpan` and `TypelessCore.ColumnBalance` (fully qualified in `SettingsPage.cs`) are
  standard. `GeneralPage.cs` adds `recording` to the right column after the microphone, so the variable is used later
  than before.
- No new user-facing strings.
