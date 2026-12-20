# WO-51 report: no block grows without bound

Branch `claude/wo-51`. Work order: every list or section whose height grows with the user's data (or with a Show all
toggle) keeps the page's proportions at any data size, on both apps.

## What was found (before this branch)

| Page | List | Before | Grows with |
|---|---|---|---|
| Providers | Your providers | every provider set up, one row each, opening in place (key, address, Test) | providers added (up to 17 today; any number in principle) |
| Providers | Add a provider | every cloud provider not set up, one row each: 16 rows in a first run, the right column 770 pt tall beside a 530 pt left one | the provider catalogue |
| Providers | On this computer or your own server | on-device + Ollama, LM Studio, Custom | fixed (4 rows): left as is |
| Vocabulary & Style | Vocabulary terms | the newest 12, then "N more" + **Show all**, which expanded inline to all (up to 100) | terms (≤ 100) |
| Vocabulary & Style | Learned terms (Spelling) | the newest 5, then "N more" + **Show all**, expanding inline | every correction learned, unbounded |
| Vocabulary & Style | Snippets | every snippet, one row each, the editor opening in place | snippets, unbounded |
| Apps | App profiles | every app, one row each, the open one's fold (≈ 400 pt) inline | apps added, unbounded |
| Apps | Recommended settings | three kinds, each "first three names +N" | fixed: left as is |
| Models | Model picker popover / browse menu | its own 280-pt scrolling list; the native menu groups by vendor past 40 | already bounded |
| Home | Recent, setup issues, tips | Recent is 5 rows; issues and tips are fixed sets | already bounded |
| Menu-bar panel | Recent | `PanelMetrics.recentRows` | already bounded |
| History, Scratchpad | dictations, notes | their own scrolling panes | already bounded by the window |
| Shortcut | actions, links examples | fixed enums | fixed |

## What each does now

One shared component per platform, `BoundedList` (macOS `DesignSystem.swift`, with `SheetSearchField`; Windows
`UI/DesignSystem.cs`), and one shared filter in both cores, `ListFilter` (cases in `testdata/list-filter-cases.json`,
run by both test suites).

- Up to `list.maxHeight` (340: about seven rows, so the row cut by the edge says there is more) a list is just its
  rows, a hairline apart, exactly as before. Past it, it scrolls inside the panel. The scroll bar sits at the panel's
  edge: the list takes the panel's 16 inset back and its rows keep it, so a row's hover fill isn't clipped. A fade of
  the panel's colour (`list.edgeFade`, 24) covers each edge that has more rows past it. High contrast on Windows has no
  fade; the scroll bar shows it.
- Lists whose rows open in place (your providers, snippets, app profiles) are bounded at `list.maxHeightTall` (520), so
  one open row fits. The row just opened or added is scrolled into view inside the list, by the least scroll that
  shows it. The page itself never scrolls for it: macOS uses the inner `ScrollViewReader` with no anchor, Windows
  `ChangeView` on the inner viewer only.
- From `list.searchFrom` (9) rows a list has a search field over it: "Search providers", "Search learned terms",
  "Search snippets", "Search apps". It shows a magnifier on the control fill, and Esc or ✕ clears it. When nothing
  matches it says "Nothing matches “…”". A row is kept when every word typed appears somewhere in its text, in any
  order, ignoring case, accents and width, and ignoring the text's spaces ("open ai" finds OpenAI). The field stays
  while it holds text, even if removing rows takes the list under 9.
- Your providers and Add a provider are both bounded lists with search. Yours is tall.
- The vocabulary keeps all terms, newest first, in the list. **Show all is gone, but every term is still there.** The
  add field filters the list as you type, so the page has one field, not two, and you see the terms like the one you
  are adding.
- Learned terms keep all of them, newest first, with search from 9. **Show all is gone.**
- Snippets are a tall bounded list with search. The editor for a new snippet stays after the list.
- App profiles are a tall bounded list with search. The open fold stays in the list.
- Two columns: no column can now grow past about 520 + its other sections. In the default first run, Providers' right
  column drops from 16 rows (≈ 770 pt) to the search field plus 340.

The metrics live in both DesignSystem files (`list.maxHeight`, `list.maxHeightTall`, `list.searchFrom`,
`list.edgeFade`), and `test_design_tokens.py` keeps them equal.

New strings: 5, each with its 7 translations ("Search providers", "Search learned terms", "Search snippets", "Search
apps", "Nothing matches “{0}”"). Two are no longer used and were removed: "Show all" and "{0} more".
`TranslationsJSON.swift` was regenerated.

DESIGN.md §UI has a new **Bounded lists** bullet, and the Vocabulary & Style bullet no longer mentions Show all.

## CI pictures

- `--crowded`: run_snapshots.py passes it in the English off-screen scenarios (en-light, en-dark, en-light-used). Each
  app then captures `crowded-en-providers.png`, `crowded-en-style.png` and `crowded-en-apps.png` at the wide size, right
  after the page's `wide-*`. The data: eleven providers listed as yours, 60 vocabulary terms (Chinese among them), 14
  learned terms, 14 snippets and 24 app profiles, the first one open. Nothing is saved. On macOS the vocabulary (a
  stored setting) is put back afterwards. On Windows the stored settings are in the scenario's own data folder and are
  also put back. The default `wide-*` / `settings-*` Providers pictures already show the 16-row Add list bounded with
  its search field.
- check_snapshots.py: `CROWDED_PAGES` and `CROWDED_LANGUAGES` are in the inventory. Each crowded picture must be the
  size of its page's `wide-*` picture, and on macOS 1000 pt tall. test_checks.py has a new test plus updated counts
  (51 pictures for en).
- `bottom-*` still differs from its first screen: Providers, Style and Apps remain taller than one screen at the
  default size. The page scroll view is still the largest in `pageScrollView`.

## Tests

- `python3 i18n/check.py`: 874 strings, 0 problems.
- `python3 scripts/ci/test_design_tokens.py`: OK (32).
- `(cd scripts/ci && python3 -m unittest discover -p 'test_*.py')`: OK (107).
- `dotnet test windows/tests/TypelessCore.Tests --nologo`: 613 passed, 7 skipped, 0 failed (including `ListFilterTests`).
- Swift's `ListFilterTests` was written, but it can't run here.

## Build risks (no Swift or WinUI toolchain here)

- **Swift:**
  - `onGeometryChange(for:of:action:)` and `onScrollGeometryChange(for:of:action:)` (macOS 15+; the target is 26) are
    written with trailing closures. The second closure is multi-statement with an explicit `return`.
  - `BoundedList`'s memberwise init takes an `@ViewBuilder` closure property, `row`. The struct has private `@State`,
    the same pattern as `CardRow`.
  - Private nested types (`ScrollEdges`, `EdgeFade`) live inside the generic struct.
  - `ForEach(Array(shown.enumerated()), id: \.element.id)`.
  - Negative padding (`-Sheet.panelInset`).
  - The search-key closures with nested string interpolation (`"\($0.term) \($0.heardAs.joined(separator: " "))"`)
    may be slow to type-check. If the compiler gives up, lift them into static functions.
- **WinUI:**
  - `LinearGradientBrush` / `GradientStop` and `Windows.UI.Color.FromArgb` (both already used in OnboardingWindow).
  - `ScrollViewer.ChangeView(null, y, null, bool)` and `TransformToVisual(...).TransformPoint`.
  - `Grid.Padding`.
  - A `UserControl` that sets its own `Visibility` in its constructor. `SectionBody` follows it, so an empty list hides
    the panel as an empty section did.
- **Behaviour to watch in the CI pictures and in use:**
  - Nested scrolling with a wheel over a bounded list. WinUI chains to the page at the list's end. macOS scroll views
    don't always hand the wheel on, so the page may need the pointer outside the list. This trade-off is inherent to an
    inner scroll.
  - The NoteEditor inside an open app fold or snippet editor is now inside a scroll view. Its `OverlayScrollers` probe
    looks the text's scroll view up by point, which should still find it.
  - Landing (search / Fix) on a provider inside the tall list should still scroll both views; check `landed` pictures
    and a Fix from Home.

## Not done

- Nothing in CleanupDiff, readme_images.py, the README screenshot CI, AudioRecorder* or the HUD was touched.
- No "Show all" sheet or popover was added. The bounded panel plus search made every row reachable in place, so one
  pattern covers every case.
