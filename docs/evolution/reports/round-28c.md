# Round 28, batch C: round 27 read again, and long dictations

Orders WO-198 and WO-197, on `claude/round-28c`, a commit each. No version bump, no new string.

Swift isn't built on this machine: CI is its first compile. The Windows app is type-checked, not run. No picture was looked
at. No stack sample had come to `/home/user/samples` by the end, so WO-197's cause is from the code, not measured.

## WO-198: round 27 read by fresh eyes

Fixed:

- **The macOS app wouldn't have compiled.** `ModelPicker.body` has a constant `facts`, and two closures in it assigned to
  `facts`. They now assign to `self.facts`.
- **Windows `popover-<lang>-modes`** waited a fixed 900 ms, while the other panel pictures wait for the layout to settle. It
  does the same now (a seam between two batches).
- Two comments in `AppProfiles` said the panel lists modes in the order of their keys; it's the speaker's order since WO-188.
  `AboutMe.promptTags` has its type written out.

Real, in files of the other batches:

| File (batch) | Finding | Fix |
|---|---|---|
| `CustomModePrompt.swift` / `.cs` (B) | `neutralized` goes through the text once, so a nested tag (`<about_<about_me>me>`) leaves a whole tag behind | Swift: `AboutMe.withoutTags(text, tags + extra)`; C#: `AboutMe.WithoutTags(text, [.. Tags, .. extra ?? []])`. Both repeat until nothing changes. Use it for the examples' block too |
| `MenuPopover.swift` 166, `PopoverWindow.cs` 898 (A) | comments say "in their keys' slot order" | "in the speaker's order" |

Left as it is:

- "About me ›" from a new mode nobody typed in drops that empty mode without a word. Nothing is lost.
- The model picker's price note also shows for a model that has only a price per minute. Rare, and not wrong.

Read and found right: About me stays out of the logs, exports and clean-ups; it syncs as its own collection; drafts and
undo of new and unfinished modes; the bounded lists; the title rows' layout; the sidebar's tight rows; the price store's
events on the UI thread; the shared cases against both cores.

## WO-197: a long dictation in a narrow window

**The likely cause of the 10 s and 26 s is the snapshot run, not History.** `narrow-de-history-long` is the one picture that
changes the UI's language in the middle of a run. A change of language builds a settings page again (`.id(appLanguage)`), and
the views of the earlier pictures were still alive in windows that were only ordered out. So every page drawn before it was
built again, once for German and once on the way back. That fits what CI showed: two slow pictures in a row, and the same
dictation fast at 1600 wide, where the language doesn't change. A finished picture's view now leaves its window. **The next
run's times confirm this or not.**

History itself did more layout than it had to, and that is fixed too:

| Before | Now |
|---|---|
| macOS measured the panes' width and laid them out again with it: at 860 the detail was built for two panes, then again alone; each step of a resize laid the text out at two widths | the width comes from the page's own, in the same layout |
| Windows set the list's width after each layout | a star column, 36 % between 240 and 320; code runs only where the layout is another |
| "‹ 1 of 5 ›" was worked out once per changed block, inside the layout | at most once a turn of the UI thread, after the layout |
| the docked bar's height could follow its labels, and the text's height the bar's | the bar is as tall whatever it says |
| macOS built the long comparison again at each redraw | only for other texts |
| a list entry measured the whole dictation | its first 400 code points (two lines show) |
| the snapshots compared the texts again at each redraw | once |

**The bound:** one layout of a text for each width it's given. Opening is one, a step of a resize one (none above the column's
760), scrolling none. It holds because nothing measured from the text's layout goes back into it. It comes from the code; no
test counts layouts.

Windows has no `LayoutUpdated` in `HistoryPage`. Its other `SizeChanged` handlers change short texts only, and the bar's
labels already had a dead band of 2.

**CI:** `run_snapshots.py` prints each picture's time, keeps them in `picture-times.txt` and lists the slowest in the summary. On
Apple silicon an off-screen picture of more than 15 s fails its scenario. The first picture of a scenario is only reported,
because its time has the app's launch in it. Intel, Windows and the live scenarios are report only.

## Checks

| Check | Result |
|---|---|
| `python3 i18n/check.py`, twice | 1208 strings, 7 languages, 0 problems |
| `python3 scripts/ci/test_design_tokens.py` | 38 passed |
| `dotnet test windows/tests/TypelessCore.Tests` | 889 passed, 0 failed, 12 skipped (the performance ones, as before) |
| Windows app type-check | 0 errors, the 4 warnings there were |
| `python3 -m unittest discover` in `scripts/ci` | 189 passed (3 new) |
| `git diff --stat 37c3fe74` of both `Prompts` and both `AudioRecorder`s | empty |

## Look at first

- `picture-times.txt` of `en-light-used`: `narrow-de-history-long` and `history-conversation-en` after it. If they're still slow,
  the cause is another one, and `slow-*.sample.txt` says where.
- `narrow-*-history*` on both platforms: the docked bar's height, and on Windows the list's width (a rounding of 1 at most).
- The macOS snapshot run as a whole: views now end with their picture, so a page's `onDisappear` runs during the run.

## Merging

`UISnapshots.swift` and `UISnapshots.cs` are shared by all three batches. A new capture on macOS that makes its own window should
end with `retire(window)`, not `orderOut`.
