# WO-30: Time saved that counts the whole wait

*Judge, 2026-12-12. Round 7, from the owner's notes of Dec 12 (item 3). One Worker, both platforms, shared core.
Starting point: `claude/evolution-round-6` at `f9dab23`.*

## Why

The owner: count from pressing record, through speaking, through processing (speech-to-text and clean-up), to the text
arriving. He could have been typing for all of that time, so compare that whole span with typing the same words.

Today (`macos/Sources/TypelessCore/UsageLedger.swift`, `windows/src/TypelessCore/UsageLedger.cs`):

- `savedSeconds(wordsPerMinute:) = max(0, typingSeconds - speakingSeconds)`, `typingSeconds = words / wpm * 60`.
- `addDictation(on:words:seconds:)` adds only the recording's length. The wait after release is not counted.
- The wait is already measured per dictation: `DictationRecord.timing.delivered` = release → text handed over
  (`History.swift` `Timing`; Windows `DictationTiming.Delivered`).

## What "done" looks like

1. **Ledger:** `DayUsage` gains `busySeconds` (JSON key `"busy"`, optional, absent in old files) = recording length +
   wait to delivery for each dictation. `addDictation` takes it (keep the old overload or default so callers compile).
   `UsageTotals` sums it. `speakingSeconds` stays as is (the speaking-speed figure uses it).
2. **Saved = typingSeconds − busySeconds**, floored at 0. For days written before this change (no `busy`), use
   speakingSeconds + an estimate: the median wait of dictations that have both, or, with none, speakingSeconds alone.
   Keep it simple and documented; put the rule in one function in each core and test it.
3. **Recording:** where the dictation is recorded into usage — macOS `UsageStore.record` (called from
   `SessionController.swift` ~1721; you may touch **only** that call site, never lines ~150–900) and Windows
   `Services/UsageStore.cs:52` — pass busy = `duration + (timing.delivered ?? 0)`. A failed or cancelled dictation adds
   nothing (as today). Transcribe-file jobs don't count toward time saved (check today's behaviour; keep it).
   If there's a ledger rebuild/backfill from History, compute busy the same way from the stored records.
4. **Shared fixture:** `testdata/usage-busy-cases.json` (new): old-format days, new days, mixed; expected saved seconds.
   Both core test suites read it.
5. **Words:** the General page help text (macOS `SettingsPages.swift:186-188` only; Windows `Pages/GeneralPage.cs`
   the matching text only) becomes, in both languages, roughly: "“Time saved” is how long typing the same words at
   this speed would take, minus the whole time a dictation took: speaking, then waiting for the text." Update
   `strings.json` and regenerate. Home's caption and tooltip are WO-31's; give WO-31's Worker nothing — just keep
   `savedSeconds(wordsPerMinute:)` / `SavedSeconds(double)` names and signatures so Home keeps compiling.
6. Note the change in `CHANGELOG` if the repo keeps one under Unreleased.

## Files owned

- `macos/Sources/TypelessCore/UsageLedger.swift`, `Usage.swift` (only if `savedSeconds` callers there need it),
  core tests; `windows/src/TypelessCore/UsageLedger.cs`, `Usage.cs` (same), core tests; `testdata/usage-busy-cases.json`.
- `macos/Sources/OpenTypeless/UsageStore.swift`, `SessionController.swift` (the `UsageStore.shared.record` call ~1721
  only), `windows/src/OpenTypeless/Services/UsageStore.cs`, Windows `SessionController` only at the usage-record call.
- `SettingsPages.swift` lines ~180–190 (the help text) only; `Pages/GeneralPage.cs` the matching text only.
- `i18n/strings.json` (append/edit that one string).
- Not yours: `HomePage.*`, `ModelsPage` code, `AudioRecorder*`, HUD.

## Checks

The three local checks. Write `docs/evolution/reports/WO-30-report.md`: before/after formula, a worked example
(100 words at 100 wpm, 20 s speaking, 2 s wait: before 40 s saved, after 38 s), and how old data is handled.
