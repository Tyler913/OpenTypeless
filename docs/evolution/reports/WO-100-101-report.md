# WO-100 / WO-101 report: the sidebar regrouped, two columns only where they're peers

Branch `claude/wo-100`, based on 3.14.0 (WO-95…99). Batch C, version impact: **minor** (3.15.0; the version files are not
bumped here). Swift and WinUI weren't built here, so CI has to build them. The Windows app's C# was type-checked on Linux
with the stub targets (builds clean). `Prompts.swift`/`Prompts.cs`, `AudioRecorder*` and `scripts/readme_images.py` are
untouched. No `hud-*` drawing code was touched.

## The pages (both apps, sidebar order)

| Group | Page (raw) | From | Layout |
| --- | --- | --- | --- |
| — | Home (`home`), History (`history`) | as before | own |
| Dictation | **Keys & modes** (`keys`) | Shortcut + Translation (from Vocabulary & Style) + Live preview (from General › While recording) | two columns |
| | **Recording & text** (`recording`) | General's Permissions, Inserting text, Microphone, While recording | two columns |
| | **Words** (`words`) | Vocabulary, Spelling (learned terms), Snippets | single |
| | **Style** (`style`) | AI clean-up strength, Writing style, Clean-up preferences | single |
| | Apps (`apps`) | as before | single |
| AI | **AI providers** (`ai`) | Models' two steps, then Your providers, On this computer or your own server, Add a provider, then Spending | single |
| App | **General** (`general`) | Preferences (language, open at login, typing speed), Settings file and sync, Updates, Diagnostics | two columns |

- Group labels are sidebar section headers (macOS `Section` header, Windows `NavigationViewItemHeader`): Dictation / AI /
  App (听写 / AI / 本软件). ⌘1…⌘9 and Ctrl+1…9 follow the new order.
- **Deviation:** the work order names the page "Recording". It is **Recording & text** (录音与文字) because the i18n key
  "Recording" is already the status word the sidebar chip and HUD use (de "Aufnahme", ja "録音中", es "Grabando"), and a
  page title can't share its key with a different translation. It also says what the page holds (inserting text).
- Hues: Keys & modes keeps Shortcut's indigo, Words keeps Vocabulary & Style's teal and dictionary glyph, Style takes
  Providers' green, AI providers Models' blue, General its graphite; Recording & text gets a new `hue.recording`
  (0xA2479B, dark 0xD58ACF) in both design systems and `test_design_tokens.py`.
- Every setting keeps exactly one home. Translation's and Live preview's mode tiles on Home/popover now land on Keys & modes.

## Old names, links, landings

- `TypelessCore/SettingsPages` (both): the page list and `shortcut→keys`, `providers→ai`, `models→ai`,
  `vocabulary→words`; `AppLink.settingsPage(link)` / `AppLink.SettingsPage(link)` reads `?page=` (case-insensitive,
  old names too). `opentypeless://settings?page=providers|models|shortcut|style` now opens that page (before, the page
  was ignored). Shared cases: `testdata/settings-page-cases.json` (pages, 16 links, 95 old index keys → new keys, checked
  to exist on their platform).
- Settings index regrouped (100 entries, 95 before), new section entries for Live preview and AI providers' three
  provider sections; Recording & text lists its rows in the page's one-column order. `settings-search-cases.json` gained
  cases proving old titles land: "shortcut", "快捷键", "models", "providers", "Vocabulary & Style", "词汇与风格",
  "live preview", "translation mode", "permissions", "spending", "strength", "keys & modes", "AI providers", "add a provider".
- Setup Fix: missing key / on-device model → AI providers (the provider's card, or Speech to text › Speech model on
  Windows); microphone/accessibility → Recording & text › Permissions. Launch pages, the capsule's "No sound · Change"
  (Recording & text › Microphone › Input device), the popover's mode keys (Keys & modes), Home's Set prices / spend
  popover (AI providers), notifications with old page names (mapped through `SettingsPage.parse` / `SettingsPageInfo.Parse`).
- Strings: "Settings → Shortcut/Models" in HUD, onboarding and help texts now name Keys & modes / AI providers / Style;
  "API keys are in Providers" link removed (same page now); OnDevice row's "Models ›" is "Speech to text ›".
  All seven languages updated (German "du").

## Implementation notes

- Windows: `PageBase` got an embedded mode; `ModelsPage` and `ProvidersPage` are parts that `AIProvidersPage` composes
  (accessory detached to the page title, landings forwarded). `GeneralPage(part)` and `StylePage(part)` serve two pages
  each; `TranslationSection` extracted from StylePage; Live preview section on ShortcutPage. `SheetColumns.Single` lays a
  single page's sections one under the other at full width; `ColumnHeights` records the last two-column arrangement.
- macOS: same split (`GeneralPage(part:)`, `StylePage(part:)`, `TranslationSection` and `LivePreviewSection` on
  ShortcutPage, new `AIProvidersPage.swift`); ProvidersPage's state hoisted into `ProvidersModel` so the title's
  `ProvidersAddMenu` and the list share it; `SpendLimitSection` made internal and placed last. `PageScaffold` places a
  `.single` page at most 720 wide, centred (`SheetPlacement.frame(for:wide:)`), and sets `\.sheetSingleColumn` so its
  `SheetColumns` never go two-up. `SheetColumnsLayout.lastPlaced` records heights in snapshots.

## Snapshots and CI (WO-101's check)

- Both snapshot tools write `layout.txt` (`<picture>\t<twoColumn|single>\t<left>\t<right>`) at the default 1180 size.
  `check_snapshots.py layout_errors`: a two-column page fails if not two columns there or columns > 2.5× apart; a single
  page fails if laid out in two; missing file/lines fail (off-screen runs only).
- Inventory: 9 pages; BOTTOM_PAGES keys, recording, words, apps, ai (Style and General are short); LINKS_PAGE keys;
  CROWDED_PAGES words, apps, ai; `crowded-<lang>-words-undo`, `words-snippets-<lang>` (was style-snippets),
  `warning-<lang>-ai` (was -models); `shortcut-ask-set`, `providers-removed`, `general-sync-*` names kept. The landing
  picture is Recording & text › Microphone › Input device (General's Language is now at the top of a short page).
- README alias: the live run also writes `opening-<lang>-models.png` from AI providers, so `readme_images.py`'s
  models.png keeps working. Its vocabulary.png source `opening-en-style.png` now shows the Style page; README's caption
  was changed to "Style: how clean-up writes your text". Suggest the owner of `readme_images.py` switch it to
  `opening-en-words.png` if the vocabulary picture is wanted.
- Cut gate: `baseline_names` maps old page tokens in baseline picture names to the pages their rows went to
  (general→general/recording/keys, shortcut→keys, providers/models→ai, style→words/style/keys), so the first run compares
  old pictures with new ones.
- Tests: `test_checks.py` updated (counts 76 / 37 / 49) plus new tests for the column rule, old names/alias and the
  baseline mapping.

## Checks run here

- `python3 i18n/check.py`: 1047 strings, 0 problems (TranslationsJSON.swift regenerated).
- `python3 scripts/ci/test_design_tokens.py`: OK. `scripts/ci` unittest: test_checks 82 OK, test_settings_index 12 OK
  (full discover also ran clean before the last test additions).
- `dotnet test windows/tests/TypelessCore.Tests`: 742 passed, 9 skipped, 0 failed.
- Windows app C# compile (stub targets): build succeeded.

## Risks

- Swift not compiled here (new `Section … header:` in the sidebar, `Group { switch }` pages, `ProvidersModel`).
- Column balance at 1180 is only known once CI writes `layout.txt`; General (Preferences vs Settings file + Updates) and
  Recording could land near 2.5× in some language. If so, move a section or make that page single.
- The macOS sidebar is taller with 9 rows and 3 headers; at the 540 minimum it may scroll.
- New cuts in German/French for the longer titles ("Aufnahme & Text", "Enregistrement et texte") are possible; the gate
  will name any.
