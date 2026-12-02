using EventFlow.Application.Common;
using EventFlow.Domain.Catalog;

namespace EventFlow.Application.Catalog;

/// <summary>
/// Events from the organizer's side (FR-EVT-01, FR-ORG-04). Every method that takes an event id
/// checks <see cref="IEventAccessGuard"/> first (404 if missing, 403 FORBIDDEN_EVENT_ACCESS if not
/// allowed). Failures throw DomainException.
/// </summary>
public interface IOrganizerEventService
{
    /// <summary>Creates a draft owned by the organizer. The category must exist and be active.</summary>
    Task<OrganizerEventView> CreateDraftAsync(Guid organizerUserId, EventDraftDetails details, CancellationToken cancellationToken);

    /// <summary>One of the organizer's own events.</summary>
    Task<OrganizerEventView> GetAsync(Guid organizerUserId, Guid eventId, CancellationToken cancellationToken);

    /// <summary>The organizer's events, soonest first.</summary>
    Task<PagedResult<OrganizerEventSummary>> ListAsync(Guid organizerUserId, PageRequest page, CancellationToken cancellationToken);

    /// <summary>
    /// Replaces the event's details. <paramref name="version"/> must be the version the editor last
    /// read; if the event changed since, STALE_VERSION (409) is thrown instead of overwriting.
    /// </summary>
    Task<OrganizerEventView> UpdateDetailsAsync(
        Guid organizerUserId, Guid eventId, EventDraftDetails details, string? version, CancellationToken cancellationToken);

    /// <summary>Publishes or re-publishes; all blockers are reported together (EVENT_NOT_PUBLISHABLE).</summary>
    Task<OrganizerEventView> PublishAsync(Guid organizerUserId, Guid eventId, CancellationToken cancellationToken);

    /// <summary>Hides a published event from the public.</summary>
    Task<OrganizerEventView> UnpublishAsync(Guid organizerUserId, Guid eventId, CancellationToken cancellationToken);

    /// <summary>Cancels for good, with a reason attendees will see.</summary>
    Task<OrganizerEventView> CancelAsync(Guid organizerUserId, Guid eventId, string? reason, CancellationToken cancellationToken);

    /// <summary>Marks an event that has ended as completed.</summary>
    Task<OrganizerEventView> CompleteAsync(Guid organizerUserId, Guid eventId, CancellationToken cancellationToken);

    /// <summary>Replaces the event's mode, venue and online access together.</summary>
    Task<OrganizerEventView> SetLocationAsync(
        Guid organizerUserId, Guid eventId, EventMode? mode, VenueDetails? venue, OnlineAccessDetails? online,
        CancellationToken cancellationToken);
}

/// <summary>A point in time in UTC and in the event's own zone (with offset, e.g. +05:45).</summary>
public sealed record EventInstant(DateTimeOffset Utc, DateTimeOffset Local);

public sealed record CategoryRef(Guid Id, string Name, string Slug);

public sealed record OrganizerEventView(
    Guid Id,
    string Slug,
    string Title,
    string? Summary,
    string? Description,
    CategoryRef Category,
    EventFormat Format,
    EventMode Mode,
    EventStatus Status,
    string TimeZoneId,
    EventInstant StartsAt,
    EventInstant EndsAt,
    EventInstant? BookingOpensAt,
    EventInstant? BookingClosesAt,
    int? Capacity,
    BookingModel BookingModel,
    SlotCapacityPolicy SlotCapacityPolicy,
    VenueView? Venue,
    OrganizerOnlineAccessView? Online,
    EventFlow.Application.Media.MediaView? CoverImage,
    IReadOnlyList<EventFlow.Application.Media.MediaView> Gallery,
    EventPolicyView? Policy,
    IReadOnlyList<string> MissingForPublish,
    IReadOnlyList<EventStatus> NextStatuses,
    DateTimeOffset? PublishedAtUtc,
    DateTimeOffset? CancelledAtUtc,
    string? CancellationReason,
    EventModeration Moderation,
    string? ModerationReason,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc,
    string Version);

public sealed record VenueView(
    string VenueName, string AddressLine, string City, string? Region, string CountryCode,
    decimal? Latitude, decimal? Longitude, string? Instructions);

/// <summary>Organizer-only: includes the private join link and instructions.</summary>
public sealed record OrganizerOnlineAccessView(MeetingPlatform Platform, string? JoinUrl, string? JoinInstructions);

public sealed record OrganizerEventSummary(
    Guid Id,
    string Slug,
    string Title,
    EventStatus Status,
    EventMode Mode,
    string CategoryName,
    string TimeZoneId,
    EventInstant StartsAt);
