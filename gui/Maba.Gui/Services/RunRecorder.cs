// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Maba.Gui.Services;

// Builds the record of one run from its task events. Which tasks read the resources (the ones
// fixed first and last) and which spend AP comes from the task list, never from a task's name.
public sealed class RunRecorder
{
    private static readonly string[] Resources = ["credits", "pyroxene", "ap"];
    private static readonly HashSet<string> FinalStatuses = ["succeeded", "failed", "skipped", "cancelled"];

    private readonly RunRecord _record;
    private readonly HashSet<string> _firstPinned;
    private readonly HashSet<string> _lastPinned;
    private readonly HashSet<string> _apTasks;
    private long? _uidBefore;
    private long? _uidAfter;

    public RunRecorder(DateTimeOffset start, bool scheduled, DateOnly day, IReadOnlyCollection<string> firstPinned,
                       IReadOnlyCollection<string> lastPinned, IReadOnlyCollection<string> apTasks)
    {
        _record = new RunRecord { Start = start, Scheduled = scheduled, Day = day.ToString("yyyy-MM-dd") };
        _firstPinned = [.. firstPinned];
        _lastPinned = [.. lastPinned];
        _apTasks = [.. apTasks];
    }

    // One task event. A task can report more than once (a second try): its newest result counts
    // and it keeps the place of its first one.
    public void OnTask(string id, string status, string message, JsonObject? values)
    {
        if (!FinalStatuses.Contains(status)) return;
        var result = new RunTaskResult(id, status, message);
        var at = _record.Tasks.FindIndex(t => t.Id == id);
        if (at >= 0) _record.Tasks[at] = result;
        else _record.Tasks.Add(result);

        // A reading counts when it carries the UID; a repeated one replaces the earlier numbers.
        if (Number(values, "uid") is long uid)
        {
            if (_firstPinned.Contains(id))
            {
                _uidBefore = uid;
                _record.Before = Read(values!);
            }
            if (_lastPinned.Contains(id))
            {
                _uidAfter = uid;
                _record.After = Read(values!);
            }
        }

        if (_apTasks.Contains(id))
        {
            _record.ApUsed.Remove(id);
            if (values is not null && values.ContainsKey("ap_used")) _record.ApUsed[id] = Number(values, "ap_used");
        }
    }

    public RunRecord Finish(DateTimeOffset end, bool cancelled, string error)
    {
        _record.End = end;
        _record.Cancelled = cancelled;
        // A stop while the game is still starting comes with an error text of its own ("stopped"):
        // the player stopped the run, so it is a stopped run and not a run error.
        _record.Error = cancelled || string.IsNullOrEmpty(error) ? null : error;
        _record.Uid = _uidAfter ?? _uidBefore;
        // Two accounts in one run: the first reading says nothing about the second account.
        if (_uidBefore is long first && _uidAfter is long last && first != last) _record.Before = null;
        return _record;
    }

    private static Dictionary<string, long> Read(JsonObject values)
    {
        var read = new Dictionary<string, long>();
        foreach (var key in Resources)
            if (Number(values, key) is long value) read[key] = value;
        return read;
    }

    private static long? Number(JsonObject? values, string key) =>
        values is not null && values.TryGetPropertyValue(key, out var node) && node is JsonValue value &&
        value.GetValueKind() == JsonValueKind.Number && value.TryGetValue(out long number)
            ? number
            : null;
}
