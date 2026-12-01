using System.Globalization;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common;

namespace EventFlow.Infrastructure.Notifications;

/// <summary>
/// How facts read in emails. Times are written in the event's own time zone, with the zone named, so
/// nobody turns up at the wrong hour; emails are read anywhere, long after they were sent.
/// </summary>
public static class EmailText
{
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-GB");

    /// <summary>"Saturday 20 March 2027, 18:00 to 21:00 (Asia/Kathmandu, UTC+05:45)".</summary>
    public static string When(DateTimeOffset startUtc, DateTimeOffset endUtc, string timeZoneId)
    {
        var zone = EventTime.FindZone(timeZoneId) ?? TimeZoneInfo.Utc;
        var start = TimeZoneInfo.ConvertTime(startUtc, zone);
        var end = TimeZoneInfo.ConvertTime(endUtc, zone);
        var zoneLabel = ZoneLabel(timeZoneId, start.Offset);
        var startText = start.ToString("dddd d MMMM yyyy, HH:mm", English);
        var endText = end.Date == start.Date ? end.ToString("HH:mm", English) : end.ToString("dddd d MMMM yyyy, HH:mm", English);
        return $"{startText} to {endText} ({zoneLabel})";
    }

    /// <summary>"Saturday 20 March 2027, 17:45 (Asia/Kathmandu, UTC+05:45)".</summary>
    public static string At(DateTimeOffset utc, string timeZoneId)
    {
        var zone = EventTime.FindZone(timeZoneId) ?? TimeZoneInfo.Utc;
        var local = TimeZoneInfo.ConvertTime(utc, zone);
        return $"{local.ToString("dddd d MMMM yyyy, HH:mm", English)} ({ZoneLabel(timeZoneId, local.Offset)})";
    }

    private static string ZoneLabel(string timeZoneId, TimeSpan offset) =>
        $"{timeZoneId}, UTC{(offset < TimeSpan.Zero ? "-" : "+")}{offset.Duration():hh\\:mm}";

    /// <summary>Where to go: the venue, "Online (Zoom)", or both for a hybrid event.</summary>
    public static string Where(EventMode mode, EventVenue? venue, EventOnlineAccess? online)
    {
        var place = venue is null ? null : string.Join(", ", new[] { venue.VenueName, venue.AddressLine, venue.City }.Where(s => !string.IsNullOrWhiteSpace(s)));
        var remote = online is null ? "Online" : $"Online ({online.Platform})";
        return mode switch
        {
            EventMode.Online => remote,
            EventMode.Hybrid => place is null ? remote : $"{place}, or {remote.ToLowerInvariant()}",
            _ => place ?? "To be announced",
        };
    }

    /// <summary>"NPR 1,000.00", with the currency's own decimals.</summary>
    public static string Money(decimal amount, string currencyCode)
    {
        var decimals = Currencies.IsKnown(currencyCode) ? Currencies.DecimalsOf(currencyCode) : 2;
        return $"{currencyCode} {amount.ToString($"N{decimals}", CultureInfo.InvariantCulture)}";
    }

    /// <summary>"1 place" / "3 places".</summary>
    public static string Places(int count) => count == 1 ? "1 place" : $"{count} places";
}
