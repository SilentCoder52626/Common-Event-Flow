using EventFlow.Application.Media;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common;

namespace EventFlow.Application.Catalog;

/// <summary>
/// The only places an <see cref="Event"/> becomes a response. Keeping both mappings side by side
/// makes it obvious which fields are organizer-only.
/// </summary>
public static class EventMappings
{
    public static OrganizerEventView ToOrganizerView(
        Event e, EventCategory category, IReadOnlyCollection<EventMedia>? media = null, EventPolicy? policy = null,
        IReadOnlyList<string>? missingForPublish = null) => new(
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
        Cover(media),
        Gallery(media),
        policy is null ? null : ToPolicyView(policy),
        missingForPublish ?? e.MissingForPublish(),
        EventStatusRules.NextStatuses(e.Status),
        e.PublishedAtUtc,
        e.CancelledAtUtc,
        e.CancellationReason,
        e.Moderation,
        e.ModerationReason,
        e.CreatedAtUtc,
        e.UpdatedAtUtc,
        e.ConcurrencyStamp.ToString("N"));

    /// <summary>Public view: never includes the join link, join instructions or owner details.</summary>
    public static PublicEventView ToPublicView(
        Event e, EventCategory category, IReadOnlyCollection<EventMedia>? media = null, EventPolicy? policy = null,
        PublicOrganizerRef? organizer = null) => new(
        e.Id,
        e.Slug,
        e.Title,
        e.Status,
        e.Status == EventStatus.Cancelled ? e.CancellationReason : null,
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
        e.Online is { } o ? new PublicOnlineAccessView(o.Platform, JoinDetailsSharedAfterBooking: true) : null,
        Cover(media),
        Gallery(media),
        policy is null
            ? null
            : new PublicPolicyView(policy.AttendeeCancellationAllowed, policy.CancellationDeadlineHours, policy.RefundPercent, policy.Terms, policy.Describe()),
        organizer);

    public static EventPolicyView ToPolicyView(EventPolicy p) => new(
        p.Id, p.Version, p.AttendeeCancellationAllowed, p.CancellationDeadlineHours, p.RefundPercent,
        p.OrganizerMayCancelBookings, p.ReleaseInventoryOnCancellation, p.Terms, p.Describe(), p.CreatedAtUtc);

    public static EventInstant Instant(DateTimeOffset utc, string timeZoneId)
    {
        var zone = EventTime.FindZone(timeZoneId) ?? TimeZoneInfo.Utc;
        return new EventInstant(utc.ToUniversalTime(), EventTime.ToLocal(utc, zone));
    }

    private static EventInstant? OptionalInstant(DateTimeOffset? utc, string timeZoneId) =>
        utc is { } value ? Instant(value, timeZoneId) : null;

    private static MediaView? Cover(IReadOnlyCollection<EventMedia>? media) =>
        media?.Where(m => m.Kind == EventMediaKind.Cover).Select(ToMediaView).FirstOrDefault();

    private static List<MediaView> Gallery(IReadOnlyCollection<EventMedia>? media) =>
        media?.Where(m => m.Kind == EventMediaKind.Gallery).OrderBy(m => m.SortOrder).Select(ToMediaView).ToList() ?? [];

    private static MediaView ToMediaView(EventMedia m) => new(m.Id, MediaUrls.For(m.StorageKey), m.Width, m.Height, m.ContentType);

    private static CategoryRef ToRef(EventCategory c) => new(c.Id, c.Name, c.Slug);

    private static VenueView? ToVenueView(EventVenue? v) => v is null
        ? null
        : new VenueView(v.VenueName, v.AddressLine, v.City, v.Region, v.CountryCode, v.Latitude, v.Longitude, v.Instructions);
}
