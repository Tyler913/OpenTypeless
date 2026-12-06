# UI audit, round 3: what still looks unfinished in 2.9.0, and what would look crafted

*Judge, 2026-12-06. `main` at `a93c109` (2.9.0). Pictures: the CI renders of 2.9.0,
`scratchpad/snapshots-2.9.0/snapshots-{macos-arm64,windows-x64}/` (paths below are relative to those folders; `mac/` is
`snapshots-macos-arm64`, `win/` is `snapshots-windows-x64`). For macOS I judged from the live captures
(`en-light-live`, `en-dark-live`: real Liquid Glass, key windows); every image is 1× (960 × 660 for a Settings page),
so a coordinate below is a point on macOS and a DIP on Windows. Pixel values were sampled with PIL.*

**How to read the scenarios.** The light scenarios are a first run (empty data folder); the dark ones are in use (a
seeded ledger, History, Scratchpad). So the in-use Home, History and panel have **never been seen in light mode**, and
the first run never in dark. Most Mac users run light mode. This is finding 12 and is fixed by WO-16, part 0.

**The owner's question was "what in the UI can still be improved".** Rounds 1–2 got the system right: tokens, a type
ramp, a size grid, every page at three window sizes, colour for state. What is left is not hygiene; it is the
difference between *tidy* and *crafted*. In five seconds a product designer would notice:

1. In light mode the selected sidebar row is a near-black slab, the darkest object in the window, on seven of eight
   pages, and a light grey one on Home. It shouts, and it changes from page to page.
2. Nothing on Home moves. The hero card is a number and an empty right half; there's no trend, no "today", no sense
   that the app has been watching you work. Competitors make the stats the reward (Wispr's Insights with streak heatmap
   and share cards, Superwhisper's stat share card and new Home, VoiceInk's dashboard).
3. Several places look like a control is missing or still loading: permission rows that are a bare label, grey squares
   where app icons should be, scroll-bar tracks inside empty text boxes, "Zero KB" on an empty History.
4. The first run has no warmth: grey on grey, a focused text box drawn with a 2 pt mid-grey border that reads as
   disabled, and a caption ending in white space.
5. On Windows, the second onboarding step is broken in 2.9.0: "OpenAI" sits alone on a second row.

None of these needs a new identity. Each is fixed by applying Ink & Ember more deliberately: ink as a *tint* rather
than a slab, amber where the user's voice has added up to something, crimson for "you are here".

---

## Findings, ranked by visible impact

Each finding gives the picture, the place, what is wrong, what a better product does, and the fix. "WO-n" says which
round-3 order takes it; "—" means noted, not ordered.

### 1. The light-mode sidebar selection is a black slab, and only sometimes (macOS) — WO-17

- **Where.** `mac/en-light-live/settings-en-{general,shortcut,providers,models,style,apps,history}.png`, the selected
  sidebar row (x 18–218). The fill at x 190 is **#1A1A1E** on those seven pages, but **#DCDCDC** on
  `settings-en-home.png`, where the Try-it box holds the focus so the list draws its unemphasised selection. The same
  #1A1A1E slab selects the note in `mac/en-light-live/scratchpad-en.png` (x 18–218, y 77–117). Dark mode is #545459 on
  every page (consistent, fine).
- **What's wrong.** It is the heaviest, highest-contrast object on the page, heavier than the 26 pt page title beside
  it, so the eye lands on the navigation instead of the content. It flips between black and light grey depending on
  which view has keyboard focus, so a user clicking through the pages sees the sidebar flash. Cause: the app accent is
  ink (`AccentColor` = `#2C2C30` in light), and AppKit draws a focused sidebar's selection in the accent.
- **What others do.** System Settings and Mail use the accent pill, but their accent is a mid-tone (blue, or Graphite's
  mid-grey), never near-black. Things 3, Bear, Craft and Linear draw their own soft selection: a tint of the text
  colour at about 8–12 %, the label in the text colour, the same whether or not the list has focus.
- **Fix.** A selection drawn by the app, identical in every focus state: a rounded rectangle (radius 8, the sidebar
  row's own inset) filled with `Brand.ink` at **8 %** in light (the sidebar glass is ≈ #F2F2F2, so the row comes out ≈ #E0E0E1) and
  **white at 10 %** in dark; the label and symbol in `Brand.ink` (`.primary`), the label in `headline` weight; unselected rows
  unchanged. Keyboard navigation, VoiceOver's "selected" and the attention dot stay. Same treatment for the
  Scratchpad's note list (WO-18) so the two lists match. Windows is already right (a subtle fill plus the 3 px ink
  indicator, `win/en-light/settings-en-general.png` x 4–228, y 166–201) and doesn't change.

### 2. Windows onboarding step 2: the fifth provider wraps onto its own row (regression in 2.9.0) — WO-18

- **Where.** `win/*/onboarding-*-2.png`, all 16 (x64 and arm64 × 4 languages × 2 themes); e.g.
  `win/en-light/onboarding-en-2.png`: OpenRouter, Groq, SiliconFlow, On-device on row 1 (y 165–226), **OpenAI alone at
  x 45–144, y 228–289**, then 70 px of the key card pushed below the fold so the models card is cut by the footer.
- **What's wrong.** The order also differs from macOS (OpenRouter, OpenAI, Groq, SiliconFlow, On-device in
  `mac/en-light-live/onboarding-en-2.png`), because the `RadioButtons` group lays out column-first. Cause: the
  round-2 follow-up (`b379e58`) dropped `Math.Floor` at `OnboardingWindow.cs:471`; five unrounded widths plus four
  8 px gaps now come to a hair over the row once layout rounding applies, and the uniform layout wraps the last item.
  It is the second screen every Windows user sees.
- **Fix.** Widths that can never overflow: compute in physical pixels, `floor((W − 8·4) · scale / 5) / scale`, and
  give the 0–4 px remainder to the row's trailing margin *or* (better) lay the five tiles out in a 5-column `Grid` of
  star columns inside the group's template-free container, keeping the `RadioButtons` semantics (WO-14's Narrator
  "1 of 5"). Acceptance: five tiles in one row in all 16 pictures, the last tile's right edge within **2 px** of the key
  card's right edge, order identical to macOS.

### 3. Home in use: a dashboard that doesn't move — WO-16

- **Where.** `mac/en-dark-live/settings-en-home.png` and `win/en-dark/settings-en-home.png`, the figures card
  (mac x 260–910, y 150–354). The headline row is "Time saved / **9 h 45 min** vs. typing at 100 wpm" and the 24 × 3
  crimson rule; to its right, from x ≈ 600 to 890, **nothing** (≈ 290 pt × 90 pt). At `wide-en-home.png` the empty
  stretch is ≈ 550 pt.
- **What's wrong.** Every number is a lifetime total. There's no shape over time, no "today", no sign of the habit
  forming. The heatmap (x 276–668, y 420–530) has no marker for today, so the eye can't find "now" in 280 squares. The
  crimson rule under the figure reads like a stray underline because nothing else on the card relates to it.
- **What others do.** Wispr Flow's Insights: WPM, total words, clean-up metrics, app breakdown and a **daily streak
  heatmap**, with streaks in the Hub's sidebar and share cards ([docs](https://docs.wisprflow.ai/articles/8760230576-your-usage-tab-track-your-dictation-stats-in-wispr-flow),
  [releases](https://releases.sh/wispr-flow/releases)). Superwhisper added a **stat share card** (2.16.0, Jun 2026) and
  a new Home that scrolls into History (3.5.0, Nov 27 2026; [changelog](https://superwhisper.com/changelog)). Apple's
  Screen Time and Fitness pair the big figure with a small bar chart of the last days, with today emphasised.
- **Fix (WO-16).**
  - **A 30-day trend beside the figure.** Left column: "Time saved" (`headline`), the figure (`display`), and the
    "vs. typing at 100 wpm" caption moved *under* the figure, then the crimson rule. Right column: 30 bars, one per
    day (words that day), bottom-aligned, height 56 pt / px, bar width = (column − 29 × 3) / 30 with a 3 pt gap,
    corner radius 1.5; days with words in `voiceFill` at 50 %, **today's bar in `voiceFill` at 100 %**, empty days a 2 pt
    stub in `fill.quaternary`; "Last 30 days" in `caption`, secondary, under the bars, trailing-aligned; scaled to the
    busiest of the 30 days; a dashed line (1 pt, secondary at 50 %, dash 3/3) at the 30-day average, as Screen Time
    draws it. Hidden (not squeezed) when the column would be under 160 pt.
  - **Today in the heatmap.** Today's square gets a 1.5 pt `caret` (crimson) ring, inset so the square keeps its size:
    the caret's meaning, "you are here".
  - The rest of the page (stats row, Spend, Recent) stays.

### 4. Home first run: grey on grey, a box that looks disabled, then white space — WO-16

- **Where.** `mac/en-light-live/settings-en-home.png`; `win/en-light/settings-en-home.png`.
  - The Try-it card (mac x 260–928, y 212–392) is #F7F7F7 on the #FFFFFF page; its text box is focused (as it should
    be), so it draws the 2 pt focus border, which is **#969698** (mid-grey) and reads as a disabled field rather than
    an invitation.
  - The empty box shows a legacy **scroll-bar track** at x 890–900, y 268–364 (CI has no trackpad, so AppKit uses
    always-visible scrollers; every mouse user sees the same).
  - Then three tips, a caption at y 541, and 114 pt of nothing to the bottom edge (more at `wide-*`).
  - Windows is the same shape (`win/en-light/settings-en-home.png`, the caption at y 569, then 82 px empty).
- **What's wrong.** The first screen after onboarding is the least branded screen in the app. Onboarding sets up the
  amber wash and the live mark, then Home drops both. The box is the call to action, and it's the dullest thing on the
  page.
- **What others do.** Wispr's onboarding and Hub teach through a practice sandbox. Superwhisper rebuilt its
  onboarding twice in 2026 (2.8.0, 2.13.0 toasts) and its Home in 3.5.0. Apple's empty states (`ContentUnavailableView`)
  always offer the frame of what's coming plus one action.
- **Fix (WO-16).**
  - **The Try-it card becomes the hero.** The onboarding's amber wash inside the card: `voiceFill` at 7 % light, 6 %
    dark, fading to clear over the card's top 120 pt. On the left of the title row, the brand mark (`VoiceBars`) at
    28 pt: ink at rest, **amber and moving while a dictation is recording**, crimson caret while processing (the
    panel's `StatusMark` logic). The text in `reading` (15 pt / px). The box borderless on
    `textBackgroundColor` with a 1 pt hairline (`separator`) at rest and, focused, a **1.5 pt ink ring at 35 %** plus a
    3 pt outer halo of ink at 8 % (Windows: the TextBox's own focus underline, unchanged). No scroller until the text
    overflows.
  - **The frame of the reward under the tips.** Instead of the caption alone: the Activity card in its empty state,
    full width — the same heatmap with every square empty and **today ringed in crimson**, titled "Activity" with
    "Each day you dictate fills a square" in `caption` at the title's end. It replaces "Hold Fn and talk. Your stats
    will show up here." The figures card and Spend still wait for the first dictation; no zeros are shown.
  - This reverses one round-1 choice ("instead of zeros and an empty grid") on purpose: the grid is not a zero, it's
    the shape of what the user is about to build, with "start here" marked on it.

### 5. Permission rows are bare labels (both platforms) — WO-17

- **Where.** `mac/en-light-live/settings-en-general.png`, "Microphone" (y 145–186) and "Accessibility" (y 187–228):
  a label and 620 pt of nothing. `win/en-light/settings-en-general.png`, "Microphone" (y 125–187) and "Keyboard &
  paste" (y 193–255): the same. The CI runner has granted both, so this is what a set-up user always sees.
- **What's wrong.** The first section of the first settings page looks like its controls failed to load. DESIGN.md's
  rule ("a granted permission shows no badge") was about not shouting; the result is a row that says nothing.
- **What others do.** Apple's Privacy & Security panes show a switch per permission; Windows 11 Settings' privacy pages
  show "On"/"Off" with a toggle. Neither ever shows an unadorned label.
- **Fix (WO-17).** A granted permission shows a quiet status at the row's end: a 13 pt `checkmark.circle` (Windows:
  Fluent `CheckmarkCircle` 16 px) and "Allowed" in `body`, both in the **secondary** text colour (no green: colour is
  state, and "fine" is the resting state). A missing one keeps its **Grant…** button. DESIGN.md's sentence changes.

### 6. Missing app icons and other "still loading" tells — WO-17

- **Apps page, macOS.** `mac/en-light-live/settings-en-apps.png`: Slack (x 262–282, y 133–153), Mail (y 543–563) and
  Terminal (y 604–624) are each a **grey #BDBDBD square** (`app.fill` in tertiary): the placeholder used whenever no
  icon is found, and always in snapshots. **Windows**: `win/en-dark/settings-en-apps.png`, a generic Apps glyph for
  Slack and Outlook. A list of grey squares is the most "unfinished" look in the app.
  - **Fix:** a **monogram tile** as the fallback on both platforms: 28 × 28, radius 7 (`Radius.keyCap`), filled with
    `fill.secondary` (Windows `ControlFillColorSecondary`), the app name's first letter (first grapheme; CJK works) in
    `headline`, ink. Real icons replace it as now. In snapshots, macOS may look up icons for apps that exist on the
    runner (Mail, Terminal) so CI shows both a real icon and a monogram (Slack).
- **Empty text boxes with scroll-bar tracks (macOS).** `settings-en-apps.png` x 910–920, y 400–456 (clean-up
  preferences); `settings-en-style.png` the clean-up preferences box (x 938–946); Home's Try-it box (finding 4).
  - **Fix:** `NoteEditor` (and the Try-it and onboarding boxes) hide the vertical scroller until the text overflows
    (overlay style on the enclosing `NSScrollView`, or `.scrollIndicators(.automatic)` with
    `scrollerStyle = .overlay`), and use the same field look as finding 4: hairline at rest, 1.5 pt ink ring at 35 %
    when focused.

### 7. History: an empty state that whispers, a toolbar that leads with storage, a glued diff — WO-18

- **Empty (first run).** `mac/en-light-live/settings-en-history.png`: a 30 pt glyph, "No dictations yet" in 13 pt
  `headline` at (594, 377), two body lines, and **no action**, centred in a 660 × 500 void. The toolbar meanwhile shows
  "**Zero KB**" (x 584–702) and a disabled export button. `win/en-light/settings-en-history.png` is the same, with "0 B".
  - **What others do.** Apple's `ContentUnavailableView`: a large symbol, a `title2`/`title3` title, a description and
    one prominent action.
  - **Fix:** the empty state at 40 pt symbol (`waveform.badge.mic` / the Fluent equivalent) in tertiary, "No
    dictations yet" in **`title2`**, the two lines in `body` secondary, and a bordered **Transcribe File…** button
    under them (the existing action). The storage chip and export button are hidden while History is empty.
- **In use.** `mac/en-dark-live/settings-en-history.png`:
  - **Toolbar order.** The toolbar leads with the storage chip "25 KB ⌄" (x 596–702): housekeeping first, the action
    last. **Fix:** Transcribe File… first, export second, storage last (and as a plain borderless menu with the
    `internaldrive` symbol, so it reads as status, not as a button).
  - **The diff glues words.** Under "What clean-up changed", "Um, ~~let's~~Let's" — the struck run and the inserted
    run touch with no space (x 530–624, y 347). Same on Windows (`win/en-dark/settings-en-history.png` x 539–627,
    y 351). **Fix:** rendering only, both platforms: when a removed run neither ends in whitespace nor is followed by
    a run that starts with whitespace, draw one unstruck space after it. `CleanupDiff` (the core, its fixture and
    VoiceOver summary) doesn't change, and Copy still copies the clean text.

### 8. The Scratchpad isn't on the tokens (macOS), and its selection is the black slab — WO-18

- **Where.** `mac/en-light-live/scratchpad-en.png`. The list titles are 13 pt medium, dates 11 pt, the header 14 pt
  semibold, the "Edited" line **11.5 pt**, the editor **14 pt** (`ScratchpadWindow.swift:242, 246, 261, 331, 389`): the
  last file with raw sizes outside the token lint. The editor isn't `reading` (15 pt, 6 pt leading) as DESIGN.md
  says it is. The selected note is #1A1A1E (finding 1). Windows' editor is 14 px (`ScratchpadWindow.cs:255`).
- **Fix.** `// design-tokens: strict` on both Scratchpad files; list title `headline`, date `caption`, header
  `headline`, "Edited" `caption`, the editor `reading` (15 pt, 6 pt line spacing / 15 px, `LineHeight` 21) on both;
  the list's selection drawn as in finding 1 (ink 8 % / white 10 %, radius 8).

### 9. The Providers page is one card on an empty page — not ordered

- `mac/en-light-live/settings-en-providers.png`: one card (y 118–286), then 370 pt of nothing. Apple's Internet
  Accounts shows the providers you could add as a list under the ones you have. A worthwhile later order ("Other
  providers": one row per provider not yet added, its one-line strength and **Add**), but lower payoff than 1–8.

### 10. Onboarding: a muddy dark wash, text-only tiles — WO-18 (wash), not ordered (tiles)

- **Dark wash.** `mac/en-dark-live/onboarding-en-1.png` top-left samples #322B1E at y 5, #2D281E at y 60: amber at 9 %
  over #1E1E1E reads as **brown**, not as warmth (`win/en-dark/onboarding-en-1.png` #332C20). **Fix:** dark mode
  `voiceFill` at **5 %** over the top 180 pt (light stays 7 % over 220 pt). Applies to the onboarding window only;
  Home's new hero card (WO-16) uses 6 % over 120 pt inside a card, where the card fill lifts it.
- **Focus ring on the key field.** `mac/en-light-live/onboarding-en-2.png` (x 56–518, y 254–278) and the try-it box
  `onboarding-en-3.png` (x 44–596, y 206–346): the same 2–3 pt mid-grey ring as Home. **Fix:** the finding-4 field look.
- **Tiles without marks.** `onboarding-en-2.png` tiles are names on grey slabs. Brand logos are trademarks and a
  monogram adds little; left as is.

### 11. Dark-mode switches are dim (macOS) — not ordered

- `mac/en-dark-live/settings-en-general.png`, "Restore clipboard": the on track is **#78787C**, the off track #3A3A3A,
  on a #252525 row. It reads, but as "dim" rather than "on". Windows dark draws on as near-white ink with a dark knob
  (`win/en-dark/settings-en-general.png`), which is clearer. The cause is `accent.system` dark = #757579, chosen so that
  AppKit's white text on the accent stays readable (WO-09). Any lighter accent breaks the selected sidebar row's white
  label, *unless* finding 1's own-drawn selection lands first. Revisit after WO-17: with the sidebar no longer drawn in
  the accent, the dark accent could rise to about #9A9AA0 (white on it is only needed for the default button and
  checkboxes). Not ordered now because it changes a token both platforms test.

### 12. The snapshots never show the in-use pages in light — WO-16 (part 0)

- The light scenarios start empty (`scripts/ci/run_snapshots.py:39-44`), so the heatmap, Spend, Recent, History's two
  panes, the panel's recent list and the Scratchpad with notes are seen in dark only; every round-3 change to them
  would otherwise be judged in one theme. **Fix:** one extra scenario per platform, `en-light-used`: English, light,
  seeded like the dark ones, rendering Home (default, narrow, wide), History (default, wide), the panel and the
  Scratchpad. (On macOS a non-live scenario is enough.)

---

## Area by area (what's good, what's not)

| Area | Verdict | Notes |
|---|---|---|
| **Visual hierarchy & density** | Good on settings pages; flat on Home | Settings pages are native grouped forms (mac) and Windows 11 cards: right. Home's hero card has one figure and an empty half (finding 3). History detail: header 13 pt semibold date, text in reading size, then ~200 pt empty above Copy — acceptable for a reading pane. |
| **Spacing rhythm & alignment** | Good | 24 pt between Home blocks, 16/20 padding, the sidebar logo aligned since WO-13. Recent's hairlines on wide Home run from the card's left edge at x 461 while the text starts at 477 (`mac/en-dark/wide-en-home.png`, y 630–744): inset them to 16 pt like a grouped form's separators (fold into WO-16). |
| **Typography** | Good, except the Scratchpad | Six styles, nothing under 11 pt / 12 px on token files. Scratchpad still raw (finding 8). |
| **Empty & first-run states** | Weak | Home first run (finding 4), History empty (finding 7), Providers (finding 9). |
| **Iconography** | Good, two holes | SF Symbols outline / Fluent consistently; the Apps placeholders (finding 6) and the empty permission rows (finding 5) are the holes. |
| **Colour use** | Too timid | Amber appears only in the heatmap and the logo, crimson only in a 24 × 3 rule. Findings 3 and 4 give each brand colour one more meaningful job (amber: your days of voice; crimson: today). The black slab (finding 1) is the one place colour use is too loud. |
| **Sidebar & window chrome** | macOS selection (finding 1); otherwise native | macOS 26 floating glass sidebar, traffic lights, no toolbar — right. Windows NavigationView with Mica (not visible in CI captures, which render the content only). |
| **Cards vs grouped forms** | Right | Forms for settings, cards for Home/History/onboarding, as DESIGN.md says. Light cards are #F7F7F7 on white: low contrast but exactly what macOS 26 grouped forms do, so the two read as one family. |
| **Home & History aliveness** | The biggest gap | Findings 3, 4, 7. |
| **Onboarding delight** | Good on macOS, broken row on Windows | Step 1 (tile, wordmark, three rows) and the finale are the best screens. Findings 2 and 10. |
| **Menu-bar panel / tray flyout** | Good | `mac/en-dark-live/popover-live.png`, `win/en-dark/popover-en.png`: status module, recent list, menu rows / icon band. Not ordered. A "today" line under the status module would add life later. |
| **Scratchpad** | Raw sizes, slab selection | Finding 8. |
| **HUD** | Frozen by the owner; fine | Not touched. The 420 × 110 captures show it crisp in both themes. |
| **Windows vs macOS parity** | Good, three drifts | Provider tile order and wrap (finding 2), dark switch rendering (finding 11), editor size (finding 8). |
| **"Default" or unfinished-looking** | — | Findings 5, 6, 7 (Zero KB) and the scroll tracks. |

## References beyond dictation apps

At the owner's request the comparison isn't limited to voice-typing apps. Each reference below is a pattern that can be
transplanted natively (SwiftUI on macOS 26, WinUI 3 on Windows 11), and each maps to a finding and an order. Where I
couldn't confirm a detail from a source in this run, it says "(product knowledge)": confirm by eye before quoting it.

| Reference | The pattern | Where it lands here |
|---|---|---|
| **Apple Screen Time** (System Settings → Screen Time; [Apple](https://support.apple.com/guide/mac-help/mchlf2c0c770)) | The headline figure ("Daily Average") sits over a **bar chart of the days**, with today picked out and the average drawn across the bars as a line. A total alone says nothing about rhythm. | Finding 3 → WO-16: the 30-day bars beside "Time saved", today's bar in full amber, and a **dashed average line** (1 pt, secondary at 50 %, dash 3/3) across the bars. |
| **Apple Fitness / Activity** ([Trends](https://apple.co/36ggRsf); HIG [activity rings](https://developer.apple.com/design/human-interface-guidelines/activity-rings)) | One colour per meaning, never decoration (the HIG forbids the rings as branding); "today" is the unit; a trend compares a recent window with a longer one. | Findings 3 and 4 → WO-16: amber only for *your voice over time* (bars, heatmap), crimson only for *today / you are here* (today's ring, the caret rule). No new colour is added. |
| **Windows Clock, Focus Sessions** ([Windows Insider blog](https://blogs.windows.com/windows-insider/2021/08/19/new-clock-app-for-windows-11-with-focus-sessions-rolling-out-to-windows-insiders)) | A daily-progress card with **today and the streak** as the first things read, in plain Fluent cards. Fluent done well for a habit. | Finding 3 → WO-16, Windows: the same chart and today ring in the Windows Home's figures card, as Fluent shapes (2 px radius bars, `CardBackgroundFillColorDefault`), no custom chrome. |
| **PowerToys 0.93 Dashboard** ([DevBlogs](https://devblogs.microsoft.com/commandline/powertoys-0-93-is-here-faster-command-palette-new-dashboard-ux-and-more/), [Neowin](https://www.neowin.net/news/powertoys-is-getting-a-big-dashboard-redesign/)) and **Windows 11 Settings Home** ([Microsoft](https://support.microsoft.com/en-us/Windows/Experience/exploring-windows-settings)) | A home of cards matching Windows 11 Settings, each card titled inside itself, 8 px overlay radius. | Confirms the Windows Home's structure (no change). WO-16 keeps every new element inside the existing cards. |
| **Things 3** ([Mac App Store notes on its glass sidebar](https://apps.apple.com/app/things-3/id904280696); selection style: product knowledge) | A calm sidebar: the selected list is a soft tint with the label in the text colour, the same whether or not the sidebar has focus. Two Apple Design Awards. | Finding 1 → WO-17 (sidebar) and WO-18 (Scratchpad list): ink at 8 % / white at 10 %, radius 8, never a black slab. |
| **Linear** (empty states as described by [saasui.design](https://www.saasui.design/pattern/empty-state/linear); onboarding per [Candu](https://www.candu.ai/blog/linear-onboarding-teardown)) | An empty state is one icon, one line, one action, **with the page's own structure still visible around it**; onboarding is short and drops you into making the first thing. | Finding 4 → WO-16: the empty Activity card shows the page's real structure with "today" marked, rather than a caption. Finding 7 → WO-18: History's empty state gets one action (Transcribe File…). |
| **Apple `ContentUnavailableView`** (SwiftUI, macOS 14+; Journal and Mail use it — product knowledge) | Large symbol, `title2`-class title, a description, a prominent action; the same component everywhere. | Finding 7 → WO-18: History's empty state built from it (Windows: the same three parts in a centred `StackPanel`, 40 px Fluent glyph, `SubtitleTextBlockStyle`, a standard, non-accent `Button`). |
| **Raycast 2026 onboarding** ([changelog 0.59](https://www.raycast.com/changelog/macos/0-59), [manual](https://manual.raycast.com/quickstart)) | Onboarding introduces the hotkey and lets you use it at once; later, a short contextual guide appears the first time a command runs. Teaching happens where the feature lives. | Finding 4 → WO-16: Home's Try-it card is the in-place practice, made the page's hero with the live mark answering the user's voice. |
| **iStat Menus 7** ([MacRumors](https://www.macrumors.com/2024/07/31/istat-menus-7-0-brings-new-features), [Michael Tsai's round-up](https://mjtsai.com/blog/2024/08/01/istat-menus-7)) | Its 7.0 dropdowns added large circle graphs; users pushed back that they cost too much space versus 6.0's compact rows. | Menu-bar panel (not ordered): when the panel gets a "today" line, it is one line of text, not a chart. Keeps E5's density. |
| **Wispr Flow rebrand** ([wisprflow.ai/rebrand](https://wisprflow.ai/rebrand)) | "Soft geometry: gentle curves, soft corners, generous spacing"; "restrained motion: subtle microinteractions and slow fades". | Findings 4 and 6 → WO-16/17/18: the softer field look (hairline at rest, 1.5 pt ring at 35 % focused) everywhere a text box is the call to action; the mark's motion only while the user speaks. |
| **1Password 8, Craft, Notion Calendar** (product knowledge) | List-and-detail apps whose rows carry a real icon or a monogram tile when there's no icon, never an empty grey square. | Finding 6 → WO-17: the 28 × 28 monogram tile on the Apps page. |
| **Windows Notepad / Files** (product knowledge) | The Windows 11 inbox apps' editors and lists: Mica around, a solid content layer, the selection indicator pill in lists, body text at the reading size. | Finding 8 → WO-18: the Windows Scratchpad keeps its look and moves the editor to the `reading` role (15 px, line height 21). |

What I did **not** take: Arc/Dia's coloured window themes and CleanShot's floating overlays (they'd fight the
capsule, which is frozen), Superhuman's celebratory empty-inbox art (a recurring "done" state, not a first run), and
Bartender/Ice (they manage other apps' menu-bar items; nothing to transplant to a single panel).

## What I'll check in the round-3 reviews (Judge's notes)

- **WO-16:** `settings-en-home.png` and `wide-en-home.png` in `en-dark`, `en-dark-live` and the new `en-light-used`: 30
  bars at the right of the figures card, today's bar amber (sample: R > 200, 120 < G < 190, B < 80), the others
  amber at 50 %; today's heatmap square ringed crimson (R > 180, G < 80, B < 90 on its border pixels). `narrow-de-home`:
  no overlap, the chart hidden or fitting. First run (`en-light-live`, `en-light`, Windows `en-light`): the wash in the
  Try-it card's top rows (light: R ≥ 250, B ≤ 245), no scroll track in the box, the empty heatmap with today ringed,
  nothing below it but the page. Parity side by side.
- **WO-17:** sample x 190 on the selected row of all eight `en-light-live` Settings pages: the same value on every
  page, luminance between 215 and 240 (no slab); dark between 50 and 70. Permission rows show the check and "Allowed"
  in all languages without clipping (de/fr). Apps: monograms (and real Mail/Terminal icons on macOS if looked up). No
  scroll track in any empty text box.
- **WO-18:** all 16 Windows `onboarding-*-2.png`: one row of five, order = macOS, last tile's right edge within 2 px of
  the key card. History empty state with `title2` title and the button; no "Zero KB". Diff: a space between "let's" and
  "Let's". Scratchpad: `grep -c "\.system(size:" ScratchpadWindow.swift` = 0 (except `token-exempt`), editor 15 pt.
  Dark onboarding top-left pixel ≤ #2A2620.
- Every order: `python3 i18n/check.py`, `python3 scripts/ci/test_design_tokens.py`, `scripts/ci` tests, prompts'
  SHA-256 unchanged, `dotnet test` from CI, both builds green. Read the diff against the owned files.

## Sources (competitors and platforms)

- Wispr Flow Insights / Usage tab: <https://docs.wisprflow.ai/articles/8760230576-your-usage-tab-track-your-dictation-stats-in-wispr-flow>;
  release notes: <https://releases.sh/wispr-flow/releases>; rebrand (Figtree + editorial serif, soft neutrals, green
  CTAs, "soft geometry", "restrained motion"): <https://wisprflow.ai/rebrand>.
- Superwhisper changelog (stat share card 2.16.0; new Home 3.5.0; History cards with copy on hover 3.3.0; glass
  buttons 3.0.2): <https://superwhisper.com/changelog>.
- VoiceInk (dashboard with activity, time saved, model performance): <https://tryvoiceink.com/docs>.
- Windows 11 Settings Home as cards: <https://support.microsoft.com/en-us/Windows/Experience/exploring-windows-settings>.
- Round 0's audit, still valid for the competitor survey: `research/ui-audit.md` §3.
