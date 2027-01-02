"""The READMEs stay short, alike in every language, and show only pictures CI keeps fresh (CLAUDE.md says why)."""

import json
from pathlib import Path
import re
import sys
import unittest

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "scripts"))

import readme_images

STRINGS = json.loads((ROOT / "scripts/readme/strings.json").read_text(encoding="utf-8"))
SCENES = set(readme_images.scenes(lambda *_: ""))
PICTURE = re.compile(r"https://raw\.githubusercontent\.com/Tyler913/OpenTypeless/readme-pictures/([\w-]+)/(\w+)\.webp")
# Room for a sentence or two more. A README that needs more has started to list features: those go in docs/FEATURES.md.
LINES, WORDS = 115, 620


def readme(language):
    return ROOT / ("README.md" if language == "en" else f"README.{language}.md")


def shape(text):
    """The README without its words: what each line is. The first lines, the links between languages, start with the one
    that isn't a link."""
    kinds = []
    for line in text.split("</p>", 1)[1].splitlines():
        kinds.append(re.match(r"\s*(#+ |- |\d\. |\||<[a-z/0-9]+|```|> |)", line).group(1).strip())
    return kinds


class ReadmeChecks(unittest.TestCase):
    def test_every_readme_has_its_headlines_and_no_other(self):
        self.assertEqual({readme(language) for language in STRINGS}, set(ROOT.glob("README*.md")))
        for language, lines in STRINGS.items():
            self.assertEqual(SCENES, set(lines), language)

    def test_it_shows_every_scene_once_and_nothing_that_goes_stale(self):
        for language in STRINGS:
            text = readme(language).read_text(encoding="utf-8")
            self.assertEqual(sorted((language, scene) for scene in SCENES), sorted(PICTURE.findall(text)), language)
            others = {source for source in re.findall(r'<img src="([^"]+)"', text)
                      if not PICTURE.fullmatch(source) and not source.startswith("https://img.shields.io/")}
            self.assertEqual({"macos/Resources/AppIcon.png"}, others, language)
            self.assertNotIn("![", text, language)

    def test_it_stays_short(self):
        text = readme("en").read_text(encoding="utf-8")
        self.assertLessEqual(len(text.splitlines()), LINES)
        self.assertLessEqual(len(re.sub(r"<[^>]+>|\([^)]*\)", " ", text).split()), WORDS)

    def test_every_language_has_the_same_shape(self):
        english = shape(readme("en").read_text(encoding="utf-8"))
        for language in STRINGS:
            self.assertEqual(english, shape(readme(language).read_text(encoding="utf-8")), language)

    def test_links_into_the_repository_and_the_page_lead_somewhere(self):
        for language in STRINGS:
            text = readme(language).read_text(encoding="utf-8")
            anchors = {re.sub(r"[^\w\- ]", "", heading.lower()).replace(" ", "-")
                       for heading in re.findall(r"^#+ (.+)$", text, re.MULTILINE)}
            for link in re.findall(r'href="([^"]+)"|\]\(([^)]+)\)', text):
                link = link[0] or link[1]
                if link.startswith("#"):
                    self.assertIn(link[1:], anchors, language)
                elif not link.startswith("https://"):
                    self.assertTrue((ROOT / link).exists(), f"{language}: {link}")


if __name__ == "__main__":
    unittest.main()
