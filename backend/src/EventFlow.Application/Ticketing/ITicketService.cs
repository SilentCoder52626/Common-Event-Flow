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
}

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
