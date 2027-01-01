#!/usr/bin/env python3
"""The settings index (the settings window's search, WO-22) against the pages it points to.

macos/Sources/TypelessCore/SettingsIndex.swift and windows/src/TypelessCore/SettingsIndex.cs list every page, section
and row the search finds, one entry per line, in this form (Swift; C# writes the kind with a capital, `Page(`, and the
platform as `Platform.Both`, `Platform.MacOS` or `Platform.Windows`):

    page("<page>", ("<页面>", "<Page>"), "<extra, words>", .<platform>),
    section("<page>", ("<分区>", "<Section>"), "<extra, words>", .<platform>),
    row("<page>", ("<分区>", "<Section>"), ("<行>", "<Row>"), "<extra, words>", .<platform>),

<page> is the page's raw value (`general`), <platform> `both`, `macOS` or `windows`, and no title or word holds a straight
double quote. The checks:

  (a) both files list the same entries in the same order;
  (b) every entry's titles (a page's title, a section's, a row's and its section's) occur as `L("…", "…")` (C# also
      `L($"…", $"…")`) in that platform's UI sources: macos/Sources/OpenTypeless/*.swift for an entry on macOS,
      windows/src/OpenTypeless/UI/**/*.cs for one on Windows, so the index can't drift from the pages;
  (c) a platform-only row's title doesn't occur on the other platform (or it should be `both`);
  (d) the parsing itself (the tests at the end).

    python3 scripts/ci/test_settings_index.py        (or: python -m unittest discover -s scripts/ci -p 'test_*.py')
"""

import glob
import os
import re
import unittest

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SWIFT_INDEX = os.path.join(ROOT, "macos", "Sources", "TypelessCore", "SettingsIndex.swift")
CS_INDEX = os.path.join(ROOT, "windows", "src", "TypelessCore", "SettingsIndex.cs")
SWIFT_UI = os.path.join(ROOT, "macos", "Sources", "OpenTypeless")
CS_UI = os.path.join(ROOT, "windows", "src", "OpenTypeless", "UI")

PAGES = {"home", "history", "modes", "words", "words/you", "apps", "settings/general", "settings/recording", "settings/ai"}
PLATFORMS = {"both": "both", "macos": "macOS", "windows": "windows"}

ENTRY = re.compile(
    r'^\s*(page|section|row)\(\s*"([^"]*)"((?:\s*,\s*\(\s*"[^"]*"\s*,\s*"[^"]*"\s*\))+)\s*,\s*"([^"]*)"\s*,\s*'
    r'(?:\.|Platform\.)(\w+)\s*\)\s*,?\s*$',
    re.IGNORECASE)
PAIR = re.compile(r'\(\s*"([^"]*)"\s*,\s*"([^"]*)"\s*\)')
# The start of an entry line, to catch one the full pattern doesn't read.
ENTRY_START = re.compile(r'^\s*(page|section|row)\(\s*"', re.IGNORECASE)
L_CALL = re.compile(r'\bL\(\s*\$?"((?:[^"\\]|\\.)*)"\s*,\s*\$?"((?:[^"\\]|\\.)*)"\s*\)')


class IndexError_(ValueError):
    pass


def parse_index(text, where="<text>"):
    """The entries of an index file, in order: (kind, page, titles, keywords, platform), where titles is a tuple of
    (zh, en) pairs (a page's title; a section's; a row's section and row), keywords a tuple and platform `both`,
    `macOS` or `windows`."""
    entries = []
    for number, line in enumerate(text.splitlines(), 1):
        if not ENTRY_START.match(line):
            continue
        match = ENTRY.match(line)
        if not match:
            raise IndexError_(f"{where}:{number}: an entry line this check can't read: {line.strip()}")
        kind, page, pairs, keywords, platform = match.groups()
        kind = kind.lower()
        titles = tuple(PAIR.findall(pairs))
        if len(titles) != (2 if kind == "row" else 1):
            raise IndexError_(f"{where}:{number}: a {kind} takes {2 if kind == 'row' else 1} title pair(s)")
        if page not in PAGES:
            raise IndexError_(f"{where}:{number}: unknown page {page!r}")
        if platform.lower() not in PLATFORMS:
            raise IndexError_(f"{where}:{number}: unknown platform {platform!r}")
        words = tuple(w for w in keywords.split(", ") if w)
        entries.append((kind, page, titles, words, PLATFORMS[platform.lower()]))
    return entries


def compare_indexes(swift, cs):
    """Where the two indexes differ, as messages (empty when they list the same entries in the same order)."""
    problems = []
    for i, (a, b) in enumerate(zip(swift, cs)):
        if a != b:
            problems.append(f"entry {i + 1}: macOS {a} ≠ Windows {b}")
    if len(swift) != len(cs):
        problems.append(f"macOS lists {len(swift)} entries, Windows {len(cs)}")
    return problems


def l_pairs(text):
    """Every (zh, en) pair written as L("…", "…") or L($"…", $"…") in a source."""
    return set(L_CALL.findall(text))


def missing_titles(entries, pairs, platform):
    """The titles of the entries on `platform` that its sources don't write as L(…), as messages."""
    problems = []
    for kind, page, titles, _, on in entries:
        if on not in ("both", platform):
            continue
        for zh, en in titles:
            if (zh, en) not in pairs:
                problems.append(f'{platform}: {kind} {page}/{en}: no L("{zh}", "{en}") in its UI sources')
    return problems


def misplaced_titles(entries, pairs_by_platform):
    """Platform-only rows (and sections) whose own title the other platform writes too, as messages."""
    problems = []
    for kind, page, titles, _, on in entries:
        if on == "both":
            continue
        other = "windows" if on == "macOS" else "macOS"
        zh, en = titles[-1]
        if (zh, en) in pairs_by_platform[other]:
            problems.append(f'{kind} {page}/{en} is {on}-only, but {other} writes L("{zh}", "{en}") too: make it both')
    return problems


def read(path):
    with open(path, encoding="utf-8") as f:
        return f.read()


def ui_pairs(platform):
    if platform == "macOS":
        files = sorted(glob.glob(os.path.join(SWIFT_UI, "*.swift")))
    else:
        files = sorted(glob.glob(os.path.join(CS_UI, "**", "*.cs"), recursive=True))
    pairs = set()
    for path in files:
        pairs |= l_pairs(read(path))
    return pairs


class RepositoryIndex(unittest.TestCase):
    """The repository's own indexes and pages."""

    @classmethod
    def setUpClass(cls):
        cls.swift = parse_index(read(SWIFT_INDEX), os.path.relpath(SWIFT_INDEX, ROOT))
        cls.cs = parse_index(read(CS_INDEX), os.path.relpath(CS_INDEX, ROOT))
        cls.pairs = {"macOS": ui_pairs("macOS"), "windows": ui_pairs("windows")}

    def test_the_index_has_every_page(self):
        self.assertEqual(PAGES, {page for kind, page, *_ in self.swift if kind == "page"})
        self.assertGreater(len(self.swift), 60)

    def test_both_platforms_list_the_same_entries(self):
        problems = compare_indexes(self.swift, self.cs)
        self.assertFalse(problems, "\n".join(problems))

    def test_every_title_is_on_its_pages(self):
        problems = missing_titles(self.swift, self.pairs["macOS"], "macOS") \
            + missing_titles(self.cs, self.pairs["windows"], "windows")
        self.assertFalse(problems, "\n".join(problems))

    def test_platform_only_entries_are_on_one_platform(self):
        problems = misplaced_titles(self.swift, self.pairs)
        self.assertFalse(problems, "\n".join(problems))

    def test_a_selected_result_is_spoken_alike_on_both_platforms(self):
        # WO-22 should-fix 3: ↓ / ↑ on macOS announce the result as Narrator reads the Windows suggestion: its title,
        # then its path.
        swift = read(os.path.join(ROOT, "macos/Sources/OpenTypeless/SettingsWindow.swift"))
        cs = read(os.path.join(ROOT, "windows/src/OpenTypeless/UI/SettingsSearchResults.cs"))
        self.assertIn('result.path.isEmpty ? result.title : "\\(result.title), \\(result.path)"', swift)
        self.assertIn('result.Path.Length > 0 ? $"{result.Title}, {result.Path}" : result.Title', cs)
        move = swift[swift.index("func move(by step: Int)"):]
        self.assertIn("Self.announce(spokenRow(selected, of: results))", move[:move.index("\n    }\n")])
        # The last row, the same words looked for in History: said alike too.
        row = swift[swift.index("func spokenRow("):]
        self.assertIn("Self.spoken(results[index]) : Self.inHistory(words)", row[:row.index("\n    }\n")])
        self.assertIn('L("在历史记录中搜索「\\(query)」", "Search History for “\\(query)”")', swift)
        self.assertIn('L($"在历史记录中搜索「{query}」", $"Search History for “{query}”")', cs)


class Parser(unittest.TestCase):
    """The parsing above, on small samples."""

    SWIFT = '\n'.join([
        '    public static let entries: [Entry] = [',
        '        page("settings/general", ("通用", "General"), "settings, 设置", .both),',
        '        section("settings/general", ("权限", "Permissions"), "privacy", .both),',
        '        row("settings/general", ("权限", "Permissions"), ("辅助功能", "Accessibility"), "", .macOS)',
        '    ]',
        '    private static func page(_ page: String, _ title: (String, String)) -> Entry {',
    ])
    CS = '\n'.join([
        '        Page("settings/general", ("通用", "General"), "settings, 设置", Platform.Both),',
        '        Section("settings/general", ("权限", "Permissions"), "privacy", Platform.Both),',
        '        Row("settings/general", ("权限", "Permissions"), ("辅助功能", "Accessibility"), "", Platform.MacOS),',
    ])

    def test_both_forms_read_the_same(self):
        swift, cs = parse_index(self.SWIFT), parse_index(self.CS)
        self.assertEqual(3, len(swift))
        self.assertEqual(swift, cs)
        self.assertEqual(("page", "settings/general", (("通用", "General"),), ("settings", "设置"), "both"), swift[0])
        self.assertEqual(("row", "settings/general", (("权限", "Permissions"), ("辅助功能", "Accessibility")), (), "macOS"), swift[2])

    def test_a_function_definition_is_not_an_entry(self):
        self.assertEqual(3, len(parse_index(self.SWIFT)))

    def test_a_line_it_cant_read_is_an_error(self):
        with self.assertRaises(IndexError_):
            parse_index('        row("settings/general", ("权限", "Permissions"), "no row title", .both),')
        with self.assertRaises(IndexError_):
            parse_index('        page("nowhere", ("无", "Nowhere"), "", .both),')
        with self.assertRaises(IndexError_):
            parse_index('        page("home", ("主页", "Home"), "", .linux),')

    def test_order_and_content_differences_are_reported(self):
        swift = parse_index(self.SWIFT)
        self.assertEqual([], compare_indexes(swift, swift))
        problems = compare_indexes(swift, list(reversed(swift)))
        self.assertTrue(any("entry 1" in p for p in problems), problems)
        self.assertTrue(compare_indexes(swift, swift[:2]))

    def test_l_calls_are_read_in_both_languages(self):
        text = 'Title = L("权限", "Permissions"), x = L($"有 {n}", $"Has {n}");\nCardRow(title: L("麦克风",\n "Microphone"))'
        self.assertEqual({("权限", "Permissions"), ("有 {n}", "Has {n}"), ("麦克风", "Microphone")}, l_pairs(text))

    def test_titles_must_be_on_the_platform(self):
        entries = parse_index(self.SWIFT)
        pairs = {("通用", "General"), ("权限", "Permissions")}
        self.assertEqual([], missing_titles(entries, pairs, "windows"))
        problems = missing_titles(entries, pairs, "macOS")
        self.assertEqual(1, len(problems), problems)
        self.assertIn("Accessibility", problems[0])

    def test_a_platform_only_title_on_the_other_platform_is_reported(self):
        entries = parse_index(self.SWIFT)
        self.assertEqual([], misplaced_titles(entries, {"macOS": set(), "windows": set()}))
        problems = misplaced_titles(entries, {"macOS": set(), "windows": {("辅助功能", "Accessibility")}})
        self.assertEqual(1, len(problems), problems)


if __name__ == "__main__":
    unittest.main()
