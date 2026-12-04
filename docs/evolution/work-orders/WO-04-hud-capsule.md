# WO-04: The capsule as the product's signature (HUD redesign, both platforms) + screen-reader announcements

**Size:** M · **Platforms:** macOS + Windows · **Depends on:** WO-03 (the `HUDColors` / `HudColors` tokens, `Motion`,
`TextStyle`) and WO-01 (the Windows HUD snapshots on the 420×110 canvas) · **Parallel with:** WO-05, WO-06, WO-07,
WO-08

## Goal

The recording capsule becomes a **fixed dark object that looks the same in light and dark mode and on both OSes**:
- amber level bars while you speak;
- a crimson ↑ where the text will land, and a crimson ring while it's on its way;
- white notices with a coloured glyph;
- an amber-to-crimson glow as a recording starts.

Every state is announced to VoiceOver and Narrator. Reduce Motion is respected.

## Why

- **E4 HUD: 4.0.**
  - Generic glass tinted with the system accent (`HUD.swift:403-408, 449`).
  - The ↑ is a 30 % accent circle that comes out washed-out purple over content (`HUD.swift:557`,
    `HudWindow.cs:427`).
  - The glow is cyan, teal and yellow-green, unrelated to the logo (`HUD.swift:633-636`, `HudGlow.cs` `Shade`).
  - The light-mode ✕ pairs `textBackgroundColor` with `Color.primary` and renders as a blank disc
    (`HUD.swift:537-539`, `mac/en-light/hud-recording.png`).
  - On Windows it is Mica (`HudWindow.cs:221, 267`), which shows the *wallpaper*, not the app behind it.
- **F2 Accessibility: 3.5.** No announcement anywhere (grep for `announcementRequested` / `RaiseNotificationEvent`
  finds nothing). No Reduce Motion (the glow blooms and springs run on every recording).
- **Competitors.** Wispr's dark Flow Bar is recognisable at a glance (`research/competitors.md` §7).

## Spec

All colours are the WO-03 `HUDColors` / `HudColors` tokens. **No literal colours in these files** except the glow's
three stops, which you add to the tokens in `DesignSystem.*` with `// token: hud.glow.*`. That edit to WO-03's files is
allowed because WO-03 has merged by then. Sizes and geometry are unchanged: 44 high, 26 buttons, 9 inset, 64-wide
waveform, notices up to 340 wide and three lines, and the placement logic.

### macOS: `macos/Sources/OpenTypeless/HUD.swift`

1. **Surface.**
   - Remove `HUDView.glass`, the `GlassEffectContainer`, `.glassEffect(...)` and `.glassEffectID(...)` from the
     capsule and the preview pill.
   - The capsule is
     `.background(RoundedRectangle(cornerRadius: Self.height / 2, style: .continuous).fill(HUDColors.fill))`, then
     `.overlay(… .strokeBorder(HUDColors.stroke, lineWidth: 1))` and `.shadow(color: .black.opacity(0.35), radius: 10,
     y: 3)`.
   - The preview pill is the same at height 30.
   - Keep the structure the comments describe: the capsule stays the middle child, and the glow sits in `.background`
     of the same view.
   - Put `.environment(\.colorScheme, .dark)` on `HUDView`'s body, so any system style used inside resolves to its dark
     variant.
2. **`CancelButton`.** Circle fill `HUDColors.control`, glyph `xmark` in `HUDColors.text`. No `textBackgroundColor`,
   no `Color.primary`.
3. **`SendButton`.**
   - Recording: circle fill `HUDColors.caret`, `arrow.up` in white.
   - Working: circle fill `HUDColors.control`, ring `HUDColors.caret` (2 pt, round caps, as now), `stop` in
     `HUDColors.text`.
4. **`Waveform`:** bars `HUDColors.voice`. **`WaveDots`:** `HUDColors.text`.
5. **`ModeBadge`:** fill `HUDColors.control`, text `HUDColors.text`, `.textStyle(.caption)` + semibold.
6. **Notices.**
   - `.noticeStyle()` text: `.textStyle(.body)` + `.fontWeight(.medium)`, `HUDColors.text`.
   - Glyphs:

     | Notice | Glyph colour |
     |---|---|
     | copied, savedToScratchpad | `HUDColors.textSecondary` |
     | learned | `HUDColors.voice` |
     | answer | `HUDColors.textSecondary` |
     | spending warning | `HUDColors.warning` |
     | spending reached | `HUDColors.danger` |
     | error | `HUDColors.warning` (keep `exclamationmark.triangle.fill`) |
   - The preview text: `.textStyle(.body)`, `HUDColors.text`.
7. **Glow (`Halftone`).** Stops top to bottom, as tokens `hud.glow.top`, `hud.glow.mid` and `hud.glow.bottom`:

   | Location | Colour |
   |---|---|
   | 0 | `#FFB020` (voice) |
   | 0.5 | `#FF7A40` |
   | 1 | `#FF3B5C` (caret) |

   Timing unchanged. With `Motion.reduced`, `RecordingGlow.start()` does nothing.
8. **Motion.** `HUDController.show`'s `withAnimation(.spring(duration: 0.32, bounce: 0.18))` becomes `Motion.emphasized`,
   or `nil` when `Motion.reduced`.
9. **Announcements.** In `HUDController.show(_:autoHideAfter:)`, after the phase is set:
   - if the phase is not `.hidden` and differs from the last *announced* phase, post
     `NSAccessibility.post(element: NSApp as Any, notification: .announcementRequested, userInfo: [.announcement: text,
     .priority: NSAccessibilityPriorityLevel.high.rawValue])`;
   - texts, all existing strings:

     | Phase | Text |
     |---|---|
     | recording | `L("录音中", "Recording")` |
     | working | `L("处理中", "Processing")` |
     | copied | `L("已复制到剪贴板", "Copied to clipboard")` |
     | savedToScratchpad | `L("已复制，并存进草稿本", "Copied, and saved to Scratchpad")` |
     | others | `phase.message` |
   - `finishWorking()` re-showing `.working` must not announce again;
   - add `var announcement: String?` on `HUDModel.Phase`.
10. **Accessibility labels.** The capsule gets `.accessibilityElement(children: .contain)` and
    `.accessibilityLabel("OpenTypeless")`. The buttons keep their labels.
11. Mark the file `// design-tokens: strict`. Glyph sizes use `IconSize` or carry `// token-exempt: icon`.

### Windows: `windows/src/OpenTypeless/UI/HudWindow.cs`, `HudGlow.cs`

1. **Surface.**
   - `_frame.RequestedTheme = ElementTheme.Dark` (in the constructor).
   - `_frame.Background = HudColors fill brush` (opaque); `_frame.CornerRadius = new CornerRadius(CornerDips)`.
   - When the capsule grows (preview, wrapped notice), the corner radius stays `CornerDips`, as the region does.
   - Replace `ActiveMicaBackdrop` with **no** backdrop (`SystemBackdrop = null`), or keep it under the opaque fill if
     removing it changes the window's transparency handling. Say which in the report.
   - The window region (`CreateRoundRectRgn`) is unchanged.
   - No hairline on Windows: the region cuts it unevenly.
   - `OnThemeChanged` no longer re-themes the backdrop. It still re-renders, because brushes are fetched in code.
2. **✕:** `CircleButton(..., HudColors control brush, Ui.Icon(Glyphs.Cancel, 10, HudColors text brush), …)`.
3. **↑:** fill `HudColors.Caret`, arrow white. **■:** fill `HudColors.Control`, `ProgressArc` in `HudColors.Caret`,
   the square's stroke `HudColors.Text`.
4. **`LevelBars.SetColor(HudColors.Voice)`;** wave dots `HudColors.Text`.
5. **`ModeBadge`, `Label`, `Notice`.**
   - `Label` / `Notice`: `TextRole.Body` + Medium weight, `HudColors.Text`.
   - Badge: `HudColors.Control` fill, `HudColors.Text` text, `TextRole.Caption` + SemiBold.
   - Glyph colours per the macOS table.
   - The preview `TextBlock`: `TextRole.Body`, `HudColors.Text`.
6. **`HudGlow.Shade`:** the same three stops as macOS, from the tokens. With `Motion.Reduced`, `Bloom` returns at once.
7. **Announcements.** In `HudController.Show`, on a newly shown non-hidden phase (the same rule as macOS):

   ```csharp
   var peer = FrameworkElementAutomationPeer.FromElement(_window.Content as FrameworkElement)
              ?? FrameworkElementAutomationPeer.CreatePeerForElement(...);
   peer.RaiseNotificationEvent(AutomationNotificationKind.Other,
       AutomationNotificationProcessing.ImportantMostRecent, text, "OpenTypeless.HUD");
   ```

   - Same texts. Put the text function next to `HudController.Message` as `Announcement(HudPhase)`.
   - Set `AutomationProperties.Name` of `_frame` to "OpenTypeless".
8. **Motion.** Any XAML transitions on the capsule respect `Motion.Reduced`.
9. Mark both files `// design-tokens: strict`.

### `docs/DESIGN.md` §UI

Rewrite the **HUD:** and **Working:** bullets to describe:
- the dark capsule and its colour roles;
- the glow's colours;
- the announcements;
- Reduce Motion.

Remove "Liquid Glass tinted with the accent colour", "a black circle", "an accent circle", "accent ring" and "cyan-blue
above, teal at the sides and yellow-green below".

## Constraints

- Behaviour unchanged: placement, click-through, timing, ring progress, notice wrapping, the preview's side.
- Same values on both platforms, apart from the macOS-only hairline and shadow, and the Windows opaque fill.
- No new strings. Every announcement text already exists; verify with `i18n/check.py`.
- Don't touch `UISnapshots.*` (WO-01) or `DesignSystem.*` beyond adding the glow tokens.

## Acceptance criteria (snapshots from CI; checked by eye and with a few pixel samples)

1. `mac/*/hud-recording.png` and `win/*/hud-recording.png`, **light and dark**:
   - a dark capsule (centre-left pixels ≈ `#18181B` ± 10 per channel; on macOS blended at 94 % over the gradient);
   - a visible ✕ (a lighter grey circle with a white glyph, **not** a blank disc);
   - amber bars (R > 230, 140 < G < 200, B < 90);
   - a crimson ↑ circle (≈ `#FF3B5C` ± 15) with a white arrow.

   The light and dark images of the same platform differ only in the backdrop.
2. `*/hud-working.png`: three white dots and a crimson ring segment round ■ (the snapshot sets the bar to 0.55).
3. `*/hud-error.png`: white wrapped text over the capsule, a yellow triangle, legible.
4. `*/hud-preview.png` / `hud-top.png`: a dark preview pill with white text, above or below the capsule.
5. The macOS `--live` run (if WO-01's live scenario works): the same look over the real desktop.
6. Grep:
   - no `glassEffect`, `textBackgroundColor`, `Color.accentColor` or `Tint.Accent` in `HUD.swift` / `HudWindow.cs`;
   - `announcementRequested` in `HUD.swift`, `RaiseNotificationEvent` in `HudWindow.cs`;
   - `Motion.reduced` / `Motion.Reduced` used in both glows;
   - both files carry `design-tokens: strict`, and `test_design_tokens.py` passes.
7. CI green; `dotnet test` and `i18n/check.py` pass.

## Expected score change

- E4 4.0 → 7.0
- F2 3.5 → 4.5 (announcements and Reduce Motion; WO-03 provides the floor)
- E1 +0.5 (the brand appears where the voice is)

## Files owned

- `macos/Sources/OpenTypeless/HUD.swift`
- `windows/src/OpenTypeless/UI/HudWindow.cs`
- `windows/src/OpenTypeless/UI/HudGlow.cs`
- `windows/src/OpenTypeless/Session/HudModel.cs` (only if the announcement helper belongs there)
- the glow token lines in `DesignSystem.swift` / `DesignSystem.cs`
- `docs/DESIGN.md` (the HUD and Working bullets)
