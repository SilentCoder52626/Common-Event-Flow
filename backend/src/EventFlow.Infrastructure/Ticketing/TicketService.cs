using EventFlow.Application.Catalog;
using EventFlow.Application.Common;
using EventFlow.Application.Ticketing;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Ticketing;
using EventFlow.Infrastructure.Inventory;
using EventFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace EventFlow.Infrastructure.Ticketing;

public sealed class TicketService : ITicketService
{
    private readonly AppDbContext _db;
    private readonly TicketIssuer _issuer;
    private readonly TicketTokens _tokens;
    private readonly IInventoryCounterStore _transactions;
    private readonly TimeProvider _clock;
    private readonly ILogger<TicketService> _logger;

    public TicketService(
        AppDbContext db, TicketIssuer issuer, TicketTokens tokens, IInventoryCounterStore transactions, TimeProvider clock,
        ILogger<TicketService> logger)
    {
        _tokens = tokens;
        _transactions = transactions;
        _db = db;
        _issuer = issuer;
        _clock = clock;
        _logger = logger;
    }

    public async Task<IReadOnlyList<TicketView>> ListForBookingAsync(Guid userId, Guid bookingId, CancellationToken cancellationToken)
    {
        var booking = await _db.Bookings.AsNoTracking().SingleOrDefaultAsync(b => b.Id == bookingId && b.UserId == userId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "Booking not found.", ErrorType.NotFound);

        if (booking.Status == BookingStatus.Confirmed)
        {
            await EnsureIssuedAsync(booking, cancellationToken);
        }

        var rows = await (from t in _db.IssuedTickets.AsNoTracking()
                          join a in _db.Attendees on t.AttendeeId equals a.Id
                          join i in _db.BookingItems on t.BookingItemId equals i.Id
                          where t.BookingId == bookingId
                          orderby a.Position
                          select new TicketView(t.Id, t.PublicCode, a.Id, a.FullName, i.DescriptionSnapshot, t.Status, t.IssuedAtUtc, t.VoidedAtUtc))
            .ToListAsync(cancellationToken);
        return rows;
    }

    public async Task<TicketDetailView> GetMineAsync(Guid userId, string code, CancellationToken cancellationToken)
    {
        var normalized = IssuedTicket.NormalizeCode(code) ?? throw NotFound();
        var row = await (from t in _db.IssuedTickets.AsNoTracking()
                         join b in _db.Bookings on t.BookingId equals b.Id
                         join a in _db.Attendees on t.AttendeeId equals a.Id
                         join i in _db.BookingItems on t.BookingItemId equals i.Id
                         join e in _db.Events on t.EventId equals e.Id
                         where t.PublicCode == normalized && b.UserId == userId
                         select new { Ticket = t, b.PublicBookingNumber, a.FullName, i.DescriptionSnapshot, Event = e })
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw NotFound();

        var ticket = row.Ticket;
        var evt = row.Event;
        var zone = evt.TimeZoneId;
        var qr = ticket.Status == IssuedTicketStatus.Valid
            ? TicketQr.Png(TicketQr.Payload(_tokens.TokenFor(ticket.Id, ticket.TokenVersion)))
            : null;
        return new TicketDetailView(
            new TicketView(ticket.Id, ticket.PublicCode, ticket.AttendeeId, row.FullName, row.DescriptionSnapshot, ticket.Status,
                ticket.IssuedAtUtc, ticket.VoidedAtUtc),
            ticket.BookingId,
            row.PublicBookingNumber,
            new TicketEventView(evt.Id, evt.Slug, evt.Title, evt.Status, zone,
                EventMappings.Instant(evt.StartsAtUtc, zone), EventMappings.Instant(evt.EndsAtUtc, zone), evt.Mode,
                evt.Venue?.VenueName, evt.Venue?.AddressLine, evt.Venue?.City),
            qr);
    }

    public async Task<PagedResult<MyTicketView>> ListMineAsync(Guid userId, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        var now = _clock.GetUtcNow();
        var query = from t in _db.IssuedTickets.AsNoTracking()
                    join b in _db.Bookings on t.BookingId equals b.Id
                    join a in _db.Attendees on t.AttendeeId equals a.Id
                    join i in _db.BookingItems on t.BookingItemId equals i.Id
                    join e in _db.Events on t.EventId equals e.Id
                    where b.UserId == userId
                    let upcoming = t.Status == IssuedTicketStatus.Valid && e.EndsAtUtc > now && e.Status != EventStatus.Cancelled
                    select new { t, a.FullName, a.Position, i.DescriptionSnapshot, e, Upcoming = upcoming };

        var total = await query.CountAsync(cancellationToken);
        // Upcoming soonest first; then everything else, most recent first.
        var rows = await query
            .OrderByDescending(r => r.Upcoming)
            .ThenBy(r => r.Upcoming ? r.e.StartsAtUtc : DateTimeOffset.MaxValue)
            .ThenByDescending(r => r.e.StartsAtUtc)
            .ThenBy(r => r.t.BookingId).ThenBy(r => r.Position)
            .Skip(page.Skip).Take(page.PageSize)
            .ToListAsync(cancellationToken);

        var items = rows.Select(r => new MyTicketView(
            new TicketView(r.t.Id, r.t.PublicCode, r.t.AttendeeId, r.FullName, r.DescriptionSnapshot, r.t.Status, r.t.IssuedAtUtc, r.t.VoidedAtUtc),
            r.t.BookingId, r.e.Title, r.e.Slug, r.e.TimeZoneId,
            EventMappings.Instant(r.e.StartsAtUtc, r.e.TimeZoneId), EventMappings.Instant(r.e.EndsAtUtc, r.e.TimeZoneId),
            r.e.Venue != null ? r.e.Venue.VenueName : null, r.e.Venue != null ? r.e.Venue.City : null, r.Upcoming)).ToList();
        return new PagedResult<MyTicketView>(items, page.Page, page.PageSize, total);
    }

    private static DomainException NotFound() => new(ErrorCodes.NotFound, "Ticket not found.", ErrorType.NotFound);

    /// <summary>
    /// Confirmed bookings get their tickets with the confirmation; this catches any confirmed before
    /// ticketing existed. Readers at once take turns on a lock per booking, so the later ones find the
    /// tickets already issued instead of clashing on the unique index.
    /// </summary>
    private async Task EnsureIssuedAsync(Booking booking, CancellationToken cancellationToken)
    {
        var missing = await _db.Attendees.AnyAsync(
            a => a.BookingId == booking.Id && !_db.IssuedTickets.Any(t => t.AttendeeId == a.Id), cancellationToken);
        if (!missing)
        {
            return;
        }

        var issued = await _transactions.InTransactionAsync(async ct =>
        {
            _db.ChangeTracker.Clear();
            await _transactions.LockAsync($"tickets:{booking.Id:N}", ct);
            var tickets = await _issuer.IssueAsync(booking, _clock.GetUtcNow(), ct);
            if (tickets.Count > 0)
            {
                await _db.SaveChangesAsync(ct);
            }
            return tickets.Count;
        }, cancellationToken);
        _db.ChangeTracker.Clear();
        if (issued > 0)
        {
            _logger.LogInformation("Issued {Count} missing tickets for booking {BookingNumber}", issued, booking.PublicBookingNumber);
        }
    }
}
