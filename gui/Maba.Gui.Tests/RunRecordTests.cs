// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json.Nodes;
using Maba.Gui.Services;
using Maba.Gui.ViewModels;

namespace Maba.Gui.Tests;

// What the GUI keeps about a run: the record built from the task events, the file it is stored in,
// the game day it belongs to and the figures read from it. Every number here is made up.
public static class RunRecordTests
{
    private static readonly DateTimeOffset Start = DateTimeOffset.Parse("2026-12-18T19:05:12Z");

    private static RunRecorder Recorder(bool scheduled = false) =>
        new(Start, scheduled, new DateOnly(2026, 12, 19), ["read"], ["record"], ["mission", "event", "spend"]);

    // A store in a folder of its own; the folder goes when the test is over.
    private static void WithStore(Action<RunRecordStore, string> test)
    {
        var folder = Path.Combine(Path.GetTempPath(), "maba-runs-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var path = Path.Combine(folder, "runs.json");
            test(new RunRecordStore(path), path);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static RunRecord Run(int minute, long? uid = null) => new()
    {
        Start = Start.AddMinutes(minute), End = Start.AddMinutes(minute + 1), Day = "2026-12-19", Uid = uid,
    };

    [TestCase]
    public static void RecorderBuildsTheRecordFromTaskEvents()
    {
        var start = DateTimeOffset.Parse("2026-12-18T19:05:12Z");
        var rec = new RunRecorder(start, scheduled: true, new DateOnly(2026, 12, 19), ["read"], ["record"], ["mission", "event"]);
        rec.OnTask("read", "running", "", null);
        rec.OnTask("read", "succeeded", "", Make.Json("""{"uid": 7, "credits": 100, "pyroxene": 10, "ap": 50}"""));
        rec.OnTask("event", "succeeded", "", Make.Json("""{"ap_used": 130}"""));
        rec.OnTask("mission", "failed", "x", Make.Json("""{"ap_used": null}"""));
        rec.OnTask("cafe", "succeeded", "", Make.Json("""{"tickets": 3, "ap_used": 9}"""));
        rec.OnTask("record", "succeeded", "", Make.Json("""{"uid": 7, "credits": 700, "pyroxene": 10, "ap": 5, "level": 80}"""));
        var r = rec.Finish(start.AddMinutes(19), cancelled: false, error: "");
        T.Check(r.Day == "2026-12-19" && r.Scheduled && r.Error is null && r.Uid == 7);
        T.Check(r.Before!["credits"] == 100 && r.After!["credits"] == 700 && !r.After.ContainsKey("level"));
        T.Check(r.ApUsed["event"] == 130 && r.ApUsed.ContainsKey("mission") && r.ApUsed["mission"] is null && !r.ApUsed.ContainsKey("cafe"));
        T.Check(r.Tasks.Select(t => t.Id).SequenceEqual(["read", "event", "mission", "cafe", "record"]));
        T.Check(r.Start == start && r.End == start.AddMinutes(19) && !r.Cancelled);
        T.Check(r.Tasks[2] == new RunTaskResult("mission", "failed", "x"));
    }

    [TestCase]
    public static void ASecondTryReplacesTheFirstResult()
    {
        var rec = Recorder();
        rec.OnTask("spend", "running", "", null);
        rec.OnTask("spend", "failed", "the stage did not open", Make.Json("""{"ap_used": 0}"""));
        rec.OnTask("cafe", "succeeded", "", Make.Json("{}"));
        rec.OnTask("spend", "running", "", null);
        rec.OnTask("spend", "succeeded", "", Make.Json("""{"ap_used": 40}"""));
        var r = rec.Finish(Start.AddMinutes(3), cancelled: false, error: "");
        T.Check(r.Tasks.Count == 2 && r.Tasks[0] == new RunTaskResult("spend", "succeeded", ""));   // it keeps its place
        T.Check(r.ApUsed.Count == 1 && r.ApUsed["spend"] == 40);
    }

    [TestCase]
    public static void DifferentAccountsLeaveBeforeOut()
    {
        var rec = Recorder();
        rec.OnTask("read", "succeeded", "", Make.Json("""{"uid": 7, "credits": 100}"""));
        rec.OnTask("record", "succeeded", "", Make.Json("""{"uid": 8, "credits": 900}"""));
        var r = rec.Finish(Start.AddMinutes(1), cancelled: false, error: "");
        T.Check(r.Before is null && r.Uid == 8 && r.After!["credits"] == 900);

        rec = Recorder();
        rec.OnTask("read", "succeeded", "", Make.Json("""{"uid": 7, "credits": 100}"""));
        rec.OnTask("record", "failed", "the page did not open", Make.Json("{}"));    // no reading at the end
        r = rec.Finish(Start.AddMinutes(1), cancelled: true, error: "");
        T.Check(r.Uid == 7 && r.After is null && r.Before!["credits"] == 100 && r.Cancelled);
        T.Check(r.Before!.Count == 1);    // only what was read
    }

    [TestCase]
    public static void AReadingRepeatedAfterAFailureCountsWithItsNewestNumbers()
    {
        var rec = Recorder();
        rec.OnTask("read", "failed", "credits not read", Make.Json("""{"uid": 7, "ap": 50}"""));
        rec.OnTask("read", "succeeded", "", Make.Json("""{"uid": 7, "credits": 100, "pyroxene": 10, "ap": 50}"""));
        rec.OnTask("read", "failed", "nothing read this time", Make.Json("{}"));    // carries no uid: not a reading
        var r = rec.Finish(Start.AddMinutes(1), cancelled: false, error: "");
        T.Check(r.Before is { Count: 3 } && r.Before["credits"] == 100);
    }

    // Core reports a stop during start-up as cancelled with the error "stopped". The player stopped
    // it: the record is a stopped run and carries no error.
    [TestCase]
    public static void AStoppedRunCarriesNoError()
    {
        var stopped = Recorder().Finish(Start.AddMinutes(1), cancelled: true, "stopped");
        T.Check(stopped.Cancelled && stopped.Error is null);
        T.Check(CalendarModel.Day([stopped], null, new DateOnly(2026, 12, 19)).State == DayState.Stopped);
        var broken = Recorder().Finish(Start.AddMinutes(1), cancelled: false, "the game did not start");
        T.Check(!broken.Cancelled && broken.Error == "the game did not start");
    }

    [TestCase]
    public static void ARunErrorIsRecordedWithoutTasks()
    {
        var r = Recorder().Finish(Start.AddSeconds(40), cancelled: false, error: "the game did not start");
        T.Check(r.Error == "the game did not start" && r.Tasks.Count == 0 && r.Uid is null);
        T.Check(r.Before is null && r.After is null && r.ApUsed.Count == 0);
    }

    [TestCase]
    public static void ATaskStillRunningWhenTheRunEndsIsNotAResult()
    {
        var rec = Recorder();
        rec.OnTask("cafe", "running", "", null);
        var r = rec.Finish(Start.AddSeconds(5), cancelled: true, error: "");
        T.Check(r.Tasks.Count == 0);
    }

    [TestCase]
    public static void GameDayIsTheLocalDateOfTheLastReset()
    {
        var east = TimeZoneInfo.CreateCustomTimeZone("test+9", TimeSpan.FromHours(9), "test+9", "test+9");
        var west = TimeZoneInfo.CreateCustomTimeZone("test-5", TimeSpan.FromHours(-5), "test-5", "test-5");
        T.Check(GameDay.Of(DateTimeOffset.Parse("2026-12-18T19:05:12Z"), 19, 0, east) == new DateOnly(2026, 12, 19));
        T.Check(GameDay.Of(DateTimeOffset.Parse("2026-12-18T18:59:59Z"), 19, 0, east) == new DateOnly(2026, 12, 18));
        T.Check(GameDay.Of(DateTimeOffset.Parse("2026-12-18T19:05:12Z"), 19, 0, west) == new DateOnly(2026, 12, 18));
        // The reset itself starts the new day; the offset the time was written with changes nothing.
        T.Check(GameDay.Of(DateTimeOffset.Parse("2026-12-18T19:00:00Z"), 19, 0, east) == new DateOnly(2026, 12, 19));
        T.Check(GameDay.Of(DateTimeOffset.Parse("2026-12-19T04:05:12+09:00"), 19, 0, east) == new DateOnly(2026, 12, 19));
        T.Check(GameDay.Of(DateTimeOffset.Parse("2026-12-18T19:29:00Z"), 19, 30, east) == new DateOnly(2026, 12, 18));
    }

    // The reset time the screens show is that of the next reset, in the zone's time of that day:
    // where clocks change for the summer, it is another hour then.
    [TestCase]
    public static void TheNextResetIsInTheZonesTimeOfThatDay()
    {
        var korea = TimeZoneInfo.CreateCustomTimeZone("test+9", TimeSpan.FromHours(9), "test+9", "test+9");
        var summer = TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(
            DateTime.MinValue.Date, DateTime.MaxValue.Date, TimeSpan.FromHours(1),
            TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 2, 0, 0), 3, 2, DayOfWeek.Sunday),
            TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 2, 0, 0), 11, 1, DayOfWeek.Sunday));
        var west = TimeZoneInfo.CreateCustomTimeZone("test-5s", TimeSpan.FromHours(-5), "test-5s", "test-5s", "test-5s summer", [summer]);
        string At(string now, TimeZoneInfo zone, int hour = 19, int minute = 0) =>
            GameDay.NextReset(DateTimeOffset.Parse(now), hour, minute, zone)
                .ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture);

        T.Check(At("2026-01-15T12:00:00Z", west) == "2026-01-15 14:00");
        T.Check(At("2026-07-15T12:00:00Z", west) == "2026-07-15 15:00");
        T.Check(At("2026-01-15T12:00:00Z", korea) == "2026-01-16 04:00");
        T.Check(At("2026-07-15T12:00:00Z", korea) == "2026-07-16 04:00");
        // The next reset, not the last: the evening before the clocks change it is the new hour already.
        T.Check(At("2026-03-07T20:00:00Z", west) == "2026-03-08 15:00");
        // At the reset itself the next one is a day away.
        T.Check(At("2026-01-15T19:00:00Z", west) == "2026-01-16 14:00");
        // Numbers that are no time of day (a settings file edited by hand) count as the nearest that is.
        T.Check(At("2026-01-15T12:00:00Z", korea, 99, -5) == "2026-01-16 08:00");
    }

    [TestCase]
    public static void RecordUsesTheNamesOfTheNote()
    {
        WithStore((store, path) =>
        {
            var rec = Recorder(scheduled: true);
            rec.OnTask("read", "succeeded", "", Make.Json("""{"uid": 7, "credits": 100}"""));
            rec.OnTask("mission", "failed", "x", Make.Json("""{"ap_used": null}"""));
            store.Append(rec.Finish(Start.AddMinutes(19), cancelled: false, error: ""));

            var saved = JsonNode.Parse(File.ReadAllText(path))!.AsArray();
            var record = saved[0]!.AsObject();
            string[] names = ["start", "end", "day", "uid", "scheduled", "cancelled", "error", "before", "after", "ap_used", "tasks"];
            T.Check(record.Select(p => p.Key).Order().SequenceEqual(names.Order()));
            T.Check(record["start"]!.GetValue<string>() == "2026-12-18T19:05:12Z" && record["end"]!.GetValue<string>() == "2026-12-18T19:24:12Z");
            T.Check(record["day"]!.GetValue<string>() == "2026-12-19" && record["error"] is null && record["after"] is null);
            var ap = record["ap_used"]!.AsObject();
            T.Check(ap.ContainsKey("mission") && ap["mission"] is null);                       // written, as null
            T.Check(File.ReadAllText(path).Contains("\"mission\": null"));
            var task = record["tasks"]![1]!.AsObject();
            T.Check(task.Select(p => p.Key).SequenceEqual(["id", "status", "message"]));

            var back = store.Load();
            T.Check(back.Count == 1 && back[0].Start == Start && back[0].Uid == 7 && back[0].Scheduled);
            T.Check(back[0].ApUsed.ContainsKey("mission") && back[0].ApUsed["mission"] is null);
            T.Check(back[0].Before!["credits"] == 100 && back[0].Tasks[1] == new RunTaskResult("mission", "failed", "x"));
        });
    }

    [TestCase]
    public static void AppendKeepsTheNewest2000()
    {
        WithStore((store, path) =>
        {
            // Written at once (one append per record would write the file 2000 times), then one more.
            var many = Enumerable.Range(0, RunRecordStore.MaxRecords).Select(i => Run(i)).ToList();
            foreach (var record in many.Take(3)) store.Append(record);
            T.Check(store.Load().Count == 3);
            store.Save(many);
            store.Append(Run(RunRecordStore.MaxRecords));
            var kept = store.Load();
            T.Check(kept.Count == 2000);
            T.Check(kept[0].Start == Start.AddMinutes(1));          // the second one appended
            T.Check(kept[^1].Start == Start.AddMinutes(2000));      // newest last
            T.Check(!File.Exists(path + ".tmp"));
        });
    }

    [TestCase]
    public static void ADamagedFileIsSetAsideAndTheNextRunIsRecorded()
    {
        WithStore((store, path) =>
        {
            var bad = Path.Combine(Path.GetDirectoryName(path)!, "runs.bad.json");
            File.WriteAllText(path, "{not json");
            T.Check(store.Load().Count == 0);
            store.Append(Run(0, 7));
            T.Check(store.Load().Count == 1);
            T.Check(File.Exists(bad) && File.ReadAllText(bad) == "{not json");

            // JSON of another shape is damage too, and an older set-aside file is replaced.
            File.WriteAllText(path, """{"start": 1}""");
            T.Check(store.Load().Count == 0);
            store.Append(Run(1, 7));
            T.Check(store.Load().Count == 1 && File.ReadAllText(bad) == """{"start": 1}""");
        });
    }

    // The file cannot be read for now (its reading is denied) while it can still be replaced. The
    // history is then not shown, and neither an append nor the removal of an account may write over it.
    [TestCase]
    public static void AHistoryThatCannotBeReadNowIsNotWrittenOver()
    {
        WithStore((store, path) =>
        {
            for (var i = 0; i < 3; ++i) store.Append(Run(i, 7));
            var file = new FileInfo(path);
            var deny = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.ReadData, AccessControlType.Deny);
            var access = file.GetAccessControl();
            access.AddAccessRule(deny);
            file.SetAccessControl(access);
            var shown = -1;
            bool appendRefused = false, deleteRefused = false;
            try
            {
                shown = store.Load().Count;
                try { store.Append(Run(9, 7)); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { appendRefused = true; }
                try { store.DeleteAccount(7); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { deleteRefused = true; }
            }
            finally
            {
                file = new FileInfo(path);
                access = file.GetAccessControl();
                access.RemoveAccessRuleAll(deny);
                file.SetAccessControl(access);
            }
            T.Check(shown == 0);
            T.Check(appendRefused);
            T.Check(deleteRefused);
            T.Check(store.Load().Count == 3);
            T.Check(!File.Exists(Path.Combine(Path.GetDirectoryName(path)!, "runs.bad.json")));
        });
    }

    // JSON allows a null wherever the program writes a list or a text. A file edited by hand into
    // that shape is damaged like one that is no JSON: nothing of it is shown, and the next run
    // sets it aside.
    [TestCase]
    public static void ANullWhereAListOrATextBelongsIsDamage()
    {
        static string Shape(string fields) =>
            """[{"start":"2026-12-18T19:05:12Z","end":"2026-12-18T19:24:40Z", """ + fields + "}]";
        string[] shapes =
        [
            Shape(""" "day":"2026-12-19","tasks":null """),
            Shape(""" "day":"2026-12-19","ap_used":null,"tasks":[] """),
            Shape(""" "day":"2026-12-19","tasks":[null] """),
            Shape(""" "day":"2026-12-19","tasks":[{"id":null,"status":"succeeded","message":""}] """),
            Shape(""" "day":"2026-12-19","tasks":[{"id":"cafe","status":null,"message":null}] """),
            Shape(""" "day":null,"tasks":[] """),
        ];
        foreach (var shape in shapes)
        {
            WithStore((store, path) =>
            {
                var bad = Path.Combine(Path.GetDirectoryName(path)!, "runs.bad.json");
                File.WriteAllText(path, shape);
                T.Check(store.Load().Count == 0);
                store.Append(Run(0, 7));
                T.Check(store.Load().Count == 1);
                T.Check(File.Exists(bad) && File.ReadAllText(bad) == shape);
            });
        }

        // What the program writes itself stays readable: a run without tasks, and one without readings.
        WithStore((store, path) =>
        {
            File.WriteAllText(path, Shape(""" "day":"2026-12-19","before":null,"after":null,"error":null,"uid":null,"ap_used":{"spend":null},"tasks":[] """));
            T.Check(store.Load().Count == 1);
        });
    }

    [TestCase]
    public static void AMissingFileIsAnEmptyHistory()
    {
        WithStore((store, path) =>
        {
            T.Check(store.Load().Count == 0 && store.DeleteAccount(7) == 0 && !File.Exists(path));
        });
    }

    [TestCase]
    public static void DeleteAccountRemovesOnlyThatUid()
    {
        WithStore((store, _) =>
        {
            store.Append(Run(0, 7));
            store.Append(Run(1, 8));
            store.Append(Run(2));
            store.Append(Run(3, 7));
            T.Check(store.DeleteAccount(7) == 2);
            var left = store.Load();
            T.Check(left.Count == 2 && left[0].Uid == 8 && left[1].Uid is null);
            T.Check(store.DeleteAccount(7) == 0 && store.Load().Count == 2);
        });
    }

    [TestCase]
    public static void ApUsedSeparatesNothingReadFromPartlyRead()
    {
        static RunFigures.ApUsed Of(params (string Id, long? Used)[] tasks)
        {
            var run = new RunRecord();
            foreach (var (id, used) in tasks) run.ApUsed[id] = used;
            return RunFigures.ApUsedOf(run);
        }
        T.Check(Of(("event", 130), ("mission", null)) == new RunFigures.ApUsed(130, true));
        T.Check(Of(("event", 0), ("mission", 40)) == new RunFigures.ApUsed(40, false));
        T.Check(Of() == new RunFigures.ApUsed(null, false));
        T.Check(Of(("mission", null)) == new RunFigures.ApUsed(null, true));

        var changed = new RunRecord { Before = new() { ["credits"] = 100, ["ap"] = 50 }, After = new() { ["credits"] = 700 } };
        T.Check(RunFigures.Change(changed, "credits") == 600);
        T.Check(RunFigures.Change(changed, "ap") is null && RunFigures.Change(changed, "pyroxene") is null);
        T.Check(RunFigures.Change(new RunRecord { After = new() { ["credits"] = 700 } }, "credits") is null);   // Before is null
        var spent = new RunRecord { Before = new() { ["pyroxene"] = 90 }, After = new() { ["pyroxene"] = 30 } };
        T.Check(RunFigures.Change(spent, "pyroxene") == -60);
    }

    [TestCase]
    public static void TheTaskListSaysWhichTasksSpendAp()
    {
        T.Check(!Make.Task("cafe").SpendsAp);
        T.Check(RunRecordStore.DefaultPath.EndsWith("runs.json") &&
                Path.GetDirectoryName(RunRecordStore.DefaultPath) == Path.GetDirectoryName(SettingsStore.FilePath));
    }
}
