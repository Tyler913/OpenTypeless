# Round 32 work orders (WO-219, WO-221, WO-223; pictures for WO-216 to 218)

*From judge 22 (`../reviews/round-22-judge.md`: its issues 1 and 3 to 7, and its proposal). Batches A and B go out with round 31 as
3.25.0, with one CI run. Batch P draws what 4.0.0 would look like. Constraints and usual rules are round 31's, word for word.*

## Batch A

### WO-219: The check stays silent when in doubt

- **A refusal** counts only if the answer keeps no content word of what was said and the instruction doesn't ask for a polite or
  formal text; "Could you please provide" and its like in the other languages only with "text", "transcript" or the like. Every
  row of the judge's table is a case, and each must pass in silence.
- **A starred name** counts as there when one part of it is ("Hi Mira," for "Mira Lindqvist"; "王总" for "王建国"). A starred word that
  isn't a name of several parts stays as strict as now.
- **Numbers:** Chinese digit by digit, 幺 for 1, grouped figures ("138 0013 8000"), hours as minutes.
- **Quotation marks count as one kind:** marks the speaker said stay on when the model writes another kind.
- **The note names what's missing**, short: "Check: 45 is missing". A click on it opens History on that entry, its comparison
  open. The log still has only the kind; the text named is never logged. A long word is cut in the middle.
- At least 60 more right answers as shared cases, 20 of them in Chinese; all faults found today are still found.

Files: `ModeAnswerCheck.*`, `SpokenNumbers.*`, `HUD.swift` / `HudWindow.cs` (the notice's click), `SessionController.*` where the
note is shown, `HistoryPage.*` where an entry is opened, `TryIt.*`, the cases and tests.

## Batch B

### WO-221: Hands-free ends at the press again

With a mode set up, the recording ends as the key comes up, so every hands-free dictation ends a press later.

- At the press the audio so far is cut and sent ahead, as a pause's is. The release makes it final. A digit throws that away and
  the recording goes on **without a gap and without a sample twice**. Held for a second it stops, as now.
- Look first at what the pipeline does already ahead of time (the speculative tail): if that gives most of it, take that way. The
  report says how long the press costs before and after.
- Session cases; a sample-exact test that nothing is lost or doubled when a digit comes; `DictationBench` measures from the press.

### WO-223: The small list, measured in the picture

- **macOS' field prompts** are as dark as typed text (9.7:1), whatever `prompt:` says: `Sheet.secondary` in the code isn't drawn. Draw
  the prompt as `NoteEditor` does, a text of ours over the empty field, in one shared component, for every field. Keep the prompt
  for VoiceOver. **The check is in the picture:** `check_snapshots.py` gets the prompt's rectangle from `textrects.txt` and fails
  above 6.5:1 or under 4.5:1, in both themes, with a unit test on a made-up picture.
- **macOS, German panel:** "Fn + ⇧ → Englisch" on one line; measure with the tile's real room. A check in the picture's
  `textrects` that it's one line.
- **General's "?"** beside the sync line shows the list of what's shared, on both apps.
- **The sample** cuts in its middle, never its last line, so a sign-off shows. A mode made from a starter keeps that starter's sample
  until there's an example, after the page is opened again too.
- macOS: the "?" beside "Esc Cancel" is 1.4:1. Every "?" at least 3:1.
- Windows: Home's mode tiles have our own switch, the arrow after it, as Keys & modes.
- Windows: "Förmliche E-Mail-Antwort" on one line in the panel and Keys & modes where there's room for it.
- "While you speak" has the "+" between its keys that Edit selection and Translate have.
- Ask's, Edit selection's and Translate's model is called "Model".
- **"To look at on CI"** in a report is an open item until a measured value stands beside it: say so in `docs/DESIGN.md`'s section on
  checks.

Files: `DictationSession.*`, `TranscriptionPipeline.*`, `DictationBench.*`, `SessionController.*` around press and release;
`DesignSystem.*`, `ProvidersPage.*`, `AboutMeCard.*`, `StylePage.*`, `MenuPopover.swift`, `ModeSample*`, `ModeEditor.*`,
`GeneralPage.*`, `HomePage.cs`, `ModePage.*`, `check_snapshots.py`.

## Batch P: what 4.0.0 would look like

HTML pictures from the app's real tokens, for WO-216 (Modes as one view), WO-217 (six entries in the sidebar) and WO-218 (one look).
Nothing of the app's code changes. The owner says yes or no to them before anyone builds it.
