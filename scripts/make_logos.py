#!/usr/bin/env python3
"""The providers' and model makers' marks (3.0), made from LobeHub's icon set (MIT, @lobehub/icons-static-svg).

Each mark is drawn from the set's SVG and written twice, once per app, under the same id:

    macos/Resources/Logos/<id>.pdf                      vector; a one-colour mark is black, drawn as a template
    windows/src/OpenTypeless/Assets/Logos/<id>.png      96 × 96; a one-colour mark in the light theme's ink
    windows/src/OpenTypeless/Assets/Logos/<id>-dark.png a one-colour mark in the dark theme's ink

The ids are TypelessCore's `LogoID` (Swift) / `LogoId` (C#); `ModelVendor` maps a provider or a model's name to one.
A mark the set doesn't have (Deepgram) has no id: the app draws the provider's letters instead.

    npm pack @lobehub/icons-static-svg && tar xzf lobehub-icons-static-svg-*.tgz
    pip install cairosvg pillow
    python3 scripts/make_logos.py package/icons
"""

import io
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
MAC = os.path.join(ROOT, "macos", "Resources", "Logos")
WIN = os.path.join(ROOT, "windows", "src", "OpenTypeless", "Assets", "Logos")

# id: (the set's file, whether it is one colour). Keep in step with LogoID / LogoId.
LOGOS = {
    "openrouter": ("openrouter", True),
    "openai": ("openai", True),
    "anthropic": ("claude-color", False),
    "gemini": ("gemini-color", False),
    "google": ("google-color", False),
    "microsoft": ("microsoft-color", False),
    "meta": ("meta-color", False),
    "mistral": ("mistral-color", False),
    "deepseek": ("deepseek-color", False),
    "qwen": ("qwen-color", False),
    "bailian": ("bailian-color", False),
    "zhipu": ("zhipu-color", False),
    "kimi": ("kimi-color", False),
    "moonshot": ("moonshot", True),
    "doubao": ("doubao-color", False),
    "volcengine": ("volcengine-color", False),
    "xai": ("xai", True),
    "grok": ("grok", True),
    "groq": ("groq", True),
    "siliconflow": ("siliconcloud-color", False),
    "nvidia": ("nvidia-color", False),
    "cohere": ("cohere-color", False),
    "perplexity": ("perplexity-color", False),
    "minimax": ("minimax-color", False),
    "elevenlabs": ("elevenlabs", True),
    "assemblyai": ("assemblyai-color", False),
    "huggingface": ("huggingface-color", False),
    "ollama": ("ollama", True),
    "lmstudio": ("lmstudio", True),
    "github": ("github", True),
}

# The sheet's primary text in each theme (sheet.primary), for a one-colour mark on Windows.
INK_LIGHT = "#1C1C1C"
INK_DARK = "#EDEDED"
PNG_SIDE = 96


def normalised(svg, ink):
    """The set's SVG with a fixed size, no inline style and `currentColor` as `ink`."""
    svg = svg.replace("currentColor", ink)
    svg = re.sub(r'\sstyle="[^"]*"', "", svg, count=1)
    svg = re.sub(r'\swidth="1em"', ' width="24"', svg, count=1)
    svg = re.sub(r'\sheight="1em"', ' height="24"', svg, count=1)
    svg = re.sub(r"<title>.*?</title>", "", svg)
    return svg


def main(source):
    import cairosvg

    os.makedirs(MAC, exist_ok=True)
    os.makedirs(WIN, exist_ok=True)
    for old in os.listdir(MAC):
        os.remove(os.path.join(MAC, old))
    for old in os.listdir(WIN):
        os.remove(os.path.join(WIN, old))
    for logo, (name, mono) in sorted(LOGOS.items()):
        with open(os.path.join(source, name + ".svg"), encoding="utf-8") as f:
            svg = f.read()
        cairosvg.svg2pdf(bytestring=normalised(svg, "#000000").encode(), write_to=os.path.join(MAC, logo + ".pdf"))
        cairosvg.svg2png(bytestring=normalised(svg, INK_LIGHT).encode(), write_to=os.path.join(WIN, logo + ".png"),
                         output_width=PNG_SIDE, output_height=PNG_SIDE)
        if mono:
            cairosvg.svg2png(bytestring=normalised(svg, INK_DARK).encode(), write_to=os.path.join(WIN, logo + "-dark.png"),
                             output_width=PNG_SIDE, output_height=PNG_SIDE)
    licence = os.path.join(ROOT, "docs", "brand", "logos-LICENSE.txt")
    text = (
        "The providers' and model makers' marks in macos/Resources/Logos and windows/src/OpenTypeless/Assets/Logos are\n"
        "drawn from LobeHub's icon set, @lobehub/icons-static-svg (https://github.com/lobehub/lobe-icons), under the MIT\n"
        "licence below. The marks themselves belong to their owners; OpenTypeless shows them only to name the service a\n"
        "setting points to.\n\n"
        "MIT License\n\nCopyright (c) 2023 LobeHub\n\n"
        "Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated\n"
        "documentation files (the \"Software\"), to deal in the Software without restriction, including without limitation\n"
        "the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to\n"
        "permit persons to whom the Software is furnished to do so, subject to the following conditions:\n\n"
        "The above copyright notice and this permission notice shall be included in all copies or substantial portions of\n"
        "the Software.\n\n"
        "THE SOFTWARE IS PROVIDED \"AS IS\", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO\n"
        "THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE\n"
        "AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT,\n"
        "TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE\n"
        "SOFTWARE.\n"
    )
    with open(licence, "w", encoding="utf-8") as f:
        f.write(text)
    print(f"{len(LOGOS)} marks: {MAC}, {WIN}")


if __name__ == "__main__":
    if len(sys.argv) != 2:
        sys.exit(__doc__)
    main(sys.argv[1])
