// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Maba.Gui.Services;

// The final result of one task in a run.
public sealed record RunTaskResult(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("message")] string Message);

// What the GUI keeps about one run (`docs/notes/gui-redesign.md`, 8.1). One account's numbers: it
// lives in the profile folder only.
public sealed class RunRecord
{
    [JsonPropertyName("start")]
    [JsonConverter(typeof(UtcSecondsConverter))]
    public DateTimeOffset Start { get; set; }

    [JsonPropertyName("end")]
    [JsonConverter(typeof(UtcSecondsConverter))]
    public DateTimeOffset End { get; set; }

    // The game day as yyyy-MM-dd (GameDay). Stored, so a changed reset time or time zone does not
    // move old runs.
    [JsonPropertyName("day")]
    public string Day { get; set; } = "";

    [JsonPropertyName("uid")]
    public long? Uid { get; set; }

    [JsonPropertyName("scheduled")]
    public bool Scheduled { get; set; }

    [JsonPropertyName("cancelled")]
    public bool Cancelled { get; set; }

    // The error that ended the whole run (the game did not start, the connection broke), else null.
    [JsonPropertyName("error")]
    public string? Error { get; set; }

    // credits, pyroxene, ap: only what was read. Null when the reading did not happen.
    [JsonPropertyName("before")]
    public Dictionary<string, long>? Before { get; set; }

    [JsonPropertyName("after")]
    public Dictionary<string, long>? After { get; set; }

    // Per task that spends AP: what it used, or null when it spent and could not tell how much.
    [JsonPropertyName("ap_used")]
    public Dictionary<string, long?> ApUsed { get; set; } = new();

    [JsonPropertyName("tasks")]
    public List<RunTaskResult> Tasks { get; set; } = new();
}

// Times are written in UTC to the second ("2026-12-18T19:05:12Z").
public sealed class UtcSecondsConverter : JsonConverter<DateTimeOffset>
{
    public override DateTimeOffset Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) =>
        DateTimeOffset.Parse(reader.GetString() ?? throw new JsonException("a time is missing"), CultureInfo.InvariantCulture,
                             DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);

    public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture));
}

// Figures read from a record.
public static class RunFigures
{
    // Total is null when no task reported a number. Partial: at least one task spent AP and could
    // not tell how much, so the total is too small.
    public readonly record struct ApUsed(long? Total, bool Partial);

    public static ApUsed ApUsedOf(RunRecord run)
    {
        long? total = null;
        var partial = false;
        foreach (var used in run.ApUsed.Values)
        {
            if (used is long value) total = (total ?? 0) + value;
            else partial = true;
        }
        return new ApUsed(total, partial);
    }

    // After minus before for "credits", "pyroxene" or "ap"; null when either reading is missing.
    public static long? Change(RunRecord run, string key) =>
        run.Before is { } before && run.After is { } after &&
        before.TryGetValue(key, out var first) && after.TryGetValue(key, out var last)
            ? last - first
            : null;
}
