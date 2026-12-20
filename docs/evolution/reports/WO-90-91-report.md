# WO-90 / WO-91 report: the Ask card's whole question, reading counts, and no new cut lines

Branch `claude/wo-90`, based on 3.9.0 (`c890cb40`, judge 15a). Version impact: **patch** (3.9.1, with WO-89 and
WO-92). Swift and WinUI were not built here: CI builds them. The cores are tested on Linux. `Prompts.swift`/`Prompts.cs`,
`AudioRecorder*`, `scripts/readme_images.py`, `HUD.swift`/`HudWindow.cs` and WO-89/92's files (`SettingsFile.swift`,
`GeneralPage.cs`, `FolderSync*`, `KeptVersions*`, `SyncFolder*`) are untouched.

## WO-90: the Ask card

1. **The whole question (15a MF-2).** The question wraps to 2 lines (macOS `lineLimit(2)` +
   `fixedSize(vertical)`; Windows `TextWrapping.Wrap`, `MaxLines = 2`). "Esc to close" is no longer words in the
   header. It's the Shortcut page's small keycap, `esc` (macOS `KeyCap`) or `Esc` (Windows `KeyCaps`, as the Shortcut
   page's legend writes it), left of ✕. "Esc to close" is its tooltip and its VoiceOver/Narrator name. The question is
   no longer `TrimAudit.Expected` on Windows, and on macOS it now carries the fit probe (not expected). A cut question
   is reported, and the new CI gate fails on it. It's 48 characters, which needs 2 lines in about 280 pt, so it should
   fit. Only the CI pictures can prove that.
   - Not done as written: "a question over 2 lines is an expected cut, and only that one". The probe can't mark
     only a cut past 2 lines as expected. So the question is unexpected whenever it's cut. The samples fit, so no
     picture is affected.
2. **Scrolling counts (SF-4).** `AskCardDismissal.activity(at:)` / `Activity(time)` restarts the idle clock like a
   click inside. It only works while the whole answer shows, and it never closes the card. Two new shared cases are
   in `testdata/ask-dismiss-cases.json` (a scroll at 90 s and 200 s moves the deadline to 320 s; a scroll while
   answering, or with no card, does nothing). Both test projects run them (the `"scroll"` event).
   - macOS feeds it from the local monitor, `.scrollWheel` with `event.window === panel`. The global monitor doesn't
     watch scrolls: a scroll over the card goes to its own panel.
   - Windows: the low-level mouse hook now also passes `WM_MOUSEWHEEL`/`WM_MOUSEHWHEEL` while the card is watched, as
     `CardInput(…, IsWheel: true)`, observe-only. `AskCardController.Observe` counts it when the point is in the card's
     window rectangle.
3. **A streaming answer follows its end.**
   - macOS: `ScrollPosition` + `onScrollGeometryChange`. When the answer changes and some of it was already shown,
     it scrolls to the bottom edge, unless the user scrolled up. "Scrolled up" means the offset went back while the
     content and the box stayed the same height. Coming back to the end starts following again. An answer that
     arrives whole still starts at its top. `hud-answer-long`'s `showsEnd` is unchanged, because the position starts
     unset (`ScrollPosition(idType:)`).
   - Windows does the same with `ScrollViewer.ViewChanged` and `ChangeView` (`FollowScrolled`, `_hasAnswer`).
4. **History's Answer section (SF-5)** draws the answer the way the card does.
   - macOS: `AskCardView.styled(answer, style: .reading)`. Windows: `AskCardWindow.ShowStyled(block, answer)`, the
     card's own code, now static.
   - The command line is monospaced, and "--hard" stays whole (word joiners).
   - **Change:** the answer is no longer selectable, as on the card. The drawn text carries U+2060 joiners, and a
     selection would copy them into a terminal (`git reset --⁠soft` fails). Instead there's a small **Copy** link
     beside the "Answer" heading that copies the raw answer. Its accessible name is "Copy answer", a new string with
     8 translations. If the judge would rather keep selection, Windows could strip the joiners in
     `TextBlock.CopyingToClipboard`. macOS has no clean hook for that.
5. **Insert on macOS dark (SF-8).** `pr-109/macos/en-dark-live/hud-answer.png` (the live run already captured it, in
   a plain window) shows Insert grey, like Copy. So Insert now uses the app's own `InkButtonStyle(prominent: true,
   large: false)` (an ink fill, independent of the key state) instead of `.borderedProminent`.
   - New picture: `hud-answer-live.png`, macOS live run only (`captureLiveAnswer`). It's the real `AskCardController`
     panel (non-activating, never key) over the desktop. It's best effort, like `hud-glass.png`.
   - `check_snapshots.inventory(live=True)`, `test_checks.py` (live inventory 43 → 44) and the summary text know it.

## WO-91: no cut lines

- **de/fr text (MF-3).** These are shorter now, keeping the meaning. Only 4 languages are pictured, so es/pt/ru were
  shortened by length against the cut de/fr lines.
  - `Shares vocabulary, snippets and app settings with your other computers. No keys.`:
    - de "Teilt Vokabular, Textbausteine und App-Einstellungen. Ohne Schlüssel."
    - fr "Partage le vocabulaire, les extraits et les réglages des apps. Sans clés."
    - es, pt and ru the same way (pt was 114 characters).
  - `Hold and ask a question; the answer shows above the capsule`:
    - de "Halten und fragen; die Antwort erscheint über der Kapsel"
    - fr "Maintenez et demandez ; réponse au-dessus de la capsule"
    - es and pt shorter too.
  - ja, ko and zh are untouched. They are CJK and short. WO-89 owns any rewrite of the sync row's other lines.
- **Scratchpad (SF-9).** The unexpected "Send the weekly update…" is the note's **title** (its whole first line, 2
  lines at most), not the preview line. The preview was already tagged expected. The title is now tagged expected on
  both apps (`fitProbe(…, expected: true)`, `TrimAudit.Expected(title)`): past 2 lines, it's a preview of a
  paragraph.
- **The gate.**
  - `scripts/ci/trim_baseline.py <out> macos|windows` fetches the ci-screenshots branch's tree only
    (`--depth 1 --filter=blob:none`; the branch is about 970 MB). It then writes each scenario's `trimmed.txt` and
    `wordbreaks.txt` from the base branch's folder (`GITHUB_BASE_REF`, else `main`; `TRIM_BASELINE_FOLDER`
    overrides). It never fails: with no baseline, the gate passes, as on a first run.
  - `run_snapshots.py --baseline <out>` calls `check_snapshots.new_cut_errors` per off-screen scenario. A cut that's
    new against the baseline fails the run. That's an unexpected `trimmed.txt` line, or any `wordbreaks.txt` line,
    keyed by (picture, text). The error names the scenario, the picture and the text. Each failure is listed under
    "New cut lines (WO-91)" in the summary.
  - `scripts/ci/trim-allow.txt`: picture, text and reason, tab-separated, `fnmatch` patterns. A line with no reason is
    an error. It's empty for now.
  - `check_snapshots.py --baseline` does the same for one folder.
  - `macos.yml` and `windows.yml` call both scripts.
  - Tests (`CutGateChecks`, 7 cases): a new trim fails, naming the picture and text; one already there or `expected`
    passes; a new word break fails; an allowed one passes, and a line with no reason is refused; with no baseline or
    no file, it passes; the base folder is picked in order; and through `run_snapshots.main`, a new cut fails the
    run and is listed in the summary.
- **Do today's pictures pass the gate?** I ran `new_cut_errors` on every `pr-109` scenario against today's `main`
  folder (now `22551510`, 3.9.0) for both platforms: 0 new cuts. This branch only removes cuts: the de/fr lines, the
  Scratchpad title, and the Windows Ask question. The one cut it could add is the question on macOS, which is newly
  probed, if it needed 3 lines. The sync-row cuts (`general-sync-*`) are already in the baseline, so they don't fail.
  WO-89 removes them. Any new cut WO-89 makes would fail, as it should.

## Tests

- `dotnet test windows/tests/TypelessCore.Tests`: 704 passed, 9 skipped, 0 failed. The shared dismissal file has the
  two new cases.
- `python3 i18n/check.py`: 994 strings, 0 problems. `TranslationsJSON.swift` was regenerated.
- `python3 scripts/ci/test_design_tokens.py`: OK.
- `cd scripts/ci && python3 -m unittest discover -p 'test_*.py'`: 128 tests, OK.

## Risks

- Swift and WinUI are unbuilt here. On macOS, watch `ScrollPosition(idType: Int.self)` and `.scrollPosition` alongside
  `defaultScrollAnchor`: if the position overrides the anchor, `hud-answer-long.png` would show the top. Watch
  `onScrollGeometryChange`'s closure isolation and `KeyCap` in a `.firstTextBaseline` HStack. On Windows, watch
  `CardInput`'s new optional parameter and the `reader` pattern variable (named apart from `card`/`onClick` in
  `MouseProc`).
- The gate compares the macOS x64 and Windows arm64 runs with the pictures pushed from macOS arm64 and Windows x64. If a
  runner's fonts differ, a cut could show on one only. If that happens, allow it in `trim-allow.txt` with the reason.
- The baseline is the `main` folder as last pushed. If a merge's push run hasn't finished, a PR is compared with older
  pictures. That can only make it stricter about cuts that were fixed meanwhile, and they would be gone anyway.
- History's answer is no longer selectable (see 4 above).
