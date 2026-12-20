// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using System.Text.Json.Nodes;
using Maba.Gui.Native;

namespace Maba.Gui.Tests;

// The one place tests build what Core would report, so a new field is added here once.
public static class Make
{
    public static CoreTask Task(string id, string pin = "", params CoreSetting[] settings) =>
        new(id, id, Array.Empty<string>(), "ready", true, false, settings) { Pin = pin };

    // A setting as Core reports it. `value` is the default: a bool, an int, a string or a string array;
    // without one the type's own (false, `min`, the first choice, an empty list).
    public static CoreSetting Setting(string key, string type, object? value = null, int? min = null, int? max = null,
                                      string[]? choices = null, string ui = "", string group = "", string zeroIs = "",
                                      int minItems = 0, Dictionary<string, string>? labels = null)
    {
        JsonNode? node = value switch
        {
            bool b => JsonValue.Create(b),
            int i => JsonValue.Create(i),
            string s => JsonValue.Create(s),
            string[] items => new JsonArray(items.Select(s => (JsonNode?)JsonValue.Create(s)).ToArray()),
            _ => type switch
            {
                "bool" => JsonValue.Create(false),
                "int" => JsonValue.Create(min ?? 0),
                "choice" => JsonValue.Create(choices![0]),
                _ => new JsonArray(),
            },
        };
        return new CoreSetting(key, type, node, min, max, choices ?? Array.Empty<string>(), key + " (description)", ui,
                               labels ?? new Dictionary<string, string>())
        {
            Group = group, ZeroIs = zeroIs, MinItems = minItems,
        };
    }

    // Saved values of a task's settings, written as the settings file holds them.
    public static IReadOnlyDictionary<string, JsonNode?> Saved(string json) =>
        JsonNode.Parse(json)!.AsObject().ToDictionary(kv => kv.Key, kv => kv.Value?.DeepClone());

    // The values of a task event, as Core sends them.
    public static JsonObject Json(string json) => JsonNode.Parse(json)!.AsObject();

    // GUI strings by key, for view models that take their text from a function: only these exist.
    public static Func<string, string?> Text(IReadOnlyDictionary<string, string> table) =>
        key => table.TryGetValue(key, out var value) ? value : null;

    // A made-up task with all a block can have: two blocks that run in sequence, a switch each.
    public static CoreTask MissionTask() => Task("spend_mission", "",
        Setting("batch", "bool", true, ui: "group_switch", group: "batch"),
        Setting("batch_presets", "list", choices: new[] { "1", "2", "3", "4", "5", "6", "7" }, ui: "segmented", group: "batch", minItems: 1),
        Setting("batch_rotate", "bool", false, ui: "segmented", group: "batch"),
        Setting("batch_runs", "int", 0, 0, 3, group: "batch", zeroIs: "max"),
        Setting("batch_only_campaign", "bool", false, ui: "segmented", group: "batch"),
        Setting("sweep", "bool", true, ui: "group_switch", group: "sweep"),
        Setting("stage", "choice", "highest", choices: new[] { "highest", "01", "02", "03", "04", "05" }, group: "sweep"),
        Setting("sweep_runs", "int", 0, 0, 50, group: "sweep", zeroIs: "max"),
        Setting("sweep_only_campaign", "bool", false, ui: "segmented", group: "sweep")) with { GroupSequence = true };

    // The Korean strings of the mission task and the ones every task shares.
    public static Dictionary<string, string> MissionStrings() => new()
    {
        ["Setting.Max"] = "최대", ["Setting.Custom"] = "직접 입력", ["Setting.TimesFormat"] = "{0}회",
        ["Choice.highest"] = "최고 단계", ["Tasks.SummaryNone"] = "지금 설정으로는 아무것도 하지 않습니다.",
        ["SettingGroup.spend_mission.batch"] = "일괄 소탕", ["SettingGroup.spend_mission.sweep"] = "남은 AP 소탕",
        ["Setting.spend_mission.batch_presets"] = "프리셋",
        ["SettingHint.spend_mission.batch_presets"] = "게임 화면 왼쪽부터 센 번호",
        ["SettingWarn.spend_mission.batch_presets"] = "프리셋을 하나 이상 골라야 실행합니다",
        ["Setting.spend_mission.batch_rotate"] = "여러 개일 때",
        ["Setting.spend_mission.batch_rotate.off"] = "모두 실행", ["Setting.spend_mission.batch_rotate.on"] = "하루에 하나씩",
        ["Setting.spend_mission.batch_runs"] = "단계별 횟수",
        ["Setting.spend_mission.batch_only_campaign"] = "실행 조건",
        ["Setting.spend_mission.batch_only_campaign.off"] = "항상", ["Setting.spend_mission.batch_only_campaign.on"] = "캠페인 중에만",
        ["Setting.spend_mission.stage"] = "단계", ["Setting.spend_mission.sweep_runs"] = "횟수",
        ["Setting.spend_mission.sweep_only_campaign"] = "실행 조건",
        ["Setting.spend_mission.sweep_only_campaign.off"] = "항상", ["Setting.spend_mission.sweep_only_campaign.on"] = "캠페인 중에만",
        ["SettingBrief.spend_mission.batch_presets"] = "프리셋 {0}",
        ["SettingBrief.spend_mission.stage.highest"] = "최고 단계", ["SettingBrief.spend_mission.stage"] = "{0}단계",
    };

    // The data's order used by the run-order tests: `before` is pinned first, `info` last.
    public static IReadOnlyList<CoreTask> FiveTasks() => new[]
    {
        Task("before", "first"), Task("cafe"), Task("craft"), Task("shop"), Task("info", "last"),
    };
}
