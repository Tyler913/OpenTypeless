# Round 11b judge: Vocabulary & Style, Apps ("quiet sheet", after the 11a fixes)

Build judged: `r11b/pr-95` (SOURCE: commit 3176c9b, run 50483187703). It includes the `claude/r11-fixsa` merge (3df20d6) and both "one left edge" commits (ae26500, 359c1a4).

Pictures read:
- Style and Apps `settings-*`, `bottom-*`, `narrow-*` and `wide-*` in en-light, en-dark, de-light, de-dark and zh-light, on both platforms.
- The macOS live shots (en-dark-live, en-light-used-live).
- The 11a twins in `r11shots/pr-95` and the 2.15.0 baseline in `shots/pr-92`.

I measured placeholder and text brightness with PIL on the same boxes in the 11a and 11b pictures. As in 11a, I judged macOS title placement on the live shots, because the non-live CI pictures have no title bar.

## Scores (2.15.0 → 11a → 11b)

| Page | Platform | Looks | Usability | Verdict |
|---|---|---|---|---|
| Vocabulary & Style | macOS | 7.0 → 7.5 → **8.0** | 7.0 → 7.5 → **8.0** | Every 11a item on macOS landed except the Export chevron. KEEP |
| Vocabulary & Style | Windows | 6.5 → 7.0 → **7.5** | 6.5 → 7.0 → **7.0** | The layout fixes landed, but empty fields still read as filled in dark mode (S1 not fixed) |
| Apps | macOS | 7.5 → 8.0 → **8.5** | 7.5 → 7.5 → **8.0** | A1, A2 and A3 are fixed. The best page of the redesign. KEEP |
| Apps | Windows | 7.0 → 7.5 → **8.0** | 7.0 → 7.5 → **7.5** | Close parity, apart from the same dark placeholder |

## 11a must-fixes: status

- **S1, Windows dark placeholders nearly white: NOT FIXED in the pictures.** Commit f0ce3d4 adds the `TextControlPlaceholderForeground*` keys to `Sheet.PageResources()`, but the pixels are the same as in 11a:
  - `windows/en-dark/settings-en-style.png`, "Add a term" (box 300,140–380,156): max 205 in both 11a and 11b.
  - `windows/en-dark/bottom-en-style.png`, "Your own rules…" (284,383–530,398): max 205.
  - `windows/en-dark/bottom-en-apps.png`, "e.g. "Use a more formal tone"" (299,194–480,208): max 205 in both builds.
  - For comparison: typed text and row titles are 237, and macOS draws its prompt at 154 (`macos/en-dark/bottom-en-style.png`).

  Light is unchanged too (min 91 in both builds). That is acceptable, but it shows the new keys aren't reaching the field. See the must-fix below.
- **S2, Light and Standard had the same example: FIXED.** `strengthSampleStandard` / `StrengthSampleStandard` now exist on both platforms, and each level shows its own sentence:
  - Light: "So I think…"
  - Standard: "I think…"
  - Polished: "…ship it on Friday."

  The raw sample now starts "um so I", and the diff is "~~um so~~ I think we should~~, uh,~~ ship it Friday." with no stutter. German shows "~~ähm, also~~ Ich denke…", so a change of case alone now counts as kept (`de-dark/bottom-de-style.png`, `windows/de-light/bottom-de-style.png`).
- **A1, scroller track in the empty Apps note on macOS: FIXED.** `macos/en-dark-live/settings-en-apps.png` shows a clean box. Apps now uses `NoteEditor` (`AppsPage.swift` l.424), and the text inset matches Style's at 13 pt on both pages.
- **A2, "Add app" ended in ⌄: FIXED.** On both platforms the row has no chevron, and the "+" tile is its only cue. Now ⌄ always means open and › means closed.
- **A3, the title jumped at wide sizes: FIXED.** In `macos/en-light/wide-en-apps.png` and `wide-en-style.png` both titles and both left edges sit at x 455. The single column is now aligned to the frame's leading edge.
  - The cost: Apps uses about 640 of the window's width and leaves the right side empty at 1600. That is acceptable, because the edges stay steady from page to page.
  - Windows' wide shot is clamped at 1028 and shows one column at x 273, the same as the other pages.

## What works (new since 11a)

- **The term ✕ is now faintly visible at rest on both platforms** (11a nice-to-have 6, commit 1031893). The vocabulary rows no longer read as an empty table, and the row's only control can be found without hovering.
- **The empty clean-up preferences field is 40 tall on both platforms** (11a nice-to-have 1). The blank lines under the hint are gone, and the Clean-up preferences section now sits tight above its three chips.
- **The segmented control has one look.** In light mode, macOS now draws the selected segment as a white raised pill on the grey track (`macos/en-light/wide-en-style.png`, `zh-light/settings-zh-style.png`), the same as Windows. In German, "Ausgefeilt" has room on both platforms.
- Hairlines, the left edge, the 16-pt fold indent, the switches and the right edge of the pop-ups are all still on spec. German, French and Chinese show no truncation on either page (`windows/de-dark/settings-de-apps.png`: "Standard (Automatisch erkennen)" and "Eigene Vorlieben für die Bereinigung" fit).

## MUST-FIX

**S1 (still open). Windows dark mode: field placeholders at 205, close to the 237 of typed text.** Pictures: the three listed above, plus `de-dark` ("Begriff hinzufügen").
- An empty Add-a-term field, an empty clean-up preferences field and an empty per-app note all look filled in.
- This is the third round running (9c S2, 11a S1).
- Likely cause: in WinUI 3, the TextBox template draws the placeholder with `{Binding PlaceholderForeground, …, TargetNullValue={ThemeResource TextControlPlaceholderForeground}}`. That fallback doesn't pick up an override in a merged ThemeDictionary on the page, so the lightweight-styling keys that work for the fill and border have no effect here.
- **Fix:** set the property itself rather than the resource key. Add an implicit `Style` for `TextBox` (and `AutoSuggestBox`, if used) to `Sheet.PageResources()` in `windows/src/OpenTypeless/UI/DesignSystem.cs` with a `Setter` for `TextBox.PlaceholderForegroundProperty` = the theme's `Sheet.Secondary` brush. Or set `PlaceholderForeground = Sheet.SecondaryBrush` in each place that builds a sheet field:
  - `StylePage.cs` `_addTerm` (l.28)
  - the NoteEditor twin (~l.1014)
  - `SheetBox`
  - the snippet fields (l.911/917)
  - `AppsPage.cs`'s note

  `_addTerm` isn't wrapped in `SheetBox`, so the implicit style is the safer route. Re-measure afterwards: dark should be about 154, and light about 107.

Nothing else on these two pages counts as a defect.

## Nice-to-haves

1. **macOS Export still shows no chevron (11a nice-to-have 4: the fix didn't take).** Commit 9bb1aa2 adds `.menuIndicator(.visible)`, but neither `macos/en-light/wide-en-style.png` nor the live `en-light-used-live/settings-en-style.png` draws one. With the sheet's custom button style on a `Menu`, the indicator isn't drawn. Windows shows its ⌄ (`windows/en-light/wide-en-style.png`).
   - Fix in `StylePage.swift` ~l.120: put an explicit small `chevron.down` (secondary, the size of `SheetPopUp`'s) in the label, or build Export with `SheetPopUp`.
2. **The per-app note doesn't collapse.** On Apps, the empty "Clean-up preferences for this app" box is about 75 tall on both platforms (`settings-en-apps.png`). Style's empty field is 40. Pass `collapsedHeight: 40` in `AppsPage.swift` l.424 and in the `AppsPage.cs` twin, so the open fold is shorter and the two fields match.
3. **Placeholder quotes differ.** Windows shows straight quotes in the per-app placeholder (`e.g. "Use a more formal tone"`), and macOS shows curly ones (“…”). Use the curly ones on Windows too.
4. **Light and Standard examples are still close.** They differ only by "So". That is fine now, but a Light that keeps one more filler ("So I think we should, uh, ship it Friday." → only "um" dropped) would make the scale read more clearly. Optional.
5. These 11a nice-to-haves are still open (taste, not defects):
   - 2: fold Writing style into AI clean-up.
   - 3: Translation's switch before its keycap row.
   - 7: Settings search reveals the hover "?" tips.
6. **Apps at 1600.** If the empty right side starts to bother anyone, the later option is two columns from 860 (profiles left, Recommended settings right). It isn't needed for 2.16.0.

## Settings check

Nothing was lost since 11a. Style still has:
- Vocabulary: add, remove (now visible at rest), Import, and Export with both formats.
- Spelling: both switches.
- Snippets.
- AI clean-up strength, with the example.
- Writing style.
- Clean-up preferences, with the 3 chips.
- Translation.

Apps still has:
- Add app.
- Per app: clean-up, Return/Enter, spoken language, layout, note, bundle ID or exe, and Remove.
- Recommended settings, with its 3 categories.

There is still no picture of Writing style on, Translation on, learned terms, a snippet list or an empty Apps page.

## Keep or redo

- **Vocabulary & Style: KEEP.** On Windows, with S1 really fixed (verify by pixel), it reaches 8 / 7.5–8.
- **Apps: KEEP.** It is ready on macOS. On Windows it needs only S1.
