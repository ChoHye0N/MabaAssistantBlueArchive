// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using System.Globalization;

namespace Maba.Gui.ViewModels;

// The value axis of one chart: its ends and the values that get a grid line, lowest first. The
// ends are ticks themselves, zero is always one of them, and every tick is a whole step.
public sealed record ChartScale(double Min, double Max, IReadOnlyList<double> Ticks);

// The arithmetic of the month charts, apart from any drawing.
public static class ChartModel
{
    // fromZero: bars only go up (AP used). Otherwise the scale holds zero and both signs when the
    // values have them. Days without a value (null) take no part; a month without any value, or
    // with zeros only, still gets a scale.
    public static ChartScale Scale(IReadOnlyList<long?> values, bool fromZero)
    {
        double low = 0, high = 0;
        foreach (var value in values)
        {
            if (value is not long v) continue;
            low = Math.Min(low, v);
            high = Math.Max(high, v);
        }
        if (fromZero) low = 0;
        if (high - low <= 0) high = low + 1;

        var step = Step((high - low) / 4);
        var first = Math.Floor(low / step);
        var last = Math.Ceiling(high / step);
        var ticks = new List<double>();
        for (var i = first; i <= last; ++i) ticks.Add(i * step);
        return new ChartScale(ticks[0], ticks[^1], ticks);
    }

    // The smallest of 1, 2 and 5 times a power of ten that is not below `raw`, and never below 1:
    // the values are whole numbers.
    private static double Step(double raw)
    {
        if (raw <= 1) return 1;
        var power = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        var lead = raw / power;
        var nice = lead <= 1 + 1e-9 ? 1 : lead <= 2 + 1e-9 ? 2 : lead <= 5 + 1e-9 ? 5 : 10;
        return Math.Round(nice * power);
    }

    // A value of the axis in few letters: "ko" counts in 만 and 억 ("200만", "1.5억"), every other
    // language in K, M and B ("2M", "500K").
    public static string Short(double value, string language)
    {
        if (value == 0 || !double.IsFinite(value)) return "0";
        var size = Math.Abs(value);
        var (unit, name) = language == "ko"
            ? size >= 1e8 ? (1e8, "억") : size >= 1e4 ? (1e4, "만") : (1d, "")
            : size >= 1e9 ? (1e9, "B") : size >= 1e6 ? (1e6, "M") : size >= 1e3 ? (1e3, "K") : (1d, "");
        return (value / unit).ToString(unit == 1 ? "#,0" : "#,0.#", CultureInfo.InvariantCulture) + name;
    }

    // The width of one day's bar in a plot of that width: thin, at most 24 and at least 2.
    public static double BarWidth(double plotWidth, int days) =>
        plotWidth > 0 && days > 0 ? Math.Clamp(plotWidth / days * 0.7, 2, 24) : 2;

    // The month's sum; what was not read adds nothing.
    public static long Total(IReadOnlyList<long?> values) => values.Sum(v => v ?? 0);
}
