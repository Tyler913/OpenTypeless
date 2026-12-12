# Scorecard: OpenTypeless 2.7.1 (baseline, round 0)

*Judge, 2026-12-02. Commit `bbad915` (`main` @ `a5a3a58` plus the evolution notes). Snapshots: the CI renders of
`main` in `scratchpad/baseline/{mac,win}/<lang>-<theme>/` (paths below are relative to that folder).*

**Scale.** 1–10, half points allowed, scored strictly: **5** means on par with the average competitor, **8** better
than all but the best, **10** the best on the market. "Competitors" means the set in `research/competitors.md`: Wispr
Flow, Typeless, Superwhisper, Aqua Voice, Willow, Monologue, Spokenly, VoiceInk, Handy, OpenWhispr, OpenLess and
FluidVoice, plus the free OS dictation built into macOS 27, Windows 11 and Gemini for Mac.

**What I verified myself, not taken from the scouts:**
- `dotnet test windows/tests/TypelessCore.Tests`: 523 passed, 6 skipped (the performance budgets), 0 failed.
- `python3 i18n/check.py`: 669 strings, 0 problems.
- I looked at about 30 snapshots on both platforms (en/zh/de, light/dark).
- I read both SessionControllers at the bug sites, both DesignSystems, HUD.swift and HudWindow.cs in full, Home on
  both platforms, MenuPopover, the onboarding (outline and provider step), both UISnapshots, `run_snapshots.py` and
  `check_snapshots.py`, HedgedPolish, the updater checks, UpdateInstaller and `LastDictation`.
- I counted font sizes with grep: macOS has **161** `.system(size:)` calls in **40** distinct size/weight
  combinations; Windows has **75** explicit sizes in **19** values, including 9.5, 10 and 10.5 px.

---

## Overall

| Group | Dimension | Weight | Score |
|---|---|---:|---:|
| Core dictation | A1 Reliability on long dictation | 10 | **8.5** |
| | A2 Transcription accuracy (names, jargon, languages) | 6 | **6.0** |
| Latency | B1 Release-to-text latency | 7 | **7.0** |
| Clean-up | C1 Clean-up quality | 7 | **7.0** |
| Features | D1 Feature breadth | 7 | **6.5** |
| Visual design | E1 Visual identity & design system | 3 | **3.0** |
| | E2 Home | 2.5 | **4.5** |
| | E3 Settings pages | 2 | **5.5** |
| | E4 HUD / capsule | 2.5 | **4.0** |
| | E5 Menu-bar panel / tray flyout | 1.5 | **4.5** |
| | E6 Onboarding (visual) | 1.5 | **5.0** |
| | E7 History & Scratchpad | 1 | **5.5** |
| IA & a11y | F1 Information architecture & copy | 4 | **6.5** |
| | F2 Accessibility | 4 | **3.5** |
| First run & trust | G1 First-run friction | 5 | **4.5** |
| | G2 Distribution, install & trust (signing, notarization, OS support) | 6 | **3.0** |
| Privacy & security | H1 Privacy | 5 | **8.0** |
| | H2 Security | 4 | **5.0** |
| Engineering | I1 Architecture & maintainability | 4 | **6.5** |
| | I2 Test coverage | 3 | **7.0** |
| | I3 Cross-platform parity | 3 | **7.0** |
| Docs & reach | J1 Docs | 2 | **7.0** |
| | J2 Localization | 2 | **7.5** |
| | J3 Observability & diagnostics | 3 | **4.5** |
| | K1 Community & discoverability | 4 | **1.5** |
| | **Weighted overall** | **100** | **5.8** |

**Why these weights.** The product's promise is "hold a key, talk, get clean text, even for minutes", so the pipeline
dimensions (A–D) carry 37 %. What a user sees and touches (visual design E, IA, a11y) carries 25 %: the owner's main
complaint, and the capsule is seen dozens of times a day. Whether someone can install it and trust it (G, H) carries
20 %. Engineering health (I) carries 10 %. Docs, languages, diagnostics and reach (J, K) carry 13 %. The overall
score is Σ weight × score / 100 = 582.5 / 100 = **5.8**.

**Five lowest:**
1. K1 Community & discoverability: 1.5.
2. E1 Visual identity: 3.0.
3. G2 Distribution & trust: 3.0.
4. F2 Accessibility: 3.5.
5. E4 HUD: 4.0.

The next tier (4.5) is Home, the menu-bar panel, first-run friction and observability.

**One-line verdict.** The engine is among the best in the market: long dictation, hedging, offline fallback, cost
transparency, BYOK breadth and native apps on both OSes. Everything wrapped around it is at or below average:

- the look has no identity;
- the capsule is generic;
- it is unsigned and needs macOS 26;
- screen readers get nothing;
- nobody knows it exists.

---

## A. Core dictation quality & reliability

### A1 Reliability on long dictation: **8.5**
- **vs. competitors.** Better than everyone except possibly OpenLess (1 h recordings, queueing). Others cap sessions:
  Wispr at 20 min on desktop and 5 min on Android, Typeless at a reported 6–9 min. Wispr's 2026 changelog is full of
  outage and recovery work. No competitor documents per-chunk retries, a hedged backup STT route, a speculative tail
  and every recording saved for retry all together.
- **My judgement.** An excellent version would:
  - never lose a dictation, even when the app crashes;
  - never get stuck;
  - never paste the wrong thing.

  Three confirmed bugs stand in the way. Paste last dictation can paste a whole transcribed file (B1). Esc loses the
  cost of requests already made (B3). A fault in a fire-and-forget task can leave Windows stuck in "processing" until
  a restart (B4). There is no watchdog and no crash marker. Fixing B1–B4 makes this a 9.
- **Evidence.**
  - Pipeline design: `docs/DESIGN.md` §Pipeline, §Transcription, §Backup speech-to-text, §On-device when offline.
  - Hedging: `HedgedPolish.swift:40-170`.
  - Bugs: `Shortcuts.cs:117-151` (no file flag), `SessionController.cs:1841-1856` (uses `FinalText`),
    `SessionController.cs:1974-2004` (`Cancel` never calls `Account`), `SessionController.cs:898` (`_ = Run()` with
    no handler).
  - CI dictates a minute of speech against a fault-injecting fake provider: `scripts/ci/run_dictation.py`.

### A2 Transcription accuracy (names, jargon, languages): **6.0**
- **vs. competitors.** Accuracy is whatever the user's BYOK model gives, plus good craft on top:
  - vocabulary hints per provider, measured (`DESIGN.md` §Transcription "Vocabulary hints");
  - learned corrections;
  - CJK joining and pinyin sound keys.

  Wispr (Canto-2), Aqua (Avalon 1.5) and Superwhisper (S1) train their own models on names and jargon. Aqua, Wispr and
  Superwhisper use screen or window context; OpenTypeless reads only the text around the cursor, and that is off by
  default. On-device it uses SpeechAnalyzer or SenseVoice, which is fine, but Parakeet and Whisper-turbo are more
  accurate.
- **My judgement.** An excellent version would:
  - race local against cloud;
  - use opt-in window text (AX) and OCR context with a visible "context captured" light;
  - publish an open, reproducible accuracy benchmark.

  None of this is round-1 work.
- **Evidence.** `DESIGN.md:48` (vocabulary hints, measured 2/5 → 5/5); `research/competitors.md` §4 gaps 3, 4 and 6.

## B. Latency

### B1 Release-to-text latency: **7.0**
- **vs. competitors.** The engineering is top tier:
  - connections warmed on key-down;
  - a speculative tail sent at the first 0.3 s pause;
  - clean-up started ahead of time;
  - a hedged clean-up after 0.55 s.

  No competitor documents as much. But nothing is *published*. Aqua claims a median of 365 ms from release to text,
  and Willow 200 ms. Users judge latency partly from real-time words on screen, and Aqua, Superwhisper, Spokenly and
  VoiceInk stream words live. Live preview here is beta and uses a local recogniser. Small fixed costs remain on the
  critical path: a 60 ms pre-paste pause (`TextInserter.swift:72`) and a 100 ms release tail.
- **My judgement.** A 9 would:
  - publish p50/p90 release-to-text from the timings already logged in `session.json`;
  - cut the fixed sleeps by measurement;
  - offer a streaming provider for real-time text.
- **Evidence.** `DESIGN.md` §Latency after release; `TextInserter.swift:72`; `SessionController.swift:836-840`.

## C. Clean-up quality

### C1 Clean-up quality: **7.0**
- **vs. competitors.**
  - A minimal-edit prompt, tuned on dev and held-out sets in nine languages (`eval/`).
  - Four strengths, like Wispr's Auto Cleanup levels.
  - Layout chosen by app (chat, email, prompt).
  - Guards against answers, summaries and translations.
  - Long dictations split into parts that see their neighbours.

  This is as careful as any competitor's, but the result depends on the user's chosen model, and Wispr and Typeless
  tune their own end to end. Wispr's critics' top complaint is over-aggressive clean-up. **Nobody shows the user what
  clean-up changed**, and that is an opening (WO-08).
- **My judgement.** An excellent version would:
  - show the edits (fillers struck through, rewrites marked) so users can trust them;
  - learn from the user's undo of an edit;
  - offer a zero-setup on-device clean-up (Apple Foundation Models on macOS 26).
- **Evidence.** `DESIGN.md:58-65`; `testdata/polish-guard-cases.json`; `eval/polish-holdout.json`.

## D. Features

### D1 Feature breadth: **6.5**
- **vs. competitors.** On the desktop it is broader than most:
  - translation chord, voice-edit of a selection, snippets, Scratchpad, per-app profiles;
  - file transcription, history with audio, stats with BYOK spend (unique);
  - learned vocabulary and style;
  - on-device STT.

  Missing, where competitors now compete:
  - mobile (all four funded players);
  - meeting notes (Wispr, Superwhisper, Aqua, OpenWhispr);
  - "help me write" / ask (Typeless, Willow, OpenWhispr);
  - deeplinks, CLI and MCP (Superwhisper, Spokenly, Aqua);
  - sync;
  - real-time streaming;
  - import from other apps.
- **My judgement.** The best next additions here are cheap and match the trust story:
  - a clean-up diff (WO-08);
  - a "what left my machine" receipt;
  - a no-input-sound warning;
  - `opentypeless://` deeplinks.

  Mobile and meetings are owner-level scope decisions.
- **Evidence.** `README.md` §Features; feature matrix in `research/competitors.md` §2.

## E. Visual design

The CI pictures don't tell the whole truth (see "Snapshot fidelity" below). I scored what a user sees, and corrected
for artefacts where I could tell them apart.

### E1 Visual identity & design system: **3.0**
- **vs. competitors.** Wispr (Figtree plus a serif, warm neutrals, green CTAs), Superwhisper (an early macOS 26
  refresh), Raycast and Things all have one owned colour and a confident type ramp. OpenTypeless has neither:
  - No type scale: 40 size/weight combinations on macOS, 19 sizes on Windows, half-point steps, text under Fluent's
    12 px minimum.
  - No colour roles. The brand amber and crimson appear only in the 28 pt logo tile. Everything else is system blue
    or orange.
  - The Windows onboarding still uses the retired violet-to-blue gradient (`DesignSystem.cs` `Palette.BrandStart`).
  - Six redesigns in two months each changed decoration, not tokens.
- **My judgement.** An excellent version has:
  - one token file per platform with identical values (colour roles, six text styles, spacing, radii, motion);
  - a lint that forbids raw sizes;
  - a test that keeps the two platforms' token values equal;
  - colour used for *state only*, but with the brand's two colours owning the voice and caret states.

  That is WO-03.
- **Evidence.**
  - grep counts above;
  - `DesignSystem.swift:6-26` (Theme has 3 tokens);
  - `DesignSystem.cs:43-51` (old violet);
  - `HUD.swift:406-408` (accent-tinted glass);
  - `HomePage.swift:578-587` (heatmap in accent blue);
  - snapshots `mac/en-dark/settings-en-home.png` (blue heatmap, orange pill) and `win/en-light/onboarding-en-1.png`
    (violet wash and dots).

### E2 Home: **4.5**
- **vs. competitors.** In use (`*/en-dark/settings-en-home.png`) it is decent and on par with VoiceInk's dashboard:
  the hero "Time saved", three stats, heatmap, spend and recent. Its problems:
  - The hierarchy is flat (11.5/12/13 pt captions).
  - The heatmap leaves about 30 % of its card empty.
  - Money shows three decimals ("$0.175").
  - The warning appears twice: a banner plus the orange sidebar pill.

  The first run (`*/en-light/settings-en-home.png`) is weak: three tip rows, then about 55 % of the window empty.
  Superwhisper 3.5 and the Wispr Hub do the same job with more confidence.
- **My judgement.** An excellent first run gives the user something to do: a focused "try it" box. An excellent Home
  in use has real typographic contrast and a single signature accent.
- **Evidence.**
  - `HomePage.swift:32-45` (the first-run branch);
  - `HomePage.swift:482-485` (fixed 11 pt cells);
  - `Usage.swift:237-242` (`money`: three decimals under $1);
  - `SettingsWindow.swift:129` (the sidebar pill).

### E3 Settings pages: **5.5**
- **vs. competitors.** On Windows they follow Windows 11 Settings closely (`win/en-dark/settings-en-general.png`) and
  are the most polished screens in the app, at about 6.5. On macOS they are a system grouped Form with a 20 pt title
  and nothing of their own (`mac/en-dark/settings-en-general.png`), at about 5. Further problems:
  - The Windows Shortcut presets are three equal buttons with a saturated blue slab for the selected one
    (`win/en-light/settings-en-shortcut.png`).
  - Vocabulary is a bare text area (`mac/zh-dark/settings-zh-style.png`).
  - Providers is one card on an empty page.
- **My judgement.** Native forms are right. They need the token title, a little more air, vocabulary as chips and
  segmented presets. Round 1 only gets the tokens (WO-03); the page-by-page pass is round 2.
- **Evidence.** The snapshots named above; `SettingsWindow.swift:154-164` (`PageScaffold` title 20 pt bold,
  `.padding(.top, 10)`).

### E4 HUD / capsule: **4.0**
- **vs. competitors.** The capsule is the product's face and is seen dozens of times a day. Wispr's dark pill is
  recognisable from across the room; Superwhisper spends its design effort on the recorder. Ours:
  - is generic Liquid Glass tinted with the system accent;
  - has a ↑ in a 30 % accent circle that comes out washed-out purple over colourful content;
  - has a glow in cyan, teal and yellow-green, colours unrelated to the logo;
  - changes look with the theme and with whatever is behind it.

  The light-mode ✕ is drawn as `textBackgroundColor` on `Color.primary` (`HUD.swift:537-539`), and the light snapshot
  shows a **blank white disc**. Whatever the cause in CI, pairing two independent semantic colours is fragile, so I
  treat it as real. The Windows capsule has never been seen in CI: the snapshot shows only the glyphs
  (`win/en-dark/hud-recording.png` is 144×26 px).
- **My judgement.** An excellent capsule:
  - is a fixed dark object that is the same in light and dark mode;
  - is amber while you speak and crimson where text lands;
  - has a 3:1-or-better contrast for every glyph;
  - respects Reduce Motion;
  - announces its state to VoiceOver and Narrator;
  - looks the same on both OSes.

  That is WO-04.
- **Evidence.** `HUD.swift:403-457` (glass), `529-577` (✕ and ↑), `628-656` (glow colours); `HudWindow.cs:384-431`;
  `UISnapshots.cs:110` (captures only the content); snapshots `mac/en-light/hud-recording.png`,
  `mac/en-dark/hud-working.png`, `win/en-dark/hud-recording.png`.

### E5 Menu-bar panel / tray flyout: **4.5**
- **vs. competitors.** It is functional, on par with VoiceInk and Handy and below Superwhisper's. Its problems:
  - Setup warnings appear twice (orange header pill plus orange banner).
  - The status module is a blue gradient circle, the only gradient in the app.
  - Filled and outline symbols are mixed (`gearshape.fill`, `clock.fill`, `square.and.pencil`, `power`).
  - The Windows band mixes labelled and icon-only buttons.
- **My judgement.** It should have one warning, a brand status mark (bars in ink, amber while recording, crimson ring
  while processing), outline symbols and a consistent band. That is WO-06.
- **Evidence.** `MenuPopover.swift:37-84`, `166-178`; `PopoverWindow.cs:211-296`, `470-560`; snapshots
  `mac/en-dark/popover-en.png`, `win/en-dark/popover-en.png`.

### E6 Onboarding (visual): **5.0**
- **vs. competitors.** Step 1 is the best screen in the app. Wispr's onboarding is better: a practice sandbox and a
  before/after demo.
  - The macOS wash is system blue; the Windows wash and dots are the old violet.
  - Provider tiles are grey slabs, and the selected one is a saturated slab on Windows.
  - On-device is a tile on Windows but a separate button on macOS: parity drift.
  - The finale is a generic green check.
- **My judgement.** It needs a brand wash, ink dots, ring selection, On-device as a tile on both platforms, a "try it"
  box as the hero of step 3, and the animated mark as the finale. That is WO-07.
- **Evidence.** `Onboarding.swift:150-155`, `203-215`, `318-404`, `577-590`; `OnboardingWindow.cs:150-160`, `230`,
  `729-750`; snapshots `*/onboarding-en-{1..4}.png`.

### E7 History & Scratchpad: **5.5**
- **vs. competitors.** History's two panes are good, close to Superwhisper's cards with replay. Its problems:
  - The storage chip ("25 KB") is first in the toolbar.
  - Selection is system blue.
  - The detail title is weak.
  - Windows' "Raw transcript" is a heavy Expander.

  On Windows the Scratchpad is clean but runs body-size text at full width. The macOS Scratchpad cannot be judged: its
  snapshot is broken.
- **My judgement.** History should read like content: reading-size text, the date as a caption, and *what clean-up
  changed* shown (WO-08). The toolbar and selection pass is round 2.
- **Evidence.** `mac/en-dark/settings-en-history.png`, `win/en-dark/settings-en-history.png`,
  `win/en-light/scratchpad-en.png`, `mac/en-dark/scratchpad-en.png` (broken).

## F. Information architecture, copy & accessibility

### F1 Information architecture & copy: **6.5**
- **vs. competitors.** Better than most:
  - Copy is short, plain and translated.
  - The sidebar has three sensible groups.
  - The "less on the page plus **?**" discipline is consistent (`DESIGN.md` §UI).
  - Home opens on how to dictate.

  Against it:
  - warnings are repeated two or three times on one screen;
  - "Click to copy" and a copy glyph sit on every popover row;
  - storage leads the History toolbar;
  - some 9.5–10.5 pt text.
- **My judgement.** An excellent version says each thing once, in the place where it can be acted on.
- **Evidence.** `mac/en-dark/popover-en.png` (pill plus banner), `mac/en-light/settings-en-home.png` (banner plus
  sidebar pill).

### F2 Accessibility: **3.5**
- **vs. competitors.** Most competitors are mediocre here too, but native apps get a lot for free and this one only
  partly uses it. What is missing (verified by grep):
  - No VoiceOver or Narrator announcements: `NSAccessibility.post(...announcementRequested)` and
    `RaiseNotificationEvent` appear nowhere. A screen-reader user never hears "Recording", "No speech detected" or an
    error from the non-activating capsule.
  - No `accessibilityIdentifier` or `AutomationId` at all.
  - No Reduce Motion handling: `accessibilityDisplayShouldReduceMotion` and `UISettings.AnimationsEnabled` appear
    nowhere, yet the glow blooms and the springs run on every recording.
  - Text at 9–10.5 pt.
  - The light-mode ✕ contrast bug.

  What exists: 36 accessibility labels and names, labelled switches, and `?` tips that keyboard users can reach.
- **My judgement.** Announcements, Reduce Motion, a 11 pt / 12 px minimum and 4.5:1 text contrast are the floor. WO-03
  and WO-04 cover the first three.
- **Evidence.** The greps above; `HUD.swift:530-545`; `HudWindow.cs:448`.

## G. First run, distribution & trust

### G1 First-run friction: **4.5**
- **vs. competitors.** Wispr and Typeless take a sign-in and a microphone permission. Handy takes a model download. Here
  the user must:
  1. install an unsigned build (G2);
  2. get an API key, or choose on-device;
  3. grant Microphone and Accessibility;
  4. change the 🌐 key setting on macOS.

  The onboarding is good (try-it step, on-device with no key). The first-run Home is empty, and on Windows the first
  on-device dictation fails until the model has downloaded (drift row 7 in `code-audit.md`).
- **My judgement.** It should reach a working dictation in under 60 s with zero downloads: on-device STT plus
  on-device clean-up, a try-it box on Home, signed builds.
- **Evidence.** `README.md` §Install and §Get started; `OnboardingWindow.cs:589-660`; `SessionController.cs:585-593`.

### G2 Distribution, install & trust: **3.0**
- **vs. competitors.** Every commercial app is signed and notarized.
  - macOS: not notarized, so the user runs `xattr -dr com.apple.quarantine`.
  - Windows: not Authenticode-signed, so SmartScreen shows "Run anyway".
  - The macOS minimum is **26.0** (`Package.swift:19`). Superwhisper supports 14+, VoiceInk and FluidVoice 15+.

  On the plus side:
  - Homebrew tap and WinGet;
  - a per-user installer with no admin rights;
  - in-app updates with a pinned certificate on macOS.

  Windows updates are verified only against a SHA-256 from the same GitHub origin, with no signature
  (`Updater.cs:239-249`).
- **My judgement.** It should be notarized, Authenticode- or Trusted-Signing-signed, run on macOS 14+, and have
  updates signed with an offline Ed25519 key. All of this needs the owner's paid accounts and secrets, so it is out of
  scope for the agents (see the recommendations below).
- **Evidence.** `README.md:63-85`; `Package.swift:19`; `UpdateInstaller.cs`; `Updater.swift:300-330`.

## H. Privacy & security

### H1 Privacy: **8.0**
- **vs. competitors.**
  - No telemetry.
  - No account.
  - No screenshots.
  - Cursor context is off by default and password fields are never read.
  - Audio retention is chosen by the user.
  - The on-device route is offline.

  This beats Aqua (Privacy Mode off by default), FluidVoice (analytics on by default), and Wispr and Typeless (their
  context incidents). It is behind fully local apps such as Handy and Spokenly's "Local Only Mode", which blocks its
  own network.
- **My judgement.** A 9.5 would add a per-dictation "what left my machine" receipt (hosts, bytes, context
  yes/no, model) and a one-switch local-only mode.
- **Evidence.** `README.md` §Privacy; `DESIGN.md` §Text around the cursor; `SessionController.swift:187` (learned
  word pairs logged `privacy: .public`, a minor finding, S4).

### H2 Security: **5.0**
- **vs. competitors.** About average.
  - Strengths: Windows keys in Credential Manager (DPAPI); context and selection fenced against prompt injection; the
    macOS updater pins the designated requirement.
  - Weaknesses: macOS keys in a plaintext 0600 file (`Settings.swift:630-699`); the unsigned Windows update path (S1);
    unsigned binaries.
- **My judgement.** Keychain on macOS (now possible: the release certificate is stable), minisign-signed updates on
  both platforms, signed builds.
- **Evidence.** `Settings.swift:630-702`; `Updater.cs:19-20, 238-249`.

## I. Engineering

### I1 Architecture & maintainability: **6.5**
- **vs. competitors.** It is better than most open-source peers: a pure `TypelessCore` ported line by line, 20 shared
  JSON fixtures, prompts byte-identical and checked by SHA-256. But the post-recording orchestration is about 1,000
  duplicated, untested lines per platform, in `SessionController.swift` (1,918 lines) and `SessionController.cs`
  (2,116 lines). That is where every confirmed bug lives. There are also more god objects: `AppSettings.cs` (1,260
  lines), `SettingsPages.swift` (2,038 lines).
- **My judgement.** Move the run (`DictationRun` / `DictationOutcome`) into the core with a fixture. That is round 2+
  (code-audit W7).
- **Evidence.** Line counts above; `code-audit.md` A1/A2.

### I2 Test coverage: **7.0**
- **vs. competitors.** Strong for this category:
  - 523 xUnit tests on Linux and about 490 swift-testing tests;
  - core coverage of 87–90 %;
  - a locale matrix;
  - a fault-injecting end-to-end dictation in CI;
  - a snapshot smoke test.

  Gaps:
  - no tests for the controllers, History, settings migrations or the updater install path;
  - the snapshots don't show the truth (macOS draws off-screen, the Windows HUD lacks the capsule, the macOS
    Scratchpad is broken);
  - no visual baselines.
- **My judgement.** An 8.5 would add processing-cases fixtures (W7), last-dictation, pruning and api-error fixtures,
  and truthful snapshots (WO-01).
- **Evidence.** The test run; `docs/DEVELOPMENT.md` §Continuous integration; `check_snapshots.py` (it checks that an
  image exists, nothing more).

### I3 Cross-platform parity: **7.0**
- **vs. competitors.** Only Superwhisper and Wispr ship on both desktops, and Wispr's Windows build is Electron with
  complaints. Here both apps are native and the cores agree constant for constant. Drift lives in the app layer:
  - focus probes run off-thread on Windows and on the main thread on macOS;
  - credentials;
  - update verification;
  - the onboarding's On-device tile versus button;
  - "Add provider" placement;
  - the HUD's Windows appearance, which CI has never seen.
- **My judgement.** Token-value parity tests (WO-03) and shared fixtures for the remaining core logic.
- **Evidence.** `code-audit.md` §3 (15-row drift table, spot-checked rows 1, 9, 10).

## J. Docs, languages, diagnostics; K. Reach

### J1 Docs: **7.0**
- **vs. competitors.** `DESIGN.md` is exceptional: it explains nearly every constant with a measurement.
  `DEVELOPMENT.md` and `WINDOWS-PORT.md` are complete, and the README is in nine languages. Against it:
  - the README screenshots are stale (2026-11-07, before the 11-10 and 11-11 redesigns);
  - `TESTING-AUDIT` exists only in Chinese;
  - DESIGN has small drift (A3: the losing hedge "isn't counted", but it is counted).
- **My judgement.** Screenshots generated by CI, a short user guide or FAQ, and a published latency and accuracy page.
- **Evidence.** `git log -- docs/images` (last change 2026-11-07); `DESIGN.md:252`.

### J2 Localization: **7.5**
- **vs. competitors.**
  - Nine UI languages, checked in CI.
  - Prompt examples in the spoken language.
  - Mixed-language craft.

  That beats Wispr and Willow (users report non-English being forced into English) and matches
  tover0314-w/opentypeless (10 UI languages). Typeless claims more than 100 *speech* languages, but that comes from
  the model, not the UI.
- **My judgement.** Right-to-left and Arabic, Hindi and Vietnamese UI languages would come later. Check that German's
  long words fit after each redesign (the snapshots already include de).
- **Evidence.** `i18n/check.py` (669 strings, 0 problems); `snapshots/*/de-*`.

### J3 Observability & diagnostics: **4.5**
- **vs. competitors.** Per-dictation timings in `session.json` (shown in History) are better than any competitor's.
  But:
  - Windows writes no log unless `OPENTYPELESS_DEBUG` is set;
  - a `DispatcherQueue` exception kills the process with no trace (`Program.cs:68-90`);
  - neither platform has a crash marker or a "Copy diagnostics" button;
  - macOS notes are `.debug` in the unified log.
- **My judgement.** A rotating `app.log` with no dictated text, a "quit unexpectedly" marker, and Copy diagnostics in
  About. Round 2.
- **Evidence.** `AppLog.cs:6-24`; `Program.cs:68-90`; `App.xaml.cs:38-53`.

### K1 Community & discoverability: **1.5**
- **vs. competitors.** **3 GitHub stars**, against Handy at 41.1k, Buzz at 23.2k, FluidVoice at 13.4k, OpenWhispr at
  12.5k, VoiceInk at 7.3k and even tover0314-w/opentypeless (a different project with the same name) at 716. There is
  no website, no demo video or GIF, and no Product Hunt or HN launch. The README shows old screenshots, and none of
  them shows text landing in an app.
- **My judgement.** This is the owner's job, not the agents', beyond giving the README a true and attractive set of
  pictures. See the recommendations below.
- **Evidence.** `research/competitors.md` §3 open-source table.

---

## Confirmed bugs: my own verification

| ID | Verdict | Where I checked | Note |
|---|---|---|---|
| B1 Paste last dictation picks a transcribed file | **Confirmed** | `windows/src/TypelessCore/Shortcuts.cs:126,143-151`; `macos/Sources/TypelessCore/Shortcuts.swift:112-147`; `SessionController.cs:1841-1856`; `SessionController.swift:1688-1704`; `Retry` has no `IsFile` guard (`.cs:1902-1923`, `.swift:1751-1770`) | The popover excludes files (`PopoverWindow.cs:396`, `MenuPopover.swift:207`); `LastDictation` doesn't. |
| B2 Paste last pastes `FinalText`, not `OutputText` | **Confirmed** | `.cs:1856`, `.swift:1705`; `History.cs:123` / `History.swift:128` define `OutputText = InsertedText ?? FinalText` | `hasText` is also computed from `FinalText`. |
| B3 Esc while processing never accounts | **Confirmed** | `Cancel` at `.cs:1974-2004` has no `Account`; `Process` returns on `!IsCurrent` before accounting (`.cs:929`); `_discardedPolishes.Clear()` at the next start (`.cs:631`) | Same shape in Swift. |
| B4 Windows session can stay in Processing | **Confirmed path** (not reproduced) | `_ = Run()` at `.cs:898`; `StopCapture()` and `PlaySound` run before `Process`'s try; the catch blocks call `Account` / `_history.Update` | An exception there faults an unobserved task, and `Reset()` never runs. |
| B5 macOS AX probes on the main thread | **Confirmed path** | `FocusProbe.swift:29-58`: synchronous, a 0.3 s timeout per call and about 16 calls; called from `pasteLast` at `SessionController.swift:1706` | Deferred to round 2 (risky Swift concurrency, can't be compiled here). |
| B6 EditWatcher polls AX on the main thread | Likely (spot-checked) | `EditWatcher.swift:146-148, 217-222` | Round 2. |
| B7 Updater leaves the user with no app | **Confirmed** | `UpdateInstaller.cs:27` (returns 1 with no relaunch), `39-43` (`Process.Start` on a target that may be gone, outside any try) | |
| B8 macOS History IDs are locale-dependent | **Confirmed** | `History.swift:207-209`: `DateFormatter` with no POSIX locale or Gregorian calendar | Windows uses `InvariantCulture` (`History.cs:281`). |
| B9 Windows Retry reads on the UI thread and catches only `IOException` | **Confirmed** | `SessionController.cs:1917-1922`, `1969` | macOS also reads the file synchronously on the main actor (`.swift:1764`), which is not a crash but is a stall. |
| U2 Blank ✕ in the light HUD | **Treated as real** | `HUD.swift:537-539` pairs `textBackgroundColor` with `Color.primary` | WO-04 removes the pairing by construction. |
| A3 DESIGN says the losing hedge isn't counted | **Confirmed** (docs) | `DESIGN.md:252` vs `HedgedPolish.swift:100-117` (it is counted) | |

## Snapshot fidelity (decided: fixing it is a prerequisite)

Without true pictures I can't accept UI work. What is untrue today:

1. **macOS draws off-screen.** Glass isn't drawn and the window is inactive (grey sidebar text and switches, grey
   prominent buttons). The glass keycaps vanish: "Hold ␣ and speak" in `mac/*/settings-*-home.png`,
   `onboarding-*-3.png` and `popover-*.png`.
2. **The macOS Scratchpad snapshot is broken:** a black-to-white gradient (`mac/*/scratchpad-en.png`), because
   `UISnapshots.swift:88` re-parents a split view's `contentView`.
3. **The Windows HUD snapshots capture only the content** (`UISnapshots.cs:110`): the Mica capsule isn't in the XAML
   tree. No backdrop, no capsule, no comparable size.
4. **The dark "in use" scenario has no API key**, so every in-use page also shows the setup warnings. No snapshot shows
   the app fully set up.

WO-01 fixes 2–4 and adds a best-effort `--live` macOS scenario for 1. WO-03 (solid keycaps) and WO-04 (a solid dark
capsule) make the remaining off-screen renders true by construction.

## Recommendations for the owner (out of scope for the agents)

1. **Notarize the macOS app** (Apple Developer Program, $99 a year): no more `xattr`, a Homebrew *cask* in the main
   tap, no "is damaged". The biggest single trust fix. G2 +2.
2. **Sign Windows builds** with Azure Trusted Signing (about $10 a month) or a code-signing certificate: no more
   SmartScreen, and WinGet moderation goes smoother. G2 +1.
3. **Signed updates.** Create a minisign / Ed25519 key kept offline or in a release-only secret. The agents can then
   implement verification on both platforms (code-audit W6). H2 +1.5.
4. **Support macOS 14 or 15.** It needs a product decision on Liquid Glass and SpeechAnalyzer fallbacks (WhisperKit or
   Parakeet, or cloud only). G2 +1, reach ×2.
5. **Launch.** A 30-second GIF of a two-minute ramble landing as clean text in Slack, a Show HN ("open-source,
   BYOK, native, built for long dictation"), a Product Hunt launch, and a comparison page against Wispr and Typeless
   on long dictation and cost. K1 is the lowest score, and the agents can't move it.
6. **Scope decisions:** mobile (an iOS keyboard on TypelessCore, or a LAN "phone as mic" stopgap), meeting notes, and
   on-device clean-up through Apple Foundation Models (no cost; it needs a product decision on Windows parity).

## Score history

| Round | Overall | Notes |
|---|---:|---|
| 0 (baseline) | 5.8 | This document. |
| 1 · WO-01 accepted | 5.8 | Truthful snapshots: no score moves; E1–E7 can now be judged (`reviews/WO-01-review.md`). WO-02 is in revision. |
| 1 · WO-02 accepted | 5.9 | Confirmed bugs fixed (rev 1, CI green at `3728125`): A1 8.5 → 9.0; 5.825 → 5.875 (`reviews/WO-02-review.md`). |
| 1 · WO-03 accepted | 6.0 | Ink & Ember tokens, snapshot checks pass: E1 3.0 → 5.0, E3 5.5 → 6.0, I3 7.0 → 7.5, F2 3.5 → 4.0; 5.875 → 5.98 (`reviews/WO-03-review.md`). |
| 1 · WO-04 accepted | 6.0 | Capsule defects, announcements, Reduce Motion, look kept (owner): E4 4.0 → 5.0, F2 4.0 → 4.75; 5.98 → 6.035 (`reviews/WO-04-review.md`, CI `a868013`). |
| 1 · WO-05 accepted | 6.1 | Home first run and hierarchy (rev `1b0d6b4`): E2 4.5 → 7.0, G1 4.5 → 5.0, F1 6.5 → 6.75, E1 5.0 → 5.5; 6.035 → 6.15 (`reviews/WO-05-review.md`). |
| 1 · WO-06 accepted | 6.2 | Menu-bar panel / tray flyout: E5 4.5 → 6.0, F1 6.75 → 7.0; 6.15 → 6.18 (`reviews/WO-06-review.md`). |
| 1 · WO-09 accepted | 6.2 | Key-window live captures, dark accent `#757579`, one sidebar surface: I2 7.0 → 7.5, E3 6.0 → 6.25; 6.18 → 6.20 (`reviews/WO-09-review.md`, CI `2a41118`). WO-07 awaits WO-10 (Windows de step 2). |
| 1 · WO-07 accepted | 6.3 | Onboarding brand pass and parity (O6 fixed by WO-10): E6 5.0 → 7.0, G1 5.0 → 5.5, I3 7.5 → 8.0, E1 5.5 → 6.0; 6.20 → 6.285 (`reviews/WO-07-review.md`). |
| 1 · WO-08 accepted | 6.4 | What clean-up changed (compile fix `770dda9`): C1 7.0 → 7.5, D1 6.5 → 7.0, E7 5.5 → 6.0, I2 7.5 → 8.0; 6.285 → 6.375 (`reviews/WO-08-review.md`). |
| 1 · WO-10 accepted | 6.4 | Tail fix: no score moves; keeps E4's look and closes WO-07 O6 (`reviews/WO-10-review.md`). |
| **Round 1 final** | **6.4** | **5.825 → 6.375** on PR CI `a8dac19` (2.8.0). The scores that moved: A1 9.0, C1 7.5, D1 7.0, E1 6.0, E2 7.0, E3 6.25, E4 5.0, E5 6.0, E6 7.0, E7 6.0, F1 7.0, F2 4.75, G1 5.5, I2 8.0, I3 8.0. |
| **Round 2 baseline** | **6.3** | 2.8.0 plus the heatmap fix `306b88c`, re-scored for window sizes ("Round 2 baseline" below): E2 7.0 → 6.5, E6 7.0 → 6.75, E7 6.0 → 5.75, I2 8.0 → 7.75; 6.375 → 6.349. 2.8.0 as released, without the fix: E2 6.0, 6.336. |
| 2 · WO-11 accepted | 6.4 | Responsive layout at the minimum, default and wide sizes on both platforms (revision `a8f151b`): E2 6.5 → 7.25, E7 5.75 → 6.25, E6 6.75 → 7.0, I2 7.75 → 8.25, E3 6.25 → 6.5, F2 4.75 → 5.0, J2 7.5 → 7.75; 6.349 → 6.411 (`reviews/WO-11-review.md`). |
| 2 · WO-12 accepted | 6.5 | Local `app.log`, unclean-exit marker, Copy diagnostics (fix `ab5269c`); privacy holds, so H1 stays 8.0: J3 4.5 → 6.5; 6.411 → 6.471 (`reviews/WO-12-review.md`). |
| 2 · WO-13 accepted | 6.5 | Settings pages: vocabulary chips, every settings page strict, numeric token parity, no system blue, Windows app icons: E3 6.5 → 7.25, E1 6.0 → 6.5; 6.471 → 6.501. Follow-up: processing is crimson, per DESIGN.md (`reviews/WO-13-review.md`). |
| 2 · WO-14 in part | 6.5 | The panel's recording and processing states in CI, History on tokens: E5 6.0 → 6.5, E7 6.25 → 6.5; 6.501 → 6.511. F2 5.0 → 5.75 is held for R1, the Windows onboarding tile row; on acceptance the overall goes to 6.541 (`reviews/WO-14-review.md`). |
| 2 · WO-14 accepted | 6.5 | Revision `f1791c4` (tile spacing from App.xaml, no header gap; macOS tiles one VoiceOver group): F2 5.0 → 5.75; 6.511 → 6.541. Follow-up: drop `Math.Floor` at `OnboardingWindow.cs:471` (`reviews/WO-14-review.md`). |
| 2 · WO-15 accepted | 6.6 | README pictures from CI on both platforms, byte-for-byte regenerable; FAQ: J1 7.0 → 7.5, K1 1.5 → 2.0; 6.541 → 6.571 (`reviews/WO-15-review.md`). |
| **Round 2 final** | **6.6** | **6.349 → 6.571** (Σ 634.875 → 657.125) at `840a796`; against round 1's 6.375, +0.196. See "Round 2 final" below. |
| **Round 3 baseline** | **6.5** | 2.9.0 (`a93c109`) re-scored by the pictures, not the tokens ("Round 3 baseline" below): E1 6.5 → 6.0, E2 7.25 → 7.0, E3 7.25 → 6.75, E6 7.0 → 6.5 (Windows provider row regression), E7 6.5 → 6.25, I3 8.0 → 7.75; 657.125 → 652.25 (6.52). |
| 3 · WO-16 accepted | 6.6 | Home with a 30-day trend and today, live Try-it mark, the in-use pages in light (`en-light-used`): E2 7.0 → 7.75, E1 6.0 → 6.25, I2 8.25 → 8.5; 652.25 → 655.625 (6.556) (`reviews/WO-16-review.md`). |
| 3 · WO-17 accepted | 6.6 | One soft sidebar selection on all 8 pages (dark white 16 %, measured 58), "Allowed" rows, monograms, no scroll tracks: E3 6.75 → 7.5, E1 6.25 → 6.5; 655.625 → 657.875 (6.579) (`reviews/WO-17-review.md`). |
| 3 · WO-18 in part | 6.6 | Windows tile row whole again, warm dark wash, Scratchpad on tokens: E6 6.5 → 7.25, I3 7.75 → 8.0; 657.875 → 659.75 (6.598). E7 6.25 → 7.0 is held for R1, the macOS empty History that inflates its height (22 captures at 1000–2664 pt); on acceptance the overall goes to 660.5 (6.605) (`reviews/WO-18-review.md`). |
| 3 · WO-18 accepted | 6.6 | Revision 1 (`d0288e8`, PR #84 at `444abbe`, CI 47618995207): the empty History no longer pushes its window open, macOS heights checked in CI, no gap between CJK characters: E7 6.25 → 7.0; 659.75 → 660.5 (6.605) (`reviews/WO-18-review.md`). |
| **Round 3 final** | **6.6** | **6.52 → 6.605** (Σ 652.25 → 660.5) at `444abbe` (version 2.10.0); against round 2's final 6.571, +0.034. See "Round 3, batch 1" below. |
| **Round 4 baseline** | **6.7** | 2.11.0 (`aed004b`, PR #86, landed outside the loop), judged from code and CI's automated checks (no round-4 picture seen; "Round 4 baseline" below): D1 7.0 → 7.5, A1 9.0 → 9.25, E5 6.5 → 6.75, E7 7.0 → 6.5 (History's action row with a recording), J1 7.5 → 7.25 (docs drift); 660.5 → 665.875 (6.659). |
| **Round 4 final** | **6.8** | Judged by CI 48875746168's pictures (PR #87, `ab2bac0`). WO-20 and WO-21 accepted; WO-19 sent back for a small visual revision (R1 Windows light monogram tile invisible, R2 macOS link rows, R3 capture the Expander header). Moved: A1 9.5, E1 6.75, E5 7.0, E7 7.0, F1 7.25, H2 5.25 (owner's link gate), I1 6.75, I2 8.75, I3 8.25, J1 7.5, J3 6.75; E3 held at 7.5 (7.75 on WO-19's revision); 665.875 → 675.75 (6.758). Release 2.12.0. See "Round 4 final" below. |
| **Round 5 final** | **6.8** | Judged by CI 48892889535's pictures (PR #88, `cf95c69`). WO-22, WO-23 and WO-24 accepted, with should-fix items for round 6. Moved: E1 7.0, E3 8.0, E5 7.5, E7 7.25, F1 7.75, F2 6.0, I1 7.0, I2 9.0, I3 8.5, J3 7.0; 676.25 → 684.75 (6.848). Release 2.13.0. See "Round 5 final" below. |

Expected after round 1, if every work order is accepted:

| Dimension | Before | After | Work order |
|---|---:|---:|---|
| A1 | 8.5 | 9.0 | WO-02 |
| C1 | 7.0 | 7.5 | WO-08 |
| D1 | 6.5 | 7.0 | WO-08 |
| E1 | 3.0 | 5.5 | WO-03, then WO-04–07 |
| E2 | 4.5 | 7.0 | WO-05 |
| E3 | 5.5 | 6.0 | WO-03 |
| E4 | 4.0 | 5.5 | WO-04 (rescoped by the owner: defects, announcements, Reduce Motion, snapshots; no restyle), PR #79 |
| E5 | 4.5 | 6.5 | WO-06 |
| E6 | 5.0 | 7.0 | WO-07 |
| E7 | 5.5 | 6.0 | WO-08 |
| F1 | 6.5 | 7.0 | WO-05, WO-06 |
| F2 | 3.5 | 5.0 | WO-04, WO-03 |
| G1 | 4.5 | 5.0 | WO-05, WO-07 |
| I2 | 7.0 | 7.5 | WO-01, WO-02, WO-08 |
| I3 | 7.0 | 7.5 | WO-03 |

That works out to about **6.4** overall. With E4 capped at 5.5 by the owner's decision below, it is about **6.36**,
which still rounds to 6.4. WO-09 adds I2 7.0 → 7.5, already counted in the I2 row above.

**Owner decision (round 1): the capsule keeps its look.** The owner likes the current capsule. The always-dark
"signature" restyle in E4's judgement above is withdrawn, and later rounds must not propose it again. E4 is judged on:
- defects (the blank light-mode ✕, and the Windows 11 square shadow fixed by PR #79 at `d448479`);
- contrast of its glyphs;
- Reduce Motion;
- VoiceOver and Narrator announcements;
- truthful snapshots.

---

# Round 2 baseline: 2.8.0 plus the heatmap fix

*Judge, 2026-12-05. Branch `claude/evolution-round-2` at `306b88c` (2.8.0, released 2026-12-05, plus the
orchestrator's fix for Home's activity grid). Snapshots: main's CI run `47380504111` (commit `0e4805a` = 2.8.0),
`snapshots-macos-arm64` and `snapshots-windows-x64`, all six scenarios through their contact sheets and the de/en Home,
History and Settings pages at full size. The fix's own CI (`47500198317` macOS, `47500200076` Windows) was still running
when I scored, so the fix is judged from the code.*

## What changed my view: the window was never part of the test

The owner narrowed the Settings window and Home's activity grid kept its old number of weeks: it ran into the Spend
card and the newest weeks were cut off. The mechanism (read in `git show 306b88c`): on macOS the grid's frame had no
`minWidth: 0`, so the width it measured for itself (`HomePage.swift:687`, `onGeometryChange`) never fell below what it
had already drawn; on Windows a `Grid` column arranges a child at its desired width when that is wider than the column,
so `ActualWidth` never shrank (`HomePage.cs:705-718`). The fix is right on both platforms and adds a "lay out at 1500,
then shrink to 960" pass for the macOS Home snapshot (`UISnapshots.swift:66-69`).

**Round 1 over-scored E2.** I accepted WO-05 on pictures taken at one size (960 × 660) and wrote "the last heatmap
column within 16 of the card's inner right edge" as a check without asking what happens when the window changes. The
signature element of the page broke on the most ordinary thing a user does with a window. At 2.8.0 as released E2 is
**6.0**, not 7.0. With the fix, and nothing else seen yet, it is **6.5**.

I then read every page for the same class of fault (self-measuring views, fixed widths, unbounded line lengths, windows
sized without the screen). The full list, R1–R14, is in `work-orders/WO-11-responsive-layout.md`. In short:
- **Fixed both ways, confirmed by the code:** History's list is 270 at every size and its text has no line-length
  limit (`HistoryPage.swift:52, 425-428`; `HistoryPage.cs:107`); the Scratchpad's text runs the full window width.
- **Windows only, confirmed by the code:** Home's headline is a horizontal `StackPanel` that can't shrink
  (`HomePage.cs:196-205`; macOS scales it, `HomePage.swift:158-161`); row titles sit in an `Auto` column, so they are
  hard-clipped rather than wrapped (`DesignSystem.cs:622-634`); the Settings, Onboarding and Scratchpad windows are
  sized without the work area and `Center()` can put the title bar above the screen (`SettingsWindow.xaml.cs:41-42,
  240-245`; `OnboardingWindow.cs:133`); only one onboarding step can scroll in a fixed, non-resizable window
  (`OnboardingWindow.cs:229`), so Windows text scaling or a small laptop screen clips the others.
- **Never rendered:** the minimum window (860 × 540, which leaves Home 576 pt of content on macOS and about 556 px on
  Windows), any wide window, and French, which is as long as German and the longest translation for as many strings
  (193 each in `i18n/strings.json`; ru 106).
- **Fine:** settings forms and Home are capped and centred when wide (`Theme.formWidth` 720 / `FormWidth` 784;
  `dashboardWidth` 900 / 1012); both popovers clamp their height to the screen (`StatusPopover.swift:79-80`,
  `PopoverWindow.cs:152-153`).

## Scores that move (all others stay at their round-1 final value)

| Dimension | Weight | Round 1 final | Round 2 baseline | Why |
|---|---:|---:|---:|---|
| E2 Home | 2.5 | 7.0 | **6.5** | Over-scored: the grid overflowed on narrowing (6.0 at 2.8.0). The fix is right (`HomePage.swift:679-681`, `HomePage.cs:714-718`), so 6.5, but the Windows headline still can't shrink (`HomePage.cs:196-205`) and nothing has been seen at the minimum or wide. |
| E6 Onboarding | 1.5 | 7.0 | **6.75** | Windows: a fixed 640 × 620 window, not resizable and not clamped to the work area (`OnboardingWindow.cs:127-134`), with three of four steps unable to scroll (`:229`). On 1366 × 768 at 125 % or with Windows text size above 100 %, the steps clip and the footer can fall under the taskbar. German step 2 still scrolls (WO-07 note). |
| E7 History & Scratchpad | 1 | 6.0 | **5.75** | History's text has no reading width and its list no proportion (`HistoryPage.swift:52, 425-428`; `HistoryPage.cs:107`): on a wide window a dictation reads as 1,000+ pt lines. The Scratchpad's full-width text was priced in at round 0; History's wasn't. |
| I2 Test coverage | 3 | 8.0 | **7.75** | The snapshot suite rendered one size only (`UISnapshots.swift:66` before `306b88c`; `UISnapshots.cs:52-58` never resizes), so a layout fault the owner found in minutes escaped every round-1 check. `306b88c` covers macOS Home only. |

**Considered and kept:**
- **E3 6.25:** settings forms are capped and centred on both platforms and the minimum leaves them 640 pt / 556 px. The
  Windows `TitleLine` clipping and fixed field widths are real, but not yet seen to bite in en/zh/de at the minimum.
  WO-11 will show it either way.
- **E5 6.0:** the panels clamp to the screen.
- **I3 8.0:** the headline-scaling drift is small next to the parity the cores keep.
- **J1 7.0:** the README pictures are now three redesigns stale, but staleness was already priced in at round 0.
- **J2 7.5:** fr and ru are never rendered; WO-11 adds fr.
- **G2 3.0:** 2.8.0 is still unsigned and un-notarised; the WinGet publish of 2.8.0 failed on the owner's token scope.
- **H2 5.0, J3 4.5, K1 1.5 (3 stars):** unchanged.

## Overall

Σ weight × score = 637.5 − 1.25 (E2) − 0.375 (E6) − 0.25 (E7) − 0.75 (I2) = **634.875**, so **6.35, which rounds to
6.3**. 2.8.0 as released (E2 6.0) is 633.625, **6.34**. Round 1 ended at 6.375 (6.4): the drop is the honest price of
judging the windows at one size.

## Lowest five now

K1 1.5, G2 3.0, J3 4.5, F2 4.75, E4 5.0 (the capsule's look is frozen; its remaining points are announcements and
contrast, already done). J3 and F2 are the two the agents can still move; both are ordered for round 2.

## Round 2 plan (detail in `work-orders/INDEX.md`)

| WO | Batch | Expected moves |
|---|---|---|
| WO-11 Every page at every window size (Part M macOS, Part W Windows) | 1 | E2 6.5 → 7.25, E7 5.75 → 6.25, E6 6.75 → 7.0, I2 7.75 → 8.25, E3 6.25 → 6.5, F2 4.75 → 5.0, J2 7.5 → 7.75 |
| WO-12 Local log, unclean-exit marker, Copy diagnostics | 1 | J3 4.5 → 6.5 |
| WO-13 Settings pages pass | 2 | E3 6.5 → 7.25, E1 6.0 → 6.5 |
| WO-14 Accessibility follow-ups, History tokens, panel states | 2 | F2 5.0 → 5.75, E5 6.0 → 6.5, E7 6.25 → 6.5 |
| WO-15 README pictures from CI, FAQ | 3 | J1 7.0 → 7.5, K1 1.5 → 2.0 |

If every order is accepted, Σ = 657.1, about **6.6**.

## For the owner (not work orders)

1. **WinGet:** give `WINGET_TOKEN` the `workflow` scope and re-run the 2.8.0 publish job.
2. **Unchanged from round 0:** notarisation, Windows signing, signed updates (an offline Ed25519 key), the launch
   (K1). These are still the largest gains on the board: G2 alone weighs 6.
3. **Decide on the macOS Keychain (H2).** Should keys move back into the Keychain now that the release certificate is
   stable? It costs one password prompt at migration, and every ad hoc developer build would prompt.
4. **One sitting with VoiceOver and Narrator** after WO-14, using the strings its report lists. F2 can't go above 6
   without it.
5. **One live look after WO-11:** drag the Settings window from its minimum to full screen on each platform.


## Round 2 final

*Judge, 2026-12-05. Branch `claude/evolution-round-2` at `840a796`. All five orders are accepted. Last CI: macOS
47522732052 and Windows 47522734191 on `f1791c4`, both green.*

### Scores that moved in round 2

| Dimension | Weight | Round 2 baseline | Round 2 final | By |
|---|---:|---:|---:|---|
| E1 Visual identity & design system | 3 | 6.0 | **6.5** | WO-13 |
| E2 Home | 2.5 | 6.5 | **7.25** | WO-11 |
| E3 Settings pages | 2 | 6.25 | **7.25** | WO-11, WO-13 |
| E5 Menu-bar panel / tray flyout | 1.5 | 6.0 | **6.5** | WO-14 |
| E6 Onboarding (visual) | 1.5 | 6.75 | **7.0** | WO-11 |
| E7 History & Scratchpad | 1 | 5.75 | **6.5** | WO-11, WO-14 |
| F2 Accessibility | 4 | 4.75 | **5.75** | WO-11, WO-14 |
| I2 Test coverage | 3 | 7.75 | **8.25** | WO-11 |
| J1 Docs | 2 | 7.0 | **7.5** | WO-15 |
| J2 Localization | 2 | 7.5 | **7.75** | WO-11 |
| J3 Observability & diagnostics | 3 | 4.5 | **6.5** | WO-12 |
| K1 Community & discoverability | 4 | 1.5 | **2.0** | WO-15 |

All other dimensions keep their round-1 final values: A1 9.0, A2 6.0, B1 7.0, C1 7.5, D1 7.0, E4 5.0, F1 7.0, G1 5.5,
G2 3.0, H1 8.0, H2 5.0, I1 6.5, I3 8.0.

Σ weight × score goes from 634.875 to **657.125**, so the overall is **6.57** (shown as 6.6). That is exactly the round-2
plan's figure if every order were accepted.

**What made round 2 work:**
- Every page is now rendered at three window sizes and in four languages, so a layout fault like the heatmap's
  can't pass unseen again.
- The settings pages and History are on the tokens, and numeric parity is enforced.
- There is a local, redacted log, and a report the user controls.
- The README pictures can be rebuilt from CI.

Two orders needed one revision each, both for Windows-only layout details caught in the pictures: WO-11's clipped
subtitles and WO-14's tile row.

### Lowest now

| Dimension | Score | Who can move it |
|---|---:|---|
| K1 | 2.0 | The owner's launch. |
| G2 | 3.0 | Signing, notarisation and WinGet: owner accounts and keys. |
| E4 | 5.0 | The capsule's look is frozen by the owner. |
| H2 | 5.0 | The Keychain decision. |
| G1 | 5.5 | Windows on-device first run. |
| F2 | 5.75 | Above 6 needs the owner's VoiceOver and Narrator pass. |

The agents can still move G1, A1 (B5/B6), D1 (links and CLI) and I1. The large weights, G2 and K1, are the owner's.


---

# Round 3 baseline: 2.9.0, judged by the pictures

*Judge, 2026-12-06. `main` at `a93c109` (2.9.0). Snapshots: the 2.9.0 CI renders in
`scratchpad/snapshots-2.9.0/` (macOS arm64 with the live captures, Windows x64, plus the arm64/x64 twins), every page at
full size where it mattered, pixels sampled with PIL. The audit behind every number here is
[`research/ui-audit-round3.md`](research/ui-audit-round3.md).*

## What changed my view: the round-2 scores read the system, not the pictures

Rounds 1–2 scored the design dimensions largely on structure: tokens, a type ramp, numeric parity, every page at three
sizes. Those are real and stay. But the owner's complaint was never hygiene; it was that the app doesn't look good.
Judged the way a product designer would judge it in the first five seconds, 2.9.0 has visible faults the round-2
scores didn't price:

- **A near-black sidebar selection** (#1A1A1E) on seven of eight light-mode Settings pages, light grey (#DCDCDC) on the
  eighth: the heaviest object in the window, and it flips as the user clicks (audit finding 1).
- **Rows and tiles that look unfinished**: permission rows that are a bare label on both platforms, grey squares in place
  of app icons, scroll-bar tracks inside empty text boxes, "Zero KB" on an empty History (findings 5, 6, 7).
- **A static Home**: one lifetime figure and an empty half-card; no trend, no today (finding 3). The first run is grey on
  grey with a box that reads as disabled (finding 4).
- **A Windows regression in 2.9.0**: the onboarding's fifth provider wraps onto its own row in all 16 pictures, with the
  order different from macOS. The round-2 follow-up that caused it (`b379e58`, dropping `Math.Floor`) was applied
  without its CI check (finding 2).
- **The in-use pages have never been seen in light mode**, the theme most Mac users run (finding 12).

## Scores that move (all others stay at their round-2 final value)

| Dimension | Weight | Round 2 final | Round 3 baseline | Why |
|---|---:|---:|---:|---|
| E1 Visual identity & design system | 3 | 6.5 | **6.0** | The system is sound, but on screen Ink & Ember is mostly grey: amber appears in the heatmap and the logo, crimson in one 24 × 3 rule, and ink's loudest use is the black sidebar slab. Coherent but timid; above average only on discipline. |
| E2 Home | 2.5 | 7.25 | **7.0** | In use it is as good as VoiceInk's dashboard and below Wispr's Insights or Superwhisper's new Home: nothing over time, no today (`mac/en-dark-live/settings-en-home.png`, ≈ 290 pt empty right of the figure). The first run's focused box is a #969698 ring with a scroll track; the page ends in a caption and white space. |
| E3 Settings pages | 2 | 7.25 | **6.75** | Native and on tokens, but the slab selection, the blank permission rows (`settings-en-general.png` both platforms), the grey icon squares (`settings-en-apps.png`) and the scroll tracks are the first things a designer sees. |
| E6 Onboarding (visual) | 1.5 | 7.0 | **6.5** | Windows step 2 is broken in 2.9.0 (`win/*/onboarding-*-2.png`, "OpenAI" alone on row 2, models card under the footer). macOS is still 7-class; the dark wash reads brown (#322B1E). |
| E7 History & Scratchpad | 1 | 6.5 | **6.25** | History's empty state has no action and a "Zero KB" chip; the toolbar leads with storage; the diff glues "let'sLet's" on both platforms. The macOS Scratchpad still has raw sizes (11.5 pt) and a 14 pt editor where DESIGN.md says 15. |
| I3 Cross-platform parity | 3 | 8.0 | **7.75** | The provider tiles' order and layout differ between the platforms in 2.9.0; the Scratchpad editors are both off the reading size. |

**Considered and kept:**
- **E4 5.0:** the capsule is crisp in all 16 HUD pictures; its look is the owner's.
- **E5 6.5:** the panel and tray flyout are tidy and dense in the right way (`popover-live.png`, `win/*/popover-en.png`).
  A "today" line would add life later; not a fault.
- **F1 7.0, F2 5.75, G1 5.5, I2 8.25, J2 7.75:** nothing new in the pictures. F2 is at risk in WO-17 (the sidebar must
  keep keyboard and VoiceOver behaviour).

## Overall

Σ weight × score = 657.125 − 1.5 (E1) − 0.625 (E2) − 1.0 (E3) − 0.75 (E6) − 0.25 (E7) − 0.75 (I3) = **652.25**, so
**6.52, shown as 6.5**. The drop of 0.05 from round 2's final is the price of judging the design dimensions by what they
look like, as the owner does.

## Round 3 plan, batch 1 (detail in `work-orders/INDEX.md`)

| WO | Expected moves |
|---|---|
| WO-16 Home that feels alive; the in-use pages in light | E2 7.0 → 7.75, E1 6.0 → 6.25, I2 8.25 → 8.5 |
| WO-17 The settings window's finish | E3 6.75 → 7.5, E1 6.25 → 6.5 |
| WO-18 History, Scratchpad, the Windows provider row | E7 6.25 → 7.0, E6 6.5 → 7.25, I3 7.75 → 8.0 |

If all three are accepted: Σ = 652.25 + 1.875 + 1.5 + 0.75 + 1.5 + 1.125 + 0.75 + 0.75 = **660.5**, about **6.6**
(6.605). The visible effect is larger than the number: the owner's complaint lives in the E-dimensions, which carry 14
of 100 weight points.

**Release size.** These orders are polish and two upgraded surfaces (Home's figures card and first run, History's empty
state); no main page is restructured, the sidebar's pages and the settings forms keep their layout. I expect them to
add up to **2.10.0**, not 3.0.0. A 3.0.0-class rework would be a second batch that restructures Home and History
together (Superwhisper 3.5's "Home that scrolls into History"), which I don't recommend before these land.

# Round 3, batch 1: reviewed by the pictures

All three orders accepted. WO-16 and WO-17 at CI `95e3513` (macOS run 47615884286, Windows run 47615886346); WO-18
after one revision (R1: on macOS the first-run History page claimed a minimum height of about 2000 pt, so its 22
off-screen captures were 1000–2664 pt tall), at `444abbe` (PR #84, CI 47618995207), which also adds a macOS height
check to `check_snapshots.py` so that class of fault fails CI (`reviews/WO-18-review.md`).

| Dimension | Weight | Round 3 baseline | Final | Source |
|---|---:|---:|---:|---|
| E1 Visual identity & design system | 3 | 6.0 | **6.5** | WO-16 (+0.25), WO-17 (+0.25) |
| E2 Home | 2.5 | 7.0 | **7.75** | WO-16 |
| E3 Settings pages | 2 | 6.75 | **7.5** | WO-17 |
| E6 Onboarding (visual) | 1.5 | 6.5 | **7.25** | WO-18 |
| E7 History & Scratchpad | 1 | 6.25 | **7.0** | WO-18 (revision 1) |
| I2 Test coverage | 3 | 8.25 | **8.5** | WO-16 |
| I3 Cross-platform parity | 3 | 7.75 | **8.0** | WO-18 |

Σ = 652.25 + 3.375 (WO-16) + 2.25 (WO-17) + 2.625 (WO-18) = **660.5, 6.605, shown as 6.6**: the plan's number.
Against round 2's final (657.125) that is +0.034 overall, after round 3's baseline took 0.049 off for what the
pictures showed. The E-dimensions alone (14 of 100 weight points, where the owner's complaint lived) go from 6.23 to
6.71 weighted.

**Release size: 2.10.0.** Side by side with 2.9.0 the change is plainly visible: Home has time, today and colour; the
black sidebar slab is gone from seven pages; the permission rows, app rows, History's first run and the Windows
onboarding row look finished. But no page is restructured: the sidebar, the page order, every form's layout and
Home's three cards are where they were. That is a polish release, not a 3.0.0 rework.


# Round 4 baseline: 2.11.0

*Judge, 2026-12-11. `main` at `aed004b` (2.11.0, PR #86), which landed outside the loop and had not been scored. The
full audit is `research/audit-round4.md`.*

## How this baseline was judged: from the code, not the pictures

The round-4 CI pictures exist, but the artifact host is blocked from where I work, and the README pictures in
`docs/images/` are from 2026-12-05, before round 3. **So every round-4 UI score here comes from reading the layout
code and tokens, and from CI's automated checks** (`scripts/ci/check_snapshots.py`, `test_design_tokens.py`,
`i18n/check.py`, all green). Round 3 showed that this method reads too kindly (its baseline took 0.049 off round 2's
token-read scores), so where only a picture could settle a score, I've **held it rather than raised it**, and the one
layout defect I can establish by arithmetic is scored down. If the orchestrator can get the pictures, the E-scores
get re-read from them, in either direction.

## Scores that move (all others stay at their round-3 final value)

| Dimension | Weight | Round 3 final | Round 4 baseline | Evidence |
|---|---:|---:|---:|---|
| D1 Feature depth | 7 | 7.0 | **7.5** | `opentypeless://` links (10 actions, a switch for the two that open the microphone), Redo clean-up at another strength, Undo last insertion with a verdict, settings export and import. Each has a shared fixture read by both test suites (`testdata/app-link-cases.json`, `insertion-undo-cases.json`, `settings-transfer-cases.json`). |
| A1 Core loop reliability | 10 | 9.0 | **9.25** | B6 closed: the edit watcher reads on its own queue (`EditWatcher.swift:66, 244-247`). B5 is bounded (`FocusProbe` budgets 0.5 / 0.3 / 0.15 s) but still runs on the main thread, where the event tap lives (audit finding 7), so not more. |
| E5 Menu-bar panel / tray | 1.5 | 6.5 | **6.75** | The Today line on both, one line of text (`MenuPopover.swift:92-110`, `PopoverWindow.cs:407-427`). Held below 7 because the Windows band draws Undo as ✕ (`PopoverWindow.cs:660`, `Glyphs.Cancel`). |
| E7 History & Scratchpad | 1 | 7.0 | **6.5** | Redo clean-up is a fourth labelled control in a row that never shrinks (`HistoryPage.swift:508-580`, `HistoryPage.cs:1006-1090`). With a recording, by my arithmetic it pushes Delete out of the card at Windows' default size and truncates labels on macOS at the minimum (and in German at the default). CI's sample dictations have no recordings (`run_snapshots.py:46`), so it is never captured. |
| J1 Docs accuracy | 2 | 7.5 | **7.25** | DESIGN.md documents `redo-last?strength=` where the parser reads `cleanup=` (`DESIGN.md:230`, `Automation.swift:68`); says Undo reads "off the main thread", which is true only on Windows (`DESIGN.md:228`); describes 2.10's Providers page (`DESIGN.md:237`). The Providers help says the same stale thing in the app. |

**Held, with reasons.**

- **E3 Settings pages 7.5**: the dark switches are fixed with a tested token (`switch.on`, `test_design_tokens.py:347-349`)
  and Providers is no longer one card on an empty page, but both of 2.11.0's new lists are long and monotone (17
  identical provider rows; ten link rows, ten cards on Windows), and none of it has ever been captured: CI's pictures
  are the first screen only. A wash.
- **F1 IA 7.0**: Add provider is now twice on the page (title button and list), the help is stale, the capsule sends
  people to "Settings → Shortcuts" (the page is "Shortcut").
- **F2 Accessibility 5.75**: ten copy buttons all named "Copy link" is a small regression; not enough to move it alone.
- **H1 8.0, H2 5.0**: `paste-last`, `undo-last` and `redo-last` links are not behind "Let links start dictation". A
  web page can trigger them after the browser's own prompt. Owner's decision (below), so no move.
- **I3 Parity 8.0**: new drift (the ✕, the probes on the main thread only on macOS, the import read) offsets new
  shared fixtures.
- **B1 7.0, E1 6.5, E2 7.75, I2 8.5**: unchanged in substance.

## Overall

Σ = 660.5 + 3.5 (D1) + 2.5 (A1) + 0.375 (E5) − 0.5 (E7) − 0.5 (J1) = **665.875, 6.659, shown as 6.7**.

## Lowest five now

K1 Reach 2.0 · G2 Trust & distribution 3.0 · E4 Capsule 5.0 (look frozen by the owner) · H2 Key storage 5.0 ·
G1 First run 5.5. Next: F2 5.75, A2 6.0. K1, G2 and H2 are owner actions (launch, notarisation and signing, the
Keychain decision), as in rounds 2 and 3; E4 is frozen.

## Round 4 plan, batch 1 (detail in `work-orders/INDEX.md`)

The owner asked for a more refined UI first, then performance and robustness, on both platforms. Three orders, in
parallel, on disjoint files:

| Order | What | Main dimensions | Expected |
|---|---|---|---:|
| WO-19 | 2.11.0's settings additions finished (Providers grouped with marks, Links behind a disclosure, distinct names), and CI made to see below the fold and History's full action row | E3, F1, F2, I2, J1 | +3.75 |
| WO-20 | History's action row fits at every size and language; one copy-feedback timing and quiet motion on both; Windows Undo glyph; Windows Home stops rebuilding | E7, E5, E2, E1, I3 | +3.0 |
| WO-21 | Nothing waits on the UI thread: macOS delivery probes off the main thread, History and ledger writes queued on both, macOS import off main with a limit, a stall line in `app.log` | A1, I1, I3, J3 | +5.0 |

If all three are accepted: Σ 665.875 + 11.75 = **677.625, 6.776, shown as 6.8**. Release size: **2.12.0**.

## For the owner (not work orders)

- **Decide: should the links that act without the microphone wait for the switch too?** Today `paste-last` pastes your
  last dictation into whatever has focus, `undo-last` sends ⌘Z / Ctrl+Z, `redo-last` spends a clean-up request, all
  from any web page once you click the browser's "Open OpenTypeless?" prompt. My advice: put all three behind "Let
  links start dictation" (renamed "Let links control OpenTypeless"). It's a one-line change on each platform once you
  say so; it would change behaviour you just shipped, so I haven't ordered it.
- Still yours, as before: notarisation and code signing (G2), the WinGet token, the Keychain decision (H2), a
  VoiceOver and Narrator pass by a person (F2), launch (K1).


# Round 4 final

*Judge, 2026-12-11. PR #87 at `ab2bac0`, CI 48875746168 green on macOS arm64/x64 and Windows x64/arm64. **Judged by
the pictures** for the first time this round: all nine scenarios per platform, the live macOS captures, and the new
`bottom-*` captures, side by side, with pixels sampled where the eye wasn't enough. The verdicts are in the reviews'
"Final, by the pictures" sections. The ten most visible weaknesses left are in `research/visual-notes-round4.md`.*

## Verdicts

| Order | Verdict | Why |
|---|---|---|
| WO-19 Settings additions, below the fold | **Revise (small, visual)** | Grouped, marked Providers and the Links disclosure are right in structure. But in Windows light the monogram tile is invisible (250 on 251, R1), the macOS link rows are a raw stack with no dividers or padding (R2), and no picture shows the Windows Expander's header or a link row at the minimum (R3). |
| WO-20 History row, motion, glyph, Windows Home | **Accept** | Delete is inside the card, and no label ends in "…", in every History picture with the seeded recording, both platforms, every size and language. The tray band's Undo is an undo arrow. |
| WO-21 Nothing waits on the UI thread | **Accept** | CI green with `WriteQueueTests`. The undo front-app re-check is in `5952c64`. Nothing visible changed, as intended. |

No layout is broken and no control is hidden or clipped in a round-4 surface, so there is **no blocking visual fault**.
One pre-existing picture needs checking on a real PC: in all 36 Windows onboarding captures, the footer button
reaches the capture's last row (see the visual notes, item 5).

## Baseline scores held for want of pictures, re-read

- **E3 Settings pages, held at 7.5 → stays 7.5.**
  - In its favour: the pages below the fold, seen for the first time, are tidy on both platforms (General, Models,
    Style, Apps). The grouped Providers list is clearly better than a 17-row catalogue.
  - Against it: WO-19's R1 and R2. Also the Windows Shortcut page's near-black selected segment
    (`windows/en-light/settings-en-shortcut.png`), the slab round 3 removed from the sidebar.
  - It goes to 7.75 when WO-19's revision lands.
- **E7 History, scored down to 6.5 by arithmetic → 7.0.** The pictures show what the arithmetic feared is fixed. Half a
  point is held back from the order's hopes: Windows is icon-only at its default size in every language.
- **E5 panel, held below 7 for the ✕ → 7.0.** The arrow is there. Its font differs slightly from its neighbours'.
- **F1 7.0 and F2 5.75**, held on code: F1 moves with WO-19 (7.25). F2 stays.
- **E1 6.5, E2 7.75**: Home and the identity look as they did at round 3's final, on both platforms. E2 holds.
  E1 moves for motion on tokens (WO-20). Two things keep E1 from more:
  - The grey monograms.
  - Dark mode's muddy amber bars.

## Scores that moved in round 4 (all others keep their round-4 baseline value)

| Dimension | Weight | Round 4 baseline | Round 4 final | By |
|---|---:|---:|---:|---|
| A1 Core loop reliability | 10 | 9.25 | **9.5** | WO-21 (B5 closed: no delivery probe on the main thread) |
| E1 Visual identity & design system | 3 | 6.5 | **6.75** | WO-20 (motion on tokens, one feedback time) |
| E3 Settings pages | 2 | 7.5 | **7.5** (7.75 on WO-19's revision) | held: R1, R2 |
| E5 Menu-bar panel / tray | 1.5 | 6.75 | **7.0** | WO-20 (Undo glyph, feedback time) |
| E7 History & Scratchpad | 1 | 6.5 | **7.0** | WO-20, confirmed by the pictures |
| F1 IA & copy | 4 | 7.0 | **7.25** | WO-19 (help, capsule page name, links' place) |
| H2 Security | 4 | 5.0 | **5.25** | `5952c64`, the owner's decision: `paste-last`, `undo-last` and `redo-last` now wait for the links switch, so a web page can no longer paste your last dictation into itself. The baseline held H2 on exactly this. |
| I1 Architecture | 4 | 6.5 | **6.75** | WO-21 (one tested write queue on both) |
| I2 Test coverage | 3 | 8.5 | **8.75** | WO-19 (below the fold, a recording, a scroll check) |
| I3 Cross-platform parity | 3 | 8.0 | **8.25** | WO-20 and WO-21 add parity (glyph, timing, tiers, probes, import). The pictures show new visual drift: the Windows light tile, Windows icon-only at the default where macOS keeps labels, Delete red against grey. So +0.25, not +0.5. |
| J1 Docs accuracy | 2 | 7.25 | **7.5** | WO-19 and WO-21 (`cleanup=`, the Providers page, the undo sentence) |
| J3 Observability | 3 | 6.5 | **6.75** | WO-21 (StallWatch on both) |

F2 stays 5.75. E2 stays 7.75. E4 stays 5.0 (frozen).

## Overall

Σ = 665.875 + 2.5 (A1) + 0.75 (E1) + 0.375 (E5) + 0.5 (E7) + 1.0 (F1) + 1.0 (H2) + 1.0 (I1) + 0.75 (I2) + 0.75 (I3)
+ 0.5 (J1) + 0.75 (J3) = **675.75, 6.758, shown as 6.8**. With WO-19's revision (E3 7.75): 676.25, 6.763.

The plan was 677.625 (6.776). The difference:
- E3 is held for R1 and R2: −0.5.
- E2 got no move: −0.625. The figure roll can't be seen.
- F2 got no move: −1.0. That was decided in the review.
- I3 moved only +0.25: −0.75.
- H2 adds +1.0 that wasn't planned.

The E-dimensions (14 of 100 weight points) go from 6.71 to 6.82 weighted, and to 6.86 once E3's revision lands.

## Release

**2.12.0**, as planned. The changes are visible but nothing is restructured:
- History's row adapts, and the app now moves.
- Providers is grouped, and the links are folded away.
- Nothing waits on the UI thread.

The links gate changes behaviour for anyone who scripted `paste-last`, `undo-last` or `redo-last` with the switch
off. The release notes must say so; it is still not a 3.0 change. **I recommend landing WO-19's revision (R1–R3,
an afternoon) before tagging**, so 2.12.0 doesn't ship Windows light's blank tiles.

## Lowest now

K1 2.0 · G2 3.0 · E4 5.0 (frozen) · G1 5.5 · F2 5.75 · A2 6.0. H2 rises to 5.25. As before, K1, G2 and the rest of
H2 are owner actions.

## For the next round (from the pictures)

The ten most visible weaknesses, ranked, with the pictures that show them, are in
`research/visual-notes-round4.md`. The batch-2 spacing pass (audit finding 11) should go after the top four: Windows
History's labels at the default size, the Windows light tile, the macOS link rows, and the Windows CJK heading weights.

## Round 5 plan

*Judge, 2026-12-11. Starting point: round 4 as reviewed (WO-19 +2.75, WO-20 +2.375, WO-21 +5.0, all "Accept pending
CI"), **Σ 676.0, 6.76**, on `claude/evolution-round-5` at `ab2bac0`. The `ci-screenshots` branch didn't exist yet when I
planned, so no round-4 picture has been seen: before I review round 5, I re-read the E dimensions from
`ci-screenshots:pr-87/` and correct the baseline here if a picture contradicts a code-read score.*

The owner asked for a more refined UI, judged by our taste after a study of well-made SwiftUI and WinUI apps, and for
system- and app-level optimisation, every change on both platforms. The scout's reference study
(`research/reference-apps-round4.md`) gave ten items; round 5 takes the eight that are navigation and polish, not new
features, and the round-4 audit's deferred spacing finding. The HUD capsule, `AudioRecorder` and
`SessionController.swift` lines 150–900 (PR #85) are untouched; no feature is removed.

| Dimension | Weight | Round 4 | Round 5 (expected) | Gain | Why | Order |
|---|---:|---:|---:|---:|---|---|
| F1 Information architecture & copy | 4 | 7.25 | **8.0** | +3.0 | A search that lists settings and lands on the row; Fix lands on the fix; the window names its page; About says where the app comes from and where to report a problem | WO-22, WO-24 |
| F2 Accessibility | 4 | 5.75 | **6.0** | +1.0 | Pages and search from the keyboard (⌘1–8 / Ctrl+1–8, ⌘F / Ctrl+F), results and landings announced; capped until a person does the VoiceOver and Narrator pass | WO-22 |
| E3 Settings pages | 2 | 7.75 | **8.25** | +1.0 | System Settings' and Windows Settings' way-finding, each in its own place; one 4-pt rhythm across the pages | WO-22, WO-24 |
| I2 Test coverage | 3 | 8.75 | **9.0** | +0.75 | A shared search fixture, a check that the index matches the pages, two new pictures with a scroll check | WO-22 |
| E5 Menu-bar panel / tray flyout | 1.5 | 7.0 | **7.75** | +1.125 | The native secondary-click menu every utility has; one-line Recent rows; the Windows flyout rises from the taskbar | WO-23 |
| E1 Brand & visual identity | 3 | 6.75 | **7.25** | +1.5 | The mark in all three menu-bar states; Windows 11's native title bars, the name said once | WO-23, WO-24 |
| I3 Performance & reliability | 3 | 8.5 | **8.75** | +0.75 | No false stalls after sleep; the flyout stops rebuilding on every event; the paste-last closures labelled | WO-23 |
| I1 Code health | 4 | 6.75 | **7.0** | +1.0 | A spacing lint like the font lint, and about 160 raw spacing values moved to the grid | WO-24 |
| E7 History & Scratchpad | 1 | 7.0 | **7.25** | +0.25 | The Scratchpad's native title bar, no repeated heading | WO-24 |

**Expected if all three are accepted: Σ 676.0 + 4.25 + 2.625 + 3.5 = 686.375, 6.864, shown as 6.9.** Release size:
**2.13.0** (new, visible ways to get around (settings search, a tray menu, keyboard page switching, About) and no
restructure; nothing a user has to relearn).

Not ordered this round, and why:

- **The macOS event tap off the main thread.** The one structural optimisation left from the round-4 audit. It needs
  stall data from real use (`app.log`'s `stall` lines since 2.12.0) and a live check that a person has to run; a blind
  move of the tap risks dropped key-ups. I'll order it when the owner sends the stall lines.
- **`opentypeless://settings/<page>` deep links** (the scout's item 2, second half): a new feature, so a proposal only
  (see the INDEX's Round 5 ideas).
- **Disabled rows that say why**, the Windows Undo glyph from the bundled `FluentIcons.ttf`, spacing in Home, History and
  the HUD's neighbours: smaller, or in files this round's orders hold for other reasons. Next round.

# Round 5 final

*Judge, 2026-12-11. PR #88 at `cf95c69`, CI 48892889535 green on macOS arm64/x64 and Windows x64/arm64. Judged from
the diff `origin/main..HEAD` (base `d182b7b`, 2.12.0) and the pictures in `ci-screenshots:pr-88/`, side by side with
`pr-87/`, with pixels sampled where the eye wasn't enough. Not from the Workers' reports. The ten most visible
weaknesses left are in `research/visual-notes-round5.md`.*

## Verdicts

| Order | Verdict | Why |
|---|---|---|
| WO-22 Find any setting | **Accept** (should-fix for round 6) | One checked index of 92 entries and one rank, a shared 33-case fixture, search in each platform's own place, landing with a soft highlight, Fix lands, ⌘/Ctrl 1–8 and F. The `search-*` pictures agree across platforms and languages. Four should-fix items: the macOS `landed-*` picture equals `bottom-*-general` apart from the highlight, so it doesn't prove the scroll; `LandingTarget` rebuilds the row; ↓/↑ in the macOS results isn't announced; the macOS query looks fainter than the placeholder in `search-*` (to check live). |
| WO-23 Menu bar and tray | **Accept** | A native secondary-click menu on both platforms, the processing ring around the mark, a quarter to a third shorter panel with one-line rows, the Windows flyout coalesced and rising, StallWatch capped at 60 s, and paused across sleep on Windows. Only small items are left. |
| WO-24 Title bars, About, rhythm | **Accept** (one should-fix) | Windows' native `TitleBar` in Settings and the Scratchpad, About on both platforms from a shared fixture, and a spacing lint over the strict files. Should-fix: `Space.s + 5` and the like get past the lint (`SettingsPages.swift:2398`, `Onboarding.swift:556`, `ScratchpadWindow.swift:401`). |

**No must-fix.**
- Every `hud-*.png`, in every scenario on both platforms, is pixel-identical to `pr-87`'s, so the capsule is untouched.
- No feature was removed.
- No control is clipped or hidden at the minimum, default or wide size.
- Local checks pass: `i18n/check.py` (771 strings, 0 problems) and the 86 CI unit tests.

## Scores that moved in round 5 (all others keep their round-4-final value)

| Dimension | Weight | Round 4 final | Round 5 final | Why |
|---|---:|---:|---:|---|
| E1 Visual identity & design system | 3 | 6.75 | **7.0** | The mark in all three menu-bar and tray states, and Windows' native title bar with the icon. Not +0.5: the Windows sidebar lost its name heading, and dark amber is still muddy. |
| E3 Settings pages | 2 | 7.75 | **8.0** | Search in each platform's own place, and a tidy About. Not +0.5: the 4-pt rhythm is barely visible (most moves are 1–2 px), and the Windows result popup wraps at about 200 px. |
| E5 Menu-bar panel / tray | 1.5 | 7.0 | **7.5** | The panel with data is 24–36 % shorter, and its one-line rows truncate cleanly in German and Chinese. Not +0.75: no picture shows the new menus, the ring or the rise, and the keycap gap got tighter (6 → 4). |
| E7 History & Scratchpad | 1 | 7.0 | **7.25** | The Windows Scratchpad's native title bar; its sidebar is now a lone "+" on a band. |
| F1 IA & copy | 4 | 7.25 | **7.75** | Any setting can be found by name in seven languages and landed on, Fix goes to the fix, the window names its page, and About says where to report. The plan's last +0.25 is held because the macOS landing is shown only at the page's end. |
| F2 Accessibility | 4 | 5.75 | **6.0** | Keyboard pages and search, with counts and landings announced. It stays capped until a person does the VoiceOver and Narrator pass, and macOS ↓/↑ in the results is silent. |
| I1 Architecture & maintainability | 4 | 6.75 | **7.0** | A spacing lint with tests, about 160 values on the grid, and shared `ProjectLinks`. Token-plus-literal expressions get past it. |
| I2 Test coverage | 3 | 8.75 | **9.0** | The shared search fixture on both suites, the index-matches-the-pages check, the spacing-lint tests, the links fixture, and two new pictures with checks. The macOS landed check can't tell a landing from the end of the page. |
| I3 Cross-platform parity | 3 | 8.25 | **8.5** | Every feature landed on both platforms, with shared fixtures and an equal 60 s constant. Small drift remains: the on-device anchor (macOS has none), focus on landing (only Windows moves it), the snippet padding rounded in opposite directions, and the sleep pause on Windows only. |
| J3 Observability & diagnostics | 3 | 6.75 | **7.0** | No false stall after sleep or a long reading (60 s cap on both; Windows also pauses on suspend). |

Unchanged:
- A1 9.5, A2 6.0, B1 7.0, C1 7.5, D1 7.5.
- E2 7.75, E4 5.0 (frozen, pixel-identical), E6 7.25.
- G1 5.5, G2 3.0, H1 8.0, H2 5.25.
- J1 7.5, J2 7.75, K1 2.0.
- E2 doesn't move: Home's only change is the Fix anchor, which shows in no picture.
- E6 doesn't move: onboarding's spacing moved but it looks the same (`onboarding-de-2`, both platforms).

## Overall

Σ = 676.25 + 0.75 (E1) + 0.5 (E3) + 0.75 (E5) + 0.25 (E7) + 2.0 (F1) + 1.0 (F2) + 1.0 (I1) + 0.75 (I2) + 0.75 (I3)
+ 0.75 (J3) = **684.75, 6.848, shown as 6.8**. Re-added from all 25 dimensions, the total is the same.

The plan was 686.375 from a base of 676.0; from the true base of 676.25 that is 686.625. The difference is −1.875:
- F1 −1.0: held for a mid-page landing picture.
- E3 −0.5: the rhythm is barely visible.
- E1 −0.75: the sidebar's brand is lost on Windows, and the amber stays.
- E5 −0.375: nothing new can be seen in a picture.
- J3 +0.75: not in the plan. The plan put WO-23's StallWatch work under "I3 Performance & reliability 8.5"; the
  rubric's I3 is cross-platform parity at 8.25, and stall detection is observability.

Plan errata:
- The plan's base was 676.0, but Round 4 final with WO-19's revision is 676.25.
- The plan names I1 "Code health" and I3 "Performance & reliability"; the rubric names them "Architecture &
  maintainability" and "Cross-platform parity".

The E-dimensions (14 of 100 weight points) go from 6.86 to 7.02 weighted, the first time above 7.

## Release

**2.13.0**, as planned. These are new, visible ways to get around: settings search that lands on the row, a native
menu-bar and tray menu, keyboard page switching, and About. Nothing is restructured or removed.

Before tagging, I recommend at least checking should-fix WO-22 #4 (the macOS search text) on a Mac. If the typed
query really is fainter than the placeholder, it is a ship-visible flaw and a one-line fix.

## Lowest now

K1 2.0 · G2 3.0 · E4 5.0 (frozen) · H2 5.25 · G1 5.5 · A2 6.0 · F2 6.0. K1, G2, the rest of H2 and F2's cap are owner
actions: launch, signing and notarisation, the Keychain decision, and a person's screen-reader pass.

## For the next round

- First the should-fix items from the three reviews:
  - A mid-page `landed-*` with a "not equal to `bottom-*`" check.
  - `LandingTarget` with one identity.
  - ↓/↑ announced on macOS.
  - The search text checked live.
  - The lint closing token ± literal.
- Then the top of `research/visual-notes-round5.md`:
  - Windows CJK heading weights.
  - The macOS pinned title slicing content.
  - Recent rows' long stamps.
  - The narrow Windows search popup.

# Round 6 plan

*Judge, 2026-12-11. Starting point: 2.13.0 (`a6f8364`, `claude/evolution-round-6`). The true base is round 5 final,
**Σ 684.75, 6.848**. The round-5 should-fix follow-up (`2b4e80c`, `22d93cb`, `cf9fe29`, `866cfce`) is merged but in no
CI picture yet. It moves no score by itself, except F1's held quarter point once a picture shows the mid-page landing
(WO-26, acceptance 10). Detail is in `work-orders/INDEX.md`, "Round 6".*

The round takes the top of `research/visual-notes-round5.md` and the round-5 reviews' leftovers. They are refinements
of surfaces people already use, both platforms in step:

- items 1 and 6, the two faults that held E1 back: Chinese headings on Windows and amber in the dark;
- item 2: the macOS title over scrolled content;
- items 3 and 10: the panel's stamps and keycap;
- item 4: the Windows search popup;
- item 5: the search text, checked live;
- item 7: the Windows Scratchpad's "+";
- item 8: the macOS sidebar's edge;
- Home and History on the grid.

No new feature is ordered. The HUD capsule's look, `AudioRecorder` and `SessionController.swift` lines 150–900 are
untouched, and no feature is removed.

| Dimension | Weight | Round 5 final | Round 6 (expected) | Gain (weighted) | Why | Order |
|---|---:|---:|---:|---:|---|---|
| E1 Visual identity & design system | 3 | 7.0 | **7.5** | +1.5 | CJK headings in one weight on Windows; an opaque `heat.*` ramp that stays amber in Dark; a keycap edge in Dark | WO-25 |
| E2 Home | 2.5 | 7.75 | **8.0** | +0.625 | The 30-day bars and the heatmap read amber in Dark; the hero reads as one line in Chinese | WO-25 |
| J2 Localization | 2 | 7.75 | **8.0** | +0.5 | Chinese (and Japanese and Korean) Windows headings as a native app draws them | WO-25 |
| E3 Settings pages | 2 | 8.0 | **8.5** | +1.0 | The macOS title stops slicing content at every landing; one sidebar edge; Windows results on one line; no landing notch | WO-26 |
| F1 IA & copy | 4 | 7.75 | **8.0** | +1.0 | Round 5's held quarter point, released by a mid-page landing picture on both platforms | WO-26 (proof) |
| I2 Test coverage | 3 | 9.0 | **9.25** | +0.75 | Live pictures of a typed query and a landing; the Windows landing captured as a user sees it; the dark-ramp and font-table tests | WO-26, WO-25 |
| I3 Cross-platform parity | 3 | 8.5 | **9.0** | +1.5 | One landing behaviour for screen readers, the on-device anchor settled, no page rebuild (WO-26); one stamp rule from a shared fixture, the same snippet padding, the sleep pause on both (WO-27) | WO-26, WO-27 |
| E5 Menu-bar panel / tray | 1.5 | 7.5 | **8.0** | +0.75 | Recent rows show the dictation, not the date; the keycap breathes; labels and rows on one edge; same-length edits redrawn | WO-27 |
| E7 History & Scratchpad | 1 | 7.25 | **7.5** | +0.25 | The Windows Scratchpad starts with New note, not a lone "+". History's rhythm moves 1–2 px and adds nothing visible. | WO-27 |
| I1 Architecture & maintainability | 4 | 7.0 | **7.25** | +1.0 | Seven more files held to the grid by the lint (History, Home, the settings window), about 45 values moved | WO-27 (with WO-25, WO-26) |
| J3 Observability & diagnostics | 3 | 7.0 | **7.25** | +0.75 | No false stall after a short sleep on macOS either | WO-27 |

**Expected if all three are accepted:** Σ 684.75 + 2.625 (WO-25) + 3.5 (WO-26) + 3.5 (WO-27) = **694.375, 6.944, shown
as 6.9**.

- The orders give their own gains: WO-25 +2.625 (E1, E2, J2); WO-26 +3.5 (E3, F1, I2, I3 +0.25); WO-27 +3.5 (E5, E7,
  I1, I3 +0.25, J3).
- The I2 row lists WO-25's tests, but counts I2's gain once, under WO-26.
- The E-dimensions (14 of 100 weight points) would go from 7.02 to 7.31 weighted.
- Unchanged: A1 9.5, A2 6.0, B1 7.0, C1 7.5, D1 7.5, E4 5.0 (frozen), E6 7.25, F2 6.0 (capped until a person's
  screen-reader pass), G1 5.5, G2 3.0, H1 8.0, H2 5.25, J1 7.5, K1 2.0.

**Where the plan may fall short, judging by rounds 4 and 5:**
- **WO-25.** The CJK fix is judged on CI's Windows Server fonts, and a retail PC may differ. The owner should look once.
- **WO-26.** If the system's scroll-edge effect doesn't draw off-screen, only the live picture proves it.
- **WO-27.** E5 needs the seeded popover pictures to show the longer text.

The realistic range is 692–694.4.

**Release: 2.13.1.** Every change refines a surface people already use. Nothing is new to learn, restructured, removed,
or incompatible.

**Lowest after the round (unchanged):** K1 2.0 · G2 3.0 · E4 5.0 (frozen) · H2 5.25 · G1 5.5 · A2 6.0 · F2 6.0. K1, G2,
the rest of H2 and F2's cap are owner actions.

**For the owner** (features beyond polish, not ordered; full list in `work-orders/INDEX.md`):
- provider marks in place of letter monograms;
- `opentypeless://settings/…` links;
- a self-ticking "Getting started" on Home;
- dictating while the Windows on-device model downloads (G1);
- the macOS event tap off the main thread, once stall data shows it.

# Round 7 (2.14.0 candidate)

*Judge, 2026-12-12. Rounds 6 and 7 judged together: `claude/evolution-round-6` at `1aef622`, CI 49027380672 green on
macOS arm64/x64 and Windows x64/arm64. Judged from the diff against 2.13.0 (`a6f8364`), and from the pictures in
`ci-screenshots:pr-89/` beside `pr-88/`. Base: round 5 final, **Σ 684.75, 6.848**. The verdicts and findings are in
`reviews/round-7-review.md`.*

**Verdicts.**
- Accepted: WO-25, WO-26, WO-27, WO-28 (needs a Mac to confirm the flicker is gone), WO-29 and WO-30.
- WO-31: revise (small).

**Two must-fixes.**
1. The longer hero caption drops the 30-day bars at the minimum size. This happens in German on both platforms, and in
   French on Windows only.
2. `money` and `rate` round an exact half differently on the two platforms ("Out $4.12" against "$4.13" on the Models
   caption).

**The capsule and the rules.**
- All 160 `hud-*` pictures are pixel-identical to `pr-88`.
- No setting or feature was lost.
- The frozen files are untouched.

## Scores that moved (all others keep their round-5-final value)

| Dimension | Weight | Round 5 final | Round 7 | Why |
|---|---:|---:|---:|---|
| E1 Visual identity & design system | 3 | 7.0 | **7.5** | Dark amber reads amber on the heat ramp and the bars on both platforms. Chinese headings on Windows are one bold weight. The keycap has an edge in the dark. The two faults that held E1 back are gone. |
| E2 Home | 2.5 | 7.75 | **8.0** | Amber in the dark, a quieter stats row, compact Spend, Recent on the grid, and stacking when narrow, alike on both platforms. Not 8.25: the German and French bars drop at the minimum (must-fix 1), and Spend has an empty middle. |
| E3 Settings pages | 2 | 8.0 | **8.5** | Models goes from 12 equal rows to 7 on screen, with the backups folded, on both platforms. The macOS title edge, one-line Windows results, and no notch. |
| E5 Menu-bar panel / tray | 1.5 | 7.5 | **8.0** | Recent rows show the dictation, not the date ("Yesterday", the time today), and the keycap breathes. Same on both platforms. |
| E7 History & Scratchpad | 1 | 7.25 | **7.5** | The Windows Scratchpad starts with New Note. A mixed drop says once how many files it skipped. |
| F1 IA & copy | 4 | 7.75 | **8.25** | Round 5's held quarter is released by the mid-page landing pictures on both platforms. Models leads with its two real choices, and search still lands inside a closed group. Time saved now says what it counts. |
| I1 Architecture & maintainability | 4 | 7.0 | **7.25** | Seven more files are held to the spacing grid. There is one `RecentStamp` and one `UiFonts` in the core, and the busy-time rule is in one function per core. |
| I2 Test coverage | 3 | 9.0 | **9.25** | Live pictures of a typed query and of a mid-page landing. Dark- and light-ramp tests, a 245-line stamp fixture, a usage-busy fixture and the `UiFonts` tests. No picture yet of a landing inside a folded group. |
| I3 Cross-platform parity | 3 | 8.5 | **8.75** | One stamp rule and fixture. The sleep pause is on both platforms. Windows gains the Engine row. One landing announcement. The open path is one step, with the same log line. Not 9.0: the rounding gap is now on screen, and the French bars differ (must-fixes 1 and 2). |
| J2 Localization | 2 | 7.75 | **8.0** | Chinese, Japanese and Korean headings on Windows as a native app draws them. |
| J3 Observability & diagnostics | 3 | 7.0 | **7.25** | No false stall after a short sleep on macOS either. A `settings-open from=` line per opening and a `files offered/skipped` line, on both platforms. |

**Unchanged:**
- A1 9.5, A2 6.0, B1 7.0, C1 7.5.
- D1 7.5: time saved is more honest, but it is not a new feature, and several files already worked.
- E4 5.0 (frozen, pixel-identical), E6 7.25.
- F2 6.0: capped until a person's screen-reader pass.
- G1 5.5, G2 3.0, H1 8.0, H2 5.25, J1 7.5, K1 2.0.

## Overall

Σ = 684.75 + 1.5 (E1) + 0.625 (E2) + 1.0 (E3) + 0.75 (E5) + 0.25 (E7) + 2.0 (F1) + 1.0 (I1) + 0.75 (I2) + 0.75 (I3)
+ 0.5 (J2) + 0.75 (J3) = **694.625, 6.946, shown as 6.9** (from 6.848).

With the two must-fixes landed and seen in a picture:
- E2 goes to 8.25 (+0.625).
- I3 goes to 9.0 (+0.75).
- That gives **696.0, 6.96**.

Against the plans:
- Round 6's plan alone expected 694.375. This total includes round 7 too.
- Round 7 added +2.0 on E3 and F1, but gave back what the plan hoped for on E2 and I3, both held by the must-fixes.

The E dimensions (14 of 100 weight points) go from 7.02 to 7.31 weighted.

## Release

**2.14.0**, as targeted. There are two reasons:
- Time saved now measures something different: the whole wait. The figure will drop for users whose ledger gains
  `busy` days.
- Models is restructured: same settings, new places.

Both are visible changes a user should read about, so the release notes must say:
- what time saved now counts;
- where the backup and offline switches went (Models → Fallbacks, and Backup when slow or failing).

Land the two must-fixes before tagging.

## Lowest now

K1 2.0 · G2 3.0 · E4 5.0 (frozen) · H2 5.25 · G1 5.5 · A2 6.0 · F2 6.0. All are owner actions or frozen:
- launch;
- signing and notarisation;
- the Keychain decision;
- a person's screen-reader pass;
- the capsule.
