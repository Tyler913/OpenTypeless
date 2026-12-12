# WO-27 report: lists that read at a glance

*Worker, 2026-12-12. Branch `claude/wo-27`, from the round-6 head `569b0ac` (2.13.0 plus the round-6 plan). Both
platforms, in step. Neither the Swift nor the .NET toolchain is available here, so neither build nor `swift test` /
`dotnet test` was run: CI is the first build of this work.*

**Merge order.** As the plan says, this order merges last. `test_spacing_strict_files_are_marked` **fails on this branch
alone**, on exactly the five files WO-25 and WO-26 mark (`HomePage.swift`, `Pages/HomePage.cs`,
`SettingsWindow.swift`, `UI/SettingsPage.cs`, `UI/SettingsWindow.xaml.cs`). Every other check passes. Rerun
`python3 -m unittest discover -s scripts/ci -p 'test_*.py'` after the batch is merged: `lint_spacing` then also covers
those files as WO-25 and WO-26 left them.

## 1. Short stamps in the panel

### The rule (TypelessCore)

- `macos/Sources/TypelessCore/RecentStamp.swift` (new): `struct RecentStamp { kind: Kind; date: Date }`,
  `init(_ date:, now: = Date(), calendar: = .current)`. `Kind`: `time`, `yesterday`, `weekday`, `monthDay`,
  `monthDayYear`.
- `windows/src/TypelessCore/RecentStamp.cs` (new): `sealed record RecentStamp(RecentStampKind Kind, DateTimeOffset Date)`,
  `Of(date, now, zone)` and `Of(date)` (now, `TimeZoneInfo.Local`); `Name(kind)` gives the fixture's names. The enum is
  top-level (`RecentStampKind`), because a nested `Kind` would clash with the record's `Kind` property.
- The rule: count calendar days in the calendar's (zone's) time zone between the dictation's day and today's.
  - 0 → `time`;
  - 1 → `yesterday`;
  - 2–6 → `weekday`;
  - anything else (7 or more, or a day to come after a clock was set back) → `monthDay` if the year is now's, else
    `monthDayYear`.
  - macOS counts with `calendar.dateComponents([.day], from: startOfDay(date), to: startOfDay(now))`, Windows with the
    difference of the two `TimeZoneInfo.ConvertTime(…).DateTime.Date`s. So a 23- or 25-hour day is still one day.
- `testdata/recent-stamp-cases.json` (new), 30 cases. Each has `zone` (IANA), `windowsZone` (for Windows without ICU,
  as `export-cases.json` does), `now`, `date` (ISO 8601 with offset) and `kind`. They include:
  - midnight exactly (today) and a second before it (yesterday);
  - exactly 6 days (weekday) and exactly 7 days (date), at both ends of the day;
  - the year's turn: New Year's Eve from New Year's Day is "yesterday", four days back is still a weekday, and a week
    back is a date with its year;
  - US DST start (a 23-hour gap is yesterday, the short day is today, six and seven days across it) and end (the long
    day is today, 25 hours back is yesterday);
  - the same two instants as yesterday in Shanghai and UTC but today in Los Angeles, and Berlin seeing UTC's New Year's
    Eve as this year;
  - a clock set back: later today is still `time`, a day to come is a date.

  I checked every expected kind with an independent Python reference (`zoneinfo`) before writing the file.
- Tests: `macos/Tests/TypelessCoreTests/RecentStampTests.swift` and `windows/tests/TypelessCore.Tests/RecentStampTests.cs`
  (new). Each reads the fixture, builds the zone's calendar (Gregorian with `timeZone` set) or `TimeZoneInfo`, and checks
  the kind and that the date is the dictation's.

### The panel

- **macOS** `MenuPopover.swift`: `RecentRow.stamp(of:)` formats the kind in `Locale.app`:
  - `time`: `appFormatted(time: .shortened)`, as before;
  - `yesterday`: `L("昨天", "Yesterday")`;
  - `weekday`: `.dateTime.weekday(.abbreviated).locale(.app)`;
  - `monthDay`: `.dateTime.month(.abbreviated).day().locale(.app)`;
  - `monthDayYear`: `.dateTime.year().month(.abbreviated).day().locale(.app)`.
- **Windows** `PopoverWindow.cs`: `Stamp(date)` formats the kind in `Formatting.DateCulture`:
  - `time`: `"t"`, as before;
  - `yesterday`: the same `L(…)`;
  - `weekday`: `DateTimeFormat.GetAbbreviatedDayName`;
  - `monthDay`: the culture's `MonthDayPattern` with `MMMM` turned into `MMM`;
  - `monthDayYear`: the culture's `LongDatePattern` without its `dddd` part, the month abbreviated the same way, or the
    `ShortDatePattern` if that leaves no day, month and year.
- No new strings: "Yesterday" is the existing pair. The row's tooltip and accessible name are unchanged
  (`RecentRow.detail(of:)`, `Detail(record)`: the full date and time). History, Home, the Scratchpad and the Settings
  captions keep `shortStamp` / `Formatting.ShortStamp`, which are untouched.

Examples. Formats come from the platform, so these are what I expect, not output I could run.

| Kind | en | de | zh |
|---|---|---|---|
| time | 9:04 PM | 21:04 | 21:04 |
| yesterday | Yesterday | Gestern | 昨天 |
| weekday | Wed | Mi. (macOS; Windows "Mi" or "Mi." by NLS / ICU) | 周三 |
| monthDay | Dec 4 | 4. Dez. (Windows "4. Dez" or "4. Dez.") | 12月4日 |
| monthDayYear | Dec 25, 2025 | 25. Dez. 2025 | 2025年12月25日 |

## 2. The keycap and the labels

- The gap on each side of the keycap in "Hold [keys] and speak" is now `Space.s` / `Space.S` (8), up from 4:
  `MenuPopover.swift` (the idle `HStack`) and `PopoverWindow.cs` (`StatusModule`'s `StackPanel`).
- The Today line and the Recent header ("Recent", and "Click to copy" on the right) now have the rows' inset,
  `Space.s` / `Space.S`, instead of `Space.xs` / `Space.XS`.
  - macOS `.padding(.horizontal, …)`; Windows `Padding = new Thickness(Space.S, 0, Space.S, 0)`.
  - The rows are unchanged: their buttons have no padding of their own, and the row's content is inset 8 (macOS
    `HoverButtonStyle` adds none; the Windows button has `Padding` S and no border). So the labels' left edge is the
    rows' text's, and "Click to copy" ends where the stamps do.
  - The hover fill is where it was.

## 3. The Windows Scratchpad's New Note row

`UI/ScratchpadWindow.cs`:

- `NewNoteRow()` replaces the header band (`Padding (16, 2, 8, 8)` with a lone `IconButton(Glyphs.Add)`). The sidebar's
  first row (grid row 0, above the `ListView`, so it stays put while the notes scroll, as Mail's "New mail") is a
  `Button` with:
  - `HorizontalAlignment = Stretch`, `HorizontalContentAlignment = Left`;
  - as content, the `Glyphs.Add` icon (`IconSize.Medium`) and the label in `Body`, `Spacing = Space.S`;
  - `Padding = Space.S` and `Margin = (Space.XS, 0, Space.XS, Space.XS)`. So its fill would span the list's selection
    pill (4 in from the sidebar's edges in the `pr-88` pictures) and its glyph starts 12 in, on the notes' text edge;
  - a transparent fill and border at rest, and `SubtleFillColorSecondaryBrush` / `SubtleFillColorTertiaryBrush`
    under the pointer and pressed (lightweight styling through `Resources`, as the file already does for the editor),
    with no border.
- Tooltip "New Note (Ctrl+N)" (`ToolTipService`) and accessible name "New Note" (`AutomationProperties.SetName`).
- Ctrl+N stays a `KeyboardAccelerator` on it. `KeyboardAcceleratorPlacementMode = Hidden`, so WinUI doesn't append
  the shortcut to the tooltip a second time.
- **The label's case.** I kept the existing "New Note" (`L("新建笔记", "New Note")`). The same English is the macOS
  compose button's help, both empty states' buttons, and (as "新笔记") a blank note's title. Changing it to sentence
  case would split one string into two capitalisations across files this order mostly doesn't own (`ScratchpadWindow.swift`
  beyond the help text), and macOS buttons are title case. So `strings.json` and `ScratchpadWindow.swift` are untouched.
  If the Judge wants "New note", it's a one-key change everywhere in a later order.
- **The title after a language change.** It didn't follow: `Build()` (which sets `Title` and makes the `TitleBar`) ran
  only from the constructor and from `Show()` when `_language` had changed. Now the window subscribes to
  `AppSettings.Shared.PropertyChanged` (unsubscribed in `CloseForExit`). On the UI thread, if the window is visible and
  `Localization.Resolved != _language`, it runs `Build()` again (title bar, New Note row and every label) and puts the
  cursor back in the editor. The text is already saved by `TextChanged`, and `Build()` restores the selected note.
  A hidden window is still rebuilt by `Show()`.
- macOS keeps its sidebar heading and compose button. Nothing changed there.

## 4. History on the grid

Both files are marked `design-spacing: strict` and pass `lint_spacing`. Where both platforms set the same thing, they
now have the same value.

**macOS `HistoryPage.swift`** (new line numbers):

| Line | Where | Old | New |
|---|---|---|---|
| 2 | file | — | `// design-spacing: strict` |
| 185 | search field `HStack` (glyph to text) | `spacing: 6` | `Space.s` |
| 198 | search capsule, inside | `.padding(.horizontal, 10)` | `Space.m` |
| 199 | search capsule, inside | `.padding(.vertical, 6)` | `Space.xs` (24 pt tall, as the sidebar's search field) |
| 201 | search capsule, outside | `.padding(.horizontal, 10)` | `Space.s` (its edges on the rows' highlight) |
| 202 | search capsule, outside | `.padding(.top, 10)` | `Space.m` |
| 203 | search capsule, outside | `.padding(.bottom, 4)` | `Space.xs` (same value) |
| 320 | day label | `.padding(.horizontal, 10)` | `Space.s` |
| 321 | day label | `.padding(.top, 8)` | `Space.s` (same value) |
| 328 | list | `.padding(6)` | `Space.s` |
| 363 | row `VStack` (time line to text) | `spacing: 3` | `2` |
| 364 | row time line `HStack` | `spacing: 6` | `Space.xs` |
| 396 | row | `.padding(.horizontal, 10)` | `Space.s` |
| 397 | row | `.padding(.vertical, 8)` | `Space.s` (same value) |
| 444 | detail header `HStack` | `spacing: 10` | `Space.s` (as Windows' trailing items) |
| 445 | detail header `VStack` | `spacing: 3` | `Space.xs` |
| 448 | details line `HStack` (with the timing tip) | `spacing: 5` | `Space.xs` |
| 469 | detail body `VStack` | `spacing: 14` | `Space.l` (the body's own 16 padding) |
| 910 | `PlaybackControl` `HStack` | `spacing: 6` | `Space.s` (Windows' 8) |
| 1022 | import sheet row `HStack` | `spacing: 10` | `Space.s` |
| 1035 | import sheet row | `.padding(.horizontal, 14)` | `Space.m` |
| 1036 | import sheet row | `.padding(.vertical, 9)` | `Space.s` |

**Windows `Pages/HistoryPage.cs`** (new line numbers):

| Line | Where | Old | New |
|---|---|---|---|
| 22 | file | — | `// design-spacing: strict` |
| 56 | search box `Margin` | `(10, 10, 10, 4)` | `(Space.S, Space.M, Space.S, Space.XS)`, as the macOS capsule's |
| 209 | Transcribe File… icon to label | `Spacing = 6` | `Space.S` |
| 235 | storage button icon to size | `Spacing = 6` | `Space.S` |
| 607 | day label container `Padding` | `(12, 10, 12, 2)` | `(Space.M, Space.S, Space.M, Space.XS)`, macOS' 8 above and 4 below |
| 876 | row time line | `Spacing = 6` | `Space.XS` |
| 889 | row stack | `Spacing = 3`, `Padding (0, 7, 0, 7)` | `2`, `(0, Space.S, 0, Space.S)`, as macOS |
| 917 | file name icon to name | `Spacing = 6` | `Space.S` |
| 966 | detail header stack | `Spacing = 3` | `Space.XS` |
| 981 | detail body | `Spacing = 14` | `Space.L` |
| 1430 | import sheet row | `ColumnSpacing = 10`, `Padding (14, 9, 14, 9)` | `Space.S`, `(Space.M, Space.S, Space.M, Space.S)` |
| 1449 | import sheet content | `Spacing = 14` | `Space.L` (macOS' sheet has 16) |

Where things move (by my arithmetic; the pictures will say):

- **Today label.** It doesn't move on either platform. macOS: +2 top, −4 capsule, +2 list padding. Windows: +2 top,
  −2 header top.
- **Yesterday label** (three rows below). macOS: −3, the row stack 3 → 2. Windows: +3, rows +2 and stack −1 each, the
  header's −2 top and +2 bottom cancelling. Within the 4 px the order allows. I chose 2 rather than 4 for the row stack
  for that reason: 4 would move the Windows list 9 px by the third row.
- **Rows' text.** It stays 16 in on macOS (list 6 + row 10 → 8 + 8). The day labels stay on it (6 + 10 → 8 + 8).
- **The action row** is pinned to the card's bottom, so it doesn't move.

No values are exempt. Two numbers are left as they are:

- Windows `HistoryAction.ButtonPadding => new(Space.S, 5, Space.S, 6)` (`:1254`). The lint doesn't read a target-typed
  `new(` outside `Padding =`, and 5 / 6 are WinUI's own button padding (its default is 11, 5, 11, 6). That makes it
  structural; marking it would only add noise.
- `Spacer(minLength:)` values. These are not padding, spacing or margins.

## 5. The strict list

`scripts/ci/test_design_tokens.py`, `SPACING_STRICT_FILES` only: `HistoryPage.swift`, `Pages/HistoryPage.cs` (this
order), `HomePage.swift`, `Pages/HomePage.cs` (WO-25), `SettingsWindow.swift`, `UI/SettingsPage.cs`,
`UI/SettingsWindow.xaml.cs` (WO-26). Fails here as described above until WO-25 and WO-26 merge.

## 6. Parity tail

- **`RenderKey`** (`PopoverWindow.cs`). Each of the five shown records is keyed by `Id:OutputText.GetHashCode()`
  instead of its length, so a same-length edit (a redo, a style rewrite) changes the key and redraws. `string.GetHashCode`
  is randomised per process, which is fine for a key only compared within the process. The key also gains
  `DateTime.Today.Ticks`, because the new stamps turn at midnight: an open panel redraws at its next refresh after
  midnight, rather than showing a "today" time for yesterday. The doc comment says both.
- **macOS `StallWatch`** (`StallWatch.swift` only; `AppDelegate` and `SessionController` untouched).
  - `start()` and `stop()` are now `@MainActor`. Their one caller, `AppDelegate`, is `@MainActor`.
  - `start()` adds two observers on `NSWorkspace.shared.notificationCenter` (not the default centre) for
    `willSleepNotification` → `pause()` and `didWakeNotification` → `resume()`, queue `.main`. `stop()` removes them.
  - `pause()` (on the watch's queue) cancels the timer and marks it paused.
  - `resume()` starts it again only if it was paused, after the usual 3 s (`begin()`).
  - Each `begin()` bumps a `generation`. A ping carries the generation it was sent in, and `answered` drops one from an
    older generation without touching `waiting`. So the reading of a ping sent before the sleep, run after the wake, is
    dropped: the same logic as Windows `Pause` / `Resume` / `_generation`.
  - The 60 s cap stays, for a sleep the notifications don't announce.
- **The snippet editor's vertical padding.** It's 12 on both. macOS `SettingsPages.swift:2425`:
  `.rowPadding(.vertical, Space.s)` → `Space.m`. Windows `StylePage.cs:706` already had `Space.M`, so that file is
  unchanged. The snippet editor isn't in any CI picture, so there was nothing to show it too tall. If the macOS picture
  of a later round shows it so, change both lines to 8.

## 7. DESIGN.md

Only the four bullets, each edited inside its own line:

- §Scratchpad **The window** (`:209`): New Note first on Windows, and the language followed while it's open.
- **Rhythm** (`:314`): History, Home and the settings window are strict on both platforms.
- **History** (`:318`): one sentence on its rhythm.
- **The menu-bar panel** (`:319`): the stamp rule, the keycap gap, the labels' inset, and the render key's text hash
  and day.

**Not done, for the Judge.** §Diagnostics **Stalls** (`:297`) still says "On Windows the watch also pauses when the PC
goes to sleep…". It is now true of both platforms. It isn't in this order's list, so I left it. The fix is one sentence:
"Both watches also pause when the machine goes to sleep (macOS `NSWorkspace.willSleepNotification`, Windows
`PBT_APMSUSPEND`) and start again a few seconds after it wakes (`didWakeNotification`, `PBT_APMRESUMEAUTOMATIC`); a
ping sent before the pause is ignored."

## Files

- `macos/Sources/TypelessCore/RecentStamp.swift` (new)
- `macos/Tests/TypelessCoreTests/RecentStampTests.swift` (new)
- `windows/src/TypelessCore/RecentStamp.cs` (new)
- `windows/tests/TypelessCore.Tests/RecentStampTests.cs` (new)
- `testdata/recent-stamp-cases.json` (new)
- `macos/Sources/OpenTypeless/{MenuPopover, HistoryPage, StallWatch}.swift`
- `macos/Sources/OpenTypeless/SettingsPages.swift` (one line)
- `windows/src/OpenTypeless/UI/{PopoverWindow, ScratchpadWindow}.cs`
- `windows/src/OpenTypeless/UI/Pages/HistoryPage.cs`
- `scripts/ci/test_design_tokens.py` (`SPACING_STRICT_FILES` only)
- `docs/DESIGN.md` (four bullets)
- this report

Untouched:

- `ScratchpadWindow.swift`, `StylePage.cs` and `i18n/strings.json`, as explained above;
- `DesignSystem.*` (`shortStamp`, `Formatting.ShortStamp` and `KeyCaps` as they were);
- `HomePage.*`, `SettingsWindow.*`, `UISnapshots.*`;
- `HUD.swift`, `HudWindow.cs`, `AudioRecorder*`, `SessionController.swift`, `AppDelegate.swift`;
- the prompts. `Prompts.swift` and `Prompts.cs` have no diff, and their SHA-256 is unchanged.

## Checks

- `python3 i18n/check.py`: 771 strings, 7 languages, 0 problems.
- `python3 scripts/ci/test_design_tokens.py`: 24 tests, 1 failure, the expected cross-order
  `test_spacing_strict_files_are_marked`. Before the strict-list commit it ran 24 tests OK, and `lint_spacing` finds
  nothing in any strict file, the two History files included.
- `(cd scripts/ci && python3 -m unittest discover -p 'test_*.py')`: 90 tests, the same single expected failure.
- `swift test` / `dotnet test`: not available here; CI runs both over `recent-stamp-cases.json`.

## APIs I was unsure of, and compile risks

**macOS**

1. **The weekday and date with `Locale.app`.** `Date.FormatStyle.dateTime.weekday(.abbreviated)`,
   `.month(.abbreviated).day()` and `.year()`, each followed by `.locale(_:)`, then `date.formatted(_:)`. These are
   Foundation's `Date.FormatStyle` API (macOS 12+), and the same `.dateTime…locale(.app)` chain is already used by
   `shortStamp`. Low risk.
2. **`NSWorkspace`'s notification centre.** `NSWorkspace.shared.notificationCenter.addObserver(forName:object:queue:using:)`
   with `NSWorkspace.willSleepNotification` / `.didWakeNotification`, as `SessionController` already does. Called from
   `@MainActor` `start()`, so it compiles whether or not the SDK marks `NSWorkspace` main-actor isolated. The closures
   capture `[weak self]` of an `@unchecked Sendable` class and call its nonisolated `pause()` / `resume()`, so they are
   fine if the block is `@Sendable`. `import Foundation` became `import AppKit`.
3. **`@MainActor` on `start()` / `stop()`.** Their only caller is the `@MainActor` `AppDelegate`. If any other caller
   existed off the main actor, it would now fail to compile; `grep` finds none.
4. **`RecentStamp`'s `switch` on `Int`** with `case 2...6:` and `default:`. Plain Swift.

**Windows**

1. **The weekday and date with the Windows culture.** `DateTimeFormatInfo.GetAbbreviatedDayName`, `MonthDayPattern` and
   `LongDatePattern` are long-standing .NET APIs. The risk is in the output, not the build:
   - the `dddd` strip is a regex over `LongDatePattern`, with a fallback to `ShortDatePattern` if the result lacks d, M
     or y;
   - NLS (Windows) and ICU (Linux tests) can differ in abbreviations ("Mi" or "Mi.").
2. **A full-width `Button` in the sidebar.** I didn't use `ListView.Header`, because I wasn't sure its header presenter
   stretches its content. The button sits in the sidebar `Grid`'s row 0, whose cell stretches. Its properties are all
   standard `Control` / `UIElement` ones:
   - `HorizontalAlignment.Stretch` and `HorizontalContentAlignment.Left`;
   - `KeyboardAcceleratorPlacementMode.Hidden` (already used in `SettingsWindow.xaml.cs`);
   - `Resources["ButtonBackgroundPointerOver"]` and the like (lightweight styling of `DefaultButtonStyle`);
   - `SubtleFillColorSecondaryBrush` / `SubtleFillColorTertiaryBrush`, both WinUI theme resources.
3. **The `TitleBar` title after `Build`.** I don't change `TitleBar.Title` in place. The whole content, `TitleBar`
   included, is built again and passed to `SetTitleBar` again, the path `Show()` already took on a language change. The
   handler is `(object? sender, System.ComponentModel.PropertyChangedEventArgs e)`, fully qualified to add no `using`,
   and runs through `DispatcherQueue.TryEnqueue`.
4. **`RecentStamp` as a positional `sealed record` with a static `Of`**, and the `switch` expression with the relational
   pattern `>= 2 and <= 6` (C# 9+; the projects use `LangVersion latest`). Low risk.
5. **`RenderKey`'s `string.Join("\u001F", …, DateTime.Today.Ticks)`.** It is the existing `params object[]` overload with
   one more argument.

## Parity

Both platforms now share:

- one stamp rule, from one fixture;
- the same keycap gap (8) and label inset (8);
- History's spacing, value for value. The one thing without a twin is the macOS search capsule's own inner padding;
  Windows' `AutoSuggestBox` draws its own;
- the snippet editor's 12;
- a sleep pause in `StallWatch` with the same generation logic.

Still different, by platform:

- macOS keeps the Scratchpad heading with a compose button, Windows has the New Note row (as the order says);
- macOS writes a month abbreviation with a period in German ("Dez."), .NET may not.

## Proposals (not done)

- **"New note" in sentence case** everywhere (macOS compose help, both empty states, the Windows row) as one string
  change, if the Judge prefers it to the title case both apps use now.
- **A "Yesterday" divider in the panel's Recent list**, rather than the word on each row, once there are three or more
  of yesterday's rows. Not needed now that the stamp is one word.
- **One shared `ShortStamp` rule in TypelessCore** for History's day groups, Home's Recent and the Scratchpad list, as
  `RecentStamp` is now. Those lists still differ slightly between platforms (macOS `9/26` versus Windows' culture
  pattern).
- **The Stalls paragraph** in DESIGN.md, as in §7 above.
