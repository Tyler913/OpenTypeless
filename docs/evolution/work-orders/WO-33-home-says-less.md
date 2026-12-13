# WO-33: Home that says less and fills its space

*Judge, 2026-12-13. Round 8 (2.14.1), phase A, in parallel with WO-32. One Worker, both platforms in step. The owner's
screenshot of 2.14.0 Home on his Mac (real data, Dark): `/mnt/project-files/.task-notes/cmsg_01HTa4yu6HrEcKmj8XWNZ6nfFP7unXXJmx6HWP8Wf32baD/tyler-home-2.14.0-mac.png`.
CI pictures: `/home/claude/shots/pr-89/*/*/{settings,wide,narrow}-en-home.png`.*

## The owner's words (Dec 13)

- "Isn't there still too much text on Home? 'speaking and waiting counted · vs. typing at 60 wpm': what is that sentence
  doing there? I don't get it."
- "The Spend card leaves a lot of empty space under it; the space isn't used."
- "Honestly the page isn't good-looking enough." The push is visual quality.

## What "done" looks like

1. **The hero says one thing.** "Time saved" and the big figure; no caption lines under it. The rule (typing at {wpm}
   wpm minus speaking and waiting) lives only in the "?" help popover. Remove the caption keys that become unused.
2. **Captions earn their place.** Under each stat keep at most one short line that adds information ("2,619 today",
   "28-day streak"); "2.6× your typing speed" may stay only if it fits on one line in German at the smallest window;
   otherwise move it to the stat's tooltip. Consider the "Tap once for hands-free · Esc to cancel" hint: keep it (it
   teaches the key) but make it quieter, or move it into the keycap's tooltip if the header reads cleaner.
3. **No dead space in Spend.** The Spend card must not have a hole. Options (pick the best-looking, same on both):
   - make Spend a list of three evenly spaced rows (Today, This month, All time) with the month emphasised, and the
     speech / clean-up split as a thin two-colour proportion bar under the month with a one-line legend; or
   - shrink Activity and Spend to their natural height and let Spend's height match Activity's by content, not by
     stretching.
   The monthly limit bar (when a limit is set) stays.
4. **Overall polish.** Use WO-32's card look where Home uses cards (radius 12, hairline edge) — coordinate by reading
   `claude/wo-32` if it has landed; otherwise match the brief in `WO-32-one-look-general-shortcut.md` items 3–5 with
   Home's own code (don't edit DesignSystem). The 30-day bars, the heatmap, Recent and every figure and action stay.
5. Both platforms the same; 4-pt grid (Home is spacing-strict); no new colours outside tokens; HUD untouched.

## Files owned

`HomePage.swift`, `Pages/HomePage.cs`, `i18n/strings.json` (Home keys), `DESIGN.md` Home bullet. Not yours:
`DesignSystem.*`, `SettingsWindow.swift`, any other page.

## Report

`docs/evolution/reports/WO-33-report.md`: before/after text count on Home, how Spend fills its card, and the list
showing every figure and action is still there on both platforms.
