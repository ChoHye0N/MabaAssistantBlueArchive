// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using Maba.Gui.Native;

namespace Maba.Gui.Tests;

// What the GUI reads from the task list Core reports (`MabaGetTasks`). The sample has the shape Core
// writes; Core's own test of that call (`ApiCreateLoadsRepoData`) holds the same names on its side,
// so a name changed on one side only fails one of the two.
public static class CoreClientTests
{
    private const string Sample = """
        [{"id":"read","name":"Read","order":10,"after":[],"pin":"first","status":"ready","implemented":true,
          "needs_ocr":true,"group_sequence":false,"spends_ap":false,"settings":[]},
         {"id":"spend","name":"Spend","order":50,"after":["read"],"pin":"","status":"wip","implemented":false,
          "needs_ocr":false,"group_sequence":true,"spends_ap":true,
          "settings":[
            {"key":"sweep","type":"bool","choices":[],"description":"Sweep","ui":"","group":"sweep","zero_is":"","min_items":0,
             "default":true},
            {"key":"times","type":"int","choices":[],"description":"Times","ui":"segments","group":"sweep","zero_is":"max",
             "min_items":0,"default":3,"min":0,"max":7},
            {"key":"when","type":"choice","choices":["always","campaign"],"description":"When","ui":"segments","group":"sweep",
             "zero_is":"","min_items":0,"default":"always"},
            {"key":"presets","type":"list","choices":["1","2","3"],"description":"Presets","ui":"checklist","group":"batch",
             "zero_is":"","min_items":1,"labels":{"1":"One","2":"Two","3":"3"},"default":["1","2"]}]}]
        """;

    [TestCase]
    public static void ATaskIsReadWithEveryFieldCoreWrites()
    {
        var tasks = CoreClient.ParseTasks(Sample);
        T.Check(tasks.Count == 2);
        if (tasks.Count != 2) return;

        var read = tasks[0];
        T.Check(read.Id == "read" && read.Name == "Read" && read.Status == "ready");
        T.Check(read.Pin == "first");
        T.Check(read.Implemented);
        T.Check(read.NeedsOcr);
        T.Check(!read.GroupSequence && !read.SpendsAp);
        T.Check(read.After.Count == 0 && read.Settings.Count == 0);

        var spend = tasks[1];
        T.Check(spend.Id == "spend" && spend.Status == "wip" && spend.Pin == "");
        T.Check(!spend.Implemented && !spend.NeedsOcr);
        T.Check(spend.GroupSequence);
        T.Check(spend.SpendsAp);
        T.Check(spend.After.SequenceEqual(["read"]));
        T.Check(spend.Settings.Count == 4);
    }

    [TestCase]
    public static void ASettingIsReadWithEveryFieldCoreWrites()
    {
        var settings = CoreClient.ParseTasks(Sample)[1].Settings;
        T.Check(settings.Count == 4);
        if (settings.Count != 4) return;

        var sweep = settings[0];
        T.Check(sweep.Key == "sweep" && sweep.Type == "bool" && sweep.Description == "Sweep");
        T.Check(sweep.Default?.GetValue<bool>() == true);
        T.Check(sweep.Group == "sweep" && sweep.Ui == "" && sweep.ZeroIs == "" && sweep.MinItems == 0);
        T.Check(sweep.Min is null && sweep.Max is null && sweep.Choices.Count == 0 && sweep.Labels.Count == 0);

        var times = settings[1];
        T.Check(times.Type == "int" && times.Default?.GetValue<int>() == 3);
        T.Check(times.Min == 0 && times.Max == 7);
        T.Check(times.Ui == "segments");
        T.Check(times.ZeroIs == "max");

        var when = settings[2];
        T.Check(when.Type == "choice" && when.Default?.GetValue<string>() == "always");
        T.Check(when.Choices.SequenceEqual(["always", "campaign"]));

        var presets = settings[3];
        T.Check(presets.Type == "list" && presets.Ui == "checklist");
        T.Check(presets.Group == "batch");
        T.Check(presets.MinItems == 1);
        T.Check(presets.Default?.AsArray().Select(v => v?.GetValue<string>()).SequenceEqual(["1", "2"]) == true);
        T.Check(presets.Labels.Count == 3 && presets.Labels["1"] == "One" && presets.Labels["3"] == "3");
    }

    // A list without tasks, and entries that leave fields out: nothing stops, the fields are empty.
    [TestCase]
    public static void FieldsThatAreNotThereAreEmpty()
    {
        T.Check(CoreClient.ParseTasks("[]").Count == 0);
        var tasks = CoreClient.ParseTasks("""[1, {"id":"bare"}, {"id":"one","settings":[{"key":"k"}, 2]}]""");
        T.Check(tasks.Count == 2);
        if (tasks.Count != 2) return;
        var bare = tasks[0];
        T.Check(bare.Id == "bare" && bare.Name == "" && bare.Pin == "" && bare.Status == "");
        T.Check(!bare.Implemented && !bare.NeedsOcr && !bare.GroupSequence && !bare.SpendsAp);
        T.Check(bare.After.Count == 0 && bare.Settings.Count == 0);
        var setting = tasks[1].Settings.Single();
        T.Check(setting.Key == "k" && setting.Type == "" && setting.Default is null && setting.Group == "" && setting.MinItems == 0);
    }
}
