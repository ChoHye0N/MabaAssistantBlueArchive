// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using Maba.Gui.Services;
using Maba.Gui.ViewModels;
using Maba.Gui.Views;

namespace Maba.Gui.Tests;

// The tile "마지막 실행": the figures of the newest run record, and the record a run leaves behind.
// Every number here is made up.
public static class LastRunTileTests
{
    private static readonly Dictionary<string, string> Korean = new()
    {
        ["Tile.When"] = "{0:M월 d일 HH:mm}",
        ["Tile.WhenStopped"] = "{0} · 중지됨",
        ["Tile.WhenError"] = "{0} · 실행 오류",
        ["Tile.Credits"] = "{0} 크레딧",
        ["Tile.Pyroxene"] = "{0} 청휘석",
        ["Tile.ApUsed"] = "{0} AP 사용",
        ["Tile.ApUsed.Note"] = "일부만 읽음",
        ["Tile.Done"] = "{0} 완료",
        ["Tile.Skipped"] = "{0} 건너뜀",
        ["Tile.Failed"] = "{0} 실패",
        ["Tile.Unread"] = "–",
    };

    private static readonly TimeZoneInfo Seoul = TimeZoneInfo.CreateCustomTimeZone("test+9", TimeSpan.FromHours(9), "test+9", "test+9");

    private static LastRunTile Tile(RunRecord run) => LastRunTile.From(run, Make.Text(Korean), Seoul)!;

    private static RunRecord Run(int succeeded = 0, int skipped = 0, int failed = 0)
    {
        var run = new RunRecord { Start = DateTimeOffset.Parse("2026-12-17T19:05:12Z"), End = DateTimeOffset.Parse("2026-12-17T19:24:40Z") };
        void Add(int count, string status)
        {
            for (var i = 0; i < count; ++i) run.Tasks.Add(new RunTaskResult(status + i, status, ""));
        }
        Add(succeeded, "succeeded");
        Add(skipped, "skipped");
        Add(failed, "failed");
        return run;
    }

    [TestCase]
    public static void FiguresOfARun()
    {
        var run = Run(succeeded: 16, skipped: 1);
        run.Before = new() { ["credits"] = 1_000_000, ["pyroxene"] = 1_200 };
        run.After = new() { ["credits"] = 1_600_000, ["pyroxene"] = 1_200 };
        run.ApUsed = new() { ["a"] = 290, ["b"] = 80 };
        var tile = Tile(run);
        T.Check(tile.Credits == "+600,000 크레딧" && tile.Pyroxene == "0 청휘석" && tile.ApUsed == "370 AP 사용");
        T.Check(tile.Done == "16 완료" && tile.Skipped == "1 건너뜀" && tile.Failed == "");
        T.Check(tile.When == "12월 18일 04:05");       // the local time of the start

        run.After["pyroxene"] = 90;                     // a loss carries its sign
        run.ApUsed = new() { ["a"] = 1_290 };
        tile = Tile(run);
        T.Check(tile.Pyroxene == "-1,110 청휘석" && tile.ApUsed == "1,290 AP 사용");
    }

    [TestCase]
    public static void WhatWasNotReadIsADash()
    {
        var run = Run(succeeded: 2);
        run.After = new() { ["credits"] = 5 };          // no Before
        var tile = Tile(run);
        T.Check(tile.Credits == "– 크레딧" && tile.Pyroxene == "– 청휘석" && tile.ApUsed == "– AP 사용");
        T.Check(tile.Skipped == "0 건너뜀");

        run.ApUsed = new() { ["a"] = 290, ["b"] = null };
        T.Check(Tile(run) is { ApUsed: "290 AP 사용", ApNote: "일부만 읽음" });
        run.ApUsed = new() { ["b"] = null };            // no number at all: a dash, not a zero
        T.Check(Tile(run) is { ApUsed: "– AP 사용", ApNote: "" });
        run.ApUsed = new() { ["a"] = 0 };               // spent nothing is a number
        T.Check(Tile(run) is { ApUsed: "0 AP 사용", ApNote: "" });
    }

    [TestCase]
    public static void FailedTasksAreNamed()
    {
        var tile = Tile(Run(succeeded: 3, failed: 2));
        T.Check(tile.Failed == "2 실패" && tile.Done == "3 완료");
    }

    [TestCase]
    public static void NoRecordNoTile()
    {
        T.Check(LastRunTile.From(null, Make.Text(Korean), Seoul) is null);
    }

    [TestCase]
    public static void AStoppedRunAndARunErrorSaySo()
    {
        var run = Run(succeeded: 1);
        run.Cancelled = true;
        T.Check(Tile(run).When == "12월 18일 04:05 · 중지됨");
        run.Error = "the game did not start";            // the error counts first
        T.Check(Tile(run).When == "12월 18일 04:05 · 실행 오류");
    }

    // ---- the records in use ----

    private static JsonObject TaskEvent(string id, string status, string values) => Make.Json(
        $$"""{"type":"task","id":"{{id}}","status":"{{status}}","message":"","values":{{values}}}""");

    private static JsonObject Finished(bool cancelled = false, string error = "") => Make.Json(
        $$"""{"type":"run","status":"finished","ok":true,"cancelled":{{(cancelled ? "true" : "false")}},"error":"{{error}}"}""");

    private static MainViewModel Model()
    {
        Host.App();
        File.Delete(RunRecordStore.DefaultPath);
        var model = RunOrderTests.Model(RunOrderTests.Saved());
        model.ShowTasks([Make.Task("before", "first"), Make.Task("cafe"), Make.Task("spend") with { SpendsAp = true }, Make.Task("info", "last")]);
        return model;
    }

    private static IReadOnlyList<RunRecord> Stored() => new RunRecordStore(RunRecordStore.DefaultPath).Load();

    [TestCase]
    public static void ARunLeavesARecordAndTheTileShowsIt()
    {
        using var model = Model();
        T.Check(model.LastRun is null && !model.HasLastRun);
        var start = DateTimeOffset.Parse("2026-12-17T19:05:12Z");
        model.BeginRunRecord(scheduled: true, start);
        model.OnCoreEvent(TaskEvent("before", "succeeded", """{"uid":7,"credits":100,"pyroxene":10,"ap":50}"""));
        model.OnCoreEvent(TaskEvent("cafe", "skipped", """{"ap_used":9}"""));              // not a task that spends AP
        model.OnCoreEvent(TaskEvent("spend", "running", "{}"));
        model.OnCoreEvent(TaskEvent("spend", "succeeded", """{"ap_used":40}"""));
        model.OnCoreEvent(TaskEvent("info", "succeeded", """{"uid":7,"credits":700,"pyroxene":10,"ap":10}"""));
        model.OnCoreEvent(Finished());

        var runs = Stored();
        T.Check(runs.Count == 1);
        if (runs.Count != 1) return;
        var run = runs[0];
        T.Check(run.Start == start && run.End >= start && run.Scheduled && !run.Cancelled && run.Error is null && run.Uid == 7);
        T.Check(run.Day == GameDay.Of(start, 19, 0, TimeZoneInfo.Local).ToString("yyyy-MM-dd"));
        T.Check(run.ApUsed.Count == 1 && run.ApUsed["spend"] == 40);
        T.Check(run.Tasks.Select(t => t.Id + ":" + t.Status).SequenceEqual(["before:succeeded", "cafe:skipped", "spend:succeeded", "info:succeeded"]));
        T.Check(RunFigures.Change(run, "credits") == 600);

        T.Check(model.HasLastRun && model.LastRun == LastRunTile.From(run, Strings.Find, TimeZoneInfo.Local));
        T.Check(model.LastRun!.Credits == Strings.Format("Tile.Credits", "+600") && model.LastRun.ApUsed == Strings.Format("Tile.ApUsed", "40"));

        // The run is over: a stray event starts no second record.
        model.OnCoreEvent(Finished());
        T.Check(Stored().Count == 1);
    }

    [TestCase]
    public static void AStoppedRunAndARunWithAnErrorAreRecordedToo()
    {
        using var model = Model();
        model.BeginRunRecord(scheduled: false, DateTimeOffset.UtcNow);
        model.OnCoreEvent(TaskEvent("cafe", "cancelled", "{}"));
        model.OnCoreEvent(Finished(cancelled: true));
        model.BeginRunRecord(scheduled: false, DateTimeOffset.UtcNow);
        model.OnCoreEvent(Finished(error: "the game did not start"));
        var runs = Stored();
        T.Check(runs.Count == 2);
        if (runs.Count != 2) return;
        T.Check(runs[0].Cancelled && runs[0].Tasks.Count == 1 && runs[0].Error is null);
        T.Check(runs[1].Error == "the game did not start" && runs[1].Tasks.Count == 0 && !runs[1].Cancelled);
        T.Check(model.LastRun!.When.EndsWith(Strings.Format("Tile.WhenError", "").TrimStart()));
    }

    // The window is closed while a run is going: what the run did so far is kept as a stopped run.
    [TestCase]
    public static void ClosingTheProgramDuringARunLeavesItsRecord()
    {
        var model = Model();
        model.BeginRunRecord(scheduled: false, DateTimeOffset.UtcNow);
        model.OnCoreEvent(TaskEvent("spend", "succeeded", """{"ap_used":120}"""));
        model.OnCoreEvent(TaskEvent("cafe", "running", "{}"));
        model.Dispose();
        var runs = Stored();
        T.Check(runs.Count == 1);
        if (runs.Count != 1) return;
        T.Check(runs[0].Cancelled && runs[0].Error is null && runs[0].Tasks.Count == 1 && runs[0].ApUsed["spend"] == 120);
        model.Dispose();                                               // closing twice writes nothing more
        T.Check(Stored().Count == 1);

        // Without a run going, closing writes nothing.
        var idle = Model();
        idle.Dispose();
        T.Check(Stored().Count == 0);
    }

    [TestCase]
    public static void TheNewestRecordIsOnTheTileWhenTheProgramStarts()
    {
        Host.App();
        File.Delete(RunRecordStore.DefaultPath);
        var store = new RunRecordStore(RunRecordStore.DefaultPath);
        store.Append(new RunRecord { Start = DateTimeOffset.Parse("2026-12-16T19:05:12Z"), Tasks = { new RunTaskResult("cafe", "failed", "x") } });
        store.Append(new RunRecord { Start = DateTimeOffset.Parse("2026-12-17T19:05:12Z"), Tasks = { new RunTaskResult("cafe", "succeeded", "") } });
        using var model = RunOrderTests.Model(RunOrderTests.Saved());
        T.Check(model.LastRun is { Failed: "" } && model.LastRun.Done == Strings.Format("Tile.Done", 1));
    }

    // A record file somebody edited by hand must not keep the program from starting.
    [TestCase]
    public static void AHandEditedRecordFileDoesNotStopTheStart()
    {
        Host.App();
        Directory.CreateDirectory(Path.GetDirectoryName(RunRecordStore.DefaultPath)!);
        File.WriteAllText(RunRecordStore.DefaultPath,
                          """[{"start":"2026-12-16T19:05:12Z","end":"2026-12-16T19:24:40Z","day":"2026-12-17","tasks":null}]""");
        try
        {
            using var model = RunOrderTests.Model(RunOrderTests.Saved());
            T.Check(model.LastRun is null && !model.HasLastRun && !model.Calendar.HasRecords);
        }
        finally
        {
            File.Delete(RunRecordStore.DefaultPath);
        }
    }

    [TestCase]
    public static void DeletingAnAccountRecordDeletesItsRunRecords()
    {
        using var model = Model();
        var store = new RunRecordStore(RunRecordStore.DefaultPath);
        store.Append(new RunRecord { Start = DateTimeOffset.Parse("2026-12-15T19:05:12Z"), Uid = 8 });
        store.Append(new RunRecord { Start = DateTimeOffset.Parse("2026-12-16T19:05:12Z"), Uid = 7 });
        var accounts = Path.Combine(Path.GetDirectoryName(SettingsStore.FilePath)!, "accounts");
        Directory.CreateDirectory(accounts);
        File.WriteAllText(Path.Combine(accounts, "7.json"), "{}");
        model.RemoveAccount(new AccountCard("7", "", "", "", "", "", ""));
        T.Check(!File.Exists(Path.Combine(accounts, "7.json")));
        var left = Stored();
        T.Check(left.Count == 1 && left[0].Uid == 8);
        T.Check(model.LastRun == LastRunTile.From(left[0], Strings.Find, TimeZoneInfo.Local));   // the tile follows
    }

    // ---- on the screen ----

    [TestCase]
    public static void TheTileStandsAtTheBottomOfThePaneWithOrWithoutATask()
    {
        using var model = Model();
        var view = new TasksView { DataContext = model };
        Look.Lay(view, 936);
        string[] Shown() => Look.All<TextBlock>(view).Where(Look.Drawn).Select(Look.Says).ToArray();

        // No task chosen and no record yet: the hint, the tile's name and "no run yet".
        T.Check(model.SelectedTask is null);
        T.Check(Shown().Contains(Strings.Get("Summary.Pick")) && Shown().Contains(Strings.Get("Tile.LastRun")));
        T.Check(Shown().Contains(Strings.Get("Summary.NoRun")));

        model.BeginRunRecord(scheduled: false, DateTimeOffset.Parse("2026-12-17T19:05:12Z"));
        model.OnCoreEvent(TaskEvent("spend", "failed", """{"ap_used":null}"""));
        model.OnCoreEvent(Finished());
        Look.Lay(view, 936);
        var tile = model.LastRun!;
        foreach (var text in new[] { tile.When, tile.Credits, tile.Pyroxene, tile.ApUsed, tile.Done, tile.Skipped, tile.Failed })
            T.Check(Shown().Contains(text));
        T.Check(tile.Failed == Strings.Format("Tile.Failed", 1) && !Shown().Contains(Strings.Get("Summary.NoRun")));
        // The failed count is stressed with the weight the theme names: the font has no other.
        var failed = Look.All<TextBlock>(view).First(t => Look.Drawn(t) && Look.Says(t) == tile.Failed);
        T.Check(failed.FontWeight == (FontWeight)view.FindResource("Maba.Weight.Strong"));

        // With a task chosen the tile is still there, below the task.
        model.SelectedTask = model.MiddleTasks[0];
        Look.Lay(view, 936);
        T.Check(Shown().Contains(tile.ApUsed) && !Shown().Contains(Strings.Get("Summary.Pick")));
        var name = Look.All<TextBlock>(view).First(t => Look.Drawn(t) && Look.Says(t) == model.MiddleTasks[0].Name);
        var used = Look.All<TextBlock>(view).First(t => Look.Drawn(t) && Look.Says(t) == tile.ApUsed);
        T.Check(Look.Box(used, view).Top > Look.Box(name, view).Bottom);
    }
}
