// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using Maba.Gui.Native;

namespace Maba.Gui.ViewModels;

// The run-order list in its three parts: the steps fixed first, the middle list in the player's
// order, the steps fixed last.
public sealed record RunOrderParts(IReadOnlyList<CoreTask> First, IReadOnlyList<CoreTask> Middle, IReadOnlyList<CoreTask> Last);

public static class RunOrder
{
    private static bool IsFirst(CoreTask task) => task.Pin == "first";

    private static bool IsLast(CoreTask task) => task.Pin == "last";

    // tasks: in the data's order. saved: the player's order of the middle list.
    // An id in `saved` that is fixed, unknown or listed twice is ignored.
    public static RunOrderParts Build(IReadOnlyList<CoreTask> tasks, IReadOnlyList<string> saved)
    {
        var free = tasks.Where(t => !IsFirst(t) && !IsLast(t)).ToList();
        var byId = free.ToDictionary(t => t.Id);
        var listed = new HashSet<string>();
        var middle = new List<CoreTask>();
        foreach (var id in saved)
        {
            if (byId.TryGetValue(id, out var task) && listed.Add(id)) middle.Add(task);
        }
        // A task the player's order does not list (added by an update) takes its place from the
        // data's order: before the first listed task that comes after it there. At the end, a task
        // that has to run early would run late.
        var place = free.Select((t, i) => (t.Id, i)).ToDictionary(x => x.Id, x => x.i);
        foreach (var task in free.Where(t => !listed.Contains(t.Id)))
        {
            var at = middle.FindIndex(o => place[o.Id] > place[task.Id]);
            if (at < 0) middle.Add(task); else middle.Insert(at, task);
        }
        return new RunOrderParts(tasks.Where(IsFirst).ToList(), middle, tasks.Where(IsLast).ToList());
    }

    // What a new profile starts with: the fixed steps are on, the player chooses the rest.
    public static IReadOnlyList<string> PinnedIds(IReadOnlyList<CoreTask> tasks) =>
        tasks.Where(t => IsFirst(t) || IsLast(t)).Select(t => t.Id).ToList();
}
