# WO-08 review: "What clean-up changed" in History

*Judge, 2026-12-04. Diff `37ed7af..d685e11`, report `docs/evolution/reports/WO-08-report.md`. CI for `d685e11`
failed to compile on macOS, which `770dda9` fixes; CI for `770dda9` is running.*

## Verdict: ACCEPT-PENDING-SNAPSHOTS (code: no blocking defects)

Checked on Linux (`d685e11`):
- `dotnet test`: 539 passed, 7 skipped.
- `i18n/check.py`: 684 strings, 0 problems. That is the union of WO-07's and WO-08's keys; the 4 extra strings have
  all their translations.
- `scripts/ci` and `test_design_tokens.py` pass.
- The prompts are unchanged.
- The Worker ran the Swift core with `swift test`: 5 of 5 pass, and all 24 shared cases match C#.
- Files touched are the owned ones: the core pair and its tests, the fixture, both `HistoryPage`s, the new DESIGN.md
  subsection, and `strings.json` (appended).

Criterion 4 (code) is met on both platforms:
- The comparison runs off the UI thread: `Task.detached(priority: .userInitiated)` on macOS and `Task.Run` on
  Windows.
- It is cached per record and keyed by the record's `(raw, cleaned)` texts, so an edit invalidates it.
- It runs synchronously only in snapshots.
- It is hidden for translations and commands, and when `cleaned == raw`.

## The compile fix (`770dda9`, by the orchestrator): accepted
- **The error.** PR CI on `d685e11` failed to build on macOS x64: `HistoryPage.swift:558:49`, "escaping closure
  captures non-escaping parameter 'content'", repeated 21 times. The new generic
  `disclosure(_:isExpanded:content:)` passed the non-escaping `@ViewBuilder content` into `DisclosureGroup`'s
  escaping content closure.
- **The fix.** Build `let inner = content()` first, then return
  `DisclosureGroup(isExpanded:) { inner.padding(.top, Space.s) } label: { … }`. That is correct and minimal.
- **The only change in behaviour.** The content's view value is built even while the group is collapsed. That is
  cheap: view values are descriptions, and the diff itself still runs off the main thread when the record is shown.
- **Lesson for round 2.** The Worker compiled the TypelessCore Swift but not the UI, so CI was the first compile of
  `HistoryPage.swift`. Phase-B UI orders should say so plainly in their reports, as WO-07's did.
- The verdict below stands, pending a green build and the snapshots on `770dda9`.

## Rulings on the deviations
- **(a) Removed whitespace is dropped rather than turned into `same`: accepted.**
  - "Changes reads exactly as the cleaned-up text" is the property the user relies on. The spec's step 6 contradicted
    its own step 7, and the Worker kept the stronger one.
  - The tests assert that `cleaned` is exact, and that `raw` matches modulo whitespace.
- **(b) The summary ignores changes of case or Unicode form only: accepted.**
  - The caption counts *words* changed. Showing "Removed 1 word · added 1" for a capital letter would be noise.
  - The change is still drawn: struck and tinted. "No words changed, only punctuation and capitals" is true.
  - The C# İ special case keeps the two platforms identical, and the shared fixture checks it.
- **(c) "Too long to compare" above the 2 M-cell cap: accepted.**
  - Memory is the binding limit, at 8 MB. The worst case the cap allows takes about 7 ms, well inside 150 ms.
  - Long dictations that clean-up rewrote throughout (more than about 700 words) say so honestly rather than freezing.
  - **Round 2:** a linear-space diff (Myers / Hirschberg) would lift the cap.
- **(d) 4 extra strings: accepted.** All are translated and in use.

## Notes, not blocking
- **Screen readers.** VoiceOver and Narrator read the Changes text as plain text, removed words included; the strike
  and tint are visual only. The caption gives the counts, and Raw transcript is one click away. **Round 2 (F2):**
  give the removed and added runs accessible text ("removed: …", "added: …"), or label the Changes view with its
  summary.
- **Emoji ZWJ graphemes** can split between runs when one member changes. This is rare and only visual.
- **History files are not strict.** Every line WO-08 added uses tokens, and the remaining raw sizes are round 2.
- `HistoryPage.swift:69, 70, 72, 332` still use `Color.accentColor`. They are pre-existing, and WO-10 changes them.

## Pending snapshots (CI for `770dda9`)

| # | PNG | Must show (blocking: HD1, HD2) |
|---|---|---|
| HD1 | `snapshots-{macos-arm64,macos-x64,windows-x64}/en-dark/settings-en-history.png` | The first record's details show "What clean-up changed" **open on Changes**, with the Changes / Raw transcript control (a segmented picker on macOS, a `SelectorBar` on Windows). "Um, let's", "Thursday, no," and ", uh," are **struck through in grey**. "Let's" is on a light **caret tint**, and the tint covers exactly that word on Windows (the `TextHighlighter` offsets). The rest is normal text. The caption reads "**Removed 4 words**". |
| HD2 | `…/zh-dark/settings-zh-history.png` | The same, titled **整理改了什么**, with the caption **删去 4 字**. Nothing clipped. |
| HD3 | `…/en-light/settings-en-history.png` | No regression: the empty History is as in phase A. |
| HD4 | `…/de-dark/settings-de-history.png` | The control's labels and the caption fit, with nothing clipped. |

## Re-score on ACCEPT
- C1 7.0 → 7.5.
- D1 6.5 → 7.0.
- E7 5.5 → 6.0.
- I2 7.5 → 8.0: a new shared fixture, with the Swift side actually run.

That is +0.09 overall.

## Final verdict: ACCEPT (PR CI on `a8dac19` (run 47274437533), all green)

| Check | Result |
|---|---|
| HD1 | ✔ On macOS (arm64 and x64) and Windows (x64 and arm64), `en-dark/settings-en-history.png` shows "What clean-up changed" open on **Changes**, with the Changes / Raw transcript control (the segmented picker, or the `SelectorBar`). "Um, let's", "Thursday, no," and ", uh," are struck through in grey. **"Let's" has the caret tint, and on Windows it covers exactly that word**, so the `TextHighlighter` offsets are right. The caption reads "Removed 4 words". |
| HD2 | ✔ `zh-dark`: 整理改了什么, 改动 / 原始转写, the same strikes and tint, and **删去 4 字**. Nothing clipped. |

The struck "let's" sits flush against the tinted "Let's". That follows from ruling (a): removed whitespace is dropped
so that Changes stays the exact cleaned text. It reads fine.

Re-score: **C1 7.0 → 7.5, D1 6.5 → 7.0, E7 5.5 → 6.0, I2 7.5 → 8.0.**
