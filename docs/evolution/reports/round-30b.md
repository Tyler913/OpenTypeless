# Round 30, batch B: another mode while you speak

Order WO-207 of round 30, on `claude/round-30b`. No version bump.

Swift isn't built on this machine: the macOS code and its tests are reviewed by hand only, and CI is their first compile.
The Windows app is type-checked, not run. No picture of either app has been seen, and no key was pressed on a real
keyboard: the key handling is covered by the shared cases for its rule, not for the hook or the event tap around it.

## WO-207

- While a dictation runs, 1 to 6 with the dictation's keys pick the mode in that place of the list, and 0 plain dictation.
- What was said already counts: the whole dictation is finished in the mode that stands at release. The old mode's request
  started ahead of time is dropped; the new one's context is read then, and only if the mode takes one.
- The capsule's badge names the mode, and VoiceOver or Narrator says "Mode: Email reply" (0: "Mode: Dictate").
- It's told in a mode's **How it runs**: "While you speak", the keys, and beside them the switch, on by default. The switch is
  for every mode at once.

| Acceptance | Result |
|---|---|
| Nothing kept from the app while no dictation runs | 55 key cases, and a test over every modifier combination: pass on Windows, written for macOS |
| Which mode ends up used: key sequences, a mode deleted or switched off meanwhile, Esc, hands-free | 39 sequences: pass on Windows, written for macOS |
| Digits pick by place; a mode that's off isn't offered | 9 cases: pass on Windows, written for macOS |
| `hud-*` as they were | the capsule's drawing code isn't touched; to be confirmed by CI's pictures |
| New picture `hud-mode`, both apps | added; not seen yet |

How the keys work, by dictation key:

| Dictation key | Held | Hands-free |
|---|---|---|
| Fn | Fn + 2 | hold Fn again + 2 |
| Right ⌘, right ⌥, Right Alt, Right Ctrl… | the same key + 2, from 0.4 s after it went down | hold it again + 2 |
| ⌥Space, Ctrl + Shift + D… | the keys held + 2 | ⌥2, Ctrl + Shift + 2 |
| F5, ⇧F5 | F5 held + 2 | hold F5 again + 2 |

Differs from the order, or adds to it:

- **The first 0.4 s stay a key combination** when the dictation key is a modifier other than Fn. Windows' default is Right
  Alt, which is AltGr: AltGr + 0 is "@" on a French keyboard. Without it, typing "@" would lose the character.
  After 0.4 s the digit is the dictation's, so with such a layout "@" can't be typed while the key is held.
- **Hands-free now stops on letting go of the key, not on pressing it**, when the dictation key isn't a combination and at
  least one mode can be picked. Otherwise the press would end the recording before the digit came. Held for a second without
  a digit, it stops too, before the release: so a digit has to come within that second.
- **A digit without a mode** is kept from the app too while a dictation runs with its keys held, and does nothing.
- **The digit is the mode's place in the list**, so it changes when the list is reordered.
- **Recordings on Ask's or a mode's own key** take no digits.
- On Windows, a hands-free Ctrl + Alt combination ignores AltGr + digit, which reads as the same keys, and a hands-free Alt
  combination the keypad's digits, which with Alt type a character by its code (Alt + 0233).

Fixed on the way: going from an app profile's mode, or from an edit, to a translation left the record marked as the mode's or
the edit's, so History and a retry treated it as one. The context help says that it's also read when you switch.

## Read again as a second pair of eyes

Found and fixed, with cases in the shared file or `HeldKeysTests`:

- **Holding the key long to stop did nothing until it was let go of**, and with its release missed the recording ran on. It now
  stops after a second (`stopHoldLimit`).
- **A digit a moment too late was typed into the app**: pressed with the key that had just ended a hands-free recording still
  down (also ⌥Space, whose press ends it at once). It's kept now, until that key is let go of (`ended`).
- **After a missed release, a digit on its own could be taken**, because the key still counted as down. Each digit now checks
  that the key is really down.
- **Windows: F5 or Alt + Space held, a digit pressed, and the recording could stop by itself** within a minute. Only the last key
  pressed repeats, and the hook's minute check took the first one's silence for a missed release.

Looked at and right as it was: an auto-repeat or a key-up of a digit pressed before the dictation goes through whole; a kept
digit's repeats and key-up are kept too, also when Settings or the hotkey change meanwhile; Esc, lock and sleep leave nothing
waiting; a mode deleted meanwhile falls back to the clean-up.

Left as it is: if the dictation key's release is missed on Windows after a digit was pressed with it in a *held* recording, that
recording ends with the next press's release (or its longest length), not within the minute.

## Pictures

- One more in every scenario: `hud-mode.png`. English off screen 87 → 88, live 51 → 52.
- A mode's page has one more row, so every picture of it changes: `keys-custom-mode-edit-en`,
  `narrow-<language>-keys-mode-editor`, `keys-mode-model-picker-en`, `keys-mode-try-en`.

## For the merge

- `SessionController.*`: `SwitchMode` and the start of a recording changed where the mode is decided. What finishes a mode's
  answer isn't touched.
- `AppDelegate.swift`, `App.xaml.cs`, `Settings.swift`, `AppSettings.cs` and `SettingsTransfer.*` have the setting and its wiring.
- `TranslationsJSON.swift` is generated: run `python3 i18n/check.py` after the merge. One string's English changed (the
  Context row's help); two are new.
- The picture counts in `test_checks.py` add up with other batches' pictures.

## Checks

| Check | Result |
|---|---|
| `python3 i18n/check.py`, twice | 1269 strings, 7 languages, 0 problems |
| `test_design_tokens.py` | 40 tests, OK |
| `dotnet test` (TypelessCore.Tests) | 935 passed, 0 failed, 13 skipped (the performance suites, which skip themselves here) |
| Windows app type-check | 0 errors |
| `scripts/ci` `unittest discover` | 195 tests, OK |
| Swift build and tests | not run here |
