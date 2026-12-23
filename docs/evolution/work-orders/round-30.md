# Round 30 work orders (WO-205 onward)

*From judge 21's proposal (`../reviews/round-21-judge.md`, section 7), on top of round 29. The second of two rounds that go out
as 3.24.0 with one CI run. Every order lands on macOS and Windows together.*

**The constraints, for every order:**
- API keys are secrets: never log them, and use obviously fake keys in snapshots;
- Don't touch AudioRecorder*;
- Prompts.swift and Prompts.cs stay byte-identical;
- hud-* pictures stay pixel-identical unless an order says otherwise;
- No feature is removed;
- Never sync or show API keys;
- A custom mode's instruction is sent as data, and is never logged beyond what history stores;
- mode context (selected text/clipboard) is read only when the mode turns it on, sent as data, never logged.
- WO-102 (the Ask eval) stays parked.
- Never disable or skip tests.

*The usual rules apply too: new strings in all seven languages (`python3 i18n/check.py`); `dotnet test
windows/tests/TypelessCore.Tests` and the `scripts/ci` unittests; Swift compiles first on CI and Windows' app is type-checked on
Linux; logic is decided in `TypelessCore` with shared cases in `testdata/`; each batch writes
`docs/evolution/reports/round-30{a,b,c,d}.md` and updates its own paragraphs of `docs/DESIGN.md`.*

| Batch | Orders | One line |
|---|---|---|
| **A** | WO-205, WO-206 | A mode's answer is looked at before it goes in, and quality has a number |
| **B** | WO-207 | Another mode while you speak |
| **C** | WO-208 | What you wait for has a budget |
| **D** | WO-210, WO-212 | Empty places say what comes, and round 29 read again before its first build |

**Files by batch:**
- **A:** new `ModeAnswerCheck.*`, `CustomModes.*`, `testdata/quality/`, its tests on both sides, `SessionController.*` only where
  a mode's answer is finished, one line of text in the HUD's existing notice.
- **B:** `HUD.swift` / `HudWindow.cs`, `Hotkey*`, `SessionController.*` only where a dictation's mode is decided.
- **C:** `scripts/ci/run_dictation.py`, `fake_provider.py`, new measuring code in both apps' snapshot or command-line runs,
  `macos/PerfBench`, `PerformanceTests.*`, the workflows, `BoundedList` where it fails a budget.
- **D:** `Onboarding.swift` / `OnboardingWindow.cs`, both `HomePage`s, `README*`; small fixes anywhere in round 29's files.
- **Shared, with a rule:** `i18n/strings.json` by key, never reordered; both `UISnapshots` and the picture lists, each batch its
  own pictures, with the new counts in the report.

## Batch A

### WO-205: A mode's answer is looked at before it goes in

Dictation has guards on what clean-up gives back. A mode's answer goes into your text unchecked.

- **Certain wrappers come off:** one code fence, or one pair of quotation marks, round the whole answer, and our own tags. Not
  when the instruction asks for such a thing (code, Markdown, a quotation, JSON), and not when the speaker's text had it.
- **A likely fault goes in with a quiet note** in the notice that's there already: "Check: a number is missing". Faults: a number
  or a starred word that was said and is gone, a placeholder such as "[Name]", a refusal, an opening such as "Here's the
  email:". **No word is changed**, nothing is held back, nothing is asked again.
- A summary, a list of points or a translation may drop or rewrite a number: decide from the instruction and the length when to
  stay silent. **A wrong alarm is worse than a missed one.** Numbers count as the same in words and digits, in all of the
  grouping forms, dates and times included.
- Applies to modes of one's own, in dictation and in Try it (where the note stands under the result). Not to clean-up.
- History says it too where a mode's entry says how it went. The log has the kind of fault, never the text.
- **At least 60 shared cases** in en, zh, de and fr, at least half of them right answers that must pass untouched.

### WO-206: Quality has a number that needs no key

- `testdata/quality/`: made-up recordings of what the speech model and the clean-up model answer (raw parts, the streamed
  clean-up, a mode's answer), good and bad, in the seven interface languages at least two each and more for en and zh, with what
  should reach the text. They run through **our own steps** (joining, guards, words and stars, snippets, spacing, WO-205).
- A score a language and one in all: how many come out exactly right, and the distance of the rest. Both cores run the same
  files and must agree. The table is in CI's summary. A committed baseline that may not fall, with one command to renew it.
- Look at what it finds: a case that comes out wrong because of our steps is a bug. Fix it if it's safe and say so; otherwise
  leave the case in, counted as wrong, and list it.
- WO-102 can later put a live model's answers into the same format. Say in the report how.

## Batch B

### WO-207: Another mode while you speak

- While a dictation runs, **1 to 6** pick one of your modes and **0** goes back to plain dictation, if they're pressed with the
  dictation's modifiers held or, in hands-free, with the same modifiers. Decide how by reading how both platforms take keys
  (macOS' event tap, Windows' hook): the digit must not reach the app in front, and nothing may be swallowed while no dictation
  runs. If the dictation key is no modifier, say what's done instead. A mode that's off isn't offered.
- What was said already counts: the whole dictation is finished in the mode that stands at the release. A speculative request of
  the old mode is dropped, the mode's context is read as that mode asks for, and only then.
- **The capsule names the mode** when it isn't Dictate, quietly, in the room it has; the change is said to a screen reader.
- The capsule's look in every state there is stays as it is (`hud-*` pixel-identical); a new picture `hud-mode` in both themes.
- It's told once where people look for it: the hold card in the panel or a mode's "How it runs" ("While you speak: ⌥ 2"), not a
  new setting. If it can clash with something, there's a switch beside it.
- Core cases: which mode ends up used for sequences of keys, a mode deleted meanwhile, Esc, and hands-free.

## Batch C

### WO-208: What you wait for has a budget

- **From release to the request sent:** p95 at most 30 ms. **From the last token to the text handed to the paste:** p95 at most
  50 ms. Both over 30 runs against the fake provider, through the packaged app's own pipeline (`run_dictation.py` has the way in;
  the recording can be short, so that 30 runs take under two minutes).
- **In the live app** (`--measure-ui`, both platforms, beside the snapshot run): Settings opens in 300 ms, Words with 1,000 words
  in 150 ms, a keystroke in its find field in 16 ms, History with 5,000 entries in 300 ms. Real windows, real layout, median and
  p95 of 10 after one to warm up.
- The first CI run **reports only**: a table in the job's summary and a file in the artifacts. The fence (25 % over the measured
  value) is prepared, tested in `test_checks`, and off until the numbers are there: a file of budgets with `null` in it.
- What the code shows to be slow already (work on the main thread between release and request, a page that builds all its rows)
  is fixed now, with what was changed and why. Don't guess: say what was measured here (the cores run on Linux) and what waits
  for CI.
- The whole addition to CI is at most three minutes a platform.

## Batch D

### WO-210: Empty places say what comes

- **Onboarding's third step without a key** shows what the page will do (its result as an example, clearly one) in place of an
  empty field, and one way to add the key.
- **Home** offers "Teach a mode" once, after the tenth dictation, if there's no mode of one's own: one quiet row with ✕, gone for
  good after either. Never on top of another notice.
- Home, History and Words when they're empty: one line that says what will stand there and, where there is one, the key to press.
  Read today's first; change only what's empty or says nothing.
- Pictures: `onboarding-*-3`, `default-*-home`, and the empty ones there are.

### WO-212: Round 29 read again before its first build

- Read all of round 29's Swift (`git diff 9d311fc0..HEAD -- macos/`) as the compiler would: types, optionals, missing imports,
  access levels, `Sendable` and main-actor rules under Swift 6, `ViewBuilder` limits, APIs newer than the deployment target,
  exhaustive switches, argument order. Fix what's wrong. Then as a reviewer: sync of modes with a deletion on one side, the
  star's focus, Duplicate at the limit, the sample on all five pages, the examples' rule.
- Then the Windows side for what a type-check can't see: handlers that hold a closed page, updates while a list is rebuilt.
- `README` (all languages there are) says that modes sync, in the line that names what does.
