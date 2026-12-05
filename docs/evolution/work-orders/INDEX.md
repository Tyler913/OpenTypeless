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
