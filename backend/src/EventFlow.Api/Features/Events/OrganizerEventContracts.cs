using EventFlow.Application.Catalog;
using EventFlow.Application.Common;
using EventFlow.Application.Media;
using EventFlow.Domain.Catalog;

namespace EventFlow.Api.Features.Events;

/// <summary>
/// New draft. Dates are the organizer's wall-clock times in <see cref="TimeZoneId"/>, without an
/// offset (e.g. "2026-12-20T18:00"); the server converts them to UTC.
/// </summary>
public sealed class CreateEventRequest
{
    public string? Title { get; set; }
    public string? Summary { get; set; }
    public string? Description { get; set; }
    public Guid? CategoryId { get; set; }
    public EventFormat? Format { get; set; }
    public EventMode? Mode { get; set; }

    /// <summary>IANA time zone, e.g. "Asia/Kathmandu".</summary>
    public string? TimeZoneId { get; set; }

    public DateTime? StartsAtLocal { get; set; }
    public DateTime? EndsAtLocal { get; set; }

    /// <summary>Optional; when empty, booking opens as soon as the event is published.</summary>
    public DateTime? BookingOpensAtLocal { get; set; }

    /// <summary>Optional; when empty, booking closes when the event starts.</summary>
    public DateTime? BookingClosesAtLocal { get; set; }

    /// <summary>Optional overall attendee limit; ticket and slot limits apply in addition.</summary>
    public int? Capacity { get; set; }

    public BookingModel? BookingModel { get; set; }

    /// <summary>Optional; defaults to SharedEventCapacity.</summary>
    public SlotCapacityPolicy? SlotCapacityPolicy { get; set; }

    /// <summary>Physical or hybrid events. Can also be added later.</summary>
    public VenueRequest? Venue { get; set; }

    /// <summary>Online or hybrid events. The join link is private. Can also be added later.</summary>
    public OnlineAccessRequest? Online { get; set; }

    public EventDraftDetails ToDetails() => new(
        Title, Summary, Description, CategoryId, Format, Mode, TimeZoneId, StartsAtLocal, EndsAtLocal,
        BookingOpensAtLocal, BookingClosesAtLocal, Capacity, BookingModel, SlotCapacityPolicy,
        Venue?.ToDetails(), Online?.ToDetails());
}

public sealed class VenueRequest
{
    public string? VenueName { get; set; }
    public string? AddressLine { get; set; }
    public string? City { get; set; }
    public string? Region { get; set; }

    /// <summary>ISO 3166-1 alpha-2, e.g. "NP".</summary>
    public string? CountryCode { get; set; }

    public decimal? Latitude { get; set; }
    public decimal? Longitude { get; set; }

    /// <summary>Public directions for attendees.</summary>
    public string? Instructions { get; set; }

    public VenueDetails ToDetails() => new(VenueName, AddressLine, City, Region, CountryCode, Latitude, Longitude, Instructions);
}

public sealed class OnlineAccessRequest
{
    public MeetingPlatform? Platform { get; set; }

    /// <summary>Private https join link; shown only to the organizer (and, later, booked attendees).</summary>
    public string? JoinUrl { get; set; }

    /// <summary>Private, e.g. passcode or dial-in details.</summary>
    public string? JoinInstructions { get; set; }

    public OnlineAccessDetails ToDetails() => new(Platform, JoinUrl, JoinInstructions);
}

/// <summary>Replaces mode, venue and online access together.</summary>
public sealed class SetEventLocationRequest
{
    public Guid EventId { get; set; }
    public EventMode? Mode { get; set; }
    public VenueRequest? Venue { get; set; }
    public OnlineAccessRequest? Online { get; set; }
}

public sealed record VenueResponse(
    string VenueName, string AddressLine, string City, string? Region, string CountryCode,
    decimal? Latitude, decimal? Longitude, string? Instructions)
{
    public static VenueResponse? From(VenueView? v) => v is null
        ? null
        : new(v.VenueName, v.AddressLine, v.City, v.Region, v.CountryCode, v.Latitude, v.Longitude, v.Instructions);
}

/// <summary>Organizer view of online access, including the private join details.</summary>
public sealed record OrganizerOnlineAccessResponse(MeetingPlatform Platform, string? JoinUrl, string? JoinInstructions);

public sealed record EventInstantResponse(DateTimeOffset Utc, DateTimeOffset Local)
{
    public static EventInstantResponse From(EventInstant i) => new(i.Utc, i.Local);

    public static EventInstantResponse? FromOptional(EventInstant? i) => i is null ? null : From(i);
}

public sealed record CategoryRefResponse(Guid Id, string Name, string Slug);

public sealed record OrganizerEventResponse(
    Guid Id,
    string Slug,
    string Title,
    string? Summary,
    string? Description,
    CategoryRefResponse Category,
    EventFormat Format,
    EventMode Mode,
    EventStatus Status,
    string TimeZoneId,
    EventInstantResponse StartsAt,
    EventInstantResponse EndsAt,
    EventInstantResponse? BookingOpensAt,
    EventInstantResponse? BookingClosesAt,
    int? Capacity,
    BookingModel BookingModel,
    SlotCapacityPolicy SlotCapacityPolicy,
    VenueResponse? Venue,
    OrganizerOnlineAccessResponse? Online,
    MediaResponse? CoverImage,
    IReadOnlyList<MediaResponse> Gallery,
    EventPolicyResponse? Policy,
    IReadOnlyList<string> MissingForPublish,
    IReadOnlyList<EventStatus> NextStatuses,
    DateTimeOffset? PublishedAtUtc,
    DateTimeOffset? CancelledAtUtc,
    string? CancellationReason,
    EventModeration Moderation,
    string? ModerationReason,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc,
    string Version)
{
    public static OrganizerEventResponse From(OrganizerEventView v) => new(
        v.Id, v.Slug, v.Title, v.Summary, v.Description,
        new CategoryRefResponse(v.Category.Id, v.Category.Name, v.Category.Slug),
        v.Format, v.Mode, v.Status, v.TimeZoneId,
        EventInstantResponse.From(v.StartsAt), EventInstantResponse.From(v.EndsAt),
        EventInstantResponse.FromOptional(v.BookingOpensAt), EventInstantResponse.FromOptional(v.BookingClosesAt),
        v.Capacity, v.BookingModel, v.SlotCapacityPolicy,
        VenueResponse.From(v.Venue),
        v.Online is { } o ? new OrganizerOnlineAccessResponse(o.Platform, o.JoinUrl, o.JoinInstructions) : null,
        MediaResponse.FromOptional(v.CoverImage),
        v.Gallery.Select(MediaResponse.From).ToList(),
        EventPolicyResponse.FromOptional(v.Policy),
        v.MissingForPublish, v.NextStatuses, v.PublishedAtUtc, v.CancelledAtUtc, v.CancellationReason, v.Moderation, v.ModerationReason,
        v.CreatedAtUtc, v.UpdatedAtUtc, v.Version);
}

public sealed record OrganizerEventSummaryResponse(
    Guid Id,
    string Slug,
    string Title,
    EventStatus Status,
    EventMode Mode,
    string CategoryName,
    string TimeZoneId,
    EventInstantResponse StartsAt);

/// <summary>Standard page envelope for list endpoints.</summary>
public sealed record PageResponse<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount, int TotalPages, bool HasNextPage);

public static class PageResponse
{
    public static PageResponse<T> From<TSource, T>(PagedResult<TSource> page, Func<TSource, T> map) =>
        new(page.Items.Select(map).ToList(), page.Page, page.PageSize, page.TotalCount, page.TotalPages, page.HasNextPage);
}

public sealed class CancelEventRequest
{
    public Guid EventId { get; set; }

    /// <summary>Shown to attendees, 10-500 characters.</summary>
    public string? Reason { get; set; }
}

/// <summary>
/// Full replacement of an event's details (not its location, which has its own endpoint).
/// <see cref="Version"/> must be the "version" from the last read of the event.
/// </summary>
public sealed class UpdateEventRequest
{
    public Guid EventId { get; set; }

    /// <summary>The event's "version" when you loaded it; protects against overwriting someone else's change.</summary>
    public string? Version { get; set; }

    public string? Title { get; set; }
    public string? Summary { get; set; }
    public string? Description { get; set; }
    public Guid? CategoryId { get; set; }
    public EventFormat? Format { get; set; }
    public string? TimeZoneId { get; set; }
    public DateTime? StartsAtLocal { get; set; }
    public DateTime? EndsAtLocal { get; set; }
    public DateTime? BookingOpensAtLocal { get; set; }
    public DateTime? BookingClosesAtLocal { get; set; }
    public int? Capacity { get; set; }
    public BookingModel? BookingModel { get; set; }
    public SlotCapacityPolicy? SlotCapacityPolicy { get; set; }

    public EventDraftDetails ToDetails() => new(
        Title, Summary, Description, CategoryId, Format, Mode: null, TimeZoneId, StartsAtLocal, EndsAtLocal,
        BookingOpensAtLocal, BookingClosesAtLocal, Capacity, BookingModel, SlotCapacityPolicy);
}

public sealed record MediaResponse(Guid Id, string Url, int Width, int Height, string ContentType)
{
    public static MediaResponse From(MediaView m) => new(m.Id, m.Url, m.Width, m.Height, m.ContentType);

    public static MediaResponse? FromOptional(MediaView? m) => m is null ? null : From(m);
}

public sealed record EventPolicyResponse(
    Guid Id,
    int Version,
    bool AttendeeCancellationAllowed,
    int? CancellationDeadlineHours,
    int RefundPercent,
    bool OrganizerMayCancelBookings,
    bool ReleaseInventoryOnCancellation,
    string? Terms,
    string Summary,
    DateTimeOffset CreatedAtUtc)
{
    public static EventPolicyResponse From(EventPolicyView p) => new(
        p.Id, p.Version, p.AttendeeCancellationAllowed, p.CancellationDeadlineHours, p.RefundPercent,
        p.OrganizerMayCancelBookings, p.ReleaseInventoryOnCancellation, p.Terms, p.Summary, p.CreatedAtUtc);

    public static EventPolicyResponse? FromOptional(EventPolicyView? p) => p is null ? null : From(p);
}

/// <summary>New policy settings. <see cref="Version"/> is the policy version you are replacing.</summary>
public sealed class UpdatePolicyRequest
{
    public Guid EventId { get; set; }

    /// <summary>The current policy "version" (an integer) from your last read.</summary>
    public int? Version { get; set; }

    public bool AttendeeCancellationAllowed { get; set; }

    /// <summary>Attendees may cancel until this many hours before the start (when cancellation is allowed).</summary>
    public int? CancellationDeadlineHours { get; set; }

    /// <summary>0-100: share refunded when an attendee cancels in time.</summary>
    public int RefundPercent { get; set; }

    public bool OrganizerMayCancelBookings { get; set; } = true;

    public bool ReleaseInventoryOnCancellation { get; set; } = true;

    public string? Terms { get; set; }

    public EventFlow.Domain.Catalog.PolicyDetails ToDetails() => new(
        AttendeeCancellationAllowed, CancellationDeadlineHours, RefundPercent,
        OrganizerMayCancelBookings, ReleaseInventoryOnCancellation, Terms);
}
