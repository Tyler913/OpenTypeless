#!/usr/bin/env python3
"""Checks i18n/strings.json against the L("中文", "English") calls in both apps.

Every user-facing string is written inline as L("中文", "English"). Chinese and English live in the code; the
other languages live in strings.json, keyed by the English text with each interpolation replaced by {0}, {1}, …
in order of appearance:

    L("有新版本 \\(version)", "Version \\(version) is available")      (Swift)
    L($"有新版本 {version}", $"Version {version} is available")       (C#)
      → "Version {0} is available": { "ja": "新しいバージョン {0} があります", … }

A translation may reorder the placeholders but must use each of them exactly as the key does.

Each language addresses the user one way throughout (see ADDRESS): German and Spanish informally (du, tú), French,
Portuguese and Russian with vous, você and вы. A translation that uses the other set of pronouns is reported. Text in
quotation marks (an example of what to say, „förmlicher“) is not checked, and ADDRESS_ALLOWED lists the keys whose
translation may use the other form on purpose.

French has one apostrophe, ’ (WO-193).

The macOS app compiles strings.json in as a Swift string (see swift_table.py): when that file is out of date, this
regenerates it and reports it, so commit the regenerated file.

    python3 i18n/check.py            report missing, unused and malformed entries (exit 1 if any)
    python3 i18n/check.py --list     print every English key found in the code, with its Chinese text
"""

import json
import os
import re
import sys

import swift_table

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
LANGUAGES = ["ja", "ko", "es", "pt", "ru", "fr", "de"]
PLACEHOLDER = re.compile(r"\{(\d+)\}")

# Language → (how the app addresses the user, the other form, the pronouns that give the other form away). Words that
# also mean something else are left out (French "ton" is a tone, Portuguese "te" goes with você in Brazil). German
# "Sie"/"Ihr…" counts only inside a sentence: at its start it may be "she", "they" or "it". Spanish usted imperatives
# without a pronoun ("Pulse") aren't caught.
ADDRESS = {
    "de": ("du", "Sie", r"\b(?:Sie|Ihnen|Ihr|Ihre|Ihren|Ihrem|Ihrer|Ihres)\b"),
    "es": ("tú", "usted", r"\b(?i:usted|ustedes)\b"),
    "fr": ("vous", "tu", r"\b(?i:tu|toi|te|tes)\b|\b[Tt]['’]"),
    "pt": ("você", "tu", r"\b(?i:tu|ti|contigo|teu|tua|teus|tuas)\b"),
    "ru": ("вы", "ты", r"\b(?i:ты|тебя|тебе|тобой|твой|твоя|твоё|твое|твои|твоего|твоей|твоему|твоим|твоими|твоих|твою)\b"),
}
ADDRESS_ALLOWED = set()  # English keys whose translation uses the other form on purpose
QUOTED = re.compile(r"„[^“”]*[“”]|‚[^‘’]*[‘’]|“[^”]*”|«[^»]*»|‹[^›]*›|\"[^\"]*\"|「[^」]*」")
SENTENCE_START = re.compile(r"(?:^|[.!?:]\s+)$")


def address_problems(table):
    """Reports each translation that addresses the user with the form its language doesn't use."""
    problems = []
    for language, (usual, other, pattern) in ADDRESS.items():
        for key, translations in table.items():
            text = translations.get(language)
            if not text or key in ADDRESS_ALLOWED:
                continue
            text = QUOTED.sub("", text)
            for match in re.finditer(pattern, text):
                if language == "de" and SENTENCE_START.search(text[:match.start()]):
                    continue
                problems.append(f"{key!r}: the {language} translation says {match.group(0)!r} ({other}), "
                                f"but {language} addresses the user as {usual!r}")
                break
    return problems


# English, Chinese, Japanese and Korean write a percentage with no space ("30%"); French, German, Spanish, Russian and
# Portuguese put one before the sign ("30 %") and aren't checked (WO-67).
PERCENT_SPACE = re.compile(r"\d[ \u00A0\u202F]%")
PERCENT_TIGHT = ["ja", "ko"]


def percent_problems(calls, table):
    """Reports a space between a number and "%" in English, Chinese, Japanese or Korean text."""
    problems = []
    for path, line, zh, en in calls:
        for language, text in (("en", en), ("zh", zh)):
            if text and PERCENT_SPACE.search(text):
                problems.append(f"{path}:{line}: the {language} text writes a space before \"%\" ({text!r}): write \"30%\"")
    for key, translations in table.items():
        for language in PERCENT_TIGHT:
            text = translations.get(language)
            if text and PERCENT_SPACE.search(text):
                problems.append(f"{key!r}: the {language} translation writes a space before \"%\": write \"30%\"")
    return problems


def apostrophe_problems(table):
    """Reports a straight apostrophe in a French translation (WO-193): French is typeset with ’, and 31 texts had the other
    beside 229 with it. The table holds only texts the apps show; texts they compare or send are in the code."""
    return [f"{key!r}: the fr translation has a straight apostrophe: write ’"
            for key, translations in table.items() if "'" in (translations.get("fr") or "")]


def string_literal(src, i, swift):
    """Parses a string literal starting at src[i]. Returns (key, end) or None if it isn't one."""
    interpolated = False
    if not swift and src[i] == "$":
        interpolated, i = True, i + 1
    if src[i] != '"' or src.startswith('"""', i):
        return None
    i += 1
    key, holes = [], 0
    while True:
        c = src[i]
        if c == '"':
            return "".join(key), i + 1
        if c == "\\":
            n = src[i + 1]
            if swift and n == "(":
                i = skip_balanced(src, i + 1, "(", ")")
                key.append("{%d}" % holes)
                holes += 1
                continue
            if swift and n == "u":
                end = src.index("}", i)
                key.append(chr(int(src[i + 3:end], 16)))
                i = end + 1
                continue
            key.append({"n": "\n", "t": "\t", "0": "\0"}.get(n, n))
            i += 2
            continue
        if interpolated and c == "{":
            if src[i + 1] == "{":
                key.append("{")
                i += 2
                continue
            i = skip_balanced(src, i, "{", "}")
            key.append("{%d}" % holes)
            holes += 1
            continue
        if interpolated and c == "}" and src[i + 1] == "}":
            key.append("}")
            i += 2
            continue
        key.append(c)
        i += 1


def skip_balanced(src, i, open_, close):
    """src[i] is `open_`; returns the index just past its matching `close`, skipping nested string literals."""
    depth = 0
    while True:
        c = src[i]
        if c == '"':
            i += 1
            while src[i] != '"':
                i += 2 if src[i] == "\\" else 1
        elif c == open_:
            depth += 1
        elif c == close:
            depth -= 1
            if depth == 0:
                return i + 1
        i += 1


def arguments(src, i):
    """src[i] is the "(" of a call; returns the raw text of each top-level argument."""
    end = skip_balanced(src, i, "(", ")")
    args, depth, start, j = [], 0, i + 1, i + 1
    while j < end - 1:
        c = src[j]
        if c == '"':
            j += 1
            while src[j] != '"':
                j += 2 if src[j] == "\\" else 1
        elif c in "([{":
            depth += 1
        elif c in ")]}":
            depth -= 1
        elif c == "," and depth == 0:
            args.append((start, j))
            start = j + 1
        j += 1
    args.append((start, end - 1))
    return args


# The settings index's result titles (WO-104) are written `Title("中文", "English")` in its two files and shown through the
# same table as L(…), so they count as calls too.
INDEX_FILES = ("SettingsIndex.swift", "SettingsIndex.cs")
INDEX_TITLE = re.compile(r'(?<![\w.])Title\(\s*"([^"\\]*)"\s*,\s*"([^"\\]*)"\s*\)')


def scan():
    """Yields (path, line, zh, en) for every L(…) call (and the settings index's `Title("…", "…")`); zh/en are None when
    an argument isn't a plain literal."""
    for base, swift in (("macos/Sources", True), ("windows/src", False)):
        for folder, _, files in os.walk(os.path.join(ROOT, base)):
            for name in sorted(files):
                path = os.path.join(folder, name)
                if not name.endswith(".swift" if swift else ".cs") or path == swift_table.TARGET:
                    continue
                src = open(path, encoding="utf-8").read()
                if name in INDEX_FILES and "TypelessCore" in path:
                    for match in INDEX_TITLE.finditer(src):
                        yield os.path.relpath(path, ROOT), src.count("\n", 0, match.start()) + 1, match[1], match[2]
                for match in re.finditer(r"(?<![\w.])L\(", src):
                    line_start = src.rfind("\n", 0, match.start()) + 1
                    if "//" in src[line_start:match.start()] or re.match(r"L\((_ )?\w+ zh", src[match.start():]):
                        continue  # a comment or the definition of L itself
                    parsed = []
                    for start, end in arguments(src, match.end() - 1):
                        k = start
                        while src[k].isspace():
                            k += 1
                        literal = string_literal(src, k, swift)
                        parsed.append(literal[0] if literal and not src[literal[1]:end].strip() else None)
                    line = src.count("\n", 0, match.start()) + 1
                    rel = os.path.relpath(path, ROOT)
                    if len(parsed) != 2:
                        yield rel, line, None, None
                    else:
                        yield rel, line, parsed[0], parsed[1]


def main():
    calls = list(scan())
    if "--list" in sys.argv:
        seen = {}
        for _, _, zh, en in calls:
            if en is not None and en not in seen:
                seen[en] = zh
        json.dump(seen, sys.stdout, ensure_ascii=False, indent=2)
        print()
        return 0

    problems = []
    for path, line, zh, en in calls:
        if en is None:
            problems.append(f"{path}:{line}: the English argument of L() isn't a plain string literal")
    keys = {en for _, _, _, en in calls if en is not None}

    with open(os.path.join(ROOT, "i18n", "strings.json"), encoding="utf-8") as f:
        table = json.load(f)

    for key in sorted(keys - table.keys()):
        problems.append(f"missing: {key!r}")
    for key in sorted(table.keys() - keys):
        problems.append(f"unused: {key!r}")
    for key, translations in table.items():
        expected = sorted(PLACEHOLDER.findall(key))
        for language in LANGUAGES:
            text = translations.get(language)
            if not text:
                problems.append(f"{key!r}: no {language} translation")
            elif sorted(PLACEHOLDER.findall(text)) != expected:
                problems.append(f"{key!r}: the {language} translation has different placeholders")
        for language in translations.keys() - set(LANGUAGES):
            problems.append(f"{key!r}: unknown language {language!r}")

    problems += address_problems(table)
    problems += percent_problems(calls, table)
    problems += apostrophe_problems(table)

    if swift_table.write():
        problems.append(f"{os.path.relpath(swift_table.TARGET, ROOT)} was out of date with strings.json: regenerated it, commit it")

    for problem in problems:
        print(problem)
    print(f"{len(keys)} strings, {len(LANGUAGES)} languages, {len(problems)} problems")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
