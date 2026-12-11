# Visual notes after round 4: the ten most visible weaknesses

*Judge, 2026-12-11, from CI 48875746168 (PR #87, `ab2bac0`). Paths are relative to the CI pictures: `macos/` (Apple
silicon, offscreen plus `*-live`) and `windows/` (x64). These are the faults a designer would see first, ranked by how
often a user sees them × how much they hurt. They are input for the next round's planning, not work orders.*

| # | Weakness | Where it shows | Suggested direction |
|---:|---|---|---|
| 1 | **Windows History is icon-only at the default window size** in en/zh/de/fr. That leaves four unlabelled buttons and about 115 DIP of empty row before Delete. macOS keeps Copy and Re-transcribe labelled at the same size. | `windows/en-dark/settings-en-history.png`, `windows/fr-dark/settings-fr-history.png`; compare `macos/en-dark/settings-en-history.png` | Tighter labelled-button padding, or a shorter tier-2 label ("Redo"), so the default size lands in tier 2. |
| 2 | **Windows, light: the monogram tile is invisible.** `ControlFillColorSecondaryBrush` measures 250 on a card of 251, so every provider and app is a bare letter. | `windows/en-light/settings-en-providers.png`, `windows/de-light/bottom-de-providers.png`, `windows/en-light/settings-en-apps.png` | Text-primary brush at 8 %, or `SubtleFillColorSecondaryBrush`, matching macOS. This is WO-19's R1. |
| 3 | **macOS link rows are a raw stack**: no dividers, no row padding, rows flush with the disclosure chevron, and the copy buttons are bare glyphs. It is the least finished block in the settings window. | `macos/en-light/bottom-en-shortcut.png`, `macos/de-dark/bottom-de-shortcut.png` | `CardDivider` between rows, `CardRow` padding, content inset to the label, small bordered copy buttons. This is WO-19's R2. |
| 4 | **Windows CJK headings mix weights character by character**: "历史记录" has 史 bold and the rest light, "服务商" has 务 light, and "还没有听写记录" also mixes. The cause looks like per-glyph font fallback for the semibold title style. It may be the runner's fonts, so verify on a retail Windows 11 PC. | `windows/zh-light/settings-zh-history.png`, `windows/zh-dark/settings-zh-providers.png` | Give zh, ja and ko text an explicit `FontFamily` fallback ("Segoe UI Variable Display, Microsoft YaHei UI" and the like), with a weight YaHei UI has. |
| 5 | **The Windows onboarding footer touches the bottom edge.** The primary button's lower edge is the capture's last row in all 36 onboarding pictures. Either the footer has no bottom margin or the capture is a few pixels short of the client area. | `windows/en-light/onboarding-en-1.png` … `-4.png`, `windows/de-light/onboarding-de-2.png` | Log the onboarding window's client size in `window-sizes.txt`. If the capture is complete, give the footer `Space.L` below. |
| 6 | **The monograms are generic and collide.** O stands for OpenRouter, OpenAI and Ollama; "B" is a translated "Custom". Everything is grey on grey, so the list doesn't scan. The onboarding's provider tiles have no mark at all. | `*/en-dark/settings-en-providers.png`, `macos/de-light/bottom-de-providers.png`, `windows/de-light/onboarding-de-2.png` | A small set of provider marks (drawn monochrome glyphs, not logos), or at least a per-provider tint. A gear or server mark for Custom and the local ones. |
| 7 | **Windows Providers is about 17 stacked 64-DIP cards**, about 1,050 DIP of scroll, where macOS has four compact grouped lists. It is the longest page in the app on Windows. | `windows/en-light/bottom-en-providers.png` ("scrolled to 1053" in `window-sizes.txt`); compare `macos/en-light/bottom-en-providers.png` | One card per group with divided rows (Windows Settings uses that inside expanders), or a two-column grid of add tiles. |
| 8 | **Windows light, Shortcut page: the selected segment is a near-black slab** ("Right Alt"). It is the heaviest object on the page, the same problem round 3 removed from the sidebar. macOS selects in grey. | `windows/en-light/settings-en-shortcut.png`; compare `macos/en-light/settings-en-shortcut.png` | The soft selection fill the sidebar uses, with the ink as text weight. |
| 9 | **Dark mode's amber goes muddy**: the 30-day bars and the heatmap's lower levels read brown on dark grey. | `macos/fr-dark/narrow-fr-home.png`, `windows/de-dark/narrow-de-home.png`, `macos/en-dark-live/settings-en-home.png` | Lighten rather than fade the lower levels in dark (mix toward amber-300, not toward the card), and check the bar's contrast against the card (≥ 3:1). |
| 10 | **The macOS pinned page title slices scrolled content** with no scroll-edge effect or hairline: rows are cut flat under "General" and "Anbieter". On Windows the title scrolls away, so this is also a parity drift. The offscreen render may exaggerate it. | `macos/en-dark/bottom-en-general.png`, `macos/de-light/bottom-de-providers.png`, `macos/en-light/bottom-en-shortcut.png` | Add one live `bottom-*` capture to settle it. If it's real, a hairline or the system's scroll-edge effect under the title once the content is scrolled. |

## Also seen (smaller, or CI rather than the app)

- **Delete is red on Windows and grey on macOS** (`*/en-dark/settings-en-history.png`).
- **The tray band's Undo** comes from Segoe Fluent, larger and thinner than its five neighbours
  (`windows/en-dark/popover-en.png`).
- **Numbers aren't localized on Home**: "169,101" in de and fr on both platforms (`windows/de-dark/narrow-de-home.png`,
  `macos/fr-dark/narrow-fr-home.png`). The storage size reads "KB" in French.
- **The German link summary** reads "übersetzen in: English": the language name isn't translated
  (`*/de-dark/bottom-de-shortcut.png`).
- **The links switch** is still labelled "Let links start dictation", though it now also governs paste-, undo- and
  redo-last.
- **On a wide macOS window, History's action bar** stops at the reading column, about 300 pt before the card's edge,
  so Delete floats mid-card (`macos/en-light-used/wide-en-history.png`).
- **CI truthfulness:**
  - Windows `wide-*` is 1028 × 780: the runner's 1024 × 720 work area caps it (`windows/*/window-sizes.txt`).
  - The offscreen macOS pictures draw an "on" switch as grey (`macos/en-light/bottom-en-models.png`), where the live
    window draws it in ink (`macos/en-light-live/settings-en-general.png`).
  - The Windows Expander's header and any link row at the minimum width are never captured (WO-19 R3).
