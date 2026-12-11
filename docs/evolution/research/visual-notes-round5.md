# Visual notes after round 5: the ten most visible weaknesses

*Judge, 2026-12-11, from CI 48892889535 (PR #88, `cf95c69`), compared with `pr-87/`. Paths are relative to the CI
pictures: `macos/` (Apple silicon, offscreen plus `*-live`) and `windows/` (x64). Weaknesses are ranked by how often a
user sees them × how much they hurt, kept to what fits a dictation utility. They are input for round 6's planning, not
work orders. Round 4's items 1, 2, 3, 5 and 8 are no longer visible; the ones still visible are carried forward.*

| # | Weakness | Where it shows | Suggested direction |
|---:|---|---|---|
| 1 | **Windows CJK headings still mix weights character by character** (carried from round 4, item 4): in 历史记录, 史 is bold and the rest is light, and 按住 / 说话 differ on Home. Every Chinese Windows user sees it on every page title. | `windows/zh-light/settings-zh-history.png`, `windows/zh-light/narrow-zh-home.png`, `windows/zh-dark/settings-zh-providers.png` | An explicit `FontFamily` fallback for zh, ja and ko (for example "Segoe UI Variable Display, Microsoft YaHei UI"), at a weight YaHei UI has. Verify on a retail PC first. |
| 2 | **The macOS pinned page title slices scrolled content** (carried from round 4, item 10). It is now seen on every landing: "General" sits on a flat cut through "Open at login". | `macos/en-light/landed-en.png`, `macos/en-dark/landed-en.png`, `macos/de-dark/bottom-de-general.png` | Add a live `bottom-*` or `landed-*` capture. If the cut is real, add a hairline or the system scroll-edge effect under the title once the page has scrolled. |
| 3 | **Recent rows' long time stamps** ("Yesterday 9:04 PM") take about 30 % of a one-line row, so the dictation itself is cut short. | `macos/en-light-used/popover-en.png`, `windows/en-light-used/popover-en.png` | Show only the time for today and yesterday under a small group label, or use a short relative form ("Yest."). The stamp stays tertiary and right-aligned. |
| 4 | **The Windows search popup is only the pane's width** (about 200 px), so "Keep microphone ready" and "Allgemein › Berechtigungen" wrap to two lines. macOS shows the same results on one line each. | `windows/en-light/search-en.png`, `windows/de-dark/search-de.png`; compare `macos/en-light/search-en.png` | Give the `AutoSuggestBox` popup a minimum width (for example 320 DIP), or put the path on one line with ellipsis truncation. |
| 5 | **The macOS search query looks fainter than its placeholder**: the typed "Mic" measures 189, the placeholder "Search" 128. This may be the offscreen field drawing inactive. | `macos/en-light/search-en.png`; compare `macos/en-light/landed-en.png`, `macos/en-light-live/settings-en-general.png` | Add `search-en` to the `--live` run. If it is real, give the field `labelColor` text while it has focus. |
| 6 | **Dark mode's amber still goes muddy** (carried from round 4, item 9): the 30-day bars and the low heatmap levels read brown on grey. | `macos/en-dark/settings-en-home.png`, `windows/de-dark/narrow-de-home.png` | In dark, mix the lower levels toward a lighter amber rather than toward the card colour, and check at least 3:1 against the card. |
| 7 | **The Windows Scratchpad's sidebar starts with a lone "+"** on a band about 40 DIP high, now that the heading moved into the title bar. It reads as an unfinished toolbar. | `windows/en-light/scratchpad-en.png`; compare `macos/en-light/scratchpad-en.png` | Put "New note" with its icon as the list's first row, or move "+" into the title bar's content area. |
| 8 | **The top of the macOS sidebar has three left edges**: the search field at x≈15, the page icons at x≈22, and the app name in between. | `macos/en-light/settings-en-general.png`, `macos/en-light-live/settings-en-general.png` | Align the field's leading edge with the selection capsule's, as System Settings does. |
| 9 | **The monograms are generic, and Windows Providers is long** (carried from round 4, items 6 and 7): O stands for OpenRouter, OpenAI and Ollama, and Windows stacks about 17 cards. | `windows/en-light/settings-en-providers.png`, `windows/en-light/bottom-en-providers.png`, `macos/de-light/onboarding-de-2.png` | Draw monochrome provider marks (not logos) or tint each provider. On Windows, use one card per group with divided rows. |
| 10 | **The popover's keycap is cramped**: the gap after "Right Alt" went from 6 to 4, and in Windows dark the keycap has no visible edge. | `windows/en-dark/popover-en.png`, `macos/en-light/popover-en.png`; compare `pr-87/` | Use `Space.s` (8) after the keycap, and a 1-px stroke at the divider colour in dark. |

## Also seen (smaller, or CI rather than the app)

- **The landing highlight on Windows** leaves a one-pixel notch at the card's bottom-right corner
  (`windows/en-light/landed-en.png`, enlarged near 905,371).
- **About** has icons on Windows rows (code, list, message) and none on macOS (`*/de-dark/bottom-de-general.png`).
  This is acceptable as platform convention, but the macOS rows look bare beside the iconed sections above them.
- **Light panels without data** grew 2–4 px against `pr-87` (the new rhythm). This is harmless.
- **macOS onboarding: the "Auf dem Gerät" tile** fills its tile edge to edge in German (`macos/de-light/onboarding-de-2.png`).
  It is not clipped, but it is the tightest text in onboarding.
- **CI truthfulness:**
  - The Windows `landed-*` shows the search box focused, because the search capture runs just before it.
  - The macOS `landed-*` is pixel-equal to `bottom-*-general` apart from the highlight, so it doesn't prove the scroll
    (WO-22 should-fix 1).
  - Neither platform pictures the new secondary-click menus, the processing ring in the menu bar or tray, or the
    Windows flyout's rise.
