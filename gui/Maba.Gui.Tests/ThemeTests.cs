// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using System.Windows;
using System.Windows.Media;
using Maba.Gui.Services;
using Wpf.Ui.Appearance;

namespace Maba.Gui.Tests;

public static class ThemeTests
{
    [TestCase]
    public static void ThemeFollowsWindowsUntilThePlayerChooses()
    {
        T.Check(ThemeChoice.IsDark("system", systemIsDark: true));
        T.Check(!ThemeChoice.IsDark("system", systemIsDark: false));
        T.Check(ThemeChoice.IsDark("dark", false) && !ThemeChoice.IsDark("light", true));
        T.Check(ThemeChoice.Normalize(null) == "system" && ThemeChoice.Normalize("") == "system" && ThemeChoice.Normalize("blue") == "system");
        T.Check(ThemeChoice.Normalize("dark") == "dark" && ThemeChoice.Normalize("light") == "light");
        T.Check(new AppSettings().Theme == "system");
    }

    [TestCase]
    public static void AWindowsModeChangeIsReportedOnlyWhenItFlips()
    {
        var dark = false;
        using var service = new ThemeService(() => dark);
        var reported = 0;
        service.SystemChanged += () => reported++;
        service.OnSystemPreferenceChanged();
        T.Check(reported == 0);
        dark = true;
        service.OnSystemPreferenceChanged();
        service.OnSystemPreferenceChanged();
        T.Check(reported == 1);
        dark = false;
        service.OnSystemPreferenceChanged();
        T.Check(reported == 2);
    }

    [TestCase]
    public static void ApplySwapsTheTokensAndKeepsOneCopy()
    {
        var app = Host.App();
        using var service = new ThemeService(() => false);
        service.Apply(dark: true);
        T.Check((app.TryFindResource("Maba.Bg") as SolidColorBrush)?.Color == Color.FromRgb(0x20, 0x20, 0x20));
        service.Apply(dark: false);
        T.Check((app.TryFindResource("Maba.Bg") as SolidColorBrush)?.Color == Color.FromRgb(0xF3, 0xF3, 0xF3));
        T.Check(app.Resources.MergedDictionaries.Count(d => d.Source?.OriginalString.Contains("Themes/Tokens.") == true) == 1);
    }

    private static Color Token(string key) => ((SolidColorBrush)Application.Current.FindResource(key)).Color;

    [TestCase]
    public static void ApplySetsTheLibraryThemeAndAccent()
    {
        var app = Host.App();
        using var theme = new ThemeService(() => false);
        theme.Apply(dark: false);
        T.Check(ApplicationThemeManager.GetAppTheme() == ApplicationTheme.Light);
        T.Check(ApplicationAccentColorManager.PrimaryAccent == Token("Maba.Accent"));
        T.Check(app.Resources["ControlContentThemeFontSize"] is double size && size == (double)app.FindResource("Maba.Size.Body"));
    }

    // Switching while the program runs: the library's accent parts take the accent of the theme in use,
    // none keeps the one of the theme before.
    [TestCase]
    public static void SwitchingTheThemeMovesTheLibraryAccentToo()
    {
        Host.App();
        using var theme = new ThemeService(() => false);
        foreach (var dark in new[] { false, true, false })
        {
            theme.Apply(dark);
            T.Check(ApplicationThemeManager.GetAppTheme() == (dark ? ApplicationTheme.Dark : ApplicationTheme.Light));
            T.Check(Token("Maba.Accent") == (dark ? Color.FromRgb(0xF5, 0x8F, 0xBB) : Color.FromRgb(0xA0, 0x35, 0x70)));
            T.Check(ApplicationAccentColorManager.PrimaryAccent == Token("Maba.Accent"));
            var button = ControlStyleTests.Stock<Wpf.Ui.Controls.Button>();
            button.Appearance = Wpf.Ui.Controls.ControlAppearance.Primary;
            button.Content = "x";
            Look.Lay(button, 120);
            T.Check(Look.Paints(button, Token("Maba.Accent")));
            T.Check(!Look.Paints(button, dark ? Color.FromRgb(0xA0, 0x35, 0x70) : Color.FromRgb(0xF5, 0x8F, 0xBB)));
        }
    }

    [TestCase]
    public static void AMissingStringIsNullForFindAndTheKeyForGet()
    {
        T.Check(Strings.Find("No.Such.Key") == null);
        T.Check(Strings.Get("No.Such.Key") == "No.Such.Key");
    }
}
