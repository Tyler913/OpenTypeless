# WO-10 review: the tail fix

*Judge, 2026-12-04. Commit `a1053fc` (done as written; the optional item 7 was skipped), checked on PR CI
`a8dac19` (run 47274437533), all green.*

## Verdict: ACCEPT

| Acceptance | Result |
|---|---|
| 1. The accent grep is empty | ✔ `accentColor` and `tint: .tint` no longer appear in `macos/Sources/OpenTypeless`. |
| 2. `hud-learned` matches `a868013`; other HUD pictures are unchanged | ✔ The dark "learned" glyph is `#E6E6EA` again. In every HUD picture, on all four builds, the only pixels that differ from `a868013` are the working dots' animation phase. |
| 3. Windows de step 2 | ✔ The fix is accepted, with one note. The card is complete on x64 and arm64, and the two pictures are identical. The caption is inside the `ScrollViewer`, so it is reachable rather than visible: this is the round-2 note in WO-07's review. en is better and zh unchanged. |
| 4. CI and checks | ✔ CI is all green. `dotnet` 539 / 7, `i18n` 0 problems, the design tokens and `scripts/ci` all pass. |

Round 2 also keeps item 7: line the sidebar logo up with the row icons.
