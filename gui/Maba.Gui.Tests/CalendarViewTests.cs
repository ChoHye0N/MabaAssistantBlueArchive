// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Maba.Gui.Services;
using Maba.Gui.ViewModels;
using Maba.Gui.Views;
using Path = System.Windows.Shapes.Path;

namespace Maba.Gui.Tests;

// The calendar screen laid out without a window, and the calendar of the program itself.
// Every number is made up.
public static class CalendarViewTests
{
    // All the screen asks of its data: a calendar.
    private sealed record Screen(CalendarViewModel Calendar);

    private static readonly TimeZoneInfo Seoul = TimeZoneInfo.CreateCustomTimeZone("test+9", TimeSpan.FromHours(9), "test+9", "test+9");

    private static RunRecord Run(string day, params string[] tasks) => CalendarViewModelTests.Run(day, tasks);

    private static (CalendarView View, CalendarViewModel Model) Show(IReadOnlyList<RunRecord> records, double width = 936)
    {
        Host.App();
        var model = new CalendarViewModel(() => records, () => new DateOnly(2026, 12, 18), uid => "account " + uid, Strings.Find, Seoul);
        var view = new CalendarView { DataContext = new Screen(model) };
        Look.Lay(view, width);
        return (view, model);
    }

    // December with one day of every state: the 1st done, the 2nd with a failure, the 3rd ended by an
    // error, the 4th stopped, the 5th without a run.
    private static List<RunRecord> EveryState()
    {
        var done = Run("2026-12-01", "cafe=succeeded", "mail_claim_all=succeeded").Figures(1000000, 1600000, 1200, 1290);
        done.ApUsed = new() { ["spend_mission"] = 290 };
        var failed = Run("2026-12-02", "cafe=succeeded", "shop=failed|the shop did not open").Figures(1600000, 1300000, 1290, 1170);
        var error = Run("2026-12-03");
        error.Error = "the game did not start";
        var stopped = Run("2026-12-04", "cafe=succeeded", "shop=cancelled");
        stopped.Cancelled = true;
        return [done, failed, error, stopped];
    }

    // The screen with a full day chosen.
    internal static CalendarView Filled()
    {
        var (view, model) = Show(EveryState());
        model.SelectedCell = Day(model, 1);
        return view;
    }

    private static ListBoxItem Item(ListBox list, object item) => (ListBoxItem)list.ItemContainerGenerator.ContainerFromItem(item);

    private static DayCell Day(CalendarViewModel model, int day) => model.Days.First(d => d.Date == new DateOnly(model.Year, model.Month, day));

    private static string[] Shown(FrameworkElement view) =>
        Look.All<TextBlock>(view).Where(Look.Drawn).Select(Look.Says).ToArray();

    [TestCase]
    public static void EveryStateHasItsOwnMarkAndWord()
    {
        var (view, model) = Show(EveryState());
        var marks = new List<string>();
        var words = new List<string>();
        for (var day = 1; day <= 5; ++day)
        {
            var item = Item(view.DayList, Day(model, day));
            var icon = Look.All<Path>(item).Single();
            T.Check(Look.Drawn(icon) && icon.Data is not null);
            marks.Add(icon.Data?.ToString() ?? "");
            var texts = Look.All<TextBlock>(item).Where(Look.Drawn).Select(Look.Says).ToList();
            T.Check(texts.Count == 2 && texts[0] == day.ToString());
            words.Add(texts.Count == 2 ? texts[1] : "");
        }
        T.Check(marks.Distinct().Count() == 5);                         // five shapes, not one shape in five colours
        T.Check(words.SequenceEqual(new[]
        {
            Strings.Format("Calendar.State.Done", 2), Strings.Format("Calendar.State.Failed", 1), Strings.Get("Calendar.State.RunError"),
            Strings.Get("Calendar.State.Stopped"), Strings.Get("Calendar.State.NoRun"),
        }));
        T.Check(words.All(w => w.Length > 0 && !w.StartsWith("Calendar.", StringComparison.Ordinal)));
        // The header counts the days that ran; the legend names the marks and the day's change.
        T.Check(Shown(view).Contains(Strings.Format("Calendar.RanDays", 4, 18)) && Shown(view).Contains(model.MonthTitle));
        T.Check(Shown(view).Contains(Strings.Get("Calendar.AllDone")) && Shown(view).Contains(Strings.Get("Calendar.HasFailed")));
    }

    [TestCase]
    public static void TodayTheChosenDayAndTheFutureShowByShape()
    {
        var (view, model) = Show(EveryState());
        Border Part(DayCell cell, string name)
        {
            var item = Item(view.DayList, cell);
            return name == "Box" ? (Border)item.Template.FindName("Box", item) : Look.All<Border>(item).First(b => b.Name == name);
        }
        var accent = view.FindResource("Maba.Accent");
        // Chosen at first: today. Its cell has the outline, its number the amber rectangle.
        T.Check(Item(view.DayList, Day(model, 18)).IsSelected);
        T.Check(Part(Day(model, 18), "Box").BorderBrush == accent && Part(Day(model, 17), "Box").BorderBrush != accent);
        T.Check(Part(Day(model, 18), "Chip").Background == view.FindResource("Maba.Amber"));
        T.Check(Part(Day(model, 18), "Chip").BorderBrush == view.FindResource("Maba.AmberLine"));
        T.Check(Part(Day(model, 17), "Chip").Background != view.FindResource("Maba.Amber"));

        // A click on another day (the list chooses it) moves the outline and fills the panel.
        view.DayList.SelectedItem = Day(model, 2);
        Look.Lay(view, 936);
        T.Check(model.SelectedDay == new DateOnly(2026, 12, 2));
        T.Check(Part(Day(model, 2), "Box").BorderBrush == accent && Part(Day(model, 18), "Box").BorderBrush != accent);
        T.Check(Shown(view).Contains(model.Panel.Title) && Shown(view).Contains(Strings.Get("Calendar.HasFailed")));
        T.Check(Shown(view).Contains("the shop did not open") && Shown(view).Contains(model.Panel.Resources[0].Change));

        // A day that ended with an error says which.
        T.Check(!Shown(view).Contains("the game did not start"));
        view.DayList.SelectedItem = Day(model, 3);
        Look.Lay(view, 936);
        T.Check(Shown(view).Contains("the game did not start") && Shown(view).Contains(Strings.Get("Calendar.State.RunError")));

        // A day still to come cannot take the choice or the focus; a cell before the 1st shows nothing.
        var future = Item(view.DayList, Day(model, 25));
        T.Check(!future.IsEnabled && Look.All<TextBlock>(future).Count(Look.Drawn) == 1);
        T.Check(Item(view.DayList, model.Days[0]).Visibility == Visibility.Hidden);
    }

    [TestCase]
    public static void TheChosenDaysBarIsMarkedAndAClickOnABarChoosesItsDay()
    {
        var (view, model) = Show(EveryState());
        model.Select(new DateOnly(2026, 12, 1));
        Look.Lay(view, 936);
        var charts = Look.All<ListBox>(view).Where(l => l != view.DayList && l != view.RowList && Look.Drawn(l)).ToList();
        T.Check(charts.Count == 3);
        if (charts.Count != 3) return;
        var credits = charts[0];
        T.Check(credits.Items.Count == 31);
        ListBoxItem Bar(int day) => Item(credits, model.Charts[0].Bars[day - 1]);
        Border Part(int day, string name) => (Border)Bar(day).Template.FindName(name, Bar(day));

        T.Check(Bar(1).IsSelected && Part(1, "Mark").Visibility == Visibility.Visible);
        T.Check(Part(1, "Bar").Background == view.FindResource("Maba.Accent"));
        T.Check(!Bar(2).IsSelected && Part(2, "Mark").Visibility != Visibility.Visible);
        T.Check(Part(2, "Bar").Background == view.FindResource("Maba.Bar"));
        // Thin bars inside the plot; a day without a value has no bar and takes neither pointer nor focus.
        T.Check(Look.Drawn(Part(1, "Bar")) && Part(1, "Bar").ActualWidth is >= 2 and <= 24);
        T.Check(!Bar(5).IsEnabled && !Look.Drawn(Part(5, "Bar")) && !Bar(3).IsEnabled);
        T.Check(Part(2, "Bar").CornerRadius == new CornerRadius(0, 0, 2, 2) && Part(1, "Bar").CornerRadius == new CornerRadius(2, 2, 0, 0));

        credits.SelectedItem = model.Charts[0].Bars[1];                // what a click on the bar of the 2nd does
        Look.Lay(view, 936);
        T.Check(model.SelectedDay == new DateOnly(2026, 12, 2) && Item(view.DayList, Day(model, 2)).IsSelected);
        T.Check(Part(2, "Mark").Visibility == Visibility.Visible && Part(1, "Mark").Visibility != Visibility.Visible);
        // The other charts follow: the chosen day is marked there too, also where it has no bar.
        var ap = charts[2];
        var place = Item(ap, model.Charts[2].Bars[1]);
        T.Check(place.IsSelected && !place.IsEnabled);

        // The readout names the chosen day; each chart names its total.
        T.Check(Shown(view).Contains(model.Readout) && model.Readout.Length > 0);
        T.Check(model.Charts.All(c => Shown(view).Contains(c.Title) && Shown(view).Contains(c.Total)));
    }

    // The pointer over a bar puts that day on the readout line; away from the bars it is the chosen day again.
    [TestCase]
    public static void TheReadoutFollowsThePointerOverABar()
    {
        var (view, model) = Show(EveryState());
        model.Select(new DateOnly(2026, 12, 1));
        Look.Lay(view, 936);
        var credits = Look.All<ListBox>(view).First(l => l != view.DayList && l != view.RowList && Look.Drawn(l));
        var bar = Item(credits, model.Charts[0].Bars[1]);
        var chosen = model.Readout;
        bar.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0) { RoutedEvent = UIElement.MouseEnterEvent });
        T.Check(model.HoverCell == Day(model, 2) && model.Readout != chosen && model.Readout.StartsWith(Day(model, 2).DateShort, StringComparison.Ordinal));
        T.Check(model.SelectedDay == new DateOnly(2026, 12, 1));        // looking is not choosing
        Look.Lay(view, 936);
        T.Check(Shown(view).Contains(model.Readout));
        bar.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0) { RoutedEvent = UIElement.MouseLeaveEvent });
        T.Check(model.HoverCell is null && model.Readout == chosen);
    }

    // A box of the theme, also in a style made from it.
    private static bool IsBlock(Border border) => border.FindResource("Maba.Block") is Style block
        && (ReferenceEquals(border.Style, block) || ReferenceEquals(border.Style?.BasedOn, block));

    // Every day is a box of its own with a gap to the next; a day still to come is a flat field, so
    // the days that can be chosen stand out.
    [TestCase]
    public static void EveryDayStandsInABoxOfItsOwn()
    {
        var (view, model) = Show(EveryState());
        Border Box(int day)
        {
            var item = Item(view.DayList, Day(model, day));
            return (Border)item.Template.FindName("Box", item);
        }
        foreach (var day in new[] { 1, 5, 17 })
            T.Check(Box(day).BorderBrush == view.FindResource("Maba.Rule") && Box(day).BorderThickness == new Thickness(1));
        foreach (var day in new[] { 19, 25, 31 })
            T.Check(Box(day).BorderBrush == Brushes.Transparent && Box(day).Background == view.FindResource("Maba.Bg"));
        T.Check(Box(18).BorderBrush == view.FindResource("Maba.Accent") && Box(18).Background == view.FindResource("Maba.Sel"));
        T.Check(Look.Box(Box(2), view).Left - Look.Box(Box(1), view).Right >= 3);
        T.Check(Look.Box(Box(8), view).Top - Look.Box(Box(1), view).Bottom >= 3);
    }

    // The rows of the table: every other one has a ground, and a line stands under the column names.
    [TestCase]
    public static void EveryOtherRowOfTheTableHasAGround()
    {
        var (view, model) = Show(EveryState());
        model.Select(new DateOnly(2026, 12, 5));                         // no run: no row is chosen
        model.ShowTable = true;
        Look.Lay(view, 936);
        Border Box(int row)
        {
            var item = Item(view.RowList, model.Rows[row]);
            return (Border)item.Template.FindName("Box", item);
        }
        var ground = view.FindResource("Maba.Bg");
        T.Check(Box(0).Background != ground && Box(1).Background == ground && Box(2).Background != ground && Box(3).Background == ground);
        var line = Look.All<Border>(view).SingleOrDefault(b => b.Name == "TableHead");
        T.Check(line is not null && Look.Drawn(line) && line.BorderThickness == new Thickness(0, 0, 0, 1) && line.BorderBrush == view.FindResource("Maba.Line2"));
        T.Check(line is not null && Look.Box(line, view).Bottom <= Look.Box(Box(0), view).Top);
        view.RowList.SelectedItem = model.Rows[1];                       // the choice stands over the ground
        Look.Lay(view, 936);
        T.Check(Box(1).Background == view.FindResource("Maba.Sel"));
    }

    // A chart is a box of its own, and the weeks of the month take turns on a ground, without a gap
    // between two days of one week.
    [TestCase]
    public static void EveryChartIsABoxWithItsWeeksApart()
    {
        var (view, model) = Show(EveryState());
        var charts = Look.All<ListBox>(view).Where(l => l != view.DayList && l != view.RowList && Look.Drawn(l)).ToList();
        T.Check(charts.Count == 3);
        var outline = view.FindResource("Maba.Rule");
        foreach (var chart in charts)
            T.Check(Look.All<Border>(view).Count(b => IsBlock(b) && b.BorderBrush == outline && b.IsAncestorOf(chart)) == 1);
        var bars = model.Charts[0].Bars;
        // December 2026 begins on a Tuesday: the 1st to the 5th are its first week, the 6th to the 12th its second.
        T.Check(string.Concat(bars.Select(b => b.InEvenWeek ? "x" : ".")) == ".....xxxxxxx.......xxxxxxx.....");
        var weeks = Look.All<ItemsControl>(view).First(i => i.Name == "Weeks" && Look.Drawn(i));
        Border Part(int day) => Look.All<Border>(weeks.ItemContainerGenerator.ContainerFromIndex(day - 1)).Single(b => b.Name == "Week");
        var ground = view.FindResource("Maba.Bg");
        T.Check(Part(5).Background != ground && Part(6).Background == ground && Part(12).Background == ground && Part(13).Background != ground);
        T.Check(Look.Box(Part(7), view).Left <= Look.Box(Part(6), view).Right + 0.01);
        // As high as the plot, and as wide as the bars over it.
        T.Check(Part(6).ActualHeight == CalendarViewModel.PlotHeight);
        T.Check(Math.Abs(Look.Box(Part(6), view).Left - Look.Box(Item(charts[0], bars[5]), view).Left) < 0.01);
    }

    // The parts of the chosen day: AP, the two balances, done, skipped, failed.
    [TestCase]
    public static void ThePartsOfTheChosenDayStandInBoxes()
    {
        var (view, model) = Show(EveryState());
        model.SelectedCell = Day(model, 2);
        Look.Lay(view, 936);
        Border? BoxOf(string text) => Look.All<Border>(view).SingleOrDefault(b => IsBlock(b) && Look.Drawn(b)
            && Look.All<TextBlock>(b).Any(t => Look.Says(t) == text));
        var boxes = new[] { model.Panel.ApUsed, model.Panel.Resources[0].Change, model.Panel.DoneTitle, model.Panel.SkippedTitle, model.Panel.FailedTitle }
            .Select(BoxOf).ToList();
        T.Check(boxes.All(b => b is not null) && boxes.Distinct().Count() == 5);
        if (boxes.Any(b => b is null)) return;
        for (var i = 1; i < boxes.Count; ++i)
            T.Check(Look.Box(boxes[i]!, view).Top - Look.Box(boxes[i - 1]!, view).Bottom >= 6);
        T.Check(Look.All<TextBlock>(boxes[4]!).Any(t => Look.Says(t) == "the shop did not open"));
    }

    // Tab into a list goes to the chosen day, not to the list's first item. Where the chosen day has
    // no item that can take the focus (no bar on that day), the list is entered as the framework does it.
    [TestCase]
    public static void FocusEntersAListAtTheChosenDay()
    {
        var (view, model) = Show(EveryState());
        T.Check(CalendarView.EntryItem(view.DayList) == Item(view.DayList, Day(model, 18)));
        model.Select(new DateOnly(2026, 12, 2));
        Look.Lay(view, 936);
        T.Check(CalendarView.EntryItem(view.DayList) == Item(view.DayList, Day(model, 2)));
        var charts = Look.All<ListBox>(view).Where(l => l != view.DayList && l != view.RowList && Look.Drawn(l)).ToList();
        T.Check(charts.Count == 3);
        if (charts.Count != 3) return;
        T.Check(CalendarView.EntryItem(charts[0]) == Item(charts[0], model.Charts[0].Bars[1]));
        T.Check(CalendarView.EntryItem(charts[2]) is null);            // no AP was read on the 2nd: no bar to go to
    }

    [TestCase]
    public static void TheTableShowsTheSameMonth()
    {
        var (view, model) = Show(EveryState());
        T.Check(!Look.Drawn(view.RowList));
        model.ShowTable = true;
        Look.Lay(view, 936);
        T.Check(Look.Drawn(view.RowList) && view.RowList.Items.Count == 4);
        T.Check(Look.All<ListBox>(view).Count(Look.Drawn) == 2);        // the days and the rows: no chart
        foreach (var text in new[] { "Calendar.Date", "Account.Credits", "Account.Pyroxene", "Calendar.ApUsed", "Calendar.Result" })
            T.Check(Shown(view).Contains(Strings.Get(text)));
        var first = Item(view.RowList, model.Rows[0]);
        var texts = Look.All<TextBlock>(first).Where(Look.Drawn).Select(Look.Says).ToList();
        T.Check(texts.SequenceEqual(new[] { model.Rows[0].DateShort, "+600,000", "+90", "290", model.Rows[0].Word }));
        T.Check(Look.All<Path>(first).Count(Look.Drawn) == 1);          // the result has its mark here too
        view.RowList.SelectedItem = model.Rows[1];
        T.Check(model.SelectedDay == new DateOnly(2026, 12, 2));
    }

    // Amounts stand under each other in the day's panel and in the table. The family's own figures
    // differ in width (a 1 is narrower than a 0), so the screen asks for its figures of one width.
    [TestCase]
    public static void FiguresOnTheCalendarAllHaveOneWidth()
    {
        var (view, _) = Show(EveryState());
        var family = (FontFamily)Application.Current.FindResource("Maba.Font");
        var narrow = new TextBlock { Text = "1111111", FontFamily = family };
        var wide = new TextBlock { Text = "0000000", FontFamily = family };
        var panel = Look.All<Panel>(view).First();
        panel.Children.Add(narrow);
        panel.Children.Add(wide);
        narrow.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        wide.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        T.Check(wide.DesiredSize.Width > 20);
        T.Check(Math.Abs(narrow.DesiredSize.Width - wide.DesiredSize.Width) < 0.01);
    }

    // A day without a run is chosen in the grid while the table is shown: no row stays marked, and
    // the row that was marked before can be chosen again.
    [TestCase]
    public static void TheTableMarksNoRowForADayWithoutARun()
    {
        var (view, model) = Show(EveryState());
        model.ShowTable = true;
        Look.Lay(view, 936);
        view.RowList.SelectedItem = model.Rows[1];
        T.Check(model.SelectedDay == new DateOnly(2026, 12, 2) && Item(view.RowList, model.Rows[1]).IsSelected);
        view.DayList.SelectedItem = Day(model, 5);
        Look.Lay(view, 936);
        T.Check(model.SelectedDay == new DateOnly(2026, 12, 5));
        T.Check(view.RowList.SelectedItem is null && !Item(view.RowList, model.Rows[1]).IsSelected);
        view.RowList.SelectedItem = model.Rows[1];
        T.Check(model.SelectedDay == new DateOnly(2026, 12, 2) && Item(view.DayList, Day(model, 2)).IsSelected);
    }

    [TestCase]
    public static void EmptyScreens()
    {
        var (view, model) = Show([]);
        T.Check(Shown(view).SequenceEqual(new[] { Strings.Get("Calendar.Empty") }) && !Look.Drawn(view.DayList));

        (view, model) = Show([Run("2026-11-03", "cafe=succeeded")]);
        T.Check(Look.Drawn(view.DayList) && Shown(view).Contains(Strings.Get("Calendar.NoMonth")));
        T.Check(Look.All<ListBox>(view).Count(Look.Drawn) == 1);        // the days: neither a chart nor the table
        T.Check(!Shown(view).Contains(Strings.Get("Calendar.Empty")));
        // The chosen day has no run: the panel is its date and its state.
        T.Check(Shown(view).Contains(model.Panel.Title) && !Shown(view).Contains(Strings.Get("Calendar.Before")));
    }

    [TestCase]
    public static void TheAccountSelectorIsThereOnlyForSeveralAccounts()
    {
        var (view, _) = Show(EveryState());
        T.Check(!Look.All<ComboBox>(view).Any(Look.Drawn));
        var other = Run("2026-12-05", "cafe=succeeded");
        other.Uid = 8;
        (view, _) = Show([.. EveryState(), other]);
        var selector = Look.All<ComboBox>(view).SingleOrDefault(Look.Drawn);
        T.Check(selector != null && selector.Items.Count == 2);
    }

    // At the smallest window every word of the month grid fits its cell, in both languages' longest words.
    [TestCase]
    public static void TheMonthFitsTheSmallestWindow()
    {
        var (view, model) = Show(EveryState());
        view.Measure(new Size(936, 480));
        view.Arrange(new Rect(0, 0, 936, 480));
        view.UpdateLayout();
        foreach (var cell in model.Days.Where(d => d.IsDay && d.IsEnabled))
        {
            var item = Item(view.DayList, cell);
            var box = (Border)item.Template.FindName("Box", item);
            foreach (var text in Look.All<TextBlock>(item).Where(Look.Drawn))
            {
                var at = Look.Box(text, box);
                T.Check(at.Left >= 0 && at.Right <= box.ActualWidth - box.BorderThickness.Right + 0.5);
                T.Check(text.DesiredSize.Width <= text.ActualWidth + 0.5);                 // not cut short
            }
        }
        // The seven columns are one width, and the grid stays inside its card.
        var widths = model.Days.Where(d => d.IsDay).Select(d => Math.Round(Item(view.DayList, d).ActualWidth, 1)).Distinct().ToList();
        T.Check(widths.Count == 1 && widths[0] * 7 <= 936 - 12 - 300 - 32 + 1);
    }

    // ---- the calendar of the program ----

    private static MainViewModel Program()
    {
        Host.App();
        System.IO.File.Delete(RunRecordStore.DefaultPath);
        var model = RunOrderTests.Model(RunOrderTests.Saved());
        model.ShowTasks(Make.FiveTasks());
        return model;
    }

    [TestCase]
    public static void TheCalendarOfTheProgramFollowsTheRuns()
    {
        using var model = Program();
        T.Check(!model.Calendar.HasRecords && model.Calendar.ResetNote == Strings.Format("Calendar.ResetNote", ResetLocal()));
        model.BeginRunRecord(scheduled: false, DateTimeOffset.UtcNow);
        model.OnCoreEvent(Make.Json("""{"type":"task","id":"cafe","status":"succeeded","message":""}"""));
        model.OnCoreEvent(Make.Json("""{"type":"run","status":"finished","ok":true,"cancelled":false,"error":""}"""));
        // The run is on today's game day, without the screen being opened again.
        T.Check(model.Calendar.HasRecords && model.Calendar.Selected.State == DayState.Done && model.Calendar.Selected.Count == 1);
        T.Check(model.Calendar.SelectedCell is { IsToday: true, State: DayState.Done });

        // Records written while another screen was in view show when the tab opens.
        var store = new RunRecordStore(RunRecordStore.DefaultPath);
        var day = model.Calendar.SelectedDay;
        store.Append(new RunRecord
        {
            Start = DateTimeOffset.UtcNow.AddSeconds(5), End = DateTimeOffset.UtcNow.AddSeconds(9), Day = day.ToString("yyyy-MM-dd"),
            Tasks = { new RunTaskResult("cafe", "failed", "x") },
        });
        T.Check(model.Calendar.Selected.State == DayState.Done);
        model.SelectedTab = "calendar";
        T.Check(model.Calendar.Selected.State == DayState.Failed && model.Calendar.Selected.Runs.Count == 2);
    }

    private static string ResetLocal() =>
        GameDay.NextReset(DateTimeOffset.UtcNow, 19, 0, TimeZoneInfo.Local).ToString("HH:mm");

    [TestCase]
    public static void TheLinkOfTheTileOpensTheCalendarOnTheRunsDay()
    {
        using var model = Program();
        var view = new TasksView { DataContext = model };
        Look.Lay(view, 936);
        Button? Link() => Look.All<Button>(view).FirstOrDefault(b => Look.Drawn(b) && Equals(b.Content, Strings.Get("Tile.ShowInCalendar")));
        T.Check(Link() is null);                                        // no run yet: nothing to show

        // Runs on days gone by, in other months than today's.
        var today = model.Calendar.SelectedDay;
        var newer = today.AddDays(-35);
        var older = today.AddDays(-70);
        var store = new RunRecordStore(RunRecordStore.DefaultPath);
        store.Append(new RunRecord { Start = DateTimeOffset.UtcNow.AddDays(-35), Day = newer.ToString("yyyy-MM-dd"), Uid = 7 });
        store.Append(new RunRecord { Start = DateTimeOffset.UtcNow.AddDays(-70), Day = older.ToString("yyyy-MM-dd"), Uid = 7 });
        model.BeginRunRecord(scheduled: false, DateTimeOffset.UtcNow.AddDays(-34));    // a run that leaves its record now
        model.OnCoreEvent(Make.Json("""{"type":"run","status":"finished","ok":true,"cancelled":false,"error":""}"""));
        Look.Lay(view, 936);
        var link = Link();
        T.Check(link is not null && link.Command == model.ShowCalendarCommand);

        model.Calendar.Select(older);
        model.ShowCalendarCommand.Execute(null);
        T.Check(model.SelectedTab == "calendar");
        var day = DateOnly.Parse(new RunRecordStore(RunRecordStore.DefaultPath).Load().OrderBy(r => r.Start).Last().Day);
        T.Check(model.Calendar.SelectedDay == day && model.Calendar.Month == day.Month && model.Calendar.Year == day.Year);
    }
}
