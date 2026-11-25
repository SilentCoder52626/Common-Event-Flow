namespace EventFlow.Domain.Common;

/// <summary>
/// Converts the wall-clock times organizers type ("18:00 in Kathmandu") to UTC and back
/// (PRD rule 18: unambiguous, time-zone-aware values). Times are stored in UTC together with the
/// event's IANA time zone, so local display is always exact.
/// </summary>
public static class EventTime
{
    /// <summary>Finds an IANA (or Windows) time zone, e.g. "Asia/Kathmandu"; null when unknown.</summary>
    public static TimeZoneInfo? FindZone(string? timeZoneId)
    {
        if (string.IsNullOrWhiteSpace(timeZoneId) || timeZoneId.Length > 64)
        {
            return null;
        }
        return TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId.Trim(), out var zone) ? zone : null;
    }

    /// <summary>
    /// Converts a local wall-clock time to UTC, or returns an error message. Rejects values that
    /// carry their own offset (ambiguous here), times skipped by a daylight-saving jump, and times
    /// that occur twice when clocks go back.
    /// </summary>
    public static (DateTimeOffset? Utc, string? Error) ToUtc(DateTime local, TimeZoneInfo zone)
    {
        if (local.Kind != DateTimeKind.Unspecified)
        {
            return (null, "Send the local time without an offset or 'Z', e.g. 2026-12-20T18:00.");
        }

        if (zone.IsInvalidTime(local))
        {
            return (null, "This time does not exist on that day (clocks move forward). Choose another time.");
        }

        if (zone.IsAmbiguousTime(local))
        {
            return (null, "This time happens twice on that day (clocks move back). Choose another time.");
        }

        var utc = TimeZoneInfo.ConvertTimeToUtc(local, zone);
        return (new DateTimeOffset(utc, TimeSpan.Zero), null);
    }

    /// <summary>The instant expressed in the event's zone, with that zone's offset (e.g. +05:45).</summary>
    public static DateTimeOffset ToLocal(DateTimeOffset utc, TimeZoneInfo zone) => TimeZoneInfo.ConvertTime(utc, zone);
}
