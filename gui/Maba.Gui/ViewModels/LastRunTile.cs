// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using System.Globalization;
using Maba.Gui.Services;

namespace Maba.Gui.ViewModels;

// The texts of the tile "마지막 실행": the newest run record in a few figures. A value that was not
// read is a dash, never a zero.
public sealed record LastRunTile(string When, string Credits, string Pyroxene, string ApUsed, string ApNote, string Done, string Skipped, string Failed)
{
    // null without a record. `text` is the string lookup, `local` the zone for the date.
    public static LastRunTile? From(RunRecord? run, Func<string, string?> text, TimeZoneInfo local)
    {
        if (run is null) return null;
        string Format(string key, object value) => string.Format(CultureInfo.InvariantCulture, text(key) ?? key, value);
        int Count(string status) => run.Tasks.Count(t => t.Status == status);

        var when = Format("Tile.When", TimeZoneInfo.ConvertTime(run.Start, local));
        if (run.Error is not null) when = Format("Tile.WhenError", when);
        else if (run.Cancelled) when = Format("Tile.WhenStopped", when);
        var failed = Count("failed");
        return new LastRunTile(
            when,
            Format("Tile.Credits", Change(run, "credits", text)),
            Format("Tile.Pyroxene", Change(run, "pyroxene", text)),
            Format("Tile.ApUsed", ApNumber(run, text)),
            RunFigures.ApUsedOf(run) is { Total: not null, Partial: true } ? text("Tile.ApUsed.Note") ?? "" : "",
            Format("Tile.Done", Count("succeeded")),
            Format("Tile.Skipped", Count("skipped")),
            failed > 0 ? Format("Tile.Failed", failed) : "");
    }

    // What a run changed, with its sign and digit grouping ("+600,000", "-90", "0"), or the dash.
    public static string Change(RunRecord run, string key, Func<string, string?> text) =>
        RunFigures.Change(run, key) is long change
            ? change.ToString("+#,0;-#,0;0", CultureInfo.InvariantCulture)
            : text("Tile.Unread") ?? "–";

    // The AP the run used as a bare number ("370"), or the dash when no task reported one.
    public static string ApNumber(RunRecord run, Func<string, string?> text) =>
        RunFigures.ApUsedOf(run).Total is long total
            ? total.ToString("#,0", CultureInfo.InvariantCulture)
            : text("Tile.Unread") ?? "–";
}
