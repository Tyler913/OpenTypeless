# Design direction, round 9: from "tidy settings form" to an app with a face

*Art director / scout, 2026-12-14. Input for the round-9 Judge and Workers. Read after `../../DESIGN.md` §UI,
`reference-apps-round4.md`, `competitors.md` §7 and `visual-notes-round5.md`; this page doesn't repeat them. Pictures
are the CI pictures of 2.14.1 (`shots/main/macos/…`, `shots/main/windows/…`). Code paths are relative to
`macos/Sources/OpenTypeless/` and `windows/src/OpenTypeless/`.*

The owner's brief: the UI still doesn't look good; learn from better-designed apps; be bold rather than polish. Limits:
every feature and every setting stays; both platforms change together and stay native (SwiftUI on macOS 26 with Liquid
Glass, WinUI 3 / Fluent on Windows 11); the HUD capsule's look is frozen.

---

## 1. Diagnosis: why 2.14.1 looks unattractive

Rounds 3–8 fixed hundreds of defects, so nothing on screen is *broken*. What remains is a lack of design, not a pile of
bugs. Eight causes, each visible in the pictures:

1. **Every page is the same page.** General, Shortcut, Vocabulary & Style, Apps, Providers and Models are the same
   720 pt column of the same 12 pt grey cards holding the same 44 pt rows
   (`macos/en-light/settings-en-general.png`, `…-style.png`, `…-models.png`). Cover the title and you can't tell them
   apart. No page has a shape of its own: nothing says "this is where your key is" or "this is your speech pipeline".
2. **A column of grey squares.** Every row leads with a 28 pt grey tile holding a grey glyph. General alone shows ten
   in one screen. They carry no information (every tile is the same tone), and they make the eye read down the tiles
   instead of across the titles. Some glyphs are weak or repeated: `Aa` stands for "Fit to surrounding text", "Learn
   my writing style" and the Vocabulary & Style sidebar item; Windows' "Undo last insertion" tile is empty
   (`windows/en-light/settings-en-shortcut.png`); providers and apps are grey letters (O, O, G, S…).
3. **Grey on white, no depth.** On macOS the cards are about 245 on a 255 canvas, a contrast of about 1.04:1
   (`macos/en-light/settings-en-general.png`). The page reads as a wash with faint outlines, and in Dark Mode as dark
   grey on dark grey. Windows looks better because it inverts this: white cards on grey Mica
   (`windows/en-light/settings-en-general.png`).
4. **A flat type hierarchy.** It jumps from a 26 pt page title straight to 13 pt for everything else: section titles,
   row titles, values and buttons. Nothing ranks the dictation key above "Press Return after inserting", or the
   clean-up model above "Host". Pages have a headline and then a list.
5. **Colour exists only in one card.** The brand (amber voice and crimson caret, the logo) appears in the sidebar's app
   tile and Home's heatmap and nowhere else. Settings pages are 100 % grey and ink. The rule "colour means state" was
   right against decoration, but applied everywhere it leaves the app with no personality. The strongest object on
   General is a near-black switch.
6. **Empty space with no purpose.** At 1600 pt wide, Home is a 900 pt column with about 350 pt of nothing on each side
   and 200 pt under it (`macos/en-light-used/wide-en-home.png`). In the default window, History's detail pane is about
   60 % empty under a two-line dictation (`…/settings-en-history.png`). Spend's card is mostly white space for $0.23 (the
   owner's note).
7. **Too many boxes, too much text where it doesn't help.** First-run Home stacks four boxes: a warning banner, a try-it
   card, a tips card and a grey heatmap of 300 empty squares (`macos/en-light/settings-en-home.png`). The first
   onboarding page has 63 words in three paragraphs (`…/onboarding-en-1.png`). Row titles are sentences ("Save to
   Scratchpad when there's nowhere to type").
8. **Controls without rhythm.** Models' right column has pickers 120, 180, 280 and 330 pt wide, with a text field and a
   list button under a picker (`…/settings-en-models.png`). History's action bar mixes four button styles: labelled
   bordered, icon with menu, icon split button and red icon (`…/settings-en-history.png`). Providers is a dump of
   identical "Add" rows (`…/settings-en-providers.png`, and about 17 cards on Windows).

In short, it looks like a well-built preferences form. The apps the owner admires (Raycast, Things, Linear, Wispr
Flow, CleanShot) each have **one strong idea per screen, a real type ramp, depth and a little brand colour placed on
purpose**.

---

## 2. What the reference apps do now (research, Dec 2026)

**[read]** means read this session; **[recalled]** means from prior familiarity, not re-checked. Sources are at the
end. Earlier rounds' findings (settings search, ⌘1…, tray menus, About, title-bar control) are already in
`reference-apps-round4.md` and are not repeated.

| App | Concrete pattern | Where it goes here |
|---|---|---|
| **macOS 26 System Settings** [recalled] | Each pane opens with a **header block**: a large coloured icon tile, a bold title, one line of description, then the grouped form. The sidebar uses **coloured rounded-square icons**. | Page masthead with a page-hue tile; coloured sidebar tiles. |
| **Windows 11 Settings** [read + recalled] | Pages are white `SettingsCard`s on Mica. The Home page uses **interactive cards with direct actions** ("Recommended settings", Bluetooth devices), not links. System and Bluetooth pages open with a **hero card**. Nav icons are coloured Fluent glyphs. | Raised cards on the canvas; Home's setup checklist and mode tiles act in place; coloured nav glyphs. |
| **PowerToys 0.93 dashboard** [read] | "Quick launching, shortcuts, and utility toggles now sit in separate sections… see what's on, what's off, and what shortcuts you've got at a glance". | Home's **Modes** row (Translation, Edit selection, Live preview, Learn style) as toggle tiles with their chords. |
| **Linear UI refresh** [read] | LCH colour from three inputs (base, accent, contrast), with "more neutral" chrome. **Inter Display for headings** "to add more expression". The 2026 refresh made the **sidebar dimmer so content stands out**, and **redrew and resized icons**. A **settings homepage** shows "what they can do". | Display-optical headings (SF Pro Display or Segoe UI Variable Display at 28); a quieter sidebar beside raised content; one redrawn glyph set. |
| **Linear Liquid Glass** [read] | Glass only for navigation chrome (tab bar) and **variable blur at scroll edges**; no glass in dense content ("purpose-built, disciplined"). A solid outline under Increase Contrast. | Glass only for History's floating action bar, the Scratchpad toolbar and the scroll-edge effect; never on cards. |
| **Raycast 2.0** [read] | "Every pixel is new". Liquid Glass "in tasteful ways to enhance the functional nature". The **hotkey recorder takes single modifiers and left/right sides**. **Interface Size** (Default / Large / Larger). | A big keycap picker on Shortcut. (Interface Size is noted but not proposed: it's a new setting.) |
| **Things 3** [read: design guide] | About **95 % neutral**; colour only where it means something (a yellow Today star, red deadlines). Rows 12 × 16 padding; expanded details indented 44 to line up with the title; springs of 0.3 response. | Rows without tiles, with text at a 44 pt inset; page hues limited to identity. |
| **Spotify Wrapped** [read: design analysis] | **Numbers as graphic form**: oversized numerals on solid fields; a small palette; "measured variety", two or three card looks; brief entrance animation, then static. | Home: a 56 pt hero figure with small units, tiles of 28 pt numerals, count-up on first appearance. |
| **Wispr Flow** [read] | Insights: WPM with a ranking, total words with a "% this month" badge, **usage by kind of app**, and a **streak heading plus day grid** shaded by word bands. Every view makes a **share card**. Hub: history grouped by date, hover to copy. Brand: Figtree with an editorial serif, soft neutrals (from `competitors.md`). | Home's stat tiles with a trend line; streak as a heading over the heatmap. (Share card noted, not proposed: it's a feature.) |
| **Superwhisper 3.x** [read] | "macOS 26 design refresh"; **glass buttons in the History selection bar**; **recording cards with hover-to-copy**; Home scrolls into History; stat share card; History detail shows prompt and mode in a right sidebar. | History's glass action bar; meta chips in the detail header. |
| **CleanShot X** [read] | Settings that **teach**: "dynamic hints that change to reflect the current status of a setting", live previews of what a setting does. | A live preview under Clean-up strength (one sample sentence per level); Capsule position as a picture picker. |
| **Monologue** [read] | Dark charcoal brand (#272727). The site shows **modes as chips** (Chatting, Email, Notes, Coding) and the **dictionary as a chip card** ("Every, LLM, Airdrop"). | The vocabulary chip cloud as the Vocabulary & Style hero; App layouts shown as chips. |
| **1Password 8, Arc, Craft, Notion Calendar** [recalled] | 1Password: a coloured category tile per item; detail views with a large header (icon 48 + title 24). Arc and Craft: one confident brand hue on a quiet canvas; generous radii (12–16); content cards that lift. Notion Calendar: a strong type ramp with very little chrome. | Monogram marks on hue tiles for providers; real app icons for Apps; raised cards. |

**Patterns that recur among the best:** (a) each screen has one hero object; (b) raised content on a quiet canvas;
(c) display-size headings and numerals; (d) colour as identity in navigation, never as decoration in content; (e) live
state shown in place (keys that light, toggles in tiles, previews); (f) glass only on floating chrome.

---

## 3. Three directions

### A. "Paper": quiet, typographic

*Borrows from Things 3, Linear and Notion Calendar.*

- **Surfaces.** No cards at all. Rows sit on the canvas, separated by hairlines; sections are separated by space alone
  (40 pt).
- **Type.** Page titles at 34 bold Display; section labels at 11 semibold in secondary text; rows at 13.
- **Colour.** One accent (ink). Amber and crimson stay on Home and the capsule.
- **Density.** Low, on a 12-column grid; a 680 pt reading column.
- **Iconography.** None in rows; monochrome glyphs in the sidebar.
- **Motion.** Fades only.
- **Pro:** calm and timeless; the lowest build risk.
- **Con:** it's the same app with the boxes taken away. It doesn't answer "make it bolder", and a quiet layout makes
  long pages like Models and Providers look longer.

### B. "Ember Stage": expressive, branded, one hero per page (**recommended**)

*Borrows from macOS 26 System Settings (pane header, coloured tiles), Windows 11 Settings (white cards on Mica,
interactive Home cards), Spotify Wrapped (numbers as graphics), PowerToys (mode tiles), Raycast (keycap recorder),
CleanShot (live previews), Superwhisper (glass action bar) and Linear (display headings, dim sidebar).*

- **Surfaces.** A quiet tinted canvas with **raised white cards** (a hairline plus a 1 pt soft shadow in Light). This
  flips macOS's grey-on-white, and Windows already has it.
- **Page identity.** Each page gets a **masthead**: a 52 pt tile in the page's hue, a 28 pt bold Display title, and one
  line of description. Then comes **one hero object** that shows the page's main thing live: the dictation key, the
  pipeline, the vocabulary cloud, your apps' real icons, your connected providers.
- **Type.** A real ramp: hero numerals 56 (Rounded), page title 28, stat numerals 28 (Rounded), card title 15/16, rows
  13/14, captions 11/12.
- **Colour.** Three layers with strict jobs:
  1. **Page hues** (seven muted hues, none near amber, crimson or yellow) appear only in navigation and the masthead,
     never on controls.
  2. **Brand states** keep their meaning: amber is voice, crimson is the caret. They are used more boldly: Home's stage
     tint, a key that lights while held, the pipeline's two ends.
  3. **Ink** is every control.
- **Rows.** They lose their tiles: a 16 pt glyph in secondary colour, with text at a 44 pt inset.
- **Density.** Medium. Top-level choices are promoted to big controls; obscure options stay compact or fold away.
- **Motion.** Entrances (fade and an 8 pt rise, staggered 40 ms), a one-time count-up on Home, and keys and tiles that
  respond. All of it is off under Reduce Motion.
- **Pro:** every page becomes recognisable at a glance; it uses the brand the app already has; it's native on both
  platforms (System Settings and Windows Settings both do coloured nav icons and page headers).
- **Con:** more build work, and DESIGN.md's "no coloured tiles" rule has to be rewritten (see §5).

### C. "Control Center": modular, glanceable

*Borrows from macOS Control Center, the PowerToys dashboard and Raycast.*

- **Surfaces.** Everything is a tile on a dense grid (8 pt gaps). Home is a dashboard of toggles and shortcuts. Each
  settings page is a grid of tiles; clicking a tile opens a flyout with its details.
- **Type.** Mid-size (17 semibold tile titles).
- **Colour.** Each tile lights up in its page hue when on.
- **Motion.** Springy tiles.
- **Pro:** very glanceable and fun; the popover and Home look great.
- **Con:**
  - It hides settings behind flyouts, which breaks settings search's "land on the row" (WO-22).
  - It reads less native on form-heavy pages: Models has 20 settings, and Providers has text fields.
  - On/off tiles in a page hue make colour decoration again.

### Recommendation

**B, "Ember Stage"**, with C's **mode tiles** on Home and in the menu-bar panel (the one place where glanceable toggles
belong), and A's discipline in the rows (no tiles, fewer words). It is the only direction that answers the brief
(bold), uses what the app already owns (the amber/crimson mark), and keeps every setting where search can land on it.

---

## 4. Spec for "Ember Stage", page by page

Units are pt on macOS and epx on Windows unless a line says otherwise. **(M)** marks macOS only and **(W)** Windows only.
New names (tokens, components) are defined in §5. "Keeps" lists where every existing setting lives, so the Judge can
check nothing was dropped; settings-index rows (`TypelessCore/SettingsIndex.swift`) keep their titles and pages.

### 4.0 Shared building blocks

**Canvas and cards.**

- **(M)** The detail area's background is `surface.canvas` (light #F3F3F5, dark #1C1C1E); every card is
  `surface.card` (light #FFFFFF, dark #2A2A2D). A card has a 12 pt radius, a hairline (`Theme.cardBorder`, black 6 % /
  white 8 %) and in Light only `shadow.card` (black 5 %, y 1, blur 3).
- **(W)** The page stays transparent on Mica, and cards keep `CardBackgroundFillColorDefaultBrush` with
  `CardStrokeColorDefaultBrush`. This is what Windows 11 Settings does, and the macOS change brings the two together.

**Masthead** (every settings page except Home and History, which have their own heads).

- **Size and place.** 96 tall; 28 above it (below the toolbar or title bar) and 24 below it to the hero.
- **Left: `HueTile`.** 52 × 52, radius 12, filled with the page hue plus a white highlight (white 18 % at the top to 0 %
  at the middle). It holds the page's SF Symbol or Fluent glyph, 26 pt, white, filled variant.
- **Text.** 16 after the tile, two lines:
  - the page title in `text.title` (28 bold; SF Pro Display / Segoe UI Variable Display);
  - 4 below it, the page description in `body`, secondary colour, one line, truncated with an ellipsis and shown in
    full in a tooltip.
- **Right.** The page actions that are at the top of the page today (Add provider, Add app), vertically centred, at
  regular control size, plus an optional status chip (§5 `MetaChip`).
- **Scrolling.** The masthead scrolls with the page.
  - **(M)** Once it has scrolled out, the toolbar shows the page title at 13 semibold (the window's `title`, made
    visible in the unified toolbar, as System Settings does). The system scroll-edge effect
    (`.scrollEdgeEffectStyle(.soft, for: .top)`) replaces today's pinned title and hairline.
  - **(W)** It scrolls away, as today.
- **Accessibility.** The tile is `accessibilityHidden`; the title is a header trait.

**Hero card ("feature card").** The first card under the masthead, built around the page's main object (spec per page).
It has `surface.card`, radius 12, 20 padding, and a card title in `text.title3` (15 semibold / 16 semibold) at most.

**Sections and rows.**

- **Section titles.** `headline` (13 / 14 semibold), primary ink, 32 above and 8 below. Today it's 24 above, which
  doesn't separate groups enough once the hero card is there.
- **Rows.** 44 tall, or 56 with a subtitle (52 today). The leading glyph is 16 pt in a 20 pt frame, in secondary
  colour, with **no tile**. Text sits at a 44 inset (`RowMetrics.textInset = 14 + 20 + 10`). The divider starts at the
  text; trailing controls are right-aligned with 14 padding.
- **Right column.**
  - Pickers, menus and segmented controls that sit in one row's trailing column take one of two widths: **160** (short
    values: Off/On, languages, strengths) or **280** (model IDs, hosts, devices). No other widths.
  - A model ID field with its list button counts as one 280 control.
- **Subtitles.** They keep the round-6 rule: only when they say something the title doesn't.
- **Titles that are sentences** can be shortened in the UI, but the settings index's title must match what the row
  shows (`scripts/ci/test_settings_index.py`). Changing a title is allowed only with the index changed in the same
  commit on both platforms. Proposed shortenings: "Save to Scratchpad when there's nowhere to type" → "Fall back to
  Scratchpad"; "Use text around the cursor to spell names" → "Spell names from nearby text". They are optional; the
  Judge decides.

**Page hues** (`PageHue`; one colour in both modes, as System Settings keeps its tiles in Dark; white glyph contrast at
least 4.5:1):

| Page | Hue | Glyph (SF Symbol / Fluent) |
|---|---|---|
| Home | the app tile (`AppTile`, the logo) | — |
| History | slate #5A6B8F | `clock.arrow.circlepath` / History |
| General | graphite #6B6B70 | `gearshape.fill` / Settings |
| Shortcut | indigo #5B57D1 | `keyboard.fill` / Keyboard |
| Vocabulary & Style | teal #0B7F80 | `character.book.closed.fill` / BookLetter |
| Apps | violet #8A55D6 | `square.grid.2x2.fill` / Apps |
| Providers | green #2A8055 | `key.fill` / Key |
| Models | blue #2D6CD8 | `cpu.fill` / Chip (or `waveform.and.magnifyingglass`) |

Hues appear only in the sidebar, the masthead tile, and on Home's mode tiles as a glyph tint. Amber, crimson and the
warning yellow stay the only state colours. Under Increase Contrast **(M)** and high contrast **(W)**, tiles get a
1 pt outline in the text colour, and in Windows high contrast the hue is replaced by the system's `ButtonText`.

### 4.1 Window chrome and sidebar

**(M)**

- **Window.** Default 1040 × 700 (960 × 660 today), minimum 860 × 560. The `NSSplitViewController` and the system
  Liquid Glass sidebar stay.
- **Sidebar.**
  - **Size.** 232 wide (220 today; Windows is 232).
  - **Header.** The app header row is 52 tall: `AppTile` 28, then "OpenTypeless" in `title3` (15 semibold).
  - **Search.** The search field (28 tall) sits 8 under the header, aligned to the selection capsule's edges.
  - **Rows.** 32 tall: a `HueTile.sidebar` 20 × 20 (radius 5, white 12 pt glyph), 8 gap, label in `body`. Selection
    stays `selection.soft`, but the label stays at regular weight, because a coloured tile already marks the row. The
    three groups keep their 12 pt gaps.
  - **Footer** (new), pinned 12 from the sidebar's bottom: a **status chip**, a capsule 28 tall across the sidebar's
    width less 20. It shows a dot and one line:
    - an ink dot and "Ready · Fn" at rest;
    - an amber dot and "Recording" while recording;
    - a crimson dot and "Processing" while processing;
    - a warning dot and "Needs setup" while `SetupIssues` isn't empty.
    Clicking it opens Home. VoiceOver reads it as a status. It is what makes the window feel alive, as
    Superwhisper's and Wispr's hubs do.
  - **Dimming.** The sidebar's tint is left to the system. Linear's lesson ("sidebar slightly dimmer") comes free with
    Liquid Glass beside a raised content area.
- **Flicker (owner's issue 1).** Draw the sidebar tiles from images rendered once and cached (`HueTile` as an
  `NSImage` keyed by page and appearance), not live SwiftUI gradients. The footer chip must observe only
  `SessionController.state` and `SetupIssues` and must not re-publish on window activation. **Don't change the
  activation code in this work order**; the flicker gets its own investigation (see §6, risks).

**(W)**

- **Window.** The `NavigationView` stays (Left mode, `OpenPaneLength` 232).
- **Nav icons.** Items get their glyph in the page hue (`FontIcon.Foreground = PageHue`), filled when selected, with no
  tile. This is Windows 11 Settings' coloured nav.
- **Status chip.** `PaneFooter` holds the same chip as macOS: a `Border` 28 tall, `CornerRadius` 14, the
  `SubtleFillColorSecondaryBrush` fill, a dot and a line.
- **Title bar.** It stays as it is (the `TitleBar` control is a separate decision from round 4).

**Keeps:** settings search (the results list and the landing), the attention dots (`InfoBadge` / warning dot) at the end
of a row, and the three groups.

### 4.2 Home

Content column max 960 (900 today), centred; 32 side padding; cards 16 apart.

**In use** (`en-light-used`):

1. **Stage band** (replaces the hero card).
   - **Container.** A card 176 tall across the full width. It has a `stage.tint` background: a linear gradient from
     `voiceFill` at 10 % (Light; 14 % in Dark) at the top-left to clear at 60 % of the width, over `surface.card`.
   - **Top-left: the hotkey line.** "Hold [Fn] and speak" in `title2` (20 semibold), with the `KeyCap` at its current
     size. It moves into the band (it is the page title today).
   - **Under it** (12 below): the **hero figure** "9 h 24 min".
     - Numerals are `text.hero`: 56, SF Pro Rounded semibold or Segoe UI Variable Display semibold, tabular. Unit words
       ("h", "min", "小时", "分钟") are 28 regular secondary, baseline-aligned, as Apple Fitness sets "9h 24m".
     - The crimson caret bar stays under it (it's good). On the page's first appearance in a session, it blinks
       twice (0.53 s on, 0.53 s off), then stays on; Reduce Motion skips the blink.
     - The caption "Time saved" in `caption` secondary sits above the figure, with its `HelpTip` (the rule stays in the
       popover only; the owner's note).
   - **Right: the 30-day bars.** 320 × 96, bars as today (heat.2, today `voiceFill`, dashed average), "Last 30 days"
     caption under them.
   - **Top-right corner:** "Open Scratchpad" as a borderless button with its glyph (today it sits beside the title).
2. **Stat tiles row** (replaces the three stats and the Spend card).
   - **Layout.** Four `StatTile`s, each a quarter of the width less the 16 pt gaps, 104 tall.
   - **Each tile.** Label in `caption` secondary; the number in `text.stat` (28 Rounded semibold, tabular); one trend line
     in `caption`.
   - **The four tiles:**
     - **Words dictated:** 176,789; "433 today".
     - **Speaking speed:** 147 wpm; "1.5× your typing".
     - **Dictations:** 2,159; "7-day streak".
     - **This month:** $0.23. If a spending limit is set, a 4 pt bar under it (orange from 80 %, red at the limit, as
       today); otherwise "Speech $0.14 · Clean-up $0.08" in caption.
   - **Spend details.** Hovering or clicking the This month tile opens a popover with today's spend, the month's split,
     the all-time total, the unpriced-requests line and its "Set prices" button. The Spend card's whole content lives
     there; the owner's "large empty space" goes away.
3. **Modes row** (new; borrowed from PowerToys and Control Center).
   - **Layout.** The `caption` title "Modes" 8 above, then four `ModeTile`s, each a quarter of the width, 72 tall. A tile
     has a 20 pt glyph in its page's hue, the title in `headline`, the chord or state in `caption` secondary, and a
     small switch trailing (`controlSize(.mini)` (M) / `ToggleSwitch` with `OnContent`/`OffContent` empty (W)).
   - **The four tiles:**
     - **Translate:** "Fn + ⇧ → English". Its switch is Vocabulary & Style › Translation › Translation mode.
     - **Edit selection:** "Fn + ⌃". Its switch is Shortcut › Edit selected text by voice › Command mode.
     - **Live preview:** "While you speak". Its switch is General › While recording › Live preview (beta).
     - **Learn my style:** "From what you send". Its switch is Vocabulary & Style › Writing style › Learn my writing
       style.
   - **Behaviour.** The switch toggles the setting itself (the same binding, not a copy). Clicking the tile body lands
     on that row in its page, as settings search does.
4. **Activity.** One card, full width.
   - **Header.** "Activity" in `headline`, then in `caption` secondary "7-day streak · longest 31". The Less / More
     legend sits at the right of the header (today it's under the grid).
   - **Grid.** The heatmap fills the width with the existing formula; at 960 that gives 53 weeks of 14 pt squares.
     Height about 150.
5. **Recent.** One card: a "Recent" title with a "History ›" link on the right, then 5 rows 44 tall.
   - Each row: text in `body`, one line; then the stamp (RecentStamp rule) and duration in `caption` tertiary, trailing.
   - On hover, a Copy button (glyph, 24) replaces the stamp, and "Copied" holds for `motion.feedback`, as today.

**First run** (no dictations, `en-light`):

1. **Stage band**, 176 tall.
   - **Left:** "Hold [Fn] and speak" at `title` (28), then 8 below one line in `body` secondary: "Let go, and clean text
     appears at your cursor."
   - **Right: setup checklist** (replaces the warning banner and the tips card), 300 wide. Title "Get started" in
     `headline` with a 20 pt progress ring ("1 of 4") at its right. Then rows of 32, each a check circle 16 (ink ✓ when
     done, a warning-coloured dot when it blocks dictation, an empty ring otherwise) plus a title plus a trailing small
     button:
     - "Add an API key" (Fix, landing on Providers);
     - "Allow the microphone" (Grant…);
     - "Allow Accessibility" (M) / "Allow keyboard & paste" (W);
     - "Try your first dictation" (done after the first saved dictation).
     The items are the existing `SetupIssues` plus the try step.
2. **Try it** (as today, restyled). A card with the textbox 120 tall, the placeholder "Click here, hold Fn and say
   something", and "Nothing here is saved" in caption at the top right. Background `surface.card`; the amber wash moves
   to the stage band.
3. **Gesture strip** (the old tips, smaller). One card 64 tall in three columns: glyph 20, title in `headline`,
   subtitle in caption. Hold to talk · Tap once: hands-free · Esc to cancel.
4. **Modes row** as in use.
5. **Activity is hidden** until the first dictation, instead of 300 grey squares. The streak empty state isn't needed.

**Keeps:** every figure (time saved and its rule, words, today, month in its tooltip, speed and ratio, dictations,
streaks, spend today / month / all time, the split, the unpriced count with Set prices, the limit bar), the heatmap
with hover bubbles and today's ring, Recent with copy, Open Scratchpad, try-it, the tips, setup issues with Fix, and
login-launch behaviour.

**Narrow** (< 760 content width): stat tiles and mode tiles become 2 × 2, and the 30-day bars move under the hero figure.

### 4.3 History

- **Head** (replaces the masthead): 72 tall.
  - **Left:** "History" in `title` 28 with its `HelpTip`, then 4 below in `caption` secondary "2,159 dictations · 90 KB".
  - **Right:** **Transcribe File…** as the one prominent button (`.borderedProminent`, ink fill, `onInk` text (M);
    `AccentButtonStyle` (W)), then **Export ▾** (menu, bordered, glyph and label).
  - The storage menu (90 KB, Keep recordings) leaves the head (see the footer below).
- **Body: two panes, no outer card** (the nested card goes; one fewer frame).
  - **List column.** 320 wide, on the canvas.
    - Search field at the top (32 tall).
    - Day headers sticky, in `caption` semibold secondary.
    - Rows 64 tall with 12 padding: time and duration in `caption` on the first line, text in `body` on two lines.
    - The selected row is `surface.card` with a hairline and radius 10, raised, instead of the grey fill.
    - **Footer bar** pinned to the bottom of the column, 36 tall, with a hairline above it: "90 KB · Keep 1 month ▾",
      which is the existing retention picker as a borderless menu, in `caption`.
  - **Detail.** A `surface.card` filling the rest (radius 12, 16 from the window's right and bottom edges, 8 from the
    list).
    - **Header** (20 padding):
      - date and time in `title2` (20 semibold);
      - 8 below, **meta chips** (`MetaChip`, 22 tall, capsule, `tile` fill, `caption`): "12 s" · "14 words" ·
        "$0.0006", plus "Translation → English", "Edited a selection (n characters)" or "Recommended: Light" where they
        apply;
      - at the right, the **play control**: a 32 circle, ink fill, white play/pause glyph, with time and length in
        `caption` beside it while playing.
    - **Text** in `reading` (15 on 21). Then "What clean-up changed" with Changes / Raw transcript (as today), and
      "Before snippets" where it applies.
  - **Floating action bar** (replaces the bottom row of mixed buttons).
    - **(M)** A Liquid Glass capsule centred 16 above the detail card's bottom edge, 40 tall: `GlassEffectContainer`
      with `.buttonStyle(.glass)`. It holds **Copy** (glyph and label), **Re-transcribe** (glyph and label), **Redo ▾**
      (glyph, menu: Clean up again ›, Translate into ›), **Recording ▾** (glyph, menu: Show in Finder, Save
      recording…), a 1 pt divider, then **Delete** (glyph in system red).
    - **(W)** The same items in a `CommandBar` on a `Border` with `AcrylicInAppFillColorDefaultBrush`, `CornerRadius`
      20, `ThemeShadow` with translation Z 16.
    - The text scrolls under the bar (16 bottom inset plus the bar's height).
    - Below 640 detail width, Re-transcribe drops its label first, then Copy (the WO-20 rule).
- **Empty state.** Centred in the detail card:
  - the logo's bars at 72 in tertiary ink;
  - "No dictations yet" in `title2`;
  - the existing two lines;
  - a Transcribe File… button.
  - The drop-zone overlay stays.

**Keeps:** search, export (CSV, JSON, Markdown, matching only), transcribe files with drop and multi-select,
retention, storage size, play / pause with time, Changes / Raw, Before snippets, Copy, Re-transcribe, Retry, Cancel
(while running), Redo clean-up and translate, show and save the recording, Delete with confirmation, the failed / cancelled
notices, and per-dictation timings (in the meta chips' tooltip, or a "Details" disclosure at the end of the text).

### 4.4 General

- **Masthead:** graphite, "General", "How text lands, what happens while you talk, and the app itself".
- **Hero: Permissions as status tiles.**
  - **Layout.** One card holding two half-width tiles, 72 tall, with a 1 pt divider between them.
  - **Each tile.** Glyph 24 (mic / accessibility or keyboard), the title in `headline`, then the state in `caption`.
    - **Granted:** a ✓ and "Allowed", secondary.
    - **Missing:** a warning dot, "Needed for dictation", and a trailing **Grant…** button (regular, bordered).
  - When both are granted, the card shrinks to 52 tall, title and state on one line, so a fine state stays quiet.
- **Inserting text** (5 rows): Restore clipboard · Save to Scratchpad when there's nowhere to type · Fit to surrounding
  text · Press Return / Enter after inserting · Say "new line" for a line break.
- **While recording:** Sounds · Mute audio while recording · Live preview (beta) · Capsule position · Maximum
  recording.
  - **Capsule position** becomes a **picture picker**: three 88 × 56 thumbnails of a screen outline (radius 6, hairline)
    with a small capsule drawn at the bottom, at the top, and under a text line ("Near the text"). They sit as the row's
    second line (row height 112). The selected one gets a 2 pt ink ring; it works as a radio group for VoiceOver and
    Narrator, with the existing names as labels.
- **Microphone:** Input device (280 picker) · Test microphone (a button that shows a live 6-bar level meter in amber while
  it runs) · Keep microphone ready.
- **Preferences:** Language (160) · Open at login · Show Home when opened at login (indented under it, as a child row) ·
  Your typing speed (stepper with "100 wpm").
- **Settings file:** Export or import settings (two buttons).
- **Updates:** version row ("OpenTypeless 2.14.1", "Not checked yet" / "Up to date" caption, Check now; the "What's new
  in …" disclosure where it applies) · Check automatically · Diagnostics (Show log, Copy diagnostics), with the
  unclean-exit footer.
- **About: a footer card**, not rows.
  - **Container.** 88 tall: `AppTile` 40, "OpenTypeless" in `title3`, "Open source · MIT licence" in `caption`
    secondary.
  - **Right:** three borderless link buttons with external-link glyphs: Project page · All releases · Report an issue.
  - **(W)** The same, as the `SettingsExpander` header with the links inside, which is Microsoft's About pattern.
  - Settings search still lands on each link (each is a landing target).

### 4.5 Shortcut

- **Masthead:** indigo, "Shortcut", "Hold a key to talk. Add keys to translate or edit by voice."
- **Hero: "Dictation key"**, a card 208 tall.
  - **Keycap picker.** The four quick choices become a row of `KeyCapLarge` buttons, 72 × 64 each, 12 apart, centred:
    - (M) Fn · Right ⌘ · Right ⌥ · Right ⌃;
    - (W) Right Alt · Right Ctrl · Right Shift (whatever `ShortcutPage` offers today).
  - **Keycap look.** The keycap tokens with a 2 pt lip, radius 10, the label in `title3`. A key with a glyph and a word
    shows them on two lines (glyph 17 over "Right" in caption).
  - **Selected key.** A 2 pt ink ring and a ✓ badge 14 in the top-right corner.
  - **Pressed key.** **While the dictation key is held** (session state recording or hotkey down), the selected keycap's
    face takes `voiceFill` at 25 % with a 1 pt `voice` edge, using `motion.quick`. It is live proof that the key works,
    the way CleanShot's live previews teach.
  - **A recorded shortcut.** If the user's shortcut is a recorded one (not one of the four), a fifth keycap shows it
    ("⌥ Space"), selected.
  - **Under the keys** (16 below), centred: **Record shortcut…** (bordered).
  - **Gesture line**, 12 below in `caption` secondary: "Hold to talk · Tap once for hands-free · Esc to cancel", with
    glyphs.
  - **(W)** The AltGr warning stays as an `InfoBar` under the hero when Right Alt is chosen on a layout with AltGr.
- **Edit selected text by voice:** Command mode (switch) · Switch key. The switch key is shown as a `Chord`: mini
  keycaps 22 tall, "Fn" + "⌃", followed by a 160 picker (⌃ / ⇧ / ⌥). The translation clash note stays as the
  section footer.
- **Finish and send:** Send key as a **segmented control of four**, Off · ↩ · ⇧↩ · ⌘↩ (W: Off · Enter · Shift+Enter ·
  Ctrl+Enter), 280 wide, replacing the popup.
- **More shortcuts:** Paste last dictation · Open Scratchpad · Undo last insertion, plus the rows made at run time.
  - The trailing control is the **shortcut itself as a keycap chip** (22 tall). Clicking it records; while recording
    it reads "Type a shortcut…" with an amber edge; an × appears on hover to clear it.
  - With no shortcut, it shows a bordered "Record" button, 160 wide.
  - Fix the missing Windows Undo glyph (Fluent `ArrowUndo`).
- **Links:** unchanged content, inside its existing fold (`FoldGroup`).

### 4.6 Vocabulary & Style

- **Masthead:** teal, "Vocabulary & Style", "Names to spell right, how clean-up writes, and translation."
- **Hero: Vocabulary.**
  - **Header** (20 padding): "5 terms" with the count in `text.stat` (28) and "terms" in `body` secondary. At the
    right, an **Add a term** field (240 wide, 28 tall, + glyph, Return adds) and a "⋯" menu with Import… · Export ›
    (CSV, Text).
  - **Chip cloud.** `ChipFlow` with 8 gaps, under the header. Chips are 28 tall, capsule, `surface.card` with a
    hairline, label `body`, and an × on hover (always shown for keyboard focus). A learned term carries a small sparkle
    glyph (caption) before its label, and its tooltip shows "Heard as …".
  - **Empty.** A dashed capsule "Add names, products, jargon".
  - **Learned terms.** The existing "learned / removed" list stays as the card's fold "Learned from your corrections (n)".
- **Spelling:** Use text around the cursor to spell names · Learn from my corrections.
- **Clean-up preferences (optional):** the `NoteEditor` as a **paper card**: `surface.card`, `reading` text, 120 tall,
  20 padding, no inner border. The placeholder stays.
- **Writing style:** Learn my writing style (switch), with the learned summary as its subtitle where it exists.
- **Snippets:** a list in which each row is the **trigger as a chip**, a → glyph, then the expansion in `body`, one line
  truncated. An "Add snippet" row at the end opens the existing editor inline.
- **Translation:**
  - **Header line.** A `Chord` [Fn] + [⇧] → "English" (the target in `headline`), so the card shows what it does.
  - **Rows.** Translation mode · Translate into (160 picker; "Other…" opens the typed name field) · Language (the typed
    name, as today) · Switch key (160).

### 4.7 Apps

- **Masthead:** violet, "Apps", "Different clean-up and layout for the apps you dictate into". **Add app ▾** at the
  right (as today).
- **Hero: app grid.**
  - **Grid.** 3 columns (2 below 640), 16 gaps, `AppTile`-style cards 96 tall.
  - **Each card.** The app's **real icon** at 40, from `NSWorkspace.shared.icon(forFile:)` via the bundle ID's URL (M),
    or `Shell` icon extraction from the executable via the existing icon helper or `SHGetFileInfo` (W), falling back to
    a `Monogram` on a hue derived from the name. Then the app name in `title3`, and the summary in `caption` secondary,
    up to two lines ("Clean-up: Light · Return on").
  - **Add tile.** A last tile with a dashed outline and "+ Add app" opens the same menu as the head button.
- **Detail.** Clicking a card (or a settings search landing on an app) **expands a detail card under that grid row**,
  spanning the width, with a 6 pt caret pointing at its tile.
  - **Settings** in a two-column grid of labelled controls, each label in `caption` secondary over a 280 picker:
    - Clean up with AI (Default (…), Off, Light, Standard, Polished);
    - Press Return / Enter after inserting;
    - Spoken language;
    - Layout. Layout becomes a **chip picker**: Natural · Chat · Light structure · Email, each with a tiny line-art
      glyph, as Monologue shows its modes. A "Default (Chat)" chip leads.
  - **Clean-up preferences for this app:** a full-width `NoteEditor` (96 tall).
  - **Footer:** bundle ID or executable in `caption` tertiary at the left, **Remove** (destructive, borderless) at the
    right.
  - Only one card is expanded at a time. Esc or clicking the tile again collapses it.
- **Recommended settings:** unchanged content, as a section under the grid.

### 4.8 Providers

- **Masthead:** green, "Providers", "Where your audio and text go, with your own API keys". At the right, **Add
  provider ▾** and a status chip ("2 connected").
- **Hero: Connected.** One card per configured provider plus OpenRouter, which is always first and marked "Recommended"
  while unconfigured.
  - **Header row** (64 tall): a `Monogram` 40 (radius 10, provider hue, two letters: OR, OA, Gq, Ol, DS, Gm, Mi, Zh,
    SF…), the name in `title3`, "Used for speech-to-text and clean-up" in `caption`. At the right, a status chip:
    - "Connected" with a ✓ (secondary) after a passing test or a saved key;
    - "Not set" with a warning dot;
    - "Failing" in system red after a failed test.
    Then the chevron.
  - **Expanded:** API key (field and Paste, 280 + button) · Base URL (field, monospaced) · footer row with "Get an API
    key ↗" at the left and **Remove** and **Test** at the right. As today, in the 280 column rule.
- **Available.** Under the title "Add a provider", in two groups with `caption` semibold headers: "Speech-to-text and
  clean-up" and "Clean-up" (and any other groups the page has today).
  - Each group is a **grid of compact tiles**: 3 columns, 56 tall, `surface.card`. A tile has a `Monogram` 28, the name
    in `body`, and a borderless "Add" at the right.
  - Clicking Add moves the provider into Connected, expanded, with the key field focused.
  - This takes Windows from about 17 stacked cards to about 5 rows.
- **Custom provider** ("Add provider ▾ › Custom…") appears as a connected card with a "Custom" chip.
- **Provider hues:** a fixed table in `DesignSystem` (`Monogram.hue(for:)`) of 8 muted hues assigned per built-in
  provider, so OpenRouter, OpenAI and Ollama no longer look the same. They are not logos (no trademarks drawn).

### 4.9 Models

- **Masthead:** blue, "Models", "What turns speech into text, and what cleans it up".
- **Hero: the pipeline** (new), a card 112 tall.
  - **Four nodes** joined by 1 pt arrows (`arr` style, tertiary):
    1. **Voice:** the VoiceBars glyph in amber, "Voice" in caption.
    2. **Speech to text:** the provider `Monogram` 28, the model's short name in `headline` (the last path component,
       "mai-transcribe-2"), and the engine or price in `caption` ("On-device" or "$0.36 / h").
    3. **Clean-up:** monogram, short name ("gemini-3.8-flash"), and strength plus price ("Standard · $0.83 / $4.13").
    4. **Text:** the caret glyph in crimson, "Your cursor".
  - **Nodes 2 and 3** are 200-wide buttons with radius 10 and the `tile` fill; clicking one scrolls to its card and
    highlights it with the landing highlight.
  - **Warnings.** When a node has a problem (no key), it gets a warning dot, and the "has no API key yet" banner moves
    into the hero as a line under the pipeline with **Add key**.
  - The brand's two states bracket the pipeline: the most literal use of amber and crimson, and it explains the app in
    one glance.
- **Speech to text card:**
  - **Engine.** A segmented Provider / On-device (160) in the card's header row at the right.
  - **Model.** Provider picker (160) and model ID field with its list (280) side by side on one row's trailing side if
    the width allows (≥ 700 content), otherwise stacked as today (the round-8 must-fix). Price as the subtitle.
  - **Then:** Speech model (download, on-device) · Host · Spoken language (160) · **Fallbacks** fold (Backup when slow
    or failing, Backup provider, Backup model ID, Use on-device recognition when offline), as today.
- **Clean-up card:**
  - **Clean up with AI** becomes a **4-segment control** across the row's second line (Off · Light · Standard ·
    Polished, 100 % of the text width), with a **live sample** under it.
    - **The sample.** One fixed sentence in `reading`, rendered through the History diff style for the chosen level.
      Off shows the raw "um so I think we should, uh, ship it Friday"; Light, Standard and Polished show their result
      with removed words struck through.
    - **The texts** are two short fixed pairs per level (EN, ZH, translated via strings.json), not model output.
    - This is CleanShot's "settings that teach"; it replaces the subtitle "Removes fillers…".
  - **Then:** Model (as in Speech to text) · Price · Host · **Backup when slow or failing** fold (Backup provider,
    Backup model ID, Host).
- **Spending card:**
  - Monthly spending limit (switch) · Limit (amount field, 160).
  - When on, a 6 pt bar of this month against the limit, with "$0.23 of $5.00" in `caption`.

### 4.10 Menu-bar panel (macOS popover, Windows tray flyout)

Width 340 on both. Top to bottom:

1. **Header**, 40 tall: `AppTile` 22 · "OpenTypeless" in `headline` · the status pill while recording or processing (as
   today) · at the right, a **gear button** (glyph 16, borderless) that opens Settings.
2. **Hold card**, as today: VoiceBars, "Hold [Fn] and speak", and the hint. Its second line becomes **today's figures**
   in `caption`: "433 words · 1 min saved today". The separate "Today" row is removed; its data moves here.
3. **Banners** (setup issue with Fix, last dictation failed with Retry, update ready with Restart, update available with
   Download), unchanged, 8 apart.
4. **Modes grid**, 2 × 2 `ModeTile.compact`: 156 × 52 each, 8 gaps. A tile has a glyph 16 in its page hue, the title in
   `body`, the state in `caption`, and a click toggles.
   - **The four tiles:** Translate ("→ English") · Edit selection ("Fn + ⌃") · Live preview · **Clean-up**, which
     shows the strength. Clicking Clean-up opens a small menu (Off / Light / Standard / Polished) instead of toggling.
   - An "on" tile uses `selection.soft` as its fill with a filled glyph. Hue stays glyph-only, so there are no coloured
     slabs.
5. **Recent**: 3 rows (5 today), keeping "Click to copy" and the short stamps.
6. **Spend limit bar** (when a limit is set): one row as today.
7. **Bottom band**: icon buttons 32 × 32 with tooltips, the same on both (macOS gains Windows' band):
   - left: History · Scratchpad · Paste last dictation · Undo last insertion;
   - right: Quit.
   - Settings moved to the header. The native right-click menu (round 5) stays for keyboard and menu users.

Height stays about what it is today (the Today row and two recent rows pay for the modes grid). **(W)** The flyout keeps
its slide-up. **(M)** The popover is still sized before it's shown (DESIGN.md §UI).

### 4.11 Onboarding

Keep the four steps and the window sizes (M 640 × 560, W 624 × 612).

- **Backdrop.** The cream stage gradient gets stronger at the top (`voiceFill` 14 % to clear at 45 %). Add a large
  watermark of the logo's bars and caret (260 tall, ink at 4 %) behind the top-right.
- **Step 1, Welcome.**
  - `AppTile` 72 (96 today); "OpenTypeless" in `title`.
  - The tagline in `title2` secondary: "Hold a key and speak. Let go, and clean text appears at your cursor."
  - **Replaces the three paragraphs:** a **before / after card**, 520 × 132.
    - The top line is a raw transcript in `body` secondary. Its fillers and the false start strike through one by one
      (each 120 ms apart; Reduce Motion shows the final state).
    - Under it, the cleaned line slides in, in `reading` ink.
    - It reuses `CleanupDiff` rendering on fixed strings.
  - **Under the card**, three `MetaChip`s: "Hold to talk" · "AI clean-up" · "Open source · MIT".
- **Step 2, Connect a provider.**
  - Provider tiles (5) gain a `Monogram` 32 above the name; 104 × 72; selected with a 2 pt ink ring.
  - The key card and the "Speech-to-text / Clean-up" summary rows as today, with monograms before the model IDs.
- **Step 3, Try it.**
  - The hotkey `KeyCapLarge` (72 × 64) centred **lights amber while held**, as on Shortcut.
  - The textbox as today. The missing-key banner as today. The Fn emoji-picker hint stays as a caption.
- **Step 4, All set.**
  - The big tile goes (it repeats step 1).
  - "You're all set" in `title`, then three **gesture cards** in a row, each 160 × 120: a `KeyCapLarge` illustration
    ("Fn" held, "Fn" tapped twice, "esc"), the title in `headline`, the line in `caption`.
  - Start dictating (prominent).
- **Footer.** Skip / Set up later at the left and the prominent Continue at the right, as today. **(W)** keeps 24 below
  the buttons (round 4's edge fix).

### 4.12 Scratchpad

- **(M)**
  - **Toolbar.** A unified toolbar with Liquid Glass buttons: New note (`square.and.pencil`) at the leading edge after
    the sidebar, then Copy and Delete at the trailing edge (`.buttonStyle(.glass)` in a `GlassEffectContainer`). The
    sidebar's own "+" and the editor's header icons move there.
  - **Sidebar** (the system glass sidebar, 240):
    - rows 56 tall: the title in `headline`, one line; under it the date in `caption` plus the first words of the second
      line in `caption` secondary;
    - selection `selection.soft`, radius 8;
    - day groups (Today / Earlier) in `caption` semibold, as History does.
  - **Editor.** On `surface.card`, `reading` text with 32 padding on the sides and 24 at the top. "Edited 3:04 AM" in
    the toolbar's subtitle (`navigationSubtitle`), not over the text.
- **(W)**
  - The same layout on Mica: the list on the left (240), the editor on a card on the right.
  - New note, Copy and Delete in the `TitleBar` content area or a `CommandBar` at the top of the editor card. This
    removes round 5's lone "+" band.
- **Keeps:** notes list, new, copy, delete, autosave, and landing from "Save to Scratchpad when there's nowhere to type".

---

## 5. Implementation notes

### 5.1 Tokens (both `DesignSystem.swift` and `UI/DesignSystem.cs`, with `// token:` / `// metric:` markers)

**Colours.** New `REQUIRED_TOKENS` in `scripts/ci/test_design_tokens.py`:

| Token | Light | Dark | Platforms |
|---|---|---|---|
| `hue.history` … `hue.models` (7) | the values in §4.0 | same | both |
| `surface.canvas` | #F3F3F5 | #1C1C1E | macOS only (add to `PLATFORM_ONLY`) |
| `surface.card` | #FFFFFF | #2A2A2D | macOS only (Windows uses the system card brushes) |
| `shadow.card` | #000000 at 0.05 | #000000 at 0 | macOS only |
| `stage.tint` | `voiceFill` hex #FFA000 at 0.10 | #FFB020 at 0.14 | both |
| `monogram.1` … `monogram.8` | muted hues for provider and app marks: #3A76BC, #7A5CC9, #2A8264, #46728E, #4F6D7A, #9C4F96, #5E7D2E, #3F5FA8 | same | both |

- No `hue.*` or `monogram.*` may lie within 25° of amber (#FFA000, hue about 38°) or crimson (#D41239, hue about
  348°); greys (HSV saturation under 0.15) are exempt. White on each must reach 4.5:1 (all values above pass: 4.6–6.2).
  Add both checks to the test.
- `Theme.cardFill` on macOS becomes `surface.card`.

**Metrics:**

- `text.title` 26 → **28** on macOS. Windows is already 28, so remove `text.title` from `PLATFORM_METRICS`.
- New `text.hero` 56 (both), `text.stat` 28 (both) and `text.title3` 15 (macOS) / 16 (Windows; add to
  `PLATFORM_METRICS`).
- `TextStyle` / `TextRole` gain `.hero`, `.stat` (Rounded semibold, tabular) and `.title3` (semibold).
- New `radius.hueTileSmall` 5 (macOS only, the sidebar tile) and `radius.keycapLarge` 10 (both).
- `RowMetrics.iconSide` 28 → 20, `iconGap` 8 → 10, `minHeightWithSubtitle` 52 → 56; Windows `CardRow` matches (48/56
  there; keep Windows' 48 single-row height as a platform metric).
- `Motion.entranceStagger` 0.04 (both).

### 5.2 Components (same names on both platforms)

| Component | macOS (SwiftUI) | Windows (WinUI) |
|---|---|---|
| `PageHue` | `enum PageHue { static func color(_ page: SettingsPage) -> Color; static func symbol(_ page:) -> String }` | `static class PageHue { Color Of(SettingsPage); string Glyph(SettingsPage) }` |
| `HueTile` | `HueTile(page:, size: .sidebar(20) / .masthead(52))`, drawn once into a cached `NSImage` per page × appearance × scale | `HueTile` `UserControl` (masthead only; the sidebar uses coloured `FontIcon`) |
| `Masthead` | `Masthead(page:, subtitle:, trailing: some View)`; `PageScaffold(masthead:)` puts it first | `Masthead.Make(page, subtitle, trailing)`; `SettingsPage` puts it first |
| `FeatureCard` | `Card` variant: 20 padding, optional `title3` title | `Card.Feature(...)` |
| `StatTile` | `StatTile(label:, value:, units:, trend:, accessory:)`; numerals `.stat`, unit text split by a formatter that returns `[(String, isNumber)]` | same, `TextBlock` with `Run`s |
| `ModeTile` | `ModeTile(title:, caption:, page:, isOn: Binding<Bool>, landing: SettingsLanding, style: .regular/.compact)` | same, `ToggleSwitch` inside a `Button` |
| `KeyCapLarge` | `KeyCap(size: .large, state: .idle/.selected/.pressed)` | `KeyCap.Large(...)` |
| `Chord` | `Chord(keys: [String], result: String?)`: mini keycaps joined by "+" | same |
| `Monogram` | moved out of `SettingsPages.swift`'s private `ProviderMark`: `Monogram(letters:, hue:, size:)`, `Monogram.hue(for id: String)` | `Monogram` (replaces the WO-32 letter tile) |
| `MetaChip` | capsule 22 tall, `tile` fill, `caption` | same |
| `FloatingActionBar` | `GlassEffectContainer { HStack { … }.buttonStyle(.glass) }` | `Border` with acrylic, `CommandBar` inside, `ThemeShadow` |
| `SetupChecklist` | rows from `SetupIssues` plus the try step | same |
| `PicturePicker` | radio group of drawn thumbnails (Capsule position) | `RadioButtons` with templated items |
| `CardRow` (changed) | `RowIcon` draws the glyph only (no tile); keep the API so pages don't change | `CardRow.Glyph` without its `Border` |

**DESIGN.md §UI** must be rewritten in the same order as the tokens (the Judge checks DESIGN.md against the code):

- "No coloured tiles…" becomes "**Page hues** mark navigation and a page's masthead, nowhere else; state colours stay
  amber, crimson and warning."
- The row-icon-tile sentence goes.
- Cards are raised `surface.card` on `surface.canvas` (macOS).
- The masthead and hero card get a paragraph.
- The type ramp gets the new styles.
- The "Less on the page" rules stay.

### 5.3 Risks

1. **The sidebar flicker** (the owner's issue 1) is still not understood. Making the sidebar richer (coloured tiles, a
   live footer) can make it worse or hide its cause.
   - **Mitigation:** cached tile images; the footer observes only session state; no change to window activation in any
     round-9 work order; the flicker investigation runs separately (with `settings-open` log evidence).
   - **Order:** land WO-B *after* the flicker fix if the fix touches `SettingsWindow.swift`, or rebase it onto the fix.
2. **CI pictures don't show Liquid Glass** offscreen. The glass action bar, the toolbar and the sidebar need the
   `*-live` captures. WO-F adds `settings-en-history` and `scratchpad-en` to the live run.
3. **Settings search landing** (WO-22) must keep working with new containers:
   - Apps' grid expands the landed app;
   - Providers' Available tiles land on the tile;
   - the pipeline nodes are not index rows;
   - the folds (Fallbacks, Backup, Links) still open on landing.
   - `test_settings_index.py` stays green with no title changes, unless a title is changed on both platforms and in the
     index together.
4. **Localisation and length.** German mode-tile and stat labels at a quarter of 960 (about 216) need two lines: allow
   `lineLimit(2)` and test `de-*`. CJK hero numerals mix Rounded digits with CJK units, so split units into their own
   run (§4.2). Windows CJK headings already need the explicit YaHei / Segoe fallback (round 5's #1); `title` at 28 must
   keep it.
5. **Shared files that all orders touch:** `i18n/strings.json` (new strings) and `UISnapshots.*`.
   - WO-A adds **every new string** listed in §5.5 up front.
   - Only WO-F edits `UISnapshots.swift` / `UISnapshots.cs`.
6. **`SettingsPages.swift` (2,805 lines) holds five pages.** WO-A splits it first, mechanically, so that pages can be
   given to different orders.
7. **Windows 10** (the minimum is 19041): no Mica. Cards on the `SolidBackgroundFillColorBase` fallback still need to
   read; check one Win10 picture by hand if possible.
8. **Accessibility:**
   - hue tiles are decorative;
   - mode tiles are toggles with label and value;
   - the keycap picker and picture picker are radio groups;
   - the status chip is a status element;
   - contrast of white on every hue ≥ 4.5:1 (tested);
   - Increase Contrast / high contrast outlines.
9. **"Bold" can overshoot.** If a page looks loud, the first thing to cut is hue in the mode tiles' glyphs (go
   monochrome), not the masthead.

### 5.4 Work orders (4 + 2, disjoint files)

**Phase A (alone, first):**

- **WO-A: foundation.**
  - `macos/Sources/OpenTypeless/DesignSystem.swift`, `windows/src/OpenTypeless/UI/DesignSystem.cs`,
    `windows/src/OpenTypeless/App.xaml` (any new brushes), `scripts/ci/test_design_tokens.py`, `docs/DESIGN.md` §UI,
    `i18n/strings.json` (+ regenerated Swift table).
  - Tokens and metrics in §5.1; components in §5.2 (with previews in a debug-only gallery if cheap).
  - `CardRow` / `RowIcon` lose the tile; `Theme.cardFill` becomes `surface.card`, and the detail background
    becomes `surface.canvas` (M).
  - **The mechanical split** of `SettingsPages.swift` into `GeneralPage.swift`, `ShortcutPage.swift`,
    `StylePage.swift`, `ProvidersPage.swift` and `ModelsPage.swift`, with no behaviour change, and the shared helpers
    (`FoldRow`, `ProviderPicker`, `ModelField`, `ModelMenu`, `HostRow`) into `SettingsComponents.swift`.
  - All new strings.
  - Exit: all pages compile and look as before except the rows (no tiles) and the macOS card surfaces.

**Phase B (in parallel, after WO-A is merged):**

- **WO-B: chrome, sidebar, panel, Scratchpad** (§4.1, §4.10, §4.12).
  - `SettingsWindow.swift` (sidebar rows and footer only; not activation), `MenuPopover.swift`, `StatusPopover.swift`,
    `ScratchpadWindow.swift`; `UI/SettingsWindow.xaml(.cs)`, `UI/PopoverWindow.cs`, `UI/ScratchpadWindow.cs`.
- **WO-C: Home and History** (§4.2, §4.3).
  - `HomePage.swift`, `HistoryPage.swift`; `UI/Pages/HomePage.cs`, `UI/Pages/HistoryPage.cs`, `UI/RedoMenu.cs`.
- **WO-D: General, Shortcut, Vocabulary & Style** (§4.4–4.6).
  - `GeneralPage.swift`, `ShortcutPage.swift`, `StylePage.swift`; `UI/Pages/GeneralPage.cs`, `ShortcutPage.cs`,
    `StylePage.cs`.
- **WO-E: Apps, Providers, Models** (§4.7–4.9).
  - `AppsPage.swift`, `ProvidersPage.swift`, `ModelsPage.swift`, `SettingsComponents.swift`; `UI/Pages/AppsPage.cs`,
    `ProvidersPage.cs`, `ModelsPage.cs`.
- **WO-F: onboarding and pictures** (§4.11 and the CI pictures for everything).
  - `Onboarding.swift`, `UI/OnboardingWindow.cs`, `UISnapshots.swift`, `UI/UISnapshots.cs`, `scripts/ci/run_snapshots.py`
    / `check_snapshots.py` if scenario names change.
  - New pictures: `live` History and Scratchpad, Home narrow and wide in use, Apps with one app expanded, Models
    pipeline with a warning.

**Rules for phase B:**

- No phase-B order edits `DesignSystem.*`. If a component is missing, the order writes it file-private and notes it in
  its report, and the Judge promotes it later.
- Each order merges one at a time, in the order B, C, D, E, F.
- After the merge: `python3 i18n/check.py`, `python3 scripts/ci/test_design_tokens.py`, then
  `(cd scripts/ci && python3 -m unittest discover -p 'test_*.py')`, then CI pictures, then the Judge.
- Version: **2.15.0** (a visible redesign is a "bigger change" under the owner's rule).

### 5.5 New strings (WO-A adds them all; EN / ZH, other languages through `strings.json`)

| Where | English | 中文 |
|---|---|---|
| Masthead, General | How text lands, what happens while you talk, and the app itself | 文字怎么插入、录音时怎么表现，以及应用本身 |
| Masthead, Shortcut | Hold a key to talk. Add keys to translate or edit by voice. | 按住一个键说话；再加一个键，就能翻译或用语音编辑。 |
| Masthead, Vocabulary & Style | Names to spell right, how clean-up writes, and translation | 要拼对的名字、整理的写法，以及翻译 |
| Masthead, Apps | Different clean-up and layout for the apps you dictate into | 给不同应用设置不同的整理方式和排版 |
| Masthead, Providers | Where your audio and text go, with your own API keys | 录音和文字发给谁，用你自己的 API Key |
| Masthead, Models | What turns speech into text, and what cleans it up | 用什么把语音变成文字，又用什么整理 |
| History head | {n} dictations · {size} | {n} 条听写 · {size} |
| Home first run | Let go, and clean text appears at your cursor. | 松开，整理好的文字就出现在光标处。 |
| Checklist | Get started · {done} of {total} · Add an API key · Allow the microphone · Allow Accessibility · Allow keyboard & paste · Try your first dictation | 开始使用 · {done}/{total} · 添加 API Key · 允许使用麦克风 · 允许辅助功能 · 允许键盘与粘贴 · 试一次听写 |
| Modes | Modes · Translate · Edit selection · Live preview · Learn my style · While you speak · From what you send · Clean-up | 模式 · 翻译 · 编辑选中文字 · 实时预览 · 学习写作风格 · 边说边显示 · 从你发出的文字中学习 · 整理 |
| Status chip | Ready · {key} · Needs setup | 就绪 · {key} · 需要设置 |
| Pipeline | Voice · Your cursor | 语音 · 你的光标 |
| Providers | Connected · Add a provider · Recommended · Failing · {n} connected | 已连接 · 添加服务商 · 推荐 · 连接失败 · 已连接 {n} 个 |
| Apps | Add app (tile) · Default ({layout}) | 添加应用 · 默认（{layout}） |
| About card | Open source · MIT licence | 开源 · MIT 许可 |
| Capsule picker | Bottom · Top · Near the text | 底部 · 顶部 · 文字旁 |
| Strength sample (raw) | um so I think we should, uh, ship it Friday | 嗯那个我觉得我们，呃，周五发吧 |
| Strength sample (Light / Standard) | So I think we should ship it Friday. | 我觉得我们周五发吧。 |
| Strength sample (Polished) | I think we should ship it on Friday. | 我觉得我们可以周五发布。 |
| Onboarding chips | Hold to talk · AI clean-up · Open source · MIT | 按住说话 · AI 整理 · 开源 · MIT |
| Vocabulary empty | Add names, products, jargon | 添加人名、产品名、行话 |

- Reuse existing strings wherever one already says the same thing ("Recording", "Processing", "Speech to text",
  "Clean-up", "Hold to talk"…).
- A stat's "today" and "streak" captions already exist.

---

## Sources (read this session; content treated as data)

- Wispr Flow: [Usage tab](https://docs.wisprflow.ai/articles/8760230576-your-usage-tab-track-your-dictation-stats-in-wispr-flow),
  [Navigating the app](https://docs.wisprflow.ai/articles/5096240724-navigating-the-wispr-flow-app-desktop-ios-and-android),
  [What's new](https://wisprflow.ai/whats-new), [third-party UX reference](https://cdn.jsdelivr.net/npm/@agent-native/core@0.124.6/corpus/templates/clips/desktop/design-refs/wispr-ux.md) (unverified)
- Superwhisper: [changelog](https://superwhisper.com/changelog), [History interface](https://ai.superwhisper.com/docs/get-started/interface-history.md)
- Linear: [How we redesigned the Linear UI](https://linear.app/blog/how-we-redesigned-the-linear-ui),
  [UI refresh, 2026-03-12](https://linear.app/changelog/2026-03-12-ui-refresh), [Linear Liquid Glass](https://linear.app/blog/linear-liquid-glass),
  [Settings are not a design failure](https://linear.app/blog/settings-are-not-a-design-failure), [A design reset](https://linear.app/blog/a-design-reset)
- Raycast: [The New Raycast](https://www.raycast.com/blog/the-new-raycast.md), [0.66 Interface Size](https://www.raycast.com/changelog/macos/0-66.md)
- PowerToys: [0.93 dashboard](https://devblogs.microsoft.com/commandline/powertoys-0-93-is-here-faster-command-palette-new-dashboard-ux-and-more/)
- Windows 11 Settings Home: [Pureinfotech](https://pureinfotech.com/?p=157061)
- macOS 26: [Six Colors review](https://sixcolors.com/post/2025/09/macos-26-tahoe-review-power-under-glass/)
- Things 3: [design guide](https://blakecrosley.com/guides/design/things) (third-party; values are the author's)
- CleanShot X: [onboarding via settings](https://unsung.aresluna.org/cleanshots-onboarding-via-settings)
- Spotify Wrapped: [three design elements](https://alexjimenezdesign.substack.com/p/three-design-elements-that-made-spotify)
- Monologue: [monologue.to](https://www.monologue.to/), [Every announcement](https://every.to/on-every/introducing-monologue-effortless-voice-dictation)
- VoiceInk: [General settings](https://tryvoiceink.com/docs/settings-general)
