using EventFlow.Application.Admin;
using EventFlow.Application.Common;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Ticketing;
using EventFlow.Infrastructure.Catalog;
using EventFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EventFlow.Infrastructure.Admin;

public sealed class AdminBookingService : IAdminBookingService
{
    private readonly AppDbContext _db;

    public AdminBookingService(AppDbContext db) => _db = db;

    public async Task<PagedResult<AdminBookingRow>> SearchAsync(AdminBookingQuery query, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(page);

        var bookings = _db.Bookings.AsNoTracking();
        if (query.Status is { } status)
        {
            bookings = bookings.Where(b => b.Status == status);
        }
        if (query.EventId is { } eventId)
        {
            bookings = bookings.Where(b => b.EventId == eventId);
        }
        if (query.Search?.Trim() is { Length: > 0 } text)
        {
            var term = text[..Math.Min(text.Length, 100)];
            if (Booking.NormalizeNumber(term) is { } number)
            {
                bookings = bookings.Where(b => b.PublicBookingNumber == number);
            }
            else
            {
                var pattern = $"%{EventSearchQuery.EscapeLike(term)}%";
                bookings = bookings.Where(b =>
                    _db.Users.Any(u => u.Id == b.UserId && (EF.Functions.Like(u.Name, pattern, "\\") || EF.Functions.Like(u.Email!, pattern, "\\")))
                    || _db.Events.Any(e => e.Id == b.EventId && EF.Functions.Like(e.Title, pattern, "\\")));
            }
        }

        var total = await bookings.CountAsync(cancellationToken);
        var rows = await Rows(bookings.OrderByDescending(b => b.CreatedAtUtc).ThenBy(b => b.Id).Skip(page.Skip).Take(page.PageSize))
            .ToListAsync(cancellationToken);
        return new PagedResult<AdminBookingRow>(rows, page.Page, page.PageSize, total);
    }

    public async Task<AdminBookingDetail> GetAsync(Guid bookingId, CancellationToken cancellationToken)
    {
        var booking = await _db.Bookings.AsNoTracking().Include(b => b.Items).Include(b => b.History)
            .SingleOrDefaultAsync(b => b.Id == bookingId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "Booking not found.", ErrorType.NotFound);
        var row = await Rows(_db.Bookings.AsNoTracking().Where(b => b.Id == bookingId)).SingleAsync(cancellationToken);

        var attendees = await (
                from a in _db.Attendees.AsNoTracking()
                where a.BookingId == bookingId
                join t in _db.IssuedTickets on a.Id equals t.AttendeeId into tickets
                from t in tickets.DefaultIfEmpty()
                orderby a.Position
                select new AdminAttendee(
                    a.Id, a.FullName, a.Email, t.PublicCode, (IssuedTicketStatus?)t.Status,
                    _db.CheckIns.Where(c => c.IssuedTicketId == t.Id && c.Status == CheckInStatus.Active)
                        .Select(c => (DateTimeOffset?)c.CheckedInAtUtc).FirstOrDefault()))
            .ToListAsync(cancellationToken);
        var payments = await AdminPaymentRows.Query(_db, _db.Payments.AsNoTracking().Where(p => p.BookingId == bookingId).OrderBy(p => p.InitiatedAtUtc))
            .ToListAsync(cancellationToken);
        var refunds = await AdminPaymentRows.Refunds(_db.Refunds.AsNoTracking().Where(r => r.BookingId == bookingId).OrderBy(r => r.RequestedAtUtc))
            .ToListAsync(cancellationToken);

        return new AdminBookingDetail(
            row, booking.Subtotal, booking.DiscountAmount, booking.FeeAmount, booking.TaxAmount,
            booking.ConfirmedAtUtc, booking.CancelledAtUtc, booking.CancellationReason, booking.CancelledBy,
            booking.Items.OrderBy(i => i.SortOrder)
                .Select(i => new AdminBookingLine(i.DescriptionSnapshot, i.Quantity, i.UnitPrice, i.LineTotal, i.CurrencyCode)).ToList(),
            attendees,
            booking.History.OrderBy(h => h.CreatedAtUtc)
                .Select(h => new AdminBookingStatusChange(h.OldStatus, h.NewStatus, h.Actor, h.ChangedByUserId, h.Reason, h.CreatedAtUtc)).ToList(),
            payments,
            refunds);
    }

    private IQueryable<AdminBookingRow> Rows(IQueryable<Booking> bookings) =>
        from b in bookings
        join e in _db.Events on b.EventId equals e.Id
        join u in _db.Users on b.UserId equals u.Id into bookers
        from u in bookers.DefaultIfEmpty()
        select new AdminBookingRow(
            b.Id, b.PublicBookingNumber, b.Status, e.Id, e.Title, b.UserId, u.Name ?? string.Empty, u.Email ?? string.Empty,
            b.Items.Sum(i => i.Quantity), b.TotalAmount, b.CurrencyCode, b.CreatedAtUtc, b.ExpiresAtUtc);
}
