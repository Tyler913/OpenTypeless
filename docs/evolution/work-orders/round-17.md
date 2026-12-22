# Round 17 work orders (WO-95 onward)

*Judge 15b, 2026-12-22, from `../reviews/round-15b-judge.md` (3.13.2). Every order lands on macOS and Windows together
unless it says otherwise. The usual rules apply:*
- *Each new string gets its translations, and `python3 i18n/check.py` must pass.*
- *Run `dotnet test windows/tests/TypelessCore.Tests`.*
- *`Prompts.swift` / `Prompts.cs` stay byte-identical, and any prompt change comes with an eval run.*
- *No feature is removed.*
- *The CI pictures are the evidence, and that includes `trimmed.txt` and `wordbreaks.txt`.*

Version effect (owner's rule): fix-only is a **patch**. UI polish, regrouping or a feature is a **minor**. A whole-UI
rethink is a major, and nothing here is one.

**Fewer, bigger CI runs (owner, Dec 2026).** Orders are grouped into batches. Each batch is built on one branch, its
orders are committed one by one, and CI runs once for the batch (pictures included). Then it merges as one release.
Don't push between orders of the same batch. Run the Linux checks locally instead (`dotnet test`, `i18n/check.py`,
`scripts/ci` unittests, `test_design_tokens.py`).

Still open from before: WO-77 (code-aware names, behind an eval) and WO-87 (vocabulary that scales, behind an eval and a
key).

## Batches

| Batch | Release | Orders | One line |
|---|---|---|---|
| **A** | 3.13.3 (patch) | WO-95, WO-96, WO-97 | The race is billed and capped; a follow-up keeps its card; the small detail bugs |
| **B** | 3.14.0 (minor) | WO-98, WO-99 | One home per setting, the modes family with Ask on Home; History filters, threads, full width |
| **C** | 3.15.0 (minor) | WO-100, WO-101 | Sidebar regrouped (Keys & modes, Recording, Words, Style, AI providers, General); the column rule |
| **D** | none (eval) | WO-102 | Ask and follow-up eval run, the withdrawn-plan case; needs the owner's key |

Within a batch the orders touch different files, except where it says so. Across batches the order is A → B → C. D can
run at any time on the owner's machine.

---

## Batch A: 3.13.3

### WO-95 — The part race is billed, capped, and off the main thread (patch, MF-1, SF-8)

**Why**
- `SegmentedPolish.raced` / `Raced` (`SegmentedPolish.swift:437-466`, `SegmentedPolish.cs:485-545`) send a second,
  on-its-own request 0.1 s behind nearly every fresh part of a long dictation.
- A second request that is cancelled, or whose answer came back and wasn't used, is never billed. So Spend, Home's
  "This month" and the spending limit under-count, and a 10-part dictation puts 20 requests on a rate-limited key at
  once.
- Separately, the early clean-up builds every part's request key on the main/UI thread.

**Done looks like**
- A second answer that came back and wasn't used is carried in its part (`SegmentedPolishResult.Part.raced`) and billed
  like `rejected`.
- A second request cancelled after it was sent is billed at an estimate: its prompt's input tokens, from the body's
  length, using the price the route already knows. The timing summary marks this "≈".
  `SegmentedPolishResult.estimatedSeconds` / cost use one shared helper with shared cases.
- At most `maxParallelAlone = 4` second requests are out at once per dictation. A part that finds no slot is asked
  again after its first answer, as in 3.12.1. Local models stay as they are.
- `EarlyPolish.update` key building runs on a background queue. The pipeline's numbering keeps an older transcript from
  overtaking a newer one.
- Tests (both apps):
  - 10 parts against a 1 s fake provider: at most 4 second requests at once, and the total still lands under 2.2 s;
  - the ledger equals the answers billed plus the estimates;
  - an unused second answer is billed once.

**Kind / size** patch · M. **Files** both `SegmentedPolish`, `EarlyPolish`, `UsageMath`/ledger, both
`SessionController`s (`settledChanged` / `SettledChanged`), both `SegmentedPolishTests` / `EarlyPolishTests`,
`testdata/` (a new `race-billing-cases.json`).

### WO-96 — A follow-up keeps its card and its conversation (patch, MF-2, SF-7)

**Why** Pressing Ask while an answer shows closes the card at once (`SessionController.swift:628-631`,
`SessionController.cs:704-707`). A follow-up that then ends with no question (too short, empty, Esc, a selection too
long) leaves the card closed, and the next Ask starts afresh (`:722-724`, `:796-797`). The "Following up: …" line is
always cut.

**Done looks like**
- While a follow-up records and transcribes, the card stays.
  - The earlier answer is dimmed (secondary colour). A "Listening…" line, then the transcript, takes the question's
    place.
  - Insert, Copy and Open in Scratchpad are disabled, and the idle clock is paused.
- If it ends with no question, the card is restored exactly as it was: the answer, the buttons and the idle clock
  restarted. `askConversation` is kept.
- `askConversation` is cleared only when the card closes for any other reason (✕, Esc on the card, Insert/Copy/
  Scratchpad, the idle timeout, a key or click elsewhere) or a dictation that isn't a question starts.
- The follow-up line reads "Following up · question 2" (localised, ordinal from the turn count). The first question is
  its tooltip and its accessible name, and it is never cut.
- New picture `hud-answer-followup-listening.png` (both apps). Add shared cases to `ask-followup-cases.json` for
  "too short keeps the conversation" (session-level, in a pure helper `AskConversation.after(outcome)`).

**Kind / size** patch · S–M. **Files** both `AskCard`s, both `SessionController`s (start, the early exits of the Ask
path), `AskCommand` (the helper), shared cases, both snapshot tools, `check_snapshots.py` / `test_checks.py`,
`i18n/strings.json`.

### WO-97 — Small detail bugs (patch, SF-3, 5, 6)

**Done looks like**
- **History, questions.** On a question, the floating bar's Copy and ⌘C / Ctrl+C copy the *answer*. The link beside
  "Answer" becomes "Copy question". The list's footer counts kinds: "6 dictations · 1 question" (or "7 items" when
  there are more than two kinds). Covers `HistoryPage.swift:185-188, 535-537` and `HistoryPage.cs:372` plus its copy
  handler.
- **Windows first-run ring.** Get started's `ProgressRing` gets a track (a second ring at 100 % in the subtle stroke)
  under the value, as macOS draws it (`Components.cs:677-686`).
- **Windows chip.** `RawText[..40]` becomes a cut by text element (`TextMetrics`), so an emoji isn't split
  (`HistoryPage.cs:1921`).
- **Snippet previews.** A cut falls before a `{token}`, never inside it, on both apps. The ? Variables list's token
  column is as wide as its longest token plus `Space.m`.

**Acceptance** `history-question-en.png`: the bar's Copy tooltip reads "Copy answer", and there's a "Copy question"
link. `default-en-home.png` (Windows): the ring has a track. `style-snippets-en.png` shows no "{week…".

**Kind / size** patch · S. **Files** both `HistoryPage`s, `Components.cs`, both `StylePage`s, `i18n/strings.json`.

Batch A version: **3.13.3**.

---

## Batch B: 3.14.0

### WO-98 — One home per setting; modes are one family; help once (minor, SF-1, SF-2, Structure §2.1–2.3)

**Why** Clean-up strength is set in three places (`ModelsPage.swift:255-257`, `StylePage.swift:393`, Apps). Ask has
no tile on Home or the popover (`Components.swift:353-355`), and is Not set by default under "More shortcuts". The
"Hold to talk · Tap once · Esc" legend is on Home and Shortcut. Command mode's help offers a second way to ask
(`ShortcutPage.swift:589`) without saying how the two differ.

**Done looks like**
- **Strength's one home is Vocabulary & Style** (Style after WO-100). Models' clean-up card shows a read-only row,
  "Strength: Standard ›", that lands on it, and the help text drops "also on Vocabulary & Style". Apps keeps its
  per-app override (it's an override, not a copy).
- **Ask is a mode.**
  - `HomeMode` gains `.ask`: on Home and in the popover, a tile showing its key, or "Set a key ›" when there's none.
    Clicking that lands on the Ask row.
  - On the Shortcut page, Ask moves up from "More shortcuts" to a row beside "Start dictating", with its one-line
    "what it does".
  - Each Home mode tile gets a small "›" that lands on its settings row (`SettingsAnchor`), as the Get started Fix
    does.
- **Command mode vs Ask.** Command mode's help ends with "To ask about anything, selected or not, use Ask (its own
  key)". The behaviour isn't changed.
- **Help once.** After the first dictation, Home's three-part legend becomes one line: "Hold Fn to talk · tap for
  hands-free · Esc cancels · How it works ›". The Shortcut page keeps the full legend.
- Home's mode tiles keep 4 across with 6 tiles: 3 × 2 at the default size, 6 × 1 wide, 2 × 3 narrow. No tile title
  wraps past 2 lines in de/fr (the cut gate checks this).

**Acceptance** `default-en-home.png`, `popover-en.png` and `default-en-shortcut.png` show Ask. `default-en-models.png`
has no segmented strength control. There's no new line in `trimmed.txt`. Search finds "Ask" on Home's tile and the
Shortcut row.

**Kind / size** minor · M. **Files** `Components.swift` (`HomeMode`), both `HomePage`s, both popovers/panels, both
`ShortcutPage`s, both `ModelsPage`s, `SettingsSearch` / anchors, `i18n/strings.json`, both snapshot tools.

### WO-99 — History: filters, conversations, full width (minor, SF-4, SF-9)

**Done looks like**
- **Filter chips** under the search field: All · Dictations · Questions · Edits · Translations · Files. Only kinds
  that exist are shown, and the counts are in the chips' accessible names. Search and filters combine. The footer
  counts what's shown.
- **Conversations.** A question with `askThread`, or one that others point to, shows a "Conversation" section under
  its answer: each turn's question and a one-line answer, oldest first, the current one marked. Clicking a turn
  selects that record. The "Follow-up to:" chip is a button that selects the first question.
- **Width.** At window widths over 1300 pt, History drops the content column's max width: the list is 340 pt and the
  detail takes the rest, with the detail's text column at most 760 pt. Narrow and default sizes are unchanged.
- New pictures: `history-filter-questions-en.png` (en-light-used, Questions chip on) and
  `history-conversation-en.png` (a three-turn sample).

**Kind / size** minor · M. **Files** both `HistoryPage`s, both `History` stores (a `kinds` helper), both snapshot
tools, `check_snapshots.py` / `test_checks.py`, `i18n/strings.json`.

Batch B version: **3.14.0**.

---

## Batch C: 3.15.0

### WO-100 — The sidebar regrouped (minor, Structure §3)

**Why** General is seven unrelated sections. Vocabulary & Style holds two jobs, and its columns are 3:1. Providers and
Models point at each other. Modes are spread over four pages.

**Done looks like** (`../reviews/round-15b-judge.md`, Structure §3)
- **Sidebar:**
  - Home, History;
  - "Dictation": **Keys & modes** (was Shortcut, plus Translate's chord and target, plus Live preview), **Recording**
    (Permissions, Microphone, While recording and Inserting text, from General), **Words** (Vocabulary, learned terms,
    Snippets), **Style** (strength, writing style, preferences), **Apps**;
  - "AI": **AI providers** (Models' two steps on top, then your providers and Add a provider, then Spending for the
    whole pipeline);
  - "App": **General** (Language, Open at login, typing speed, Settings file and sync, Updates, Diagnostics).
  - The group labels are small caps headers in the sidebar, as in System Settings and Windows Settings.
- No row is lost: a test lists every `SettingsAnchor` before and after, and each old one maps to a new page and
  section.
- `opentypeless://settings?page=providers|models|shortcut|style` keep working: they map to the new pages. Search
  results show the new page names. The Needs-setup Fix lands on AI providers.
- `UISnapshots` take the new page names. `check_snapshots.py` maps the old names for the cut-gate baseline once, so
  the first run compares old pictures with new ones.
- DESIGN.md's page list and the README pictures are updated.

**Kind / size** minor · L (it's moving rows, not new components). **Files** both `SettingsWindow`s / sidebars, every
settings page on both apps, `SettingsNavigation` / `SettingsPage` enums, `SettingsSearch`, deep-link handling, both
snapshot tools, `check_snapshots.py`, `trim_baseline.py`, `scripts/readme_images.py`, `docs/DESIGN.md`, README,
`i18n/strings.json`.

### WO-101 — Two columns only where they're peers (minor, Structure §2.4)

**Done looks like**
- Each settings page declares its layout: `.twoColumn` (two groups of similar height) or `.single` (one column, at
  most 720 pt, centred).
  - After WO-100: Keys & modes, Recording and General are two columns.
  - Words, Style, Apps and AI providers are single, with their bounded lists at full width.
- The snapshot tools write each page's column heights to `layout.txt`. `check_snapshots.py` fails a two-column page
  whose columns differ by more than 2.5× at the default size.
- The bounded lists keep their bounds, and the crowded pictures still show them bounded.

**Kind / size** minor · M. **Files** `DesignSystem.swift` / `DesignSystem.cs` (the page scaffold), the page files,
both snapshot tools, `check_snapshots.py` / `test_checks.py`.

Batch C version: **3.15.0**.

---

## Batch D: eval (owner's machine, key needed)

### WO-102 — Measure Ask, follow-ups and the withdrawn plan (eval)

**Why** `eval/README.md`'s Ask table still says "not measured yet". The 8 follow-up cases have never run. In the long
set, `long-en-standup` keeps a plan the speaker withdrew ("scratch that").

**Done looks like**
- `--ask` over `eval/ask-cases.json` with flash-lite and the backup model, 3 rounds. The table is filled in, and the
  answers are read for "right", not only "brief" and "plain".
- A note on any case that fails, with a proposed prompt change. A prompt change is its own order, with a blind
  compare (`eval/blind_compare.py`).
- `polish-long.json --segmented` again on 3.13.3, to confirm WO-95 kept the 3.13.2 latency (p50 ≤ 1.1 s) and the 11 of
  14.

**Kind / size** eval · S (about $0.10). **Files** `eval/README.md` only, unless a prompt change follows.
