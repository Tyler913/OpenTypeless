# Round 33 work orders: 4.0.0 (WO-216, WO-217, WO-218)

*The pictures are the order: `../research/4.0/` (seven PNGs, their HTML and CSS, and a README whose table says where every place of
today's app goes). The owner has been asked; until they say yes, this stays on a branch and isn't merged. It goes out as 4.0.0.*

**The constraints and the usual rules are round 31's, word for word.** On top of them:
- **Nothing is lost.** Every row of the README's table is there at the end, found by search, by its old link and by its old name.
- **The same app on both platforms,** each in its own frame: macOS as drawn; Windows with `NavigationView`, caption buttons, Segoe UI,
  its own icons.
- What isn't drawn (†) follows from what is: the same stage, the same two columns, the same cards. When in doubt, less.
- The panel, the capsule, the Ask card, the Scratchpad and onboarding keep their structure; they take only tokens that change.
- **Decided here, for the README's open questions** (the owner can turn each round later): 1 the sidebar without colour tiles; 2 the
  strip on Home; 3 You under Words; 4 "Asked lately" is on Ask's page (at most four, from History, none when History is off; before the
  first question three examples of what to ask); 5 Apps stays as it is but for the look; 6 a mode's icon comes from its starter, no
  choosing; 7 Try it takes typed text for all five kinds, no speaking into it, so the hint says only "改几个字再试" / "Change a few words".
- Sizes: the window's minimum stays. At `narrow-*` the stage stacks and the Modes list folds as History's does.
- Performance: Modes builds one mode's pane at a time; switching modes takes under 100 ms; the budgets of `measure-budgets.json` hold.

## Step 1: the ground (one worker, both platforms)

### WO-217a: Six places

- `SettingsPages`: `home, history, modes, words, apps, settings`, and inside them the tabs and panes a link can name: `settings/general`,
  `settings/recording`, `settings/ai`, `words/you`, `modes/<dictate|ask|edit|translate|keys|a mode's ID>`. Every older name maps to its
  place (`keys` to `modes/keys` or `modes`: decide by what the link was for; `style` to `words/you`; `recording`, `ai`, `general`),
  in links, notifications, search, `SetupIssue` and ⌘1…⌘9 (now six). Shared cases for every row of the README's table.
- `SettingsIndex` on both sides says the new places; the results' second line too ("设置 › AI 服务商").
- The sidebar: six items, the search on top with its shortcut shown, the foot with status and version (the warning dot when
  something's missing, which leads to it). The three links go to General › About.
- **Settings** is a page with three tabs, holding today's three pages as they are for now. **Words** holds today's Words, and Style as
  its second half **You**. **Modes** may still be today's Keys & modes page at the end of this step.
- Snapshot scenarios and the checks' picture lists carry the new names (`default-*-modes`, `default-*-settings-ai`, …).

### WO-218a: The tokens and the shared parts

- Cards without an outline, standing by light (Windows keeps a hairline); the grid (32, 20, 16 to 24); `text.stage`; one motion of 180 ms
  when a mode, a tab or an entry is chosen, none with reduced motion. Contrast at least 4.5:1 for text in both themes.
- **The stage** as a shared component on both sides (`Stage`): warm on the left, clear on the right, amber bars and "said", crimson caret
  and "written", a foot for a button, a hint, a result's line and actions; stacked at the narrow width; `ModeSampleView` becomes it.
- **List and detail** as a shared frame, taken from History's (widths, folding, keyboard, screen reader).
- **How it runs** as a shared two-column card of rows, with the hairlines as drawn.
- `docs/DESIGN.md` describes them, and the paragraphs of what's gone are gone.

## Step 2: the pages (four workers, each one platform and its pages)

| Batch | Platform | Pages |
|---|---|---|
| **M1** | macOS | WO-216: Modes with all five kinds, Keys, New mode, dragging the order |
| **M2** | macOS | WO-218: Home, Words with You, Settings' three tabs, History's and Apps' look |
| **W1** | Windows | as M1 |
| **W2** | Windows | as M2 |

M1 and W1 agree through `TypelessCore`: a mode's icon, the order by dragging, what Try it does for Ask, Edit selection (it needs a
selected text of its own, a second small field over what's said) and Translate, "Asked lately". M1 writes both cores for these and says in
its report what W1 finds there; W1 starts from the ground and takes M1's names as listed here:
`ModeIcon`, `ModeList.moved(id, to:)` / `Moved`, `AskedLately`, `TrySample.selection` / `Selection`.

**Accepted when:** each page beside its picture at 1180 × 760 looks like it, in both themes; in en, de, fr and zh nothing is cut or broken; the
right side of Modes fills at least 70 % of the height for Ask; every row of the README's table is ticked in the reports.
