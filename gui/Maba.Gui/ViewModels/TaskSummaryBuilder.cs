// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
namespace Maba.Gui.ViewModels;

// One step of the summary line: a block's number (0: no badge), its title and one part per setting.
public sealed record SummaryStep(int Number, string Title, IReadOnlyList<string> Parts)
{
    // The parts as they follow the title: " · 프리셋 1, 3 · 최대".
    public string Detail => string.Concat(Parts.Select(p => " · " + p));
}

// The summary line of a task whose blocks run in sequence: what the settings as they stand will do,
// block by block. Built from the settings and the string table alone, so it needs no text per task.
public static class TaskSummaryBuilder
{
    // One step per block that is on and can do something: none of its lists is below its minimum.
    public static IReadOnlyList<SummaryStep> Build(string taskId, IReadOnlyList<SettingGroupViewModel> groups,
                                                   Func<string, string?> text)
    {
        var steps = new List<SummaryStep>();
        foreach (var group in groups)
        {
            if (!group.IsOn || group.Items.Any(i => i.BelowMinItems)) continue;
            var parts = group.Items.Select(i => Part(taskId, i, text)).Where(p => p.Length > 0).ToList();
            steps.Add(new SummaryStep(group.Number, group.Title, parts));
        }
        return steps;
    }

    // The first of these that exists: the text for this very value, the format around the value as the
    // control shows it, for a bool what stands for "on" (nothing while it is off), the shown value.
    private static string Part(string taskId, SettingItemViewModel item, Func<string, string?> text)
    {
        var key = $"SettingBrief.{taskId}.{item.Key}";
        if (item.ValueKey.Length > 0 && text(key + "." + item.ValueKey) is { } exact) return exact;
        var shown = item.DisplayValue;
        if (shown.Length > 0 && text(key) is { } format) return string.Format(format, shown);
        if (item.IsBool) return item.BoolValue ? item.OnText : "";
        return shown;
    }

    // "1 일괄 소탕 · 프리셋 1, 3 · 최대 → 2 남은 AP 소탕 · 최고 단계 · 최대"; `none` when there is no step.
    public static string Text(IReadOnlyList<SummaryStep> steps, string none) => steps.Count == 0
        ? none
        : string.Join(" → ", steps.Select(s => (s.Number > 0 ? $"{s.Number} {s.Title}" : s.Title) + s.Detail));
}
