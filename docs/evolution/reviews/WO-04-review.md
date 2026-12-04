# WO-04 review: the capsule, under the owner's rescope

*Judge, 2026-12-04. Net diff `d448479..4e56c68` for `HUD.swift`, `HudWindow.cs` and `HudGlow.cs` (+128 / −21), plus
two `DESIGN.md` bullets and the report. Reviewed against the owner's decision: the capsule keeps its look, and the
order covers only defects, announcements, Reduce Motion and truthful snapshots. Snapshots for `4e56c68` are pending.*

## Verdict: ACCEPT-PENDING-SNAPSHOTS (code: no blocking defects)

- The redesign was backed out completely: the glow tokens, `DesignSystem.*` and the look descriptions in `DESIGN.md`
  are byte-identical to the base.
- PR #79's `DWMWCP_DONOTROUND` lines are intact.
- No new strings: "Recording", "Processing" and the notice texts already exist. `i18n/check.py` reports 0 problems.

## Findings

1. **The blank ✕: fixed correctly.**
   - The old pair was `Color.primary` (the glass's adaptive primary) and `textBackgroundColor` (an AppKit appearance
     colour). They resolve through different paths, which is how both came out white.
   - The new pair is `Brand.ink` / `Brand.onInk`. Both are dynamic on the same appearance, so the glyph always
     contrasts with its disc.
   - The intended look (black disc and white ✕ in light, the reverse in dark) is unchanged. WO-09 keeps `Brand.ink` as
     it is, so this pair is safe from the accent change.
2. **Ruling on the HudWindow.cs binding-note rows: accepted, rows closed.**
   - The note's concern was white on a full-strength near-white accent fill. In the Windows capsule the accent only
     appears in these places:
     - as 30 % and 18 % tints;
     - as a ring stroke;
     - as `AccentTextFill…` glyph colours on the capsule.
   - The ✕ was already the on-ink pairing (`Ui.Primary` with `TextOnAccentFillColorPrimaryBrush`).
   - The Worker's figures are consistent with phase A's samples, and with my W8: the ↑ circle is about `#5B5B5C` under
     a white arrow (6.8:1), and the mode badge is about 9:1.
   - In light mode the same tints sit on a light capsule under dark glyphs.
   - Under "keep the look", leaving these colours is correct. The snapshot check below must confirm the pixels are
     unchanged from phase A.
3. **Announcements: right on both platforms.**
   - They are announced once for each newly shown phase, reset when the capsule hides, and `finishWorking` /
     `FinishWorking` says nothing. The texts match across platforms.
   - macOS posts `announcementRequested` on the app at high priority.
   - Windows raises `RaiseNotificationEvent(…ImportantMostRecent…)` on the frame's peer, inside a try.
   - This can't be seen in a PNG. **Manual check required** before F2 counts in full (owner or Worker, once each):
     - VoiceOver: hear "Recording", then "Copied to clipboard".
     - Narrator: the same.
     - Also check that a spoken "Recording" over speakers isn't transcribed at the start of the dictation. The
       announcement plays as recording starts. If it is transcribed, say it after the start chime, or rely on the
       chime when VoiceOver is on.
4. **Reduce Motion: right.**
   - The glow is skipped (`RecordingGlow.start`, `HudGlow.Bloom`).
   - The spring, the preview fade and the bar easing are off.
   - The dots stay on the line, and the wave carries their opacity (0.3 → 1) on both platforms, with the same period
     and phase lag.
   - Windows reads `Motion.Reduced` once per render, not per level. That is correct for a WinRT `UISettings`.
5. **`design-tokens: strict` dropped for the HUD: accepted.** Making the files strict would move the Windows HUD's
   13 / 11 px text to the 14 / 12 px roles, which is a visible change the owner ruled out. The HUD files stay
   non-strict until a later order chooses to change its type.
6. **Interaction with WO-09 (for the WO-09 Worker, not a WO-04 defect).**
   - `HUD.swift` still uses `Color.accentColor` in four places: the glass tint (438), the ↑ circle and ring (593, 597)
     and the mode badge (776–777).
   - Today the accent is ink, so these are ink. Once WO-09 makes the dark system accent `#757579`, the dark badge text
     and ring would turn mid grey, and the look would change against the owner's decision.
   - WO-09 therefore takes those four lines and writes `Brand.ink`: the same pixels now, and stable afterwards. WO-04
     is merged, so `HUD.swift` is free. See the amendment in WO-09.

## Pending snapshots (CI for `4e56c68`): what I will check

| # | PNG | Must show (blocking: P1, P2) |
|---|---|---|
| P1 | `snapshots-macos-{arm64,x64}/en-light/hud-recording.png`, `hud-preview.png`, `hud-working.png` | The ✕ is a **dark disc with a light ✕** (disc sampled near `#2C2C30`), not a blank white disc. |
| P2 | `snapshots-macos-{arm64,x64}/en-dark/hud-recording.png` | A light disc (near `#E6E6EA`) with a dark ✕. Otherwise identical to phase A. |
| P3 | `snapshots-macos-arm64/en-{light,dark}-live/hud-recording.png` | A solid ink disc with a contrasting glyph. The rest of the glass capsule is as in phase A. |
| P4 | every other `hud-*.png`, macOS and `snapshots-windows-{x64,arm64}/*/hud-*.png` | **Unchanged** from `scratchpad/phaseA/`: the same look, colours and layout. A pixel diff beyond antialiasing is a regression against the owner's decision. |

## Re-score on ACCEPT
- **E4 4.0 → 5.0.** This counts:
  - the blank ✕ fixed;
  - PR #79's square shadow fixed on Windows 11;
  - the Windows capsule seen truthfully since WO-01.

  The owner's cap for this round, recorded in the scorecard, is 5.5. It is not reached because the macOS off-screen
  HUD still has no surface.
- **F2 4.0 → 4.75.** The announcements and Reduce Motion are both in code. The last +0.25 to 5.0 waits on the manual
  VoiceOver and Narrator check in finding 3.
- E1: no change.

## Final verdict: ACCEPT (CI `a868013`: macOS run 47271604027, Windows run 47271606614, both green)

| Check | Result |
|---|---|
| P1 | ✔ The light ✕ disc is `#2C2C30` on arm64 and `#303033` on x64, with a light glyph, in `hud-recording`, `hud-preview`, `hud-top` and `hud-working`. It is no longer a blank white disc. |
| P2 | ✔ The dark disc is `#E6E6EA` with a dark glyph. |
| P3 | Not judged: this build predates WO-09, so the live captures are from inactive windows. It is not blocking; I'll look at it on the `2a41118` run. |
| P4 | ✔ I pixel-diffed against phase A, counting a pixel as changed when the difference exceeds 24. On macOS, every changed pixel lies inside the ✕ (x 138–163), except in `hud-working`, where the moving dots also differ by animation phase. `copied`, `error`, `learned` and `spending` don't change at all. On Windows nothing changes, apart from the working dots' phase. The look the owner chose is kept. |

Re-score: **E4 4.0 → 5.0, F2 4.0 → 4.75**, as stated above. The manual VoiceOver / Narrator check, including that the
spoken "Recording" isn't transcribed, moves to round 2. **It doesn't block the release.**
