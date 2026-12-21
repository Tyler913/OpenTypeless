# WO-94 report: snippet variables

Branch `claude/wo-94`, based on 3.10.0 (`ac5bf340`, judge 15a fixes). Version impact: **minor** (3.10.0, with WO-93).
Swift and WinUI were not built here: CI builds them. The C# app was type-checked on Linux with stub XAML targets
(`dotnet build windows/src/OpenTypeless/OpenTypeless.csproj -t:Compile -p:EnableWindowsTargeting=true
-p:CustomAfterMicrosoftCommonTargets=/tmp/tc/after.targets -p:ManifestTool=/tmp/tc/mt.sh`; the manifest tool is a
shell stand-in for `mt.exe`). `Prompts.swift`/`Prompts.cs`, `AudioRecorder*`, `scripts/readme_images.py`,
`HistoryPage*`, the HUD and every `hud-*` picture are untouched.

## What a snippet can hold

| Typed | Goes in |
| --- | --- |
| `{date}` | the app language's medium date: "Dec 20, 2026", "20.12.2026", "20 déc. 2026", "2026年12月20日" |
| `{time}` | short time: "3:07 PM", "15:07", "오후 3:07" |
| `{weekday}` | "Sunday", "Sonntag", "星期日" |
| `{date:yyyy-MM-dd}` | a pattern of `yyyy MM dd HH mm` only; any other character as written |
| `{clipboard}` | the clipboard's text, cut to 2,000 characters; its braces are text, never read as variables |
| `{cursor}` | where the caret is left (below) |
| `{{` | a literal `{` |

An unknown `{name}`, `{date:}` or an unclosed brace stays as typed. Names match in any case (`{Date}`). A pattern's
letters don't (`MM` month, `mm` minute).

**Same text on both apps.** The dates don't come from `DateFormatter`/`CultureInfo`, which differ between macOS and
Windows (and between OS versions). They come from a table in the core, written from CLDR's medium date and short time
for the app's eight languages. The weekday uses Sakamoto's method, and a macOS test checks it against `Calendar` over
30 years. Any other language is English.

## Core (both twins)

- `TypelessCore/SnippetVariables.swift` / `.cs`:
  - `expand(expansion, now, language, clipboard) -> (text, caretFromEnd)`.
  - `segments` / `hasVariables` for the previews.
  - `caretInInserted(inserted, expanded, caretFromEnd)`: where the caret goes in the text as it really went in (with
    the spaces and line breaks the insertion added around it). It returns nil when the text after the cursor isn't
    the end of what went in. In that case the caret is left alone.
- `SnippetExpander.expand(text, snippets, variables: Context)`. Variables are filled in only for the snippets whose
  trigger was found. The clipboard is read lazily through the `Context`, at most once, and only if one of those
  snippets holds `{clipboard}`.
- `{cursor}` is carried through the snippet joining as a noncharacter marker (U+FDD0). The joining rules (full stop
  after a trigger, capitals, spaces) ignore the marker. It is stripped from the clipboard text, so the marker can never
  come from outside.
- `testdata/snippet-variable-cases.json` has 58 shared cases:
  - every variable in all eight languages;
  - midnight and noon, a leap day, patterns;
  - `{{`, `{{{`, `}}`, unknown names, an unclosed brace;
  - a clipboard holding braces, an empty clipboard, cut at 2,000 by character, CJK;
  - a cursor at the start, the middle and the end, a second cursor dropped, CJK counting;
  - the full-text cases, including that the clipboard is read only when its snippet goes in;
  - caret placement after the insertion added spaces or line breaks;
  - preview segments.

  `SnippetVariableTests` in both test projects run them.

## At insert time (both SessionControllers)

- The variables are filled in where snippets already went in, right before delivery. History keeps the expanded
  (inserted) text, as before.
- The copy path (Automation, "copy instead") reads the clipboard before the copy replaces it. A `{cursor}` there is
  dropped.
- The clipboard's text is never logged. The log gets only "snippet cursor → moved back N" or "left at the end".
- **`{cursor}`.** After a paste that wasn't sent, `TextInserter.moveCaretLeft` presses ← N times, 80 ms after the
  paste. On macOS the key events carry explicit empty flags. On Windows it backs off when a modifier is still held. It
  doesn't move:
  - when the dictation is no longer current;
  - when focus moved;
  - when the text was sent with Enter;
  - when N > 1,000;
  - when the text went to the Scratchpad, the clipboard or a copy.

  In all of these cases the caret simply stays at the end. With the caret moved, the edit watcher doesn't watch that
  paste, because it follows keys from the end of what went in.

## UI

- **Previews.** Snippet rows in Vocabulary & Style show the variables as tokens, not filled in: monospaced, in ink,
  in the secondary text. macOS also draws the tokens on the control fill. Windows can't, because a `Run` has no
  background.
- **Help.** The snippet editor's footer has a borderless **? Variables** button. It opens a list on the control fill:
  each token and what it puts in. It has a tooltip and an accessible name, and on macOS an expanded/collapsed value.
  There is no other new UI. 9 new strings with their translations; German uses du.
- I fixed the Windows editor footer the previous worker left. "That trigger is already in use" had been put in a
  horizontal StackPanel with the button, where it could neither wrap nor shrink. It is now in its own star column
  (`WrapWholeWords`), with Variables and the buttons in auto columns.

## CI pictures

- **New: `style-snippets-<lang>.png`.** Every off-screen scenario, both apps (`check_snapshots.py`
  `SNIPPETS_PICTURE`; en now expects 70 files). It shows Vocabulary & Style wide with four sample snippets, scrolled to
  its end. Three of the snippets hold variables. The first is open in its editor with Variables listed.
  - Nothing is saved, as with the crowded samples. The fake email in the samples is the one the existing tests already
    use.
  - On macOS, `save(_:sizes:scrolledToEnd:)` now also takes a size with no picture of its own and only captures it
    scrolled to the end. Existing callers behave as before: their nil-picture size is never the scrolled one.
  - This replaces the previous worker's throwaway "top" picture in the temp folder, which the fit probe would have
    audited under a name CI doesn't know.
- **`crowded-en-style.png`.** Its first snippet is now "Today is {date}, on one line or several.", which shows the
  token. On both apps it's an expected cut (the one-line preview), as before.
- **Cut gate.** I fetched the ci-screenshots baseline (`trim_baseline.py`). main has no unexpected cuts or word breaks
  on either app. The new picture's texts are short, or wrap in a star column, so none is expected. Only CI can confirm
  that.

## Docs

- `docs/DESIGN.md` § Snippets has a **Variables** bullet.
- The README's Snippets line names the variables.

## Tests run here

- `dotnet test windows/tests/TypelessCore.Tests`: 710 passed, 9 skipped (performance), 0 failed.
- `python3 i18n/check.py`: 1003 strings, 0 problems.
- `python3 scripts/ci/test_design_tokens.py`: OK.
- `scripts/ci` unittest: 128 tests OK.
- The Windows app's C# compiles with the stubs.

## Risks

- The Swift twin and the macOS UI were not compiled here. I read them against the C#: Swift 5 mode, explicit `self.`
  in the `moveCaretLeft` closure, no redeclared locals. The AttributedString token runs use explicit SwiftUI attribute
  keys.
- **Caret with ←.** A target that turns ← into something else (a terminal in vi mode, a spreadsheet cell) moves
  differently. A line break counts as one ← on both apps, and that holds in TextEdit and Notepad. A rich-text target
  that pastes our text with extra characters fails `caretInInserted` and leaves the caret at the end.
- **"As it was before the dictation began".** The clipboard is read at insert time, before our paste. Our own
  copy-selection paths (command mode, the edit watcher) restore the clipboard before then. If the user copies
  something while a dictation is being processed, that newer text is what goes in.
- The manual acceptance ("Today is {date}. {cursor}" into TextEdit or Notepad) needs a real machine.
