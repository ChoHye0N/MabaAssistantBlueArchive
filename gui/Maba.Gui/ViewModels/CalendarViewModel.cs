// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Maba.Gui.Services;

namespace Maba.Gui.ViewModels;

public sealed record AccountChoice(long Uid, string Name);

// One cell of the month grid. The cells before the 1st are empty (IsDay false); a day after today
// is shown and cannot be chosen. The three figures are what the charts and the table show for the
// day: signed changes and the AP used as bare numbers, or the dash.
public sealed record DayCell(DateOnly? Date, bool IsDay, string Number, bool IsEnabled, bool IsToday, DayState State,
                             bool HasRun, string Word, string Name, string DateShort, string Credits, string Pyroxene,
                             string ApUsed);

public sealed record ResourceRow(string Name, string Before, string After, string Change);

public sealed record TaskLine(string Name, string Message);

// The texts of the day panel.
public sealed record DayPanel(string Title, string State, DayState Kind, bool HasRun, string Started, string RunsNote,
                              string ApUsed, bool ApPartial, string ApSplit, IReadOnlyList<ResourceRow> Resources,
                              string DoneTitle, string DoneNames, string SkippedTitle, IReadOnlyList<TaskLine> Skipped,
                              string FailedTitle, IReadOnlyList<TaskLine> Failed, string Error);

// A grid line of a chart: its distance from the top of the plot and its name.
public sealed record ChartTick(double Y, string Label, bool IsZero);

// One day's place in a chart; without a value the place is empty. Top and Height are in the
// pixels of a plot that is CalendarViewModel.PlotHeight high.
public sealed record ChartBar(DayCell Cell, bool HasBar, double Top, double Height, bool IsLoss)
{
    // The day stands in the 2nd, 4th or 6th week of the month grid, whose weeks begin on Sunday.
    public bool InEvenWeek => Cell.Date is { } day
        && (day.Day - 1 + (int)new DateOnly(day.Year, day.Month, 1).DayOfWeek) / 7 % 2 == 1;
}

public sealed record ChartView(string Title, string Total, IReadOnlyList<ChartTick> Ticks, IReadOnlyList<ChartBar> Bars);

// The state of the calendar screen: one month of one account, the chosen day, the charts of the
// month. It reads the run records through `load` and holds no record of its own beyond the last
// reading; Reload is called when the screen opens and when a run ended.
public sealed partial class CalendarViewModel : ObservableObject
{
    // The height of every chart's plot in pixels; the bars are laid out for it here.
    public const double PlotHeight = 88;

    private readonly Func<IReadOnlyList<RunRecord>> _load;
    private readonly Func<DateOnly> _todayNow;
    private readonly Func<long, string> _accountName;
    private readonly Func<string, string?> _text;
    private readonly TimeZoneInfo _local;
    private IReadOnlyList<RunRecord> _records = [];
    private IReadOnlyList<DaySummary> _month = [];
    private DateOnly _today;
    private DateOnly _selectedDay;
    private DayCell? _selectedCell;
    private DayCell? _hoverCell;
    private AccountChoice? _selectedAccount;

    // `today` is the game day of now; `accountName` gives a UID its name; `text` is the string lookup.
    public CalendarViewModel(Func<IReadOnlyList<RunRecord>> load, Func<DateOnly> today, Func<long, string> accountName,
                             Func<string, string?> text, TimeZoneInfo? local = null)
    {
        _load = load;
        _todayNow = today;
        _accountName = accountName;
        _text = text;
        _local = local ?? TimeZoneInfo.Local;
        _today = today();
        _selectedDay = _today;
        Year = _today.Year;
        Month = _today.Month;
        Weekdays = (text("Calendar.Weekdays") ?? "Sun,Mon,Tue,Wed,Thu,Fri,Sat").Split(',');
        Reload();
    }

    public int Year { get; private set; }
    public int Month { get; private set; }
    public string MonthTitle { get; private set; } = "";
    // The number of the month's last day: the right end of a chart.
    public string LastDayNumber => DateTime.DaysInMonth(Year, Month).ToString(CultureInfo.InvariantCulture);
    public IReadOnlyList<string> Weekdays { get; }
    // The cells of the month grid, weeks from Sunday: empty cells up to the 1st, then every day.
    public IReadOnlyList<DayCell> Days { get; private set; } = [];
    // The days of the month that had a run, for the table.
    public IReadOnlyList<DayCell> Rows { get; private set; } = [];
    public IReadOnlyList<ChartView> Charts { get; private set; } = [];
    public string RanDaysText { get; private set; } = "";
    public bool HasRecords { get; private set; }
    public bool MonthHasRecords { get; private set; }
    public DateOnly SelectedDay => _selectedDay;
    public DaySummary Selected { get; private set; } = CalendarModel.Day([], null, default);
    public DayPanel Panel { get; private set; } = new("", "", DayState.NoRun, false, "", "", "", false, "", [], "", "", "", [], "", [], "");
    public IReadOnlyList<AccountChoice> Accounts { get; private set; } = [];
    public bool ShowAccounts => Accounts.Count > 1;

    // The local time of the server reset, written by the owner of this model ("하루는 04:00에 바뀝니다").
    [ObservableProperty] private string _resetNote = "";
    // The month as a table instead of the charts.
    [ObservableProperty] private bool _showTable;

    // The chosen day's cell. The lists of the screen write here; a list that lost its items writes
    // null, and a cell that is no day or lies after today is no choice: both are ignored.
    public DayCell? SelectedCell
    {
        get => _selectedCell;
        set
        {
            if (value is { IsDay: true, IsEnabled: true, Date: { } day } && day != _selectedDay) Select(day);
            else if (!ReferenceEquals(value, _selectedCell)) OnPropertyChanged();     // the list shows the real choice again
        }
    }

    // The row of the table that stands for the chosen day; null when that day has no run, so the
    // table then marks no row. The table writes here: a row chooses its day, null chooses nothing.
    public DayCell? SelectedRow
    {
        get => _selectedCell is { HasRun: true } cell && Rows.Contains(cell) ? cell : null;
        set
        {
            if (value is { IsDay: true, IsEnabled: true, Date: { } day } && day != _selectedDay) Select(day);
            else if (!ReferenceEquals(value, SelectedRow)) OnPropertyChanged();        // the table shows the real choice again
        }
    }

    // The day under the pointer, while there is one: the readout line follows it.
    public DayCell? HoverCell
    {
        get => _hoverCell;
        set
        {
            var cell = value is { IsDay: true } ? value : null;
            if (ReferenceEquals(cell, _hoverCell)) return;
            _hoverCell = cell;
            OnPropertyChanged();
            OnPropertyChanged(nameof(Readout));
        }
    }

    // Date and the three figures of the day under the pointer, else of the chosen day.
    public string Readout =>
        (_hoverCell ?? _selectedCell) is { IsDay: true } cell
            ? string.Join("   ", cell.DateShort, Format("Tile.Credits", cell.Credits), Format("Tile.Pyroxene", cell.Pyroxene),
                          Format("Tile.ApUsed", cell.ApUsed))
            : "";

    // null while no record carries a UID. Choosing another account keeps the month and the day.
    public AccountChoice? SelectedAccount
    {
        get => _selectedAccount;
        set
        {
            if (value is null || value == _selectedAccount || !Accounts.Contains(value)) return;
            _selectedAccount = value;
            OnPropertyChanged();
            Build();
        }
    }

    // Reads the records again; the month, the day and the account stay where they are when they
    // still exist.
    // Called on a timer while the program is open. Once the server reset has passed, today is
    // another game day: the records are read again and the month shows the new today. Says whether
    // the day changed.
    public bool FollowToday()
    {
        if (_todayNow() == _today) return false;
        Reload();
        return true;
    }

    public void Reload()
    {
        _records = _load();
        _today = _todayNow();
        if (_selectedDay > _today) Show(_today);
        var accounts = CalendarModel.Accounts(_records).Select(uid => new AccountChoice(uid, _accountName(uid))).ToList();
        var chosen = _selectedAccount is { } now ? accounts.FirstOrDefault(a => a.Uid == now.Uid) : null;
        // At first, and when the chosen account's records are gone: the account of the newest run.
        chosen ??= _records.Where(r => r.Uid is not null).OrderBy(r => r.Start).LastOrDefault() is { Uid: { } newest }
            ? accounts.FirstOrDefault(a => a.Uid == newest)
            : accounts.FirstOrDefault();
        Accounts = accounts;
        _selectedAccount = chosen;
        OnPropertyChanged(nameof(Accounts));
        OnPropertyChanged(nameof(ShowAccounts));
        OnPropertyChanged(nameof(SelectedAccount));
        Build();
    }

    // Shows the month of `day` and chooses the day. A day after today is not chosen.
    public void Select(DateOnly day)
    {
        if (day > _today || day == default) return;
        var sameMonth = day.Year == Year && day.Month == Month;
        Show(day);
        if (sameMonth) ChooseCell();
        else Build();
    }

    // The day of the newest run, on its account's calendar.
    public void ShowNewest()
    {
        var newest = _records.Where(r => DayOf(r) is not null).OrderBy(r => r.Start).LastOrDefault();
        if (newest is null || DayOf(newest) is not { } day) return;
        if (newest.Uid is { } uid && Accounts.FirstOrDefault(a => a.Uid == uid) is { } account && account != _selectedAccount)
        {
            _selectedAccount = account;
            OnPropertyChanged(nameof(SelectedAccount));
        }
        Show(day > _today ? _today : day);
        Build();
    }

    private bool CanPrevious() => OldestMonth() is { } oldest && new DateOnly(Year, Month, 1) > oldest;
    private bool CanNext() => new DateOnly(Year, Month, 1) < new DateOnly(_today.Year, _today.Month, 1);

    [RelayCommand(CanExecute = nameof(CanPrevious))]
    private void PreviousMonth()
    {
        if (CanPrevious()) Step(-1);
    }

    [RelayCommand(CanExecute = nameof(CanNext))]
    private void NextMonth()
    {
        if (CanNext()) Step(+1);
    }

    [RelayCommand]
    private void Today()
    {
        _today = _todayNow();
        Show(_today);
        Build();
    }

    // The neighbouring month, on the same day of the month where it has one.
    private void Step(int months)
    {
        var first = new DateOnly(Year, Month, 1).AddMonths(months);
        var day = new DateOnly(first.Year, first.Month, Math.Min(_selectedDay.Day, DateTime.DaysInMonth(first.Year, first.Month)));
        Show(day > _today ? _today : day);
        Build();
    }

    private void Show(DateOnly day)
    {
        _selectedDay = day;
        Year = day.Year;
        Month = day.Month;
    }

    private static DateOnly? DayOf(RunRecord run) =>
        DateOnly.TryParseExact(run.Day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;

    // The first day of the month of the oldest record; null without one.
    private DateOnly? OldestMonth()
    {
        DateOnly? oldest = null;
        foreach (var run in _records)
        {
            if (DayOf(run) is { } day && (oldest is null || day < oldest)) oldest = day;
        }
        return oldest is { } found ? new DateOnly(found.Year, found.Month, 1) : null;
    }

    // ---- building what the screen shows ----

    private void Build()
    {
        var uid = _selectedAccount?.Uid;
        _month = CalendarModel.Month(_records, uid, Year, Month);
        var first = new DateOnly(Year, Month, 1);
        var cells = new List<DayCell>();
        for (var i = 0; i < (int)first.DayOfWeek; ++i)
            cells.Add(new DayCell(null, false, "", false, false, DayState.NoRun, false, "", "", "", "", "", ""));
        var days = _month.Select(Cell).ToList();
        cells.AddRange(days);

        MonthTitle = Format("Calendar.MonthFormat", first.ToDateTime(TimeOnly.MinValue));
        Days = cells;
        Rows = days.Where(d => d.HasRun).ToList();
        HasRecords = _records.Count > 0;
        MonthHasRecords = Rows.Count > 0;
        var (ran, of) = CalendarModel.RanDays(_month, _today);
        RanDaysText = Format("Calendar.RanDays", ran, of);
        Charts =
        [
            Chart(Text("Account.Credits"), days, _month.Select(d => d.Credits.Change).ToList(), fromZero: false),
            Chart(Text("Account.Pyroxene"), days, _month.Select(d => d.Pyroxene.Change).ToList(), fromZero: false),
            Chart(Text("Calendar.ApUsed"), days, _month.Select(d => d.ApUsed).ToList(), fromZero: true),
        ];
        _hoverCell = null;
        foreach (var name in new[]
                 {
                     nameof(Year), nameof(Month), nameof(MonthTitle), nameof(LastDayNumber), nameof(Days), nameof(Rows), nameof(HasRecords),
                     nameof(MonthHasRecords), nameof(RanDaysText), nameof(Charts), nameof(HoverCell),
                 })
            OnPropertyChanged(name);
        PreviousMonthCommand.NotifyCanExecuteChanged();
        NextMonthCommand.NotifyCanExecuteChanged();
        ChooseCell();
    }

    // The chosen day's cell, summary and panel, after the day or the cells changed.
    private void ChooseCell()
    {
        _selectedCell = Days.FirstOrDefault(d => d.Date == _selectedDay);
        Selected = _month.FirstOrDefault(d => d.Date == _selectedDay) ?? CalendarModel.Day([], null, _selectedDay);
        Panel = PanelOf(Selected);
        OnPropertyChanged(nameof(SelectedDay));
        OnPropertyChanged(nameof(Selected));
        OnPropertyChanged(nameof(Panel));
        OnPropertyChanged(nameof(SelectedCell));
        OnPropertyChanged(nameof(SelectedRow));
        OnPropertyChanged(nameof(Readout));
    }

    private DayCell Cell(DaySummary day)
    {
        var open = day.Date <= _today;
        var word = open ? StateWord(day) : "";
        var date = Format("Calendar.DayShort", day.Date.ToDateTime(TimeOnly.MinValue), Weekday(day.Date));
        return new DayCell(day.Date, true, day.Date.Day.ToString(CultureInfo.InvariantCulture), open, day.Date == _today,
                           day.State, day.State != DayState.NoRun, word,
                           word.Length == 0 ? date : Format("Calendar.DayName", date, word), date,
                           Signed(day.Credits.Change), Signed(day.Pyroxene.Change), Plain(day.ApUsed));
    }

    private string StateWord(DaySummary day) => day.State switch
    {
        DayState.Done => Format("Calendar.State.Done", day.Count),
        DayState.Failed => Format("Calendar.State.Failed", day.Count),
        DayState.RunError => Text("Calendar.State.RunError"),
        DayState.Stopped => Text("Calendar.State.Stopped"),
        _ => Text("Calendar.State.NoRun"),
    };

    private DayPanel PanelOf(DaySummary day)
    {
        var state = day.State switch
        {
            DayState.Done => Text("Calendar.AllDone"),
            DayState.Failed => Text("Calendar.HasFailed"),
            _ => StateWord(day),
        };
        var started = "";
        if (day.Runs.Count > 0)
        {
            var latest = day.Runs[^1];
            var minutes = Math.Max(0, (long)Math.Round((latest.End - latest.Start).TotalMinutes));
            started = Format("Calendar.Started", TimeZoneInfo.ConvertTime(latest.Start, _local).ToString("HH:mm", CultureInfo.InvariantCulture), minutes);
        }
        ResourceRow Row(string key, ResourceDay r) => new(Text(key), Plain(r.Before), Plain(r.After), Signed(r.Change));
        List<TaskLine> Lines(IReadOnlyList<RunTaskResult> tasks) => tasks.Select(t => new TaskLine(TaskName(t.Id), t.Message)).ToList();
        return new DayPanel(
            Format("Calendar.DayTitle", day.Date.ToDateTime(TimeOnly.MinValue), Weekday(day.Date)), state, day.State,
            day.Runs.Count > 0, started, day.Runs.Count > 1 ? Format("Calendar.RunsSum", day.Runs.Count) : "",
            Plain(day.ApUsed), day.ApPartial,
            string.Join(", ", day.ApByTask.Select(p => Format("Calendar.ApSplit", TaskName(p.Key), Plain(p.Value)))),
            [Row("Account.Credits", day.Credits), Row("Account.Pyroxene", day.Pyroxene)],
            Format("Calendar.State.Done", day.Done.Count), string.Join(", ", day.Done.Select(t => TaskName(t.Id))),
            Format("Calendar.Skipped", day.Skipped.Count), Lines(day.Skipped),
            Format("Calendar.State.Failed", day.Failed.Count), Lines(day.Failed),
            day.State == DayState.RunError ? day.Runs[^1].Error ?? "" : "");
    }

    // One chart of the month: its own scale, a place for every day, a bar where the day has a value.
    private ChartView Chart(string title, IReadOnlyList<DayCell> days, IReadOnlyList<long?> values, bool fromZero)
    {
        var scale = ChartModel.Scale(values, fromZero);
        var perUnit = PlotHeight / (scale.Max - scale.Min);
        var zero = scale.Max * perUnit;
        var units = Text("Calendar.NumberUnits");
        var ticks = scale.Ticks.Select(t => new ChartTick((scale.Max - t) * perUnit, ChartModel.Short(t, units), t == 0)).ToList();
        var bars = new List<ChartBar>();
        for (var i = 0; i < days.Count; ++i)
        {
            if (values[i] is not long value)
            {
                bars.Add(new ChartBar(days[i], false, 0, 0, false));
                continue;
            }
            if (fromZero) value = Math.Max(value, 0);
            // A value of nothing is a stub on the line, so the day still has its bar.
            var height = Math.Min(Math.Max(Math.Abs(value) * perUnit, 2), PlotHeight);
            var top = Math.Clamp(value < 0 ? zero : zero - height, 0, PlotHeight - height);
            bars.Add(new ChartBar(days[i], true, top, height, value < 0));
        }
        var total = values.Any(v => v is not null)
            ? fromZero ? Plain(ChartModel.Total(values)) : Signed(ChartModel.Total(values))
            : Plain(null);
        return new ChartView(title, Format("Calendar.MonthTotal", total), ticks, bars);
    }

    // ---- words and numbers ----

    private string Text(string key) => _text(key) ?? key;

    private string Format(string key, params object[] args) => string.Format(CultureInfo.InvariantCulture, Text(key), args);

    private string Weekday(DateOnly day) => (int)day.DayOfWeek < Weekdays.Count ? Weekdays[(int)day.DayOfWeek] : "";

    // The task's name from the string table; a task the table does not know keeps its id.
    private string TaskName(string id) => _text("Task." + id) ?? id;

    private string Plain(long? value) =>
        value is long number ? number.ToString("#,0", CultureInfo.InvariantCulture) : _text("Tile.Unread") ?? "–";

    private string Signed(long? value) =>
        value is long number ? number.ToString("+#,0;-#,0;0", CultureInfo.InvariantCulture) : _text("Tile.Unread") ?? "–";
}
