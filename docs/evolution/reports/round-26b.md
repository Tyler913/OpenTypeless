# Round 26 batch B report: Words, Style and AI providers (WO-179 to WO-181)

*Branch `claude/round-26b`. It isn't pushed, and the version isn't bumped. Swift wasn't compiled here, so CI is the first
compile of every Swift line below. The Windows app was type-checked on Linux with the stub targets. No picture was taken and
neither app was run: positions below are arithmetic from 3.21.0's pictures and the code's own sizes, marked "estimated".*

## Commits

| Commit | What |
|---|---|
| `756e200d` | WO-179: Words is one list |
| `91a64cfd` | WO-180: Style's example and the snippet's fields |
| `2a9cd1b8` | WO-181: AI providers |

## WO-179: Words is one list

- One row for each vocabulary entry, whatever its case. A learned word joins its plain entry, or the newest pair that writes
  it. A learned word that also has a pair of its own keeps two rows.
- ✕ clears both places and Undo restores both (`removeWord` / `restoreWord`). The rules are in `WordList` in both cores, with
  `word-list-cases.json`.
- The count, Import and Export are under the list, then the two switches. The list is at most 520 tall.
- The old "Spelling" is found by search and by old addresses.

| Acceptance | Value |
|---|---|
| Shared cases, ✕ and Undo | pass on Windows' core; the same tests are written for macOS. They test the core's rules, not the page |
| Snippets' title in `crowded-en-words` | about 900 to 922 of 1000 (estimated) |

## WO-180: Style's example and a snippet's fields

- "Before" has the dropped words struck through; "After" is the finished sentence, in reading size. The block keeps its height
  as the strength changes.
- A snippet's fields are "When I say" and "Insert", with chips for the variables and a live "→ …" line. "All variables" opens
  the full list.
- The live line never reads the clipboard: it says "clipboard" there. A shared case covers that.
- Windows' Save is the sheet's green (`Sheet.Prominent`), and Export has an up arrow: the icon font has one more glyph.
- **Different from the order:** the preview writes the date as the app inserts it ("Dec 23, 2026"), not "23 December 2026".
- `words-snippets-<lang>` still shows the editor with the full list open.

Whether any text is cut at the narrow width is for CI's pictures.

## WO-181: AI providers

- **The banner** (`MissingKeysBanner`, both apps) has a line for each provider without a key: the field, Paste, "Get a key ↗".
  A paste is saved and checked as Test does. It says "OpenRouter works" for 1.6 seconds and goes, or says what went wrong and
  keeps the field. Every Fix lands there and focuses the field. The provider's own row stays closed.
- **Four sections.** Providers holds those used or set up and on-device recognition, then **More providers**, local ones
  first, with one search field. Add provider at the title opens it.
- **Where it runs** has Online, and On this Mac or On this PC. **Strength** is a normal button that lands on Style.
- "Add key" is amber only for a provider a step uses. "Address: standard ›" is closed unless the address was changed or the
  server is the user's own.
- On Windows a key pasted in the banner also fills the provider's own field. It never clears that field, because an empty one
  would delete the key while a removal waits for its Undo.
- If Credential Manager refuses a key that works, the banner says so.

| Acceptance | Value |
|---|---|
| Key field, both models, first provider at 1180 × 760 | Windows: the first provider's row ends at about 731 of 751 (estimated), only while the banner is one row |
| `bottom-en-ai`, `crowded-en-ai`, `providers-removed-en`, `warning-<lang>-ai` | built for; only CI's pictures can say |
| Old addresses, and searches for "engine", "base url", "add a provider" | in the shared cases; pass on Windows' core |

**Search:** "Strength" finds Style, not AI providers' row, which is only a link.

## Checks

| Check | Result |
|---|---|
| `dotnet test windows/tests/TypelessCore.Tests` | 849 passed, 0 failed, 10 skipped (8 of them listed performance tests; none was skipped by this batch) |
| Windows app type-check | 0 errors |
| `scripts/ci` unit tests | 171 passed |
| `i18n/check.py` | 1170 strings, 7 languages, 0 problems |
| Swift | not compiled, no test run; read as a compiler would |

`git diff --stat 37c3fe74 -- macos/Sources/TypelessCore/Prompts.swift windows/src/TypelessCore/Prompts.cs
macos/Sources/OpenTypeless/AudioRecorder.swift windows/src/OpenTypeless/Audio/AudioRecorder.cs` prints:

```
```

(nothing). No new test depends on timing, so none was marked.

## Not done

- The banner has no automated test: pasting, checking, focus and the Fix landing were never tried in a running app.
- The new translations weren't read by native speakers.

## For the merge

- Shared files touched outside this batch's list: `DesignSystem.cs` (`Sheet.Prominent`), `Glyphs.cs`, `FluentIcons.ttf` and
  `make-icon-font.py` (one glyph; the font is binary, so a second change to it needs the script run again), and one block of
  each `UISnapshots` (the crowded words).
- `strings.json` and `TranslationsJSON.swift`: after merging, run `python3 i18n/check.py` twice and commit what it writes.
- `UiLines.addProvider` and `UiLines.strengthSummary` are gone on both apps, and the "Engine" string with them.
- WO-178's line is free to go last in each Style page's AI clean-up section.
