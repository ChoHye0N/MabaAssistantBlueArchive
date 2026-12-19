// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace Maba.Gui.Tests;

// The value converters the views name by resource key.
public static class ConverterTests
{
    private static IValueConverter Named(string key) => (IValueConverter)Host.App().FindResource(key);

    private static object? To(string key, object? value) =>
        Named(key).Convert(value, typeof(object), null, CultureInfo.InvariantCulture);

    [TestCase]
    public static void ABooleanShowsOrCollapses()
    {
        T.Check(Equals(To("Boolean2VisibilityConverter", true), Visibility.Visible));
        T.Check(Equals(To("Boolean2VisibilityConverter", false), Visibility.Collapsed));
        T.Check(Equals(To("Boolean2VisibilityConverter", null), Visibility.Collapsed));
        T.Check(Equals(To("Boolean2VisibilityReConverter", true), Visibility.Collapsed));
        T.Check(Equals(To("Boolean2VisibilityReConverter", false), Visibility.Visible));
        T.Check(Named("Boolean2VisibilityConverter").GetType().Assembly == typeof(Maba.Gui.App).Assembly);
        T.Check(Named("Boolean2VisibilityReConverter").GetType().Assembly == typeof(Maba.Gui.App).Assembly);
    }

    [TestCase]
    public static void ATextShowsOnlyWhenItIsNotEmpty()
    {
        T.Check(Equals(To("String2VisibilityConverter", "x"), Visibility.Visible));
        T.Check(Equals(To("String2VisibilityConverter", ""), Visibility.Collapsed));
        T.Check(Equals(To("String2VisibilityConverter", null), Visibility.Collapsed));
        T.Check(Equals(To("String2VisibilityReConverter", "x"), Visibility.Collapsed));
        T.Check(Equals(To("String2VisibilityReConverter", ""), Visibility.Visible));
        T.Check(Equals(To("String2VisibilityReConverter", null), Visibility.Visible));
        T.Check(Named("String2VisibilityConverter").GetType().Assembly == typeof(Maba.Gui.App).Assembly);
        T.Check(Named("String2VisibilityReConverter").GetType().Assembly == typeof(Maba.Gui.App).Assembly);
    }

    [TestCase]
    public static void TheInverseOfABooleanGoesBothWays()
    {
        var inverse = Named("Boolean2BooleanReConverter");
        T.Check(Equals(inverse.Convert(true, typeof(bool), null, CultureInfo.InvariantCulture), false));
        T.Check(Equals(inverse.Convert(false, typeof(bool), null, CultureInfo.InvariantCulture), true));
        T.Check(Equals(inverse.ConvertBack(true, typeof(bool), null, CultureInfo.InvariantCulture), false));
        T.Check(Equals(inverse.ConvertBack(false, typeof(bool), null, CultureInfo.InvariantCulture), true));
        T.Check(inverse.GetType().Assembly == typeof(Maba.Gui.App).Assembly);
    }
}
