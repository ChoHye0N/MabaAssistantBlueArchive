// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using Maba.Gui.Services;
using Maba.Gui.ViewModels;

namespace Maba.Gui.Tests;

// The state of the calendar screen: the month grid, the chosen day, the accounts, the charts.
// Every number is made up.
public static class CalendarViewModelTests
{
    internal static readonly Dictionary<string, string> Korean = new()
    {
        ["Calendar.MonthFormat"] = "{0:yyyy년 M월}",
        ["Calendar.Weekdays"] = "일,월,화,수,목,금,토",
        ["Calendar.DayTitle"] = "{0:M월 d일} {1}요일",
        ["Calendar.DayShort"] = "{0:M월 d일} ({1})",
        ["Calendar.DayName"] = "{0}, {1}",
        ["Calendar.NumberUnits"] = "ko",
        ["Calendar.RanDays"] = "실행한 날 {0}일 / {1}일",
        ["Calendar.State.NoRun"] = "실행 안 함",
        ["Calendar.State.RunError"] = "실행 오류",
        ["Calendar.State.Stopped"] = "중지됨",
        ["Calendar.State.Failed"] = "실패 {0}",
        ["Calendar.State.Done"] = "완료 {0}",
        ["Calendar.Skipped"] = "건너뜀 {0}",
        ["Calendar.AllDone"] = "모두 완료",
        ["Calendar.HasFailed"] = "실패 있음",
        ["Calendar.Started"] = "{0}에 시작, {1}분 걸림",
        ["Calendar.RunsSum"] = "실행 {0}회의 합계",
        ["Calendar.ApUsed"] = "AP 사용",
        ["Calendar.ApSplit"] = "{0} {1}",
        ["Calendar.MonthTotal"] = "이번 달 합계 {0}",
        ["Account.Credits"] = "크레딧",
        ["Account.Pyroxene"] = "청휘석",
        ["Tile.Credits"] = "{0} 크레딧",
        ["Tile.Pyroxene"] = "{0} 청휘석",
        ["Tile.ApUsed"] = "{0} AP 사용",
        ["Tile.Unread"] = "–",
        ["Task.cafe"] = "카페",
        ["Task.mission"] = "임무",
        ["Task.event"] = "이벤트",
    };

    private static readonly TimeZoneInfo Seoul = TimeZoneInfo.CreateCustomTimeZone("test+9", TimeSpan.FromHours(9), "test+9", "test+9");
    private static readonly DateOnly Today = new(2026, 12, 18);

    private static CalendarViewModel Model(IReadOnlyList<RunRecord> records, DateOnly? today = null) =>
        new(() => records, () => today ?? Today, uid => "account " + uid, Make.Text(Korean), Seoul);

    // A run of account 7 on a game day, started at 12:26 UTC of that date (21:26 in the test's zone).
    internal static RunRecord Run(string day, params string[] tasks)
    {
        var date = DateOnly.Parse(day);
        var start = new DateTimeOffset(date.Year, date.Month, date.Day, 12, 26, 0, TimeSpan.Zero);
        var run = new RunRecord { Start = start, End = start.AddMinutes(19), Day = day, Uid = 7 };
        foreach (var task in tasks)
        {
            var parts = task.Split('=', '|');
            run.Tasks.Add(new RunTaskResult(parts[0], parts[1], parts.Length > 2 ? parts[2] : ""));
        }
        return run;
    }

    internal static RunRecord Figures(this RunRecord run, long creditsBefore, long creditsAfter, long pyroxeneBefore, long pyroxeneAfter)
    {
        run.Before = new() { ["credits"] = creditsBefore, ["pyroxene"] = pyroxeneBefore };
        run.After = new() { ["credits"] = creditsAfter, ["pyroxene"] = pyroxeneAfter };
        return run;
    }

    [TestCase]
    public static void TheGridStartsOnSundayAndLocksTheFuture()
    {
        var model = Model([Run("2026-12-17", "cafe=succeeded")]);
        T.Check(model.Year == 2026 && model.Month == 12 && model.MonthTitle == "2026년 12월");
        T.Check(model.Weekdays.SequenceEqual(["일", "월", "화", "수", "목", "금", "토"]));
        // The 1st of December 2026 is a Tuesday: two empty cells stand before it.
        T.Check(model.Days.Count == 2 + 31 && model.LastDayNumber == "31");
        T.Check(!model.Days[0].IsDay && !model.Days[1].IsDay && !model.Days[0].IsEnabled && model.Days[0].Number == "");
        T.Check(model.Days[2].IsDay && model.Days[2].Number == "1" && model.Days[2].Date == new DateOnly(2026, 12, 1));
        var days = model.Days.Where(d => d.IsDay).ToList();
        T.Check(days.Take(18).All(d => d.IsEnabled) && days.Skip(18).All(d => !d.IsEnabled));
        T.Check(days.Count(d => d.IsToday) == 1 && days[17].IsToday);

        // A day says its state in a word; a day still to come says nothing.
        T.Check(days[16].Word == "완료 1" && days[16].State == DayState.Done && days[15].Word == "실행 안 함" && days[20].Word == "");
        T.Check(days[16].Name == "12월 17일 (목), 완료 1" && days[20].Name == "12월 21일 (월)");
        T.Check(model.RanDaysText == "실행한 날 1일 / 18일");
    }

    [TestCase]
    public static void TodayIsChosenAtFirstAndOnTodayCommand()
    {
        var model = Model([Run("2026-12-17", "cafe=succeeded"), Run("2026-11-03", "cafe=succeeded")]);
        T.Check(model.SelectedDay == Today && model.SelectedCell is { IsToday: true } && model.Selected.Date == Today);
        model.Select(new DateOnly(2026, 11, 3));
        T.Check(model.Month == 11 && model.SelectedDay == new DateOnly(2026, 11, 3) && model.Selected.State == DayState.Done);
        T.Check(model.SelectedCell?.Date == new DateOnly(2026, 11, 3) && model.Days.Contains(model.SelectedCell!));
        model.TodayCommand.Execute(null);
        T.Check(model.Year == 2026 && model.Month == 12 && model.SelectedDay == Today && model.SelectedCell is { IsToday: true });

        // A day still to come cannot be chosen: neither by a call nor by a list that offers it.
        model.Select(new DateOnly(2026, 12, 25));
        T.Check(model.SelectedDay == Today);
        model.SelectedCell = model.Days.First(d => d.Date == new DateOnly(2026, 12, 25));
        T.Check(model.SelectedDay == Today && model.SelectedCell is { IsToday: true });
        model.SelectedCell = model.Days[0];                           // an empty cell
        model.SelectedCell = null;                                    // a list that was emptied
        T.Check(model.SelectedDay == Today && model.SelectedCell is { IsToday: true });
        model.SelectedCell = model.Days.First(d => d.Date == new DateOnly(2026, 12, 17));
        T.Check(model.SelectedDay == new DateOnly(2026, 12, 17) && model.Selected.State == DayState.Done);
    }

    [TestCase]
    public static void NextMonthStopsAtTheMonthOfToday()
    {
        var model = Model([Run("2026-12-17", "cafe=succeeded"), Run("2026-10-30", "cafe=succeeded")]);
        T.Check(!model.NextMonthCommand.CanExecute(null) && model.PreviousMonthCommand.CanExecute(null));
        model.PreviousMonthCommand.Execute(null);
        T.Check(model.Year == 2026 && model.Month == 11 && model.SelectedDay == new DateOnly(2026, 11, 18));
        T.Check(model.Days.Where(d => d.IsDay).All(d => d.IsEnabled && !d.IsToday));      // a past month is open to its end
        T.Check(model.NextMonthCommand.CanExecute(null));
        model.PreviousMonthCommand.Execute(null);
        T.Check(model.Month == 10 && !model.PreviousMonthCommand.CanExecute(null));       // nothing is older than this
        model.PreviousMonthCommand.Execute(null);
        T.Check(model.Month == 10);
        model.NextMonthCommand.Execute(null);
        model.NextMonthCommand.Execute(null);
        T.Check(model.Month == 12 && model.SelectedDay == Today && !model.NextMonthCommand.CanExecute(null));
        model.NextMonthCommand.Execute(null);
        T.Check(model.Month == 12 && model.Year == 2026);

        // From the 31st to a month of 30 days; over the turn of the year.
        var winter = Model([Run("2026-11-30", "cafe=succeeded")], today: new DateOnly(2027, 1, 31));
        winter.PreviousMonthCommand.Execute(null);
        T.Check(winter.Year == 2026 && winter.Month == 12 && winter.SelectedDay == new DateOnly(2026, 12, 31));
        winter.PreviousMonthCommand.Execute(null);
        T.Check(winter.Month == 11 && winter.SelectedDay == new DateOnly(2026, 11, 30));
        winter.TodayCommand.Execute(null);
        T.Check(winter.Year == 2027 && winter.Month == 1);
    }

    [TestCase]
    public static void TheAccountSelectorShowsOnlyWithSeveralAccounts()
    {
        var mine = Run("2026-12-17", "cafe=succeeded");
        var model = Model([mine]);
        T.Check(model.Accounts.Count == 1 && !model.ShowAccounts && model.SelectedAccount?.Uid == 7);

        var other = Run("2026-12-18", "cafe=failed");
        other.Uid = 8;
        model = Model([mine, other]);
        T.Check(model.Accounts.Count == 2 && model.ShowAccounts);
        T.Check(model.Accounts[0].Name == "account 7" && model.Accounts[1].Name == "account 8");
        T.Check(model.SelectedAccount?.Uid == 8);                      // the account of the newest run
        T.Check(model.Selected.State == DayState.Failed);
        model.SelectedAccount = model.Accounts[0];
        T.Check(model.Selected.State == DayState.NoRun && model.Days.First(d => d.Date == new DateOnly(2026, 12, 17)).State == DayState.Done);

        // No run ever read a UID: no account, and the runs still show.
        var nameless = Run("2026-12-18", "cafe=succeeded");
        nameless.Uid = null;
        model = Model([nameless]);
        T.Check(model.Accounts.Count == 0 && !model.ShowAccounts && model.SelectedAccount is null && model.Selected.State == DayState.Done);
    }

    // A day whose latest run ended with an error says which error; another day says none.
    [TestCase]
    public static void ARunErrorDayNamesTheError()
    {
        var broken = Run("2026-12-16");
        broken.Error = "the game did not start";
        var model = Model([Run("2026-12-15", "cafe=succeeded"), broken]);
        model.Select(new DateOnly(2026, 12, 16));
        T.Check(model.Panel.Kind == DayState.RunError && model.Panel.Error == "the game did not start");
        model.Select(new DateOnly(2026, 12, 15));
        T.Check(model.Panel.Error == "");
        model.Select(new DateOnly(2026, 12, 14));
        T.Check(model.Panel.Error == "");
    }

    // The table has a row only for a day with a run: the chosen day's row, or none.
    [TestCase]
    public static void TheTableRowFollowsTheChosenDay()
    {
        var model = Model([Run("2026-12-15", "cafe=succeeded"), Run("2026-12-16", "cafe=succeeded")]);
        var raised = new List<string?>();
        model.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        T.Check(model.SelectedRow is null);                              // today, the 18th, has no run
        model.Select(new DateOnly(2026, 12, 16));
        T.Check(model.SelectedRow == model.Rows[1] && raised.Contains(nameof(CalendarViewModel.SelectedRow)));
        raised.Clear();
        model.Select(new DateOnly(2026, 12, 14));
        T.Check(model.SelectedRow is null && raised.Contains(nameof(CalendarViewModel.SelectedRow)));
        model.SelectedRow = model.Rows[0];                               // a click on a row
        T.Check(model.SelectedDay == new DateOnly(2026, 12, 15) && model.SelectedRow == model.Rows[0]);
        model.SelectedRow = null;                                        // the list clearing itself chooses nothing
        T.Check(model.SelectedDay == new DateOnly(2026, 12, 15));
    }

    // The server reset passes while the calendar is open: today moves on without a click, and the
    // records are read again only then.
    [TestCase]
    public static void TodayMovesOnWhenTheGameDayChanges()
    {
        var today = new DateOnly(2026, 12, 18);
        var loads = 0;
        IReadOnlyList<RunRecord> records = [Run("2026-12-18", "cafe=succeeded")];
        var model = new CalendarViewModel(() => { ++loads; return records; }, () => today, uid => "account " + uid, Make.Text(Korean), Seoul);
        DayCell Cell(int day) => model.Days.First(d => d.IsDay && d.Date == new DateOnly(2026, 12, day));
        var before = loads;

        T.Check(!model.FollowToday() && loads == before);                // the same day: nothing is read again
        T.Check(Cell(18).IsToday && !Cell(19).IsEnabled);

        today = new DateOnly(2026, 12, 19);
        T.Check(model.FollowToday() && loads == before + 1);
        T.Check(Cell(19).IsToday && Cell(19).IsEnabled && !Cell(18).IsToday);
        T.Check(model.SelectedDay == new DateOnly(2026, 12, 18));        // the chosen day stays chosen
        T.Check(!model.FollowToday() && loads == before + 1);
    }

    [TestCase]
    public static void EmptyStates()
    {
        var model = Model([]);
        T.Check(!model.HasRecords && !model.MonthHasRecords && model.SelectedDay == Today);
        T.Check(!model.PreviousMonthCommand.CanExecute(null) && !model.NextMonthCommand.CanExecute(null));
        T.Check(model.Selected.State == DayState.NoRun && model.Rows.Count == 0);

        model = Model([Run("2026-11-03", "cafe=succeeded")]);
        T.Check(model.HasRecords && !model.MonthHasRecords);
        model.PreviousMonthCommand.Execute(null);
        T.Check(model.MonthHasRecords);
    }

    [TestCase]
    public static void SelectingADayFillsThePanel()
    {
        var first = Run("2026-12-17", "cafe=succeeded", "mission=succeeded", "event=failed|the page did not open").Figures(1000000, 1600000, 1200, 1290);
        first.Start = first.Start.AddHours(-3);
        first.End = first.Start.AddMinutes(30);
        first.ApUsed = new() { ["mission"] = 290, ["event"] = null };
        var second = Run("2026-12-17", "event=succeeded", "craft=skipped|not enough materials").Figures(1500000, 1700000, 1290, 1290);
        second.ApUsed = new() { ["event"] = 130 };
        var model = Model([first, second]);
        model.Select(new DateOnly(2026, 12, 17));
        T.Check(model.Selected.Runs.Count == 2);
        var panel = model.Panel;
        T.Check(panel.Title == "12월 17일 목요일" && panel.State == "모두 완료" && panel.Kind == DayState.Done && panel.HasRun);
        T.Check(panel.Started == "21:26에 시작, 19분 걸림" && panel.RunsNote == "실행 2회의 합계");     // the latest run
        T.Check(panel.ApUsed == "420" && panel.ApPartial && panel.ApSplit == "임무 290, 이벤트 130");
        T.Check(panel.Resources.Count == 2);
        T.Check(panel.Resources[0] == new ResourceRow("크레딧", "1,000,000", "1,700,000", "+800,000"));
        T.Check(panel.Resources[1] == new ResourceRow("청휘석", "1,200", "1,290", "+90"));
        T.Check(panel.DoneTitle == "완료 3" && panel.DoneNames == "카페, 임무, 이벤트");
        T.Check(panel.SkippedTitle == "건너뜀 1" && panel.Skipped.Single() == new TaskLine("craft", "not enough materials"));
        T.Check(panel.FailedTitle == "실패 0" && panel.Failed.Count == 0);

        // One run, nothing read: dashes, no note, no split.
        model = Model([Run("2026-12-17", "cafe=failed|the cafe did not open")]);
        model.Select(new DateOnly(2026, 12, 17));
        panel = model.Panel;
        T.Check(panel.State == "실패 있음" && panel.RunsNote == "" && panel.ApUsed == "–" && !panel.ApPartial && panel.ApSplit == "");
        T.Check(panel.Resources[0] == new ResourceRow("크레딧", "–", "–", "–"));
        T.Check(panel.Failed.Single() == new TaskLine("카페", "the cafe did not open") && panel.DoneNames == "");

        // A day without a run has a title and its state, nothing else.
        model.Select(new DateOnly(2026, 12, 16));
        panel = model.Panel;
        T.Check(!panel.HasRun && panel.Title == "12월 16일 수요일" && panel.State == "실행 안 함" && panel.Started == "");
    }

    [TestCase]
    public static void TheChartsHaveOneBarForEveryDayWithAValue()
    {
        var gain = Run("2026-12-02", "mission=succeeded").Figures(1000000, 1600000, 1200, 1200);
        gain.ApUsed = new() { ["mission"] = 290 };
        var loss = Run("2026-12-05", "cafe=succeeded").Figures(1600000, 1300000, 1200, 1080);
        var unread = Run("2026-12-09", "cafe=succeeded");
        var model = Model([gain, loss, unread]);
        T.Check(model.Charts.Count == 3);
        T.Check(model.Charts.Select(c => c.Title).SequenceEqual(["크레딧", "청휘석", "AP 사용"]));
        var credits = model.Charts[0];
        T.Check(credits.Bars.Count == 31 && credits.Bars.All(b => b.Cell.IsDay) && credits.Bars[1].Cell.Date == new DateOnly(2026, 12, 2));
        T.Check(credits.Bars.Count(b => b.HasBar) == 2 && credits.Bars[1].HasBar && credits.Bars[4].HasBar && !credits.Bars[8].HasBar);
        T.Check(!credits.Bars[1].IsLoss && credits.Bars[4].IsLoss);
        T.Check(credits.Total == "이번 달 합계 +300,000");

        // Every bar lies inside the plot; a gain ends on the zero line, a loss starts there.
        var zero = credits.Ticks.Single(t => t.IsZero);
        T.Check(zero.Label == "0" && zero.Y > 0 && zero.Y < CalendarViewModel.PlotHeight);
        foreach (var bar in model.Charts.SelectMany(c => c.Bars).Where(b => b.HasBar))
            T.Check(bar.Top >= -0.01 && bar.Height >= 2 && bar.Top + bar.Height <= CalendarViewModel.PlotHeight + 0.01);
        T.Check(Math.Abs(credits.Bars[1].Top + credits.Bars[1].Height - zero.Y) < 0.01 && Math.Abs(credits.Bars[4].Top - zero.Y) < 0.01);
        T.Check(credits.Bars[1].Height > credits.Bars[4].Height);
        T.Check(credits.Ticks.Select(t => t.Label).SequenceEqual(["-50만", "0", "50만", "100만"]) && credits.Ticks.All(t => t.Y >= -0.01 && t.Y <= CalendarViewModel.PlotHeight + 0.01));

        // Pyroxene: nothing changed on the 2nd is still a bar (a stub on the line); AP: only where a number was read.
        var pyroxene = model.Charts[1];
        T.Check(pyroxene.Bars[1].HasBar && pyroxene.Bars[4].HasBar && pyroxene.Bars[4].IsLoss && pyroxene.Total == "이번 달 합계 -120");
        var ap = model.Charts[2];
        T.Check(ap.Bars.Count(b => b.HasBar) == 1 && ap.Bars[1].HasBar && ap.Total == "이번 달 합계 290");
        T.Check(Math.Abs(ap.Ticks.Single(t => t.IsZero).Y - CalendarViewModel.PlotHeight) < 0.01);    // bars from zero: the line is the floor

        // The table lists the days that had a run, with what the bars show and the result.
        T.Check(model.Rows.Count == 3 && model.Rows[0].Date == new DateOnly(2026, 12, 2));
        T.Check(model.Rows[0].DateShort == "12월 2일 (수)" && model.Rows[0].Credits == "+600,000" && model.Rows[0].Pyroxene == "0");
        T.Check(model.Rows[0].ApUsed == "290" && model.Rows[0].Word == "완료 1");
        T.Check(model.Rows[2].Credits == "–" && model.Rows[2].Pyroxene == "–" && model.Rows[2].ApUsed == "–");

        // A month without a run: the charts still have a scale, and no bar.
        var empty = Model([Run("2026-11-03", "cafe=succeeded")]);
        T.Check(empty.Charts.Count == 3 && empty.Charts.All(c => c.Bars.Count == 31 && c.Bars.All(b => !b.HasBar) && c.Ticks.Count >= 2));
        T.Check(empty.Charts[0].Total == "이번 달 합계 –");
    }

    [TestCase]
    public static void TheReadoutFollowsThePointerThenTheChosenDay()
    {
        var gain = Run("2026-12-02", "mission=succeeded").Figures(1000000, 1600000, 1200, 1290);
        gain.ApUsed = new() { ["mission"] = 420 };
        var model = Model([gain, Run("2026-12-05", "cafe=succeeded")]);
        model.Select(new DateOnly(2026, 12, 2));
        T.Check(model.Readout == "12월 2일 (수)   +600,000 크레딧   +90 청휘석   420 AP 사용");
        model.HoverCell = model.Days.First(d => d.Date == new DateOnly(2026, 12, 5));
        T.Check(model.Readout == "12월 5일 (토)   – 크레딧   – 청휘석   – AP 사용");
        model.HoverCell = null;
        T.Check(model.Readout.StartsWith("12월 2일 (수)"));
        var seen = new List<string?>();
        model.PropertyChanged += (_, e) => seen.Add(e.PropertyName);
        model.Select(new DateOnly(2026, 12, 5));
        T.Check(seen.Contains(nameof(model.Readout)) && seen.Contains(nameof(model.Panel)) && seen.Contains(nameof(model.SelectedCell)));
    }

    [TestCase]
    public static void ReloadKeepsTheMonthAndTheDayAndFollowsTheRecords()
    {
        var records = new List<RunRecord> { Run("2026-11-03", "cafe=succeeded") };
        var today = Today;
        var model = new CalendarViewModel(() => records, () => today, uid => "account " + uid, Make.Text(Korean), Seoul);
        model.Select(new DateOnly(2026, 11, 3));
        records.Add(Run("2026-11-03", "cafe=failed"));
        model.Reload();
        T.Check(model.Month == 11 && model.SelectedDay == new DateOnly(2026, 11, 3) && model.Selected.Runs.Count == 2);
        T.Check(model.SelectedCell is { State: DayState.Failed } && model.Days.Contains(model.SelectedCell!));

        // The chosen account's records were deleted: the calendar falls back to what is left.
        var other = Run("2026-12-18", "cafe=succeeded");
        other.Uid = 8;
        records.Add(other);
        model.Reload();
        model.SelectedAccount = model.Accounts.First(a => a.Uid == 8);
        records.RemoveAll(r => r.Uid == 8);
        model.Reload();
        T.Check(model.SelectedAccount?.Uid == 7 && model.Accounts.Count == 1);

        // A new game day began while the program stayed open: the new day opens up.
        model.TodayCommand.Execute(null);
        today = new DateOnly(2026, 12, 19);
        model.Reload();
        T.Check(model.Days.First(d => d.Date == today).IsEnabled && model.Days.First(d => d.Date == today).IsToday);
        T.Check(model.SelectedDay == new DateOnly(2026, 12, 18));       // the choice stays where the player left it

        // The newest record's day, for the link of the tasks screen.
        model.ShowNewest();
        T.Check(model.SelectedDay == new DateOnly(2026, 11, 3) && model.Month == 11);
    }
}
