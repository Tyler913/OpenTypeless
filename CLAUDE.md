# Working on OpenTypeless

Two native apps, one product: [`macos/`](macos) (SwiftUI) and [`windows/`](windows) (WinUI 3). Building, testing, CI and releasing are in [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md); how the interface looks and why is in [docs/DESIGN-LANGUAGE.md](docs/DESIGN-LANGUAGE.md).

## The README is part of every change a user would notice

The README is the product's shop window, and it goes stale unless each change looks at it. In the same pull request as a new feature, a changed one or a new look:

1. **Write it down in [docs/FEATURES.md](docs/FEATURES.md)**, the whole list: add, change or remove its line.
2. **Read the README and decide whether it is still the best case for the app.** It makes few points, each with a picture. If the change is more striking than one of them, replace that one. If it isn't, leave the README alone: no list of features, no line added for its own sake.
3. **Look at the pictures it shows.** CI redraws them from real captures on every push to `main`, so a new look needs nothing. A page that moved, or a highlight that changed, needs its scene or headline changed in [`scripts/readme_images.py`](scripts/readme_images.py) and [`scripts/readme/`](scripts/readme).
4. **Change all nine languages together**: the READMEs, and the headlines in `scripts/readme/strings.json`.
5. **Say in the pull request what you decided**, in one line: `README: …`.

What the README has to stay:

- **Short and calm.** One sentence under a picture. No filler, no superlatives, nothing the app can't do today.
- **Pictures like a product page, not a folder of screenshots.** One idea and one headline each, real windows, both macOS and Windows, a whole window just wide enough for its columns (the size it opens at): a wider one looks empty. Never a mock-up of the interface.

`scripts/ci/test_readme.py` holds the parts a machine can: the length, the same shape in every language, and that each picture shown is one CI draws.
