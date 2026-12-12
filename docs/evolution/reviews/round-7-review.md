# Review: rounds 6 and 7 (WO-25 to WO-31), the 2.14.0 candidate

*Judge, 2026-12-12. Branch `claude/evolution-round-6` at `1aef622`. CI run 49027380672 is green on macOS arm64/x64
and Windows x64/arm64. I judged from three sources, not from the Workers' reports:*

- *the diff `a6f8364..1aef622` (2.13.0, round 5 final) over `macos`, `windows`, `i18n`, `testdata` and `scripts`;*
- *the pictures in `ci-screenshots:pr-89/`, side by side across platforms and against `pr-88/`;*
- *the local checks.*

## What I checked myself

- **Local checks.**
  - `python3 i18n/check.py`: 783 strings, 7 languages, 0 problems.
  - `python3 scripts/ci/test_design_tokens.py`: 27 tests OK.
  - `scripts/ci` unittest: 94 tests OK.
  - `swift test` and `dotnet test` ran in CI (green). Neither toolchain is in this container.
- **Frozen files.** No change to `HUD.swift`, `HudWindow.cs`, `AudioRecorder*`, any `SessionController*` or
  `Prompts.*` in `a6f8364..HEAD`.
- **The capsule.** All 160 `hud-*.png`, on both platforms and in all 11 + 9 scenarios, are **pixel-identical** to
  `pr-88` (PIL `ImageChops.difference(...).getbbox() is None`).
  - 146 are byte-identical.
  - 14 `hud-working.png` differ only in their PNG bytes (encoding), not in a single pixel: 11 on macOS, and Windows'
    de-dark, en-light-used and zh-light.
  - No HUD picture is missing on either side.
- **Pictures compared**, macOS against Windows and `pr-89` against `pr-88`:
  - Models (default, `bottom-*`, `narrow-*`, en and de);
  - Home (default, wide and narrow; en, zh, de and fr; light-used and dark);
  - General;
  - History;
  - the panel;
  - the Scratchpad;
  - live `search-en` and `landed-en`.

## Verdicts

| WO | Verdict | Why |
|---|---|---|
| WO-25 Type and colour | **Accept** | The dark heat ramp reads amber, not brown, on both platforms (`zh-dark/settings-zh-home.png`, `en-dark/wide-en-home.png`). Chinese headings on Windows are one bold weight ("8 小时 53 分钟", "活跃度", "按住 右 Alt 说话"). `UiFonts` is a pure function with tests. The light ramp is held to the old look by a test. |
| WO-26 The settings frame, finished | **Accept** | The macOS title has a hairline over scrolled content (`bottom-en-models`, live `landed-en`). The Windows results are one line with a breadcrumb (`search-en`). A mid-page landing (General › Preferences › Language) is lit on both platforms, which releases F1's held quarter. Landing is said once: Narrator only when nothing took the focus. The page already shown isn't rebuilt. |
| WO-27 Lists at a glance | **Accept** | The panel's stamps are short ("Yesterday" in place of "Yesterday 9:45 PM") and the keycap breathes (`popover-en`, both platforms). `RecentStamp` is the same code on both, with a shared 245-line fixture. The Windows Scratchpad opens with "New Note". The sleep pause is in `StallWatch.swift` too. |
| WO-28 Steady sidebar, several files | **Accept** (needs a Mac to confirm) | The cause is reasoned soundly: a fading popover and the settings window pass the key status back and forth. The fix is defensive and stays in scope: `closeAtOnce`, the next run-loop turn, one activation, equal-value publishes skipped, the search field unfocused on appear. Windows is made single-step to match, and both log the same `settings-open from=` line. A drop of several files already queued them all; the skipped count is now said once, in the same place on both. Only a person on macOS 26 in Dark can confirm that the flicker is gone. |
| WO-29 A calmer Models page | **Accept** (should-fix 1, 2, 4) | Every row in the Worker's table is on both platforms in the same order with the same labels: Engine, Model (provider over field, price as caption), Spoken language, Fallbacks; then Clean up with AI, Model, Host, Backup when slow or failing; then Spending. I ticked each row against the code (`SettingsPages.swift` `ModelsPage`, `ModelsPage.cs` `Render`/`SttFallbacks`/`PolishBackup`) and the index. **No setting is lost**: each is reachable on both, and each is still in `SettingsIndex` on both (Provider's words are now keywords of the Model rows). Landing on a row inside a closed group opens the group (macOS `openForLanding`, Windows `RevealForLanding`). Windows gains the Engine row that macOS had. The pictures are calm and match across platforms (`settings-en-models`, `bottom-en-models`, `narrow-de-models`). |
| WO-30 Time saved, the whole wait | **Accept** (should-fix 3) | Saved = typing − (recording + release→delivered). `timing.delivered` is release → handed over on both (`SessionController.swift:1151`, `SessionController.cs:1269`), so nothing is counted twice. Old ledgers decode unchanged: the key is optional (`decodeIfPresent`; C# `double?` with `WhenWritingNull`). A downgrade drops `busy` cleanly, so no stale value survives. Old days get the median per-dictation wait of new days, or 0 with none, so an old ledger shows exactly the old figure until a day with `busy` exists. Files, failures, cancels and retries are unchanged. One shared fixture runs on both suites. |
| WO-31 Home that looks finished | **Revise (small)**: must-fix 1 | The quieter stats row, the compact Spend whose foot lines up with the legend, Recent on the grid, and Spend stacking under 600 pt/px all read well and match across platforms. Every figure and action is still there; I checked the Worker's table against the code. But the longer hero caption drops the 30-day bars at the minimum size in German on both platforms, and in French on Windows only (macOS keeps them). The order said "the 30-day bars stay", and the French case is a new parity gap. |

## Must-fix

1. **The hero caption pushes the 30-day bars out at the minimum size** (WO-31).
   - **Where.**
     - macOS `macos/Sources/OpenTypeless/HomePage.swift:90` (caption) and `:489-493`: one line, and the column is
       `fixedSize`.
     - Windows `windows/src/OpenTypeless/UI/Pages/HomePage.cs:360` (caption) and `:605`: measured at infinite width in
       `Fit`.
   - **What the pictures show.**
     - `narrow-de-home`, both platforms: "Sprechen und Warten mitgezählt · ggü. Tippen mit 100 Wörtern/Min.", and no
       bars. `pr-88` had them.
     - `narrow-fr-home`: the bars are on macOS and missing on Windows.
   - **Fix: say the caption on two lines, the same on both platforms.**
     - Line 1: "speaking and waiting counted" (new key).
     - Line 2: "vs. typing at {0} wpm" (re-add the key that WO-31 removed, with its seven translations).
     - macOS: a `VStack(alignment: .leading, spacing: 0)` of the two `Text`s, each `.lineLimit(1).minimumScaleFactor(0.75)`.
     - Windows: two `TextBlock`s in the figure's `StackPanel`.
     - `Fit`'s measured width is then the wider of the two lines, which is the length of the old caption.
   - **Acceptance.** `narrow-de-home` on both platforms and `narrow-fr-home` on Windows show the bars again. English is
     unchanged.
2. **Money and per-token rates round differently on the two platforms.** This is a core parity bug. It predates this
   round, but WO-29 now puts it on the Model row's caption: `settings-en-models` reads "Out $4.12" on macOS and
   "Out $4.13" on Windows.
   - **Cause.**
     - macOS `macos/Sources/TypelessCore/Usage.swift:220` formats with `String(format: "%.Nf")`, which rounds an exact
       half to even ($4.125 → 4.12).
     - Windows `windows/src/TypelessCore/Usage.cs:254` and `:272` use `ToString("#,0.##")`, which rounds it away from
       zero (4.13).
     - `spend` is already pinned to away-from-zero on both. `money` and `rate` are not.
   - **Fix.**
     - In Swift `format(_:digits:…)`, round first with the same nudge `spend` uses:
       `let scale = pow(10, Double(digits)); let v = ((value * scale) + 1e-7).rounded(.toNearestOrAwayFromZero) / scale`,
       then `String(format:)` `v`.
     - In C# `Money` and `Rate`, format `Math.Round(usd + 1e-9, digits, MidpointRounding.AwayFromZero)` so the rule is
       explicit.
     - Add `"rate"` and `"money"` cases to `testdata/usage-cases.json`, read by both suites: 4.125 → "$4.13",
       0.0625 → "$0.0625", 0.1235 → "$0.124".

No setting or feature was lost, and no other parity gap was introduced.

## Should-fix

1. **WO-29: searching "price" with OpenRouter lands on the section.** The Price row exists only for providers other than
   OpenRouter, so the search lands on the section rather than on the Model row that now carries the price as its
   caption. This affects OpenRouter, the default provider.
   - **Fix.** Redirect the landing in the page:
     - macOS `ModelsPage.openForLanding` (`SettingsPages.swift`, around `:1489`);
     - Windows `RevealForLanding` (`ModelsPage.cs:132`).
   - **The rule.** A row of "Price" whose step's provider is OpenRouter lands on "Model".
2. **WO-29: no picture shows an open group or a landing inside one.** Add a `landed-models` capture on both platforms:
   Models → Speech to text → Use on-device recognition when offline. Check it with `check_snapshots.py` against
   `settings-*-models` (it must differ). This is the only proof that `openForLanding` and `RevealForLanding` work.
3. **WO-30: the update day skews the estimate for old days.**
   - **What happens.** `addDictation` seeds an old-format day's `busy` with its recording
     (`UsageLedger.swift:249`, `UsageLedger.cs:146`). That day's older dictations then count as waits of 0 s in
     `estimatedWaitPerDictation`. On the first days after the update, the median for every older day is pulled toward
     0. It is harmless (the figure stays near the old one) and fades as days accrue, but it is not the rule DESIGN.md
     states.
   - **Fix.**
     - Keep an optional per-day `busyDictations` (`"busyN"`), counted only when a measured busy arrives.
     - Take the day's average wait over those: `(busy − seconds of measured dictations) / busyN`. Or, simpler, skip
       seeded days in the median, with a `"seeded": true` flag.
     - Add a fixture case.
4. **WO-29: the Windows fold's open state is only help text to Narrator.** The chevron's state reaches Narrator only
   as `HelpText` (`ModelsPage.cs:1219`). Make it a `ToggleButton` (`IsChecked` = open), so its state is read as
   toggled, or give `FoldGroup` an automation peer with `IExpandCollapseProvider`. macOS already exposes the state
   with `accessibilityValue`.
5. **WO-28: a second drop while the import dialog is open is dropped on Windows.** `OfferFiles` returns while
   `_confirming` (`HistoryPage.cs:1416`); macOS adds the files to the open sheet. This predates the round. Queue the
   paths and add them to the open dialog's list (and the skipped count), or say "Finish the files already offered
   first" in the dialog.
6. **WO-31: Spend's middle is empty at the default size.** Spend's middle is about 80 pt/px of empty space at the
   default size (`en-light-used/settings-en-home.png`, both platforms). Move the "Today · All time" foot directly under
   the month row at default and wide sizes, and keep the foot alignment only when the heatmap is taller than the
   Spend content plus 48. Or adopt the Worker's proposal: Recent beside the figures on wide windows.

## Nice

- **WO-27.** "New Note": sentence case ("New note") on both platforms in one string change, as the rest of the app
  writes its labels.
- **WO-25.** Give `Ui.Text`'s raw-size overload the CJK face through `UiFonts`, and add a `TextRole.CaptionStrong` for
  `StatusPill` and the three Caption + SemiBold labels (the Worker's proposals 1 and 2).
- **WO-29.** Animate the Windows fold's rows (the chevron turns; the rows snap), matching macOS's `Motion.quick`,
  honouring Reduce Motion.
- **WO-28.** Once a Mac shows the flicker is gone, drop `keepSearchFieldUnfocused` if `app.log` and a live look show it
  never fires, so the open path stays minimal.

## What only the owner can confirm

- **The flicker.** On a Mac (macOS 26, Dark), open Settings from the panel several times, with the window closed and
  with it behind another app. Expect one `settings-open from=popover` per open in `app.log`.
- **Chinese headings on a retail Windows PC** (WO-25 was judged on CI's Windows Server fonts).
