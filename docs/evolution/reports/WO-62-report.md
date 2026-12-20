# WO-62 report — Import from Wispr Flow, VoiceInk and Aqua Voice

Branch `claude/wo-62`. Version impact: minor (new feature).

## Formats supported, and where each is documented

Each format is used only where a source documents it. Every import starts from a file the user picks. Nothing is read
from another app's folders, databases or servers.

| App | File | What's read | Source |
| --- | --- | --- | --- |
| Wispr Flow | dictionary `.csv` | No header. Each row is one word, or `misspelling,correction`. Surrounding spaces are trimmed, quoted fields are allowed, and columns after the second are ignored (`hello,world,` gives hello → world, and `word,` gives word). | docs.wisprflow.ai/articles/8955301725 ("How Do I Bulk Import Dictionary Items and Snippets?") |
| Wispr Flow | snippets `.json` | An array of objects with string `name` and `text`. Other fields are ignored. Limits: 60 / 4000 characters, the same as `SnippetExpander`. | same page |
| VoiceInk | dictionary `.json` (Dictionary › Dictionary Data › Export) | `{"format": "voiceink.dictionary", "schemaVersion": 1, "vocabulary": [{"term"}], "replacements": [{"sources": [..], "replacement"}]}`. Each source becomes a pair `source → replacement`. Any other format or version is refused, as VoiceInk refuses it. | tryvoiceink.com/docs/import-export-dictionary (the workflow); `VoiceInk/Features/Dictionary/Workflows/DictionaryArchive.swift` in github.com/Beingpax/VoiceInk at e5adc21 (the schema: `formatIdentifier`, `currentSchemaVersion = 1`, `DictionaryVocabularyEntry.term`, `DictionaryReplacementEntry.sources/replacement`) |
| Aqua Voice | `.txt` | One word per line; a line starting with `#` is a comment; `from<TAB>to` is a pair. | aquavoice.com/docs/cli, "Import and export" |
| Aqua Voice | `.csv` / `.tsv` | Words in the first column, or `from,to` rows. A `from,to` header is skipped. | same |
| Aqua Voice | `.json` | What `aqua dict/replacements import` accepts: a list of words, or a list of `{"from", "to"}` objects. | same |

**Not supported, and why:**
- **Typeless:** the official help (typeless.com/help/quickstart/history-and-dictionary) documents only an "Import CSV" of
  words. It documents no columns and no export at all, because the dictionary lives on Typeless's servers. The only
  exporters are unofficial tools that call a private API. A word-list CSV made for Typeless already imports through
  "Word list (CSV or text)…", and the Import tooltip says so.
- **Superwhisper:** its docs (superwhisper.com/docs/get-started/interface-vocabulary) mention "Import CSV" with an
  example file linked from inside the app, but give no columns. Only third-party projects describe a layout.
- **MacWhisper:** its help (macwhisper.helpscoutdocs.com, "Find And Replace in Transcriptions") documents an "Export
  List" JSON but not its keys.
- **Aqua Voice's own `export` JSON:** its top-level layout isn't documented. When a file isn't in a format we can read,
  the error message suggests `aqua dict export --format csv` / `aqua replacements export --format csv` instead.
- **Wispr Flow's local database:** other apps read this (TypeWhisper PR 1395), but it's private app data, so it is out of
  scope by the WO's rule.
- **History import:** no app documents a format for it.

## What changed

**Core (twins, line by line):** `macos/Sources/TypelessCore/AppImport.swift` and `windows/src/TypelessCore/AppImport.cs`.
- `Source` is `wisprFlow`, `voiceInk` or `aquaVoice`. Each has a display name and a list of file extensions. The user
  says which app the file came from, so a headerless two-column CSV is never guessed at. (WO-60 deliberately reads a
  generic `Typeless,TypeList` row as the first column only, and that behaviour is unchanged.)
- `read(text, extension, source) → File?` returns entries in file order, with pairs written as `heard → written`
  (WO-60's `VocabularyEntry`), plus `snippets`, `unusable` and `unreadable` counts:
  - `unusable`: entries holding a comma or line break, which the comma-separated vocabulary can't keep.
  - `unreadable`: a correction with nothing to correct, or a snippet without its name or text.
  - Returns nil when the file isn't in a format that app writes.
  - A pair whose two sides are the same word, ignoring case, becomes a plain term.
- `plan(snippets:existing:)` / `PlanSnippets` sorts imported snippets into:
  - `added`
  - `known`: same trigger and same text
  - `conflicting`: same trigger, other text. The user's own snippet is kept.
  - `tooLong`

  Triggers are compared with `SnippetExpander.key`, so case, width and trailing punctuation are ignored. Repeats within
  the file count once.
- Vocabulary entries go through the existing `VocabularyTransfer.plan`, which checks for entries already there, the
  64-character limit on each side, and the 1000-term limit.

**Settings:** `importSnippets` / `ImportSnippets` adds the planned new snippets (`Settings.swift`, `AppSettings.cs`).

**UI (Style › Vocabulary, both apps):**
- "Import" is now a menu, styled like Export, with these items:
  - "Word list (CSV or text)…": the old flow, unchanged.
  - A divider, then "From Wispr Flow…", "From VoiceInk…" and "From Aqua Voice…".
- After the user picks a file, a confirmation titled "Import from {app}?" previews:
  - "Vocabulary: N new", with the first 10 entries and the existing left-out reasons.
  - "Snippets: N new", with the first 10 triggers, "Already in your snippets: N", the same-trigger and too-long lines,
    and the comma/line-break and unreadable lines.

  Nothing is saved until the user clicks Import. When nothing is new, a "Nothing new to import" notice shows the same
  summary. A wrong file shows "This file isn't in a format {app} exports." with a short hint naming the files that app's
  import reads.
- Files: `macos/Sources/OpenTypeless/StylePage.swift` and `Exports.swift` (`readAppImport`, `appImportHint`);
  `windows/src/OpenTypeless/UI/Pages/StylePage.cs` (`ImportFromApp`, `AppImportSummary`) and `UI/Exports.cs`
  (`ReadAppImport`, `AppImportHint`).

**Strings:** 16 new keys in all 8 languages (German uses du). The old Import tooltip key was replaced. `TranslationsJSON.swift`
was regenerated.

## Tests
- Fixtures in `testdata/app-import/`, kept byte for byte (`.gitattributes`: `-text`, so the CRLF Wispr CSV stays CRLF):
  `wispr-flow-dictionary.csv`, `wispr-flow-snippets.json`, `voiceink-dictionary.json`, `aqua-voice-dictionary.txt`,
  `aqua-voice-replacements.csv`, `aqua-voice-replacements.json`.
- `testdata/app-import-cases.json` holds 19 read cases (the fixtures plus inline cases: wrong version/format, a string
  version, wrong extension, invalid JSON, an empty array, a TSV with a `From/To` header) and one snippet-plan case. Both
  platforms run them: `AppImportTests.cs` and `AppImportTests.swift`. Both also run a check that imported pairs plan
  against an existing `a -> b` entry as known.
- `dotnet test windows/tests/TypelessCore.Tests`: 647 passed, 9 skipped, 0 failed.
- `i18n/check.py`: 0 problems. `test_design_tokens.py` and the `scripts/ci` unittests: OK.

## Not done / risks
- Swift and WinUI were not built here (CI will build them). Swift risks: the `Menu` with a `ForEach` over
  `AppImport.Source.allCases` that uses a `let` inside the builder; `CFGetTypeID`, used to refuse a JSON `true` as
  schemaVersion. Closures use explicit `self.`. WinUI risk: the Import `DropDownButton` with a `MenuFlyout` built in code.
- There is no preview picture. The snapshot tool renders pages, not alerts or ContentDialogs, so the confirmation isn't
  in the CI screenshots.
- A known twin difference: a JSON object that repeats a key is refused on Windows (System.Text.Json throws), while macOS
  takes the last value. Only the C# test covers it.
- The Wispr dictionary allows a correction of up to 4000 characters. Ours keeps a side to 64, so a longer one is left
  out as too long rather than turned into a snippet.
