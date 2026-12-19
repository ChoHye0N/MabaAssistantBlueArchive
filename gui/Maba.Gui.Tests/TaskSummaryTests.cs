// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using Maba.Gui.ViewModels;

namespace Maba.Gui.Tests;

// The summary line of a task whose blocks run in sequence, on the settings of the mission task.
public static class TaskSummaryTests
{
    private const string None = "지금 설정으로는 아무것도 하지 않습니다.";

    private static string Line(string saved, Dictionary<string, string>? strings = null)
    {
        Host.App();
        var text = Make.Text(strings ?? Make.MissionStrings());
        var task = new TaskItemViewModel(Make.MissionTask(), true, Make.Saved(saved), () => { }, text);
        var line = TaskSummaryBuilder.Text(TaskSummaryBuilder.Build("spend_mission", task.Groups, text), None);
        T.Check(task.HasSummary && task.SummaryText == line);        // the task shows the same line
        return line;
    }

    [TestCase]
    public static void TheLineOfTheDrawing()
    {
        T.Check(Line("""{"batch_presets":["1","3"]}""") == "1 일괄 소탕 · 프리셋 1, 3 · 최대 → 2 남은 AP 소탕 · 최고 단계 · 최대");
    }

    [TestCase]
    public static void ABlockThatIsOffOrCanDoNothingIsLeftOut()
    {
        T.Check(Line("{}") == "2 남은 AP 소탕 · 최고 단계 · 최대");
        T.Check(Line("""{"sweep":false,"batch_presets":["2"]}""") == "1 일괄 소탕 · 프리셋 2 · 최대");
        T.Check(Line("""{"sweep":false,"batch":false,"batch_presets":["2"]}""") == None);
        T.Check(Line("""{"sweep":false}""") == None);                // the batch block is on but has no preset
    }

    [TestCase]
    public static void BriefsFormatsAndBoolParts()
    {
        T.Check(Line("""{"batch_presets":["1","3"],"batch_runs":2,"batch_rotate":true,"batch_only_campaign":true,"stage":"05","sweep_runs":5}""")
                == "1 일괄 소탕 · 프리셋 1, 3 · 하루에 하나씩 · 2회 · 캠페인 중에만 → 2 남은 AP 소탕 · 05단계 · 5회");
    }

    [TestCase]
    public static void WithoutBriefStringsTheControlTextIsUsed()
    {
        var strings = Make.MissionStrings();
        foreach (var key in strings.Keys.Where(k => k.StartsWith("SettingBrief.", StringComparison.Ordinal)).ToList()) strings.Remove(key);
        T.Check(strings.Count == Make.MissionStrings().Count - 3);
        T.Check(Line("""{"batch_presets":["1","3"]}""", strings) == "1 일괄 소탕 · 1, 3 · 최대 → 2 남은 AP 소탕 · 최고 단계 · 최대");
    }

    [TestCase]
    public static void TheLineFollowsEveryChange()
    {
        Host.App();
        var text = Make.Text(Make.MissionStrings());
        var changes = 0;
        var task = new TaskItemViewModel(Make.MissionTask(), true, Make.Saved("{}"), () => ++changes, text);
        var seen = new List<string?>();
        task.PropertyChanged += (_, e) => seen.Add(e.PropertyName);
        task.Groups[0].Items[0].Segments[2].IsOn = true;            // preset 3
        T.Check(task.SummaryText == "1 일괄 소탕 · 프리셋 3 · 최대 → 2 남은 AP 소탕 · 최고 단계 · 최대");
        T.Check(seen.Contains(nameof(TaskItemViewModel.SummaryText)) && seen.Contains(nameof(TaskItemViewModel.SummarySteps)) && changes == 1);
        T.Check(task.SummarySteps.Count == 2 && task.SummarySteps[0].Number == 1 && task.SummarySteps[0].Title == "일괄 소탕" &&
                string.Join("|", task.SummarySteps[0].Parts) == "프리셋 3|최대");
        task.Groups[1].Switch!.BoolValue = false;
        T.Check(task.SummaryText == "1 일괄 소탕 · 프리셋 3 · 최대");
        task.Groups[0].Switch!.BoolValue = false;
        T.Check(task.SummaryText == None && task.SummarySteps.Count == 0);
    }

    // A plain switch has no segment to name: its label stands for it while it is on.
    [TestCase]
    public static void APlainSwitchIsNamedByItsLabelAndBlocksWithoutNumbersHaveNoBadge()
    {
        Host.App();
        var text = Make.Text(new Dictionary<string, string> { ["Setting.t.fast"] = "빠르게", ["SettingGroup.t.g"] = "묶음" });
        var task = new TaskItemViewModel(Make.Task("t", "",
            Make.Setting("fast", "bool", true, group: "g"), Make.Setting("count", "int", 2, 1, 9, group: "g")),
            true, null, () => { }, text);
        T.Check(TaskSummaryBuilder.Text(TaskSummaryBuilder.Build("t", task.Groups, text), None) == "묶음 · 빠르게 · 2");
        task.Groups[0].Items[0].BoolValue = false;
        T.Check(TaskSummaryBuilder.Text(TaskSummaryBuilder.Build("t", task.Groups, text), None) == "묶음 · 2");
    }
}
