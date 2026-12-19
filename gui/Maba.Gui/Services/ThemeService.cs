// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace Maba.Gui.Services;

// The "Theme" setting: "system" follows the Windows app mode, "light" and "dark" are the player's choice.
public static class ThemeChoice
{
    public const string System = "system", Light = "light", Dark = "dark";

    public static string Normalize(string? setting) => setting is Light or Dark ? setting : System;

    public static bool IsDark(string setting, bool systemIsDark) =>
        setting == Dark || (setting != Light && systemIsDark);
}

// Applies a theme to the running program and reports when the Windows app mode flips.
public sealed class ThemeService : IDisposable
{
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const string TokensMark = "Themes/Tokens.";

    private readonly Func<bool> _systemIsDark;
    private readonly bool _listening;
    private bool _lastSystemDark;

    public ThemeService() : this(SystemIsDark)
    {
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        _listening = true;
    }

    // The Windows mode comes from the caller and no Windows event is listened to.
    internal ThemeService(Func<bool> systemIsDark)
    {
        _systemIsDark = systemIsDark;
        _lastSystemDark = systemIsDark();
    }

    // The Windows app mode changed between light and dark. Raised on the thread Windows reports on.
    public event Action? SystemChanged;

    // Windows keeps the app mode in the registry; a missing value means light.
    public static bool SystemIsDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
            return key?.GetValue("AppsUseLightTheme") is int light && light == 0;
        }
        catch (Exception e) when (e is global::System.Security.SecurityException or global::System.IO.IOException
                                      or UnauthorizedAccessException)
        {
            return false;
        }
    }

    // Swaps the colour tokens and tells the UI library, so an open window repaints.
    public void Apply(bool dark)
    {
        var app = Application.Current;
        if (app == null) return;
        // Named with its assembly, so the file is found whatever program hosts this class.
        var assembly = typeof(ThemeService).Assembly.GetName().Name;
        var tokens = new ResourceDictionary
        {
            Source = new Uri($"pack://application:,,,/{assembly};component/Themes/Tokens.{(dark ? "Dark" : "Light")}.xaml", UriKind.Absolute),
        };
        var merged = app.Resources.MergedDictionaries;
        var at = -1;
        for (var i = 0; i < merged.Count; i++)
        {
            if (merged[i].Source?.OriginalString.Contains(TokensMark, StringComparison.Ordinal) == true) at = i;
        }
        if (at >= 0) merged[at] = tokens;
        else merged.Add(tokens);
        // The accent first: the library reads it while it loads the colours of a theme, so in the other
        // order the accent-coloured parts of an open window keep the accent of the theme before.
        if (tokens["Maba.Accent"] is SolidColorBrush accent)
            ApplicationAccentColorManager.Apply(accent.Color, accent.Color, accent.Color, accent.Color);
        ApplicationThemeManager.Apply(dark ? ApplicationTheme.Dark : ApplicationTheme.Light, WindowBackdropType.None, updateAccent: false);
        // The library's controls take their text size from this entry.
        if (app.TryFindResource("Maba.Size.Body") is double body) app.Resources["ControlContentThemeFontSize"] = body;
    }

    // Windows reports many kinds of preference changes; only a flip of the app mode is passed on.
    internal void OnSystemPreferenceChanged()
    {
        var dark = _systemIsDark();
        if (dark == _lastSystemDark) return;
        _lastSystemDark = dark;
        SystemChanged?.Invoke();
    }

    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e) => OnSystemPreferenceChanged();

    public void Dispose()
    {
        // SystemEvents holds its handlers for the life of the process.
        if (_listening) SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
    }
}
