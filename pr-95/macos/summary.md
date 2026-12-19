### Native UI rendering smoke test

English + Chinese + German + French × light + dark, and en-light-used (English, light, with the sample data the dark ones have); 9 scenarios, 43–49 images each: every Settings page at the default size and at the minimum (`narrow-*`), Home and History wide too (`wide-*`), each captured after resizing one window; Models with clean-up on a provider that has no key, the pipeline's warning beside a step that is set up (`warning-*`); in English and German the long pages scrolled to their end too (`bottom-*`), each checked to differ from its first screen; finding a setting, the search with its results (`search-*`) and General landed on a row far down (`landed-*`, checked to differ from its first screen); in German and French the Shortcut page's links at the minimum size, the disclosure's header at the top (`links-*`), checked the same way against the page's `narrow-*` picture. This does not test clicks or compare visual baselines. A contact sheet per scenario (`contact-<scenario>.png`) is at the root of the snapshots artifact.

All 416 images decoded and contained visible content.


#### Live (best effort)

en-light-live, en-dark-live, en-light-used-live: captured by the window server, 31 images each: real Liquid Glass, and every titled window (Settings, onboarding, the Scratchpad) as the key window of the active app. The app waits for that before each capture, and every Settings picture must have a red close button. The HUD is borderless and never key; `popover-live.png` is the real panel under a status item; `search-en.png` is a query typed into the real window's search field while it has the focus, `landed-en.png` that window landed on Preferences › Language (checked to differ from General's first screen), and Home and History are also taken from the real window resized to its minimum and wide (`narrow-*`, `wide-*`); en-light-used-live has the sample data, so History and Home are seen in use in light. The app leaves any of these out, reported missing here, rather than capture it in the background. A window that isn't key fails the run; anything else here is reported, not required.

- en-light-live: wide-en-home.png: 677 px tall, not 1000 ± 2 px at 1×: a view's minimum height pushed the window taller than it was sized
- en-light-live: wide-en-history.png: 677 px tall, not 1000 ± 2 px at 1×: a view's minimum height pushed the window taller than it was sized
- en-dark-live: wide-en-home.png: 677 px tall, not 1000 ± 2 px at 1×: a view's minimum height pushed the window taller than it was sized
- en-dark-live: wide-en-history.png: 677 px tall, not 1000 ± 2 px at 1×: a view's minimum height pushed the window taller than it was sized
- en-light-used-live: wide-en-home.png: 677 px tall, not 1000 ± 2 px at 1×: a view's minimum height pushed the window taller than it was sized
- en-light-used-live: wide-en-history.png: 677 px tall, not 1000 ± 2 px at 1×: a view's minimum height pushed the window taller than it was sized

#### Sidebar flicker burst (report only)

The settings window opened from the real menu-bar panel (twice: made, then reopened), the sidebar captured about every 16 ms from 0.25 s before the click to 1.5 s after it; times are from the click. A swing is a frame whose mean per-pixel luminance difference from the one before is at least 4 (or whose mean moved 3); a reversal is a swing back within a few frames. `-legacy` is 2.14.1's behaviour, for comparison. Frames, `frames.csv`, `states.csv`, `analysis.csv` and `burst.log` are in `<run>/flicker/`.

**en-dark-flicker**
- mode: WO-36
- strip: `flicker-en-dark-flicker.png`
- open 1: 26 frames at about 33 fps, mean luminance 31–34; 0 swings, 0 reversals: **steady**
  - swings: none
  - states: -215 ms start: active=1, visible=0, key=0, first_responder=, highlight=, table_style=, resets=0, panel=1; +49 ms active 1→0, panel 1→0; +620 ms active 0→1, visible 0→1, key 0→1, first_responder →SwiftUIOutlineListView; +817 ms highlight →-1, table_style →3, resets 0→1
- open 2: 33 frames at about 28 fps, mean luminance 31–31; 0 swings, 0 reversals: **steady**
  - swings: none
  - states: -222 ms start: active=1, visible=0, key=0, first_responder=SwiftUIOutlineListView, highlight=-1, table_style=3, resets=1, panel=1; +291 ms visible 0→1, key 0→1, panel 1→0

**en-dark-flicker-legacy**
- mode: legacy (2.14.1's probe and order)
- strip: `flicker-en-dark-flicker-legacy.png`
- open 1: 12 frames at about 36 fps, mean luminance 32–32; 0 swings, 0 reversals: **steady**
  - swings: none
  - states: -241 ms start: active=1, visible=0, key=0, first_responder=, highlight=, table_style=, resets=0, panel=1; +33 ms active 1→0, panel 1→0; +1068 ms active 0→1, visible 0→1, key 0→1, first_responder →SwiftUIOutlineListView, highlight →-1, table_style →3, resets 0→1
- open 2: 37 frames at about 33 fps, mean luminance 32–32; 0 swings, 0 reversals: **steady**
  - swings: none
  - states: -213 ms start: active=1, visible=0, key=0, first_responder=SwiftUIOutlineListView, highlight=-1, table_style=3, resets=1, panel=1; +262 ms visible 0→1, key 0→1, panel 1→0

**en-light-flicker**
- mode: WO-36
- strip: `flicker-en-light-flicker.png`
- open 1: 21 frames at about 27 fps, mean luminance 232–232; 0 swings, 0 reversals: **steady**
  - swings: none
  - states: -232 ms start: active=1, visible=0, key=0, first_responder=, highlight=, table_style=, resets=0, panel=1; +36 ms active 1→0, panel 1→0; +689 ms active 0→1, visible 0→1, key 0→1, first_responder →SwiftUIOutlineListView, highlight →-1, table_style →3, resets 0→1
- open 2: 35 frames at about 27 fps, mean luminance 232–232; 0 swings, 0 reversals: **steady**
  - swings: none
  - states: -223 ms start: active=1, visible=0, key=0, first_responder=SwiftUIOutlineListView, highlight=-1, table_style=3, resets=1, panel=1; +167 ms visible 0→1, key 0→1, panel 1→0

