// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using Maba.Gui.Services;
using Maba.Gui.ViewModels;

namespace Maba.Gui.Tests;

// What one game day and one month show, worked out from the run records. Every number is made up.
public static class CalendarModelTests
{
    private static readonly DateOnly Day18 = new(2026, 12, 18);

    // A run of account 7 on the game day 2026-12-18 that started at `hour`; tasks are written "id=status" or
    // "id=status|message".
    private static RunRecord Run(int hour, params string[] tasks)
    {
        var run = new RunRecord
        {
            Start = new DateTimeOffset(2026, 12, 18, hour, 0, 0, TimeSpan.Zero),
            End = new DateTimeOffset(2026, 12, 18, hour, 20, 0, TimeSpan.Zero),
            Day = "2026-12-18",
            Uid = 7,
        };
        foreach (var task in tasks)
        {
            var parts = task.Split('=', '|');
            run.Tasks.Add(new RunTaskResult(parts[0], parts[1], parts.Length > 2 ? parts[2] : ""));
        }
        return run;
    }

    private static RunRecord Credits(this RunRecord run, long? before, long? after)
    {
        if (before is long b) run.Before = new() { ["credits"] = b };
        if (after is long a) run.After = new() { ["credits"] = a };
        return run;
    }

    private static string Ids(IEnumerable<RunTaskResult> tasks) => string.Join(",", tasks.Select(t => t.Id));

    [TestCase]
    public static void DayStatesFollowTheFirstRuleThatApplies()
    {
        var none = CalendarModel.Day([], 7, Day18);
        T.Check(none.State == DayState.NoRun && none.Count == 0 && none.Runs.Count == 0 && none.Date == Day18);

        var fine = Run(1, "cafe=succeeded", "mail=succeeded", "craft=skipped");
        var broken = Run(2, "cafe=succeeded");
        broken.Error = "the game did not start";
        var day = CalendarModel.Day([fine, broken], 7, Day18);
        T.Check(day.State == DayState.RunError && day.Count == 0 && day.Runs.Count == 2);

        var stopped = Run(2, "cafe=succeeded", "mail=cancelled");
        stopped.Cancelled = true;
        T.Check(CalendarModel.Day([fine, stopped], 7, Day18).State == DayState.Stopped);
        stopped.Error = "the connection broke";                       // the error counts before the stop
        T.Check(CalendarModel.Day([fine, stopped], 7, Day18).State == DayState.RunError);

        // The latest run is the one that started last, wherever it stands in the file.
        var early = Run(1, "cafe=succeeded");
        early.Error = "the game did not start";
        var late = Run(9, "cafe=succeeded", "mail=succeeded", "craft=skipped");
        day = CalendarModel.Day([late, early], 7, Day18);
        T.Check(day.State == DayState.Done && day.Count == 2);
        T.Check(day.Runs.Count == 2 && day.Runs[0] == early && day.Runs[1] == late);

        day = CalendarModel.Day([Run(1, "cafe=succeeded", "shop=failed|the shop did not open", "mail=failed")], 7, Day18);
        T.Check(day.State == DayState.Failed && day.Count == 2);
        T.Check(Ids(day.Failed) == "shop,mail" && day.Failed[0].Message == "the shop did not open" && Ids(day.Done) == "cafe");
    }

    [TestCase]
    public static void ASecondRunThatRepairsAFailureMakesTheDayGood()
    {
        var first = Run(1, "cafe=succeeded", "shop=failed|the shop did not open");
        var second = Run(5, "shop=succeeded");
        var day = CalendarModel.Day([first, second], 7, Day18);
        T.Check(day.State == DayState.Done && day.Count == 2 && day.Failed.Count == 0 && Ids(day.Done) == "cafe,shop");

        // The other way round the day is bad: the newest result of the task counts.
        day = CalendarModel.Day([Run(1, "shop=succeeded"), Run(5, "shop=failed")], 7, Day18);
        T.Check(day.State == DayState.Failed && day.Count == 1 && day.Done.Count == 0);
    }

    // The second run of a day finds most tasks with nothing left to do, or is stopped before it gets
    // to them. What the first run did still counts as done.
    [TestCase]
    public static void ALaterSkipOrStopKeepsWhatWasDoneEarlierThatDay()
    {
        var morning = Run(1, "cafe=succeeded", "shop=succeeded", "mail=succeeded", "craft=failed|no materials");
        var evening = Run(9, "cafe=skipped|nothing to do", "shop=skipped|nothing to buy", "craft=skipped|nothing to do");
        var day = CalendarModel.Day([morning, evening], 7, Day18);
        T.Check(day.State == DayState.Done && day.Count == 3);
        T.Check(Ids(day.Done) == "cafe,shop,mail" && Ids(day.Skipped) == "craft" && day.Failed.Count == 0);

        // A stopped run: the day says so, and the tasks it never reached keep their earlier result.
        var stopped = Run(9, "cafe=succeeded", "shop=cancelled", "mail=cancelled");
        stopped.Cancelled = true;
        day = CalendarModel.Day([morning, stopped], 7, Day18);
        T.Check(day.State == DayState.Stopped && Ids(day.Done) == "cafe,shop,mail" && Ids(day.Failed) == "craft");

        // A later failure still replaces an earlier success: the newest attempt that did something counts.
        day = CalendarModel.Day([morning, Run(9, "cafe=failed|x")], 7, Day18);
        T.Check(day.State == DayState.Failed && Ids(day.Failed) == "cafe,craft" && Ids(day.Done) == "shop,mail");
    }

    [TestCase]
    public static void SkippedTasksDoNotMakeADayBad()
    {
        var day = CalendarModel.Day([Run(1, "cafe=succeeded", "craft=skipped|not enough materials", "mail=succeeded")], 7, Day18);
        T.Check(day.State == DayState.Done && day.Count == 2);
        T.Check(day.Skipped.Count == 1 && day.Skipped[0].Id == "craft" && day.Skipped[0].Message == "not enough materials");
    }

    [TestCase]
    public static void ADaysDifferenceIsTheSumOfItsRuns()
    {
        var first = Run(1, "cafe=succeeded").Credits(100, 700);
        var second = Run(5, "cafe=succeeded").Credits(500, 900);
        var day = CalendarModel.Day([second, first], 7, Day18);
        T.Check(day.Credits == new ResourceDay(100, 900, 1000));
        T.Check(day.Pyroxene == new ResourceDay(null, null, null));     // never read: no numbers, not zeros

        // A run without a reading before it adds nothing and takes nothing away.
        var third = Run(8, "cafe=succeeded").Credits(null, 950);
        T.Check(CalendarModel.Day([first, second, third], 7, Day18).Credits == new ResourceDay(100, 950, 1000));
        T.Check(CalendarModel.Day([third], 7, Day18).Credits == new ResourceDay(null, 950, null));

        // A loss is a negative sum.
        var loss = Run(9, "shop=succeeded").Credits(950, 150);
        T.Check(CalendarModel.Day([first, loss], 7, Day18).Credits == new ResourceDay(100, 150, -200));
    }

    [TestCase]
    public static void ApUsedOfADayIsSummedWithItsSplit()
    {
        var first = Run(1, "mission=succeeded");
        first.ApUsed = new() { ["mission"] = 290 };
        var second = Run(5, "mission=succeeded", "event=failed");
        second.ApUsed = new() { ["mission"] = 40, ["event"] = null };
        var day = CalendarModel.Day([first, second], 7, Day18);
        T.Check(day.ApUsed == 330 && day.ApPartial);
        T.Check(day.ApByTask.Count == 1 && day.ApByTask["mission"] == 330);

        day = CalendarModel.Day([first], 7, Day18);
        T.Check(day.ApUsed == 290 && !day.ApPartial);
        day = CalendarModel.Day([Run(1, "cafe=succeeded")], 7, Day18);                 // no task that spends AP ran
        T.Check(day.ApUsed is null && !day.ApPartial && day.ApByTask.Count == 0);
        var unread = Run(1, "event=failed");
        unread.ApUsed = new() { ["event"] = null };
        day = CalendarModel.Day([unread], 7, Day18);                                    // unknown is not zero
        T.Check(day.ApUsed is null && day.ApPartial && day.ApByTask.Count == 0);
    }

    [TestCase]
    public static void RunsWithoutAUidShowOnEveryAccountWithoutNumbers()
    {
        var nameless = Run(1, "cafe=succeeded");
        nameless.Uid = null;
        nameless.After = new() { ["credits"] = 5 };
        nameless.ApUsed = new() { ["mission"] = 50 };
        var day = CalendarModel.Day([nameless], 7, Day18);
        T.Check(day.State == DayState.Done && day.Count == 1 && day.Runs.Count == 1);
        T.Check(day.Credits == new ResourceDay(null, null, null) && day.Pyroxene == new ResourceDay(null, null, null));
        T.Check(day.ApUsed is null && !day.ApPartial && day.ApByTask.Count == 0);

        var mine = Run(3, "mission=succeeded").Credits(100, 300);
        mine.ApUsed = new() { ["mission"] = 30 };
        var other = Run(4, "mission=failed").Credits(1, 2);
        other.Uid = 8;
        other.ApUsed = new() { ["mission"] = 99 };
        RunRecord[] all = [nameless, mine, other];
        day = CalendarModel.Day(all, 7, Day18);
        T.Check(day.Runs.Count == 2 && day.ApUsed == 30 && day.Credits == new ResourceDay(100, 300, 200));
        T.Check(day.State == DayState.Done);                            // the other account's failure is not this one's
        day = CalendarModel.Day(all, 8, Day18);
        T.Check(day.Runs.Count == 2 && day.ApUsed == 99 && day.State == DayState.Failed);

        // No account at all (nothing ever read a UID): the runs without one are the calendar.
        day = CalendarModel.Day(all, null, Day18);
        T.Check(day.Runs.Count == 1 && day.Runs[0] == nameless && day.ApUsed == 50 && day.State == DayState.Done);
    }

    [TestCase]
    public static void MonthUsesTheStoredDay()
    {
        var late = Run(1, "cafe=succeeded");
        late.Start = DateTimeOffset.Parse("2026-12-18T19:05:12Z");
        late.Day = "2026-12-19";
        var november = Run(2, "cafe=succeeded");                        // started in December by the clock
        november.Day = "2026-11-30";
        var month = CalendarModel.Month([late, november], 7, 2026, 12);
        T.Check(month.Count == 31 && month[0].Date == new DateOnly(2026, 12, 1) && month[30].Date == new DateOnly(2026, 12, 31));
        T.Check(month[18].State == DayState.Done && month[18].Runs.Count == 1 && month[18].Runs[0] == late);
        T.Check(month.Count(d => d.State != DayState.NoRun) == 1);
        var before = CalendarModel.Month([late, november], 7, 2026, 11);
        T.Check(before.Count == 30 && before[29].State == DayState.Done && before.Count(d => d.State != DayState.NoRun) == 1);

        // A record whose day cannot be read is on no day.
        var odd = Run(3, "cafe=succeeded");
        odd.Day = "";
        T.Check(CalendarModel.Month([odd], 7, 2026, 12).All(d => d.State == DayState.NoRun));
    }

    [TestCase]
    public static void RanDaysCountsUpToToday()
    {
        RunRecord On(string day)
        {
            var run = Run(1, "cafe=succeeded");
            run.Day = day;
            return run;
        }
        RunRecord[] records = [On("2026-12-01"), On("2026-12-03"), On("2026-12-03"), On("2026-11-02")];
        var today = new DateOnly(2026, 12, 18);
        T.Check(CalendarModel.RanDays(CalendarModel.Month(records, 7, 2026, 12), today) == (2, 18));
        T.Check(CalendarModel.RanDays(CalendarModel.Month(records, 7, 2026, 11), today) == (1, 30));
        T.Check(CalendarModel.RanDays(CalendarModel.Month(records, 7, 2027, 1), today) == (0, 0));     // a month still to come
        T.Check(CalendarModel.RanDays(CalendarModel.Month(records, 7, 2026, 12), new DateOnly(2026, 12, 2)) == (1, 2));
        T.Check(CalendarModel.RanDays([], today) == (0, 0));
    }

    [TestCase]
    public static void AccountsAreTheDistinctUidsAscending()
    {
        RunRecord Of(long? uid)
        {
            var run = Run(1);
            run.Uid = uid;
            return run;
        }
        T.Check(CalendarModel.Accounts([Of(9), Of(7), Of(null), Of(9)]).SequenceEqual([7L, 9L]));
        T.Check(CalendarModel.Accounts([Of(null)]).Count == 0 && CalendarModel.Accounts([]).Count == 0);
    }
}
