# UI audit: why OpenTypeless doesn't look good, and a design that would

*Design Scout, 2026-12-02. Evidence: the CI snapshots of `main` @ e7d693c (macOS and Windows; en, zh and de; light and
dark), the owner's live screenshot of the macOS Home page, the design-system code on both platforms, the UI git
history since September, and competitors' public material.*

Snapshot paths below are relative to the snapshot folder of this run,
`/tmp/claude-0/-home-user-OpenTypeless/340de9aa-1e7f-59c0-9be9-0107dc15e45f/scratchpad/baseline/`. For example,
`mac/en-dark/settings-en-home.png` means `…/baseline/mac/en-dark/settings-en-home.png`. The en-dark and zh-dark
scenarios have usage data; the light scenarios show a first run.

> **Read this before judging the snapshots.** The CI pictures make the app look worse than it is in places, and better
> in others:
> - On macOS they are drawn off-screen. Liquid Glass isn't drawn at all, the window is inactive (sidebar text greyed,
>   switches grey, the prominent **Continue** grey), and every glass keycap shows as bare text ("Fn" with no cap:
>   `mac/en-dark/settings-en-home.png`, `mac/en-dark/onboarding-en-3.png`).
> - The macOS Scratchpad snapshot is broken: a black-to-white gradient where the note list should be
>   (`mac/en-dark/scratchpad-en.png`, `mac/en-light/scratchpad-en.png`).
> - The Windows HUD snapshots capture only the capsule's content, without the capsule. They are 144×26 px glyphs on a
>   flat colour (`win/en-dark/hud-recording.png`), so CI has never shown what the Windows capsule looks like.
> - The **README screenshots are stale.** `docs/images/*.png` (last changed in 0adf6ea on 2026-11-07) show the
>   September and early-November UI: a coloured icon tile for every sidebar item and the page title, four stat boxes,
>   "Fn 🌐", a spend module in the menu-bar panel, the old History-last sidebar order, and the old dark capsule. Almost
>   nothing in them matches the app any more.
>
> The first work item below (W0) fixes the pictures, because a design nobody can see can't be judged or iterated on.

---

## 1. Verdict

1. **The app has no visual identity.** The brand (amber voice bars, crimson caret) appears only in a 28 pt tile in the
   corner. Everything else is the system's default blue, so in the owner's live screenshot the most saturated things
   are a bright-blue selection pill and blue sidebar icons that mean nothing. macOS sets no accent colour (there is no
   asset catalog, so it gets system blue). The HUD glow is cyan, teal and yellow-green. The Windows onboarding still
   uses the *retired* violet-to-blue logo gradient (`Palette.BrandStart/BrandEnd`). This is the biggest reason it reads
   as "a SwiftUI/WinUI template".
2. **There is no type system, so there is no hierarchy.** I counted about 36 different size and weight combinations on
   macOS (11, 11.5, 12, 12.5, 13… in half-point steps, mostly hard-coded `.system(size:)`, no text styles) and about
   19 on Windows, including 9.5 and 10.5 px text below Fluent's 12 px minimum. Neighbouring levels differ by half a
   point, so a page reads as one grey mass with a single big number in it. Page titles don't match either: 20 pt bold
   on macOS pages, 24 pt on macOS Home, 28 px on Windows.
3. **Every redesign changed decoration, not structure.** The history swings back and forth:
   - Sep: coloured tiles.
   - Nov 1 (3dcbda3): no tiles, one strip.
   - Nov 2 (5abc41a, c465e76): coloured tiles again.
   - Nov 10 (3663df3): monochrome.
   - Nov 11 (00aa8ff): one card.

   Each pass argued about icon tiles. None of them set tokens (scale, spacing, colour roles), so each removal of noise
   left something emptier, not something better. "Colour = state" was right, but nobody decided where the colour
   *should* live, so it ended up nowhere.
4. **The surfaces people see most are the least designed.** These are the capsule (seen many times a day), the
   first-run Home (what every new user and every README visitor sees) and the onboarding.
   - The first-run Home is a three-row card and about 55 % empty window (`mac/en-light/settings-en-home.png`).
   - The capsule is generic glass with a washed-out ↑, its colours unrelated to the brand, and CI can't even show it.
   - Setup warnings are repeated two or three times on one screen in orange: a sidebar pill, a Home banner, and a
     panel pill plus banner.
5. **What already works, and should be kept:**
   - The copy: short, plain and translated well.
   - "Hold [key] and speak" as the Home title.
   - The one-card figures (time saved as the hero, three stats under a hairline), which is a better layout than the
     four boxes it replaced.
   - History's two panes.
   - The "less on the page" and **?** discipline.
   - The Windows settings pages, which follow Windows 11 Settings closely and are the most polished screens in the app
     (`win/en-dark/settings-en-general.png`).
   - A distinctive logo with a real idea (voice → caret).

   The skeleton is good. It lacks a type scale, a colour plan and a few designed moments.

---

## 2. Screen-by-screen critique

### Home

| # | Finding | Evidence |
|---|---|---|
| H1 | The first run is mostly empty. Three tip rows and one grey line of 11.5 pt text, then 330 pt of blank page. The richest screen in the app is the one new users never see; the one they do see is the plainest. | `mac/en-light/settings-en-home.png`, `win/en-light/settings-en-home.png`, `mac/de-light/settings-de-home.png` |
| H2 | The keycap in the title is invisible in CI (glass keycap drawn off-screen). Live it renders, but as a *glass* cap: on the dark, flat page there is nothing behind it to refract, so it reads as a faint smudge. Windows's solid key (control fill, elevation border) reads as a key. | `mac/en-dark/settings-en-home.png` vs `win/en-dark/settings-en-home.png` |
| H3 | The page has no brand. The heatmap is system blue, the selection is system blue, the warning is orange. The amber and crimson of the mark appear only in the 28 pt tile. | `mac/en-dark/settings-en-home.png`; owner's live screenshot (bright-blue sidebar pill, blue sidebar icons) |
| H4 | The hierarchy is flat beyond the hero. Titles 12–13 pt, figures 22 pt, captions 11 pt, section labels 12 pt semibold secondary: the stats row, "Activity", "Spend" and "Recent" all weigh the same. "Activity" and "Spend" labels sit *outside* their cards in 12 pt grey, while "Time saved" sits inside its card: two kinds of section header on one page. | `mac/en-dark/settings-en-home.png`, `win/en-dark/settings-en-home.png` |
| H5 | The heatmap leaves its card half empty. The cells are a fixed size, so about 30 % of the card is padding on the right. The "Less … More" legend is 9.5 px text on Windows. | `mac/en-dark/settings-en-home.png` (right part of the Activity card), `win/en-dark/settings-en-home.png` |
| H6 | Money is shown to three decimals ("$0.175"), which looks like a debugging readout in a consumer dashboard. "$0" beside "$0.175" in the same column misaligns. | `mac/en-dark/settings-en-home.png` Spend card |
| H7 | The setup warning is said twice: an orange banner and an orange "Setup needed" pill at the bottom of the sidebar. On a first run the orange pill is the most saturated thing on the screen. | `mac/en-light/settings-en-home.png` |
| H8 | The top of the macOS page is tight. The title's cap height is about 25 pt from the window's top edge, under the compact toolbar; Windows gives it about 60 px. | `mac/en-dark/settings-en-home.png` vs `win/en-dark/settings-en-home.png` |

### History

| # | Finding | Evidence |
|---|---|---|
| Hi1 | The structure is good (list, then detail, in one card). The toolbar leads with a storage chip ("25 KB", or "**Zero KB**" on a first run, with "0 B" on Windows): the least useful fact gets the first position. Export is an icon-only split button next to it. | `mac/en-dark/settings-en-history.png`, `mac/en-light/settings-en-history.png`, `win/en-light/settings-en-history.png` |
| Hi2 | The selected row is filled with system blue, the third unrelated blue on the page. | `mac/en-dark/settings-en-history.png` |
| Hi3 | The detail pane is weak. A 13 pt semibold date as its title, then the text at body size. The words the user said, the content, are no bigger than the list rows. Windows's "Raw transcript" expander is a heavy bordered block for a secondary detail. | `mac/en-dark/settings-en-history.png`, `win/en-dark/settings-en-history.png` |
| Hi4 | The empty state is fine (icon, title, two lines) but generic. A "Transcribe File…" drop target there would earn its space. | `mac/en-light/settings-en-history.png` |

### Settings pages (General, Shortcut, Vocabulary & Style, Apps, Providers, Models)

| # | Finding | Evidence |
|---|---|---|
| S1 | macOS pages are a grouped Form, exactly like System Settings. That's correct and native, but with no title scale or spacing of its own the page *is* System Settings, which is the definition of "generic". | `mac/en-dark/settings-en-general.png` |
| S2 | macOS page titles are 20 pt bold, squeezed under the toolbar (cap height about 25 pt from the top), while Home's title is 24 pt. On Windows, 28 px titles with about 60 px of headroom look calmer and more premium. | `mac/en-dark/settings-en-shortcut.png` vs `win/en-light/settings-en-shortcut.png` |
| S3 | **Shortcut**: the key preview is a "large" glass keycap that is invisible in CI. The preset picker is a segmented control on macOS but three big equal buttons on Windows, where the selected one is a saturated accent-blue slab: the loudest element on that page. The Fn emoji-picker hint sits in its own card with a "?" *and* a button. | `mac/en-dark/settings-en-shortcut.png`, `win/en-light/settings-en-shortcut.png` |
| S4 | **Vocabulary & Style**: the vocabulary is a bare text area of comma-separated words, the page's main content, styled as a form field. Two large empty text areas (vocabulary, clean-up preferences) make the page look unfinished. | `mac/en-dark/settings-en-style.png`, `win/en-dark/settings-en-style.png` |
| S5 | **Apps**: the expanded Slack card is long, with four pickers and an empty text area. App icons are grey squares on macOS (CI has no apps installed), and Windows shows *no* app icon at all, so the list loses its strongest cue. The bundle ID is shown in grey under the card. | `mac/en-light/settings-en-apps.png`, `win/en-dark/settings-en-apps.png` |
| S6 | **Providers**: one card at the top of an empty page. The "Not set" pill is grey, the only signal that this is *why* dictation won't work. "Add provider" is top right on macOS but bottom left on Windows. | `mac/en-dark/settings-en-providers.png`, `win/en-dark/settings-en-providers.png` |
| S7 | **Models**: dense but readable. A text field with a separate list button for the model is fiddly on both platforms. On Windows every row is its own 62 px card: seven cards and a banner before Clean-up starts, a long scroll for a page of pickers. | `mac/en-dark/settings-en-models.png`, `win/en-light/settings-en-models.png` |
| S8 | Row icons: macOS rows have none (forms) while Windows rows have 20 px Fluent icons. That's platform-correct and should stay. | `mac/en-dark/settings-en-general.png`, `win/en-dark/settings-en-general.png` |

### Menu-bar panel (macOS) and tray flyout (Windows)

| # | Finding | Evidence |
|---|---|---|
| P1 | Warnings are said twice: the "Setup needed" pill in the header *and* the banner under the status module, both orange. | `mac/en-dark/popover-en.png`, `win/en-dark/popover-en.png` |
| P2 | The status module is a blue gradient circle with a mic: the only gradient in the app, in system blue, with no relation to the brand. The keycap in it is invisible in CI. | `mac/en-dark/popover-en.png` |
| P3 | macOS menu rows mix filled and outline symbols (gearshape.fill, clock.fill, square.and.pencil, a doc icon, power). | `mac/en-dark/popover-en.png` |
| P4 | The Windows command band mixes labelled buttons (Settings, History) with icon-only ones (Scratchpad, Paste, Quit). A disabled Paste becomes a bordered box that looks pressed. | `win/zh-light/popover-zh.png`, `win/en-dark/popover-en.png` |
| P5 | Recent rows use 13 pt text, 11 pt metadata and a copy glyph on every row. It's busy but works; "Click to copy" plus a copy icon on each row is redundant. | `mac/en-dark/popover-en.png` |

### Capsule (HUD)

| # | Finding | Evidence |
|---|---|---|
| U1 | The capsule is the product's face and is unbranded. Glass tinted 30 % with *system blue*, a ✕ in black or white, and an ↑ in a 30 % accent circle that comes out washed-out purple over colourful content. The glow (cyan, teal, yellow-green) shares no colour with the logo. | `mac/en-light/hud-recording.png`, `mac/en-dark/hud-working.png`, `HUD.swift` (`glass`, `SendButton`) |
| U2 | In the light snapshot the ✕ renders as a **blank white disc**: the glyph is `textBackgroundColor` on `Color.primary`, and both resolve to white there. This could be a snapshot artefact or a real contrast bug; check with `--live`. | `mac/en-light/hud-recording.png`, `mac/en-light/hud-preview.png` |
| U3 | Notices (copied, spending, error) are bold black text on the backdrop with a small coloured glyph. Without the glass in CI they can't be judged, and on Windows the capsule isn't captured at all. | `mac/en-light/hud-spending.png`, `mac/en-dark/hud-error.png`, `win/en-dark/hud-error.png` |
| U4 | Wispr Flow's dark pill is recognisable from across the room. Ours changes with light and dark mode and with whatever is behind it, so it never becomes an *object*. | Compare `docs/images/recording.png` (the older dark capsule was more legible) |

### Onboarding

| # | Finding | Evidence |
|---|---|---|
| O1 | Step 1 is the best screen in the app: big tile, 28 pt title, three feature rows with accent icons. But the icons are system blue, the wash is system blue on macOS and the *old violet* on Windows, and the step dots on Windows are the violet-to-blue gradient. | `mac/en-light/onboarding-en-1.png`, `win/en-dark/onboarding-en-1.png`, `win/en-light/onboarding-en-2.png` |
| O2 | Step 2 (provider): four identical grey tiles with no logos. macOS puts On-device as a separate button, while Windows makes it a fifth tile, so the two platforms differ for no reason. The selected tile on Windows is a saturated blue slab. | `mac/en-dark/onboarding-en-2.png`, `win/en-light/onboarding-en-2.png` |
| O3 | Step 3 (try it): the "Fn" keycap is invisible on macOS (CI). This is the "aha" moment and is styled like a form: an orange key warning, then a text box. | `mac/en-dark/onboarding-en-3.png`, `win/en-dark/onboarding-en-3.png` |
| O4 | Step 4: a generic green check circle, then a copy of Home's tips card. The finale has no brand moment. | `mac/en-light/onboarding-en-4.png`, `win/en-light/onboarding-en-4.png` |

### Scratchpad

| # | Finding | Evidence |
|---|---|---|
| Sc1 | The macOS snapshot is broken (see the note at the top), so the design can't be reviewed in CI at all. | `mac/en-dark/scratchpad-en.png` |
| Sc2 | Windows is clean (a Notes-like list and editor) but the editor is body-size 14 px text running the full width. For a writing surface, a 15–16 pt reading size, 1.5 line height and a ~680 pt line length would make it feel like a page. | `win/en-light/scratchpad-en.png`, `mac/en-light/scratchpad-en.png` (right pane) |

---

## 3. What the best competitors do visually that we don't

Sources are linked. Where the page could only be read as text, I say so; anything marked *(from product knowledge)* has
not been re-checked against a current screenshot in this run and should be confirmed by eye before it's quoted.

- **Wispr Flow: a brand and a voice, not a settings app.** Its 2025 rebrand
  ([wisprflow.ai/rebrand](https://wisprflow.ai/rebrand)) pairs Figtree with an editorial serif and uses warm neutrals,
  green only on calls to action, generous spacing and soft corners: "less SaaS dashboard, more editorial Sunday". The
  Flow Bar is a small dark pill at the bottom centre with white level bars
  ([UX reference](https://cdn.jsdelivr.net/npm/@agent-native/core@0.124.6/corpus/templates/clips/desktop/design-refs/wispr-ux.md));
  it can now be moved, and the Hub gained light, dark and system themes in Oct 2026
  ([Digital Trends](https://www.digitaltrends.com/computing/wispr-flow-asked-its-haters-what-was-wrong-and-more-than-700-people-answered/)).
  The Hub opens on a welcome, the shortcut, history and stats
  ([docs](https://docs.wisprflow.ai/articles/5096240724-navigating-the-wispr-flow-app-desktop-ios-and-android)), much
  like our Home. *Lesson: the same content, but with a typographic voice and one owned colour.*
- **Superwhisper: the recording window is the product.** It has a full and a mini recording window, a mode picker in
  the window, and a macOS 26 design refresh
  ([rec-window docs](https://superwhisper.com/docs/get-started/interface-rec-window),
  [changelog](https://superwhisper.com/changelog)). *Lesson: they spend their design effort on the recording surface;
  we spend ours on settings rows.*
- **Linear: calm through typography and restraint, not through emptiness.** Inter Display for headings, a
  neutral-first theme with only limited colour mixed in
  ([how we redesigned the Linear UI](https://linear.app/blog/how-we-redesigned-the-linear-ui)); a 2026 "calmer, more
  consistent interface" ([changelog](https://linear.app/changelog/2026-03-12-ui-refresh)). Their Liquid Glass work
  keeps depth from blur and lighting but drops refraction for legibility, "a ProKit philosophy: purpose-built,
  disciplined" ([Linear Liquid Glass](https://linear.app/blog/linear-liquid-glass)). And "design debt… is best paid in
  larger sweeps" ([a design reset](https://linear.app/now/a-design-reset)), which is the opposite of our
  one-decoration-per-commit history. *Lesson: when you remove colour, you must add typographic contrast.*
- **VoiceInk**: its dashboard (activity, time saved, model performance) is what our one-card figures are modelled on
  ([tryvoiceink.com](https://tryvoiceink.com/), [docs](https://tryvoiceink.com/docs/introduction)). Reviewers call the
  interface "a little bit confusing at first"
  ([Softpedia](https://mac.softpedia.com/get/Generative-AI-Tools/VoiceInk.shtml)), so it's a floor, not a ceiling.
- **Typeless, Monologue, Aqua Voice, Willow**
  ([typeless.com](https://www.typeless.com/), [monologue.to](https://www.monologue.to/),
  [withaqua.com](https://withaqua.com), [willowvoice.com](https://willowvoice.com)): their sites show the product
  *in context* (text appearing in Slack, Mail or a code editor) rather than settings screenshots. Monologue sells modes
  (Chatting, Email, Notes, Coding) as tabs. Typeless redesigned its dictionary as an organised list (macOS v0.8.0
  [release notes](https://www.typeless.com/help/release-notes/macos)). *Lesson: the vocabulary deserves to be a list or
  chips, not a text area, and our README should show text landing in an app.*
- **Raycast, Things 3, Arc** *(from product knowledge)*: polished native Mac apps share four traits.
  - One owned colour used sparingly: Raycast's red, Things' blue, Arc's user theme.
  - Custom, physical-looking keycaps (Raycast).
  - Large, confident titles with lots of air above them (Things).
  - One signature motion: Things' checkbox, Arc's sidebar.

  ([raycast.com](https://www.raycast.com), [culturedcode.com/things](https://culturedcode.com/things/),
  [arc.net](https://arc.net)). None of them use the system blue as their identity.

*(The Market Scout's `research/competitors.md` did not exist when this was written; reconcile when it lands.)*

---

## 4. Design direction: **"Ink & Ember"**

**In one line:** neutral ink chrome (graphite selection, monochrome icons, black or white primary buttons), a strict
six-step type scale with real contrast, and the logo's two colours used only where the *voice* is: amber while you
speak, crimson where text lands.

Why this and not another round of tiles: the history shows coloured tiles were tried twice and rejected twice as
noise, and pure monochrome was tried and is what the owner calls ugly. The missing piece in both was a type scale and
a *reason* for colour. "Colour = state" stays, made literal:

- **Amber** is the voice state (listening, the level bars, activity).
- **Crimson** is the caret state (text landing: the ↑ insert button, the working ring).
- **Ink** is everything at rest.
- Attention colours (yellow warning, red error) stay the system's own.

The system blue that meant nothing goes away, and with it the "bright-blue pill".

It stays native:

- On macOS 26 the sidebar stays the system's Liquid Glass sidebar, forms stay grouped Forms, and the app accent only
  applies when the user's accent is set to Multicolor (the system rule), so someone who picked Purple still gets
  Purple.
- On Windows the pages stay Windows 11 Settings cards on Mica; we only re-key the accent resources and the type ramp
  to Fluent's own styles.

### 4.1 Colour

| Role | Light | Dark | macOS | WinUI | Used for |
|---|---|---|---|---|---|
| **Ink** (app accent) | `#2C2C30` | `#E6E6EA` | `AccentColor` in an asset catalog (see W1), plus `.tint(Theme.ink)` on each hosting root | Override `AccentFillColorDefaultBrush`/`Secondary`/`Tertiary`, `AccentTextFillColor*`, `SystemAccentColor` in `App.xaml` `ThemeDictionaries` | Sidebar selection, switches, primary buttons, links, focus rings |
| On-ink text | `#FFFFFF` | `#141416` | `.foregroundStyle(.background)` | `TextOnAccentFillColorPrimaryBrush` override | Text and glyphs on primary buttons |
| **Amber** (voice) | `#E08A00` (text and icons, AA on white) / `#FFA000` (fills) | `#FFB020` | `Theme.voice` | `Palette.Voice` | Recording state everywhere, HUD level bars, heatmap ramp, the popover's "Recording" status |
| **Crimson** (caret) | `#D41239` | `#FF4D6A` | `Theme.caret` | `Palette.Caret` | HUD ↑ and working ring, the "text inserted" moment, the Home hero's accent rule |
| Warning | system yellow triangle (`exclamationmark.triangle.fill` multicolor), neutral banner fill | same | `.symbolRenderingMode(.multicolor)` | `InfoBarSeverity.Warning` (already yellow) | Setup issues. Orange is retired as the warning colour, so it can't be mistaken for amber. |
| Error / destructive | `systemRed` | `systemRed` | `.red` | `SystemFillColorCriticalBrush` | Errors, Delete |
| Success | `systemGreen`, sparingly | | `.green` | `SystemFillColorSuccessBrush` | "Test passed" only. The onboarding finale uses the mark, not a green check. |
| Surfaces | system | system | `windowBackgroundColor`; cards `Theme.cardFill` (unchanged) | Mica; `CardBackgroundFillColorDefaultBrush` | unchanged |
| Heatmap ramp | `quaternaryFill` → amber at 25 / 50 / 75 / 100 % | same steps on the dark card | computed from `Theme.voice` | same | Activity |

Retire `Palette.BrandStart/BrandEnd` (the old violet logo) and `Tint.Blue` as a decorative colour. Keep `Tint.Blue`
only for the "update available" info banner, which Fluent's `Informational` already covers.

### 4.2 Type scale (six steps; nothing else)

| Token | macOS | Windows | Use |
|---|---|---|---|
| `display` | 40 pt semibold, **SF Pro Rounded**, `monospacedDigit()`, tracking −0.5 | 40 px `TitleLargeTextBlockStyle` (Segoe UI Variable Display semibold) | One hero figure per screen: time saved, the onboarding title |
| `title` | 26 pt bold (`.largeTitle.bold()`) | 28 px `TitleTextBlockStyle` | Page titles, the Home headline, onboarding step titles |
| `title2` | 20 pt semibold, Rounded for figures | 20 px `SubtitleTextBlockStyle` | Secondary figures (words, wpm, dictations, spend amounts), the History detail heading |
| `headline` | 13 pt semibold (`.headline`) | 14 px `BodyStrongTextBlockStyle` | Section titles (*inside* the top of the card on Home, the form's own header on settings pages), row titles in lists |
| `body` | 13 pt (`.body`) | 14 px `BodyTextBlockStyle` | Rows, list text, popover text |
| `caption` | 11 pt (`.subheadline`), secondary | 12 px `CaptionTextBlockStyle`, secondary | Sublines, timestamps, legends, footers |

- No other sizes are allowed. 9.5, 10, 10.5, 11.5, 12 and 12.5 all go: map each to the nearest token.
- Long text that people read (the History detail, the Scratchpad editor) uses `body` at 15 pt with a line height of
  1.45 and lines of at most 680 pt. This is a *reading* size, not a new UI level.
- SF Pro Rounded for numbers echoes the round-ended strokes of the logo. It's a free, native brand cue on macOS.
  Windows has no rounded system face, so it uses Segoe UI Variable Display, the Fluent equivalent.
- Implementation: macOS adds `enum TextStyle` with view modifiers `.textStyle(.headline)`; Windows adds
  `Ui.Text(…, TextRole.Headline)` that applies the named Fluent style. A grep test in CI fails on any remaining
  `.system(size:` / `FontSize =` outside DesignSystem (W2).

### 4.3 Spacing, layout, radii

- **Grid:** 4 pt. Tokens are `xs 4`, `s 8`, `m 12`, `l 16`, `xl 24`, `2xl 32`, `3xl 48`.
- **Page:** horizontal margin 32 pt on macOS and 36 px on Windows. Title top 28 pt below the toolbar on macOS (from
  10 today) and 40 px on Windows. 8 pt between the title and its subline, 24 pt from the title block to the first
  section, 32 pt between sections on Home and History. Settings forms keep the system's own section spacing.
- **Cards** (Home, History, onboarding): 20 pt inner padding for hero and figure cards, 16 pt for lists. The section
  title goes *inside* the card's top edge (`headline` plus an optional trailing link), never as grey text floating
  above it.
- **Widths:** forms 720 pt (unchanged), Home 900 pt (unchanged). The heatmap cells grow to fill the card's width, from
  10 to 14 pt with a 3 pt gap.
- **Radii:**
  - macOS: controls 6, keycap 7, banners 12, cards 14 (matching the grouped form), capsule fully round. Nested
    elements are concentric (inner radius = outer − padding).
  - Windows: `ControlCornerRadius` 4, `OverlayCornerRadius` 8 (unchanged), keycap 5, flyout 8.

### 4.4 Elevation and materials

- **macOS:** Liquid Glass only on things that float: the HUD, the popover (system), the sidebar (system) and toolbar
  buttons. **Keycaps stop being glass.** They become solid keys:
  - Light: fill `#FFFFFF`, a 1 pt `#000/12 %` border and a 1.5 pt bottom inner shadow `#000/18 %`.
  - Dark: fill `#3A3A3E`, a 1 pt `#FFF/10 %` top highlight and a 1.5 pt bottom shadow `#000/40 %`.
  - Text in `.semibold`, Rounded.

  Glass needs something behind it to refract. On a flat page it reads as a smudge, and in CI it doesn't render at all.
- **Windows:** Mica for windows, DesktopAcrylic for the tray flyout (unchanged), `CardBackgroundFillColorDefault` for
  cards, and no custom drop shadows.
- **The HUD is always dark** on both platforms, in light and dark mode: a fixed object, like the Dynamic Island or
  Wispr's pill.
  - macOS: `.glassEffect(.regular.tint(.black.opacity(0.55)))` with `.environment(\.colorScheme, .dark)` on the
    capsule.
  - Windows: DesktopAcrylic with `RequestedTheme = Dark` and a `#1C1C1E` at 70 % tint.

### 4.5 Iconography

- **macOS:** SF Symbols, *outline* (regular weight matching the adjacent text) everywhere in lists and menus. Use
  `.fill` only for state glyphs (the warning triangle, the recording dot). In the sidebar, `.listItemTint(.monochrome)`.
  In the popover, outline for all menu rows (fixes P3).
- **Windows:** Fluent System Icons, regular; filled only for the selected nav item and InfoBar glyphs (unchanged).
- **Brand glyph:** a `VoiceBars` view, the logo's three round bars and caret at small sizes, used for the empty states
  (History, Home first run), the popover's status module and the onboarding finale instead of a mic or a green check.

### 4.6 Motion

| Token | macOS | Windows | Use |
|---|---|---|---|
| `quick` | `.easeOut(duration: 0.12)` | 83 ms, `ControlFastAnimationDuration` | Hover, press, ? reveal |
| `standard` | `.spring(response: 0.3, dampingFraction: 0.86)` | 167 ms decelerate (`ControlNormalAnimationDuration`) | Page content, card expand, list selection |
| `emphasized` | `.spring(response: 0.42, dampingFraction: 0.72)` | 333 ms with a `CubicBezier(0.1,0.9,0.2,1)` ease | HUD appear and disappear, onboarding step change |

**Signature motion:** as a recording starts, the HUD's three centre level bars rise in amber (the logo's bars). On
release, a crimson caret-shaped cursor blinks once on the ↑ button before the working ring starts. The glow keeps its
halftone dots, recoloured from cyan, teal and yellow-green to **amber above and crimson below** (the mark's two
colours), at the same 2 s fade. Respect Reduce Motion: there the glow is off and the bars change without springs.

### 4.7 Per-surface spec (what changes)

- **Sidebar:**
  - Graphite selection and monochrome icons (via the ink accent).
  - The "Setup needed" pill at the bottom goes. Instead, a 7 pt yellow dot sits at the trailing edge of the page that
    needs attention (Providers or General), like a Mail badge.
  - The app tile plus name stay.
- **Home (with data):**
  - Headline: `title` with solid keycaps, and 28 pt above it.
  - Setup issues: one neutral-filled banner per issue, with the yellow multicolor triangle.
  - Figures card:
    - "Time saved" in `headline` on top, then the `display` figure with its basis as a `caption` *beside* it.
    - A 3 pt crimson rule 24 pt wide under the hero (the caret), the only colour in the card.
    - Under the hairline, three columns of `title2` figure, `body` label and `caption` context.
  - Activity (2/3) and Spend (1/3): titles inside the cards; the heatmap in amber, filling the card.
  - Spend: two decimals at or above $0.01, "<$0.01" below that, and `title2` amounts right-aligned with tabular
    digits.
  - Recent: unchanged layout, with the title inside the card.
- **Home (first run):**
  - Below the headline, a **Try it** card: a 120 pt tall text box with the placeholder "Hold Fn and say something",
    the same field as onboarding step 3. It is focused, so pressing the key puts words straight into it.
  - Under it, the three tips as **three columns** (a keycap illustration, then a `headline` and a `caption`) instead
    of three rows.
  - The page is then about 80 % full and its main action is obvious.
- **History:**
  - The toolbar order becomes Transcribe File… (bordered), Export (menu), then a ⋯ menu that holds storage and
    retention.
  - The detail pane: the date in `caption`, the dictated text in the 15 pt reading size, and metadata in a single
    `caption` line at the bottom.
  - The selected row uses neutral selection (ink at 10 %), not blue.
- **Settings pages:** the `title` token with 28 pt above it, and otherwise system forms (macOS) and Windows Settings
  cards (Windows), unchanged. Specific fixes:
  - **Shortcut**: the preset picker is a segmented control on both platforms (`Segmented` on Windows, or a
    `RadioButtons` row in the card). Never a filled accent slab.
  - **Vocabulary**: words as removable chips in a wrapping flow (content, not decoration; the "no capsule tags" rule
    was about metadata tags), with an "Add word" field at the end. Import and Export go in a ⋯ menu.
  - **Apps**: show the real app icon on Windows (`SHGetFileInfo` / `StorageFile.GetThumbnailAsync` for the exe, or
    the Store logo), and move the bundle ID behind the card's ⋯.
  - **Providers**: "Not set" becomes a yellow dot plus text (warning colour) on the card that blocks dictation, and
    "Add provider" goes top right on both platforms.
- **Popover / tray flyout:**
  - The header pill only for Recording (amber) and Processing (crimson ring). Setup issues stay as the banner alone.
  - The status module drops the blue gradient circle. At idle it shows `VoiceBars` in ink on a quaternary circle.
    While recording, the bars animate in amber; while processing, a crimson ring.
  - Outline symbols in the menu rows.
  - On Windows, the band is all icon-only (each with a tooltip, as in the Windows 11 Quick Settings footer), or all
    labelled. A disabled button is transparent, not boxed.
- **HUD:** always dark. ✕ is a white 12 % circle with a white glyph. The waveform is amber, with dots in white 50 %
  while quiet. ↑ is a **crimson** filled circle with a white arrow. Working is the same crimson ring round ■. Notices
  are white text on the dark capsule, with yellow, red or amber glyphs. The glow is amber and crimson. These are the
  same values on both platforms.
- **Onboarding:**
  - Wash: amber at 7 % fading to clear over the top 40 %, on both platforms (replaces the system blue and the old
    violet).
  - Step dots: ink.
  - Feature icons: ink, not blue.
  - The provider tiles get the providers' wordmarks or monograms in `headline`, the selected tile an ink 2 pt ring
    (not a filled slab), and On-device is a tile on both platforms.
  - Step 3: solid keycap and a larger text box; the API-key warning goes *below* the box, so the box stays the hero.
  - Step 4: the animated mark (bars rise, the caret blinks) at 96 pt instead of the green check.
  - The primary button is ink on both platforms.
- **Scratchpad:** the reading-size editor (15 pt, 1.45, 680 pt measure, centred in the pane), the list in `body` and
  `caption`, and neutral selection.

---

## 5. Work items, highest visual impact per effort first

Each item lists the files involved and how to verify it in the CI snapshot PNGs. "Both platforms" means the macOS and
Windows changes ship in one work order, as the ground rules require. New strings go into `i18n/strings.json` with all
eight translations.

### W0. Make the pictures true (prerequisite, small)

**Files:** `macos/Sources/OpenTypeless/UISnapshots.swift`, `windows/src/OpenTypeless/UI/UISnapshots.cs`,
`scripts/ci/run_snapshots.py`, `.github/workflows/macos.yml`.

1. Run the macOS snapshots once more with `--live` (the code exists: `showAndCapture`, window-server capture) for the
   settings pages, the popover, the onboarding and the HUD. Keep the off-screen set as a fallback. This shows glass,
   keycaps, the active-window sidebar and the prominent buttons as users see them.
2. Fix the macOS Scratchpad snapshot (the list pane renders as a gradient).
3. On Windows, capture the HUD *window* (the capsule's backdrop composited, as the settings capture already does with
   its background colour) over the same colourful test backdrop macOS uses, at the same scale.

**Verify:**
- `mac/*/settings-*-home.png` shows the keycap.
- `mac/*/scratchpad-*.png` shows three notes.
- `win/*/hud-recording.png` is about 420×110 and shows a capsule.

### W1. Ink & Ember colour roles (highest impact, small to medium)

**macOS files:** `DesignSystem.swift` (`Theme.ink/voice/caret`), `SettingsWindow.swift` (`.listItemTint(.monochrome)`,
`.tint(Theme.ink)` on the sidebar and detail hosting roots), `MenuPopover.swift`, `Onboarding.swift`, `HomePage.swift`
(heatmap colours), the macOS packaging script (compile `Assets.xcassets` with an `AccentColor` via `xcrun actool`, add
`NSAccentColorName` to Info.plist so AppKit's sidebar selection follows it).

**Windows files:** `App.xaml` (ThemeDictionaries overriding the accent brushes), `DesignSystem.cs` (remove
`BrandStart/End`, add `Voice/Caret`), `OnboardingWindow.cs` (wash and dots), `HomePage.cs` (heatmap).

**Changes:** the colour table in 4.1. Setup warnings move from orange to the yellow triangle with a neutral fill.

**Verify:**
- In `settings-*-home.png` (both platforms, dark) no system-blue pixels remain in the sidebar or the heatmap; the
  heatmap is amber.
- `onboarding-*-1.png` on Windows has no violet.
- `popover-*.png` has no blue gradient circle.

### W2. One type scale (high impact, medium)

**Files:** `DesignSystem.swift` (a `TextStyle` enum and modifier), every macOS UI file (replace `.font(.system(size:…))`);
`DesignSystem.cs` (`TextRole` mapped to the Fluent styles), `UI/Pages/*.cs`, `PopoverWindow.cs`, `HudWindow.cs`,
`OnboardingWindow.cs`, `ScratchpadWindow.cs`.

**Changes:** the table in 4.2. Add a CI check (a Python script in `scripts/ci/`) that fails on `.system(size:` outside
`DesignSystem.swift`, and on `FontSize =` or numeric `Ui.Text` sizes outside `DesignSystem.cs`, apart from the HUD's
waveform glyph sizes, which are allowlisted.

**Verify:**
- macOS page titles measure 26 pt, with the cap height at least 40 pt below the window top in
  `settings-*-general.png`.
- No text in any PNG is smaller than 11 pt / 12 px; check the heatmap legend in `win/*/settings-*-home.png`.
- Home figures use Rounded digits.

### W3. The HUD as the signature (high impact, medium)

**Files:** `HUD.swift` (`HUDView.glass`, `CancelButton`, `SendButton`, `RecordingGlow` colours, notice text colour),
`HudWindow.cs`, `HudGlow.cs`, `DESIGN.md` (the HUD paragraph).

**Changes:** the HUD spec in 4.7: always dark, amber bars, crimson ↑ and ring, amber and crimson glow, white notice
text. Fixes U2's blank ✕.

**Verify:**
- `hud-recording.png` and `hud-working.png` on both platforms (after W0): a dark capsule, an amber waveform and a
  crimson ↑, identical in light and dark.
- `hud-error.png`: white text readable on the capsule.

### W4. Solid keycaps (high impact, small)

**Files:** `DesignSystem.swift` (`KeyCap`, `KeyCaps`: drop `glassEffect` and `GlassEffectContainer`, add the solid key
from 4.4), `DesignSystem.cs` (`KeyCaps`: same values, 5 px radius).

**Verify:**
- `mac/*/settings-*-home.png`, `mac/*/settings-*-shortcut.png`, `mac/*/onboarding-*-3.png` and `mac/*/popover-*.png`
  show a visible key in the off-screen snapshots too.

### W5. Home: first run and hierarchy (high impact, medium)

**Files:** `HomePage.swift`, `UI/Pages/HomePage.cs`, `SettingsWindow.swift` (sidebar dot instead of the pill),
`SettingsWindow.xaml.cs`, `UsageFormat` (money rounding: `TypelessCore` on both platforms, with shared test cases).

**Changes:**
- The first-run **Try it** card and the three-column tips.
- Section titles inside the cards.
- The crimson hero rule.
- A heatmap that fills its card.
- Spend to two decimals.
- No duplicate setup pill.

**Verify:**
- `*/en-light/settings-en-home.png`: under 30 % of the page area empty, the Try-it box visible, no orange pill in the
  sidebar.
- `*/en-dark/settings-en-home.png`: the heatmap reaches within 16 pt of the card's right edge; spend shows "$0.18".

### W6. Popover and tray flyout cleanup (medium impact, small)

**Files:** `MenuPopover.swift`, `PopoverWindow.cs`.

**Changes:** P1 to P4: one warning, the `VoiceBars` status module, outline symbols, a consistent band.

**Verify:**
- `*/popover-*.png`: exactly one yellow or orange element when setup is needed.
- macOS menu rows are all outline.
- The Windows band is all icons or all labels.

### W7. Onboarding brand pass (medium impact, medium)

**Files:** `Onboarding.swift`, `OnboardingWindow.cs`.

**Changes:** the onboarding spec in 4.7: the amber wash, ink dots and icons, provider monograms with ring selection,
On-device as a tile on both platforms, the warning below the try-it box, the animated mark on step 4 instead of the
green check, and an ink primary button.

**Verify:**
- `onboarding-*-1..4.png` on both platforms: no system blue or violet.
- Step 2 shows five tiles on both platforms.
- Step 4 shows the mark.

### W8. History and Scratchpad reading surfaces (medium impact, small)

**Files:** `HistoryPage.swift`, `UI/Pages/HistoryPage.cs`, `ScratchpadWindow.swift`, `UI/ScratchpadWindow.cs`.

**Changes:**
- Toolbar order, with storage moved into ⋯.
- The 15 pt reading text in the detail pane and the editor.
- Neutral selection.
- A lighter "Raw transcript" disclosure on Windows (a `HyperlinkButton` with a chevron instead of an `Expander`).

**Verify:**
- `*/settings-*-history.png`: Transcribe File… is the first toolbar item and "Zero KB" is gone.
- `*/scratchpad-*.png`: the editor text is visibly larger than the list text.

### W9. Settings page fixes (medium impact, medium)

**Files:** `SettingsPages.swift`, `AppsPage.swift`, `UI/Pages/{ShortcutPage,StylePage,AppsPage,ProvidersPage}.cs`.

**Changes:** S3 to S6:
- Segmented presets.
- Vocabulary chips (the stored format stays a comma list, so `TypelessCore` is unchanged).
- Windows app icons.
- "Add provider" in the same place on both platforms.
- The provider warning state.

**Verify:**
- `*/settings-*-shortcut.png`: no filled accent slab.
- `*/settings-*-style.png`: chips.
- `win/*/settings-*-apps.png`: icons, or a monogram fallback in CI.

### W10. Refresh the README screenshots (small, last)

**Files:** `docs/images/{home,history,models,vocabulary,menu-bar,recording}.png`, all nine `README*.md` alt texts if
they describe what's in the pictures.

**Changes:** after W1 to W5, take the images from the macOS `--live` snapshots (en, dark, data scenario) at 2×. Add one
image of the *capsule over a real app* (text landing in Mail or Slack), as the competitors do. Add
`scripts/ci/readme_images.py`, which copies the chosen snapshot files into `docs/images/`, so a later redesign can't
leave them stale again.

**Verify:**
- `docs/images/home.png` matches `mac/en-dark/settings-en-home.png` from the same commit: the sidebar order is Home
  and History first, with no coloured tiles.

### Also update `docs/DESIGN.md` "## UI" in the same orders

Record the tokens (4.1 to 4.6) and the rule "colour = state: amber is the voice, crimson is the caret, ink is
everything at rest; the system accent is not the brand". Future passes then change tokens, not decorations.

**Expected effect:** W0 to W4 alone (mostly small items) should change how the app is perceived the most. The app gains
a recognisable capsule and its own colours, and stops looking like a system template, without moving a single row.
