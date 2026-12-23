# 4.0.0 in pictures (round 32, batch P: WO-216, WO-217, WO-218)

*Mock-ups for the owner to say yes or no to, before anyone builds them. Nothing of the app's code changes here. HTML and CSS from the
real tokens (`mock.css`), 1180 × 760 at 2×. `node build.js` writes the HTML and the pictures; the contrast of all text (at least
4.5:1), cut text and text past its card are checked as it runs. Drawn on Linux with Inter and Noto Sans SC; a Mac shows SF Pro and PingFang SC.*

| | |
|---|---|
| Modes, a mode of your own | [light](01-modes.png) · [dark](01-modes-dark.png) |
| Modes, Ask | [light](02-ask.png) |
| Home | [light](03-home.png) · [dark](03-home-dark.png) |
| Settings, on AI providers | [light](04-settings.png) |
| Words, and You | [light](05-words.png) |

## The idea in five lines

1. **Your text first, its settings second.** Every page opens on what it does to your words; the switches come after.
2. **Said on the left, written on the right.** The warm side is your voice, the clear side is the text. Amber marks only what's said,
   crimson only what's written. The sidebar's coloured tiles go, so nothing competes with the two; green stays for "on".
3. **Modes is one view, like History:** list left, mode right, Try it in the stage. No page to go back from.
4. **Six places instead of nine:** Home, History, Modes, Words, Apps, Settings.
5. **Cards stand by light, not by an outline,** on one grid: 32 at the sides, 20 inside a card, 16 to 24 between cards.

## Where everything goes

Nothing is dropped. A row in *italics* moves to another page. A place marked † isn't in a picture.

### Sidebar and Home

| Now | 4.0 |
|---|---|
| App tile and name, version | The foot: tile, status ("就绪 · Fn"), version |
| Search | Same place, with ⌘K shown |
| Status chip (Ready, Needs setup) | The foot. When something's missing it turns to the warning dot and leads there † |
| Links to GitHub, release notes, feedback | *Settings › General › About & diagnostics* † |
| Warning dot on AI providers | On Settings, and on its tab † |
| Home: Hold Fn and speak, Time saved, 30 days, Open Scratchpad | The stage, unchanged but for the crimson rule under the figure (crimson now means "written") |
| Home: words, speed, dictations, spend with its period | Four rows under Activity, in one card |
| Home: Activity, streaks | Same card, 16 weeks. "Less … More" goes into its tooltip † |
| Home: Recent | Higher up, two lines of text each, the newest at the caret; a mode's name where one ran |
| Home: tiles for Dictate, Ask, Edit selection, Translate, own modes | The strip at the foot, with their keys; a click opens the mode. More than six scroll sideways † |
| Home: Edit selection's and Translate's switches | In Modes, at the mode's name |
| Home: tile Live preview | *Settings › Recording & text* (and the menu-bar panel, as now) |
| Home: tile Learn my style | *Words › You* |
| Home: first run (checklist, Try it here, three tips), teach a mode, prices missing, permissions | Same place, in the stage or right under it † |

### History, Apps

| Now | 4.0 |
|---|---|
| History: search, filters, list, details, changes, export, transcribe files, keep recordings | Same place. The raw transcript and the text take the stage's two sides † |
| Apps: profiles, add app or website, recommended settings | Same place; list and detail as in Modes would suit it later (question 5) † |

### Keys & modes → Modes

| Now | 4.0 |
|---|---|
| Dictation shortcut: start dictating, common keys, emoji-picker hint, hold / tap / Esc | Modes › **Keys** (the list's last entry) † |
| Finish and send: send key, press Return after inserting | Modes › Keys † |
| More shortcuts: paste last, open Scratchpad, undo, redo as a mode or a strength, translate last | Modes › Keys † |
| Modes: the rows with key and state | The list. A mode that's off says 关 |
| Order (Move up, Move down) | Dragging, and the … menu † |
| New mode: blank or from an example | 新建模式 in the list, the same chooser † |
| What it does: the sample | The stage |
| Try it here, Use as example, Copy, model · time · cost, "Changed since" | In the stage: the result takes the sample's place |
| What clean-up changed (Dictate) | In Dictate's stage, struck on the left and underlined on the right † |
| Dictate: clean-up strength | Where an own mode has its instruction † |
| Edit selection: the selected text | In its stage, over what's said † |
| Translate: into which language | At the top of How it runs † |
| Own mode: name | The title; a click renames it |
| Own mode: on, Duplicate, Delete | The switch and the … beside the name |
| Own mode: instruction | Under the stage, as tall as its text |
| Own mode: examples; About me › | At the end of the instruction's line |
| Own mode: key, while you speak, runs in, context, model | How it runs, two columns |
| Ask, Edit selection, Translate, Dictate: key, switch key, model | How it runs |
| Dictate: your preferences and style › | How it runs, leads to Words › You † |

### Words and Style → Words

| Now | 4.0 |
|---|---|
| Vocabulary: add or find, All / Learned / Replacements, stars, remove, add back | Words, left. ✕ and Add back show as you point at a row |
| Import, Export; how many words | The vocabulary's title line; the count is in the filter |
| Learn from my corrections; use text around the cursor | One line under the list |
| Snippets: add, search, edit, remove, variables | Words, left, under it |
| Style: About me (name, sign-off, what you do) | Words › **You** |
| Style: Learn my writing style, the note, Learn now, Clear | Words › You |
| Style: clean-up preferences and their suggestions | Words › You |
| Style: clean-up strength (a link) | *Modes › Dictate*, its one home |

### Recording & text, AI providers, General → Settings

| Now | 4.0 |
|---|---|
| Recording & text: permissions, inserting text, microphone, while recording | Tab 录音与文字, the same rows in the same two columns † |
| AI providers: the two models, Change | The stage, in the order your voice takes |
| Where it runs, spoken language, strength ›, backup, offline, host, price, speech model download | Two columns under it, one for each step; what's rarely touched in More options, as now |
| Providers: list, key, test, address, remove; on-device; more providers | Providers, left. 添加服务商 is the list's last row instead of a button and a row |
| A key is missing (banner) | Over the stage † |
| Spending: this month, limit, prices | Spending, right |
| General: language, open at login, show Home, typing speed | Tab 通用 † |
| General: settings file, sync folder, updates, links, diagnostics | Tab 通用 †, with the three links of the old sidebar foot |

Old links (`opentypeless://settings?p=…`) and search results lead to the new places, held by a test for every row (WO-217).

## On Windows

- Its own frame: caption buttons at the top right and no traffic lights; the app's mark and name stand in the title bar as now, so the
  foot keeps only status and version. Back isn't needed any more.
- Segoe UI Variable and Microsoft YaHei UI; sizes in px are the same. Fluent icons in place of the drawn ones.
- Navigation items stay 36 tall with the accent bar at the chosen one; the list in Modes is a `ListView` with the same bar.
- Keys by their names there: 右 Alt, 右 Alt + Shift, 右 Alt + 1; 设备端 is 本机. Return is Enter.
- Cards keep a hairline: Windows draws the soft shadow too faint on some screens. The wash is Home's, as now.

## New values

`text.stage` 17 / 29 (what you get); a lighter card edge (`--lift`) for the outline; sidebar 208 wide in Chinese. German's longest
name decides the real width (`SidebarMetrics`). At the narrow width the stage stacks (said over written) and the list folds, as History's does.

## Open questions for the owner

1. **The sidebar without colour tiles:** calmer, and amber and crimson mean something. Or do you want the tiles back?
2. **Home:** is it right that the mode tiles become one strip, and Live preview and Learn my style leave it?
3. **"You" under Words,** or should it be a tab of Settings, or its own seventh entry?
4. **Ask's "最近问过"** shows questions from History on the page. Useful, or would you rather not see them there? Before the first question it
   would show three examples of what to ask.
5. **Apps** as list and detail too, in the same release or later?
6. **An icon for each own mode:** from the starter it was made of. Should you be able to choose it?
7. **Try it by voice:** the stage says "或按住 Fn 说". Today Try it takes typed text, and only for Dictate and your own modes. All five kinds
   get it with WO-216; is speaking into it worth building in 4.0 too?

Icons: Lucide (ISC licence), standing in for SF Symbols and Fluent. Provider marks: the app's own.
