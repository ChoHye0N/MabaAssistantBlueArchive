# SPDX-License-Identifier: AGPL-3.0-only
# SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
"""Tests for tools/check_theme_tokens.py. Run: python -m unittest discover tools/tests"""
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent.parent))
import check_theme_tokens as tokens  # noqa: E402

REPO_THEMES = Path(__file__).resolve().parent.parent.parent / "gui" / "Maba.Gui" / "Themes"

HEAD = ('<ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" '
        'xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">')
TAIL = "</ResourceDictionary>"


def token_file(values):
    """A token dictionary: keys that end in .Color are Color entries, the others brushes."""
    body = ""
    for key, value in values.items():
        if key.endswith(".Color"):
            body += f'<Color x:Key="{key}">{value}</Color>'
        else:
            body += f'<SolidColorBrush x:Key="{key}" Color="{value}" />'
    return HEAD + body + TAIL


class ThemeTokenTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.dir = Path(self.tmp.name)

    def tearDown(self):
        self.tmp.cleanup()

    def problems(self, dark=None, light_without=(), dark_colors=None, view=None):
        """Both token files with the repository's values and the given changes, then check()."""
        for name, changes, without in (("Tokens.Dark.xaml", {**(dark or {}), **(dark_colors or {})}, ()),
                                       ("Tokens.Light.xaml", {}, light_without)):
            values = tokens.load_tokens(REPO_THEMES / name)
            values.update(changes)
            for key in without:
                del values[key]
            (self.dir / name).write_text(token_file(values), encoding="utf-8")
        linted = []
        if view is not None:
            linted = [self.dir / "View.xaml"]
            linted[0].write_text(HEAD + view + TAIL, encoding="utf-8")
        return tokens.check(self.dir, linted)

    def test_contrast_matches_known_pairs(self):
        self.assertAlmostEqual(tokens.contrast("#000000", "#FFFFFF"), 21.0, places=1)
        self.assertAlmostEqual(tokens.contrast("#F58FBB", "#3D2A43"), 5.92, places=1)

    def test_repo_tokens_pass(self):
        self.assertEqual(tokens.check(REPO_THEMES, []), [])

    def test_the_text_of_an_error_is_checked_as_text(self):     # Maba.Bad as dark as the panel it is written on
        self.assertTrue(any("Maba.Bad on Maba.Panel" in p and "4.5" in p for p in self.problems(dark={"Maba.Bad": "#3A2B2B"})))

    def test_the_start_buttons_hover_and_pressed_grounds_are_tokens(self):
        for name in tokens.THEMES:
            values = tokens.load_tokens(REPO_THEMES / name)
            for ground in ("Maba.AmberOver", "Maba.AmberDown"):
                self.assertIn(ground, values, name)
                self.assertGreaterEqual(tokens.contrast(values["Maba.AmberInk"], values[ground]), 4.5, (name, ground))
        self.assertTrue(any("Tokens.Light.xaml: missing Maba.AmberOver" in p for p in self.problems(light_without=("Maba.AmberOver",))))
        # The label on a pressed start button as light as the button.
        self.assertTrue(any("Maba.AmberInk on Maba.AmberDown" in p for p in self.problems(dark={"Maba.AmberDown": "#3A2B10"})))

    def test_unchanged_copies_pass(self):
        self.assertEqual(self.problems(), [])

    def test_low_text_contrast_is_reported(self):      # Maba.Muted set to the Maba.Panel value
        self.assertTrue(any("Maba.Muted on Maba.Panel" in p for p in self.problems(dark={"Maba.Muted": "#251B2C"})))

    def test_low_mark_contrast_is_reported(self):      # an outline as dark as the window ground
        self.assertTrue(any("Maba.Line2 on Maba.Bg" in p for p in self.problems(dark={"Maba.Line2": "#1A131F"})))

    def test_a_key_missing_in_one_theme_is_reported(self):   # Maba.Bar removed from the light file
        self.assertTrue(any("Tokens.Light.xaml: missing Maba.Bar" in p for p in self.problems(light_without=["Maba.Bar"])))

    def test_a_token_the_design_does_not_have_is_reported(self):
        self.assertTrue(any("Tokens.Dark.xaml: unknown token Maba.Extra" in p for p in self.problems(dark={"Maba.Extra": "#FFFFFF"})))

    def test_a_value_that_is_not_six_hex_digits_is_reported(self):
        self.assertTrue(any("Maba.Bg" in p and "#FFF" in p for p in self.problems(dark={"Maba.Bg": "#FFF"})))

    def test_colour_value_outside_token_files_is_reported(self):   # a view with Background="#FFFFFF"
        self.assertTrue(any("View.xaml" in p and "#FFFFFF" in p for p in self.problems(view='<Border Background="#FFFFFF" />')))

    def test_a_view_without_colour_values_passes(self):
        view = '<Border Background="{DynamicResource Maba.Panel}" Tag="./#Family" CornerRadius="16" />'
        self.assertEqual(self.problems(view=view), [])

    def test_rail_colour_must_equal_its_brush(self):
        self.assertTrue(any("Maba.RailA.Color" in p for p in self.problems(dark_colors={"Maba.RailA.Color": "#000000"})))


if __name__ == "__main__":
    unittest.main()
