# WO-66 report: round 13c SF-10 leftovers (trimmed de/fr text, Check now, macOS fit report, HUD glass)

Branch `claude/wo-66`, based on `fd1c27d5` (3.3.0, with WO-59's `hud-nosound`). Version impact: **minor**. It is UI
touch-up work plus a new report, so the owner's rule ("UI 修修补补 = 中版本") puts it there. There's no feature change.

## What changed

| Item | Change | Files |
|---|---|---|
| (a) Apps, Windows de/fr | The second line of an Apps row now wraps to **two lines** before it trims. This covers the add row's "Eigene Einstellungen für eine App, etwa sofort senden in Slack" and a profile's summary ("Bereinigung: Normal · English · Eigene Vorlieben für die Bereinigung"). macOS already wrapped the add row. Its profile summary was cut at one line too ("Eigene Vorlieben für…" in `macos/de-light/default-de-apps.png`), so it now takes two lines there as well. | `windows/…/UI/Pages/AppsPage.cs` `RowContent`, `macos/…/AppsPage.swift` `AppProfileRow` |
| (a) Panel tile caption | "Während du spr…" / "Pendant que vo…" (both apps). The caption may now take a second line, and the row grows with it. The translation is also shorter: de **"Beim Sprechen"**, fr **"En parlant"**. I think the short form is clearly better: it means the same, and Live preview's title already takes two lines in fr, so otherwise the tile would have four. The same string is Home's Live preview caption. | `PopoverWindow.cs` `ModeTile`, `MenuPopover.swift` `PanelModeTileFace`, `i18n/strings.json` (+ regenerated `TranslationsJSON.swift`) |
| (a) Panel live line, Windows | "0:07 · Loslassen zum Beenden · Esc bricht ab", "0:07 · Relâchez pour terminer · Échap pou…" and "Appuyez une fois pour les mains libres · Échap pour annuler" now wrap to two lines before trimming. macOS fits them because its line shrinks to 80 % (`minimumScaleFactor`), which WinUI can't do. | `PopoverWindow.cs` `StatusModule` |
| (b) Check now | On both apps it's now a **bordered button**, the same as Download… and Restart to update, which take its place in the other phases. It was a text link sitting right next to the switch, so it read as the switch's label. On Windows the row's trailing gap is now `Sheet.ControlGap` (10), as on macOS (it was 8). The link style's doc comments now cite "Show log" as their example. | both `GeneralPage`s, both `DesignSystem` doc comments |
| (c) macOS fit report | **Done**, see below. The run writes `trimmed.txt` and `wordbreaks.txt` in each off-screen macOS scenario, in the Windows format. `run_snapshots.py` lists them under "Trimmed text (macOS, report only)" and "Broken inside a word (macOS, report only)". | new `macos/…/FitProbe.swift`, probes in `DesignSystem.swift` (`CardRow` sheet and card rows), `MenuPopover.swift`, `Components.swift` (`ModeTile`), `AppsPage.swift`; `UISnapshots.swift`; `scripts/ci/run_snapshots.py`, `test_checks.py` |
| (d) HUD glass | **Done (live run, best effort).** Live scenarios now also write `hud-glass.png`. The HUD is in a real borderless window at the screen's centre, over a borderless backdrop window holding the off-screen HUD pictures' gradient with lines of black and white text. It's captured with `CGWindowListCreateImage` (window + everything below it, cropped to the window's frame), so the window server's glass blurs real content. If the picture can't be taken, it's left out and reported missing under "Live (best effort)". The existing `hud-*` pictures, live and off-screen, go through the same code as before. Their model state is set the same way, and `hud-nosound` sets all of its own state. | `UISnapshots.swift` (`captureLiveGlass`, `capture(_:to:below:)`), `check_snapshots.py` (live inventory), `run_snapshots.py` (summary text), `test_checks.py` |

### How the macOS report works (c)

SwiftUI doesn't say whether a `Text` was truncated. An `NSHostingView`'s accessibility elements give frames but no
font or line limit, so they can't tell. I used SwiftUI's own measurement instead, the way `RowLayout` already measures
row titles with hidden probe texts:

- `.fitProbe(text, style)` does nothing unless `FitProbe.recording` is set. Only `UISnapshots.run` sets it, for
  off-screen runs and not for `--live` or `--flicker`. So the app itself never lays out anything extra.
- While recording, the text is wrapped in `FitProbeLayout`. The first subview is the text itself, and its size,
  spacing and both axes' alignment guides are passed through unchanged, so the picture doesn't change. Two hidden
  copies follow: the whole text with no line limit, and its widest word (`RowFit.widestWord`) on one line, both in the
  text's style.
- In `placeSubviews` the layout records the frame the text got, the height the whole text needs at that width, and
  the word's width. A text is **trimmed** if it needs more than 6 pt more height than its frame (half a caption line,
  so rounding never counts). It is **broken** if its widest word is wider than the frame (`RowFit.breaksWord`, the
  same rule as Windows' `wordbreaks.txt`).
- Each entry lives as long as its view: a `@State` token removes it on deinit. Entries are cleared before each new
  hosting view (`save`, `captureLanded`), and every `writeBitmap` audits the picture it just wrote.

Limits: only probed texts are checked. These are settings rows' titles and descriptions, the panel's mode tiles,
Home's mode tiles, and the Apps rows. That covers every case the judges have found so far ("Bereinigun / g", the tile
captions, the Apps lines). Live pictures aren't audited.

## Tests run here

- `python3 i18n/check.py`: 901 strings, 0 problems. It regenerated `TranslationsJSON.swift`, which is committed.
- `python3 scripts/ci/test_design_tokens.py`: OK.
- `(cd scripts/ci && python3 -m unittest discover -p 'test_*.py')`: 118 tests OK. New test:
  `test_macos_trimmed_and_broken_texts_are_reported_only`. The live inventory tests now expect `hud-glass.png` (41
  pictures).
- `dotnet test windows/tests/TypelessCore.Tests`: 651 passed, 9 skipped, 0 failed.
- Swift and WinUI weren't built here.

## Build risks

- Swift `FitProbe.swift`: `Layout` conformance with `explicitAlignment` for both axes and `spacing`. The statics are
  `nonisolated(unsafe)`, as in `AppLog` and `UISnapshots`. The token's `deinit` uses a private static of the enclosing
  enum. `fitProbe` is an `@ViewBuilder` if/else that returns `modifier(…)` or `self`. Closures use `self.` explicitly.
- Swift `captureLiveGlass`: `ForEach(0..<6)` with `textStyle` on a ternary. The capture uses the existing
  `CGWindowListCreateImage` pointer with options `(1 << 3) | (1 << 2)` and explicit bounds. If the CI display is
  Retina, the picture is 2× (check_snapshots doesn't check the HUD pictures' sizes).
- WinUI: only `TextWrapping`/`MaxLines` on existing text blocks, and a plain `Button` in place of `Sheet.Link`.
- Pictures to check: Windows `{de,fr}-*/default-*-apps.png` (two-line lines, no "…"), Windows and macOS
  `popover-{de,fr}*.png` (caption "Beim Sprechen"/"En parlant", the live line on two lines on Windows),
  `*/default-*-general.png` (Check now bordered, with a clear gap), `macos/en-*-live/hud-glass.png`. Both `trimmed.txt`
  sections should no longer list the Apps and panel texts above. The macOS one is new, so read its first run with
  care: if it lists texts that look whole in the picture, the 6 pt threshold or a probe site is wrong. Report those.
- If the probe changed any off-screen macOS picture at all (it shouldn't), compare `default-*-general.png` with pr-101
  pixel for pixel, apart from Check now.
