### Native UI rendering smoke test

English + Chinese + German + French × light + dark, and en-light-used (English, light, with the sample data the dark ones have); 9 scenarios, 36–43 images each: every Settings page at the default size and at the minimum (`narrow-*`), Home and History wide too (`wide-*`), each captured after resizing one window; in English and German the long pages scrolled to their end too (`bottom-*`), each checked to differ from its first screen; finding a setting, the search with its results (`search-*`) and General landed on a row far down (`landed-*`, checked to differ from its first screen); in German and French the Shortcut page's links at the minimum size, the disclosure's header at the top (`links-*`), checked the same way against the page's `narrow-*` picture. This does not test clicks or compare visual baselines. A contact sheet per scenario (`contact-<scenario>.png`) is at the root of the snapshots artifact.

All 358 images decoded and contained visible content.


#### Live (best effort)

en-light-live, en-dark-live: captured by the window server, 25 images each: real Liquid Glass, and every titled window (Settings, onboarding, the Scratchpad) as the key window of the active app. The app waits for that before each capture, and every Settings picture must have a red close button. The HUD is borderless and never key; `popover-live.png` is the real panel under a status item. A window that isn't key fails the run; anything else here is reported, not required.

All 50 images decoded and contained visible content, every titled window key.
