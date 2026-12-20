# WO-58 report: one form of address per language (patch)

Branch `claude/wo-58`. Work order: `work-orders/round-13.md` §WO-58. Only `i18n/strings.json`, `i18n/check.py`, the
regenerated `macos/Sources/TypelessCore/TranslationsJSON.swift` and `scripts/ci/test_checks.py` changed.

## Survey (873 strings)

| Language | Before | Form kept | Changed |
| --- | --- | --- | --- |
| de | du in 57 strings, Sie/Ihr in 17 | **du** (onboarding, Home headline) | 17 → du, plus 2 rewordings |
| es | tú in 53, no usted (pronoun or usted imperatives such as "Pulse", "Elija") | **tú** | none needed |
| fr | vous in 93; the 5 "tu" hits were "ton" (tone) and the quoted example « Adopte un ton plus formel » | **vous** | none |
| pt (pt-BR) | você in 46, no tu/teu | **você** | none |
| ru | вы in 46, no ты | **вы** | none |
| ja | あなた, です/ます + ください throughout | polite | none |
| ko | 습니다 + 세요 throughout, no 해요 endings, no 당신/너 | formal-polite | none |

The order's "≈16 usted" in Spanish didn't hold up: every "su/sus/se/le" in the Spanish strings is third person (a
recording, a provider, a model), and the imperatives are all tú forms (Pulsa, Elige, Abre, Inténtalo).

## German changes

All 17 Sie strings now use du, worded as the existing du strings are ("Versuche es …", "Öffne …", "Lass los, …"):

- Vocabulary import: "… bereits in deinem Vokabular" (4 strings); "Speichere sie als UTF-8 … und importiere sie erneut."
- Storage folder errors: "Versuche es mit einem anderen Ordner." (2), "Öffne OpenTypeless normal und versuche es erneut.",
  "Wähle einen Ordner auf diesem PC."
- Home / setup: "Lass los, und sauberer Text erscheint an deinem Cursor." (Home's card no longer mixes "Halte Fn und
  sprich" with "an Ihrem Cursor"), "Wohin dein Audio und Text gehen, mit deinen eigenen API-Schlüsseln", "Deine
  Anbieter", "Eigene Bereinigung und Formatierung für die Apps, in die du diktierst".
- "Während du sprichst", "Aus dem, was du sendest", "Zeigt die Wörter in der Kapsel, während du sprichst".
- Clean-up strength help: "der Rest, wie du es gesagt hast … mit deinem Sinn".

Also reworded the two "Can't read this file" errors: "…gelesen werden: Sie ist beschädigt …" (Sie = it, capitalised after
the colon) read like the formal pronoun; now "Diese Datei kann nicht gelesen werden, weil sie beschädigt ist oder ein
nicht unterstütztes Format hat ({0})". Left as is: sentence-initial "Sie wirken …" (they) and "Sie braucht …" (it).

## The lint

`i18n/check.py` gains `ADDRESS` (per language: the form used, the other form, and a regex of the other form's
pronouns) and `address_problems(table)`, called from `main()`; any hit is a problem, so `check.py` exits 1.

- de: Sie/Ihnen/Ihr/Ihre/… (case-sensitive), only inside a sentence: at the start of the string or after `. ! ? :`
  it may be she/they/it and is skipped. es: usted/ustedes. fr: tu/toi/te/tes/t'. pt: tu/ti/contigo/teu/tua/…
  ru: ты/тебя/тебе/твой/…
- Ambiguous words are deliberately absent: French "ton/ta" (tone), Portuguese "te" (goes with você in Brazil),
  Spanish "su" (his/its).
- Quoted text („…“, “…”, «…», "…", 「…」 …) is stripped first, so examples of what to say pass.
- `ADDRESS_ALLOWED` (empty) lets a key opt out on purpose.
- Limits: a formal pronoun at the very start of a German string ("Ihre Anbieter") and pronoun-less Spanish usted
  imperatives ("Pulse") aren't caught. Run on the old strings.json, the lint reports 15 of the 17 German strings.

The stricter "fixed form per language" rule (rather than "fails when both forms appear") was chosen so a language
can't drift to the other form wholesale either.

## Tests

- `scripts/ci/test_checks.py` `FormOfAddressChecks`: each language's other form is reported (incl. the order's
  "Halte Fn und sprich. Wählen Sie …" mix), usual forms / quoted examples / "Sie wirken" / French "ton" pass, the
  allow-list works, and the committed strings.json is clean.
- `python3 i18n/check.py`: 873 strings, 7 languages, 0 problems.
- `(cd scripts/ci && python3 -m unittest discover -p 'test_*.py')`: 113 tests OK.
- `dotnet test windows/tests/TypelessCore.Tests --nologo`: 620 passed, 7 skipped, 0 failed.

## Expected effect

German reads as one voice everywhere (Home, setup, History import, storage errors); the lint keeps it that way for all
five languages that have a T–V distinction. Localised looks +0.25 as estimated (de only; es was already consistent).
