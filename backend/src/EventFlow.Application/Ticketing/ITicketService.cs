using EventFlow.Application.Catalog;
using EventFlow.Application.Common;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Ticketing;

namespace EventFlow.Application.Ticketing;

/// <summary>Tickets as their booker sees them (FR-CHK-01..04).</summary>
public interface ITicketService
{
    /// <summary>
    /// The tickets of one of the user's bookings, in attendee order: one per attendee once the booking
    /// is confirmed (issued now if they are somehow missing), none before. NOT_FOUND for anyone else's.
    /// </summary>
    Task<IReadOnlyList<TicketView>> ListForBookingAsync(Guid userId, Guid bookingId, CancellationToken cancellationToken);

    /// <summary>
    /// One of the user's tickets by its public code (typed loosely: "tk 7k3m9 qx2ab" works), with its
    /// event and, while it is valid, its QR code. NOT_FOUND for anyone else's, so codes cannot be probed.
    /// </summary>
    Task<TicketDetailView> GetMineAsync(Guid userId, string code, CancellationToken cancellationToken);

    /// <summary>
    /// All the user's tickets across bookings: valid tickets for events not yet over first, soonest
    /// first; then the rest (past or cancelled), most recent first.
    /// </summary>
    Task<PagedResult<MyTicketView>> ListMineAsync(Guid userId, PageRequest page, CancellationToken cancellationToken);
}

/// <summary>A row of "My tickets".</summary>
public sealed record MyTicketView(
    TicketView Ticket,
    Guid BookingId,
    string EventTitle,
    string EventSlug,
    string TimeZoneId,
    EventInstant StartsAt,
    EventInstant EndsAt,
    string? VenueName,
    string? City,
    bool Upcoming);

/// <summary>A ticket to show at the door. QrCodePng is null once the ticket is void.</summary>
public sealed record TicketDetailView(
    TicketView Ticket,
    Guid BookingId,
    string BookingNumber,
    TicketEventView Event,
    byte[]? QrCodePng);

public sealed record TicketEventView(
    Guid Id,
    string Slug,
    string Title,
    EventStatus Status,
    string TimeZoneId,
    EventInstant StartsAt,
    EventInstant EndsAt,
    EventMode Mode,
    string? VenueName,
    string? AddressLine,
    string? City);

/// <summary>One attendee's ticket. The QR token is not part of it (Phase 7.2 shows it on its own).</summary>
public sealed record TicketView(
    Guid Id,
    string Code,
    Guid AttendeeId,
    string AttendeeName,
    string Admission,
    IssuedTicketStatus Status,
    DateTimeOffset IssuedAtUtc,
    DateTimeOffset? VoidedAtUtc);
