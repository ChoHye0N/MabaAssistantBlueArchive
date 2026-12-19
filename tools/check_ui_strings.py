#!/usr/bin/env python3
# SPDX-License-Identifier: AGPL-3.0-only
# SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
"""GUI string tables check.

Compares every gui/Maba.Gui/Resources/Strings.<lang>.xaml with the Korean baseline
(Strings.ko.xaml): missing keys, keys the baseline does not have, duplicate keys, empty texts
and format placeholders ({0}, {1}, ...) that differ from the baseline. A label has no parentheses: what
explains it is a note of its own, "<key>.Note" ("SettingHint.<task>.<key>" for a setting of a task),
which the GUI draws beside the label, smaller and paler. The small print of the settings screen has one
sentence a line, and a text with a line break says xml:space="preserve": without it the program reads
the break as a space.

  python tools/check_ui_strings.py          # report; exit 1 on any problem

Only the standard library is used, so it runs anywhere CI runs.
"""
from __future__ import annotations

import re
import sys
import xml.etree.ElementTree as ET
from pathlib import Path
from typing import Dict, List, Tuple

BASELINE = "ko"
XAML_NS = "{http://schemas.microsoft.com/winfx/2006/xaml}"
XML_SPACE = "{http://www.w3.org/XML/1998/namespace}space"
# Texts that are sentences or data and not labels: they may have parentheses.
SENTENCE = re.compile(r"Hint$|^Log\.|^Account\.DeleteQuestion$|^Tile\.Partial$|^Calendar\.DayShort$|^Setting\.ListExample$")
# The small print of the settings screen.
SMALL_PRINT = re.compile(r"^Settings\..*Hint$|^Schedule\.NearReset$|^About\.Disclaimer$")
PLACEHOLDER = re.compile(r"(?<!\{)\{(\d+)(?:[,:][^}]*)?\}(?!\})")


def load(path: Path) -> Tuple[Dict[str, str], List[str]]:
    """Keys and texts of one string table, plus duplicate keys."""
    root = ET.parse(path).getroot()
    texts: Dict[str, str] = {}
    duplicates: List[str] = []
    for el in root:
        key = el.get(XAML_NS + "Key")
        if key is None:
            continue
        if key in texts:
            duplicates.append(key)
        texts[key] = el.text or ""
    return texts, duplicates


def lost_breaks(path: Path) -> List[str]:
    """Texts whose line break the program would read as a space."""
    return [f'{path.name}: {el.get(XAML_NS + "Key")} has a line break that is not kept: add xml:space="preserve"'
            for el in ET.parse(path).getroot() if "\n" in (el.text or "").strip() and el.get(XML_SPACE) != "preserve"]


def crowded(name: str, texts: Dict[str, str]) -> List[str]:
    """Small print with two sentences in one line."""
    return [f"{name}: {k} has two sentences in a line: break the line"
            for k, v in texts.items() if SMALL_PRINT.search(k) and any(". " in line for line in v.split("\n"))]


def placeholders(text: str) -> List[str]:
    return sorted(set(PLACEHOLDER.findall(text)))


def note_key(key: str) -> str:
    return "SettingHint." + key[len("Setting."):] if key.startswith("Setting.") else key + ".Note"


def noted(name: str, texts: Dict[str, str]) -> List[str]:
    """Labels that carry a note in parentheses."""
    return [f"{name}: {k} has parentheses: put the note in {note_key(k)}"
            for k, v in texts.items() if "(" in v and not SENTENCE.search(k)]


def check(resources: Path) -> List[str]:
    """Problems found in the string tables under `resources` (empty when all are fine)."""
    problems: List[str] = []
    base_path = resources / f"Strings.{BASELINE}.xaml"
    base, dup = load(base_path)
    problems += [f"{base_path.name}: duplicate key {k}" for k in dup]
    problems += [f"{base_path.name}: empty text for {k}" for k, v in base.items() if not v.strip()]
    problems += noted(base_path.name, base) + lost_breaks(base_path) + crowded(base_path.name, base)
    for path in sorted(resources.glob("Strings.*.xaml")):
        if path == base_path:
            continue
        texts, dup = load(path)
        name = path.name
        problems += [f"{name}: duplicate key {k}" for k in dup]
        problems += noted(name, texts) + lost_breaks(path) + crowded(name, texts)
        problems += [f"{name}: missing key {k}" for k in base if k not in texts]
        problems += [f"{name}: key {k} is not in {base_path.name}" for k in texts if k not in base]
        for k, v in texts.items():
            if not v.strip():
                problems.append(f"{name}: empty text for {k}")
            elif k in base and placeholders(v) != placeholders(base[k]):
                problems.append(f"{name}: {k} uses placeholders {placeholders(v)}, "
                                f"{base_path.name} uses {placeholders(base[k])}")
    return problems


def main() -> int:
    resources = Path(__file__).resolve().parent.parent / "gui" / "Maba.Gui" / "Resources"
    problems = check(resources)
    for p in problems:
        print(p)
    tables = sorted(p.name for p in resources.glob("Strings.*.xaml"))
    print(f"{len(tables)} string tables ({', '.join(tables)}): "
          f"{'OK' if not problems else str(len(problems)) + ' problem(s)'}")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
