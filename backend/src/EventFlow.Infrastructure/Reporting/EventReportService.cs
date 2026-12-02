using EventFlow.Application.Catalog;
using EventFlow.Application.Reporting;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Common;
using EventFlow.Domain.Payments;
using EventFlow.Domain.Ticketing;
using EventFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EventFlow.Infrastructure.Reporting;

/// <summary>Event reports, counted in the database (grouped queries), so big events stay quick.</summary>
public sealed class EventReportService : IEventReportService
{
    private readonly AppDbContext _db;
    private readonly IEventAccessGuard _access;
    private readonly TimeProvider _clock;

    public EventReportService(AppDbContext db, IEventAccessGuard access, TimeProvider clock)
    {
        _db = db;
        _access = access;
        _clock = clock;
    }

    public async Task<EventSummaryReport> SummaryAsync(Guid ownerUserId, Guid eventId, CancellationToken cancellationToken)
    {
        await _access.EnsureAsync(ownerUserId, eventId, EventOperation.ViewFinancials, cancellationToken);
        var evt = await _db.Events.AsNoTracking().Where(e => e.Id == eventId)
            .Select(e => new { e.Id, e.Title, e.Status, e.TimeZoneId, e.Capacity, e.ReservedQuantity, e.ConfirmedQuantity })
            .SingleAsync(cancellationToken);

        var bookings = _db.Bookings.AsNoTracking().Where(b => b.EventId == eventId);
        var byStatus = await bookings.GroupBy(b => b.Status).Select(g => new { Status = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Status, x => x.Count, cancellationToken);
        int Count(BookingStatus s) => byStatus.TryGetValue(s, out var n) ? n : 0;

        var values = await bookings.Where(b => b.Status == BookingStatus.Confirmed)
            .GroupBy(b => b.CurrencyCode).Select(g => new { Currency = g.Key, Value = g.Sum(b => b.TotalAmount) })
            .ToListAsync(cancellationToken);
        var payments = await (from p in _db.Payments.AsNoTracking()
                              join b in _db.Bookings on p.BookingId equals b.Id
                              where b.EventId == eventId && PaymentStatusRules.MoneyReceivedStatuses.Contains(p.Status)
                              select new ReceivedPayment(p.CurrencyCode, p.Amount, p.RefundedAmount, b.FeeAmount))
            .ToListAsync(cancellationToken);
        var refunding = await (from r in _db.Refunds.AsNoTracking()
                               join b in _db.Bookings on r.BookingId equals b.Id
                               where b.EventId == eventId && (r.Status == RefundStatus.Pending || r.Status == RefundStatus.Processing)
                               group r by r.CurrencyCode into g
                               select new { Currency = g.Key, Amount = g.Sum(r => r.Amount) })
            .ToListAsync(cancellationToken);

        var valid = await _db.IssuedTickets.CountAsync(t => t.EventId == eventId && t.Status == IssuedTicketStatus.Valid, cancellationToken);
        var inside = await (from c in _db.CheckIns
                            join t in _db.IssuedTickets on c.IssuedTicketId equals t.Id
                            where c.EventId == eventId && c.Status == CheckInStatus.Active && t.Status == IssuedTicketStatus.Valid
                            select c.Id).CountAsync(cancellationToken);

        int? remaining = evt.Capacity is { } cap ? Math.Max(0, cap - evt.ReservedQuantity - evt.ConfirmedQuantity) : null;
        return new EventSummaryReport(
            evt.Id, evt.Title, evt.Status, evt.TimeZoneId,
            new BookingCounts(byStatus.Values.Sum(), Count(BookingStatus.Confirmed), Count(BookingStatus.PendingPayment),
                Count(BookingStatus.PaymentReview), Count(BookingStatus.Cancelled), Count(BookingStatus.Expired)),
            new PlaceCounts(evt.Capacity, evt.ConfirmedQuantity, evt.ReservedQuantity, remaining),
            EventMoney.Summarize(values.Select(v => (v.Currency, v.Value)), payments, refunding.Select(r => (r.Currency, r.Amount))),
            new CheckInCounts(valid, inside, Math.Max(0, valid - inside), EventMoney.AttendanceRate(valid, inside)),
            _clock.GetUtcNow());
    }

    public async Task<EventSalesReport> SalesAsync(Guid ownerUserId, Guid eventId, CancellationToken cancellationToken)
    {
        await _access.EnsureAsync(ownerUserId, eventId, EventOperation.ViewFinancials, cancellationToken);
        var zoneId = await _db.Events.AsNoTracking().Where(e => e.Id == eventId).Select(e => e.TimeZoneId).SingleAsync(cancellationToken);

        // Lines of bookings that are confirmed now.
        var lines = from i in _db.BookingItems.AsNoTracking()
                    join b in _db.Bookings on i.BookingId equals b.Id
                    where b.EventId == eventId && b.Status == BookingStatus.Confirmed
                    select new { i.TicketTypeId, i.EventSlotId, i.BookingId, i.LineTotal };
        var byTicket = await lines.Where(l => l.TicketTypeId != null).GroupBy(l => l.TicketTypeId)
            .Select(g => new { Id = g.Key!.Value, Value = g.Sum(l => l.LineTotal), Bookings = g.Select(l => l.BookingId).Distinct().Count() })
            .ToDictionaryAsync(x => x.Id, cancellationToken);
        var bySlot = await lines.Where(l => l.EventSlotId != null).GroupBy(l => l.EventSlotId)
            .Select(g => new { Id = g.Key!.Value, Value = g.Sum(l => l.LineTotal), Bookings = g.Select(l => l.BookingId).Distinct().Count() })
            .ToDictionaryAsync(x => x.Id, cancellationToken);

        var tickets = (await _db.TicketTypes.AsNoTracking().Where(t => t.EventId == eventId).OrderBy(t => t.SortOrder).ThenBy(t => t.Name)
                .ToListAsync(cancellationToken))
            .Select(t =>
            {
                var sold = byTicket.GetValueOrDefault(t.Id);
                return new TicketSales(t.Id, t.Name, t.Price, t.CurrencyCode, t.Status, t.AllocatedQuantity, t.ConfirmedQuantity, t.ReservedQuantity,
                    Math.Max(0, t.AllocatedQuantity - t.ReservedQuantity - t.ConfirmedQuantity), sold?.Value ?? 0m, sold?.Bookings ?? 0);
            })
            .ToList();
        var slots = (await _db.EventSlots.AsNoTracking().Where(s => s.EventId == eventId).OrderBy(s => s.StartsAtUtc).ThenBy(s => s.Name)
                .ToListAsync(cancellationToken))
            .Select(s =>
            {
                var sold = bySlot.GetValueOrDefault(s.Id);
                return new SlotSales(s.Id, s.Name, EventMappings.Instant(s.StartsAtUtc, zoneId), EventMappings.Instant(s.EndsAtUtc, zoneId), s.Status,
                    s.Capacity, s.ConfirmedQuantity, s.ReservedQuantity, Math.Max(0, s.Capacity - s.ReservedQuantity - s.ConfirmedQuantity),
                    sold?.Value ?? 0m, sold?.Bookings ?? 0);
            })
            .ToList();

        // Per day in the event's own time zone: grouped here, as SQL cannot convert time zones portably.
        var confirmed = await _db.Bookings.AsNoTracking()
            .Where(b => b.EventId == eventId && b.Status == BookingStatus.Confirmed && b.ConfirmedAtUtc != null)
            .Select(b => new { At = b.ConfirmedAtUtc!.Value, b.CurrencyCode, b.TotalAmount, Places = b.Items.Sum(i => i.Quantity) })
            .ToListAsync(cancellationToken);
        var zone = EventTime.FindZone(zoneId) ?? TimeZoneInfo.Utc;
        var daily = confirmed
            .GroupBy(b => (Date: DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(b.At, zone).DateTime), b.CurrencyCode))
            .OrderBy(g => g.Key.Date).ThenBy(g => g.Key.CurrencyCode, StringComparer.Ordinal)
            .Select(g => new DailySales(g.Key.Date, g.Key.CurrencyCode, g.Count(), g.Sum(b => b.Places), g.Sum(b => b.TotalAmount)))
            .ToList();

        return new EventSalesReport(eventId, zoneId, tickets, slots, daily);
    }
}
