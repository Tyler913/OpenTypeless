### Native UI rendering smoke test

English + Chinese + German + French × light + dark, and en-light-used (English, light, with the sample data the dark ones have); 9 scenarios, 40 images each (a few more in German and French): every Settings page at the default size and at the minimum (`narrow-*`), Home and History wide too (`wide-*`), each captured after resizing one window; in English and German the long pages scrolled to their end too (`bottom-*`), each checked to differ from its first screen; in German and French the Shortcut page's links at the minimum size, the disclosure's header at the top (`links-*`), checked the same way against the page's `narrow-*` picture. This does not test clicks or compare visual baselines. A contact sheet per scenario (`contact-<scenario>.png`) is at the root of the snapshots artifact.

All 340 images decoded and contained visible content.
