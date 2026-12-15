# WO-42 report: onboarding and the CI pictures ("Ember Stage", WO-F)

*Worker, 2026-12-14. Branch `claude/wo-42`, from WO-37's report commit (`97ddabf`). Both platforms. No Swift or .NET
toolchain here, so nothing was built: CI is the first build. `python3 i18n/check.py` (820 strings, 0 problems),
`python3 scripts/ci/test_design_tokens.py` (30 tests) and `(cd scripts/ci && python3 -m unittest discover -p
'test_*.py')` (104 tests) pass on every commit. Window activation, `SidebarHighlightGuard`, the probe, the HUD and
`DesignSystem.*` / `Components.*` are untouched; WO-36's `--flicker` burst (`FlickerBurst.swift`, `flicker_report.py`,
`run_flicker`) is kept as it was.*

Commits: `7595007` (onboarding, both platforms), `c495f72` (CI pictures), then this report and a short
`docs/DEVELOPMENT.md` update.

## 1. Onboarding (§4.11), macOS `Onboarding.swift` and Windows `UI/OnboardingWindow.cs`

Same four steps, same order, labels and controls on both platforms; window size unchanged (640 × 580).

- **Stage, every step.** The `stage.tint` wash from the top (to clear at 45 %) and a 260-pt VoiceBars watermark at 4 %
  ink, top right, behind every step (Windows: over the whole window; collapsed in high contrast). Each step now sits in
  a vertical scroll view that only scrolls when the content is taller than the window (large text, German).
- **Welcome.** App tile 72, name in `title`, tagline in `title2`, then a **before/after card** (520 wide): the clean-up
  strength sample's raw line with its fillers struck one by one (120 ms apart, after 600 ms; the strikes are
  `CleanupDiff`'s removed runs, as History draws them), then the cleaned line rising in, in `reading` ink. Reduce
  Motion / animations off and the snapshots draw it finished. Under it three `MetaChip`s: Hold to talk ·
  `UiLines.aiCleanUp` · `UiLines.openSourceShort`. The three feature paragraphs are gone (their facts are on the chips,
  the provider step and the card); the now-unused string "Fully open source · MIT licensed" was removed from
  `strings.json`.
- **Provider.** Tiles carry the provider's `Monogram` (32, its hue; OR / OA / Gq / SF) or a shield on the neutral tile
  for On-device; radius `keycapLarge`, min height 72. The model summary shows who makes each model as a monogram before
  the model ID (`Onboarding.maker`: the part before "/", else the provider). Dividers use the row text inset.
- **Try it.** The hotkey as one **large keycap** (`KeyCapLarge`; a combo shows its last key with the modifiers as the
  detail, a side key "Left"/"Right") that lights (pressed, `voiceFill` ring, amber glow) while recording; the Fn/emoji
  (macOS) or AltGr (Windows) hint moved directly under it. The practice box is 120 tall (was 140).
- **Done.** Three **gesture cards** in a row (Hold · Tap · Esc) with drawn keys, using DictationTips' existing titles
  and lines word for word; the mark tile at the top is gone.

Where things live: nothing moved out of onboarding, nothing was removed; every setting it sets (provider, key, models,
On-device, permissions, the hotkey) is where it was, in the same step.

File-private components written here (for the Judge to promote if wanted): `Stage`, `BeforeAfterCard` /
`BeforeAfter`, `LargeKey` / `HeldKey`, `GestureCard`.

## 2. CI pictures (§5.4 WO-F)

| Asked for | What the run has now |
|---|---|
| live History and Scratchpad | Already in every live run (`settings-en-history.png`, `scratchpad-en.png`). New: a third live scenario, **`en-light-used-live`** (light, seeded like `en-light-used`), so History, Home and the Scratchpad are seen in use through the window server in light; `en-light-live` stays the first run. |
| Home narrow and wide in use | Off screen already in every seeded scenario (`narrow-*-home`, `wide-*-home`). New: the macOS live run also takes **Home and History wide and at the minimum** from the real window (`captureLive`, resizing it), checked by the same width and height rules as off screen. |
| Apps with one app expanded | `settings-*-apps.png` is that picture on both platforms (the Apps page opens the first sample profile in the snapshots). A test now pins that hook in both `AppsPage` files, so it can't disappear unnoticed. |
| Models pipeline with a warning | New on both platforms: **`warning-<lang>-models.png`**, every off-screen scenario, at the default size, with clean-up moved to Groq (no key; SiliconFlow if clean-up is already on Groq) and put back afterwards. Checked to be the size of `settings-<lang>-models.png` (and 660 tall on macOS). |

Counts: an English off-screen scenario writes 43 pictures (was 42), a live one 31 (was 27); live scenarios 3 (was 2).
`check_snapshots.py`: `WARNING_PAGE`, `warning_errors`, `MAC_HEIGHTS["warning"]`, live `narrow-*`/`wide-*` for Home and
History in `settings_pictures`. `run_snapshots.py`: `LIGHT_USED_LIVE`, the summary text. `test_checks.py`: counts,
seeded/placeholder-key rules for the new scenario, two new tests (the warning picture; live resized pictures), and
source checks that both apps write `warning-*` with the same provider and restore it. `docs/DEVELOPMENT.md` (one
paragraph, a small exception to the owned files) describes the new pictures.

## 3. Build risks (no toolchain; all symbols grepped)

- macOS: `Text` concatenation with `.strikethrough(_:)` and `.foregroundColor(Color?)` (returns `Text`, so it chains);
  `.task {}` with `Task.sleep(nanoseconds:)`; `.scrollBounceBehavior(.basedOnSize)` (macOS 13.3+); `ScrollView` around
  every step (the try step's text view must still take focus: watch onboarding-3); `for (size, prefix) in [...]` with
  `captureLive`'s trailing closure; `@AppStorage` writes in `captureModelsWarning`'s `defer`.
- Windows: `TextDecorations.Strikethrough` on `Run`; `DispatcherQueueTimer` from a `UserControl`; `ClearValue(TextElement
  .ForegroundProperty)`; `AutomationProperties.SetHeadingLevel`; `private const ProviderId` (enum const); `Navigate`
  rebuilding Models after the provider switch.
- The live `wide-*` (1600 × 1000) may be clamped by the runner's screen; live problems are best effort, never red.
- If WO-38 changes the macOS window's default size, the live `settings-*` heights and `settingsDefault` (960 × 660) in
  `UISnapshots.swift` and `MAC_HEIGHTS` must change together (only WO-42 owns `UISnapshots.*`).
- The macOS snapshot run writes `polishProvider`/`polishModel` back to the app's defaults after the warning picture
  (an unset value comes back set to the same default).
