// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using System.Text.Json.Nodes;
using Maba.Gui.Native;
using Maba.Gui.ViewModels;

namespace Maba.Gui.Tests;

// Task settings as the screen draws them: which control, which value, which block.
public static class SettingsTests
{
    private static readonly Func<string, string?> Text = Make.Text(new Dictionary<string, string>(Make.MissionStrings())
    {
        ["Setting.t.mode"] = "여러 개일 때", ["Setting.t.mode.off"] = "모두 실행", ["Setting.t.mode.on"] = "하루에 하나씩",
        ["Setting.None"] = "안 함", ["Setting.t.place.2"] = "교실", ["SettingHint.t.mode"] = "도움말", ["SettingGroup.t.y"] = "첫 묶음", ["SettingWarn.t.picks"] = "하나 이상 골라야 합니다",
    });

    private static int _changes;

    private static SettingItemViewModel Item(CoreSetting setting, string? saved = null) =>
        new("t", setting, saved == null ? null : JsonNode.Parse(saved), () => ++_changes, Text);

    private static string Labels(SettingItemViewModel item) => string.Join("|", item.Segments.Select(s => s.Label));

    private static string On(SettingItemViewModel item) => string.Join("|", item.Segments.Where(s => s.IsOn).Select(s => s.Value));

    private static string Json(SettingItemViewModel item) => item.ToJson()!.ToJsonString();

    private static readonly string[] Seven = { "1", "2", "3", "4", "5", "6", "7" };

    [TestCase]
    public static void ControlFollowsTypeAndHints()
    {
        T.Check(Item(Make.Setting("k", "bool")).Control == SettingControl.Switch);
        var mode = Item(Make.Setting("mode", "bool", ui: "segmented", group: "g"));
        T.Check(mode.Control == SettingControl.BoolSegments && Labels(mode) == "모두 실행|하루에 하나씩");
        T.Check(mode.Group == "g" && mode.Hint == "도움말" && mode.Label == "여러 개일 때");
        T.Check(Item(Make.Setting("k", "bool", ui: "group_switch", group: "g")).Control == SettingControl.GroupSwitch);
        var number = Item(Make.Setting("k", "int", 2, 1, 9));
        T.Check(number.Control == SettingControl.Number && number.Segments.Count == 0 && number.Group == "" && number.Hint == "");
        T.Check(number.Label == "k (description)");                  // no string: the data's own text
        var few = Item(Make.Setting("k", "int", 0, 0, 3, zeroIs: "max"));
        T.Check(few.Control == SettingControl.MaxSegments && Labels(few) == "최대|1회|2회|3회");
        T.Check(Item(Make.Setting("k", "int", 0, 0, 4, zeroIs: "max")).Control == SettingControl.MaxSegments);
        T.Check(Item(Make.Setting("k", "int", 0, 0, 5, zeroIs: "max")).Control == SettingControl.MaxOrNumber);
        var many = Item(Make.Setting("k", "int", 0, 0, 50, zeroIs: "max"));
        T.Check(many.Control == SettingControl.MaxOrNumber && Labels(many) == "최대|직접 입력");
        var team = Item(Make.Setting("k", "int", 1, 1, 4, ui: "segmented"));
        T.Check(team.Control == SettingControl.IntSegments && Labels(team) == "1|2|3|4" && On(team) == "1");
        T.Check(Labels(Item(Make.Setting("quick", "int", 0, 0, 2, ui: "segmented"))) == "안 함|1회|2회");   // from 0: a count
        T.Check(Labels(Item(Make.Setting("place", "int", 1, 1, 3, ui: "segmented"))) == "1|교실|3");         // a text of its own where there is one
        var choices = new[] { "highest", "05" };
        T.Check(Item(Make.Setting("k", "choice", choices: choices)).Control == SettingControl.DropDown);
        var bar = Item(Make.Setting("k", "choice", choices: choices, ui: "segmented"));
        T.Check(bar.Control == SettingControl.ChoiceSegments && Labels(bar) == "최고 단계|05");
        var picks = Item(Make.Setting("k", "list", choices: Seven, ui: "segmented"));
        T.Check(picks.Control == SettingControl.ListSegments && Labels(picks) == "1|2|3|4|5|6|7");
        var rooms = Item(Make.Setting("k", "list", choices: new[] { "a", "b" }, ui: "checklist",
                                      labels: new Dictionary<string, string> { ["a"] = "가", ["b"] = "나" }));
        T.Check(rooms.Control == SettingControl.Checklist && Labels(rooms) == "가|나");
        T.Check(Item(Make.Setting("k", "list")).Control == SettingControl.ListText);
    }

    [TestCase]
    public static void OneSegmentOfABarIsChosen()
    {
        _changes = 0;
        var runs = Item(Make.Setting("k", "int", 0, 0, 3, zeroIs: "max"), "2");
        T.Check(On(runs) == "2" && Json(runs) == "2" && runs.DisplayValue == "2회" && runs.ValueKey == "2");
        runs.Segments[0].IsOn = true;
        T.Check(On(runs) == "0" && Json(runs) == "0" && runs.DisplayValue == "최대" && runs.ValueKey == "0" && _changes == 1);
        runs.Segments[0].IsOn = false;                               // a press on the chosen segment leaves it chosen
        T.Check(On(runs) == "0" && Json(runs) == "0" && _changes == 1);

        var team = Item(Make.Setting("k", "int", 1, 1, 4, ui: "segmented"), "3");
        T.Check(On(team) == "3" && Json(team) == "3" && team.DisplayValue == "3" && team.ValueKey == "3" && _changes == 1);
        if (team.Segments.Count == 4) team.Segments[1].IsOn = true;
        T.Check(On(team) == "2" && Json(team) == "2" && _changes == 2);
        T.Check(On(Item(Make.Setting("k", "int", 1, 1, 4, ui: "segmented"), "5")) == "1");               // saved, but no such segment

        var mode = Item(Make.Setting("mode", "bool", ui: "segmented"));
        T.Check(On(mode) == "false" && mode.DisplayValue == "모두 실행" && mode.ValueKey == "false");
        mode.Segments[1].IsOn = true;
        T.Check(On(mode) == "true" && Json(mode) == "true" && mode.BoolValue && mode.DisplayValue == "하루에 하나씩" && mode.ValueKey == "true");
        mode.BoolValue = false;                                      // set from elsewhere: the bar follows
        T.Check(On(mode) == "false");

        var stage = Item(Make.Setting("k", "choice", "05", choices: new[] { "highest", "05" }, ui: "segmented"));
        T.Check(On(stage) == "05" && stage.DisplayValue == "05" && stage.ValueKey == "05");
        stage.Segments[0].IsOn = true;
        T.Check(On(stage) == "highest" && Json(stage) == "\"highest\"" && stage.DisplayValue == "최고 단계" && stage.ValueKey == "highest");
        var drop = Item(Make.Setting("k", "choice", choices: new[] { "highest", "05" }));
        T.Check(drop.DisplayValue == "최고 단계" && drop.ChoiceItems.Count == 2);
    }

    // Places of the game carry the game's names and a count says what it counts, in the program's own strings.
    [TestCase]
    public static void SegmentsOfTheProgramsTasksAreNamed()
    {
        Host.App();
        string[] Segments(string task, string key, int min, int max) =>
            new SettingItemViewModel(task, Make.Setting(key, "int", min, min, max, ui: "segmented"), null, () => { }, Strings.Find)
                .Segments.Select(s => s.Label).ToArray();
        var places = Segments("bounty", "location", 1, 3);
        T.Check(places.Distinct().Count() == 3 && places.All(p => p.Length > 1 && !char.IsDigit(p[0])));
        foreach (var (task, key, max) in new[] { ("craft", "quick_crafts", 3), ("tactical_challenge", "matches", 5) })
        {
            var counts = Segments(task, key, 0, max);
            T.Check(counts[0] == Strings.Get("Setting.None"));
            T.Check(counts.Skip(1).SequenceEqual(Enumerable.Range(1, max).Select(n => Strings.Format("Setting.TimesFormat", n))));
        }
    }

    [TestCase]
    public static void AnyNumberOfSegmentsOfAListIsChosen()
    {
        _changes = 0;
        var picks = Item(Make.Setting("picks", "list", choices: Seven, ui: "segmented", minItems: 1), """["3","1"]""");
        T.Check(On(picks) == "1|3" && Json(picks) == """["1","3"]""" && picks.DisplayValue == "1, 3" && picks.ValueKey == "");
        T.Check(!picks.BelowMinItems && _changes == 0);              // loading is not a change
        picks.Segments[0].IsOn = false;
        picks.Segments[2].IsOn = false;
        T.Check(Json(picks) == "[]" && picks.DisplayValue == "" && picks.BelowMinItems && _changes == 2);
        picks.Segments[6].IsOn = true;
        T.Check(Json(picks) == """["7"]""" && !picks.BelowMinItems);
        var rooms = Item(Make.Setting("k", "list", new[] { "b" }, choices: new[] { "a", "b" }, ui: "checklist",
                                      labels: new Dictionary<string, string> { ["a"] = "가", ["b"] = "나" }));
        T.Check(On(rooms) == "b" && rooms.DisplayValue == "나" && !rooms.BelowMinItems);
        var names = Item(Make.Setting("k", "list", minItems: 2), """["Hina"]""");
        T.Check(names.ListText == "Hina" && names.BelowMinItems && names.DisplayValue == "Hina");
        names.ListText = "Hina, Aru";
        T.Check(!names.BelowMinItems && Json(names) == """["Hina","Aru"]""");
    }

    [TestCase]
    public static void PlainControlsShowTheirValue()
    {
        var on = Item(Make.Setting("k", "bool", true));
        T.Check(on.ValueKey == "true" && on.DisplayValue == "" && Json(on) == "true");
        var number = Item(Make.Setting("k", "int", 2, 1, 9), "7");
        T.Check(number.DisplayValue == "7" && number.ValueKey == "7" && Json(number) == "7");
        number.IntValue = 3;
        T.Check(number.DisplayValue == "3" && Json(number) == "3");
    }

    [TestCase]
    public static void MaxOrNumberWritesZeroOrTheTypedNumber()
    {
        var runs = Item(Make.Setting("k", "int", 0, 0, 50, zeroIs: "max"), "5");
        T.Check(runs.IsCustom && runs.CustomValue == 5 && Json(runs) == "5" && On(runs) == "custom" && runs.DisplayValue == "5회");
        runs.Segments[0].IsOn = true;                                // "최대"
        T.Check(!runs.IsCustom && Json(runs) == "0" && runs.DisplayValue == "최대" && runs.ValueKey == "0" && runs.CustomValue == 5);
        runs.Segments[1].IsOn = true;                                // "직접 입력" again: the number is back
        T.Check(runs.IsCustom && Json(runs) == "5" && runs.ValueKey == "5");
        runs.CustomValue = 12;
        T.Check(Json(runs) == "12" && runs.DisplayValue == "12회");
        runs.CustomValue = 0;                                        // 0 is "최대", never a typed number
        T.Check(runs.CustomValue == 1 && Json(runs) == "1");
        runs.CustomValue = 99;
        T.Check(runs.CustomValue == 50 && Json(runs) == "50");

        var fresh = Item(Make.Setting("k", "int", 0, 0, 50, zeroIs: "max"), "0");
        T.Check(!fresh.IsCustom && Json(fresh) == "0" && On(fresh) == "max");
        fresh.IsCustom = true;
        T.Check(Json(fresh) == "1" && On(fresh) == "custom");
    }

    [TestCase]
    public static void ASavedValueThatNoLongerFitsFallsBackToTheDefault()
    {
        T.Check(Json(Item(Make.Setting("k", "int", 1, 0, 3), "99")) == "1");
        T.Check(Json(Item(Make.Setting("k", "int", 1, 0, 3), "-1")) == "1");
        T.Check(Json(Item(Make.Setting("k", "int", 1, 0, 3), "2.5")) == "1");
        T.Check(Json(Item(Make.Setting("k", "int", 1, 0, 3), "\"2\"")) == "1");
        T.Check(Json(Item(Make.Setting("k", "int", 1, 0, 3), "3")) == "3");
        T.Check(Json(Item(Make.Setting("k", "int", 0, 0, 3, zeroIs: "max"), "9")) == "0");
        T.Check(Json(Item(Make.Setting("k", "int", 0, 0, 50, zeroIs: "max"), "51")) == "0");
        T.Check(Json(Item(Make.Setting("k", "choice", "highest", choices: new[] { "highest", "05" }), "\"13\"")) == "\"highest\"");
        T.Check(Json(Item(Make.Setting("k", "choice", "highest", choices: new[] { "highest", "05" }), "5")) == "\"highest\"");
        // A list keeps the items that are still allowed.
        T.Check(Json(Item(Make.Setting("k", "list", choices: Seven, ui: "segmented"), """["1","9"]""")) == """["1"]""");
        T.Check(Json(Item(Make.Setting("k", "list", choices: Seven, ui: "checklist"), """["9",3,"2","2"]""")) == """["2"]""");
        T.Check(Json(Item(Make.Setting("k", "list", new[] { "2" }, choices: Seven), "\"1\"")) == """["2"]""");
        T.Check(Json(Item(Make.Setting("k", "list"), """["Hina",7]""")) == """["Hina"]""");
        T.Check(Json(Item(Make.Setting("k", "bool", true), "\"x\"")) == "true");
        T.Check(Json(Item(Make.Setting("k", "bool", true), "0")) == "true");
        T.Check(Json(Item(Make.Setting("k", "bool", true), "null")) == "true");
        T.Check(Json(Item(Make.Setting("k", "bool", true), "false")) == "false");
    }

    private static TaskItemViewModel Task(CoreTask task, string saved = "{}") =>
        new(task, true, Make.Saved(saved), () => ++_changes, Text);

    [TestCase]
    public static void GroupsKeepFileOrderAndPlainSettingsComeFirst()
    {
        Host.App();
        var task = Make.Task("t", "",
            Make.Setting("a", "bool"), Make.Setting("b", "bool", group: "y"),
            Make.Setting("c", "bool", group: "x"), Make.Setting("d", "int", 1, 0, 3, group: "y"));
        var plain = Task(task);
        T.Check(string.Join(",", plain.PlainSettings.Select(s => s.Key)) == "a");
        T.Check(string.Join(";", plain.Groups.Select(g => g.Id + ":" + string.Join(",", g.Items.Select(s => s.Key)))) == "y:b,d;x:c");
        T.Check(plain.Groups.All(g => g.Number == 0 && g.Switch == null && g.IsOn) && !plain.HasSummary && plain.SummaryText == "");
        T.Check(plain.Groups[0].Title == "첫 묶음" && plain.Groups[1].Title == "x");   // no string: the id
        T.Check(string.Join(",", plain.Settings.Select(s => s.Key)) == "a,b,c,d");      // what is saved and sent keeps the file's order
        var numbered = Task(task with { GroupSequence = true });
        T.Check(string.Join(",", numbered.Groups.Select(g => g.Number)) == "1,2" && numbered.HasSummary);
    }

    [TestCase]
    public static void TheSwitchOfAGroupIsNotOneOfItsRows()
    {
        Host.App();
        var task = Task(Make.MissionTask());
        T.Check(task.PlainSettings.Count == 0 && task.Groups.Count == 2);
        var batch = task.Groups[0];
        T.Check(batch.Id == "batch" && batch.Title == "일괄 소탕" && batch.Number == 1 && batch.Switch?.Key == "batch" && batch.IsOn);
        T.Check(string.Join(",", batch.Items.Select(s => s.Key)) == "batch_presets,batch_rotate,batch_runs,batch_only_campaign");
        var seen = new List<string?>();
        batch.PropertyChanged += (_, e) => seen.Add(e.PropertyName);
        batch.Switch!.BoolValue = false;
        T.Check(!batch.IsOn && seen.Contains(nameof(SettingGroupViewModel.IsOn)));
        // Switched off, the rows keep their values.
        T.Check(task.SettingsJson()["batch"]!.GetValue<bool>() == false && task.SettingsJson()["batch_runs"]!.GetValue<long>() == 0);
    }

    [TestCase]
    public static void TheWarningShowsOnlyWhileTheGroupIsOn()
    {
        Host.App();
        var task = Task(Make.Task("t", "",
            Make.Setting("on", "bool", true, ui: "group_switch", group: "y"),
            Make.Setting("picks", "list", choices: Seven, ui: "segmented", group: "y", minItems: 1),
            Make.Setting("more", "list", choices: Seven, ui: "segmented", group: "y", minItems: 1)));
        var group = task.Groups[0];
        var seen = new List<string?>();
        group.PropertyChanged += (_, e) => seen.Add(e.PropertyName);
        T.Check(group.Warning == "하나 이상 골라야 합니다");            // of the first setting below its minimum
        group.Switch!.BoolValue = false;
        T.Check(group.Warning == "" && seen.Contains(nameof(SettingGroupViewModel.Warning)));
        group.Switch.BoolValue = true;
        seen.Clear();
        group.Items[0].Segments[2].IsOn = true;
        T.Check(group.Warning == "" && seen.Contains(nameof(SettingGroupViewModel.Warning)));   // `more` has no text: nothing shows
        group.Items[0].Segments[2].IsOn = false;
        T.Check(group.Warning == "하나 이상 골라야 합니다");
    }
}
