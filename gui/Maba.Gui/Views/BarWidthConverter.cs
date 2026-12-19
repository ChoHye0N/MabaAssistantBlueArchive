// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using System.Globalization;
using System.Windows.Data;
using Maba.Gui.ViewModels;

namespace Maba.Gui.Views;

// The width of a chart's bars from the width of its plot and the number of days it holds.
public sealed class BarWidthConverter : IMultiValueConverter
{
    public object Convert(object?[] values, Type targetType, object? parameter, CultureInfo culture) =>
        values is [double width, int days] ? ChartModel.BarWidth(width, days) : ChartModel.BarWidth(0, 0);

    public object[] ConvertBack(object? value, Type[] targetTypes, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
