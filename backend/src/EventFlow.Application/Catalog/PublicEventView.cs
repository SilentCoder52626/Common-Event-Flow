using EventFlow.Domain.Catalog;

namespace EventFlow.Application.Catalog;

/// <summary>
/// What anyone may see about a published event (FR-DIS-05/07). By construction it has no field
/// for the meeting join link or join instructions, the owner's account, internal notes or audit
/// data: those cannot leak through this type, whatever the event contains.
/// </summary>
public sealed record PublicEventView(
    Guid Id,
    string Slug,
    string Title,
    string? Summary,
    string? Description,
    CategoryRef Category,
    EventFormat Format,
    EventMode Mode,
    string TimeZoneId,
    EventInstant StartsAt,
    EventInstant EndsAt,
    EventInstant? BookingOpensAt,
    EventInstant? BookingClosesAt,
    int? Capacity,
    BookingModel BookingModel,
    VenueView? Venue,
    PublicOnlineAccessView? Online,
    EventFlow.Application.Media.MediaView? CoverImage,
    IReadOnlyList<EventFlow.Application.Media.MediaView> Gallery,
    PublicPolicyView? Policy);

/// <summary>Public side of online access: which platform, and that the link comes with a booking.</summary>
public sealed record PublicOnlineAccessView(MeetingPlatform Platform, bool JoinDetailsSharedAfterBooking);
