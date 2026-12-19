// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using System.Globalization;
using Maba.Gui.Services;

namespace Maba.Gui.ViewModels;

// What a game day shows, the first that applies: no run, the latest run ended with an error, the
// latest run was stopped, a task's latest result is a failure, everything done.
public enum DayState { NoRun, RunError, Stopped, Failed, Done }

// One resource over a day: the first run's reading before it, the last run's reading after it,
// and the sum of what each run changed (the player may have played between two runs).
public sealed record ResourceDay(long? Before, long? After, long? Change);

// One game day of one account. `Count` is the number of failed tasks in state Failed, of done
// tasks in state Done, else 0. The task lists hold each task once, with its latest result that day.
public sealed record DaySummary(DateOnly Date, DayState State, int Count, IReadOnlyList<RunRecord> Runs,
    ResourceDay Credits, ResourceDay Pyroxene, long? ApUsed, bool ApPartial, IReadOnlyDictionary<string, long> ApByTask,
    IReadOnlyList<RunTaskResult> Done, IReadOnlyList<RunTaskResult> Skipped, IReadOnlyList<RunTaskResult> Failed);

// Days and months worked out from the run records. A record is on the game day stored in it,
// never on a day computed again from its start. A run without a UID shows on every account's
// calendar; only the numbers of the chosen account's own runs are counted.
public static class CalendarModel
{
    // The accounts the records know: distinct UIDs, ascending.
    public static IReadOnlyList<long> Accounts(IReadOnlyList<RunRecord> records) =>
        records.Where(r => r.Uid is not null).Select(r => r.Uid!.Value).Distinct().Order().ToList();

    public static DaySummary Day(IReadOnlyList<RunRecord> records, long? uid, DateOnly day) =>
        Summary(day, records.Where(r => r.Day == Key(day) && Shown(r, uid)), uid);

    // Every day of the month, the first one first.
    public static IReadOnlyList<DaySummary> Month(IReadOnlyList<RunRecord> records, long? uid, int year, int month)
    {
        var byDay = records.Where(r => Shown(r, uid)).ToLookup(r => r.Day);
        var days = new List<DaySummary>();
        for (var d = 1; d <= DateTime.DaysInMonth(year, month); ++d)
        {
            var date = new DateOnly(year, month, d);
            days.Add(Summary(date, byDay[Key(date)], uid));
        }
        return days;
    }

    // How many days of the month had a run, and how many days it has had up to today.
    public static (int Ran, int Of) RanDays(IReadOnlyList<DaySummary> month, DateOnly today)
    {
        var past = month.Where(d => d.Date <= today).ToList();
        return (past.Count(d => d.State != DayState.NoRun), past.Count);
    }

    private static string Key(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static bool Shown(RunRecord run, long? uid) => run.Uid is null || run.Uid == uid;

    private static DaySummary Summary(DateOnly date, IEnumerable<RunRecord> ofDay, long? uid)
    {
        var runs = ofDay.OrderBy(r => r.Start).ToList();
        var own = runs.Where(r => r.Uid == uid).ToList();     // the runs whose numbers count

        // Each task once, where it first ran, with its newest result of the day. A task that was done
        // stays done when a later run skips it or is stopped before it: the second run of a day finds
        // most tasks with nothing left to do. A later success or failure always counts.
        var latest = new Dictionary<string, RunTaskResult>();
        var order = new List<string>();
        foreach (var task in runs.SelectMany(r => r.Tasks))
        {
            if (!latest.TryGetValue(task.Id, out var earlier)) order.Add(task.Id);
            else if (earlier.Status == "succeeded" && task.Status is not ("succeeded" or "failed")) continue;
            latest[task.Id] = task;
        }
        List<RunTaskResult> With(string status) => order.Select(id => latest[id]).Where(t => t.Status == status).ToList();
        var done = With("succeeded");
        var skipped = With("skipped");
        var failed = With("failed");

        var state = runs.Count == 0 ? DayState.NoRun
            : runs[^1].Error is not null ? DayState.RunError
            : runs[^1].Cancelled ? DayState.Stopped
            : failed.Count > 0 ? DayState.Failed
            : DayState.Done;
        var count = state == DayState.Failed ? failed.Count : state == DayState.Done ? done.Count : 0;

        long? apUsed = null;
        var apPartial = false;
        var apByTask = new Dictionary<string, long>();
        foreach (var (id, used) in own.SelectMany(r => r.ApUsed))
        {
            if (used is long value)
            {
                apUsed = (apUsed ?? 0) + value;
                apByTask[id] = apByTask.GetValueOrDefault(id) + value;
            }
            else apPartial = true;
        }
        return new DaySummary(date, state, count, runs, Resource(own, "credits"), Resource(own, "pyroxene"),
                              apUsed, apPartial, apByTask, done, skipped, failed);
    }

    private static ResourceDay Resource(List<RunRecord> runs, string key)
    {
        long? before = null, after = null, change = null;
        foreach (var run in runs)
        {
            if (before is null && run.Before is { } first && first.TryGetValue(key, out var b)) before = b;
            if (run.After is { } last && last.TryGetValue(key, out var a)) after = a;
            if (RunFigures.Change(run, key) is long own) change = (change ?? 0) + own;
        }
        return new ResourceDay(before, after, change);
    }
}
