#!/usr/bin/env python3
# SPDX-License-Identifier: AGPL-3.0-only
# SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
"""GUI theme tokens check.

Reads gui/Maba.Gui/Themes/Tokens.Dark.xaml and Tokens.Light.xaml and reports:
  - a token one file lacks, a token the design does not have, a value that is not #RRGGBB
  - text on a surface below 4.5:1, and an outline or mark on a surface below 3:1 (WCAG 2)
  - a Color entry (Maba.RailA.Color) that differs from the brush it is named after
  - a colour value or a colour name written in a file that has to use the tokens
    (Themes/Controls.xaml and every view in Views/)
  - a font weight written by name in such a file (the weights are Maba.Weight.* in Themes/Fonts.xaml)
  - a control style the design names that Themes/Controls.xaml does not define

  python tools/check_theme_tokens.py          # report; exit 1 on any problem

Only the standard library is used, so it runs anywhere CI runs.
"""
from __future__ import annotations

import re
import sys
import xml.etree.ElementTree as ET
from pathlib import Path
from typing import Dict, List

THEMES = ("Tokens.Dark.xaml", "Tokens.Light.xaml")
STYLES = "Controls.xaml"
XAML_NS = "{http://schemas.microsoft.com/winfx/2006/xaml}"
COLOR_SUFFIX = ".Color"

BRUSHES = ("Bg", "Panel", "Raised", "Line", "Rule", "Line2", "Ink", "Muted", "Accent", "AccentInk", "Sel",
           "Amber", "AmberInk", "AmberLine", "AmberOver", "AmberDown", "Good", "Bad", "Bar", "RailA", "RailB")
COLORS = ("RailA", "RailB")          # tokens that also exist as a Color, for gradient stops
SURFACES = ("Bg", "Panel", "Raised", "Sel")

# (foreground, background) pairs and the ratio each has to reach.
TEXT_RATIO = 4.5
TEXT_PAIRS = ([(text, surface) for text in ("Ink", "Muted", "Accent") for surface in SURFACES]
              + [("AccentInk", "Accent"), ("AmberInk", "Amber"), ("AmberInk", "AmberOver"), ("AmberInk", "AmberDown"),
                 ("Bad", "Panel")])   # Bad: the text of an error
MARK_RATIO = 3.0
MARK_PAIRS = ([(mark, surface) for mark in ("Line2", "Good", "Bad", "RailA", "RailB") for surface in SURFACES]
              + [(mark, surface) for mark in ("Bar", "AmberLine") for surface in ("Bg", "Panel")])

# Style keys of Themes/Controls.xaml that the views rely on (docs/notes/gui-redesign.md, 4.3 and 4.4).
REQUIRED_STYLES = ("Maba.Card", "Maba.Block", "Maba.Button.Start",
                   "Maba.Switch", "Maba.Segmented", "Maba.Segment.Single", "Maba.Segment.Multi", "Maba.Tag",
                   "Maba.Badge.Number", "Maba.HeaderTab", "Maba.Focus")

RGB = re.compile(r"#[0-9A-Fa-f]{6}")
# #RGB, #ARGB, #RRGGBB or #AARRGGBB as a value; "./#Family" of a font reference is not one.
LITERAL = re.compile(r"(?<![\w/&])#(?:[0-9A-Fa-f]{8}|[0-9A-Fa-f]{6}|[0-9A-Fa-f]{3,4})(?![0-9A-Za-z])")


# A colour by name on a property that takes a brush or a colour. Transparent is not a colour of the design.
NAMED = re.compile(r"\b(?:Background|Foreground|BorderBrush|Fill|Stroke|Color|CaretBrush|SelectionBrush)"
                   r"=\"([A-Za-z]+)\"")
NOT_A_COLOUR = ("Transparent",)

# A font weight by name, on an element or in a setter. The bundled font has only the weights the theme
# names (Maba.Weight.*); another name is drawn with whichever of them is nearest.
WEIGHT = re.compile(r"\bFontWeight=\"([A-Za-z]+)\"|Property=\"FontWeight\"\s+Value=\"([A-Za-z]+)\"")


def key(name: str) -> str:
    return "Maba." + name


def load_tokens(path: Path) -> Dict[str, str]:
    """Key and colour value of every brush and Color entry of one token file."""
    values: Dict[str, str] = {}
    for el in ET.parse(path).getroot():
        name = el.get(XAML_NS + "Key")
        if name is None:
            continue
        tag = el.tag.rsplit("}", 1)[-1]
        if tag == "SolidColorBrush":
            values[name] = (el.get("Color") or "").strip()
        elif tag == "Color":
            values[name] = (el.text or "").strip()
    return values


def check_styles(path: Path) -> List[str]:
    """Required control styles that the styles file does not define."""
    found = {el.get(XAML_NS + "Key") for el in ET.parse(path).getroot() if el.tag.rsplit("}", 1)[-1] == "Style"}
    return [f"{path.name}: missing style {name}" for name in REQUIRED_STYLES if name not in found]


def luminance(colour: str) -> float:
    def channel(value: int) -> float:
        c = value / 255
        return c / 12.92 if c <= 0.03928 else ((c + 0.055) / 1.055) ** 2.4
    r, g, b = (int(colour[i:i + 2], 16) for i in (1, 3, 5))
    return 0.2126 * channel(r) + 0.7152 * channel(g) + 0.0722 * channel(b)


def contrast(a: str, b: str) -> float:
    """WCAG 2 contrast ratio of two #RRGGBB colours, 1.0 to 21.0."""
    la, lb = luminance(a), luminance(b)
    return (max(la, lb) + 0.05) / (min(la, lb) + 0.05)


def check_theme(name: str, values: Dict[str, str]) -> List[str]:
    problems: List[str] = []
    wanted = [key(b) for b in BRUSHES] + [key(c) + COLOR_SUFFIX for c in COLORS]
    for k in wanted:
        if k not in values:
            problems.append(f"{name}: missing {k}")
    for k in values:
        if k.startswith("Maba.") and k not in wanted:
            problems.append(f"{name}: unknown token {k}")
    ok = {k for k in wanted if k in values and RGB.fullmatch(values[k])}
    for k in wanted:
        if k in values and k not in ok:
            problems.append(f"{name}: {k} is not #RRGGBB: {values[k] or '(empty)'}")
    for pairs, ratio in ((TEXT_PAIRS, TEXT_RATIO), (MARK_PAIRS, MARK_RATIO)):
        for front, back in pairs:
            if key(front) in ok and key(back) in ok:
                got = contrast(values[key(front)], values[key(back)])
                if got < ratio:
                    problems.append(f"{name}: {key(front)} on {key(back)} is {got:.2f}, needs {ratio}")
    for c in COLORS:
        colour, brush = key(c) + COLOR_SUFFIX, key(c)
        if colour in ok and brush in ok and values[colour].upper() != values[brush].upper():
            problems.append(f"{name}: {colour} {values[colour]} differs from {brush} {values[brush]}")
    return problems


def lint(path: Path) -> List[str]:
    """Colour values and font weights written in a file that has to use the tokens."""
    problems: List[str] = []
    for number, line in enumerate(path.read_text(encoding="utf-8").splitlines(), 1):
        for literal in LITERAL.findall(line) + [n for n in NAMED.findall(line) if n not in NOT_A_COLOUR]:
            problems.append(f"{path.name}:{number}: colour value {literal}, use a token")
        for on_element, in_setter in WEIGHT.findall(line):
            problems.append(f"{path.name}:{number}: font weight {on_element or in_setter}, use a Maba.Weight token")
    return problems


def linted_files(gui: Path) -> List[Path]:
    """Files of the GUI project that may not hold a colour or a font weight: the control styles and every view."""
    styles = gui / "Themes" / STYLES
    return ([styles] if styles.exists() else []) + sorted((gui / "Views").glob("*.xaml"))


def check(themes: Path, linted: List[Path]) -> List[str]:
    problems: List[str] = []
    for name in THEMES:
        path = themes / name
        if not path.exists():
            problems.append(f"{name}: file not found in {themes}")
            continue
        problems += check_theme(name, load_tokens(path))
    styles = themes / STYLES
    problems += check_styles(styles) if styles.exists() else [f"{STYLES}: file not found in {themes}"]
    for path in linted:
        problems += lint(path)
    return problems


def main() -> int:
    gui = Path(__file__).resolve().parent.parent / "gui" / "Maba.Gui"
    problems = check(gui / "Themes", linted_files(gui))
    for p in problems:
        print(p)
    print(f"{len(THEMES)} themes, {len(BRUSHES)} tokens, {len(REQUIRED_STYLES)} styles: "
          + ("OK" if not problems else f"{len(problems)} problem(s)"))
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
