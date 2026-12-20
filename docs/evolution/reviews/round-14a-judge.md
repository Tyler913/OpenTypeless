# Round 14a judge: 3.3.0 (PR 102: WO-59, WO-66, plus WO-62/WO-65 from PR 101), every module, both apps

*Judge 14a, 2026-12-20. Pictures: `ci-screenshots` branch `pr-102/{macos,windows}/…` (`SOURCE.txt`: commit `a941ac0d`,
run 50576900904). That covers 508 off-screen images plus three macOS live runs with 41 images each. I read both
`summary.md` files and every scenario's `trimmed.txt` / `wordbreaks.txt`, the first ones macOS has written (WO-66).
Code read at `claude/judge-14a` = main = 3.3.0 (`7640a075`). There are no new perf tables: the build logs weren't
read this round, so Performance holds 13c's scores.*

Same scale as 13a–13c: 10 is better than anything on the market, 5 is the average competitor. Conservative: a score
drops for anything the owner would see in a week of daily use. This is a **fresh pass**, so a few scores drop for
bugs that were already there but that no judge had named before. Δ is against **13c**. 13c scored PR 101 before
WO-62 and WO-65, so the Δ also covers those two orders.

## Scores (3.3.0 vs 13c)

| Module | macOS | Δ | Windows | Δ | Main evidence |
|---|---|---|---|---|---|
| Home | 8.5 | 0 | 8.0 | 0 | Clean at every size on both apps (`*/en-light-used/{default,wide,narrow}-en-home.png`). **Windows fr narrow still breaks "$US": "Nettoyage 0,14 $U / S"** (`windows/fr-dark/narrow-fr-home.png`, cropped; the only entry in Windows `wordbreaks.txt`). WO-65 SF-3 fixed `SplitLegend` but not the tile caption, which goes through `ListLine.WrappingBetweenItems` (`HomePage.cs:790`). That makes the whole item one unbreakable run. This is the third round it has shipped |
| General | 8.75 | 0 | 8.25 | 0 | Check now is now bordered with a gap (WO-66 holds). The new Other audio caption reads **"Lower volume: to 30 % while you speak"**: English, Chinese, Japanese and Korean don't put a space before %. On Windows en, "Save to Scratchpad when there's nowhere to / type" leaves a one-word orphan line, though the row has room (`windows/en-light/default-en-general.png`). macOS fits it on one line |
| Shortcut | 8.5 | 0 | 8.0 | 0 | Unchanged. Windows still shows the AltGr warning on an English (US) layout, here and in onboarding step 3 (`windows/en-light/onboarding-en-3.png`). It is only true for de/fr-type layouts |
| Vocabulary & Style | 8.75 | +0.25 | 8.5 | +0.25 | MF-3 holds: the row under JetBrains ("Neovim") is cut through its text on both apps (`*/en-light/crowded-en-style.png`). MF-2, SF-4…7 hold in code and in the shared cases. Left: the vocabulary's ✕ is pale grey until hover, while the learned terms' ✕ below is dark (macOS). On both apps, removing a term, learned term or snippet is instant with **no Undo** |
| Apps | 8.5 | +0.25 | 8.0 | +0.25 | WO-66: the Windows de add row and profile summaries take two lines with no "…" (`windows/de-light/default-de-apps.png`). Nothing trimmed in either app's report |
| Providers | 8.5 | −0.25 | 8.0 | −0.25 | Fresh finds (pre-existing). (1) **Remove deletes the provider and its API key at once**, with no confirmation and no Undo (`ProvidersPage.swift:381`, `ProvidersPage.cs:369`). A key pasted weeks ago is gone after one click. (2) The API Key field starts about 90 pt to the right of Base URL and is half its width, in the same group (`*/en-light/default-en-providers.png`). (3) The empty key's placeholder "sk-or-v1-…" reads as a saved, masked key on macOS (dark placeholder), while Models says "OpenRouter has no API key yet" (`*/en-light/default-en-models.png`). Bounded lists hold (`windows/en-light/crowded-en-providers.png`) |
| Models | 8.5 | −0.25 | 8.25 | 0 | **macOS cuts the clean-up price: "OpenRouter · In $0.825 · Out $4.13 / 1M t…"** (`macos/en-light/default-en-models.png`; `ModelsPage.swift:484-489` has `lineLimit(1)`). Windows wraps the same line to "1M / tokens". The fit report didn't catch it, because this row isn't probed |
| History | 8.25 | −0.25 | 8.25 | 0 | Long comparisons hold (`history-long-end-en.png`). Fresh find, macOS: the list is a `ScrollView` of `Button`s (`HistoryPage.swift:424-475`). **↑/↓ doesn't move between dictations**, there's no ⌫ to delete, and ⌘C doesn't copy the selection. Windows' `ListView` does move with the arrows. On both, Delete asks for confirmation (a dialog) instead of offering Undo |
| Scratchpad / panel / search | 8.0 | +0.5 | 8.25 | +0.25 | MF-1 holds: "Bereinigung" is whole and the check sits in the corner (`macos/de-*/popover-de.png`). "Beim Sprechen" / "En parlant" (WO-66). Left: the panel's Translate tile says "→ English", but Home's Translate tile says "Fn + ⇧". The Scratchpad sidebar cuts even short titles ("Call Sam back about the contr…", Windows `trimmed.txt`, all zh/de/fr scenarios). On macOS a scroller shows for a three-line note (`macos/zh-light/scratchpad-zh.png`) |
| Onboarding | 8.25 | 0 | 8.0 | 0 | Unchanged. It still sets `google/gemini-3.1-flash-lite`, while every other path uses `gemini-3.8-flash` (`Onboarding.swift:43`, `OnboardingWindow.cs:51`, `Providers.swift:139`), with no data behind either (WO-57 open) |
| HUD | 8.5 | +0.5 | 8.25 | +0.25 | WO-59's no-sound line reads well on macOS: "No sound from MacBook Pro Microphone · Change". **Windows shortens the most common device name badly: "Microphone (…k(R) Audio)"** (`windows/en-light/hud-nosound.png`). The 24-character middle cut removes "Realtek", the one word that names the device, and the capsule had room to spare. `hud-glass.png` (live) shows the real glass: legible, but the backdrop's text runs through the capsule |
| Performance | 8.75 | 0 | 8.0 | 0 | Not re-measured (no change since 13c's tables). The pipeline is already strong: chunks are cut at pauses, a speculative tail, a hedged backup, preconnect, and first-token timing. One latency win is left for long dictations: the clean-up starts only at release, even for parts that were final minutes earlier (WO-74) |
| Accuracy / LLM quality | 7.5 | +0.25 | 7.5 | +0.25 | MF-2 is fixed: pairs are idempotent, with shared cases. Case-only pairs are kept, and an arrow inside an imported term is refused. Still no long-dictation eval (WO-57), and the default model isn't settled |
| Feature completeness | 8.25 | +0.25 | 8.5 | +0.25 | No-sound warning (WO-59), imports from Wispr Flow / VoiceInk / Aqua Voice (WO-62). Missing compared with competitors: ask-by-voice (Wispr Flow Command Mode, Typeless), dictionary sync across devices (Wispr Flow), meeting notes (Aqua Notetaker; out of scope) |

Averages: macOS **8.39** (13c: 8.30), Windows **8.13** (13c: 8.04).

## Claims checked (WO-59, WO-62, WO-65, WO-66)

| WO | Claim | Verdict |
|---|---|---|
| 59 | No-sound line after 3 s, cleared at the first sound, never back; Change cancels and lands on Input device; `hud-nosound.png` | **Holds** on both. The pictures show the line. The detector's cases are shared. **Gap:** `DisplayName` cuts at 24 characters by count, so Windows' typical "Microphone (Realtek(R) Audio)" loses its vendor (WO-70) |
| 62 | Imports with preview | Holds (13c). SF-5…7 are fixed by WO-65 |
| 65 | MF-1…3, SF-1…9 | **Holds except SF-3.** The legend was fixed, but the stat tile's caption still breaks "$US" (Windows fr narrow). The fix went to the wrong text. MF-1's report was moved to WO-66, which did it |
| 66 | Windows de/fr Apps, panel captions and status line wrap; Check now bordered; macOS fit report; HUD glass live | **Holds.** macOS `trimmed.txt`/`wordbreaks.txt` list 0 in every scenario, but they only probe settings rows, mode tiles and Apps rows. The Models detail line and the Scratchpad list aren't probed, so the "1M t…" cut went unreported. Live runs: `wide-en-home`/`wide-en-history` are 677 px tall, not 1000, in all three live runs. The CI screen is shorter than the window, but the message says "a view's minimum height pushed the window **taller**", which is backwards (`check_snapshots.py:321`) |

## Top bugs (by what the owner would hit)

1. **Providers › Remove deletes the API key with one click, with no confirmation and no Undo** (both apps).
2. **macOS History can't be used from the keyboard**: no ↑/↓, ⌫ or ⌘C on the list.
3. **Windows fr Home caption "0,14 $U / S"**: the third round running, because WO-65's fix hit the legend, not the caption.
4. **macOS Models clean-up price trimmed "/ 1M t…"** at the default size.
5. **Windows no-sound line: "Microphone (…k(R) Audio)"** hides the device's name.
6. Removing vocabulary terms, learned terms, snippets or app profiles has no Undo (both apps).
7. API Key and Base URL fields aren't aligned, and the empty key's placeholder looks like a saved key (both apps).
8. "30 %" in en/zh/ja/ko. Windows orphan "type". Windows AltGr warning on US layouts. Scratchpad titles cut at one line. Panel Translate caption differs from Home's.
9. CI: the live wide pictures are short, and the message describes the cause backwards.

## Competitors (Dec 2026, brief)

- **Wispr Flow**: Command Mode answers or rewrites by voice with an LLM (ChatGPT/Claude/Perplexity integrations on
  Pro), per-app styles, dictionary shared across Mac/Windows/iOS/Android, its own Canto speech model (Sep 2026).
- **Typeless**: speak-to-edit, per-app tone, personal dictionary, 100+ languages, a visual redesign. The release notes
  page has no detail.
- **Aqua Voice**: Realtime (editable live text), Edit Mode, meeting Notetaker with speakers, "Deep Context", MCP/CLI.
- **Superwhisper / VoiceInk / Handy / Spokenly**: local models (Parakeet, Whisper), custom modes, file transcription.

What we have: per-app profiles, edit selection by voice, live preview, file transcription, on-device fallback,
imports. What's worth doing next: **ask by voice** (WO-75), **sync vocabulary, snippets and profiles through a
folder** (WO-76; the owner uses both apps), and, behind an eval, **code-aware names in editors** (WO-77, like Wispr
Flow's file tagging in Cursor/Windsurf). Meeting notes are out of scope for a dictation app.

Sources: [Wispr Flow (Wikipedia)](https://en.wikipedia.org/wiki/Wispr_Flow),
[Wispr Flow launches (Product Hunt)](https://www.producthunt.com/products/wisprflow/launches),
[Wispr Flow per-app styles (AlternativeTo)](https://alternativeto.net/news/2025/10/wispr-flow-introduces-personalized-text-formatting-by-app-type),
[Aqua Voice: Superwhisper alternatives 2026](https://aquavoice.com/blog/superwhisper-alternative),
[Typeless (App Store)](https://apps.apple.com/app/id6749257650),
[Chase Adams on Wispr Flow](https://curiouslychase-com.pages.dev/tools/wispr-flow).

## Next

`../work-orders/round-14.md`: WO-67…WO-77.
