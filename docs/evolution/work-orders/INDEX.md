# Round 1: work orders

*Judge, 2026-12-02. Baseline 5.8 / 10 (`../scorecard.md`). If every order below is accepted, the expected score is
about 6.4.*

## Order of work

```
Phase A (in parallel, from the current branch)
  WO-01 Truthful snapshots ──────────────┐
  WO-02 Confirmed bugs                   │
  WO-03 Design tokens & identity ────────┤
                                         ▼  merge A (WO-01 and WO-03 must both be merged before phase B starts)
Phase B (in parallel, each from the branch with phase A merged)
  WO-04 HUD capsule      (needs WO-01 + WO-03)
  WO-05 Home             (needs WO-03)
  WO-06 Menu-bar panel   (needs WO-03)
  WO-07 Onboarding       (needs WO-03)
  WO-08 Clean-up diff    (needs WO-01 + WO-03)
```

WO-02 doesn't block anything and can merge whenever it's accepted.

| WO | Title | Main dimension (score now) | Depends on | Can run in parallel with | Files owned |
|---|---|---|---|---|---|
| [WO-01](WO-01-truthful-snapshots.md) | Make the UI snapshots tell the truth | I2 Tests (7.0); prerequisite for E1–E7 | — | WO-02, WO-03 | `macos/…/UISnapshots.swift`, `windows/…/UI/UISnapshots.cs`, `scripts/ci/run_snapshots.py`, `scripts/ci/check_snapshots.py`, `scripts/ci/test_checks.py`, `.github/workflows/macos.yml`, `docs/DEVELOPMENT.md` (CI section) |
| [WO-02](WO-02-confirmed-bugs.md) | Fix the confirmed bugs (B1–B4, B7–B9, A3) | A1 Reliability (8.5) | — | everything | `TypelessCore/Shortcuts.{swift,cs}`, `testdata/last-dictation-cases.json` (new), the `ShortcutsTests` files, both `SessionController`s, `macos/…/History.swift`, `windows/…/Services/UpdateInstaller.cs`, `docs/DESIGN.md` (one sentence, §Home page and usage accounting) |
| [WO-03](WO-03-design-tokens.md) | Design tokens & identity ("Ink & Ember") | E1 Identity (3.0), E3 (5.5) | — | WO-01, WO-02 | both `DesignSystem`s, `App.xaml` (+ `.xaml.cs` if needed), `macos/Resources/Assets.xcassets/**` (new), `macos/scripts/build-app.sh`, `macos/…/SettingsWindow.swift`, `windows/…/UI/SettingsWindow.xaml{,.cs}`, `windows/…/UI/SettingsPage.cs`, `TypelessCore/Usage.{swift,cs}`, `testdata/usage-cases.json`, the `UsageTests` files, `scripts/ci/test_design_tokens.py` (new), `docs/DESIGN.md` §UI (restructure), `i18n/strings.json` |
| [WO-04](WO-04-hud-capsule.md) | The capsule as the signature + announcements | E4 HUD (4.0), F2 A11y (3.5) | WO-01, WO-03 | WO-05–WO-08 | `macos/…/HUD.swift`, `windows/…/UI/HudWindow.cs`, `windows/…/UI/HudGlow.cs`, (`Session/HudModel.cs`), the glow token lines in the `DesignSystem`s, `DESIGN.md` HUD + Working bullets |
| [WO-05](WO-05-home.md) | Home: first run with something to do, real hierarchy | E2 Home (4.5), G1 (4.5) | WO-03 | WO-04, WO-06–WO-08 | `macos/…/HomePage.swift`, `windows/…/UI/Pages/HomePage.cs`, `DESIGN.md` Home bullet + Heatmap bullet, `strings.json` (append) |
| [WO-06](WO-06-menu-bar-panel.md) | Menu-bar panel / tray flyout | E5 Panel (4.5), F1 (6.5) | WO-03 | WO-04, WO-05, WO-07, WO-08 | `macos/…/MenuPopover.swift`, `windows/…/UI/PopoverWindow.cs`, `DESIGN.md` menu-bar bullet + one clause, `strings.json` (delete "Setup needed") |
| [WO-07](WO-07-onboarding.md) | Onboarding brand pass, parity | E6 Onboarding (5.0), G1 | WO-03 | WO-04–WO-06, WO-08 | `macos/…/Onboarding.swift`, `windows/…/UI/OnboardingWindow.cs`, the `Palette.Brand*` deletion in `DesignSystem.cs`, `DESIGN.md` onboarding bullet, `strings.json` (append) |
| [WO-08](WO-08-cleanup-diff.md) | "What clean-up changed" in History | C1 (7.0), D1 (6.5), E7 (5.5) | WO-01, WO-03 | WO-04–WO-07 | `TypelessCore/CleanupDiff.{swift,cs}` (new), `testdata/cleanup-diff-cases.json` (new), the `CleanupDiffTests` files (new), `macos/…/HistoryPage.swift`, `windows/…/UI/Pages/HistoryPage.cs`, `DESIGN.md` new Clean-up subsection, `strings.json` (append) |
| [WO-09](WO-09-sidebar-and-key-window.md) | macOS sidebar in an active window; live captures really key (follow-up, added after phase A) | E3 (6.0) and F2 (4.0) protected; I2 (7.0) | WO-01, WO-03 | WO-04–WO-08 | `macos/…/SettingsWindow.swift` (`SettingsSidebar`), `AccentColor.colorset`, the `accentColor` → `Brand.ink` lines in `HUD.swift` (and, after WO-06–08 merge, any left in their files), one `accent.system` line in `DesignSystem.swift`, `macos/…/UISnapshots.swift` (`--live` only), `scripts/ci/{run_snapshots,check_snapshots,test_checks,test_design_tokens}.py`, `.github/workflows/macos.yml`, `docs/DEVELOPMENT.md` (CI section), one sentence in `DESIGN.md` §UI |

| [WO-10](WO-10-tail.md) | Tail fix: ink where the app means ink, Windows de onboarding step 2, docs (added after phase B) | closes WO-07 O6; keeps E4's look | WO-07, WO-08, WO-09 | — | the listed lines in `HUD.swift`, `HistoryPage.swift`, `SettingsPages.swift:658`, `DesignSystem.swift` (comments), `DESIGN.md`, `OnboardingWindow.cs` (`ProviderStep`), optionally `SettingsWindow.swift` (header padding) |

**Owner decision (round 1):** the capsule's current look stays on both platforms. WO-04 is rescoped to the real
defects (the blank ✕ in light mode, its binding-note rows), VoiceOver and Narrator announcements, Reduce Motion, and
truthful snapshots. **The always-dark "signature" restyle is dropped; don't propose it again.** PR #79 (`d448479`,
Windows 11 square shadow around the capsule, `DWMWCP_DONOTROUND`) was merged at the owner's request and counts under E4.

## Where files are shared, and the merge rules

1. **`i18n/strings.json` and `macos/Sources/TypelessCore/TranslationsJSON.swift`** are touched by WO-03, WO-05,
   WO-06, WO-07 and WO-08.
   - Workers **append** new keys at the end of `strings.json`. The one exception is WO-06's single deletion.
   - On a merge conflict, the orchestrator takes the union of the keys and runs `python3 i18n/check.py`, which
     regenerates `TranslationsJSON.swift`. Never hand-merge `TranslationsJSON.swift`.
2. **`docs/DESIGN.md`.** WO-03 merges first and splits the combined Home / menu-bar / onboarding bullet into three
   lines. In phase B each work order then edits only its own bullet or line:

   | Work order | DESIGN.md lines |
   |---|---|
   | WO-04 | HUD, Working |
   | WO-05 | Home, and the Heatmap line in §Home page and usage accounting |
   | WO-06 | Menu-bar panel, plus one clause of "Less on the page" |
   | WO-07 | Onboarding |
   | WO-08 | A new subsection in §Clean-up |
   | WO-02 | One sentence in §Home page and usage accounting (Cost) |
3. **`DesignSystem.swift` / `DesignSystem.cs`** belong to WO-03. In phase B only two small edits are allowed, on
   distinct lines: WO-04 adds the glow token lines, and WO-07 deletes `Palette.Brand*`.
4. **`HomePage.*` helpers used elsewhere.** `SetupIssue`/`SetupIssues` are read by WO-03 (sidebar) and WO-06 (panel),
   `DictationTips` by WO-07, `HomePage.IconTile` by WO-07. WO-05 keeps their names and signatures, and adds a
   `columns` layout to `DictationTips` without changing the default.
5. **`SessionController.*`** belongs to WO-02 alone in this round.
6. Every Swift or WinUI change is verified by the macOS and Windows CI workflows. **A red build is a rejected work
   order.** The orchestrator pushes the merged branch after each phase and hands me the snapshot artifacts (including
   the `contact-*.png` sheets once WO-01 lands).

## How I will review (Judge's notes to myself)

- **Read the diff, not the report.** For each work order: `git diff <base>..<branch> -- <files owned>`. Anything
  outside "Files owned", apart from the allowed exceptions above, needs a reason in the report, or it's sent back.
- **Run locally every time:**
  - `dotnet test windows/tests/TypelessCore.Tests` (baseline 523 passed, 6 skipped);
  - `python3 i18n/check.py` (baseline 669 strings, 0 problems);
  - `python -m unittest discover -s scripts/ci -p 'test_*.py'`;
  - `sha256sum` of `Prompts.swift` / `Prompts.cs` against `testdata` (prompts must not change).
- **Snapshots:** compare the new PNGs with `scratchpad/baseline/` for the same scenario. Sample pixels with PIL for the
  numeric criteria (system blue: B > 200, R < 80, 90 < G < 150; amber; crimson; capsule fill), and look at the zh and
  de variants for clipping.
- **Parity:** every UI work order must change both platforms. I compare the mac/win pair of each PNG side by side.
- **Scoring:** after acceptance, I update `../scorecard.md`'s score history, with the evidence (snapshot paths, commit).
- **Round-2 candidates** (not ordered yet):
  - the settings pages pass (vocabulary chips, segmented presets, provider warning state, Windows app icons);
  - the History and Scratchpad reading surfaces and toolbar;
  - macOS Accessibility probes off the main thread (B5, B6);
  - persisted logs, a crash marker and Copy diagnostics (D1);
  - a no-input-sound warning in the capsule;
  - `opentypeless://` deeplinks;
  - README screenshots from CI;
  - shared fixtures for pruning, learning and api-error;
  - the `DictationRun` core extraction (A1/W7);
  - Keychain on macOS (S2);
  - signed-update verification code (needs the owner's key).

---

# Round 2: work orders

*Judge, 2026-12-05. Baseline at 2.8.0 plus the heatmap fix (`306b88c`): **6.35** (`../scorecard.md`, "Round 2
baseline"). If every order below is accepted, the expected score is about **6.6**.*

## Order of work (at most three Workers at a time; files disjoint inside a batch)

```
Batch 1 (in parallel, from claude/evolution-round-2)
  WO-11 Part M  Responsive layout, macOS + the shared snapshot scripts ──┐  merged together: the new image
  WO-11 Part W  Responsive layout, Windows                             ──┘  names are shared by both platforms
  WO-12         Local log, unclean-exit marker, Copy diagnostics
                                    ▼ merge, CI, Judge review
Batch 2 (in parallel, from the branch with batch 1 merged)
  WO-13         Settings pages pass (chips, tokens everywhere, colour for state)
  WO-14         Accessibility follow-ups, History on tokens, panel states in CI
                                    ▼ merge, CI, Judge review
Batch 3
  WO-15         README pictures from that CI run, both platforms; FAQ
```

| WO | Title | Main dimension (score now) | Depends on | Files owned (summary; the order has the exact lines) |
|---|---|---|---|---|
| [WO-11](WO-11-responsive-layout.md) | Every page at every window size | E2 (6.5), E7 (5.75), E6 (6.75), I2 (7.75); E3, F2, J2 | — | **M:** `HomePage.swift`, `HistoryPage.swift`, `ScratchpadWindow.swift`, three field rows of `SettingsPages.swift`, `Onboarding.swift` (if needed), `UISnapshots.swift`, `scripts/ci/{run_snapshots,check_snapshots,test_checks}.py`, `DEVELOPMENT.md` (CI), `DESIGN.md` (Window sizes). **W:** `Pages/HomePage.cs`, `Pages/HistoryPage.cs`, `ScratchpadWindow.cs`, `TitleLine` in `DesignSystem.cs`, `ModelField`, the Providers label column, `StylePage.cs:135`, `SettingsWindow.xaml.cs`, `OnboardingWindow.cs`, `UISnapshots.cs` |
| [WO-12](WO-12-diagnostics.md) | Local log, "quit unexpectedly", Copy diagnostics | J3 (4.5) | — | `TypelessCore/Diagnostics.{swift,cs}` (new), `testdata/diagnostics-cases.json` (new), tests, `AppLog.{swift (new),cs}`, `Program.cs`, `App.xaml.cs`, `AppDelegate.swift`, one-line log calls in both `SessionController`s and `Updater`s, `UpdatesSection` (`SettingsPages.swift:231-299`), `_updates` (`GeneralPage.cs`), `DESIGN.md` §Diagnostics |
| [WO-13](WO-13-settings-pages.md) | Settings pages pass | E3, E1 (6.0) | WO-11, WO-12 | `SettingsPages.swift`, `AppsPage.swift`, the sidebar header in `SettingsWindow.swift`, `ChipFlow` in `DesignSystem.swift`; the six Windows settings pages, the chip panel in `DesignSystem.cs`, `PaneHeader` in `SettingsWindow.xaml`; `test_design_tokens.py` |
| [WO-14](WO-14-accessibility.md) | Accessibility follow-ups, History tokens, panel states | F2, E5 (6.0), E7 | WO-11, WO-12 | `ProviderTile` in `OnboardingWindow.cs`; `CleanupDiff.{swift,cs}` + fixture + tests; `HistoryPage.{swift,cs}`; the heatmap's accessibility lines in `HomePage.{swift,cs}`; the popover states in `UISnapshots.{swift,cs}`; `check_snapshots.py`, `test_checks.py` |
| [WO-15](WO-15-readme-pictures.md) | README pictures from CI; FAQ | J1 (7.0), K1 (1.5) | WO-11 to WO-14 | `scripts/readme_images.py` (new), `docs/images/*`, `README*.md` (pictures, captions, one Privacy sentence, FAQ link), `docs/FAQ.md` (new), one paragraph of `DEVELOPMENT.md` |

### Shared files and merge rules (round 2)

1. **`i18n/strings.json`**: append only (WO-11 W may also change the de/fr translation of the one onboarding subtitle
   it names). On a conflict the orchestrator takes the union and runs `python3 i18n/check.py`; never hand-merge
   `TranslationsJSON.swift`.
2. **`SettingsPages.swift` / `GeneralPage.cs`** in batch 1: WO-12 owns the Updates section only; WO-11 M owns three
   field rows of `SettingsPages.swift` only; WO-11 W doesn't touch `GeneralPage.cs`.
3. **`check_snapshots.py` `inventory()`** is shared by both platforms: WO-11 M writes it in batch 1, agreeing the names
   with WO-11 W through the orchestrator first; WO-14 appends the popover states in batch 2. A name produced by one
   platform only is a red build.
4. **`docs/DESIGN.md`**: WO-11 adds "Window sizes" to §UI, WO-12 adds §Diagnostics, WO-13 one line on chips. Distinct
   places.
5. **A red build is a rejected work order.** The macOS build takes 25–40 minutes; start it once per batch.

### What I will check for every order

- The diff against its owned files; anything else needs a reason in the report.
- Locally: `cd macos && swift build && swift test`, `python3 i18n/check.py`, `python3 scripts/ci/test_design_tokens.py`,
  `scripts/ci` unit tests, and the prompts' SHA-256. (No .NET on this Mac: `dotnet test` is read from CI.)
- The CI pictures, now at three sizes and in four languages after WO-11: the narrow and wide images for every page an
  order touches, mac and Windows side by side.

### Not ordered this round, and why

- **H2, API keys in the macOS Keychain.** `Settings.swift:630-645` moved the keys *out* of the Keychain on purpose: an
  ad hoc or self-signed build makes macOS ask for the login password whenever the signature changes, and a password
  dialog is exactly what stopped the owner's local run this week. With the release certificate now stable it could
  work for release builds, but it can only be tested on a real Mac with a person at the keyboard. The owner decides;
  then it is a small order.
- **B5 / B6, macOS Accessibility probes off the main thread (A1).** Real hang risk with a misbehaving app, but it is
  Swift-concurrency work in `SessionController.swift`, `FocusProbe.swift` and `EditWatcher.swift` that needs a live
  check. First in line for round 3.
- **G1, Windows on-device first run.** Onboarding already starts the model download while the user tries the key
  (`OnboardingWindow.cs:631-636`); what's left (recording while the model downloads) is a `SessionController.cs`
  change that CI alone can't verify.
- **D1, `opentypeless://` links and a dictation CLI.** Worth it, but each needs an installer change on Windows
  (protocol registration) and the owner's view on what may be triggered from outside. Round 3.
- **The `DictationRun` core extraction (I1), signed updates (needs the owner's key), notarisation and Authenticode
  (paid accounts), the capsule's look (owner's decision).**

## Round 3 candidates

*Judge, 2026-12-05, at the close of round 2 (6.57). These are the round-2 deferrals and review notes. Each is one
order or part of one.*

| Candidate | Dimension | Why it waited / what it needs |
|---|---|---|
| **B5 / B6: macOS Accessibility probes off the main thread** | A1 | A misbehaving app can hang dictation. This is Swift-concurrency work in `SessionController.swift`, `FocusProbe.swift` and `EditWatcher.swift`. It is first in line and needs one live check. |
| **Snapshot gaps** | I2, E3 | Three items, one small order in `UISnapshots.{swift,cs}` and `scripts/ci`: (1) a scrolled-to-bottom General capture, so the Diagnostics row and the unclean-exit footer are seen (WO-12 note); (2) CJK terms in the zh vocabulary sample (WO-13 note); (3) a wide Vocabulary & Style capture (WO-13 (g)). |
| **Windows on-device first run** | G1 | Let a recording start while the model is still downloading. This is a `SessionController.cs` change that CI alone can't fully verify. |
| **`opentypeless://` links and a dictation CLI** | D1 | Needs the owner's view on what may be triggered from outside, and Windows needs the protocol registered in the installer. |
| **The Keychain decision** | H2 | The owner decides first (see the scorecard, "For the owner"). After that it is a small order: release builds only, with a migration. |
| Small tail, to apply directly | E6, J1 | `OnboardingWindow.cs:471`: drop `Math.Floor` (WO-14). FAQ: "Everything else is in one folder" (WO-15 note 1). Spoken diff list: "twelve…" rather than "twelve, …." (WO-14 note 1). |
| `DictationRun` core extraction | I1 | A larger refactor, best after B5/B6 settle the threading. |

---

# Round 3: work orders (the visible UI pass)

*Judge, 2026-12-06. Baseline 2.9.0 (`a93c109`), re-scored by the pictures: **6.52** (`../scorecard.md`, "Round 3
baseline"). The owner's request: "主要看看UI有什么可以提升的，再提升试试看" — find what in the UI can still be improved, and
improve it. The audit is `../research/ui-audit-round3.md` (findings ranked by visible impact, plus references beyond
dictation apps). If all three orders below are accepted, the expected score is about **6.6**, and the release is
**2.10.0** (polish and two upgraded surfaces; no main page restructured).*

## Order of work (batch 1: three Workers in parallel, files disjoint)

```
Batch 1 (in parallel, from the round-3 branch)
  WO-16 Home alive + en-light-used scenario   (part 0, the scenario, first)
  WO-17 Settings window finish
  WO-18 History, Scratchpad, Windows provider row
                       ▼ merge, one CI run per platform, Judge review
```

| WO | Title | Main dimension (baseline) | Depends on | Files owned (the order has the exact lines) |
|---|---|---|---|---|
| [WO-16](WO-16-home-alive.md) | Home that feels alive (30-day trend, today ring, a warm first run) and the in-use pages in light | E2 (7.0), E1 (6.0), I2 (8.25) | — | `HomePage.swift`, `Pages/HomePage.cs`, `scripts/ci/{run_snapshots,check_snapshots,test_checks}.py`, (workflows only if an artifact path changes), `DEVELOPMENT.md` (one CI sentence), `DESIGN.md` Home + Heatmap bullets, `strings.json` (append) |
| [WO-17](WO-17-settings-finish.md) | The settings window's finish: sidebar selection, permission status, monograms, no scroll tracks | E3 (6.75), E1 | — | `SettingsWindow.swift` (`SettingsSidebar`), `SettingsPages.swift` (`PermissionControl`, `NoteEditor`), `AppsPage.swift`, `Pages/GeneralPage.cs` (Permissions + `RefreshPermissions`), `Pages/AppsPage.cs`, `DESIGN.md` Settings-window bullet + one "Less on the page" sentence, `strings.json` (append) |
| [WO-18](WO-18-history-scratchpad-onboarding.md) | History and Scratchpad that read as finished; the Windows provider row | E7 (6.25), E6 (6.5), I3 (7.75) | — | `HistoryPage.swift`, `ScratchpadWindow.swift`, `Onboarding.swift`, `Pages/HistoryPage.cs`, `ScratchpadWindow.cs`, `OnboardingWindow.cs`, `DESIGN.md` onboarding bullet + §Scratchpad (+ the clean-up diff lines), `strings.json` (append, if any) |

### Shared files and merge rules (round 3)

1. **`i18n/strings.json`**: append only; on a conflict take the union and run `python3 i18n/check.py`. Never hand-merge
   `TranslationsJSON.swift`.
2. **`docs/DESIGN.md`**: distinct places — WO-16 the Home and Heatmap bullets; WO-17 the Settings-window bullet and one
   sentence of "Less on the page"; WO-18 the onboarding bullet, §Scratchpad and the clean-up-diff lines.
3. **No order edits `DesignSystem.*`, `App.xaml`, `AccentColor.colorset` or `UISnapshots.*`.** The shared looks (the
   soft selection, ink 8 % / white 10 %, radius 8; the text-field look, a 1 pt 10 % hairline at rest and a 1.5 pt ink
   35 % ring plus a 3 pt ink 8 % halo when focused) are written inline with the same numbers in each order's files.
   After batch 1, if the Judge accepts all three, a small follow-up may lift them into `DesignSystem.*` as tokens.
4. **The snapshot scripts belong to WO-16.** WO-18's History pictures in `en-light-used` are judged once WO-16 lands.
5. **A red build is a rejected work order.** Start one macOS and one Windows build for the merged batch; Workers commit
   after each platform and name their compile risks.

### What I will check for every order

- The diff against its owned files; anything else needs a reason in the report.
- `python3 i18n/check.py`, `python3 scripts/ci/test_design_tokens.py`, the `scripts/ci` unit tests, the prompts'
  SHA-256, `dotnet test` from CI.
- The pictures named in each order's Acceptance, with the pixel targets written there, mac and Windows side by side,
  default, narrow and wide, in en/zh/de/fr, light and dark (and `en-light-used`).

### Not ordered in batch 1, and why

- **The dark-mode accent (audit finding 11).** `accent.system` dark #757579 makes "on" switches dim. It can rise only
  once the sidebar no longer draws its selection in the accent (WO-17). A small token order after batch 1.
- **Providers page "Other providers" list (finding 9)**, and a one-line "today" in the menu-bar panel: worth doing,
  lower payoff than batch 1. Candidates for batch 2.
- **The round-3 engineering candidates** from round 2 (B5/B6 off the main thread, Windows on-device first run,
  `opentypeless://` links and a CLI, the Keychain decision, `DictationRun`): still open; this batch is the owner's UI
  request. The snapshot gaps listed in "Round 3 candidates" (scrolled General, CJK vocabulary, wide Vocabulary) can
  ride on WO-16's script changes if the Worker has room; they are not required.
- **The capsule's look**: frozen by the owner.

## Round 4

*Judge, 2026-12-11. Baseline: 2.11.0 (`aed004b`, PR #86) at **6.659** (Σ 665.875), judged from code and CI's
automated checks: the round-4 pictures couldn't be reached (`../scorecard.md`, "Round 4 baseline"; audit
`../research/audit-round4.md`). The owner's emphasis: a more refined UI first, then performance, responsiveness and
robustness, both platforms in step, official frameworks only. The capsule's look stays frozen; no feature is removed;
no new features are ordered (ideas are listed below for the owner).*

### Batch 1 (three Workers in parallel, disjoint files)

| WO | Title | Main dimension (baseline) | Depends on | Files owned (the order has the exact lines) |
|---|---|---|---|---|
| [WO-19](WO-19-settings-additions-and-below-the-fold.md) | 2.11.0's Settings additions finished (Providers grouped with marks, Links behind one disclosure with distinct names, the capsule's page name) and CI that sees below the fold and History's full action row | E3 (7.5), F1 (7.0), F2 (5.75), I2 (8.5), J1 (7.25) | — | `SettingsPages.swift` (Providers, `ProviderCard`, `LinksSection`), `AppsPage.swift` + `Pages/AppsPage.cs` (monogram visibility), `Pages/ProvidersPage.cs`, `Pages/ShortcutPage.cs` (Links), `UISnapshots.*`, `scripts/ci/{run_snapshots,check_snapshots,test_checks}.py`, `DEVELOPMENT.md` (CI paragraph), the capsule string at `SessionController.swift:2057` and `SessionController.Automation.cs:295`, `DESIGN.md` Providers + links bullets, `strings.json` (append) |
| [WO-20](WO-20-history-home-panel-respond.md) | History's action row in three tiers that always fit; one feedback timing and quiet motion on tokens; Windows Undo glyph; Windows Home renders only on change | E7 (6.5), E5 (6.75), E2 (7.75), E1 (6.5), I3 (8.0) | — | `HomePage.swift`, `HistoryPage.swift`, `MenuPopover.swift` (copy feedback), `SettingsWindow.swift` (detail transition), `DesignSystem.swift` + `UI/DesignSystem.cs` (`Motion.feedback` only), `Pages/HomePage.cs`, `Pages/HistoryPage.cs`, `PopoverWindow.cs`, `Glyphs.cs`, `RedoMenu.cs` (if needed), `test_design_tokens.py`, `DESIGN.md` Home/History/panel + Motion lines, `strings.json` (append) |
| [WO-21](WO-21-nothing-waits-on-the-ui-thread.md) | Nothing waits on the UI thread: macOS delivery probes awaited off main, History and ledger writes through a tested `WriteQueue` on both, macOS import off main with Windows' limit, a stall line in `app.log` on both | A1 (9.25), I1 (6.5), I3, J3 (6.5) | — | `FocusProbe.swift`, `TextInserter.swift`, `SessionController.swift` (the six probe call sites, all after line 1200), `History.swift`, `UsageStore.swift`, `SettingsFile.swift`, `AppDelegate.swift`, `StallWatch.swift` (new), `TypelessCore/WriteQueue.{swift,cs}` + tests, `Services/History.cs`, `Services/UsageStore.cs`, `Services/StallWatch.cs` (new), `App.xaml.cs`, `TrayIcon.cs` (the `WM_ENDSESSION` line), `DESIGN.md` §Delivery, undo sentence, §Persistence, §Diagnostics |

### Shared files and merge rules (round 4)

1. **`i18n/strings.json`**: append only; on a conflict take the union and run `python3 i18n/check.py`. Never hand-merge
   `TranslationsJSON.swift`.
2. **`docs/DESIGN.md`**: distinct places — WO-19 the Providers "The page." bullet and the links bullet (`:230`, `:237`);
   WO-20 §UI's Home, History and panel lines and the Motion line; WO-21 §Delivery, the undo sentence (`:228`),
   §Persistence, §Diagnostics. Merge each order's hunks as they are.
3. **`DesignSystem.*` and `Glyphs.cs` belong to WO-20** (one token, one glyph). WO-19 leaves a local 1.5 s constant
   marked `// WO-20: Motion.feedback` in the Links section; whichever lands second, the orchestrator points it at
   `Motion.feedback` in the merge commit.
4. **The snapshot scripts and `UISnapshots.*` belong to WO-19.** WO-20's action-row acceptance is judged on WO-19's
   seeded recording once both land.
5. **The SessionController files.** WO-19 changes one string line in each; WO-21 the macOS probe call sites after line
   1200; nobody touches lines 150–900 of `SessionController.swift`, `AudioRecorder`, `Microphones` or
   `WarmMicrophoneBackoff` (PR #85, `fix/airpods-warm-mic-lag`, another task's work). If PR #85 merges first, rebase,
   don't resolve its hunks by hand.
6. **A red build is a rejected work order.** Start one macOS and one Windows build for the merged batch; Workers commit
   after each platform and name their compile risks (WO-21's Swift concurrency is the riskiest of the round).

### What I will check for every order

- The diff against its owned files; anything else needs a reason in the report.
- `python3 i18n/check.py`, `python3 scripts/ci/test_design_tokens.py`, the `scripts/ci` unit tests, the prompts'
  SHA-256, `swift test` / `dotnet test` from CI.
- The code targets in each order's Acceptance. If the orchestrator can get the CI pictures, the pictures named there,
  mac and Windows side by side, including WO-19's new `bottom-*` captures; the round-4 E-scores are re-read from them
  either way.

### Expected score and release

If all three are accepted: Σ 665.875 + 3.75 (WO-19) + 3.0 (WO-20) + 5.0 (WO-21) = **677.625, 6.776, shown as 6.8**.
**Release: 2.12.0.** Every change is visible or felt (tidier Settings, an action row that fits, motion, no hitches),
but no page is restructured and nothing breaks compatibility, so not 3.0.0; it is more than a fix release, so not
2.11.1.

### Not ordered in batch 1, and why

- **Spacing on the 4-point grid** (audit finding 11: 94 of 135 macOS literals and 52 of 82 Windows `Spacing` values are
  off it) and **lifting the shared looks into `DesignSystem.*`** (finding 12). Real craft gains, but they touch every
  page file that batch 1 is editing. Batch 2, with a spacing lint in strict files.
- **Gating `paste-last`, `undo-last` and `redo-last` links behind the switch**: an owner decision (below).
- **The capsule's look**: frozen by the owner.

### Ideas for the owner (features; not ordered, he decides)

- Put the links that act without the microphone behind "Let links start dictation" (security; see the scorecard).
- A model picker that names models in plain words, with speed and price per hour.
- A shareable stats card from Home (words this month, time saved).
- A Home that scrolls into History (a 3.0-class rework).
- A per-dictation "what left this Mac / PC" receipt, and a one-switch local-only mode.
- On-device clean-up with Apple's Foundation Models where available.
- macOS 14 / 15 support; mobile; meeting transcription.
- Still the owner's, as before: notarisation and signing, the WinGet token, the Keychain decision, a VoiceOver and
  Narrator pass by a person, launch (K1).

# Round 5

*Judge, 2026-12-11. Starting point: round 4 as reviewed, **Σ 676.0, 6.76** (`../scorecard.md`, "Round 5 plan"), on
`claude/evolution-round-5` at `ab2bac0`. The owner asked for a UI that looks more refined, judged by our taste after a
study of well-made SwiftUI and WinUI apps (`../research/reference-apps-round4.md`), and for system- and app-level
optimisation, both platforms in step. This round takes the study's navigation and polish items (UI refinement, not new
features) and the round-4 audit's deferred spacing finding. The capsule's look stays frozen; no feature is removed;
`AudioRecorder` and `SessionController.swift` lines 150–900 (PR #85) are untouched.*

### Batch 1 (three Workers in parallel, disjoint files)

| WO | Title | Main dimension (round 4) | Depends on | Files owned (the order has the exact lines) |
|---|---|---|---|---|
| [WO-22](WO-22-find-any-setting.md) | Find any setting: a shared, checked index; search in the sidebar (macOS) and the pane's AutoSuggestBox (Windows); landing on the row with a soft highlight; Fix lands on the fix; ⌘1–8 / Ctrl+1–8, ⌘F / Ctrl+F; the macOS window titled by its page | F1 (7.25), F2 (5.75), E3 (7.75), I2 (8.75) | — | `TypelessCore/SettingsIndex.{swift,cs}` + tests + `testdata/settings-search-cases.json`, `scripts/ci/test_settings_index.py` (new), `SettingsWindow.swift`, `DesignSystem.swift` (`Brand` token, `CardSection`, `CardRow`), `HomePage.swift` (`SetupIssue`, Fix), `HistoryPage.swift` (focus hook), `AppDelegate.swift` (`// MARK: - Main menu` only), `UI/SettingsWindow.xaml.cs` (not lines 33–35), `UI/SettingsPage.cs`, `UI/DesignSystem.cs`, `Pages/HomePage.cs` (`SetupIssues`, Fix), `Pages/HistoryPage.cs` (focus hook), `UISnapshots.*`, `scripts/ci/{run_snapshots,check_snapshots,test_checks}.py`, `test_design_tokens.py` (`REQUIRED_TOKENS` only), `DEVELOPMENT.md` (CI paragraph), `DESIGN.md` Settings window + Design tokens bullets, `strings.json` (append) |
| [WO-23](WO-23-menu-bar-and-tray.md) | The menu bar and the tray: a native secondary-click menu, one-line Recent rows, the mark in the processing icon, the Windows flyout rises and stops rebuilding, StallWatch across sleep, the paste-last closures labelled | E5 (7.0), E1 (6.75), I3 (8.5) | — | `AppDelegate.swift` (`// MARK: - Status item + popover` only), `MenuPopover.swift`, `DesignSystem.swift` (`enum Logo` only), `StallWatch.swift`, `SessionController.swift` (`:1281`, `:1819` only), `TextInserter.swift` (if needed), `UI/TrayIcon.cs`, `UI/PopoverWindow.cs`, `UI/TrayMenu.cs` (new), `App.xaml.cs`, `Services/StallWatch.cs`, `DESIGN.md` panel bullet + §Diagnostics Stalls paragraph, `strings.json` (append, if any) |
| [WO-24](WO-24-title-bars-about-rhythm.md) | The frame and the rhythm: Windows' native `TitleBar` in Settings and the Scratchpad, About as General's last section, a spacing lint and the pages moved onto the 4-pt grid | E3, E1, I1 (6.75), E7 (7.0), F1 | — | `SettingsPages.swift`, `AppsPage.swift`, `Onboarding.swift`, `ScratchpadWindow.swift`, `UI/SettingsWindow.xaml`, `UI/SettingsWindow.xaml.cs` (lines 33–35 only), `Pages/{General,Shortcut,Providers,Models,Style,Apps}Page.cs`, `UI/OnboardingWindow.cs`, `UI/ScratchpadWindow.cs`, `TypelessCore/ProjectLinks.{swift,cs}` + tests + `testdata/project-links.json`, `test_design_tokens.py` (`lint_spacing` and its tests only), `DESIGN.md` three new §UI bullets, `strings.json` (append) |

Against round 4: every file above that round 4 touched (`AppDelegate.swift`, `DesignSystem.*`, `HomePage.*`,
`HistoryPage.*`, `MenuPopover.swift`, `SettingsWindow.swift`, `SettingsPages.swift`, `AppsPage.*`, `PopoverWindow.cs`,
`TrayIcon.cs`, `App.xaml.cs`, `StallWatch.*`, `TextInserter.swift`, `SessionController.swift`, `UISnapshots.*`, the CI
scripts) is taken **from round 4's final head**, never from `ab2bac0` if they differ: see rule 7.

### Shared files and merge rules (round 5)

1. **`i18n/strings.json`**: append only; on a conflict take the union and run `python3 i18n/check.py`. Never hand-merge
   `TranslationsJSON.swift`; regenerate it.
2. **`docs/DESIGN.md`**: distinct places. WO-22 the **Settings window** bullet (`:308`) and the **Design tokens** bullet
   (`:311`); WO-23 the **menu-bar panel** bullet (`:316`) and §Diagnostics' **Stalls** paragraph; WO-24 three new
   bullets inserted between **Window sizes** (`:313`) and **Home** (`:314`). The bullets are single long lines, so a
   Worker edits only its own lines and never reflows a neighbour.
3. **`DesignSystem.swift`** by block: WO-22 `enum Brand` (one token), `CardSection`, `CardRow` and new helpers right after
   `CardRow`; WO-23 `enum Logo`; WO-24 nothing. **`UI/DesignSystem.cs` belongs to WO-22.** Nobody edits `App.xaml`.
4. **`AppDelegate.swift`** by MARK block: WO-22 `// MARK: - Main menu`, WO-23 `// MARK: - Status item + popover`; the
   launch code (`show(page:)` calls) is nobody's: WO-22's landing works through `show(page:)` itself.
5. **`UI/SettingsWindow.xaml.cs`**: WO-22's, except the constructor's three title-bar lines 33–35, which are WO-24's.
   `UI/SettingsWindow.xaml` is WO-24's alone (WO-22 sets the search box from code).
6. **`scripts/ci/test_design_tokens.py`**: WO-22 adds `"selection.soft"` to `REQUIRED_TOKENS`; WO-24 adds `lint_spacing`,
   its tests and the strict-files test. **Merge WO-24 last** (or rerun its lint after merging the others): its lint then
   covers WO-23's `MenuPopover.swift` and `PopoverWindow.cs`, and any value WO-23 left off the grid fails there.
7. **Where round 5 starts.** Workers branch from `claude/evolution-round-5` only after round 4's final head (PR #87,
   CI green, with any late review fixes) is merged into it; if round 4 changes again after they start, merge it into
   round 5 first, then rebase each Worker's branch, never resolve round-4 hunks by hand.
8. **The SessionController files and PR #85.** Only WO-23 touches `SessionController.swift`, at `:1281` and `:1819`;
   nobody touches lines 150–900, `AudioRecorder`, `Microphones` or `WarmMicrophoneBackoff`. If PR #85 merges first,
   rebase.
9. **The settings index after WO-24.** WO-24's report lists the About section's index entries; the orchestrator adds them
   to both `SettingsIndex` files in the merge commit and reruns `test_settings_index.py`.
10. **A red build is a rejected work order.** One macOS and one Windows build for the merged batch; Workers commit after
    each platform and name their compile risks (WO-22's `ScrollViewReader` in a grouped `Form` and WO-23's tray
    `MenuFlyout` host are the round's riskiest).

### What I will check for every order

- The diff against its owned files and blocks; anything else needs a reason in the report.
- `python3 i18n/check.py`, `python3 -m unittest discover -s scripts/ci -p 'test_*.py'` (the token tests, the new
  spacing lint and settings-index check, the snapshot checks), the prompts' SHA-256, `swift test` / `dotnet test` from CI.
- The code targets in each order's Acceptance, then the pictures it names from the `ci-screenshots` branch
  (`pr-<n>/{macos,windows}/<scenario>/<file>`), mac and Windows side by side, against round 4's pictures in `pr-87/` for
  regressions. The round-4 E-scores are re-read from `pr-87/` first.

### Expected score and release

If all three are accepted: Σ 676.0 + 4.25 (WO-22) + 2.625 (WO-23) + 3.5 (WO-24) = **686.375, 6.864, shown as 6.9**.
**Release: 2.13.0.** Users get new, visible ways to get around (settings search that lands on the row, a native tray and
menu-bar menu, keyboard page switching, About) and a more finished frame, but nothing is restructured or removed and
nothing breaks compatibility, so not 3.0.0; it is more than polish on what's there, so not 2.12.1.

### Verdicts (Judge, round 5 final, CI 48892889535, PR #88 at `cf95c69`)

| WO | Verdict | Review | Carried to round 6 |
|---|---|---|---|
| WO-22 | **Accept** | `../reviews/WO-22-review.md` | Should-fix:<br>• A mid-page `landed-*` that must differ from `bottom-*-general` (`UISnapshots.swift:241`, `check_snapshots.py:301`).<br>• One identity in `LandingTarget` (`DesignSystem.swift:689`).<br>• Announce ↓/↑ in the macOS results (`SettingsWindow.swift:151`).<br>• Check the macOS search text live (`search-en.png`). |
| WO-23 | **Accept** | `../reviews/WO-23-review.md` | Nice only:<br>• `RenderKey` uses the text's length.<br>• Exit through the `TrayMenu` host.<br>• macOS sleep pause.<br>• Keycap gap 4 → 8.<br>• Long stamps. |
| WO-24 | **Accept** | `../reviews/WO-24-review.md` | Should-fix: the lint lets token ± literal through (`SettingsPages.swift:2398`, `Onboarding.swift:556`, `ScratchpadWindow.swift:401`). |

No must-fix: the HUD pictures are pixel-identical to `pr-87`, no feature was removed, and CI is green on both
architectures of both apps. **Round 5 final: Σ 684.75, 6.848, shown as 6.8** (plan 686.375 on a base of 676.0; see
`../scorecard.md`, "Round 5 final"). Release 2.13.0. The ten most visible weaknesses left are in
`../research/visual-notes-round5.md`.

### Not ordered in batch 1, and why

- **The macOS event tap off the main thread**: the round's one structural optimisation left. It needs the owner's
  `app.log` `stall` lines from 2.12.0 in real use and a live check by a person; ordered once the data shows the tap is
  the cause.
- **Spacing in Home, History, the panel's neighbours and `DesignSystem.*`**: those files are WO-22's or WO-23's this
  round; the lint makes the next pass mechanical.
- **Lifting shared looks into `DesignSystem.*`** (audit finding 12), **disabled rows that say why**, the Windows Undo
  glyph from `FluentIcons.ttf`: next round.

### Ideas for the owner (features; not ordered, he decides)

- `opentypeless://settings/<page>` (and `…/<page>/<row>`) links, so docs, the README and support replies can open the
  exact setting (the scout's item 2; WO-22's landing makes it a small change).
- A "Getting started" checklist on Home that ticks itself off (key, permission, first dictation, a style), from the
  same setup issues Fix uses.
- Everything still open from round 4's list (model picker in plain words, stats card, local-only mode, Foundation
  Models clean-up, macOS 14/15, mobile, meetings).
- Still the owner's: notarisation and signing (G2), the WinGet token, the Keychain decision (H2), a VoiceOver and
  Narrator pass by a person (F2), launch (K1).

# Round 6

*Judge, 2026-12-11. Starting point: 2.13.0 (`a6f8364`), round 5 final with its should-fix follow-up merged (`2b4e80c`,
`22d93cb`, `cf9fe29`, `866cfce`). The true base is **Σ 684.75, 6.848** (`../scorecard.md`, "Round 5 final"). The
round's inputs:*

- *`../research/visual-notes-round5.md`, the ten most visible weaknesses;*
- *the round-5 reviews' should-fix and Nice items;*
- *`../research/reference-apps-round4.md`, of which every Top-10 item has landed;*
- *the CI pictures of PR #88 (`ci-screenshots:pr-88/`).*

*The orders take what a user sees on existing surfaces, both platforms in step:*

- *Chinese headings on Windows;*
- *amber in the dark;*
- *the macOS title over scrolled content;*
- *the sidebar's edge;*
- *the Windows search popup;*
- *the panel's stamps and keycap;*
- *the Scratchpad's first row;*
- *History and Home on the grid.*

*Nothing new is added. The capsule's look stays frozen; no feature is removed; `AudioRecorder` and `SessionController.swift`
lines 150–900 are untouched.*

### Batch 1 (three Workers in parallel, disjoint files)

| WO | Title | Main dimension (round 5) | Depends on | Files owned (the order has the exact blocks and lines) |
|---|---|---|---|---|
| [WO-25](WO-25-type-and-colour.md) | Type and colour that hold up: CJK headings in one weight on Windows, an opaque amber ramp that stays amber in the dark, a keycap edge in the dark, Home marked strict | E1 (7.0), E2 (7.75), J2 (7.75) | — | `DesignSystem.swift` (`enum Brand`, `enum KeyCapColors`), `HomePage.swift` (bars' fill, heatmap shade and legend, two spacing lines, marker), `UI/DesignSystem.cs` (`Brand`, `KeyCapColors`, `Ui.Style`, `KeyCaps`), `App.xaml` (theme font resource), `Pages/HomePage.cs` (`ActivityHeatmap.Shade`, legend, bars, marker), `TypelessCore/UiFonts.cs` + test (new), `test_design_tokens.py` (`REQUIRED_TOKENS`, the dark-ramp test), `DESIGN.md` Design tokens, Heatmap and Localization bullets |
| [WO-26](WO-26-settings-frame-finished.md) | The settings frame, finished: the macOS title over scrolled content, one sidebar edge, Windows results on one line, one landing behaviour for screen readers, no notch, live search and landing pictures | E3 (8.0), F1 (7.75, +0.25 held), I2 (9.0), I3 (8.5) | — | `SettingsWindow.swift`, `DesignSystem.swift` (the Landing block, `:651-769`), `HomePage.swift` (`SetupIssue` only), `UISnapshots.*`, `UI/SettingsWindow.xaml.cs`, `UI/SettingsPage.cs`, `UI/DesignSystem.cs` (`CardRow`, `LandingHighlight`), `UI/SettingsWindow.xaml` (if needed), `scripts/ci/{run_snapshots,check_snapshots,test_checks}.py`, `DEVELOPMENT.md` CI paragraph, `DESIGN.md` Settings window and Native controls bullets, `strings.json` (append) |
| [WO-27](WO-27-lists-at-a-glance.md) | Lists that read at a glance: short stamps and a roomier keycap in the panel, New note first in the Windows Scratchpad, History on the grid, the parity tail (`RenderKey`, macOS sleep pause, snippet padding) | E5 (7.5), E7 (7.25), I1 (7.0), I3, J3 (7.0) | merges last | `MenuPopover.swift`, `HistoryPage.swift`, `StallWatch.swift`, `SettingsPages.swift` (`:2425` only), `ScratchpadWindow.swift` (help text only), `UI/PopoverWindow.cs`, `Pages/HistoryPage.cs`, `UI/ScratchpadWindow.cs`, `Pages/StylePage.cs` (`:706` only), `TypelessCore/RecentStamp.{swift,cs}` + tests + `testdata/recent-stamp-cases.json` (new), `test_design_tokens.py` (`SPACING_STRICT_FILES` only), `DESIGN.md` panel, History, Rhythm and Scratchpad-window bullets, `strings.json` (append, or the one label) |

### Shared files and merge rules (round 6)

1. **`i18n/strings.json`**: append only. On a conflict, take the union and run `python3 i18n/check.py`. Never hand-merge
   `TranslationsJSON.swift`; regenerate it.
2. **`docs/DESIGN.md`**: distinct bullets. The bullets are single long lines, so a Worker edits only its own lines and
   never reflows a neighbour.
   - WO-25: **Heatmap** (`:271`), **Design tokens** (`:311`), **Localization** (`:324`).
   - WO-26: **Settings window** (`:308`), **Native controls** (`:309`).
   - WO-27: §Scratchpad **The window** (`:209`), **Rhythm** (`:314`), **History** (`:318`), **The menu-bar panel**
     (`:319`).
3. **`DesignSystem.swift` by block.**
   - WO-25: `enum Brand` and `enum KeyCapColors`.
   - WO-26: `// MARK: Landing on a section or a row (WO-22)` (`LandingTarget`, `LandingProbe`).
   - WO-27: nothing. `Date.shortStamp` stays as it is.
4. **`UI/DesignSystem.cs` by block.**
   - WO-25: `Brand`, `KeyCapColors`, `Ui.Style`, `KeyCaps`.
   - WO-26: `CardRow` and `LandingHighlight`.
   - WO-27: nothing. `Formatting.ShortStamp` stays as it is.
5. **`App.xaml`** is WO-25's alone, for the theme font resource. Nobody else edits it.
6. **`HomePage.swift` by block.** WO-25 has the bars, the heatmap, the two spacing lines and the strict marker; WO-26
   has `SetupIssue` (`:136-165`). **`Pages/HomePage.cs` is WO-25's.**
7. **`scripts/ci/test_design_tokens.py`.** WO-25 adds three `heat.*` to `REQUIRED_TOKENS` and the dark-ramp test; WO-27
   adds seven files to `SPACING_STRICT_FILES`. WO-26 doesn't touch it.
8. **Merge WO-27 last.** Its strict list names files that WO-25 (`HomePage.*`) and WO-26 (`SettingsWindow.swift`,
   `SettingsPage.cs`, `SettingsWindow.xaml.cs`) mark. After the batch is merged, rerun
   `python3 -m unittest discover -s scripts/ci -p 'test_*.py'`: `lint_spacing` then covers every strict file as merged.
   WO-25 and WO-26 can merge in either order.
9. **The SessionController files and `AudioRecorder`.** Nobody touches `SessionController.swift` (lines 150–900 belong
   to another task) or `AudioRecorder`. WO-27's sleep pause lives in `StallWatch.swift` alone.
10. **The HUD.** `HUD.swift`, `HudWindow.cs`, `HudColors` and `HUDColors` are frozen. Every `hud-*.png` must be
    pixel-identical to `pr-88`'s.
11. **A red build is a rejected work order.** One macOS and one Windows build for the merged batch. Workers commit after
    each platform and name their compile risks. The round's riskiest are:
    - WO-25's comma-separated `FontFamily` and theme font resource;
    - WO-26's scroll-edge treatment over a grouped `Form` and the `AutoSuggestBox` popup's width;
    - WO-27's full-width New note button in the Scratchpad's list.

### What I will check for every order

- The diff against its owned files and blocks; anything else needs a reason in the report.
- `python3 i18n/check.py`; `python3 -m unittest discover -s scripts/ci -p 'test_*.py'` (tokens, the spacing lint and its
  strict files, the settings index, the snapshot checks); the prompts' SHA-256; `swift test` / `dotnet test` from CI.
- The code targets in each order's Acceptance.
- Then the pictures it names, from `ci-screenshots:pr-<n>/`, mac and Windows side by side, against `pr-88/` for
  regressions, with pixels sampled where the order gives a number (saturation, contrast, edges within 1 px).

### Expected score and release

If all three are accepted: Σ 684.75 + 2.625 (WO-25) + 3.5 (WO-26) + 3.5 (WO-27) = **694.375, 6.944, shown as 6.9**.
WO-26's figure includes F1's quarter point held from round 5. That point is released by this round's pictures of work
already merged, not by new work.

**Release: 2.13.1.** Every change refines a surface people already use: headings, colours, the title edge, results,
stamps, a first row, spacing. Nothing is new to find or learn, nothing is restructured or removed, and nothing breaks
compatibility.

### Not ordered, and why

- **Provider marks** (visual notes #9, first half). The grey monograms make O stand for OpenRouter, OpenAI and Ollama.
  Drawing a mark per provider is a brand decision (our own monochrome marks or the vendors' logos under their terms), so
  it is the owner's. See the ideas below.
- **Windows Providers as one card per group** (#9, second half). Windows 11 Settings stacks one card per item, so this is
  platform convention, not a fault. The page reads as a catalogue, not as a mistake.
- **macOS About rows without icons** ("Also seen"). This is macOS convention, as the round-5 review judged.
- **Spacing in `DesignSystem.*`** (11 values on macOS, 14 on Windows). Its blocks are split across WO-25 and WO-26 this
  round; next round, one order can own both files.
- **Pictures of the secondary-click menus, the processing ring in the menu bar and tray, and the flyout's rise.** System
  menus and the notification area aren't drawn by an off-screen capture. This needs a live Windows capture: CI
  infrastructure, next round.
- **Checking that the Windows `TrayMenu` Exit still quits** (WO-23 Nice). This needs a device, so it is in the owner's
  checks below.
- **The macOS event tap off the main thread**, and **the Windows on-device first run** (G1). These are behaviour changes
  that need a person's live check and, for the tap, real stall data. They are listed for the owner.

### Ideas for the owner (features beyond polish; not ordered, he decides)

- **Provider marks.** A small monochrome mark per provider in place of the letter monograms, on Providers, onboarding
  and the Models pickers. They would be our drawings, not vendors' logos, unless he decides to use logos under their
  brand terms.
- **`opentypeless://settings/<page>[/<row>]` links**, so the docs, the README and support replies open the exact
  setting. WO-22's landing makes this small.
- **A "Getting started" checklist on Home** that ticks itself off (key, permission, first dictation, a style), from the
  setup issues Fix already uses.
- **Windows: dictate while the on-device model downloads** (G1). The first dictation is held, not failed. This is a
  `SessionController.cs` change that only a live run can verify.
- **The macOS event tap off the main thread**, once `app.log`'s `stall` lines from 2.12.0 or later show that the tap is
  the cause.
- **Still open from earlier rounds:**
  - a model picker in plain words;
  - a shareable stats card;
  - a local-only mode;
  - Foundation Models clean-up;
  - macOS 14 / 15;
  - mobile;
  - meetings.
- **The owner's own checks and actions:**
  - notarisation and signing (G2), and the WinGet token;
  - the Keychain decision (H2);
  - a VoiceOver and Narrator pass by a person (F2);
  - launch (K1);
  - after WO-25, one look at Chinese headings on a retail Windows PC;
  - one check that the tray menu's Exit quits.

# Round 7

*Judge, 2026-12-12. From the owner's notes of Dec 12 (record in `../HANDOFF.md`): the sidebar flicker when Settings
opens from the menu bar, a calmer Models page with every setting kept, time saved that counts the whole wait, Transcribe
file with several files, and a better-looking app overall with Home open to a refresh. Firm rule from the owner: every
change lands on Windows and macOS together. Starting point: `claude/evolution-round-6` at `f9dab23` (stage 3 merged).
Release target: 2.14.0.*

### Batch 1 (four Workers in parallel, disjoint files)

| WO | Title | Files owned (the order has the exact blocks) |
|---|---|---|
| [WO-28](WO-28-steady-sidebar-and-files.md) | A steady sidebar when Settings opens from the menu bar; several files at once in Transcribe file | `StatusPopover.swift`, `AppDelegate.swift` (wiring), `SettingsWindow.swift` (`show` and search-field focus), `MenuPopover.swift` (Open Settings), `HistoryPage.swift` (drop/queue), `FileTranscriber.swift`, `UI/PopoverWindow.cs` (open settings), `UI/TrayIcon.cs`, `UI/TrayMenu.cs`, `UI/SettingsWindow.xaml.cs` (activation), `Pages/HistoryPage.cs` (drop/queue) |
| [WO-29](WO-29-calmer-models-page.md) | A calmer Models page: the same settings, fewer rows on screen | `SettingsPages.swift` (`ModelsPage` block ~1186–1811), `Pages/ModelsPage.cs`, Models entries of `SettingsIndex`, `DESIGN.md` Models bullet |
| [WO-30](WO-30-real-time-saved.md) | Time saved that counts the whole wait | `UsageLedger.{swift,cs}`, `Usage.{swift,cs}` (callers only), core tests, `testdata/usage-busy-cases.json`, `UsageStore.{swift,cs}`, the usage-record call in each `SessionController`, the General help text (`SettingsPages.swift` ~186, `GeneralPage.cs`) |
| [WO-31](WO-31-home-refresh.md) | Home that looks finished | `HomePage.swift`, `Pages/HomePage.cs`, `DESIGN.md` Home bullet |

### Shared files and merge rules (round 7)

- `i18n/strings.json`: append only; on conflict keep both sides, then `python3 i18n/check.py`.
- `SettingsPages.swift`: WO-29 owns the Models block, WO-30 the General help text; nobody else.
- `DESIGN.md`: one bullet per order.
- Merge order: WO-30, WO-29, WO-28, WO-31 (Home last, so its caption matches WO-30's rule).
- The capsule's look stays frozen; `AudioRecorder*` and `SessionController.swift` lines 150–900 untouched; PR #85
  untouched.

# Round 8 (2.14.1)

*Judge, 2026-12-13. From the owner's feedback on 2.14.0 (`../HANDOFF.md`): the sidebar still flickers when Settings
opens from the menu bar; Home says too much and its Spend card has a hole; every page still doesn't look good, and UI
quality is now the main push. Starting point: `main` at 2.14.0. Release target: 2.14.1 (the owner's ask).*

- **Flicker (done by the Judge, `8e87d70`):** the cause found this time is the sidebar's table being switched between
  highlight styles: `.none` (set by `SystemSelectionHidden`) draws an opaque near-black background, `.sourceList`
  (which SwiftUI puts back on each list update) draws none, and opening from the panel updates the list several times
  in a row. The table and its scroll views now never draw a background, and each reset is logged.
- **Phase A (parallel):** [WO-32](WO-32-one-look-general-shortcut.md) builds the shared look (row icons on both apps,
  roomier rows, cards with an edge, section rhythm, a content column, less text) and applies it to General and
  Shortcut; [WO-33](WO-33-home-says-less.md) makes Home say less and fill its space.
- **Phase B (after WO-32 merges):** the other pages take WO-32's look: Vocabulary & Style and Apps; Providers and
  Models; History if time allows.
- Rules as before: Windows and macOS together; no feature or setting removed; search and landing find every row; HUD
  frozen; `AudioRecorder*` and `SessionController.swift` 150–900 untouched.

# Round 14 orders (from 3.3.0)

*Judge 14a, 2026-12-20: [round-14.md](round-14.md), WO-67…WO-77, from `../reviews/round-14a-judge.md`.*

# Round 15 orders (from 3.7.0)

*Judge 14c, 2026-12-20: [round-15.md](round-15.md), WO-80…WO-88, from `../reviews/round-14c-judge.md`.*

# Round 16 orders (from 3.9.0)

*Judge 15a, 2026-12-20: [round-16.md](round-16.md), WO-89…WO-94, from `../reviews/round-15a-judge.md`.*

# Round 17 orders (from 3.13.2)

*Judge 15b, 2026-12-22: [round-17.md](round-17.md), WO-95…WO-102 in four batches (one CI run each: A 3.13.3, B 3.14.0,
C 3.15.0, D eval), from `../reviews/round-15b-judge.md`.*

# Round 18 orders (from 3.15.0)

*Judge 16a, 2026-12-22: [round-18.md](round-18.md), WO-103…WO-109 in two batches (one CI run each: A 3.15.1 patch, B
3.16.0 minor; WO-102's eval still open), from `../reviews/round-16a-judge.md`.*
