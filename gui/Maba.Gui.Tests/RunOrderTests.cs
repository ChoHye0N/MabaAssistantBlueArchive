// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Maba.Gui.Native;
using Maba.Gui.Services;
using Maba.Gui.ViewModels;
using Maba.Gui.Views;

namespace Maba.Gui.Tests;

// The run-order list: fixed first steps, the middle list the player orders, fixed last steps.
public static class RunOrderTests
{
    private static string Ids(IEnumerable<CoreTask> tasks) => string.Join(",", tasks.Select(t => t.Id));

    private static string Ids(IEnumerable<TaskItemViewModel> tasks) => string.Join(",", tasks.Select(t => t.Id));

    [TestCase]
    public static void BuildSplitsPinnedTasksFromTheMiddleList()
    {
        var parts = RunOrder.Build(Make.FiveTasks(), new[] { "shop", "cafe", "craft" });
        T.Check(Ids(parts.First) == "before");
        T.Check(Ids(parts.Middle) == "shop,cafe,craft");
        T.Check(Ids(parts.Last) == "info");
    }

    [TestCase]
    public static void APinnedOrUnknownIdInTheSavedOrderIsIgnored()
    {
        var parts = RunOrder.Build(Make.FiveTasks(), new[] { "info", "gone", "shop", "before", "cafe", "craft", "shop" });
        T.Check(Ids(parts.First) == "before");
        T.Check(Ids(parts.Middle) == "shop,cafe,craft");
        T.Check(Ids(parts.Last) == "info");
    }

    [TestCase]
    public static void ATaskMissingFromTheSavedOrderTakesItsPlaceFromTheData()
    {
        // Before the first listed task that follows it in the data; at the end when none does.
        T.Check(Ids(RunOrder.Build(Make.FiveTasks(), new[] { "shop", "cafe" }).Middle) == "craft,shop,cafe");
        T.Check(Ids(RunOrder.Build(Make.FiveTasks(), new[] { "craft", "cafe" }).Middle) == "craft,cafe,shop");
        T.Check(Ids(RunOrder.Build(Make.FiveTasks(), Array.Empty<string>()).Middle) == "cafe,craft,shop");
    }

    [TestCase]
    public static void PinnedIdsAreWhatANewProfileStartsWith()
    {
        T.Check(string.Join(",", RunOrder.PinnedIds(Make.FiveTasks())) == "before,info");
        T.Check(RunOrder.PinnedIds(new[] { Make.Task("cafe") }).Count == 0);
    }

    internal static MainViewModel Model(AppSettings settings) =>
        new(settings, new SettingsStore(), Dispatcher.CurrentDispatcher, null);

    internal static AppSettings Saved(params string[] order) => new()
    {
        Profiles = { new TaskProfile { Name = "p", SelectedTasks = { "cafe", "info" }, Order = order.ToList() } },
    };

    [TestCase]
    public static void TheListHasThreePartsAndFixedRowsSayWhereTheyStand()
    {
        Host.App();
        using var model = Model(Saved("shop", "cafe", "craft"));
        model.ShowTasks(Make.FiveTasks());
        T.Check(Ids(model.FirstTasks) == "before" && Ids(model.MiddleTasks) == "shop,cafe,craft" && Ids(model.LastTasks) == "info");
        T.Check(Ids(model.AllTasks) == "before,shop,cafe,craft,info");
        T.Check(model.FirstTasks[0].IsFixed && model.FirstTasks[0].FixedCaption == Strings.Get("Tasks.PinFirst"));
        T.Check(model.LastTasks[0].IsFixed && model.LastTasks[0].FixedCaption == Strings.Get("Tasks.PinLast"));
        T.Check(!model.MiddleTasks[0].IsFixed && model.MiddleTasks[0].FixedCaption == "");
        // A text that equals its key is a missing string.
        T.Check(Strings.Find("Tasks.PinFirst") != null && Strings.Find("Tasks.PinLast") != null && Strings.Find("Status.off") != null);
        // The marks on the rail: the first fixed step, the last one, plain steps between them.
        T.Check(model.FirstTasks[0].RailNode == "start" && model.LastTasks[0].RailNode == "end");
        T.Check(model.MiddleTasks.All(t => t.RailNode == "step"));
        // The rail's colour runs from the first row to the last.
        T.Check(model.FirstTasks[0].RailFade == 1.0 && model.LastTasks[0].RailFade == 0.0);
        T.Check(model.MiddleTasks[0].RailFade == 0.75 && model.MiddleTasks[2].RailFade == 0.25);
        // The line stops at the first and at the last mark.
        T.Check(!model.FirstTasks[0].RailAbove && model.FirstTasks[0].RailBelow);
        T.Check(model.LastTasks[0].RailAbove && !model.LastTasks[0].RailBelow);
        T.Check(model.MiddleTasks.All(t => t.RailAbove && t.RailBelow));
    }

    [TestCase]
    public static void AListWithoutFixedStepsHasPlainMarks()
    {
        Host.App();
        using var model = Model(Saved());
        model.ShowTasks(new[] { Make.Task("cafe"), Make.Task("shop") });
        T.Check(model.FirstTasks.Count == 0 && model.LastTasks.Count == 0 && Ids(model.MiddleTasks) == "cafe,shop");
        T.Check(model.MiddleTasks.All(t => t.RailNode == "step" && !t.IsFixed));
        T.Check(!model.MiddleTasks[0].RailAbove && !model.MiddleTasks[1].RailBelow);
        model.ShowTasks(new[] { Make.Task("cafe") });
        T.Check(model.MiddleTasks[0].RailFade == 1.0 && !model.MiddleTasks[0].RailAbove && !model.MiddleTasks[0].RailBelow);
    }

    [TestCase]
    public static void MovingATaskReordersTheMiddleListOnly()
    {
        Host.App();
        var settings = Saved();
        using var model = Model(settings);
        model.ShowTasks(Make.FiveTasks());
        model.MoveTaskTo(model.MiddleTasks[2], 0);                    // shop to the top
        T.Check(Ids(model.MiddleTasks) == "shop,cafe,craft");
        T.Check(string.Join(",", settings.Profiles[0].Order) == "shop,cafe,craft");   // no fixed id in the saved order
        T.Check(model.MiddleTasks[0].RailFade == 0.75);               // the colour belongs to the place, not the task
        model.MoveTaskTo(model.FirstTasks[0], 1);                     // a fixed row does not move
        model.MoveTaskTo(model.MiddleTasks[0], 7);                    // nor does anything move outside the list
        T.Check(Ids(model.AllTasks) == "before,shop,cafe,craft,info");
        model.ResetOrderCommand.Execute(null);
        T.Check(Ids(model.AllTasks) == "before,cafe,craft,shop,info" && settings.Profiles[0].Order.Count == 0);
    }

    [TestCase]
    public static void ANewProfileStartsWithTheFixedStepsOn()
    {
        Host.App();
        var fresh = new AppSettings();
        using (var model = Model(fresh))
        {
            T.Check(fresh.Profiles.Count == 1 && fresh.Profiles[0].SelectedTasks.Count == 0);
            model.ShowTasks(Array.Empty<CoreTask>());                 // data that did not load decides nothing
            model.ShowTasks(Make.FiveTasks());
            T.Check(string.Join(",", fresh.Profiles[0].SelectedTasks) == "before,info");
            T.Check(model.FirstTasks[0].IsSelected && model.LastTasks[0].IsSelected && !model.MiddleTasks[0].IsSelected);
            model.FirstTasks[0].IsSelected = false;                   // the player's choice from here on
            model.ShowTasks(Make.FiveTasks());
            T.Check(string.Join(",", fresh.Profiles[0].SelectedTasks) == "info");
        }
        // A profile that was saved keeps what it holds, fixed steps included.
        var saved = Saved();
        using (var model = Model(saved))
        {
            model.ShowTasks(Make.FiveTasks());
            T.Check(string.Join(",", saved.Profiles[0].SelectedTasks) == "cafe,info");
            T.Check(!model.FirstTasks[0].IsSelected);
        }
    }

    [TestCase]
    public static void ATaskThatIsOffSaysSo()
    {
        Host.App();
        using var model = Model(Saved());
        model.ShowTasks(Make.FiveTasks());
        var cafe = model.MiddleTasks[0];
        var craft = model.MiddleTasks[1];
        T.Check(cafe.IsSelected && cafe.ShortStatus == "");
        T.Check(!craft.IsSelected && craft.ShortStatus == Strings.Get("Status.off"));
        cafe.SetStatus("succeeded", "");
        T.Check(cafe.ShortStatus == Strings.Get("Status.succeeded"));
        cafe.IsSelected = false;
        T.Check(cafe.ShortStatus == Strings.Get("Status.off"));
        cafe.IsSelected = true;
        T.Check(cafe.ShortStatus == Strings.Get("Status.succeeded"));
        craft.IsSelected = true;
        T.Check(craft.ShortStatus == "");
    }

    // The three parts are three lists on the screen; a row's mark is what ties them to the one task
    // shown on the right.
    [TestCase]
    public static void TheTaskOnTheRightIsMarkedInWhicheverPartHoldsIt()
    {
        Host.App();
        using var model = Model(Saved());
        model.ShowTasks(Make.FiveTasks());
        model.FirstTasks[0].IsShown = true;                           // what choosing a row does
        T.Check(model.SelectedTask == model.FirstTasks[0]);
        model.MiddleTasks[1].IsShown = true;
        T.Check(model.SelectedTask == model.MiddleTasks[1] && !model.FirstTasks[0].IsShown);
        model.SelectedTask = model.LastTasks[0];
        T.Check(model.LastTasks[0].IsShown && !model.MiddleTasks[1].IsShown);
        model.ClearSelectedTaskCommand.Execute(null);
        T.Check(model.SelectedTask == null && model.AllTasks.All(t => !t.IsShown));
        model.MiddleTasks[0].IsShown = true;
        model.MiddleTasks[0].IsShown = false;                         // the row lost its mark: nothing is shown
        T.Check(model.SelectedTask == null);
        // The task stays shown when the list is built again (another order, the data read again).
        model.LastTasks[0].IsShown = true;
        model.ShowTasks(Make.FiveTasks());
        T.Check(model.SelectedTask == model.LastTasks[0] && model.LastTasks[0].IsShown);
        T.Check(model.AllTasks.Count(t => t.IsShown) == 1);
    }

    // What the first and the last fixed step read is what the run changed; no task id is named in the program.
    [TestCase]
    public static void TheFixedStepsGiveTheChangeOfARun()
    {
        Host.App();
        var settings = Saved();
        using var model = Model(settings);
        model.ShowTasks(Make.FiveTasks());
        // Events as Core sends them: JSON text.
        static JsonObject Event(string json) => JsonNode.Parse(json)!.AsObject();
        static JsonObject Read(string id, long credits) => Event(
            $$$"""{"type":"task","id":"{{{id}}}","status":"succeeded","values":{"uid":1,"credits":{{{credits}}}}}""");
        model.OnCoreEvent(Read("before", 100));
        model.OnCoreEvent(Read("cafe", 999));      // a task in the middle that reports values changes nothing
        model.OnCoreEvent(Read("info", 150));
        model.OnCoreEvent(Event("""{"type":"run","status":"finished","ok":true,"cancelled":false}"""));
        T.Check(settings.LastRun != null && settings.LastRun.CreditsChange == 50);
        T.Check(model.LastTasks[0].ShortStatus == Strings.Get("Status.succeeded"));
    }

    private static IEnumerable<T> All<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); ++i)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T hit) yield return hit;
            foreach (var deeper in All<T>(child)) yield return deeper;
        }
    }

    // The tasks screen laid out with the five tasks; its rows from top to bottom.
    private static (TasksView View, List<ListBoxItem> Rows) Screen(MainViewModel model)
    {
        var view = new TasksView { DataContext = model };
        view.Measure(new Size(936, 480));
        view.Arrange(new Rect(0, 0, 936, 480));
        view.UpdateLayout();
        return (view, All<ListBoxItem>(view).OrderBy(r => r.TranslatePoint(new Point(0, 0), view).Y).ToList());
    }

    private static TaskItemViewModel Task(ListBoxItem row) => (TaskItemViewModel)row.DataContext;

    // Drawn in the row: a collapsed element has no size.
    private static bool Drawn(FrameworkElement? element) => element is { ActualWidth: > 0, ActualHeight: > 0 };

    private static System.Windows.Shapes.Path Node(ListBoxItem row) =>
        All<System.Windows.Shapes.Path>(row).Last(p => p.Width == 14 && p.StrokeThickness == 2);

    // The check box of a row has no text of its own: it is the box alone, and the row is as high as
    // its one line of text needs (thirteen tasks fit in the window at its usual size).
    [TestCase]
    public static void ARowOfTheListIsOneLineHigh()
    {
        Host.App();
        using var model = Model(Saved("shop", "cafe", "craft"));
        model.ShowTasks(Make.FiveTasks());
        var (_, rows) = Screen(model);
        var middle = rows.Where(r => All<CheckBox>(r).Any(c => c.Name == "Check" && Drawn(c))).ToList();
        T.Check(middle.Count == 3);
        foreach (var row in middle)
        {
            var box = All<CheckBox>(row).First(c => c.Name == "Check");
            T.Check(box.ActualWidth <= 22 && Math.Abs(box.ActualWidth - box.ActualHeight) < 0.01);
            T.Check(row.ActualHeight <= 36);
        }
    }

    [TestCase]
    public static void TheScreenDrawsTheThreePartsAsOneColumn()
    {
        Host.App();
        using var model = Model(Saved("shop", "cafe", "craft"));
        model.ShowTasks(Make.FiveTasks());
        var (view, rows) = Screen(model);
        T.Check(string.Join(",", rows.Select(r => Task(r).Id)) == "before,shop,cafe,craft,info");
        if (rows.Count != 5) return;
        // One column: the fixed rows stand exactly over and under the rows of the list.
        T.Check(rows.Select(r => Math.Round(r.TranslatePoint(new Point(0, 0), view).X)).Distinct().Count() == 1);
        T.Check(rows.Select(r => Math.Round(r.ActualWidth)).Distinct().Count() == 1);
        // Rows touch (2 px between their grounds), so the rail has no gap from the first row to the last.
        for (var i = 1; i < rows.Count; ++i)
        {
            var above = rows[i - 1].TranslatePoint(new Point(0, rows[i - 1].ActualHeight), view).Y;
            var gap = rows[i].TranslatePoint(new Point(0, 0), view).Y - above;
            if (Math.Abs(gap - 2) >= 0.01) Console.WriteLine($"  between {Task(rows[i - 1]).Id} and {Task(rows[i]).Id}: {gap}");
            T.Check(Math.Abs(gap - 2) < 0.01);
        }
    }

    [TestCase]
    public static void ALongListScrollsBetweenTheFixedRows()
    {
        Host.App();
        using var model = Model(Saved());
        var tasks = new List<CoreTask> { Make.Task("before", "first") };
        tasks.AddRange(Enumerable.Range(1, 30).Select(i => Make.Task("task" + i)));
        tasks.Add(Make.Task("info", "last"));
        model.ShowTasks(tasks);
        var (view, rows) = Screen(model);
        T.Check(rows.Count == 32);                                    // every row is kept, in view or not
        var card = (FrameworkElement)VisualTreeHelper.GetParent(VisualTreeHelper.GetParent(view.FindName("TaskList") as ListBox));
        double Top(ListBoxItem row) => row.TranslatePoint(new Point(0, 0), card).Y;
        var first = rows.Single(r => Task(r).Id == "before");
        var last = rows.Single(r => Task(r).Id == "info");
        // The fixed rows stay in the card, the first over the list and the last under it.
        T.Check(Top(first) >= 0 && Top(last) + last.ActualHeight <= card.ActualHeight + 0.01);
        var list = (ListBox)view.FindName("TaskList");
        var listTop = list.TranslatePoint(new Point(0, 0), card).Y;
        T.Check(Top(first) + first.ActualHeight <= listTop + 1.01 && Top(last) >= listTop + list.ActualHeight - 1.01);
        var scroll = VisualSearch.FindChild<ScrollViewer>(list);
        T.Check(scroll != null && scroll.ScrollableHeight > 0);
        if (scroll == null) return;
        // At the end of the list its last row stands right over the last fixed row: an empty strip
        // there would cut the rail.
        scroll.ScrollToEnd();
        view.UpdateLayout();
        var lastOfList = rows.Single(r => Task(r).Id == "task30");
        T.Check(Math.Abs(Top(last) - (Top(lastOfList) + lastOfList.ActualHeight) - 2) < 0.01);
    }

    // Declared in another order (the last part is laid out before the list between), so the order of
    // the keyboard is set by hand.
    [TestCase]
    public static void TheKeyboardVisitsThePartsFromTopToBottom()
    {
        Host.App();
        using var model = Model(Saved());
        model.ShowTasks(Make.FiveTasks());
        var view = Screen(model).View;
        var lists = new[] { "FirstList", "TaskList", "LastList" }.Select(n => (ListBox)view.FindName(n)).ToList();
        T.Check(lists[0].TabIndex < lists[1].TabIndex && lists[1].TabIndex < lists[2].TabIndex);
        var parent = VisualTreeHelper.GetParent(lists[1]);
        T.Check(lists.All(l => VisualTreeHelper.GetParent(l) == parent));
        T.Check(KeyboardNavigation.GetTabNavigation(parent) == KeyboardNavigationMode.Local);
    }

    [TestCase]
    public static void AFixedRowHasACaptionAndASwitchAndNoGrip()
    {
        Host.App();
        var settings = Saved();
        using var model = Model(settings);
        model.ShowTasks(Make.FiveTasks());
        var rows = Screen(model).Rows;
        if (rows.Count != 5) { T.Check(false); return; }
        foreach (var row in rows)
        {
            var fixedRow = Task(row).IsFixed;
            var check = All<CheckBox>(row).FirstOrDefault();
            var toggle = All<ToggleButton>(row).FirstOrDefault(b => b is not CheckBox);
            var grip = All<FrameworkElement>(row).FirstOrDefault(e => e.Cursor == Cursors.SizeAll);
            var caption = All<TextBlock>(row).FirstOrDefault(b => b.Text == Task(row).FixedCaption && b.Text.Length > 0);
            T.Check(Drawn(toggle) == fixedRow && Drawn(check) == !fixedRow);
            T.Check(Drawn(grip) == !fixedRow);
            // Nothing can be dropped on a fixed row: no task takes its place.
            T.Check(All<Border>(row).Single(b => b.Name == "Row").AllowDrop == !fixedRow);
            T.Check(Drawn(caption) == fixedRow);
            T.Check(All<TextBlock>(row).Any(b => b.Text == Task(row).Name && Drawn(b)));
            T.Check(AutomationProperties.GetName(row) == Task(row).Name);
        }
        // The switch is the task's on and off, saved with the other selected tasks.
        var first = All<ToggleButton>(rows[0]).First(b => b is not CheckBox);
        T.Check(first.IsChecked == false);
        first.IsChecked = true;
        T.Check(model.FirstTasks[0].IsSelected && settings.Profiles[0].SelectedTasks.Contains("before"));
        // During a run nothing in the list can be changed.
        model.IsRunning = true;
        T.Check(rows.All(r => All<ToggleButton>(r).Where(Drawn).All(b => !b.IsEnabled)));
        T.Check(rows.Where(r => !Task(r).IsFixed).All(r => !All<FrameworkElement>(r).First(e => e.Cursor == Cursors.SizeAll).IsEnabled));
        model.IsRunning = false;
        T.Check(rows.All(r => All<ToggleButton>(r).Where(Drawn).All(b => b.IsEnabled)));
    }

    [TestCase]
    public static void ChoosingARowInAnyPartShowsItsTask()
    {
        Host.App();
        using var model = Model(Saved());
        model.ShowTasks(Make.FiveTasks());
        var rows = Screen(model).Rows;
        if (rows.Count != 5) { T.Check(false); return; }
        rows[0].IsSelected = true;                                    // what a click on the row does
        T.Check(model.SelectedTask?.Id == "before");
        rows[2].IsSelected = true;
        T.Check(model.SelectedTask?.Id == "craft" && !rows[0].IsSelected);
        rows[4].IsSelected = true;
        T.Check(model.SelectedTask?.Id == "info" && !rows[2].IsSelected && rows[4].IsSelected);
        model.ClearSelectedTaskCommand.Execute(null);
        T.Check(rows.All(r => !r.IsSelected));
    }

    [TestCase]
    public static void TheRailMarksTheEndsAndWhichTasksAreOn()
    {
        Host.App();
        using var model = Model(Saved());                             // on: cafe, info
        model.ShowTasks(Make.FiveTasks());
        var rows = Screen(model).Rows;
        if (rows.Count != 5) { T.Check(false); return; }
        // Three shapes: the first fixed step, the steps between, the last fixed step.
        var shapes = rows.Select(r => Node(r).Data.ToString()).ToList();
        T.Check(shapes[1] == shapes[2] && shapes[2] == shapes[3]);
        T.Check(shapes[0] != shapes[1] && shapes[4] != shapes[1] && shapes[0] != shapes[4]);
        // Filled when the task is on, hollow (the card's ground inside the outline) when it is off.
        foreach (var row in rows)
        {
            var node = Node(row);
            T.Check((node.Fill == node.Stroke) == Task(row).IsSelected);
            T.Check(Task(row).IsSelected || node.Fill == Application.Current.FindResource("Maba.Panel"));
        }
        model.MiddleTasks[1].IsSelected = true;
        T.Check(Node(rows[2]).Fill == Node(rows[2]).Stroke);
        // The rail is drawn in its end colour and, over it, in its start colour at the row's fade.
        foreach (var row in rows)
        {
            var layers = All<System.Windows.Shapes.Path>(row).Where(p => p.Width == 14 && p.StrokeThickness == 2).ToList();
            T.Check(layers.Count == 2);
            if (layers.Count != 2) continue;
            T.Check(layers[0].Stroke == Application.Current.FindResource("Maba.RailB"));
            T.Check(layers[1].Stroke == Application.Current.FindResource("Maba.RailA"));
            var top = (FrameworkElement)layers[1].TemplatedParent;
            T.Check(top.Opacity == Task(row).RailFade && ((FrameworkElement)layers[0].TemplatedParent).Opacity == 1.0);
            // The line stops at the mark of the first and of the last row.
            var lines = All<System.Windows.Shapes.Rectangle>(top).Where(r => r.Width == 2).ToList();
            T.Check(lines.Count == 2 && (lines[0].Visibility == Visibility.Visible) == Task(row).RailAbove &&
                    (lines[1].Visibility == Visibility.Visible) == Task(row).RailBelow);
        }
    }
}
