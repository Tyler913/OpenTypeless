# Round 11 competitor scan: features and UI/UX, with a settings-page focus

*Research scout, 2026-12-19. Web only, read-only. This builds on `docs/evolution/research/competitors.md` (2026-12-02), which has the full feature matrix, pricing and open-source landscape. It doesn't repeat that. Here the focus is the question for round 11: what the closest products do better, and above all **how their app screens are laid out**.*

## How to read the sources

- **[vendor]**: the product's own site, docs, help centre or changelog. It's reliable for *what exists and where it sits*, but its claims about quality are marketing.
- **[seen]**: I looked at the vendor's own product screenshots or video poster frames with the browser this session (Typeless release notes and help pages, the Typeoff homepage). These are vendor-made images, so they may be idealised, but the layout they show is real.
- **[review]**: independent press (TechCrunch, 9to5Mac, Digital Trends).
- **[review, competitor-written]**: "reviews" by Voibe, Voicy, Willow, Spokenly and similar. They are useful for facts nobody else states, but they are biased.
- **[prior]**: from the Dec 2 report and not re-checked here.
- **Not verified**: I couldn't run any app. Nothing here was measured. Wispr Flow's help-centre articles wouldn't render their bodies in the browser, so Wispr's in-app layout comes from text descriptions only, with no screenshots. Superwhisper's newest changelog entries (3.2–3.5, Nov 2026) appear in the Dec 2 report from search snippets, but the copy of the changelog I fetched stops at 3.0.2 (Oct 20). Treat those entries as unconfirmed.

## "Typof": what it most likely is

No product called "Typof" exists in search, on Product Hunt or in the App Store. The closest match is **Typeoff** (typeoff.ai, Samywise LTD). It is Fn-hold voice input for macOS, Windows, iOS and Android, and DESIGN.md already cites it twice. Other names I checked and ruled out: **TypeVoice**, an iPhone-only keyboard using Apple Intelligence; **Typify**, an unrelated App Store app; **Typegone**, a Product Hunt listing only. I treat "Typof" as Typeoff below. If the user meant something else, that section needs replacing.

---

## Per-product notes

### 1. Typeless (typeless.com): the direct inspiration

**Distinctive features**
- **Three named modes, each with its own key**: Dictate (Fn), Translate (Fn + Left Shift), and Ask anything (Fn + Space), which covers rewriting a selection, asking about read-only text, web search and quick actions. You can add several shortcuts per mode, including mouse side or middle buttons (v1.5 May 2026, v2.7 Sep 2026). Hands-free works by pressing the mode shortcut to start and Fn to finish (v1.2) [vendor: [macOS release notes](https://www.typeless.com/help/release-notes/macos)].
- **Help me write** (v2.8, Sep 22 2026): you describe what you want and get a draft, through the Ask anything key [vendor].
- **Several translation targets** (v2.0, up to 3). You pick one by hovering over the language label above the voice bar while speaking [vendor, seen: [set-multiple-target-languages](https://www.typeless.com/help/release-notes/macos/set-multiple-target-languages)].
- **Insights**: active days, current and longest streak, a GitHub-style heatmap (v2.3), and **share cards** for "My insights / My highlights / My activity" (v2.5) [vendor, seen].
- **Dictionary**: auto-added from your corrections (v0.4), filters All / Auto-added / Manually-added, CSV bulk import (v1.4), multi-select delete (v2.6), and a "capsule grid" layout instead of a list (v0.8) [vendor: [History & Dictionary](https://www.typeless.com/help/quickstart/history-and-dictionary)].
- **Personalization with a visible progress score** ("Overall personalization: 64%", broken down by app category such as AI assistants 92% and Messaging 86%), which you can switch off [vendor, seen: [v0.9.0 notes](https://www.typeless.com/help/release-notes/macos/personalized-smarter)].
- History has per-entry **Feedback**, Retry, Download audio, a "Keep history" retention setting from Forever to Never, and optional Cloud Sync [vendor]. Pricing: Free with a weekly cap, Pro at $12/mo billed yearly or $30 monthly, Ultra at $200/mo [vendor: [pricing](https://www.typeless.com/pricing)].

**UI layout [seen]**
- **The main sidebar has only three items: Home, History and Dictionary.** Its foot holds a "Get mobile app" card, a blue upgrade button ("Save 60%"), and a row of small icons for account, feedback, **Settings (gear)** and help. Settings isn't a sidebar page.
- **Home**: a large headline ("Speak, don't type"). Under it is a **card listing the three modes**, each with a one-line description ("Messy thoughts → Clear writing") and **its shortcut drawn as keycaps**. A "Popular use cases" grid of app icons follows. A **right rail** shows the stats (minutes, words, WPM, time saved), a small "Your data stays private" line, and a Refer-friends card. A Share button opens the share cards. The style is quiet, mostly monochrome, with blue reserved for data such as the heatmap.
- **Settings is a modal sheet over the main window, with its own secondary sidebar**: Account, Settings, Personalization, About, Help center ↗ and Release note ↗. The "Settings" item is **one long scrolling page with small icon-led group headers** (keyboard, globe for Language, mic for Microphone…). Every row is **two columns: a bold title with a grey one-line description on the left, the control on the right**. Controls include keycap chips with an ✕ and an "Add another" button, a dropdown, "Select language variants", and a "Microphone: Auto-detect (MacBook…) ›" row that opens a picker.
- **A complex setting opens its own small dialog**, and that dialog starts with an **illustration of where the setting shows up** (Translation targets shows the voice bar with the language label above it). Then comes a list with an "Add another language" link, sorted by drag.
- **History**: a title row with cloud-sync and "…" icons, then **the retention setting inline at the top** ("Keep history: Forever ▾"), then a **segmented filter** (All / Dictations / Ask anything) and **entries grouped by day**. Each entry is just a timestamp and the full formatted text (lists render as lists), with no metadata chrome. A toast reads "History synced".
- **Recording pill**: a dark capsule with ✕ on the left, a white waveform in the middle and a white ✓ button on the right [seen, v2.7 image].

### 2. Typeoff (typeoff.ai): "Typof"

**Distinctive features [vendor: [home](https://typeoff.ai/), [changelog](https://typeoff.ai/changelog), [docs](https://typeoff.ai/docs)]**
- Cloud mode **falls back to local Whisper when the network fails** (v1.0.51), the same idea as OpenTypeless's offline fallback.
- **Ask Anything**, Translation with its own shortcut, writing styles (formal/casual), and an adjustable "formatting intensity" (v1.0.52).
- **Detects your corrections and *suggests* adding the word to the dictionary** (v1.0.53) instead of adding it silently.
- **An achievement system with 27 badges and an achievement wall** (v1.0.57, can be turned off), plus a usage-report page.
- Triggers: Fn / Right Ctrl, F1–F12, two-modifier combos and mouse buttons. "Copy last transcription" in the tray menu. An optional **result popup window** for when pasting fails, with a setting to reduce popups.

**UI layout**
- The changelog says: "Settings redesigned with **tabbed navigation**" (v1.0.51). **Home** was redesigned with app status, **quick settings that open Settings at the exact option** (v1.0.66–67) and the last dictation. **History** was redesigned with date groups and fast search. The floating indicator sits at the bottom of the screen, with optional cancel/finish buttons [vendor; no app screenshots found].
- The site is dark, with neon-green accents, a serif headline, a side-by-side "~60 WPM typing vs 240 WPM voice" live demo, and **raw → cleaned example pairs for each clean-up feature** (Auto Punctuation, Filler Removal, Casual to Polished, Self-Correction, Auto Structuring) [seen]. The "Raw / Typeoff" card pair is a good pattern for explaining strength levels.
- I found no independent review. Pricing isn't published beyond "free forever tier".

### 3. Wispr Flow (wisprflow.ai): the category leader

**Distinctive features [vendor: [what's new](https://wisprflow.ai/whats-new)]**
- **Auto Cleanup levels shown as cards with examples** in the Style tab: None, Light (default) and Medium. High and Full were withdrawn after complaints [vendor: [Auto Cleanup doc](https://docs.wisprflow.ai/articles/4283510616-auto-cleanup-control-how-much-flow-edits-your-dictation-beta)]. **Styles** set the tone (Formal / Casual / Very casual / Excited) per app category (Messaging, Work, Email, Other) [review: [TechCrunch](https://techcrunch.com/2026/05/02/the-best-ai-powered-dictation-apps-of-2025), [AlternativeTo](https://alternativeto.net/news/2025/10/wispr-flow-introduces-personalized-text-formatting-by-app-type)].
- **A no-sound warning** and a **"Speaking a different language?" card** that offers to add the language (Oct 9, Sep 28). **A microphone ranking** with automatic fallback, a clamshell switch, and virtual mics listed under "Show other devices" (Jun 24, Aug 21).
- **Dictionary entries can be corrections** ("misspelling → correct spelling"), with CSV import that shows a preview and the skipped rows before anything is saved [vendor: [dictionary doc](https://docs.wisprflow.ai/articles/4052411709-teach-flow-your-words-with-the-dictionary)]. Snippets support rich text.
- **One "Your Flow" insights page** (Dec 15): streaks, words, speed, a breakdown by app, a voice profile and one-click sharing. History has 14 days of audio playback, and failed dictations can be retried from the Hub.
- Scratchpad (⌥S), Transforms (rewrite a selection), 20-minute sessions, a draggable Flow Bar that docks to the screen edge, dark mode (Oct 19), and a language picker in the Flow Bar.

**UI layout**
- **Hub sidebar**: Home, Dictionary, Snippets, Style, Scratchpad, Insights/Your Flow, plus Notetaker. **Settings and Help sit at the bottom of the sidebar** [vendor: [navigating doc](https://docs.wisprflow.ai/articles/5096240724-navigating-the-wispr-flow-app-desktop-ios-and-android)]. Settings has **only five sections: General** (Shortcuts, Microphone, My languages), **System** (launch at login, Flow Bar, notifications, Dock), **Account, Plans & Billing, and Data & Privacy**. What changes the *output* (Style, Dictionary, Snippets) lives in the main sidebar. *Machinery* lives in Settings.
- **Home** is the welcome, your shortcut, word count and stats, and **history grouped by date with search and copy/flag on hover**.
- **Onboarding**: sign in, permissions, a mic test with a level meter, the hotkey, language, then a **practice sandbox with a simulated Gmail and Notion** and a before/after clean-up demo [prior; third-party UX notes, unverified].
- **Visual style** (website and help centre, [seen]): a warm cream background, an **editorial serif for headings** with a clean sans for body, dark rounded CTAs, and a dark "Need a hand?" card with a soft warm gradient. The brand calls the app "Zero UI".
- Lesson from users [review: [Digital Trends](https://www.digitaltrends.com/computing/wispr-flow-asked-its-haters-what-was-wrong-and-more-than-700-people-answered/)]: the bar covering app controls and an over-eager clean-up that changed words were the top complaints.

### 4. Superwhisper (superwhisper.com): the power-user Mac app

**Distinctive features [vendor: [docs index](https://superwhisper.com/docs/llms.txt), [changelog](https://superwhisper.com/changelog)]**
- **Modes**, each with Preset, Tone, Polish, Language, Voice model, Language model, "Activate for apps" and its own shortcut. **The Tone slider (Casual → Formal) shows a live example sentence for each step**, and **Polish has three levels (Light / Standard / Heavy)** with one-line descriptions [vendor: [modes](https://superwhisper.com/docs/modes/modes.md)]. Auto-activation can target apps, website URLs or **whole categories** (Mail, Messaging, Coding, Terminal, Browsers). Once set, the button shows the apps' icons.
- **Model library with 1–10 Speed and Accuracy ratings, size ("476 MB" or "Cloud"), language, translate ✔/✖ and a Free/Pro badge**, grouped under "Superwhisper (Cloud)" and "Whisper Models (Local)". Sub-tabs split Voice Models from Language Models, and **Add Model** handles BYOK [vendor: [voice models](https://superwhisper.com/docs/models/voice.md), [AI models UI](https://superwhisper.com/docs/get-started/interface-ai-models)].
- **Sound while recording**: Keep playing / Pause / Mute / Lower / Muffle. Sound themes: Simple, Classic, Mechanical. The recording window style can be Classic, Mini or None.
- **A context light** in the recorder that comes on when clipboard or selected text was captured [vendor: [recording window](https://superwhisper.com/docs/get-started/interface-rec-window.md)]. Cancelling a recording longer than 30 s asks for confirmation.
- Meetings (3.0, Oct 2026) got a tab of their own, History moved onto Home, and the History selection bar uses glass buttons (3.0–3.0.2) [vendor].

**UI layout**
- Sidebar: Home (with recent recordings → "See all" History), Dictate (the Modes list), Meetings, Vocabulary, AI Models… **Settings is a sheet over the main window, opened from the bottom of the sidebar**, with panes for Appearance, Sound, Shortcuts, Application, Models and Advanced [vendor: [essential settings](https://superwhisper.com/docs/get-started/essential-settings.md)].
- **The Modes list** has rows of name, the apps it activates for and its models, a **green dot for the active mode**, drag to reorder, and right-click to Set / Duplicate / Delete.
- **Each shortcut row has its own ✕ (disable) and a reset arrow when changed**. Toggle and Send can be a modifier double-tap.
- Critique [review, competitor-written: [Voibe](https://www.getvoibe.com/resources/superwhisper-review/)]: the mode system is settings-heavy for new users.

### 5. Aqua Voice (aquavoice.com): accuracy plus personality

**Distinctive features [vendor: [llms.txt](https://aquavoice.com/llms.txt)]**
- **Realtime Mode** (words stream into the toolbar), **Edit Mode** (rewrite a selection in place) and **"Send it"** (say it to insert and press Enter). The **Send Command** setting offers Auto / Enter / ⌘-Enter / Paste only.
- **Custom Instructions**: plain-language rules ("use lowercase in Slack"), like ChatGPT's custom instructions, instead of a settings grid. The dictionary keeps your casing, and **Replacements** autofill phrases ("my address") [review: TechCrunch].
- **Deep Context**: one screenshot at dictation start, off by default and not kept. Privacy Mode is off by default.
- **Aqua Pen** (draw on screen while dictating, and a screenshot is pasted after your words), **Aqua Pet** (a pixel pet that levels up), and a friends Leaderboard (Dec 2026).
- Vendor latency claim: start in under 50 ms, final text at a median of 365 ms after release (Mac, Nov 12 2026). Claims #1 on Voice Arena's Dictation Bench. Both are unverified.

**UI layout**: sections for Keybindings, Stats, Send Command, Pet, Replacements, History, Privacy Mode and Deep Context [vendor]. A floating bar that the pet replaces when Pet is on. I found no screenshots or text describing the main window layout.

### 6. MacWhisper (goodsnooze): files first

**Distinctive features**
- **v14 (Jul 2026) Editor View**: edit the transcript in place, add paragraphs, reassign speakers, favourite passages. **The AI services screen was redesigned to be clearer**. Deepgram EU/US region and filler-word controls, Gladia BYOK in 14.1 [review: [9to5Mac](https://9to5mac.com/2026/07/14/macwhisper-14-launches-with-a-new-transcript-editor-faster-performance-more/)].
- Batch and folder transcription, YouTube links, exports to SRT/VTT/DOCX/PDF/Markdown/HTML/CSV, and a meeting recorder that detects Zoom and Teams [review, competitor-written: [Voibe](https://www.getvoibe.com/resources/macwhisper-review/)].
- v15 runs dictation AI prompts on **Apple's on-device model** (macOS 15+) [prior: TidBITS].
- System-wide dictation exists only in the Gumroad build and is a secondary feature (Voibe scores it 5/10).

**UI layout**: I found no layout description in sources I trust this session. MacWhisper 11 (Dec 2024) was a "friendly redesign" [9to5Mac headline, not read].

### 7. VoiceInk (tryvoiceink.com): open source, SwiftUI, Mac

**Distinctive features [vendor: [docs](https://tryvoiceink.com/docs), [navigation](https://tryvoiceink.com/docs/app-navigation), [modes](https://tryvoiceink.com/docs/power-mode)]**
- **Modes chosen by priority**: the mode's own shortcut, then the matching app or website, then the default. **⌥1–9 switches modes while recording**. Onboarding **creates Dictation as the default mode, plus Enhancement and Email if you connected an AI provider**.
- **Dictionary** has Auto Learn, Word Replacements, Vocabulary, **a separate Filler Words list**, and import/export.
- **The AI Models catalog has filter chips** (Local / Cloud / Transcription / Enhancement / Custom) and search, and **puts recommended models first with a "Show All Models" button** [vendor: [AI models](https://tryvoiceink.com/docs/ai-models)]. Recommended-model tables show "Best for", "Live text" and cost [vendor: [recommended](https://tryvoiceink.com/docs/recommended-models)].
- History → **Analyze** and Dashboard → **View Insights** compare model speed. Assistant Mode, Custom Commands, a Markdown journal, local CLI models.
- Price: $25–$159 one-time, macOS 15+ [vendor: [home](https://tryvoiceink.com/)].

**UI layout [vendor]**: sidebar of Dashboard, Modes, Transcribe, History, Dictionary, AI Models, Audio, Settings and VoiceInk Pro. **⌘F searches every setting, page, mode and model, including informal words ("hotkey", "mic", "um")**, with arrow keys and Return to jump. Mode rows have a per-row on/off switch, drag to reorder, and right-click to Duplicate / Set as Default / Delete.

### 8. Willow Voice (willowvoice.com)

**Distinctive features**
- **Willow Scribe / AI Mode**: a few spoken words become a full draft in your voice [vendor: [home](https://willowvoice.com/); review: TechCrunch].
- Style-matching learned from your edits, an auto-learning dictionary, Shortcuts (snippets), whisper mode, and **Offline Mode on Mac and iOS (off by default)** [vendor; review, competitor-written: [Voibe](https://www.getvoibe.com/resources/willow-voice-review/)].
- Vendor claims: text "in as little as 200 ms", SOC 2 II, HIPAA, zero retention. All unverified.
- Complaint [prior]: nag notifications you can't turn off.

**UI layout**: I found none described. Voibe says only that the settings are "consistent across platforms". Not verified.

### 9. Baselines: Apple Dictation and Windows Voice Typing

- **macOS Dictation** [vendor: [Apple](https://support.apple.com/guide/mac-help/use-dictation-mh40584/mac)]: a mic key or shortcut, several languages with a **language indicator next to the cursor** that switches languages, no length limit (it stops after 30 s of silence), auto-punctuation, and spoken punctuation and emoji. In macOS 27, an on-device model fixes spelling, punctuation and capitals (English, M3 or later, 12 GB or more). Settings are **five rows** in System Settings → Keyboard → Dictation. There is no vocabulary, no clean-up level and no history.
- **Windows Voice Typing (Win+H)** [vendor: [Microsoft](https://microsoft.com/en-us/windows/learning-center/how-to-use-voice-typing)]: a floating panel with a mic button and a **gear inside the panel** for Voice typing launcher, Auto punctuation and, on Copilot+ PCs, **Fluid dictation** (on-device grammar and filler clean-up) [review: [ElevenForum](https://www.elevenforum.com/t/enable-or-disable-fluid-dictation-in-voice-typing-on-windows-11.42286/latest)]. It needs the internet for recognition.
- *Lesson*: the baselines keep every setting inside the surface where it's used (the cursor indicator, the panel's gear). That is the bar for "simple".

---

## Synthesis

### 1. Top 8 feature gaps or ideas worth adopting (value ÷ effort, best first)

| # | Idea | Who has it | Effort |
|---|---|---|---|
| 1 | **"No sound" and "different language?" nudges in the capsule**: warn while recording when the input stays silent, and offer to set the spoken language when the detected language isn't the configured one. | Wispr (Oct 9, Sep 28) | S |
| 2 | **Several translation targets, switchable from the capsule** (hover or click the "→ EN" label to pick another). | Typeless 2.0 | S–M |
| 3 | **Dictionary as correction pairs plus suggested adds**: "misspelling → right spelling" entries, CSV import with a preview and skipped-row report, and *suggest* (not silently add) learned words with Accept/Dismiss. Also filters Auto / Manual and multi-select delete. | Wispr, Typeoff, Typeless | S–M |
| 4 | **Several shortcuts per action, including mouse buttons and modifier double-tap**, plus a per-row ✕ to disable and ↺ to reset. | Typeless, Superwhisper, Wispr (Mouse Flow), Typeoff | M |
| 5 | **Share card and streaks** from Home stats (OpenTypeless already has the heatmap and time saved): a "My insights" image to export, and current and longest streak. | Typeless v2.3/2.5, Wispr Dec 15, Superwhisper, Typeoff achievements | S |
| 6 | **"Help me write" with no selection**: speak an instruction and get a draft, using the cursor context. The edit-selection plumbing already exists. | Typeless 2.8, Willow Scribe, OpenWhispr | S–M |
| 7 | **Custom instructions in plain language** per app or overall ("lowercase in Slack, no full stop"), shown as a text box next to the existing app profiles. | Aqua, VoiceInk prompts | S |
| 8 | **Sound while recording: pause, lower or mute other audio** (OpenTypeless has an output mute; extend it to *pause media* / *lower*). Optionally sound themes. | Superwhisper (Pause, Lower, Muffle), Wispr ping | S |

*Also considered but ranked lower*: modes chosen by priority with ⌥1–9 switching (VoiceInk); a live "context captured" light (Superwhisper); a result popup when pasting fails (Typeoff); Aqua-style "send it" (OpenTypeless already has a send key).

### 2. Top 8 UI/UX patterns worth adopting, especially for settings pages

| # | Pattern | Product |
|---|---|---|
| 1 | **Split the sidebar into "what you use" and "machinery"**: main nav holds only the pages you come back to (Home, History, Vocabulary & Style), and the machinery (General, Shortcut, Providers, Models, Apps) goes into **a Settings sheet with its own secondary sidebar** reached from a gear at the sidebar foot. This is the "二级菜单" the user liked. | Typeless (3 items + modal settings with nav), Wispr (Settings at sidebar bottom, 5 sections), Superwhisper (settings sheet) |
| 2 | **Two-column setting rows**: bold title with a one-line grey description on the left, a single control on the right; groups introduced by a small icon and heading, one long scroll per settings section. Use it on *every* settings page, not only General. | Typeless Settings, Windows 11 Settings |
| 3 | **Choices shown as cards with a before/after example**: clean-up strength (Off / Light / Standard / Polished) as four cards, each showing the same sentence processed. Do the same for Style tone. | Wispr Auto Cleanup cards, Superwhisper Tone slider with example, Typeoff raw → cleaned pairs |
| 4 | **The Models page as a short "recommended" list with ratings, "Show all" for the rest**: each model row shows Speed and Accuracy bars (or ★), price per hour or per 1M tokens, local/cloud badge and size; Voice vs Clean-up as two sub-tabs or a segmented control; backups, hosts and timeouts tucked behind a "Fallbacks…" or "Advanced" disclosure. | Superwhisper (ratings, sizes, Voice/Language sub-tabs), VoiceInk (recommended first, filter chips, "Show All Models") |
| 5 | **Small focused dialogs for multi-value settings, each starting with an illustration of where it appears** (translation targets, backup provider, per-app profile). This keeps the main page one row per setting. | Typeless "Translation targets" dialog |
| 6 | **Home as a "how to use it" card with keycaps**: one card listing Dictate / Translate / Edit selection / Scratchpad, each with a one-line "messy → clear" description and its shortcut drawn as keycaps; a quiet stats rail; **quick-setting chips that jump to the exact setting**. | Typeless Home, Typeoff Home (v1.0.66–67) |
| 7 | **Calm History**: day groups, the text itself as the hero (rendered lists), segmented filter (All / Dictations / Translations / Edits / Files), the retention setting inline at the top, metadata only in a details panel. | Typeless History, Wispr Hub, Superwhisper info sidebar |
| 8 | **Onboarding that ends in a practice sandbox**: a fake chat or email box where the first dictation lands, plus a before/after demo, then land on Home. Onboarding also *creates* sensible defaults (e.g. built-in app profiles) instead of asking. | Wispr (sandbox), VoiceInk (creates default modes) |

*Visual notes*: Typeless is near-monochrome, uses a single blue for data and keycaps as decoration, and has a lot of white space. Wispr has a warm cream ground with an editorial serif for headings. Typeoff is dark with a neon accent. All three keep one accent colour and let type and spacing carry the hierarchy. The recording pill has converged on a **dark capsule: ✕ | waveform | ✓** (Typeless, Wispr).

### 3. What OpenTypeless clearly does better (keep it)

- **Long-dictation reliability**: chunking at pauses, per-chunk retries, speculative tail, hedged clean-up, every recording saved for retry. Wispr caps sessions at 20 min, and Typeless reportedly at 6–9 min [prior].
- **True BYOK across many providers with no account**, plus **per-dictation cost and spend limits**. Nobody else shows BYOK spend.
- **Showing what clean-up changed** (a strikethrough diff in History). None of the products above has it, yet over-eager clean-up is Wispr's own top complaint.
- **Automatic on-device fallback when offline**. Only Typeoff advertises the same.
- **Native SwiftUI and WinUI 3 on both OSes**. Typeless is Electron, Wispr's Windows build is reportedly Electron, and VoiceInk and Superwhisper are Mac-first.
- **Settings search with landing on the exact row** already matches VoiceInk's ⌘F. Keep it when restructuring.
- **Clean-up with four strengths and layouts chosen by destination app**, a translation chord, edit selection, a scratchpad, file transcription with audio replay, CJK and mixed-language care, and privacy defaults (no telemetry, context off).
- **Free and MIT-licensed**, against $12–30/mo (Typeless Ultra is $200/mo).
