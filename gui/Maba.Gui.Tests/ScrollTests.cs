// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Maba.Gui.ViewModels;
using Maba.Gui.Views;

namespace Maba.Gui.Tests;

// The scroll bar has a column of its own: it never lies over what it scrolls.
public static class ScrollTests
{
    private static void Lay(FrameworkElement view, double width, double height)
    {
        view.Measure(new Size(width, height));
        view.Arrange(new Rect(0, 0, width, height));
        view.UpdateLayout();
    }

    // The upright bars that are drawn, each with the content it scrolls.
    private static List<(ScrollBar Bar, ScrollContentPresenter Content)> Bars(FrameworkElement root) =>
        Look.All<ScrollViewer>(root)
            .Select(v => (Bar: Look.All<ScrollBar>(v).FirstOrDefault(b => b.Orientation == Orientation.Vertical && ReferenceEquals(b.TemplatedParent, v)),
                          Content: Look.All<ScrollContentPresenter>(v).FirstOrDefault(c => ReferenceEquals(c.TemplatedParent, v))))
            .Where(p => p.Bar != null && p.Content != null && Look.Drawn(p.Bar)).Select(p => (p.Bar!, p.Content!)).ToList();

    // `gap`: the least room between the content and the bar.
    private static bool Apart(FrameworkElement root, int expected, double gap = 0)
    {
        var bars = Bars(root);
        var ok = bars.Count == expected;
        if (!ok) Console.WriteLine($"  {root.GetType().Name}: {bars.Count} bars, expected {expected}");
        foreach (var (bar, content) in bars)
        {
            var left = Look.Box(bar, root).Left;
            var right = Look.Box(content, root).Right;
            if (right + gap <= left + 0.01) continue;
            Console.WriteLine($"  {root.GetType().Name}: content to {right:0.#}, bar from {left:0.#}");
            ok = false;
        }
        return ok;
    }

    [TestCase]
    public static void TheBarTakesRoomOnlyWhileThereIsSomethingToScroll()
    {
        Host.App();
        foreach (var (height, bars) in new[] { (900, 1), (90, 0) })
        {
            var content = new Border { Height = height };
            var viewer = ControlStyleTests.Stock<ScrollViewer>();
            viewer.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            viewer.Padding = new Thickness(20, 16, 20, 16);
            viewer.Content = content;
            var root = new Border { Child = viewer };
            Lay(root, 300, 200);
            T.Check(Apart(root, bars, 4));
            var box = Look.Box(content, root);
            T.Check(box.Left == 20 && (bars == 1 ? box.Width is > 220 and < 260 : box.Width == 260));
        }
    }

    [TestCase]
    public static void NoScreenHasItsBarOverItsContent()
    {
        Host.App();
        using var model = RunOrderTests.Model(RunOrderTests.Saved());
        // A task with more settings than the pane holds.
        var full = Make.Task("full", "", Enumerable.Range(1, 12).Select(i =>
            new Maba.Gui.Native.CoreSetting("switch" + i, "bool", null, null, null, Array.Empty<string>(), "", "", new Dictionary<string, string>())).ToArray());
        model.ShowTasks(new[] { Make.Task("before", "first"), full }
            .Concat(Enumerable.Range(1, 30).Select(i => Make.Task("task" + i))).Append(Make.Task("info", "last")).ToList());
        model.SelectedTask = model.MiddleTasks.First(t => t.Id == "full");
        for (var i = 0; i < 100; ++i) model.Log.Add(new LogEntry(new DateTime(2026, 12, 18, 9, 5, 7), "info", "line " + i));

        var tasks = new TasksView { DataContext = model };
        Lay(tasks, 936, 480);
        T.Check(Apart(tasks, 2));                                    // the run order and the chosen task
        var settings = new SettingsView { DataContext = model };
        Lay(settings, 936, 480);
        T.Check(Apart(settings, 1));
        var log = new LogView { DataContext = model };
        Lay(log, 936, 480);
        T.Check(Apart(log, 1));
    }
}
