using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common;

namespace EventFlow.Application.Catalog;

/// <summary>
/// The only places an <see cref="Event"/> becomes a response. Keeping both mappings side by side
/// makes it obvious which fields are organizer-only.
/// </summary>
public static class EventMappings
{
    public static OrganizerEventView ToOrganizerView(Event e, EventCategory category) => new(
        e.Id,
        e.Slug,
        e.Title,
        e.Summary,
        e.Description,
        ToRef(category),
        e.Format,
        e.Mode,
        e.Status,
        e.TimeZoneId,
        Instant(e.StartsAtUtc, e.TimeZoneId),
        Instant(e.EndsAtUtc, e.TimeZoneId),
        OptionalInstant(e.BookingOpensAtUtc, e.TimeZoneId),
        OptionalInstant(e.BookingClosesAtUtc, e.TimeZoneId),
        e.Capacity,
        e.BookingModel,
        e.SlotCapacityPolicy,
        ToVenueView(e.Venue),
        e.Online is { } o ? new OrganizerOnlineAccessView(o.Platform, o.JoinUrl, o.JoinInstructions) : null,
        e.MissingForPublish(),
        EventStatusRules.NextStatuses(e.Status),
        e.PublishedAtUtc,
        e.CancelledAtUtc,
        e.CancellationReason,
        e.CreatedAtUtc,
        e.UpdatedAtUtc,
        Convert.ToBase64String(e.RowVersion));

    /// <summary>Public view: never includes the join link, join instructions or owner details.</summary>
    public static PublicEventView ToPublicView(Event e, EventCategory category) => new(
        e.Id,
        e.Slug,
        e.Title,
        e.Summary,
        e.Description,
        ToRef(category),
        e.Format,
        e.Mode,
        e.TimeZoneId,
        Instant(e.StartsAtUtc, e.TimeZoneId),
        Instant(e.EndsAtUtc, e.TimeZoneId),
        OptionalInstant(e.BookingOpensAtUtc, e.TimeZoneId),
        OptionalInstant(e.BookingClosesAtUtc, e.TimeZoneId),
        e.Capacity,
        e.BookingModel,
        ToVenueView(e.Venue),
        e.Online is { } o ? new PublicOnlineAccessView(o.Platform, JoinDetailsSharedAfterBooking: true) : null);

    public static EventInstant Instant(DateTimeOffset utc, string timeZoneId)
    {
        var zone = EventTime.FindZone(timeZoneId) ?? TimeZoneInfo.Utc;
        return new EventInstant(utc.ToUniversalTime(), EventTime.ToLocal(utc, zone));
    }

    private static EventInstant? OptionalInstant(DateTimeOffset? utc, string timeZoneId) =>
        utc is { } value ? Instant(value, timeZoneId) : null;

    private static CategoryRef ToRef(EventCategory c) => new(c.Id, c.Name, c.Slug);

    private static VenueView? ToVenueView(EventVenue? v) => v is null
        ? null
        : new VenueView(v.VenueName, v.AddressLine, v.City, v.Region, v.CountryCode, v.Latitude, v.Longitude, v.Instructions);
}
