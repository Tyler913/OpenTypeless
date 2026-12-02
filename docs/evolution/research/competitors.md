# Competitive landscape — voice typing, late 2026

*Market Scout report, 2026-12-02. Sources are linked inline; vendor-reported numbers are marked as such. "Unverified" means I could not confirm the claim on a primary source. Many pricing/feature roundups on the web are written by competing vendors (Voibe, Voicy, Spokenly, Willow, Aqua, Amical blogs); I used them only where nothing primary was available, and say so.*

---

## 1. Where the market is (summary)

AI dictation went mainstream in 2026 and the category has split three ways. **(a) Funded cloud players** — Wispr Flow, Typeless, Aqua Voice, Willow — now ship on all four of Mac/Windows/iPhone/Android, train **their own speech models** (Wispr *Canto/Canto‑2*, Aqua *Avalon 1.5*, Superwhisper *S1*), and are racing past dictation into **meeting notetakers, "Ask/Help me write" generation, agent/MCP integrations, and team/enterprise compliance** (SOC 2, HIPAA BAAs, SSO). Prices converged at **~$12/mo annual, $15–30 monthly**, with Typeless adding a **$200/mo "Ultra"** tier ([Typeless pricing](https://www.typeless.com/pricing)). **(b) The platforms caught up for free**: Gemini for Mac does **Fn‑hold system‑wide dictation with filler removal** for all users since July 2026 ([Digital Trends](https://www.digitaltrends.com/computing/gemini-on-mac-can-now-type-what-you-say-and-act-on-what-it-sees/)); macOS 27 dictation uses an on‑device model for punctuation/capitalisation on M3+/12 GB Macs ([Apple](https://support.apple.com/guide/mac-help/use-dictation-mh40584/mac)); Windows "fluid dictation" cleans up speech on‑device on Copilot+ PCs ([Microsoft](https://support.microsoft.com/en-US/accessibility/windows/voice-access/fluid-dictation)); Canonical is shipping **Myna** local dictation for Ubuntu ([OMG! Ubuntu](https://www.omgubuntu.co.uk/2026/10/ubuntu-release-myna-tech-preview)). **(c) Local/BYOK and open source** exploded: **Handy has ~41k GitHub stars**, Buzz 23k, FluidVoice 13k, OpenWhispr 12.5k (checked 2026‑12‑02), and almost every serious tool now offers Parakeet/Whisper/Cohere local models plus **on‑device LLM clean‑up** (Superwhisper S1‑mini, FluidVoice "Fluid Intelligence", Spokenly "Local Model Cleanup"). Trust is the big unresolved issue: Wispr Flow's screenshot/context controversy and a February 2026 reverse‑engineering of Typeless ([KOCPC](https://en.kocpc.com.tw/archives/5421)) made "what leaves my machine" a buying criterion. Differentiation has moved from raw accuracy ("transcription is nearly solved", [DEV](https://dev.to/paullovelace/voice-cursor-just-topped-product-hunt-ai-voice-dictation-is-growing-up-fast-m4k)) to **real‑time feel, context/names accuracy, actions, cross‑device reach and trust**. OpenTypeless's engineering (long‑dictation reliability, hedging, offline fallback, cost transparency, native on two OSes) is genuinely strong, but it is **invisible (3 GitHub stars), unsigned, macOS 26‑only, desktop‑only**, and has no real‑time text mode, no zero‑setup offline clean‑up, and none of the agent/meeting/"help me write" surfaces competitors now treat as table stakes.

---

## 2. Feature matrix

Legend: ✅ yes · ⚠️ partial / limited / paid add‑on · ❌ no · ❔ could not verify. Sources are in the per‑product sections.

| Capability | **OpenTypeless** | Wispr Flow | Typeless | Superwhisper | Aqua Voice | Willow | VoiceInk | Handy | OpenWhispr | OpenLess |
|---|---|---|---|---|---|---|---|---|---|---|
| macOS | ✅ (26+ only) | ✅ | ✅ | ✅ (14+) | ✅ | ✅ | ✅ (15+) | ✅ | ✅ | ✅ |
| Windows | ✅ native WinUI | ✅ (Electron per reviews) | ✅ (Electron) | ✅ (newer, weaker) | ✅ | ✅ | ❌ | ✅ | ✅ | ✅ |
| Linux | ❌ | ❌ | ✅ | ❔ | ⚠️ CLI only | ❌ | ❌ | ✅ | ✅ | ✅ |
| iOS / Android | ❌ / ❌ | ✅ / ✅ | ✅ / ✅ | ✅ / ✅ | ✅ / ✅ | ✅ / ✅ (Android new) | ✅ (separate app) / ❌ | ❌ / ❌ | ⚠️ Pro / ❌ | ✅ / ✅ |
| Price | Free, MIT | Free tier; $12–15/mo | Free tier; $12–30/mo; Ultra $200 | Free; $8.49/mo, $249.99 lifetime | Free 2k words; $10–24/mo | Free (light model); $12–15/mo | $25–49 once; GPL source | Free, MIT | Free/BYOK; cloud plans | Free, AGPL‑3.0 |
| Bring your own API key | ✅ (many + OpenRouter) | ❌ | ❌ | ✅ (Pro) | ❌ | ❌ | ✅ | ⚠️ (LLM only) | ✅ | ✅ |
| On‑device STT | ✅ (SpeechAnalyzer / SenseVoice) | ❌ | ❌ (disputed) | ✅ | ❌ | ⚠️ Mac/iOS | ✅ | ✅ (only) | ✅ | ✅ |
| Auto offline fallback | ✅ | ❌ | ❌ | ❔ | ❌ | ❔ | ❔ | n/a (always local) | ❔ | ❔ |
| Own trained STT model | ❌ | ✅ Canto‑2 | ❔ | ✅ S1 | ✅ Avalon 1.5 | ⚠️ "Frontier" (❔ own) | ❌ | ❌ | ❌ | ❌ |
| LLM clean‑up | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ⚠️ opt‑in | ✅ | ✅ |
| On‑device clean‑up, zero setup | ❌ (needs Ollama/LM Studio) | ❌ | ❌ | ✅ S1‑mini | ❌ | ❔ | ⚠️ via local CLI | ❔ | ✅ local models | ✅ |
| Clean‑up strength levels | ✅ 4 levels | ✅ 4 levels | ❔ | ✅ (Message mode) | ⚠️ custom instr. | ❔ | ⚠️ modes | ❌ | ❔ | ⚠️ style packs |
| Per‑app styles | ✅ | ✅ | ✅ | ✅ | ❔ | ✅ | ✅ Power Mode | ❌ | ❔ | ✅ Auto Style |
| Translate while dictating | ✅ | ❔ | ✅ | ⚠️ to English | ❔ | ❔ | ❔ | ❔ | ✅ | ✅ |
| Voice‑edit selected text | ✅ | ✅ (Pro) | ✅ | ⚠️ selection as context | ✅ Edit Mode | ❔ | ✅ | ❌ | ✅ | ✅ |
| Ask / "Help me write" / agent | ❌ (out of scope) | ⚠️ Ask Wispr (meetings) | ✅ | ✅ Agent action | ⚠️ Voice Commands | ✅ Scribe | ✅ AI Assistant | ❌ | ✅ assistant window | ⚠️ (paused in 2.0.3 beta) |
| Snippets / text expansion | ✅ | ✅ rich text | ❔ | ⚠️ replacements | ⚠️ replacements | ✅ Shortcuts | ✅ Smart Replace | ❌ | ✅ with variables | ❔ |
| Vocabulary learned from corrections | ✅ | ✅ | ✅ | ❔ | ❔ | ✅ | ✅ (v2.25) | ❌ | ❔ | ✅ (with approval) |
| Writing‑style learning | ✅ editable note | ⚠️ | ✅ | ❔ | ❔ | ✅ | ❌ | ❌ | ❔ | ⚠️ style packs |
| Screen / cursor context | ✅ opt‑in, cursor text only | ✅ | ✅ (broad) | ✅ Super Mode | ✅ Deep Context (screenshot) | ⚠️ | ✅ | ❌ | ✅ (screenshot opt.) | ⚠️ clipboard |
| Live words while speaking | ⚠️ beta preview | ❌ | ❔ | ✅ realtime | ✅ Realtime (Max) | ❔ | ✅ streaming | ❌ | ❔ | ❔ |
| Very long dictation | ✅ core strength | ⚠️ 20 min cap | ⚠️ ~6–9 min (reported) | ✅ | ❔ | ⚠️ Pro "longer" | ❔ | ✅ (v0.10) | ❔ | ✅ up to 1 h |
| File transcription | ✅ | ❔ | ❔ | ✅ | ❌ | ❔ | ❔ | ✅ | ✅ | ❔ |
| Meeting notes | ❌ | ✅ Notetaker | ❌ | ✅ Meetings | ✅ Notetaker | ❌ | ❌ | ❌ | ✅ | ❌ |
| History with audio replay | ✅ | ✅ 14 days | ❔ | ✅ | ❔ | ❔ | ✅ | ✅ | ❔ | ✅ |
| Usage stats dashboard | ✅ | ✅ Insights | ✅ heatmap/streaks | ✅ + WPM test | ⚠️ leaderboards | ✅ | ✅ | ❔ | ❔ | ❔ |
| BYOK spend tracking / limit | ✅ unique | n/a | n/a | ❌ | n/a | n/a | ❌ | ❌ | ❌ | ❔ |
| Scratchpad / notes | ✅ | ✅ | ❔ | ❔ | ❔ | ❔ | ⚠️ journal mode | ❌ | ✅ notes | ❔ |
| Cross‑device sync | ❌ | ✅ | ✅ (Pro) | ⚠️ Mac↔Mac | ❔ | ✅ | ❌ | ❌ | ✅ (cloud) | ✅ E2E |
| CLI / URL scheme / MCP | ❌ | ✅ MCP | ❔ | ✅ deeplinks + agents | ✅ MCP, CLI, API | ⚠️ API (Enterprise) | ⚠️ | ✅ CLI | ✅ API + MCP | ❔ |
| Open source | ✅ MIT | ❌ | ❌ | ❌ | ❌ | ❌ | ✅ GPL‑3 | ✅ MIT | ✅ MIT | ✅ AGPL‑3 |
| Native UI toolkit | ✅ SwiftUI + WinUI 3 | ⚠️ Electron on Windows (per reviews) | ❌ Electron | ✅ (Mac) | ❔ | ❔ | ✅ SwiftUI | ⚠️ Tauri | ⚠️ Electron (❔) | ⚠️ Tauri |

---

## 3. Per‑product notes

### Commercial

**Wispr Flow** — the category leader by mindshare.
- Platforms/price: Mac, Windows, iPhone, Android. Free (weekly allowance; homepage says 2,000 words/week, docs say it "differs by platform and account"), Pro $15/mo or $12/mo annual, Growth $18–33/seat, Enterprise custom ([pricing](https://wisprflow.ai/pricing), [free‑tier doc](https://docs.wisprflow.ai/articles/4760791189), [home](https://wisprflow.ai/)).
- STT: cloud only ("Transcription always occurs on the cloud", quoted by [ModelPiper](https://modelpiper.com/blog/wispr-flow-privacy-incident)). Own model **Canto** (Sep 2026) and **Canto‑2** (Nov 24 2026): vendor says hard dictionary terms recognised 41%→69%, average error across 14 languages 9.9%→6.3% ([what's new](https://wisprflow.ai/whats-new)).
- 2026 shipped ([what's new](https://wisprflow.ai/whats-new)): Auto Cleanup levels None/Light/Medium/High, Insights tab (Usage, Your Voice, Leaderboard), local storage options (Apr); Scratchpad beta (⌥S) and "Transforms" (AI rewrite of selection), dictation recovery after quit (May); 20‑minute sessions, "Mouse Flow" mouse‑button dictation, rebindable cancel/Enter, inline retry (Mar); audio playback in history for 14 days, Mac Notetaker with no bot (Aug); virtual mic support, auto mic ranking, clamshell switching; rich‑text snippets; dark mode (Oct 19); Markdown "skills" in Ask Wispr; iOS Notetaker free (Nov). Vendor claims "latency down 30% since start of year" and 99.9% uptime (Jul 9).
- UX: "Flow Bar" pill at bottom centre, draggable to left/right edges (Jul 2026); onboarding with mic test, hotkey setup and a "Try It Yourself" sandbox with simulated Gmail/Notion and a before/after demo (third‑party [UX reference](https://cdn.jsdelivr.net/npm/@agent-native/core@0.124.6/corpus/templates/clips/desktop/design-refs/wispr-ux.md), unverified).
- Privacy: model training opt‑out ("Improve the model for everyone"), separate Cloud Storage toggle; 2025 controversy over screenshots of the active window sent for context, and a banned Reddit critic, later apologised for ([ModelPiper](https://modelpiper.com/blog/wispr-flow-privacy-incident); competitor‑written). SOC 2 / ISO 27001 / HIPAA BAA.
- Complaints: Flow Bar covering app controls, aggressive Auto Cleanup changing words, outages (Wispr's own survey of 700+ critics, [Digital Trends](https://www.digitaltrends.com/computing/wispr-flow-asked-its-haters-what-was-wrong-and-more-than-700-people-answered/)); ~800 MB RAM idle and Electron Windows build freezing apps (Reddit benchmarks cited by [Laxis](https://www.laxis.com/blog/wispr-flow/), unverified).

**Typeless** — the direct inspiration; cloud‑only, all five platforms.
- Price: Free (weekly limit, number unpublished), Pro $12/mo annual or **$30/mo monthly**, **Ultra $200/mo** ("near‑zero edits"), Enterprise ([pricing](https://www.typeless.com/pricing)). Ultra launched Nov 16–17 2026 ([X](https://x.com/typelessdotcom/status/2122706896721449452)).
- Features ([home](https://www.typeless.com/)): filler/repetition removal, "Auto‑edits when you change your mind", auto‑format lists, "Personalized style and tone", auto personal dictionary, 100+ languages with mixed‑language detection, per‑app tones, translation, **"Ask anything"** (speak to edit or *ask about* selected text, quick answers/actions like opening pages), whisper mode. 2026 releases: Typeless 2.0 ("follows your thoughts"), **"Help me write"** (Sep 21: describe what you need → draft) ([release notes](https://www.typeless.com/help/release-notes/macos), via search; page is client‑rendered), Android floating bubble (v2.10, [Creators Toolbox](https://creatorstoolbox.com/blog/typeless-2-10-android-bubble)), Anker soundcore wearable mic support (v2.11, via search, unverified), cloud sync, dark appearance, usage heatmap with streaks (via search, unverified).
- Architecture (teardown of the Mac app, [blog](https://homepage-49u.pages.dev/20250215-architecture-behind-typeless)): Electron 33 + React; four windows — Hub, click‑through Floating Bar (clickable on hover), a 600×700 Sidebar docked to the left edge, Onboarding; bar hides when Music/TV is frontmost. Sends audio plus up to ~10K tokens of visible screen text, surrounding text, URL and window title to `api.typeless.com`.
- Privacy/complaints: marketing says "zero cloud data retention" and on‑device history; a Feb 2026 reverse‑engineering by a Japanese engineer alleged cloud processing despite "on‑device" wording, broad context capture, plaintext local DB, opaque company identity ([KOCPC](https://en.kocpc.com.tw/archives/5421)). Typeless then launched a Trust Center and claimed HIPAA (secondary sources, [Voibe](https://www.getvoibe.com/resources/typeless-review/)). Per‑dictation cap reported as 6–9 min (unverified).

**Superwhisper** — the power‑user Mac app; fastest‑moving changelog.
- Price: Free (unlimited local Whisper), Pro $8.49/mo, $84.99/yr, $249.99 lifetime ([docs](https://superwhisper.com/docs/billing/plans.md) via search). Mac, Windows (1.6.x), iOS; site lists Android/Linux ([home](https://superwhisper.com/)).
- STT: local Whisper, Parakeet (incl. realtime), Cohere Transcribe; cloud ElevenLabs Scribe v2, Nova‑3; own **S1** family (Aug 2026) and **S1‑mini on‑device LLM** with tone control "without a network request" ([changelog](https://superwhisper.com/changelog)). BYOK for GPT‑5.5, Opus 4.7 etc.
- 2026 shipped ([changelog](https://superwhisper.com/changelog)): new History with full‑text search and segmented playback (Jan); realtime streaming UI with live transcription (Feb); per‑mode shortcuts, enterprise login (Apr); Claude Code / OpenCode / Codex agent integration (Apr–May); light/dark/system appearance, sound styles, **stat share card** (Jun); deeplinks to start/stop (Jul); "Muffle" lowers other apps' audio (Oct); **Meetings** with speaker ID and summaries (3.0, Oct 15); **import vocabulary and history from Wispr Flow, Aqua, Typeless, Willow** (3.2, Nov 5); double‑tap shortcuts and S1 Realtime English (3.4); new Home merged with History, Polish picker Light/Standard/Heavy (3.5, Nov 27); Agent action for CLI agents (3.5.1, Nov 30).
- UX: main recorder + mini "pill" that snaps; mode shown in recorder; a context light when clipboard/selection is captured ([docs](https://superwhisper.com/docs/get-started/interface-rec-window)).
- Complaints: settings‑heavy mode system, lifetime price rising, weaker Windows build with crashes/freezes ([Voibe review](https://www.getvoibe.com/resources/superwhisper-review/), competitor‑written).

**Aqua Voice** (YC W24) — accuracy‑first, own model, developer‑oriented.
- Price: Free 2,000 words + 3 meetings, Pro $10/$12, Max $19/$24 (Realtime Mode, Voice Commands, unlimited meetings), Business $19/$24 per seat; students 70% off ([pricing](https://aquavoice.com/pricing)). Mac, Windows, iOS (Apr 2026), Android (Oct 6 2026), CLI for Linux ([llms.txt](https://aquavoice.com/llms.txt), [press release](https://www.morningstar.com/news/business-wire/20261006971603/aqua-voice-brings-its-ai-dictation-app-to-android)).
- STT: cloud **Avalon 1.5** (Apr 2026), vendor: 5.55% WER, 97.4% on AI/coding terms (AISpeak‑10). Vendor latency: **start <50 ms, final text median 365 ms after release** (Mac, Nov 12 2026) ([llms.txt](https://aquavoice.com/llms.txt)).
- 2026 shipped: Edit Mode (Jul 20), Realtime Mode renamed from Streaming and moved to Max (Jul 27), "Send it" spoken send (Jul 26), CLI (Oct 2), Notetaker (Nov), **Aqua Pen** — draw on screen while dictating and a screenshot is pasted after your words (Nov 14), **Aqua Pet** pixel desktop pet with cosmetic upgrades per plan; **Deep Context** = one screenshot at dictation start, off by default, not kept; MCP server for Claude/ChatGPT ([llms.txt](https://aquavoice.com/llms.txt)).
- Privacy: Privacy Mode **off by default**; Realtime Mode streams audio to a third‑party provider; SOC 2 II, ISO 27001, HIPAA BAA on Max/Business.
- Claims #1 on Voice Arena's Dictation Bench at 80.5% zero‑edit (vendor claim; Wispr claims #1 at 79.4% on the 10‑app round, [Wispr](https://wisprflow.ai/research/voice-arena); dataset is private).

**Willow Voice** — Wispr look‑alike, broadening.
- Price: Basic free (unlimited on light "Frontier Mini" model, 20 Scribe uses/week), Pro $12/mo annual ($15), Business $28 ([pricing](https://willowvoice.com/pricing)). Mac, Windows (Jan 2026), iPhone, Android ("Now available", [home](https://willowvoice.com/), fetched 2026‑12‑02).
- Features: **Willow Scribe** (describe roughly → polished draft), style memory, auto‑learning dictionary, Shortcuts (snippets), whisper mode, **offline mode** on Mac/iOS, "Willow Everywhere" sync. Vendor claims text "in as little as 200ms", SOC 2 II, HIPAA, zero data retention ([home](https://willowvoice.com/)).
- Complaints: occasional slow responses, non‑disableable "you haven't used Willow" nag notifications, non‑English speech forced into English ([Product Hunt reviews](https://www.producthunt.com/products/willow-voice/reviews), summarised by search; unverified).

**Monologue** (Every) — Apple‑only, design‑led.
- Mac, iPhone, iPad, Apple Watch; Free trial 1,000 words + 10 notes; Pro $15/mo or $144/yr; included in the Every bundle ([monologue.to](https://www.monologue.to/)). Local models on Mac for offline transcription; cloud formatting with zero‑retention providers; per‑app Modes; bot‑free meeting notes; MCP & API to notes.
- Reception: "Digital experience that feels analog" (Product Hunt reviewer, via search); iOS auto‑return broke after iOS 26.4 ([App Store](https://apps.apple.com/app/id6755956193)).

**Spokenly** — the most generous BYOK/local commercial app.
- Mac, Windows, Linux, iPhone/iPad, Android, Watch, Wear OS, Chrome extension. **Local: free, no account; BYOK: free**; Local+ $39 once (mobile dictation, sync, **Notch and Capsule recording styles**); Pro $12/mo annual ($15) for managed cloud ([spokenly.app](https://spokenly.app/)).
- Models: ElevenLabs Scribe default, Gemini 3.5 Transcribe, AssemblyAI, Deepgram Nova‑3 and Cartesia Ink "always‑live"; local Whisper, Parakeet, Cohere. "Local Model Cleanup", "Local Only Mode" that blocks its own network, "Agentic Actions", "Voice for AI Agents" (Claude Code/Codex/Cursor request spoken answers), CLI and `spokenly://` deeplinks.

**MacWhisper** — file transcription first, dictation second.
- Pro one‑time €59–64 via Gumroad; separate App Store subscription build; system‑wide dictation only in the website build ([Voicy](https://usevoicy.com/blog/macwhisper-pricing/), unverified). v14 new transcript editor ([9to5Mac](https://9to5mac.com/2026/07/14/macwhisper-14-launches-with-a-new-transcript-editor-faster-performance-more/)); v15 runs dictation AI prompts on **Apple's on‑device model**, requires macOS 15 ([TidBITS](https://tidbits.com/watchlist/macwhisper-15-2/)).

**VoiceInk (paid build)** — see open source below; one‑time $25 (1 Mac) / $39 / $49 / $159 ([tryvoiceink.com](https://tryvoiceink.com/)).

**Typeoff** — closest commercial analogue to OpenTypeless's offline story.
- macOS 11+, Windows 10/11, iOS, Android; Fn / Right Ctrl hold; local Whisper or cloud; **cloud mode falls back to local when the network fails**; local mode limited to zh/en/ja/ko/yue; "Ask Anything" on selected text; free‑forever tier, paid plans unpublished ([typeoff.ai](https://typeoff.ai/), [blog](https://typeoff.ai/blog/offline-voice-typing)). Privacy: TLS, explicitly not E2E. No independent reviews found.

**Apple Dictation / Apple Intelligence** — macOS 27 dictation refines spelling/punctuation/capitalisation with an on‑device model on M3+ with ≥12 GB, English only; no length limit, stops after 30 s silence; no personal word list documented; Writing Tools can rewrite any selected text ([Apple](https://support.apple.com/guide/mac-help/use-dictation-mh40584/mac)). Apple's own dictation scored 34.6% zero‑edit on Voice Arena's bench ([AGTP on X](https://x.com/AGTPinsights/status/2120565553119039701), unverified).

**Windows Voice Typing (Win+H) / Voice Access** — "Fluid dictation" (punctuation, grammar, filler removal) on Copilot+ PCs, English, on by default in Voice Access, model downloaded in background, disabled in password fields ([Microsoft](https://support.microsoft.com/en-US/accessibility/windows/voice-access/fluid-dictation)). Voice Typing's recognition itself still uses Azure online; only clean‑up is local ([WindowsForum](https://windowsforum.com/news/windows-11-fluid-dictation-on-copilot-pcs-setup-requirements-and-offline-limits.453419/)).

**New in 2026, gaining traction**
- **Gemini for Mac** — free Fn long‑press system‑wide dictation with filler removal, English, on by default, rolling out to all users (Jul 29 2026); opt‑in screen‑aware commands that rewrite highlighted text at the cursor ([Digital Trends](https://www.digitaltrends.com/computing/gemini-on-mac-can-now-type-what-you-say-and-act-on-what-it-sees/)). *The biggest threat to paid "clean dictation" on Mac.*
- **Google AI Edge Eloquent** (iOS, Apr 2026) — free, offline‑first, Gemma‑based ASR, optional Gemini cloud polish, imports names from Gmail, WPM stats ([TechCrunch](https://techcrunch.com/2026/04/06/google-quietly-releases-an-offline-first-ai-dictation-app-on-ios/)).
- **Voice Cursor** — #1 Product of the Day Nov 29 2026; Mac/Win/iOS/Android; dictation + voice edit + "Action Mode" that executes multi‑step tasks; free 2,000 words/week, Pro $19.99/mo ([DEV](https://dev.to/paullovelace/voice-cursor-just-topped-product-hunt-ai-voice-dictation-is-growing-up-fast-m4k), single source, unverified).
- **Voice Arena Dictation Bench** — first public benchmark of real apps (761 recordings, 87 speakers, "ready‑to‑send" rate); a "Function Voice 1" reportedly topped a later round at 82.7% (unverified; I found no product page) ([AGTP](https://x.com/AGTPinsights/status/2120565553119039701)).
- **Myna** (Canonical) — local hotkey dictation for Ubuntu GNOME/Wayland, tech preview Oct 2026, dictation only ([OMG! Ubuntu](https://www.omgubuntu.co.uk/2026/10/ubuntu-release-myna-tech-preview), [Phoronix](https://www.phoronix.com/news/Ubuntu-Myna-Speech-To-Text)).

### Open source (stars from each repo page, 2026‑12‑02)

| Project | Stars | License | Stack / platforms | Latest activity |
|---|---|---|---|---|
| [Handy](https://github.com/cjpais/Handy) | **41.1k** | MIT | Tauri; mac/Win/Linux | v0.10.2, Nov 24 |
| [Buzz](https://github.com/chidiwilliams/buzz) | 23.2k | MIT | Python/Qt; mac/Win/Linux | file/live transcription, **no dictation into apps** |
| [FluidVoice](https://github.com/altic-dev/FluidVoice) | 13.4k | GPL‑3 | Swift; mac (Win/Linux beta, iOS TestFlight) | active |
| [OpenWhispr](https://github.com/OpenWhispr/openwhispr) | 12.5k | MIT | mac/Win/Linux | v1.12.2, Nov 25 |
| [VoiceInk](https://github.com/Beingpax/VoiceInk) | 7.3k | GPL‑3 | SwiftUI; mac 15+ | v2.27, Nov 11 |
| [OpenLess](https://github.com/Open-Less/openless) | 4.2k | AGPL‑3 (2.0), MIT (1.x) | Rust/Tauri; mac/Win/Linux/iOS/Android/HarmonyOS | 2.0.3‑Beta.6, Dec 1 |
| [FreeFlow](https://github.com/zachlatta/freeflow) | 3.2k | MIT | Swift; mac | — |
| [Hex](https://github.com/kitlangton/Hex) | 2.9k | MIT | Swift; Apple‑silicon mac | archived → anomalyco/hex |
| [whisper-writer](https://github.com/savbell/whisper-writer) | 1.1k | GPL‑3 | Python; Win/Linux/mac | no push since Aug 2024 ([Amical](https://amical.ai/blog/best-open-source-dictation-apps)) |
| [tover0314-w/opentypeless](https://github.com/tover0314-w/opentypeless) | 716 | MIT | Tauri+React+Rust; mac/Win/Linux | v1.1.94 |
| **Tyler913/OpenTypeless** | **3** | MIT | SwiftUI + WinUI 3 | today |

- **Handy** — local‑only (Whisper, Parakeet V3), Silero VAD, hold/toggle, Raycast extension, CLI flags, transcription hook executable; v0.10 (Nov 2) added file transcription, auto language detection, new onboarding, Anthropic API post‑processing, long‑form VAD chunking, UI redesign ([releases](https://github.com/cjpais/Handy/releases)). HN users like it but report a 1–2 s start delay on M4 ([HN](https://news.ycombinator.com/item?id=46628397)). LLM clean‑up off by default.
- **OpenWhispr** — the most "product‑like" OSS: translation hotkey, voice assistant that edits selection with optional screenshot, meeting detection with local diarization and voice fingerprinting, notes with semantic search, snippets with `{{date}}` variables, MCP + public API, paid cloud tiers, teams/SSO; v1.12 (Nov 17) added an assistant window that drafts replies, one‑screen local setup that picks models for your hardware, signed model registry ([README](https://github.com/OpenWhispr/openwhispr), [releases](https://github.com/OpenWhispr/openwhispr/releases)).
- **VoiceInk** — Power Mode (per app/URL settings), Smart Modes, screen‑content context, AI Assistant, Smart Replace, journal mode to Markdown; models Whisper, Parakeet, SenseVoice, GGUF, plus cloud Soniox/ElevenLabs Scribe V3/Voxtral 3 with streaming; dictionary auto‑learning (v2.25); **not accepting PRs** ([README](https://github.com/Beingpax/VoiceInk), [releases](https://github.com/Beingpax/VoiceInk/releases)). Complaint: basic interface (competitor review, unverified).
- **OpenLess** — claims 0.3 s release‑to‑text; continuous dictation queueing 10–20 clips, recordings up to 1 h; Style Marketplace; ~30 STT engines / 20+ LLMs; learning from edits with approval; **phone remote input over LAN**; **E2E‑encrypted sync**; recent betas collect clipboard text/files/images during recording and place them in the output, re‑polish/re‑transcribe in history ([README](https://github.com/Open-Less/openless), [releases](https://github.com/Open-Less/openless/releases)).
- **FluidVoice** — many local models incl. Nemotron, Qwen3 ASR, own "Fluid Speech"; **on‑device clean‑up models (Fluid 1.1 Ripple/Splash ~600–750 MB)**; Edit Mode; Command Mode for launching apps; **notch‑aware overlay**, configurable pill sizes; global search across dictations, dictionary and settings; analytics **on by default** ([README](https://github.com/altic-dev/FluidVoice)).
- **tover0314-w/opentypeless** — Tauri app with Ask Anything floating card, multiple workflow shortcuts, 10 UI languages, optional paid cloud ([README](https://github.com/tover0314-w/opentypeless)).
- **FreeFlow** — Groq default, any OpenAI‑compatible endpoint, context‑aware clean‑up, Edit Mode, no server ([README](https://github.com/zachlatta/freeflow)).
- **whisper-writer** — effectively unmaintained. **Buzz** — not a dictation tool.

---

## 4. What competitors do better than OpenTypeless — top 15 gaps (ranked)

Effort: **S** ≤ 1 week · **M** 1–3 weeks · **L** 1–2 months · **XL** more.

1. **Mobile presence (iOS keyboard, then Android).** *Who:* Wispr, Typeless, Aqua, Willow, Superwhisper, Spokenly, Monologue, OpenLess. *Why:* dictation habit is formed on the phone; reviewers rank tools by "works on all my devices"; desktop‑only excludes OpenTypeless from most "best of" lists. *Effort:* XL (iOS keyboard extension reusing TypelessCore is the realistic first step; OpenLess's "phone as LAN mic for the desktop" is an S–M stopgap).
2. **Distribution & trust basics: notarized/signed builds and older OS support.** *Who:* every commercial app; Superwhisper runs on macOS 14+, VoiceInk/FluidVoice 15+, Typeoff 11+. OpenTypeless needs **macOS 26** and tells users to run `xattr` and click through SmartScreen. *Why:* the first 30 seconds decide adoption; "is damaged" dialogs read as malware after the Typeless/Wispr privacy scares. *Effort:* S for notarization/signing (cost + CI); L to back‑port to macOS 15 (SpeechAnalyzer is 26‑only → fall back to WhisperKit/Parakeet or cloud).
3. **Zero‑setup on‑device clean‑up.** *Who:* Superwhisper S1‑mini, FluidVoice Fluid Intelligence, Spokenly Local Model Cleanup, MacWhisper 15 (Apple on‑device model), OpenWhispr local cleanup, Google Eloquent. *Why:* OpenTypeless's "no key needed" path gives raw on‑device STT only; clean text offline needs Ollama/LM Studio. Fully private + polished with no setup is now a common promise. *Effort:* M (Apple Foundation Models framework on macOS 26 is free and already on the target OS; Windows: Phi Silica on Copilot+ or a bundled small GGUF via the existing sherpa‑onnx/llama route).
4. **Real‑time text as a first‑class mode.** *Who:* Aqua Realtime (Max), Superwhisper realtime (Parakeet, S1, Scribe v2), Spokenly "always‑live" (Deepgram Nova‑3, Cartesia Ink), VoiceInk streaming (Soniox, ElevenLabs). *Why:* seeing words appear removes the "did it hear me?" anxiety and is the top perceived‑speed lever; OpenTypeless's live preview is beta and uses a local recogniser, not the chosen provider. *Effort:* M–L (streaming WebSocket providers into the existing chunk pipeline; keep final clean‑up pass).
5. **"Help me write" / Ask anything without a selection.** *Who:* Typeless (Help me write, Ask anything), Willow Scribe, OpenWhispr assistant window, Voice Cursor. *Why:* users increasingly dictate *intent* ("reply saying I'll be late, warmly") not words; OpenTypeless's command mode already has the plumbing but requires a selection and DESIGN puts Q&A out of scope. *Effort:* S–M (a "draft" variant of command mode with the cursor context as input; no general Q&A needed).
6. **Context for names: opt‑in window/screen context.** *Who:* Aqua Deep Context (one screenshot, not kept), Superwhisper Super Mode, Wispr context awareness, VoiceInk, OpenWhispr. Canto‑2/Avalon are trained on names/jargon. *Why:* names and jargon are the #1 remaining error class per vendors' own model pitches. OpenTypeless reads only text around the cursor (off by default). *Effort:* M (AX window text first, OCR via Vision/Windows.Media.Ocr as an explicit opt‑in with a visible "context captured" light like Superwhisper's).
7. **Developer/agent integration: URL scheme, CLI, MCP.** *Who:* Superwhisper (deeplinks, Claude Code/Codex/OpenCode agents), Spokenly (CLI, deeplinks, voice for AI agents), Aqua (CLI, MCP, API), Wispr (MCP), OpenWhispr (MCP + API), Handy (CLI + Raycast). *Why:* coding‑agent users are the most vocal early adopters and drive GitHub stars. *Effort:* S (`opentypeless://start|stop|toggle`, a tiny CLI) → M (local MCP server over History/Scratchpad).
8. **Switching tools: import from other apps.** *Who:* Superwhisper 3.2 imports vocabulary and history from Wispr Flow, Aqua, Typeless, Willow; Wispr imports Otter; OpenLess imports XLSX/JSON/CSV. *Why:* vocabulary is the lock‑in; making it portable lowers the cost of trying OpenTypeless. *Effort:* S (the vocabulary CSV importer exists; add format adapters).
9. **Meeting capture (system audio + mic, notes).** *Who:* Wispr Notetaker, Superwhisper Meetings, Aqua Notetaker, OpenWhispr, Monologue, FluidMeet. *Why:* it is where vendors now put their growth and pricing tiers; for OpenTypeless it is a scope decision for the owner. *Effort:* L (ScreenCaptureKit/WASAPI loopback + existing long‑dictation pipeline + summary prompt).
10. **Linux.** *Who:* Handy, OpenWhispr, Typeless, Spokenly, OpenLess, tover0314‑w/opentypeless, Myna. *Why:* OSS audience skews Linux; Handy's 41k stars come partly from being the default Linux answer. *Effort:* L–XL (third native app; or a CLI/daemon reusing a portable core).
11. **Cross‑device sync without an account.** *Who:* Wispr, Typeless (Pro), Monologue, Willow, OpenLess (E2E‑encrypted). *Why:* vocabulary/snippets/style learned on one machine should follow the user. *Effort:* M (encrypted export to a user‑chosen folder / iCloud Drive / OneDrive; no server).
12. **Microphone robustness UX.** *Who:* Wispr (no‑sound warning, auto mic ranking, clamshell switch, virtual mic support), Superwhisper (no‑audio warning, favourite/excluded devices, AirPods quality, input picker in top bar, Muffle ducking). *Why:* "it typed nothing" is the most common silent failure; OpenTypeless has a mic test and diagnostics but (as far as DESIGN says) no live "we hear silence" warning in the capsule. *Effort:* S.
13. **Trigger flexibility.** *Who:* Superwhisper double‑tap shortcuts and per‑mode shortcuts, mouse/scroll‑wheel triggers; Wispr Mouse Flow; Aqua double‑press for hands‑free. *Why:* accessibility and ergonomics (mouse users, RSI). *Effort:* S.
14. **Delight & retention features.** *Who:* Superwhisper (sound themes, stat share card, WPM typing test, dark‑mode‑matched icon), Typeless (heatmap + streaks), Wispr (Insights, leaderboards), Aqua (Pet, leaderboards). *Why:* these drive word of mouth and screenshots on social media — the channel OpenTypeless lacks. *Effort:* S each.
15. **Richer snippets.** *Who:* Wispr rich‑text snippets (bold, links, lists), OpenWhispr `{{date}}/{{time}}` variables, Typeoff/Willow shortcuts. *Why:* templates are a daily‑use hook for support/sales users. *Effort:* S (variables) / M (rich text paste).

*Honourable mentions:* in‑app language picker / "speaking another language?" prompt (Wispr); "Send it" spoken send (Aqua — OpenTypeless has a send *key*); Notch/Capsule overlay styles (Spokenly, FluidVoice); team/shared dictionaries (out of scope for a no‑account app).

---

## 5. Where OpenTypeless is already ahead (honest)

- **Long‑dictation reliability.** Pause‑based chunking while speaking, per‑chunk retries, a hedged backup STT route with the last chunk raced, speculative tail and pre‑started clean‑up, every recording saved for retry. Competitors cap sessions (Wispr 20 min desktop, 5 min Android; Typeless reportedly 6–9 min) and Wispr's 2026 changelog is full of outage/recovery work. Only OpenLess (1 h, queueing) is in the same league.
- **True BYOK breadth without an account or server** (OpenRouter, OpenAI, Groq, Gemini, Anthropic, DeepSeek, Ollama, LM Studio…). The big four commercial apps are cloud‑only with accounts; Superwhisper locks BYOK behind Pro.
- **Automatic offline fallback** to on‑device STT mid‑dictation — only Typeoff advertises the same.
- **Native on both macOS and Windows** (SwiftUI + WinUI 3, Liquid Glass/Mica). Typeless is Electron, Wispr's Windows build is Electron with RAM complaints, Handy/OpenLess/tover are Tauri, VoiceInk/FluidVoice/Monologue are Mac‑only.
- **Cost transparency**: per‑dictation cost, monthly spend and an optional limit. No one else shows BYOK spend.
- **Privacy defaults that survive scrutiny**: no telemetry, no screenshots, cursor context off by default, password fields never read, audio retention user‑set. Contrast: Aqua Privacy Mode off by default, FluidVoice analytics on by default, Typeless/Wispr incidents.
- **Learning that is careful**: vocabulary from corrections with phonetic (pinyin/Metaphone) guards, and an *editable* style note. Comparable to Typeless/Wispr; ahead of every OSS project except OpenLess.
- **CJK + mixed‑language craft** (CJK joining, pinyin sound keys, examples in the spoken language, nine UI languages) — Willow users complain non‑English gets forced into English.
- **A complete "small" feature set others charge for**: translation chord, voice‑edit selection, snippets, scratchpad, per‑app profiles incl. press‑Return, history search/export (CSV/JSON/Markdown) with audio, re‑transcribe, file transcription, four clean‑up strengths, capsule placement near the caret.
- **Permissive MIT license** (VoiceInk/FluidVoice GPL‑3, OpenLess 2.0 AGPL‑3).
- *Not ahead:* adoption (3 stars vs 41k), platform reach, real‑time feel, accuracy on names (no own model, no screen context), and first‑run trust (unsigned).

---

## 6. Ideas nobody does well yet

1. **A "what left my machine" receipt per dictation.** Each History entry lists the hosts contacted, bytes of audio/text, whether context was included and which model answered. The Wispr and Typeless controversies show trust is fragile, and no vendor makes this verifiable. OpenTypeless already logs the routes and timings.
2. **Show what clean‑up changed.** An optional diff (struck‑through fillers, highlighted rewrites) in History or the preview. Wispr's own critics called Auto Cleanup over‑aggressive; nobody shows the edits.
3. **Local and cloud STT racing each other.** Use the on‑device recogniser as a free hedge in parallel with the cloud. Pick whichever finishes first, or merge them by confidence. OpenTypeless already has hedging and a backup route; no competitor races local against cloud.
4. **Fully offline and polished, on both OSes, with zero downloads:** OS‑provided STT (SpeechAnalyzer / Windows on‑device) plus OS‑provided LLMs (Apple Foundation Models / Phi Silica). Competitors bundle 600 MB+ models or need Ollama.
5. **An open, reproducible dictation benchmark.** Voice Arena's dataset is private and vendors cherry‑pick their rank. An OSS harness (fixtures in `testdata/`, multilingual, long‑form, code‑switching) would be cited by everyone and would show OpenTypeless's long‑dictation edge.
6. **Correction learning that works in Electron/web apps.** DESIGN reports 205/205 watches failing in WeChat, Claude, Discord and Codex. Learning from *re‑dictations* and from History edits, plus a keystroke‑diff fallback, would make it work where everyone's AX‑based learning fails.
7. **Spoken undo and repair across apps** ("scratch that", "no, the second one"). Aqua says spoken undo isn't supported, and nobody does it reliably after the paste.
8. **A portable vocabulary/snippet format** (one open JSON schema with import/export adapters for Wispr, Typeless, Superwhisper, Aqua). This turns lock‑in into an onboarding advantage.
9. **Dictating prompts for agents.** Structure a ramble into a prompt and attach the selection, clipboard or screenshot as references (OpenLess's clipboard materials, Aqua Pen). Only a few apps do this, and none does it on both OSes with BYOK.
10. **The phone as a microphone for the desktop, with no app.** Pair a PWA over LAN by QR code (OpenLess has a LAN version). This gets 80% of the "mobile" value at S–M effort.

---

## 7. UI / visual‑design notes (for the Design Scout)

**Wispr Flow (benchmark for "calm and premium")**
- Brand system (rebrand Sep 15 2025, [wisprflow.ai/rebrand](https://wisprflow.ai/rebrand)): **Figtree** sans paired with an unnamed **editorial serif**. Soft neutrals named "Lumen" and "Pulse" with **subtle green accents** in CTAs. Gentle curves and soft corners. Motion is "restrained… slow fades", "Brand through rhythm, not noise". Illustrations are organic and sketch‑like. The UI philosophy is **"Zero UI"**: Flow lives inside other apps.
- Homepage ([wisprflow.ai](https://wisprflow.ai/)): huge headline with **italic emphasis** ("Don't type, *just speak.*"). A split demo turns a rambling message into a polished one, with inline tags ("Filler identified", "Correction identified") and a "Cleaning up…" state. A tone selector (Formal/Casual/Very casual) rewrites one sentence live. Speed bar compares 220 vs 45 wpm.
- Flow Bar: small pill at bottom centre that is always present at rest. It expands while listening into **white level bars on a dark capsule** and stops animating while processing, with no spinner. The pasted text is the success state. A ping sounds at start. It can be dragged and docked left/right ([help](https://docs.wisprflow.ai/articles/1790396454-move-and-dock-the-flow-bar-on-desktop); third‑party [UX reference](https://cdn.jsdelivr.net/npm/@agent-native/core@0.124.6/corpus/templates/clips/desktop/design-refs/wispr-ux.md), unverified). Design essay: "prioritized responsiveness over visible feedback" ([post](https://wisprflow.ai/research/designing-a-natural-and-useful-voice-interface)). Lesson from users: a bar that covers Gmail's Send button or the Dock gets hated ([Digital Trends](https://www.digitaltrends.com/computing/wispr-flow-asked-its-haters-what-was-wrong-and-more-than-700-people-answered/)). OpenTypeless's caret‑aware placement already avoids this.
- Hub: welcome, shortcut reminder, activity and stats. Dark mode arrived only in Oct 2026. Onboarding ends in a practice sandbox with fake Gmail/Notion and a before/after demo.

**Superwhisper (benchmark for "native macOS 26 power tool")** ([changelog](https://superwhisper.com/changelog), [home](https://superwhisper.com/))
- Adopted the macOS 26 look early: "macOS 26 design refresh", glass toolbar, native window controls, **glass buttons in the History selection bar**, dark‑mode‑matched app icon.
- Sidebar app (Home, Modes→"Transcribe", Vocabulary, Configuration). As of 3.5, **Home merges with History** ("scroll directly into History"). History uses **recording cards with hover‑to‑copy**. Meetings show a timeline with speaker avatars.
- Recorder: a "Classic" window shows mode, waveform, stop/cancel and a **context light**. A **mini pill** snaps into place, reveals stop on hover, and has a right‑click menu ([docs](https://superwhisper.com/docs/get-started/interface-rec-window)). A realtime "waveform cursor" appears when streaming.
- Delight: selectable **sound themes** (incl. "Mechanical"), **stat share card**, **WPM typing test** on Home, model library with download sizes and comparison.

**Aqua Voice (benchmark for "playful + technical")** ([aquavoice.com](https://aquavoice.com/), [llms.txt](https://aquavoice.com/llms.txt))
- Brand mark is a **"liquid glass" orb**. The site is light and minimal, with large bold headlines, many short sections and **full‑bleed wallpaper photos**. Product mockups sit inside real contexts (Messages, Slack, Mail, Notes, and terminal panels for Claude Code/Codex).
- The overlay is a small toolbar with the orb. Realtime words stream into the toolbar, and Edit Mode rewrites in place.
- Personality: **Aqua Pet** pixel desktop pet with plan‑tier cosmetics (Halo, Laser Visor), and **Aqua Pen** lets you draw on screen while you talk. They show how a utility can earn affection.

**Typeless** ([typeless.com](https://www.typeless.com/), [App Store](https://apps.apple.com/us/app/typeless-ai-voice-keyboard/id6749257650), [teardown](https://homepage-49u.pages.dev/20250215-architecture-behind-typeless))
- The hero is "Speak, don't type". It has a typing‑speed race graphic, scrolling grids of app icons, and personalisation/dictionary screenshots, including a **progress indicator for "Personalized style"**.
- App: an Electron Hub, a **click‑through floating bar that becomes clickable on hover**, and a **600×700 sidebar docked to the left edge** for Ask anything answers. The bar hides when media apps are frontmost. A later appearance update added dark mode and a heatmap with streaks (unverified).

**Others worth a look**
- **Monologue** — praised as "digital experience that feels analog" ([App Store](https://apps.apple.com/app/id6755956193)); Apple‑only, very restrained.
- **FluidVoice** — **notch‑aware overlay** around the MacBook notch, overlay size from pill to large, compact light/dark switcher, **global search** across dictations, meetings, dictionary and settings ([README](https://github.com/altic-dev/FluidVoice)).
- **Spokenly** — sells **"Notch" and "Capsule" recording styles** as a paid upgrade ([spokenly.app](https://spokenly.app/)), so overlay styling is something users will pay for.
- **Typeoff** — a Slack mockup with a **"Typeoff is typing"** indicator and an "Fn Hold to talk" hint ([typeoff.ai](https://typeoff.ai/)), a nice way to teach the gesture.
- **Handy** — v0.10 "begins a UI redesign" and a new onboarding ([releases](https://github.com/cjpais/Handy/releases)). It is the OSS baseline people compare against.

**Patterns that recur among the polished apps**
1. **One calm pill at rest, expanded only while active.** Motion is limited to level bars or a waveform. There is no spinner; the pasted text confirms success.
2. **Home = how to dictate + stats + recent history in one scroll** (Superwhisper 3.5, Wispr Hub). OpenTypeless's Home already follows this.
3. **Before/after demos with labelled edits** to teach what clean‑up does (Wispr, Typeless).
4. **Practice sandbox in onboarding** (Wispr). OpenTypeless has "Try it out".
5. **Personality layer**: sound themes, share cards, streaks, pets. Cheap to build and drives word of mouth.
6. **Light/Dark/System switch inside the app** (Wispr Oct 2026, Superwhisper Jun 2026), even though both follow the system by default.
