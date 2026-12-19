// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
namespace Maba.Gui.Services;

// The game day a moment belongs to: a day starts at the server reset, not at midnight.
public static class GameDay
{
    // The local date at the moment of the last reset at or before `start`. With the reset at 19:00
    // UTC a run at 04:05 Korean time belongs to that date, one at 03:59 to the date before.
    public static DateOnly Of(DateTimeOffset start, int resetHourUtc, int resetMinuteUtc, TimeZoneInfo local)
    {
        var utc = start.UtcDateTime;
        var reset = utc.Date.AddHours(resetHourUtc).AddMinutes(resetMinuteUtc);
        if (reset > utc) reset = reset.AddDays(-1);
        var there = TimeZoneInfo.ConvertTime(new DateTimeOffset(reset, TimeSpan.Zero), local);
        return DateOnly.FromDateTime(there.DateTime);
    }

    // The next reset after `now`, in the zone's time of that day: where clocks change for the summer
    // it falls on another hour then. Numbers that are no time of day count as the nearest that is.
    public static DateTimeOffset NextReset(DateTimeOffset now, int resetHourUtc, int resetMinuteUtc, TimeZoneInfo local)
    {
        var utc = now.UtcDateTime;
        var reset = utc.Date.AddHours(Math.Clamp(resetHourUtc, 0, 23)).AddMinutes(Math.Clamp(resetMinuteUtc, 0, 59));
        if (reset <= utc) reset = reset.AddDays(1);
        return TimeZoneInfo.ConvertTime(new DateTimeOffset(reset, TimeSpan.Zero), local);
    }
}
