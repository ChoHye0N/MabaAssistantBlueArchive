// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using Maba.Gui.ViewModels;

namespace Maba.Gui.Tests;

// The scale, the tick names and the bar width of the month charts. Every number is made up.
public static class ChartModelTests
{
    private static bool Sane(ChartScale scale) =>
        double.IsFinite(scale.Min) && double.IsFinite(scale.Max) && scale.Max > scale.Min &&
        scale.Ticks.All(double.IsFinite) && scale.Ticks.Contains(0) &&
        scale.Ticks.SequenceEqual(scale.Ticks.Order()) && scale.Ticks[0] == scale.Min && scale.Ticks[^1] == scale.Max;

    [TestCase]
    public static void ScaleSurvivesEmptyZeroAndNegativeMonths()
    {
        foreach (var fromZero in new[] { false, true })
        {
            T.Check(Sane(ChartModel.Scale([], fromZero)));
            T.Check(Sane(ChartModel.Scale([null, null, null], fromZero)));
            T.Check(Sane(ChartModel.Scale([0, null, 0], fromZero)));
            T.Check(ChartModel.Scale([0, 0], fromZero).Min == 0);
        }

        var one = ChartModel.Scale([null, 600000, null], fromZero: false);
        T.Check(Sane(one) && one.Min == 0 && one.Max >= 600000);

        var losses = ChartModel.Scale([-90, null, -40], fromZero: false);
        T.Check(Sane(losses) && losses.Max == 0 && losses.Min <= -90);

        var both = ChartModel.Scale([-90, 600], fromZero: false);
        T.Check(Sane(both) && both.Min <= -90 && both.Min < 0 && both.Max >= 600);

        // Bars that only go up never get a part below zero, whatever the values say.
        var up = ChartModel.Scale([420, 0, 290], fromZero: true);
        T.Check(Sane(up) && up.Min == 0 && up.Max >= 420);
        T.Check(ChartModel.Scale([-5, 300], fromZero: true).Min == 0);

        // Small and very large values keep a scale of whole steps.
        var small = ChartModel.Scale([1, 3], fromZero: true);
        T.Check(Sane(small) && small.Max >= 3 && small.Ticks.All(t => t == Math.Floor(t)));
        var large = ChartModel.Scale([long.MaxValue / 4, -long.MaxValue / 4], fromZero: false);
        T.Check(Sane(large) && large.Ticks.Count is >= 3 and <= 6);
    }

    [TestCase]
    public static void TicksAreRoundValues()
    {
        static void Round(ChartScale scale)
        {
            var step = scale.Ticks[1] - scale.Ticks[0];
            var lead = step / Math.Pow(10, Math.Floor(Math.Log10(step)));
            T.Check(new[] { 1.0, 2.0, 5.0 }.Any(n => Math.Abs(lead - n) < 1e-9));
            T.Check(scale.Ticks.All(t => Math.Abs(t / step - Math.Round(t / step)) < 1e-9));
            T.Check(scale.Ticks.Zip(scale.Ticks.Skip(1), (a, b) => b - a).All(d => Math.Abs(d - step) < 1e-6));
            T.Check(scale.Ticks.Count is >= 3 and <= 6);
        }
        var scale = ChartModel.Scale([300000, 600000, 1200000], fromZero: false);
        Round(scale);
        T.Check(scale.Min == 0 && scale.Max >= 1200000 && scale.Max <= 2000000);
        Round(ChartModel.Scale([-90, 600], fromZero: false));
        Round(ChartModel.Scale([-101, 299], fromZero: false));
        Round(ChartModel.Scale([420, 130, 290], fromZero: true));
        Round(ChartModel.Scale([7, 12, 9], fromZero: true));
        Round(ChartModel.Scale([-1200, -40, 8], fromZero: false));
    }

    [TestCase]
    public static void ShortNames()
    {
        T.Check(ChartModel.Short(2000000, "ko") == "200만" && ChartModel.Short(500000, "ko") == "50만");
        T.Check(ChartModel.Short(150000000, "ko") == "1.5억" && ChartModel.Short(100000000, "ko") == "1억");
        T.Check(ChartModel.Short(2000000, "en") == "2M" && ChartModel.Short(500000, "en") == "500K");
        T.Check(ChartModel.Short(0, "ko") == "0" && ChartModel.Short(0, "en") == "0");
        T.Check(ChartModel.Short(-1500000, "ko") == "-150만" && ChartModel.Short(-1500000, "en") == "-1.5M");
        T.Check(ChartModel.Short(420, "ko") == "420" && ChartModel.Short(420, "en") == "420");
        T.Check(ChartModel.Short(2500000000, "en") == "2.5B" && ChartModel.Short(15000, "ko") == "1.5만");
        T.Check(ChartModel.Short(1000, "en") == "1K" && ChartModel.Short(9999, "ko") == "9,999");
        T.Check(ChartModel.Short(2000000, "") == "2M");                 // any other language reads like English
    }

    [TestCase]
    public static void BarsStayThin()
    {
        T.Check(ChartModel.BarWidth(310, 31) is >= 6 and <= 8);
        T.Check(ChartModel.BarWidth(2000, 28) == 24);
        T.Check(ChartModel.BarWidth(30, 31) == 2);
        T.Check(ChartModel.BarWidth(0, 31) == 2 && ChartModel.BarWidth(310, 0) == 2 && ChartModel.BarWidth(double.NaN, 31) == 2);
    }

    [TestCase]
    public static void TheTotalLeavesOutWhatWasNotRead()
    {
        T.Check(ChartModel.Total([600000, null, -13000, 0]) == 587000);
        T.Check(ChartModel.Total([null, null]) == 0 && ChartModel.Total([]) == 0);
    }
}
