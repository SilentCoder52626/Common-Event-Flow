using EventFlow.Domain.Bookings;
using EventFlow.Domain.Ticketing;
using EventFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EventFlow.Infrastructure.Ticketing;

/// <summary>
/// Adds tickets to (or voids them in) the caller's unit of work, so they are saved together with the
/// booking change that caused them, or not at all. One ticket per attendee, enforced by a unique index.
/// </summary>
public sealed class TicketIssuer
{
    private readonly AppDbContext _db;
    private readonly TicketTokens _tokens;

    public TicketIssuer(AppDbContext db, TicketTokens tokens)
    {
        _db = db;
        _tokens = tokens;
    }

    /// <summary>A booking confirmed as it is created (free): its attendees are new, so none has a ticket.</summary>
    public IReadOnlyList<IssuedTicket> IssueNew(Booking booking, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(booking);
        var tickets = IssuedTicket.IssueFor(booking, booking.Attendees, booking.Items, new HashSet<Guid>(), id => _tokens.HashFor(id, 1), now);
        _db.IssuedTickets.AddRange(tickets);
        return tickets;
    }

    /// <summary>A booking that has just been confirmed (paid): tickets for its attendees that have none yet.</summary>
    public async Task<IReadOnlyList<IssuedTicket>> IssueAsync(Booking booking, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(booking);
        var attendees = await _db.Attendees.AsNoTracking().Where(a => a.BookingId == booking.Id).ToListAsync(cancellationToken);
        var items = await _db.BookingItems.AsNoTracking().Where(i => i.BookingId == booking.Id).ToListAsync(cancellationToken);
        var ticketed = (await _db.IssuedTickets.AsNoTracking().Where(t => t.BookingId == booking.Id).Select(t => t.AttendeeId)
            .ToListAsync(cancellationToken)).ToHashSet();

        var tickets = IssuedTicket.IssueFor(booking, attendees, items, ticketed, id => _tokens.HashFor(id, 1), now);
        _db.IssuedTickets.AddRange(tickets);
        return tickets;
    }

    /// <summary>The booking's tickets stop admitting anyone (its cancellation). Returns how many changed.</summary>
    public async Task<int> VoidAsync(Guid bookingId, string reason, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var tickets = await _db.IssuedTickets.Where(t => t.BookingId == bookingId && t.Status == IssuedTicketStatus.Valid)
            .ToListAsync(cancellationToken);
        return tickets.Count(t => t.Void(reason, now));
    }
}
