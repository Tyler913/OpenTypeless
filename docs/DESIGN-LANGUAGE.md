# Design language

One language, built twice. SwiftUI and WinUI 3 are the engines; what's drawn with them is the app's own, and the same on both. A screen of the Mac app and the same screen of the Windows app differ only where the system itself does.

## Why one language, and why our own

Up to 4.11 the app mixed two looks. On Windows a WinUI sidebar, title bar and Mica stood round cards and controls of our own; on macOS a system sidebar and search field did. Each part was fine and together they read as stitched: two greys that didn't match, two kinds of search field, three shapes of control at the end of a row.

There were two honest ways out: be fully native on each, or be fully ourselves.

- **Fully native** means two designs to keep, and giving up what people know the app by: the ink, the amber voice, the crimson caret, the stages, the cards.
- **Fully ours** means one design, drawn and checked once. Raycast and 1Password 8 went this way. What it puts at risk is behaviour people expect of their system: focus, keys, menus, text fields. So the behaviour stays the system's.

The rule that follows: **every control you can see is ours, every behaviour you can't is the system's.** Window buttons, menus, dialogs, text input, scrolling, focus order and accessibility are the system's. A system control never stands beside one of ours with its own look.

## Rules

1. **Same tokens, same anatomy.** Colours, sizes and radii are tokens with one value on both platforms (`DesignSystem.swift`, `UI/DesignSystem.cs`); `scripts/ci/test_design_tokens.py` fails if they part. A change to a part's look is made on both or not made.
2. **Ink is state.** On, selected, chosen and the one main action are ink (`sheet.accent`), never a system accent and never a colour of their own. Amber means the voice, crimson the caret, and the warning dot something that needs setting up. Nothing else has a colour, but for what clean-up changed in a dictation (History): dropped words are crimson and struck, written ones stand on amber. That is what the app does, so it may be the loudest thing on its page.
3. **No lines between rows.** Space separates rows, a card separates groups, and a step of grey separates the sidebar from the page. A line is left for three things: the edge of a pane (list and detail), an edge that content scrolls under, and a connector (the flow on AI providers, a stage), which is only drawn where it joins two things.
4. **One geometry.** Controls are 28 tall with 8 pt corners; cards have 12 pt corners; a row of the sidebar, a search field and the sidebar's foot are 32 tall. Whatever stands at the end of a row (a pop-up, a button, a number with arrows) is the same filled body. Only a field for free text has an edge.
5. **One search field.** The sidebar's, History's, a list's and the Scratchpad's are the same: magnifier at the left, a tint of the ground, no edge until it has the keyboard (`SearchField` / `Sheet.SearchField`).
6. **Columns run through.** In the sidebar, the magnifier, the places' icons and the foot's dot share one column, and the words another, 36 in. The search field and a place's fill share both edges. In the page, titles, labels and cards share the left edge, controls the right.
7. **Centred to the eye.** A control's words are centred by their ink, not by their line box. Segoe UI and Microsoft YaHei hang low in theirs, so Windows lifts them (`Sheet.TextLift`); SF doesn't.
8. **Silence when all is well.** The sidebar's foot says something only while the app records, works or needs setting up. "Ready", the shortcut and the version are not news there: the shortcut is on Home and the version on Settings › General.
9. **Two things to press look alike.** Two actions in one row are two buttons of one style, not a button and a link.
10. **One icon, one meaning,** and the same meaning on both platforms (Settings is a gear on both).
11. **The app's mark is the icon, or its glyph.** In colour it is the icon's own drawing, beside the app's name and nowhere else (`AppMark`). In one colour it is the bars and the text cursor, and what stands round them says the state: the key at rest, a disc while recording, a ring while it works ([brand/README.md](brand/README.md)).
12. **One layout, not two.** What a page opens on keeps its shape at every window size: what's beside something in it stays beside it, and the part that can show more (weeks, lines, text) takes or gives the room. A part that goes out of sight in a narrow window, or a line that then joins nothing, is a layout for wide windows only. (Sections, each a whole of its own, may still go from two columns to one.) And what takes the best place on a page has to be read, not only looked at.
13. **A measure serves the look.** The checks in `scripts/ci` (contrast, sizes) catch what is hard to read. When one fails, draw both versions and look: if what passes looks as good, take it; if it makes the app uglier, change the limit, and write why beside it.

## Where the two differ

- **Liquid Glass (macOS).** For what floats over content: the capsule, an answer's card, History's Undo. Never for a card, a row or a control in the page. Apple keeps it for the layer over the content too. The Scratchpad's sidebar and toolbar are the system's glass.
- **The title strip (Windows).** 32 tall, ours, with the app's mark and name and the system's own window buttons. macOS has its traffic lights in the sidebar's top.
- **Numbers in a few places:** the lift in rule 7, and the sidebar selection's inset (8 on Windows, macOS's own 10).
- **Words:** "On this Mac" and "On this PC", ⌘K and Ctrl+K.

## Adding something

Use what there is: `CardSection` with `CardRow`s for settings, `PartHeading` for what's read, `BoundedList` for what grows, `ListDetail` for a list and what's chosen in it. If a screen seems to need a new control, look first for the row it could be. A new token goes in both files and in the test's list. Look at the pictures of both platforms, in both themes, and on Windows also at 125 %, where a half pixel shows, before it's done.
