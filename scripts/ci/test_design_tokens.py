#!/usr/bin/env python3
"""The design tokens ("Ink & Ember", docs/DESIGN.md §UI): the same values on both platforms, and no raw font sizes.

1. Parity. Every line with `// token: <name>` in macos/Sources/OpenTypeless/DesignSystem.swift and
   windows/src/OpenTypeless/UI/DesignSystem.cs defines a colour token. Its colours are the 0xRRGGBB literals in the code
   before the comment, in order, and its opacities the decimal numbers (with a point) there, in order; no decimals
   means fully opaque. Both platforms must define the same tokens with the same values (only `hud.fill`'s opacity may
   differ: a region-cut window on Windows can't be translucent). Windows' App.xaml theme dictionaries must hold the
   same Brand colours as brushes, and the accent ramp WinUI reads must be ink. The platform-only tokens are macOS' own
   (REQUIRED_PLATFORM_TOKENS): `accent.system`, the asset catalog's AccentColor, ink in Light mode and a mid grey that
   carries white in Dark mode; the app's switch (`switch.*`, WO-37); and the raised cards on their canvas
   (`surface.*`, `shadow.card`, round 9). The page and monogram hues keep 25° from amber and crimson (greys aside) and
   carry white at 4.5:1; their lifted twins for glyphs in Dark (`hue.<page>.dark`, round 9b) keep each hue within 5°
   and stand 4.5:1 on the dark cards and 3:1 on an "on" mode tile. macOS' Light sidebar is one step under the canvas.
2. Lint. In a .swift file under macos/Sources/OpenTypeless or a .cs file under windows/src/OpenTypeless that says
   `design-tokens: strict`, a line without `token-exempt` may not set a raw font size: Swift `.system(size:`, C#
   `FontSize = <number>` or `Ui.Text(…, <number>…)`. Text takes a text style (TextStyle / TextRole), icons an IconSize.
3. Floor. In those files a `token-exempt` line (other than `token-exempt: icon`) may not use a size below 11 pt (Swift)
   or 12 px (C#).
4. Numbers. Every line with `// metric: <name>[, <name>…]` in the two DesignSystem files defines a number: the first
   number literal in the code before the comment (a C# `FromMilliseconds(n)` is n / 1000, so motion is in seconds on
   both). `space.*`, `icon.*`, `text.*` (the text styles' sizes), `radius.*` and `motion.*` must all be there and be
   equal on both platforms, except the differences DESIGN.md §UI names (PLATFORM_METRICS: Windows' type ramp and
   radii, and Fluent's durations where macOS has springs), which must be exactly those values, and the radii only one
   platform has (PLATFORM_ONLY_METRICS). The caption, the smallest text, is at least the floor.
5. Rhythm (WO-24). In a .swift, .cs or .xaml file that says `design-spacing: strict`, a line without
   `spacing-exempt: <reason>` may not give a padding, spacing or margin literal other than 0, 1, 2 or a multiple of 4:
   Swift `.padding(N)`, `.padding(.edge, N)`, `.padding(EdgeInsets(…))`, `spacing: N` (and the pages' own
   `.rowPadding(.edge, N)`, a padding outside a form); C# `Spacing = N`,
   `RowSpacing = N`, `ColumnSpacing = N`, `new Thickness(…)` set as a `Padding` or `Margin`; XAML `Padding`, `Margin`,
   `Spacing`, `RowSpacing` and `ColumnSpacing` attributes. Only bare number literals (or a condition choosing between
   two) are read: tokens (`Space.m`, `Space.M`) and expressions pass.
6. The heat ramp (WO-25). The heatmap's in-between levels `heat.1`…`heat.3` are opaque. In Dark mode each is amber
   (hue 30–42°, HSV saturation at least 0.85), level 1 stands 1.8:1 off the dark card, and each level, `voiceFill` last,
   is at least 1.3:1 above the one before. In Light mode they are what `voiceFill` at 30, 50 and 75 % made on the light
   card, within 2 per channel.
7. Quiet text (WO-192). `sheet.secondary`, the colour of every text that says something without being the main one, is at
   least 4.5:1 on each ground such a text stands on, in Light and Dark; so are WinUI's own secondary text colour and the
   capsule's. The tertiary colour, about 1.9:1 on macOS and 3.3:1 on Windows, is for glyphs, separators and placeholders:
   a text that takes it fails, unless it's hidden from the pointer or from VoiceOver as those are.
8. Prompts (WO-204, WO-223). SwiftUI draws a field's `prompt:`, and its title without one, as dark as something typed,
   whatever colour it's given (9.7:1 beside a placeholder's 5.3:1): no `TextField` or `SecureField` has either, each says
   what it says through `FieldPrompt`. The colour itself is measured in the pictures (check_snapshots.py).

    python3 scripts/ci/test_design_tokens.py        (or: python -m unittest discover -s scripts/ci -p 'test_*.py')
"""

import colorsys
import json
import os
import re
import unittest
import xml.etree.ElementTree as ET

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SWIFT_TOKENS = os.path.join(ROOT, "macos", "Sources", "OpenTypeless", "DesignSystem.swift")
CS_TOKENS = os.path.join(ROOT, "windows", "src", "OpenTypeless", "UI", "DesignSystem.cs")
APP_XAML = os.path.join(ROOT, "windows", "src", "OpenTypeless", "App.xaml")
ACCENT_COLORSET = os.path.join(ROOT, "macos", "Resources", "Assets.xcassets", "AccentColor.colorset", "Contents.json")
SWIFT_SOURCES = os.path.join(ROOT, "macos", "Sources", "OpenTypeless")
CS_SOURCES = os.path.join(ROOT, "windows", "src", "OpenTypeless")

# WO-37 (round 9, "Ember Stage", design-direction-round9.md §5.1): one hue per settings page, and the muted hues of the
# providers' and apps' monograms. One colour each, the same in Light and Dark mode.
# WO-100 (3.15): Recording & text has a hue of its own; Keys & modes takes Shortcut's, Words the teal of Vocabulary & Style,
# Style the green Providers had, AI providers the blue of Models.
PAGE_HUES = tuple(f"hue.{page}" for page in ("history", "general", "shortcut", "style", "apps", "providers", "models",
                                              "recording"))
MONOGRAM_HUES = tuple(f"monogram.{n}" for n in range(1, 9))
# Round 9b judge ("a Dark hue ramp"): each page hue lifted for a glyph on a dark surface, `hue.<page>.dark`.
PAGE_HUES_DARK = tuple(f"{name}.dark" for name in PAGE_HUES)
# What a lifted glyph sits on in Dark: the macOS card and the Windows one, and an "on" mode tile,
# ink (Dark #E6E6EA) at 10 % over the macOS card.
DARK_GLYPH_CARDS = {"the macOS card": 0x1F1F22, "the Windows card": 0x2B2B2B}
DARK_ON_TILE = (0xE6E6EA, 0.10, 0x1F1F22)
# How far a lifted glyph may turn from its page hue, in degrees.
LIFTED_HUE_TURN = 5
# The brand's state colours, which no hue may come near: amber (voiceFill, about 38°) and crimson (caret, about 348°).
STATE_HUES = {"amber": 0xFFA000, "crimson": 0xD41239}
# How far a hue keeps from them, in degrees, and the HSV saturation under which a colour is a grey (exempt).
HUE_DISTANCE = 25
GREY_SATURATION = 0.15

# Every token docs/evolution/work-orders/WO-03-design-tokens.md defines; later work may add more, never fewer.
REQUIRED_TOKENS = {
    "ink", "onInk", "voice", "voiceFill", "caret", "warning",
    "hud.fill", "hud.stroke", "hud.text", "hud.textSecondary", "hud.control", "hud.voice", "hud.caret", "hud.warning",
    "hud.danger",
    "keycap.face", "keycap.border", "keycap.lip",
    "selection.soft",
    # WO-32: the neutral tile under a settings row's icon.
    "tile",
    # WO-25: the heatmap's in-between levels, opaque, so that they stay amber in Dark mode.
    "heat.1", "heat.2", "heat.3",
    # WO-37 (round 9, "Ember Stage"): the page hues, the monograms' hues and the stage's wash.
    *PAGE_HUES, *MONOGRAM_HUES, "stage.tint",
    # Round 9b judge: the page hues lifted for glyphs in Dark mode.
    *PAGE_HUES_DARK,
    # What clean-up changed, in History.
    "change.dropped", "change.droppedTint", "change.writtenTint",
}
# Tokens one platform must define (and only it, PLATFORM_ONLY): macOS' raised cards on their canvas (Windows uses the
# system's card brushes on Mica) and its own switch (WO-37; Windows' ToggleSwitch draws from the accent ramp).
# Round 11 (design-direction-round11.md §3): the quiet sheet's colours on the settings pages, the same names and values on
# both (macOS' `Sheet`, Windows' `Sheet` and App.xaml's `Sheet…Brush` brushes).
SHEET_TOKENS = {"sheet.page", "sheet.hairline", "sheet.rule", "sheet.primary", "sheet.secondary", "sheet.prompt", "sheet.controlFill",
                "sheet.controlFillHover", "sheet.accent", "sheet.onAccent", "sheet.switchOff", "sheet.switchOffKnob",
                "sheet.panel", "sheet.panelBorder", "sheet.field", "sheet.fieldBorder", "sheet.track", "sheet.thumb",
                # A search field's tint, and the sidebar's ground.
                "sheet.search", "surface.sidebar"}
REQUIRED_TOKENS |= SHEET_TOKENS
REQUIRED_PLATFORM_TOKENS = {
    "macOS": {"accent.system", "switch.on", "switch.off", "switch.offKnob", "surface.canvas", "surface.card", "shadow.card",
              # 4.0: the light round a card that has no outline (Windows keeps `sheet.panelBorder` round its panels).
              "card.lift"},
    "Windows": set(),
}
# Tokens whose opacity may differ between the platforms (their colours must still match).
OPACITY_MAY_DIFFER = {"hud.fill"}
# Tokens only one platform defines, and which. `accent.system` is the macOS system accent (the asset catalog's
# AccentColor): AppKit draws white on it (the selected sidebar row, an "on" switch, a checkbox, the default button), so
# in Dark mode it is a mid grey instead of near-white ink. WinUI takes the text colour on the accent from App.xaml, so
# Windows keeps ink with onInk and needs no such token.
PLATFORM_ONLY = {name: platform for platform, names in REQUIRED_PLATFORM_TOKENS.items() for name in names}
# The window and a grouped-form row in macOS Dark mode, which an "on" switch track in the dark accent must stand out from.
MACOS_DARK_WINDOW = 0x1E1E1E
MACOS_DARK_FORM_ROW = 0x2C2C2E
# App.xaml's Brand brushes, by token.
XAML_BRAND_BRUSHES = {
    "BrandInkBrush": "ink", "BrandOnInkBrush": "onInk", "BrandVoiceBrush": "voice",
    "BrandVoiceFillBrush": "voiceFill", "BrandCaretBrush": "caret", "BrandWarningBrush": "warning",
    "BrandWarningFillBrush": "warningFill",
    # Round 11: the quiet sheet's colours, as brushes for the settings pages' controls (SheetToggleSwitchStyle, Sheet.*Brush).
    "SheetPageBrush": "sheet.page", "SheetHairlineBrush": "sheet.hairline", "SheetRuleBrush": "sheet.rule", "SheetPrimaryBrush": "sheet.primary",
    "SheetSecondaryBrush": "sheet.secondary", "SheetControlFillBrush": "sheet.controlFill",
    "SheetControlFillHoverBrush": "sheet.controlFillHover", "SheetAccentBrush": "sheet.accent",
    "SheetOnAccentBrush": "sheet.onAccent", "SheetSwitchOffBrush": "sheet.switchOff", "SheetSwitchOffKnobBrush": "sheet.switchOffKnob",
    # 3.0: a section's panel.
    "SheetPanelBrush": "sheet.panel", "SheetPanelBorderBrush": "sheet.panelBorder",
    # 4.10: what is typed in, and a row of segments.
    "SheetPromptBrush": "sheet.prompt", "SheetFieldBrush": "sheet.field", "SheetFieldBorderBrush": "sheet.fieldBorder",
    "SheetTrackBrush": "sheet.track", "SheetThumbBrush": "sheet.thumb",
    "SheetSearchBrush": "sheet.search", "SidebarBrush": "surface.sidebar",
}

# Numbers that differ by design (DESIGN.md §UI): name -> (macOS, Windows). Anything not here must be equal.
PLATFORM_METRICS = {
    # text.title is 28 on both since WO-37 (round 9); a card's title is 15 pt / 16 px.
    "text.title3": (15, 16), "text.headline": (13, 14), "text.body": (13, 14), "text.caption": (11, 12),
    "radius.control": (6, 4), "radius.keycap": (7, 5),
    # macOS' standard and emphasized are springs (their response); Windows has Fluent's durations.
    "motion.quick": (0.12, 0.083), "motion.standard": (0.3, 0.167), "motion.emphasized": (0.42, 0.333),
    # A settings row (WO-37): macOS' inset and gap (14, 10: text at 44), Windows' on its grid (16, 12: text at 48), and
    # Windows' 48 for a row of one line, as Windows 11 Settings. The glyph's frame and a two-line row are the same.
    "row.inset": (14, 16), "row.glyphGap": (10, 12), "row.minHeight": (44, 48),
}
# Numbers only one platform has: macOS' banner radius, Windows 11's overlay radius. (A card's radius, `radius.card`, and
# the row icon's tile, `radius.tile`, are the same on both since WO-32.)
PLATFORM_ONLY_METRICS = {"radius.banner": "macOS", "radius.overlay": "Windows", "radius.hueTileSmall": "macOS"}
# Round 11 (design-direction-round11.md §1–2): the quiet sheet's measures and its three text styles, the same on both (the
# brief translates pt to effective pixels 1:1). Windows has a fourth, `text.rowTitle` (13 px): macOS' body is 13 pt already.
SHEET_METRICS = (
    "sheet.columnMax", "sheet.padding", "sheet.twoColumnsFrom", "sheet.gutter", "sheet.singleColumnMax", "sheet.titleTop",
    "sheet.titleBottom", "sheet.labelGap", "sheet.foldIndent", "sheet.controlHeight", "sheet.controlRadius",
    "sheet.controlGap", "sheet.searchHeight", "sheet.searchText", "sheet.switchWidth", "sheet.switchHeight", "sheet.switchKnob",
    "row.sheetMinHeight", "row.sheetVerticalPadding", "text.pageTitle", "text.sectionLabel", "text.detail",
    # 3.0: a section's rows stand in a rounded panel; a row's title is 14 on both.
    "sheet.panelRadius", "sheet.panelInset", "text.rowTitle",
    # Between two parts of a page that stand open on it.
    "sheet.partGap",
    # 4.0: what you get on the stage, and the one motion of a choice.
    "text.stage", "motion.choice",
)
# Every number both platforms must define.
REQUIRED_METRICS = {
    *(f"space.{n}" for n in ("xs", "s", "m", "l", "xl", "xxl", "xxxl")),
    *(f"icon.{n}" for n in ("small", "regular", "medium", "large", "hero")),
    *(f"text.{n}" for n in ("display", "title", "title2", "headline", "body", "caption", "reading")),
    "radius.control", "radius.keycap", "motion.quick", "motion.standard", "motion.emphasized",
    # WO-20: how long a "Copied" / ✓ holds, the same on both.
    "motion.feedback",
    # WO-32: a card's corners and the tile under a settings row's icon, the same on both.
    "radius.card", "radius.tile",
    # WO-37 (round 9): the hero figure, a stat's number, a card's title, the large key cap, the tiles' entrance and a
    # settings row's measures.
    "text.hero", "text.stat", "text.title3", "radius.keycapLarge", "motion.entranceStagger",
    "row.inset", "row.glyph", "row.glyphGap", "row.minHeight", "row.minHeightWithSubtitle",
    # Round 11: the quiet sheet's measures and text styles.
    *SHEET_METRICS,
}

TOKEN_LINE = re.compile(r"//\s*token:\s*([A-Za-z][\w.]*)\s*$")
HEX = re.compile(r"0x([0-9A-Fa-f]{6})\b")
DECIMAL = re.compile(r"(?<![\w.])(\d+\.\d+)(?![\w.])")


class TokenError(ValueError):
    pass


def parse_tokens(text, where="<text>"):
    """{name: (colours, opacities)} from the `// token: <name>` lines of a DesignSystem file.

    colours is a tuple of 0xRRGGBB ints, opacities a tuple as long as colours (1.0 where none is written)."""
    tokens = {}
    for number, line in enumerate(text.splitlines(), 1):
        match = TOKEN_LINE.search(line)
        if not match or line.lstrip().startswith("//"):
            continue
        name = match.group(1)
        code = line[:match.start()]
        colours = tuple(int(h, 16) for h in HEX.findall(code))
        opacities = tuple(float(d) for d in DECIMAL.findall(code))
        if not colours:
            raise TokenError(f"{where}:{number}: token {name} has no 0xRRGGBB colour")
        if not opacities:
            opacities = (1.0,) * len(colours)
        elif len(opacities) != len(colours):
            raise TokenError(f"{where}:{number}: token {name} has {len(colours)} colours but {len(opacities)} opacities")
        if name in tokens:
            raise TokenError(f"{where}:{number}: token {name} is defined twice")
        tokens[name] = (colours, opacities)
    return tokens


def compare_tokens(swift, cs):
    """The differences between the two platforms' tokens, as messages (empty when they agree)."""
    problems = []
    for name in sorted(set(swift) | set(cs)):
        if name in PLATFORM_ONLY:
            other, tokens = ("Windows", cs) if PLATFORM_ONLY[name] == "macOS" else ("macOS", swift)
            if name in tokens:
                problems.append(f"token {name} is {PLATFORM_ONLY[name]}-only, but {other} defines it too")
            continue
        if name not in cs:
            problems.append(f"token {name} is on macOS but not on Windows")
            continue
        if name not in swift:
            problems.append(f"token {name} is on Windows but not on macOS")
            continue
        (sc, so), (cc, co) = swift[name], cs[name]
        if sc != cc:
            problems.append(f"token {name}: macOS {hexes(sc)} ≠ Windows {hexes(cc)}")
        elif name not in OPACITY_MAY_DIFFER and so != co:
            problems.append(f"token {name}: opacity macOS {so} ≠ Windows {co}")
    return problems


METRIC_LINE = re.compile(r"//\s*metric:\s*([A-Za-z][\w.]*(?:\s*,\s*[A-Za-z][\w.]*)*)\s*$")


def parse_metrics(text, where="<text>"):
    """{name: number} from the `// metric: <name>[, <name>…]` lines of a DesignSystem file."""
    metrics = {}
    for number, line in enumerate(text.splitlines(), 1):
        match = METRIC_LINE.search(line)
        if not match or line.lstrip().startswith("//"):
            continue
        code = line[:match.start()]
        values = NUMBER.findall(code)
        if not values:
            raise TokenError(f"{where}:{number}: metric {match.group(1)} has no number")
        value = float(values[0])
        if "FromMilliseconds" in code:
            value /= 1000
        for name in (n.strip() for n in match.group(1).split(",")):
            if name in metrics:
                raise TokenError(f"{where}:{number}: metric {name} is defined twice")
            metrics[name] = value
    return metrics


def compare_metrics(swift, cs):
    """The differences between the two platforms' numbers, as messages (empty when they agree)."""
    problems = []
    for platform, metrics in (("macOS", swift), ("Windows", cs)):
        missing = REQUIRED_METRICS - set(metrics)
        if missing:
            problems.append(f"{platform} lacks the metrics {sorted(missing)}")
    for name in sorted(set(swift) | set(cs)):
        if name in PLATFORM_ONLY_METRICS:
            other, metrics = ("Windows", cs) if PLATFORM_ONLY_METRICS[name] == "macOS" else ("macOS", swift)
            if name in metrics:
                problems.append(f"metric {name} is {PLATFORM_ONLY_METRICS[name]}-only, but {other} defines it too")
            continue
        if name not in swift or name not in cs:
            where = "macOS" if name in swift else "Windows"
            problems.append(f"metric {name} is on {where} only")
            continue
        expected = PLATFORM_METRICS.get(name)
        if expected is None and swift[name] != cs[name]:
            problems.append(f"metric {name}: macOS {swift[name]:g} ≠ Windows {cs[name]:g}")
        elif expected is not None and (swift[name], cs[name]) != tuple(float(v) for v in expected):
            problems.append(f"metric {name}: macOS {swift[name]:g} / Windows {cs[name]:g}, but the documented "
                            f"difference is {expected[0]:g} / {expected[1]:g}")
    return problems


def hexes(colours):
    return "/".join(f"#{c:06X}" for c in colours)


def luminance(rgb):
    """WCAG relative luminance of 0xRRGGBB."""
    def channel(byte):
        c = byte / 255
        return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4
    r, g, b = (channel(rgb >> shift & 0xFF) for shift in (16, 8, 0))
    return 0.2126 * r + 0.7152 * g + 0.0722 * b


def contrast(a, b):
    """WCAG contrast ratio of two 0xRRGGBB colours."""
    high, low = sorted((luminance(a), luminance(b)), reverse=True)
    return (high + 0.05) / (low + 0.05)


# WO-25: the heat ramp. Its levels, lowest first (level 4 is voiceFill), and the cards the heatmap sits on in each mode (Dark:
# `sheet.panel`).
HEAT_LEVELS = ("heat.1", "heat.2", "heat.3")
DARK_CARDS = {"macOS": 0x1F1F22, "Windows": 0x1F1F22}
LIGHT_CARDS = {"macOS": 0xF7F7F7, "Windows": 0xFBFBFB}
# What the levels were before: voiceFill at these opacities over the card.
HEAT_OPACITIES = (0.3, 0.5, 0.75)


def hsv(rgb):
    """(hue in degrees, HSV saturation, value) of 0xRRGGBB."""
    h, s, v = colorsys.rgb_to_hsv(*((rgb >> shift & 0xFF) / 255 for shift in (16, 8, 0)))
    return h * 360, s, v


def blend(rgb, opacity, under):
    """0xRRGGBB at `opacity` over the opaque `under`, rounded to the byte."""
    channels = (round((rgb >> shift & 0xFF) * opacity + (under >> shift & 0xFF) * (1 - opacity)) for shift in (16, 8, 0))
    r, g, b = channels
    return r << 16 | g << 8 | b


def dark_heat_problems(levels, top, cards):
    """Why a Dark heat ramp wouldn't read as amber, as messages (empty when it does).

    levels: the three in-between levels' 0xRRGGBB, lowest first; top: voiceFill's; cards: {platform: card 0xRRGGBB}."""
    problems = []
    for name, rgb in zip(HEAT_LEVELS, levels):
        hue, saturation, _ = hsv(rgb)
        if not 30 <= hue <= 42:
            problems.append(f"{name} #{rgb:06X}: hue {hue:.1f}°, not amber (30–42°)")
        if saturation < 0.85:
            problems.append(f"{name} #{rgb:06X}: saturation {saturation:.2f} under 0.85 (it reads as brown)")
    for platform, card in cards.items():
        if contrast(levels[0], card) < 1.8:
            problems.append(f"{HEAT_LEVELS[0]} #{levels[0]:06X}: {contrast(levels[0], card):.2f}:1 on the {platform} "
                            f"card #{card:06X}, under 1.8:1")
    steps = list(zip((*HEAT_LEVELS, "voiceFill"), (*levels, top)))
    for (low, low_rgb), (high, high_rgb) in zip(steps, steps[1:]):
        if luminance(high_rgb) <= luminance(low_rgb) or contrast(high_rgb, low_rgb) < 1.3:
            problems.append(f"{high} #{high_rgb:06X} isn't 1.3:1 above {low} #{low_rgb:06X} "
                            f"({contrast(high_rgb, low_rgb):.2f}:1)")
    return problems


def hue_problems(tokens):
    """Why page or monogram hues would be taken for a state or carry white badly, as messages (empty when they don't).

    tokens: {name: 0xRRGGBB}. A hue within HUE_DISTANCE° of amber or crimson is refused unless it is a grey (HSV
    saturation under GREY_SATURATION); white on every one must reach 4.5:1."""
    problems = []
    for name, rgb in tokens.items():
        hue, saturation, _ = hsv(rgb)
        if saturation >= GREY_SATURATION:
            for state, state_rgb in STATE_HUES.items():
                state_hue = hsv(state_rgb)[0]
                distance = abs(hue - state_hue) % 360
                distance = min(distance, 360 - distance)
                if distance < HUE_DISTANCE:
                    problems.append(f"{name} #{rgb:06X}: hue {hue:.0f}° is {distance:.0f}° from {state} "
                                    f"({state_hue:.0f}°), under {HUE_DISTANCE}°")
        if contrast(0xFFFFFF, rgb) < 4.5:
            problems.append(f"{name} #{rgb:06X}: white on it is {contrast(0xFFFFFF, rgb):.2f}:1, under 4.5:1")
    return problems


def parse_xaml_themes(text):
    """{theme: {key: (rgb, opacity)}} for the Color and SolidColorBrush entries of App.xaml's ThemeDictionaries."""
    x = "{http://schemas.microsoft.com/winfx/2006/xaml}Key"
    root = ET.fromstring(text)
    themes = {}
    for element in root.iter():
        if not element.tag.endswith("ResourceDictionary.ThemeDictionaries"):
            continue
        for dictionary in element:
            entries = {}
            for item in dictionary:
                key = item.get(x)
                tag = item.tag.rsplit("}", 1)[-1]
                if tag == "Color":
                    value, opacity = (item.text or "").strip(), 1.0
                elif tag == "SolidColorBrush":
                    value, opacity = item.get("Color", ""), float(item.get("Opacity", "1"))
                else:
                    continue
                if key and re.fullmatch(r"#[0-9A-Fa-f]{6}", value):
                    entries[key] = (int(value[1:], 16), opacity)
            themes[dictionary.get(x)] = entries
    return themes


def colorset_colours(text):
    """(light, dark) 0xRRGGBB of an asset catalog colour set."""
    light = dark = None
    for entry in json.loads(text)["colors"]:
        components = entry["color"]["components"]
        rgb = 0
        for channel in ("red", "green", "blue"):
            value = components[channel]
            byte = int(value, 16) if value.lower().startswith("0x") else (
                round(float(value) * 255) if "." in value else int(value))
            rgb = rgb << 8 | byte
        appearances = entry.get("appearances", [])
        if any(a.get("appearance") == "luminosity" and a.get("value") == "dark" for a in appearances):
            dark = rgb
        elif not appearances:
            light = rgb
    return light, dark


SWIFT_RAW = re.compile(r"\.system\(size:")
CS_RAW = [re.compile(r"FontSize\s*=\s*\d"), re.compile(r"Ui\.Text\([^;]*?,\s*\d+(\.\d+)?\s*[,)]")]
SWIFT_SIZES = re.compile(r"\.system\(size:\s*([^,)]*)")
CS_SIZES = [re.compile(r"FontSize\s*=\s*([^,;}]*)"), re.compile(r"Ui\.Text\([^;]*?,\s*(\d+(?:\.\d+)?)\s*[,)]")]
NUMBER = re.compile(r"(?<![\w.])(\d+(?:\.\d+)?)(?![\w.])")


def lint(text, swift, where="<text>"):
    """Raw font sizes in a strict file, and exempt sizes under the floor, as `file:line: …` messages."""
    if "design-tokens: strict" not in text:
        return []
    raw = [SWIFT_RAW] if swift else CS_RAW
    sizes = [SWIFT_SIZES] if swift else CS_SIZES
    floor = 11 if swift else 12
    problems = []
    for number, line in enumerate(text.splitlines(), 1):
        stripped = line.lstrip()
        if stripped.startswith(("//", "*", "/*")):
            continue
        if "token-exempt" not in line:
            if any(pattern.search(line) for pattern in raw):
                problems.append(f"{where}:{number}: a raw font size; use a text style or IconSize "
                                f"(or mark the line token-exempt): {stripped}")
            continue
        if re.search(r"token-exempt:\s*icon\b", line):
            continue
        code = line.split("//", 1)[0]
        for pattern in sizes:
            for match in pattern.finditer(code):
                for value in NUMBER.findall(match.group(1)):
                    if float(value) < floor:
                        problems.append(f"{where}:{number}: size {value} is under the {floor} floor: {stripped}")
    return problems


SPACING_STRICT = "design-spacing: strict"
SPACING_EXEMPT = "spacing-exempt"
# Files that must be marked `design-spacing: strict` (WO-24, and WO-23's two); others may be marked too.
SPACING_STRICT_FILES = [
    # WO-37 split SettingsPages.swift into one file per page and the helpers they share.
    "macos/Sources/OpenTypeless/GeneralPage.swift",
    "macos/Sources/OpenTypeless/ShortcutPage.swift",
    "macos/Sources/OpenTypeless/ModePage.swift",
    "macos/Sources/OpenTypeless/ModesPage.swift",
    "macos/Sources/OpenTypeless/StylePage.swift",
    "macos/Sources/OpenTypeless/ProvidersPage.swift",
    "macos/Sources/OpenTypeless/ModelsPage.swift",
    "macos/Sources/OpenTypeless/SettingsComponents.swift",
    # WO-37: the round 9 components, both platforms.
    "macos/Sources/OpenTypeless/Components.swift",
    "windows/src/OpenTypeless/UI/Components.cs",
    "macos/Sources/OpenTypeless/AppsPage.swift",
    "macos/Sources/OpenTypeless/Onboarding.swift",
    "macos/Sources/OpenTypeless/ScratchpadWindow.swift",
    "macos/Sources/OpenTypeless/MenuPopover.swift",
    "windows/src/OpenTypeless/UI/Pages/GeneralPage.cs",
    "windows/src/OpenTypeless/UI/Pages/ShortcutPage.cs",
    "windows/src/OpenTypeless/UI/Pages/ModePages.cs",
    "windows/src/OpenTypeless/UI/Pages/DictateStrength.cs",
    "windows/src/OpenTypeless/UI/Pages/ProvidersPage.cs",
    "windows/src/OpenTypeless/UI/Pages/ModelsPage.cs",
    "windows/src/OpenTypeless/UI/Pages/StylePage.cs",
    "windows/src/OpenTypeless/UI/Pages/AppsPage.cs",
    "windows/src/OpenTypeless/UI/OnboardingWindow.cs",
    "windows/src/OpenTypeless/UI/ScratchpadWindow.cs",
    "windows/src/OpenTypeless/UI/SettingsWindow.xaml",
    "windows/src/OpenTypeless/UI/PopoverWindow.cs",
    # WO-27 (round 6): History here; Home marked by WO-25, the settings window's files by WO-26.
    "macos/Sources/OpenTypeless/HistoryPage.swift",
    "windows/src/OpenTypeless/UI/Pages/HistoryPage.cs",
    "macos/Sources/OpenTypeless/HomePage.swift",
    "windows/src/OpenTypeless/UI/Pages/HomePage.cs",
    "macos/Sources/OpenTypeless/SettingsWindow.swift",
    "windows/src/OpenTypeless/UI/SettingsPage.cs",
    "windows/src/OpenTypeless/UI/SettingsWindow.xaml.cs",
]
LITERAL = re.compile(r"-?\d+(?:\.\d+)?")
CONDITIONAL = re.compile(r"^[^?]+\?\s*(-?\d+(?:\.\d+)?)\s*:\s*(-?\d+(?:\.\d+)?)$")
# A conditional whose branches are anything (`cond ? Space.s + 5 : 0`), for the sums in it.
ANY_CONDITIONAL = re.compile(r"^[^?]+\?\s*([^?:]+?)\s*:\s*([^?:]+)$")
# A sum or difference of tokens (`Space.s`, `ScratchpadEditor.margin`, `Self.inset`) and number literals:
# `Space.s + 5`, `5 + Space.s`, `Space.XS + 1 - edge`. A literal in one is checked as a literal alone is.
SUM_TERM = r"(?:[A-Za-z_][\w.]*|\d+(?:\.\d+)?)"
SUM = re.compile(rf"^-?\s*{SUM_TERM}(?:\s*[+-]\s*{SUM_TERM})+$")
SWIFT_PADDING = re.compile(r"\.(?:padding|rowPadding)\(")
SWIFT_SPACING = re.compile(r"\bspacing:\s*")
CS_SPACING = re.compile(r"\b(?:Row|Column)?Spacing\s*=\s*")
CS_THICKNESS = re.compile(r"\b(?:Padding|Margin)\s*=\s*new\s*(?:Thickness\s*)?\(")
XAML_ATTRIBUTE = re.compile(r"\b(?:Padding|Margin|Spacing|RowSpacing|ColumnSpacing)\s*=\s*\"([^\"]*)\"")


def on_grid(value):
    """0, 1, 2 or a multiple of 4 (either sign)."""
    number = abs(float(value))
    return number in (0, 1, 2) or (number.is_integer() and int(number) % 4 == 0)


def call_arguments(text, start):
    """The top-level arguments of the call whose `(` is just before `start`, as stripped strings."""
    depth, current, arguments, i = 0, [], [], start
    while i < len(text):
        c = text[i]
        if c in "([{":
            depth += 1
        elif c in ")]}":
            if depth == 0:
                arguments.append("".join(current).strip())
                return arguments
            depth -= 1
        elif c == "," and depth == 0:
            arguments.append("".join(current).strip())
            current = []
            i += 1
            continue
        current.append(c)
        i += 1
    arguments.append("".join(current).strip())
    return arguments


def sum_literals(expression):
    """The number literals added to or taken from a token in `expression` (`Space.s + 5` gives 5); none unless it is a
    sum or difference with a token in it."""
    expression = expression.strip()
    if not SUM.fullmatch(expression) or not re.search(r"[A-Za-z_]", expression):
        return []
    return re.findall(r"(?<![\w.])\d+(?:\.\d+)?(?![\w.])", expression)


def literal_values(argument):
    """The number literals an argument gives: itself if it is one, both sides of `cond ? a : b`, or the literals added
    to or taken from a token (`Space.s + 5`, in either branch of a conditional too); else none."""
    argument = re.sub(r"^[A-Za-z_]\w*:\s*", "", argument.strip())  # a Swift label (top: 6)
    if LITERAL.fullmatch(argument):
        return [argument]
    match = CONDITIONAL.match(argument)
    if match:
        return list(match.groups())
    if (match := ANY_CONDITIONAL.match(argument)):
        return [value for branch in match.groups()
                for value in ([branch.strip()] if LITERAL.fullmatch(branch.strip()) else sum_literals(branch))]
    return sum_literals(argument)


def value_until(text, start):
    """The expression from `start` to the next top-level `,` `;` `)` `}` or `{`."""
    depth, i = 0, start
    while i < len(text):
        c = text[i]
        if c in "([":
            depth += 1
        elif c in ")]":
            if depth == 0:
                break
            depth -= 1
        elif c in ",;}{" and depth == 0:
            break
        i += 1
    return text[start:i].strip()


def spacing_values(code, swift, xaml):
    """The padding, spacing and margin literals on one line of code."""
    values = []
    if xaml:
        for match in XAML_ATTRIBUTE.finditer(code):
            parts = [p for p in re.split(r"[\s,]+", match.group(1).strip()) if p]
            if parts and all(LITERAL.fullmatch(p) for p in parts):
                values += parts
        return values
    if swift:
        for match in SWIFT_PADDING.finditer(code):
            arguments = call_arguments(code, match.end())
            for argument in arguments:
                if argument.startswith("EdgeInsets("):
                    for inner in call_arguments(argument, len("EdgeInsets(")):
                        values += literal_values(inner)
                else:
                    values += literal_values(argument)
        for match in SWIFT_SPACING.finditer(code):
            values += literal_values(value_until(code, match.end()))
        return values
    for match in CS_SPACING.finditer(code):
        values += literal_values(value_until(code, match.end()))
    for match in CS_THICKNESS.finditer(code):
        for argument in call_arguments(code, match.end()):
            values += literal_values(argument)
    return values


def lint_spacing(text, swift, where="<text>", xaml=None):
    """Padding, spacing and margin literals off the 4-pt grid in a `design-spacing: strict` file, as messages."""
    if SPACING_STRICT not in text:
        return []
    if xaml is None:
        xaml = where.endswith(".xaml")
    problems = []
    for number, line in enumerate(text.splitlines(), 1):
        stripped = line.lstrip()
        if stripped.startswith(("//", "*", "/*", "<!--")) or SPACING_EXEMPT in line:
            continue
        code = re.split(r"<!--", line)[0] if xaml else re.split(r"(?<!:)//", line)[0]
        for value in spacing_values(code, swift, xaml):
            if not on_grid(value):
                problems.append(f"{where}:{number}: spacing {value} is off the 4-pt grid; use a Space token, 0, 1, 2 "
                                f"or a multiple of 4 (or mark the line spacing-exempt: <reason>): {stripped}")
    return problems


def clipped_trims(text, where="<text>"):
    """The C# texts that ask for "…" (TextTrimming) but are put in a horizontal StackPanel (WO-191). It gives its children
    endless width, so they never trim: they're cut off mid-letter. A text with a MaxWidth of its own does trim. Read a
    method at a time (up to a brace four spaces in); TextRow lays the same line out so that the text gives way."""
    problems = []
    for method in re.split(r"\n    \}\n", text.replace("\r\n", "\n")):
        bounded = set(re.findall(r"(\w+)\.MaxWidth = ", method))
        trimmed = set(re.findall(r"(\w+)\.TextTrimming = TextTrimming\.\w+Ellipsis", method)) - bounded
        if not trimmed:
            continue
        for panel in re.finditer(r"(?:(\w+) = )?new StackPanel\s*(?:\(\)\s*)?\{", method):
            end, depth = panel.end(), 1
            while depth and end < len(method):
                depth += {"{": 1, "}": -1}.get(method[end], 0)
                end += 1
            body = method[panel.end():end]
            if "Orientation.Horizontal" not in body:
                continue
            children = re.search(r"Children = \{(.*)\}", body, re.S)
            names = set(re.findall(r"\w+", children.group(1))) if children else set()
            if panel.group(1):
                names |= set(re.findall(r"\b" + panel.group(1) + r"\.Children\.Add\((\w+)\)", method))
            problems += [f"{where}: {name} trims with an ellipsis but stands in a horizontal StackPanel, which cuts it off; "
                         f"use TextRow" for name in sorted(names & trimmed)]
    return problems


# WO-192: WinUI's own TextFillColorSecondaryBrush, (0xRRGGBB, opacity) in Light and Dark, and the grounds it stands on.
WINUI_SECONDARY = ((0x000000, 0x9E / 255), (0xFFFFFF, 0xC5 / 255))
WINUI_GROUNDS = {"Mica": (0xF3F3F3, 0x202020), "a card": (0xFBFBFB, 0x2B2B2B)}
QUIET_TEXT = 4.5


def quiet_grounds(tokens):
    """{ground: (light, dark)} under the quiet text of macOS' surfaces and of both apps' sheet pages."""
    def solid(name):
        return tokens[name][0]

    def over(name, under):
        colours, opacities = tokens[name]
        return tuple(blend(c, o, u) for c, o, u in zip(colours, opacities, solid(under)))

    return {
        "a sheet page": solid("sheet.page"), "a panel": solid("sheet.panel"), "a control": solid("sheet.controlFill"),
        "a control under the pointer": solid("sheet.controlFillHover"), "a field": solid("sheet.field"),
        "a track": solid("sheet.track"), "the canvas": solid("surface.canvas"),
        "a card": solid("surface.card"), "the sidebar": solid("surface.sidebar"),
        # The status chip, and the selected search result's path.
        "the sidebar's chip": over("tile", "surface.sidebar"), "the sidebar's selection": over("selection.soft", "surface.sidebar"),
        "Home's hero": tuple(blend(c, o, u) for c, o, u in zip(tokens["stage.tint"][0], (0.10, 0.12), solid("surface.card"))),
        "the onboarding": over("stage.tint", "surface.canvas"),
        # 4.0: the warm side of the stage, where what's said stands.
        "the stage": over("stage.tint", "sheet.panel"),
        # The menu-bar panel's cards: the text colour at 5 % on the window.
        "the panel's cards": (blend(0x000000, 0.05, 0xFFFFFF), blend(0xFFFFFF, 0.05, 0x1E1E1E)),
    }


def faint_texts(text, swift, where="<text>"):
    """The texts in the tertiary colour that aren't a placeholder or a separator, as `file:line: …` messages (WO-192).

    Swift: `.foregroundStyle(.tertiary)` whose view, the nearest `Text(`, `Image(`, `Circle(` or `Button` above it, is a
    text, and which the next lines don't hide from the pointer (a placeholder over its field) or from VoiceOver. C#: a
    `Ui.Text(…)` made in `Ui.Tertiary`."""
    problems = []
    lines = text.splitlines()
    for number, line in enumerate(lines, 1):
        if swift:
            if not re.search(r"\.tertiary\b|tertiaryLabelColor", line) or line.lstrip().startswith("//"):
                continue
            view = None
            for above in reversed(lines[max(0, number - 13):number]):
                found = re.findall(r"\b(Text|Image|Circle|Button|VoiceBars)\s*[({]", above)
                if found:
                    view = found[-1]
                    break
            hidden = any(re.search(r"allowsHitTesting\(false\)|accessibilityHidden\(true\)", after)
                         for after in lines[number - 1:number + 9])
            if view == "Text" and not hidden:
                problems.append(f"{where}:{number}: a text in the tertiary colour; use .secondary (WO-192)")
    if not swift:
        for match in re.finditer(r"Ui\.Text\([^;]*?Ui\.Tertiary", text):
            number = text.count("\n", 0, match.end()) + 1
            problems.append(f"{where}:{number}: a text in the tertiary colour; use Ui.Secondary (WO-192)")
    return problems


def dark_prompts(text, where="<text>"):
    """The fields that have a `prompt:` or a title of their own, as `file:line: …` messages (WO-204, WO-223)."""
    problems = []
    for match in re.finditer(r"\b(?:TextField|SecureField)\(", text):
        if text[text.rfind("\n", 0, match.start()) + 1:match.start()].lstrip().startswith("//"):
            continue
        arguments = list(call_arguments(text, match.end()))
        if arguments[:1] != ['""'] or any(re.match(r"prompt:", argument) for argument in arguments):
            number = text.count("\n", 0, match.start()) + 1
            problems.append(f"{where}:{number}: a field with a title or a prompt of SwiftUI's, as dark as what's typed; "
                            'TextField("", …).fieldPrompt(…) (WO-223)')
    return problems


def source_files(folder, extension):
    for directory, _, files in os.walk(folder):
        if os.sep + "obj" in directory or os.sep + "bin" in directory:
            continue
        for name in sorted(files):
            if name.endswith(extension):
                yield os.path.join(directory, name)


def read(path):
    with open(path, encoding="utf-8") as f:
        return f.read()


def relative(path):
    return os.path.relpath(path, ROOT)


class RepositoryTokens(unittest.TestCase):
    """The repository's own tokens and sources."""

    @classmethod
    def setUpClass(cls):
        cls.swift = parse_tokens(read(SWIFT_TOKENS), relative(SWIFT_TOKENS))
        cls.cs = parse_tokens(read(CS_TOKENS), relative(CS_TOKENS))

    def test_every_token_is_defined_on_both_platforms(self):
        for platform, tokens in (("macOS", self.swift), ("Windows", self.cs)):
            missing = (REQUIRED_TOKENS | REQUIRED_PLATFORM_TOKENS[platform]) - set(tokens)
            self.assertFalse(missing, f"{platform} lacks the tokens {sorted(missing)}")

    def test_hues_keep_clear_of_the_states_and_carry_white(self):
        # Equal on both platforms (test_both_platforms_have_the_same_values), so macOS' values stand for both.
        hues = {}
        for name in (*PAGE_HUES, *MONOGRAM_HUES):
            colours, opacities = self.swift[name]
            self.assertEqual(1, len(colours), f"{name} should be one colour in both modes")
            self.assertEqual((1.0,), opacities, f"{name} should be opaque")
            hues[name] = colours[0]
        problems = hue_problems(hues)
        self.assertFalse(problems, "\n".join(problems))

    def test_lifted_hues_keep_their_hue_and_stand_off_the_dark_card(self):
        # Round 9b judge: as glyphs on a dark card the page hues measured 2–3:1 (1.8–2.1:1 on an "on" tile).
        on_tile = blend(*DARK_ON_TILE)
        problems = []
        for base_name, name in zip(PAGE_HUES, PAGE_HUES_DARK):
            colours, opacities = self.swift[name]
            self.assertEqual(1, len(colours), f"{name} should be one colour")
            self.assertEqual((1.0,), opacities, f"{name} should be opaque")
            lifted, base = colours[0], self.swift[base_name][0][0]
            if hsv(base)[1] >= GREY_SATURATION:
                turn = abs(hsv(lifted)[0] - hsv(base)[0]) % 360
                if min(turn, 360 - turn) > LIFTED_HUE_TURN:
                    problems.append(f"{name} #{lifted:06X} turns {min(turn, 360 - turn):.0f}° from {base_name} #{base:06X}")
            if luminance(lifted) <= luminance(base):
                problems.append(f"{name} #{lifted:06X} isn't lighter than {base_name} #{base:06X}")
            for where, card in DARK_GLYPH_CARDS.items():
                if contrast(lifted, card) < 4.5:
                    problems.append(f"{name} #{lifted:06X}: {contrast(lifted, card):.2f}:1 on {where} #{card:06X}, under 4.5:1")
            if contrast(lifted, on_tile) < 3.0:
                problems.append(f"{name} #{lifted:06X}: {contrast(lifted, on_tile):.2f}:1 on an on tile #{on_tile:06X}, under 3:1")
        self.assertFalse(problems, "\n".join(problems))

    def test_quiet_text_reads_on_every_ground(self):
        # WO-192: #6B6B6B and #9A9A9A were 4.05:1 on the sidebar's chip and 3.9:1 on Home's hero in Dark.
        quiet = self.swift["sheet.secondary"][0]
        problems = []
        for ground, colours in quiet_grounds(self.swift).items():
            for mode, text, under in zip(("Light", "Dark"), quiet, colours):
                if contrast(text, under) < QUIET_TEXT:
                    problems.append(f"sheet.secondary #{text:06X} is {contrast(text, under):.2f}:1 on {ground} #{under:06X} in {mode}")
        # 4.0: a line that warns stands under a row or a result ("Name taken"): #A87E00 was 3.7:1 on a panel.
        warning = self.swift["warning"][0]
        for name in ("sheet.panel", "sheet.page", "sheet.controlFill"):
            for mode, text, under in zip(("Light", "Dark"), warning, self.swift[name][0]):
                if contrast(text, under) < QUIET_TEXT:
                    problems.append(f"warning #{text:06X} is {contrast(text, under):.2f}:1 on {name} #{under:06X} in {mode}")
        for ground, colours in WINUI_GROUNDS.items():
            for mode, (text, opacity), under in zip(("Light", "Dark"), WINUI_SECONDARY, colours):
                if contrast(blend(text, opacity, under), under) < QUIET_TEXT:
                    problems.append(f"WinUI's secondary text on {ground} in {mode}")
        for name, tokens in (("macOS", self.swift), ("Windows", self.cs)):
            fill = tokens["hud.fill"][0][0]
            (text,), (opacity,) = tokens["hud.textSecondary"]
            if contrast(blend(text, opacity, fill), fill) < QUIET_TEXT:
                problems.append(f"hud.textSecondary on hud.fill on {name}")
        self.assertFalse(problems, "\n".join(problems))

    def test_prompts_read_in_every_field(self):
        # A search field is a tint of what it stands on: on a Dark panel #96969C was 4.54:1 by these numbers and 4.2:1 as
        # an Intel Mac draws it (check_snapshots.py's PROMPT_MIN is 4.5), so Dark has a tenth to spare.
        problems = []
        prompts, (tints, opacities) = self.swift["sheet.prompt"][0], self.swift["sheet.search"]
        for index, (mode, least) in enumerate((("Light", 4.5), ("Dark", 4.95))):
            grounds = {"a field": self.swift["sheet.field"][0][index]}
            for name in ("sheet.page", "sheet.panel"):
                grounds[f"a search field on {name}"] = blend(tints[index], opacities[index], self.swift[name][0][index])
            for where, under in grounds.items():
                if not least <= contrast(prompts[index], under) <= 6.5:
                    problems.append(f"sheet.prompt #{prompts[index]:06X} is {contrast(prompts[index], under):.2f}:1 in {where} "
                                    f"in {mode}, not {least} to 6.5")
        self.assertFalse(problems, "\n".join(problems))

    def test_what_cleanup_changed_reads_on_its_tint(self):
        # History: the dropped words on their tint and the written ones on theirs, in the box they stand in.
        problems = []
        for index, mode in enumerate(("Light", "Dark")):
            box = self.swift["sheet.controlFill"][0][index]
            for letters, tint in (("change.dropped", "change.droppedTint"), ("sheet.primary", "change.writtenTint")):
                colours, opacities = self.swift[tint]
                ratio = contrast(self.swift[letters][0][index], blend(colours[index], opacities[index], box))
                if ratio < 4.5:
                    problems.append(f"{letters} on {tint} is {ratio:.2f}:1 in {mode}")
        self.assertFalse(problems, "\n".join(problems))

    def test_tertiary_is_for_decoration_and_placeholders(self):
        problems = []
        for folder, extension, swift in ((SWIFT_SOURCES, ".swift", True), (CS_SOURCES, ".cs", False)):
            for path in source_files(folder, extension):
                problems += faint_texts(read(path), swift, relative(path))
        self.assertFalse(problems, "\n".join(problems))

    def test_prompts_are_quieter_than_what_is_typed(self):
        problems, prompts = [], 0
        for path in source_files(SWIFT_SOURCES, ".swift"):
            text = read(path)
            prompts += len(re.findall(r"\.fieldPrompt\(|\bFieldPrompt\(", text))
            problems += dark_prompts(text, relative(path))
        self.assertFalse(problems, "\n".join(problems))
        self.assertGreaterEqual(prompts, 18)

    def test_macos_quiet_text_is_the_tokens(self):
        # The system's `.secondary` is 3.95:1 on white: it's the token's only where the page sets it (sheet pages, History).
        problems = []
        for name in ("Components", "DesignSystem", "HomePage", "KeptVersionsSheet", "MenuPopover", "Onboarding",
                     "ScratchpadWindow", "SettingsWindow"):
            path = os.path.join(SWIFT_SOURCES, name + ".swift")
            for number, line in enumerate(read(path).splitlines(), 1):
                if ".foregroundStyle(.secondary)" in line and not line.lstrip().startswith("//"):
                    problems.append(f"{relative(path)}:{number}: the system's secondary; use Sheet.secondary (WO-192)")
        self.assertFalse(problems, "\n".join(problems))

    def test_macos_sidebar_is_one_step_under_the_canvas(self):
        # WO-43's opaque sidebar; the round 9b judge: in Light a single step under the canvas, so the sidebar, the canvas
        # and the white cards read as two greys, not three. Dark stays the deliberate darker panel.
        canvas, sidebar = self.swift["surface.canvas"][0], self.swift["surface.sidebar"][0]
        for mode in (0, 1):
            self.assertLess(luminance(sidebar[mode]), luminance(canvas[mode]),
                            f"the sidebar #{sidebar[mode]:06X} should be darker than the canvas #{canvas[mode]:06X}")
        self.assertLessEqual(contrast(sidebar[0], canvas[0]), 1.06,
                             f"Light: the sidebar #{sidebar[0]:06X} should be a single step under the canvas #{canvas[0]:06X}")

    def test_macos_cards_stand_off_the_canvas(self):
        # Round 9: a raised white card on a grey canvas in Light mode (Windows' own look), a lighter card in Dark.
        canvas, card = self.swift["surface.canvas"][0], self.swift["surface.card"][0]
        for mode in (0, 1):
            self.assertGreater(luminance(card[mode]), luminance(canvas[mode]),
                               f"the card #{card[mode]:06X} should be lighter than the canvas #{canvas[mode]:06X}")
        self.assertEqual(0xFFFFFF, card[0], "surface.card in Light should be white")
        self.assertEqual((0.05, 0.0), self.swift["shadow.card"][1], "shadow.card: black at 5 % in Light, none in Dark")

    def test_both_platforms_have_the_same_values(self):
        problems = compare_tokens(self.swift, self.cs)
        self.assertFalse(problems, "\n".join(problems))

    def test_app_xaml_brand_brushes_and_accent_are_the_tokens(self):
        themes = parse_xaml_themes(read(APP_XAML))
        self.assertEqual({"Light", "Dark"}, set(themes), "App.xaml needs Light and Dark theme dictionaries (no HighContrast)")
        problems = []
        for theme, index in (("Light", 0), ("Dark", 1)):
            entries = themes[theme]
            for key, token in XAML_BRAND_BRUSHES.items():
                expected = self.cs[token][0][index]
                if entries.get(key, (None,))[0] != expected:
                    problems.append(f"App.xaml {theme} {key} should be #{expected:06X} ({token})")
            ink = self.cs["ink"][0][index]
            # WinUI's AccentFillColorDefaultBrush reads Dark1 in Light and Light2 in Dark.
            ramp = "SystemAccentColorDark1" if theme == "Light" else "SystemAccentColorLight2"
            for key in (ramp, "SystemAccentColor", "AccentFillColorDefaultBrush"):
                if entries.get(key, (None,))[0] != ink:
                    problems.append(f"App.xaml {theme} {key} should be ink #{ink:06X}")
        self.assertFalse(problems, "\n".join(problems))

    def test_macos_accent_colour_is_accent_system(self):
        light, dark = colorset_colours(read(ACCENT_COLORSET))
        self.assertEqual(self.swift["accent.system"][0], (light, dark),
                         "AccentColor.colorset should be accent.system (light, dark)")
        # Ink in Light mode, as on Windows; only the Dark value is the system accent's own.
        self.assertEqual(self.swift["accent.system"][0][0], self.swift["ink"][0][0], "accent.system in Light should be ink")

    def test_macos_switch_reads_as_on(self):
        # WO-37: an ink track with an onInk knob (as a Windows switch), drawn by the app so it stays ink while the window
        # is inactive. "On" stands 3:1 off the card and the canvas in both modes (a non-text control), clearly apart from
        # "off" (the faint track over the card), and the knob 3:1 on the track.
        on = self.swift["switch.on"][0]
        self.assertEqual(on, self.swift["ink"][0], "switch.on should be ink in both modes")
        knob = self.swift["onInk"][0]
        (off_colours, off_opacities) = self.swift["switch.off"]
        for mode, name in ((0, "Light"), (1, "Dark")):
            for surface in ("surface.card", "surface.canvas"):
                under = self.swift[surface][0][mode]
                self.assertGreaterEqual(contrast(on[mode], under), 3.0, f"{name}: switch.on on {surface}")
            card = self.swift["surface.card"][0][mode]
            off = blend(off_colours[mode], off_opacities[mode], card)
            self.assertGreaterEqual(contrast(on[mode], off), 3.0, f"{name}: on #{on[mode]:06X} against off #{off:06X}")
            self.assertGreaterEqual(contrast(knob[mode], on[mode]), 3.0, f"{name}: the knob on the track")
        # Dark "on" is far lighter than the dim accent AppKit drew it in before.
        self.assertGreater(luminance(on[1]), luminance(self.swift["accent.system"][0][1]) * 1.5)
        self.assertGreaterEqual(contrast(on[1], MACOS_DARK_FORM_ROW), 4.5, "Dark switch.on on a form row")

    def test_macos_accent_carries_white(self):
        light, dark = self.swift["accent.system"][0]
        white = 0xFFFFFF
        # The selected sidebar row's label and symbol, and a default button's title, are white on the accent.
        self.assertGreaterEqual(contrast(white, light), 4.5, f"white on #{light:06X}")
        self.assertGreaterEqual(contrast(white, dark), 4.5, f"white on #{dark:06X}")
        # An "on" switch track in Dark mode is a non-text control: 3:1 against what it sits on.
        self.assertGreaterEqual(contrast(dark, MACOS_DARK_FORM_ROW), 3.0, f"#{dark:06X} on a form row")
        self.assertGreaterEqual(contrast(dark, MACOS_DARK_WINDOW), 3.0, f"#{dark:06X} on the window")

    def test_heat_ramp_stays_amber_in_the_dark(self):
        # Equal on both platforms (test_both_platforms_have_the_same_values), so macOS' values stand for both.
        levels = tuple(self.swift[name][0][1] for name in HEAT_LEVELS)
        for name in HEAT_LEVELS:
            self.assertEqual((1.0, 1.0), self.swift[name][1], f"{name} should be opaque")
        problems = dark_heat_problems(levels, self.swift["voiceFill"][0][1], DARK_CARDS)
        self.assertFalse(problems, "\n".join(problems))

    def test_heat_ramp_looks_as_before_in_light(self):
        fill = self.swift["voiceFill"][0][0]
        problems = []
        for name, opacity in zip(HEAT_LEVELS, HEAT_OPACITIES):
            token = self.swift[name][0][0]
            for platform, card in LIGHT_CARDS.items():
                before = blend(fill, opacity, card)
                if max(abs((token >> shift & 0xFF) - (before >> shift & 0xFF)) for shift in (16, 8, 0)) > 2:
                    problems.append(f"{name} #{token:06X} is more than 2 off #{before:06X}, voiceFill at {opacity:g} "
                                    f"on the {platform} card")
        self.assertFalse(problems, "\n".join(problems))

    def test_both_platforms_have_the_same_numbers(self):
        swift = parse_metrics(read(SWIFT_TOKENS), relative(SWIFT_TOKENS))
        cs = parse_metrics(read(CS_TOKENS), relative(CS_TOKENS))
        problems = compare_metrics(swift, cs)
        self.assertFalse(problems, "\n".join(problems))
        # No text under the floor: 11 pt on macOS, 12 px on Windows.
        self.assertGreaterEqual(swift["text.caption"], 11)
        self.assertGreaterEqual(cs["text.caption"], 12)

    def test_strict_files_have_no_raw_font_sizes(self):
        problems, strict = [], 0
        for folder, extension, swift in ((SWIFT_SOURCES, ".swift", True), (CS_SOURCES, ".cs", False)):
            for path in source_files(folder, extension):
                text = read(path)
                strict += "design-tokens: strict" in text
                problems += lint(text, swift, relative(path))
        self.assertGreaterEqual(strict, 2, "both DesignSystem files should be marked design-tokens: strict")
        self.assertFalse(problems, "\n".join(problems))

    def test_spacing_strict_files_are_marked(self):
        unmarked = [path for path in SPACING_STRICT_FILES
                    if SPACING_STRICT not in read(os.path.join(ROOT, *path.split("/")))]
        self.assertFalse(unmarked, f"these files should be marked {SPACING_STRICT}: {unmarked}")

    def test_strict_files_keep_spacing_on_the_grid(self):
        problems = []
        for folder, extension, swift in ((SWIFT_SOURCES, ".swift", True), (CS_SOURCES, ".cs", False),
                                         (CS_SOURCES, ".xaml", False)):
            for path in source_files(folder, extension):
                problems += lint_spacing(read(path), swift, relative(path))
        self.assertFalse(problems, "\n".join(problems))

    def test_trimmed_text_is_not_in_a_horizontal_stack(self):
        problems = []
        for path in source_files(CS_SOURCES, ".cs"):
            problems += clipped_trims(read(path), relative(path))
        self.assertFalse(problems, "\n".join(problems))


class Parser(unittest.TestCase):
    """The checks themselves, on small samples."""

    def test_finds_a_trimmed_text_in_a_horizontal_stack(self):
        def method(panel, extra=""):
            return ("    Element Row()\n    {\n        text.TextTrimming = TextTrimming.CharacterEllipsis;\n"
                    f"{extra}        {panel}\n    }}\n")
        inline = "return new StackPanel { Orientation = Orientation.Horizontal, Children = { Icon(a, new B { C = 1 }), text } };"
        added = "var row = new StackPanel { Orientation = Orientation.Horizontal };\n        row.Children.Add(text);"
        self.assertEqual(1, len(clipped_trims(method(inline))))
        self.assertEqual(1, len(clipped_trims(method(added))))
        # Bounded by itself, in a vertical stack, or in another method: fine.
        self.assertEqual([], clipped_trims(method(inline, "        text.MaxWidth = 240;\n")))
        self.assertEqual([], clipped_trims(method("return new StackPanel { Children = { text } };")))
        self.assertEqual([], clipped_trims(method("return text;") + "    Other()\n    {\n        " + inline + "\n    }\n"))

    def test_finds_a_faint_text(self):
        faint = 'Text(when)\n    .textStyle(.caption)\n    .foregroundStyle(.tertiary)\n'
        self.assertEqual(1, len(faint_texts(faint, True)))
        # A placeholder over its field, a separator VoiceOver skips, and a glyph: fine.
        self.assertEqual([], faint_texts(faint + "    .allowsHitTesting(false)\n", True))
        self.assertEqual([], faint_texts('Text("·").foregroundStyle(.tertiary).accessibilityHidden(true)\n', True))
        self.assertEqual([], faint_texts('Text(a)\nImage(systemName: "x")\n    .foregroundStyle(.tertiary)\n', True))
        self.assertEqual(1, len(faint_texts("var a = Ui.Text(L(x, y),\n    TextRole.Caption, Ui.Tertiary);\n", False)))
        self.assertEqual([], faint_texts("var a = Ui.Text(b, TextRole.Caption);\nvar c = Ui.Icon(d, Ui.Tertiary);\n", False))

    def test_finds_a_prompt_as_dark_as_text(self):
        field = 'TextField("", text: $a%s)\n    .sheetField()\n'
        self.assertEqual([], dark_prompts(field % ""))
        self.assertEqual([], dark_prompts('/// `TextField(title, text: a)`\nTextField("", text: $a)\n    .fieldPrompt(b, isEmpty: a.isEmpty)\n'))
        # Its colour is asked for, and not drawn.
        self.assertEqual(1, len(dark_prompts(field % ', prompt: Text(L("b", "c (d)")).foregroundStyle(Sheet.secondary)')))
        self.assertEqual(1, len(dark_prompts(field % ', prompt: Text("$")')))
        self.assertEqual(1, len(dark_prompts('TextField(L("a", "b"), text: $c)\n')))
        self.assertEqual(1, len(dark_prompts('SecureField(a, text: Binding(\n    get: { b }, set: { c($0) }\n), prompt: Text(d))\n')))
        self.assertEqual(1, len(dark_prompts(field % ', prompt: Text("$").foregroundStyle(.tertiary)')))

    def test_reads_swift_and_csharp_token_lines(self):
        swift = parse_tokens("""
    static let ink = Color.dynamic(light: 0x2C2C30, dark: 0xE6E6EA) // token: ink
    static let fill = Color(hex: 0x18181B, opacity: 0.94) // token: hud.fill
    static let voice = Color(hex: 0xFFB020) // token: hud.voice
    static let border = Color.dynamic(light: 0x000000, dark: 0xFFFFFF, lightOpacity: 0.12, darkOpacity: 0.10) // token: keycap.border
    // A comment that mentions // token: nothing
""")
        self.assertEqual(((0x2C2C30, 0xE6E6EA), (1.0, 1.0)), swift["ink"])
        self.assertEqual(((0x18181B,), (0.94,)), swift["hud.fill"])
        self.assertEqual(((0xFFB020,), (1.0,)), swift["hud.voice"])
        self.assertEqual(((0x000000, 0xFFFFFF), (0.12, 0.10)), swift["keycap.border"])
        self.assertNotIn("nothing", swift)
        cs = parse_tokens("""
    public static readonly (uint Light, uint Dark) Ink = (0x2C2C30, 0xE6E6EA); // token: ink
    public static readonly (uint Rgb, double Opacity) Fill = (0x18181B, 1.0); // token: hud.fill
    public static readonly (uint Rgb, double Opacity) Voice = (0xFFB020, 1.0); // token: hud.voice
    public static readonly (uint Light, double LightOpacity, uint Dark, double DarkOpacity) Border = (0x000000, 0.12, 0xFFFFFF, 0.10); // token: keycap.border
""")
        self.assertEqual([], compare_tokens(swift, cs))

    def test_finds_differences(self):
        swift = parse_tokens("static let ink = Color.dynamic(light: 0x2C2C30, dark: 0xE6E6EA) // token: ink\n"
                             "static let caret = Color(hex: 0xFF3B5C, opacity: 0.5) // token: hud.caret\n"
                             "static let extra = Color(hex: 0x000000) // token: extra\n")
        cs = parse_tokens("Ink = (0x2C2C30, 0xE6E6EB); // token: ink\n"
                          "Caret = (0xFF3B5C, 1.0); // token: hud.caret\n")
        problems = compare_tokens(swift, cs)
        self.assertEqual(3, len(problems), problems)
        self.assertTrue(any("ink" in p and "#E6E6EB" in p for p in problems))
        self.assertTrue(any("hud.caret" in p and "opacity" in p for p in problems))
        self.assertTrue(any("extra" in p and "not on Windows" in p for p in problems))

    def test_a_platform_only_token_is_on_its_platform_alone(self):
        swift = parse_tokens("static let systemAccent = Color.dynamic(light: 0x2C2C30, dark: 0x757579) // token: accent.system\n")
        self.assertEqual([], compare_tokens(swift, {}))
        problems = compare_tokens(swift, parse_tokens("A = (0x2C2C30, 0x757579); // token: accent.system\n"))
        self.assertEqual(1, len(problems), problems)
        self.assertIn("macOS-only", problems[0])
        # Any other token still has to be on both.
        self.assertEqual(1, len(compare_tokens(parse_tokens("A = (0x000000); // token: other\n"), {})))

    def test_contrast_ratios(self):
        self.assertAlmostEqual(21.0, contrast(0xFFFFFF, 0x000000), places=2)
        self.assertAlmostEqual(1.0, contrast(0x757579, 0x757579), places=6)
        # The figures the work order gives for #757579, and the reason ink can't be the dark accent.
        self.assertAlmostEqual(4.59, contrast(0xFFFFFF, 0x757579), places=2)
        self.assertAlmostEqual(3.04, contrast(0x757579, 0x2C2C2E), delta=0.01)
        self.assertLess(contrast(0xFFFFFF, 0xE6E6EA), 1.3)

    def test_dark_heat_ramp_rules(self):
        top = 0xFFB020
        # The ramp before WO-25, voiceFill faded over the macOS card; CI measured #6C552A, #966F27 and #CB9024.
        # The grey cards it was measured on (WO-25).
        cards = {"macOS": 0x2E2E2E, "Windows": 0x2B2B2B}
        faded = tuple(blend(top, opacity, cards["macOS"]) for opacity in HEAT_OPACITIES)
        for rgb, measured in zip(faded, (0x6C552A, 0x966F27, 0xCB9024)):
            self.assertLessEqual(max(abs((rgb >> k & 0xFF) - (measured >> k & 0xFF)) for k in (16, 8, 0)), 1)
        problems = dark_heat_problems(faded, top, cards)
        self.assertTrue(any("heat.1" in p and "saturation" in p for p in problems), problems)
        self.assertTrue(any("heat.2" in p and "saturation" in p for p in problems), problems)
        self.assertTrue(any("heat.3" in p and "saturation" in p for p in problems), problems)
        # A good ramp passes; each rule fails on its own.
        good = (0xA75C0D, 0xC07613, 0xDB931A)
        self.assertEqual([], dark_heat_problems(good, top, cards))
        self.assertIn("hue", " ".join(dark_heat_problems((0xA73A0D, *good[1:]), top, cards)))
        self.assertIn("1.8:1", " ".join(dark_heat_problems((0x5A320A, *good[1:]), top, cards)))
        flat = (good[0], 0xAD6A11, good[2])
        self.assertIn("isn't 1.3:1 above heat.1", " ".join(dark_heat_problems(flat, top, cards)))
        self.assertIn("voiceFill", " ".join(dark_heat_problems((*good[:2], 0xF0A21E), top, cards)))

    def test_hue_rules(self):
        self.assertEqual([], hue_problems({"hue.ok": 0x2D6CD8, "hue.grey": 0x6B6B70}))
        # Too near amber (an orange), too near crimson (a red-pink), and too light to carry white.
        problems = hue_problems({"hue.orange": 0xB8560A, "hue.pink": 0xC2185B, "hue.pale": 0x8FB3E8})
        self.assertTrue(any("hue.orange" in p and "amber" in p for p in problems), problems)
        self.assertTrue(any("hue.pink" in p and "crimson" in p for p in problems), problems)
        self.assertTrue(any("hue.pale" in p and "white" in p for p in problems), problems)
        # A grey near amber's hue is exempt from the distance rule.
        self.assertEqual([], hue_problems({"hue.warmgrey": 0x6E6A66}))

    def test_hud_fill_opacity_may_differ(self):
        swift = parse_tokens("static let fill = Color(hex: 0x18181B, opacity: 0.94) // token: hud.fill\n")
        self.assertEqual([], compare_tokens(swift, parse_tokens("Fill = (0x18181B, 1.0); // token: hud.fill\n")))
        self.assertEqual(1, len(compare_tokens(swift, parse_tokens("Fill = (0x18181C, 0.94); // token: hud.fill\n"))))

    def test_rejects_malformed_token_lines(self):
        with self.assertRaises(TokenError):
            parse_tokens("static let ink = Color.primary // token: ink\n")
        with self.assertRaises(TokenError):
            parse_tokens("Border = (0x000000, 0.12, 0xFFFFFF); // token: keycap.border\n")
        with self.assertRaises(TokenError):
            parse_tokens("A = (0x000000); // token: a\nB = (0x000000); // token: a\n")

    def test_reads_app_xaml_theme_dictionaries(self):
        themes = parse_xaml_themes("""<Application xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
            xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"><Application.Resources><ResourceDictionary>
            <ResourceDictionary.ThemeDictionaries>
              <ResourceDictionary x:Key="Light">
                <SolidColorBrush x:Key="BrandInkBrush" Color="#2C2C30" />
                <SolidColorBrush x:Key="AccentFillColorSecondaryBrush" Color="#2C2C30" Opacity="0.9" />
                <Color x:Key="SystemAccentColorDark1">#2C2C30</Color>
              </ResourceDictionary>
              <ResourceDictionary x:Key="Dark"><Color x:Key="SystemAccentColorLight2">#E6E6EA</Color></ResourceDictionary>
            </ResourceDictionary.ThemeDictionaries></ResourceDictionary></Application.Resources></Application>""")
        self.assertEqual((0x2C2C30, 1.0), themes["Light"]["BrandInkBrush"])
        self.assertEqual((0x2C2C30, 0.9), themes["Light"]["AccentFillColorSecondaryBrush"])
        self.assertEqual((0x2C2C30, 1.0), themes["Light"]["SystemAccentColorDark1"])
        self.assertEqual((0xE6E6EA, 1.0), themes["Dark"]["SystemAccentColorLight2"])

    def test_reads_colour_sets_in_hex_or_fractions(self):
        text = json.dumps({"colors": [
            {"idiom": "universal", "color": {"color-space": "srgb", "components": {"red": "0x2C", "green": "0x2C", "blue": "0x30", "alpha": "1.000"}}},
            {"idiom": "universal", "appearances": [{"appearance": "luminosity", "value": "dark"}],
             "color": {"color-space": "srgb", "components": {"red": "0.902", "green": "0.902", "blue": "0.918", "alpha": "1.000"}}},
        ]})
        self.assertEqual((0x2C2C30, 0xE6E6EA), colorset_colours(text))

    def test_reads_and_compares_metrics(self):
        swift = parse_metrics("""
    static let xs: CGFloat = 4 // metric: space.xs
        case .title2: return 20 // metric: text.title2
        case .headline, .body: return 13 // metric: text.headline, text.body
    static let quick = Animation.easeOut(duration: 0.12) // metric: motion.quick
    static let banner: CGFloat = 12 // metric: radius.banner
    // static let s: CGFloat = 8 // metric: space.s
""")
        self.assertEqual({"space.xs": 4, "text.title2": 20, "text.headline": 13, "text.body": 13, "motion.quick": 0.12,
                          "radius.banner": 12}, swift)
        cs = parse_metrics("""
    public const double XS = 4; // metric: space.xs
            TextRole.Title2 => 20, // metric: text.title2
            TextRole.Headline or TextRole.Body => 14, // metric: text.headline, text.body
    public static readonly TimeSpan Quick = TimeSpan.FromMilliseconds(83); // metric: motion.quick
""")
        self.assertEqual({"space.xs": 4, "text.title2": 20, "text.headline": 14, "text.body": 14, "motion.quick": 0.083}, cs)
        problems = [p for p in compare_metrics(swift, cs) if "lacks" not in p]
        self.assertEqual([], problems)
        # An undocumented difference, a documented one that changed, and a platform-only number on the other platform.
        cs["space.xs"], cs["text.body"], cs["radius.banner"] = 6, 15, 12
        problems = [p for p in compare_metrics(swift, cs) if "lacks" not in p]
        self.assertEqual(3, len(problems), problems)
        self.assertTrue(any("space.xs" in p for p in problems))
        self.assertTrue(any("text.body" in p and "documented" in p for p in problems))
        self.assertTrue(any("radius.banner" in p and "macOS-only" in p for p in problems))
        with self.assertRaises(TokenError):
            parse_metrics("static let a = b // metric: space.xs\n")

    def test_lint_flags_raw_sizes_only_in_strict_files(self):
        swift = "// design-tokens: strict\n" \
                "Text(a).font(.system(size: 12))\n" \
                "Text(b).textStyle(.body)\n" \
                ".font(.system(size: large ? 17 : 12, weight: .semibold)) // token-exempt: keycap glyph\n" \
                "/// Docs may say .system(size: 9) in a comment\n"
        problems = lint(swift, True, "A.swift")
        self.assertEqual(1, len(problems), problems)
        self.assertTrue(problems[0].startswith("A.swift:2:"))
        self.assertEqual([], lint(swift.replace("design-tokens: strict", ""), True))

        cs = "// design-tokens: strict\n" \
             "var a = Ui.Text(\"x\", 12.5, wrap: true);\n" \
             "var b = new TextBlock { FontSize = 13 };\n" \
             "var c = Ui.Text(\"x\", TextRole.Body);\n" \
             "var d = Ui.Icon(Glyphs.Help, IconSize.Regular);\n" \
             "var e = Ui.Text(L(\"一\", \"one\"), 14);\n"
        problems = lint(cs, False, "B.cs")
        self.assertEqual(["B.cs:2", "B.cs:3", "B.cs:6"], [p.split(": ", 1)[0] for p in problems])

    def test_floor_applies_to_exempt_lines_except_icons(self):
        swift = "// design-tokens: strict\n" \
                ".font(.system(size: 10)) // token-exempt: legend\n" \
                ".font(.system(size: 9)) // token-exempt: icon\n" \
                ".font(.system(size: large ? 17 : 12)) // token-exempt: keycap glyph\n"
        problems = lint(swift, True, "A.swift")
        self.assertEqual(1, len(problems), problems)
        self.assertIn("A.swift:2:", problems[0])
        cs = "// design-tokens: strict\n" \
             "FontSize = _large ? 17 : 11, // token-exempt: keycap glyph\n" \
             "FontSize = 12, // token-exempt: keycap glyph\n"
        problems = lint(cs, False, "B.cs")
        self.assertEqual(1, len(problems), problems)
        self.assertIn("B.cs:2:", problems[0])

    def test_spacing_lint_flags_off_grid_literals(self):
        swift = "// design-spacing: strict\n" \
                "Text(a).padding(7)\n" \
                "VStack(alignment: .leading, spacing: 10) {\n" \
                ".padding(.horizontal, 14)\n" \
                ".padding(EdgeInsets(top: 6, leading: 12, bottom: 6, trailing: 12))\n" \
                ".padding(.vertical, inForm ? 1 : 9)\n" \
                "HStack(spacing: Space.s) {\n" \
                ".padding(Space.m).padding(.top, 2).padding(0).padding(16)\n" \
                "VStack(spacing: 1) {\n" \
                ".padding(.leading, 5) // spacing-exempt: centred under the symbol\n" \
                ".padding(.horizontal, Space.l + 1)\n" \
                "/// A comment may say .padding(7)\n" \
                ".frame(width: 14, height: 9)\n" \
                ".rowPadding(.horizontal, 14).rowPadding(.vertical, Space.s)\n"
        problems = lint_spacing(swift, True, "A.swift")
        self.assertEqual(["A.swift:2", "A.swift:3", "A.swift:4", "A.swift:5", "A.swift:5", "A.swift:6", "A.swift:14"],
                         [p.split(": ", 1)[0] for p in problems])
        self.assertTrue(any("spacing 9 " in p for p in problems), problems)
        self.assertEqual([], lint_spacing(swift.replace(SPACING_STRICT, ""), True))

        cs = "// design-spacing: strict\n" \
             "var a = new Grid { Padding = new Thickness(14, 9, 14, 9) };\n" \
             "var b = new StackPanel { Spacing = 6 };\n" \
             "var c = new Grid { RowSpacing = 10, ColumnSpacing = Space.S };\n" \
             "var d = new Border { Margin = new Thickness(0, Space.S, 0, 0), Padding = new Thickness(Space.M) };\n" \
             "var e = new Border { BorderThickness = new Thickness(1, 1, 0, 0), Padding = new Thickness(0, 2, 0, 1) };\n" \
             "var f = new StackPanel { Spacing = 5 }; // spacing-exempt: the system control's own metric\n" \
             "var g = new Grid { Margin = new(18, 0, 0, 0) };\n" \
             "var h = new StackPanel { Spacing = compact ? 4 : 6 };\n" \
             "var i = new Border { Width = 14, Height = 7, CornerRadius = new CornerRadius(5) };\n"
        problems = lint_spacing(cs, False, "B.cs")
        self.assertEqual(["B.cs:2", "B.cs:2", "B.cs:2", "B.cs:2", "B.cs:3", "B.cs:4", "B.cs:8", "B.cs:9"],
                         [p.split(": ", 1)[0] for p in problems])

        xaml = "<!-- design-spacing: strict -->\n" \
               "<TextBlock Margin=\"0,6,0,0\" />\n" \
               "<StackPanel Orientation=\"Horizontal\" Spacing=\"10\" Padding=\"16 8\">\n" \
               "<Grid Margin=\"{StaticResource NavigationViewContentMargin}\" Padding=\"0,0,0,2\" />\n" \
               "<Grid Margin=\"5\" /> <!-- spacing-exempt: the caption buttons' inset -->\n" \
               "<!-- <Grid Margin=\"7\" /> -->\n"
        problems = lint_spacing(xaml, False, "C.xaml")
        self.assertEqual(["C.xaml:2", "C.xaml:3"], [p.split(": ", 1)[0] for p in problems])

    def test_spacing_lint_flags_a_token_plus_an_off_grid_literal(self):
        # WO-24 should-fix 1: `Space.s + 5` is 13, off the grid, though no literal stands alone.
        swift = "// design-spacing: strict\n" \
                ".padding(.horizontal, Space.s + 5)\n" \
                ".padding(.leading, ScratchpadEditor.margin + 5).padding(.top, Space.s)\n" \
                "VStack(spacing: Space.m - 6) {\n" \
                ".padding(.vertical, compact ? Space.xs + 3 : Space.s)\n" \
                ".padding(EdgeInsets(top: 3 + Space.xs, leading: Space.l, bottom: 0, trailing: 0))\n" \
                ".padding(.horizontal, Space.l + 1).padding(.vertical, Space.s - 2).padding(Space.xs + 8)\n" \
                ".padding(.horizontal, Space.l + Space.xs).padding(.top, -Space.s).padding(.leading, Space.m + 0)\n" \
                ".padding(.leading, Space.s + 5) // spacing-exempt: lines up with the text view's first character\n" \
                ".padding(.leading, CGFloat(depth) * 12 + 4)\n"
        problems = lint_spacing(swift, True, "A.swift")
        self.assertEqual(["A.swift:2", "A.swift:3", "A.swift:4", "A.swift:5", "A.swift:6"],
                         [p.split(": ", 1)[0] for p in problems])
        self.assertTrue(all("spacing 5 " in p for p in problems[:2]), problems)
        self.assertIn("spacing 6 ", problems[2])
        self.assertIn("spacing 3 ", problems[3])
        self.assertIn("spacing 3 ", problems[4])

        cs = "// design-spacing: strict\n" \
             "var a = new Grid { Padding = new Thickness(Space.L, Space.S + 3, Space.L, Space.S + 2) };\n" \
             "var b = new StackPanel { Spacing = Space.XS + 6 };\n" \
             "var c = new Border { Padding = new Thickness(Space.XS + 1 - edge, Space.M + 1 - edge, 0, 0) };\n" \
             "var d = new Border { Margin = new Thickness(Space.XS - 5 + edge, 0, 0, 0) };\n" \
             "var e = new StackPanel { Spacing = Space.S + 4 };\n"
        problems = lint_spacing(cs, False, "B.cs")
        self.assertEqual(["B.cs:2", "B.cs:3", "B.cs:5"], [p.split(": ", 1)[0] for p in problems])

        for value, literals in (("Space.s + 5", ["5"]), ("5 + Space.s", ["5"]), ("-Space.s - 6", ["6"]),
                                ("Space.XS + 1 - edge", ["1"]), ("Space.s", []), ("12 + 4", []),
                                ("Space.l + Space.xs", []), ("CGFloat(n) * 12 + 4", []), ("Space.s2 + 1.5", ["1.5"])):
            self.assertEqual(literals, sum_literals(value), value)

    def test_spacing_grid(self):
        for value in ("0", "1", "2", "4", "8", "12", "48", "-4", "-8", "0.0"):
            self.assertTrue(on_grid(value), value)
        for value in ("3", "5", "6", "7", "9", "10", "14", "-6", "0.5", "1.5", "4.5"):
            self.assertFalse(on_grid(value), value)


if __name__ == "__main__":
    unittest.main()
