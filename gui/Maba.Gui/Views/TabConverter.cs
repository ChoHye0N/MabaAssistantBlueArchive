// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace Maba.Gui.Views;

// Ties the name of the screen in view (MainViewModel.SelectedTab) to a header tab and to a screen:
// true, or visible, while the name equals the parameter. A tab that becomes chosen writes its name
// back; one that loses the choice writes nothing, since the tab chosen next already did.
public sealed class TabConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var chosen = Equals(value, parameter);
        if (targetType == typeof(Visibility)) return chosen ? Visibility.Visible : Visibility.Collapsed;
        return chosen;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? parameter : Binding.DoNothing;
}
