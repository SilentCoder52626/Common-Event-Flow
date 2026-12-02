using EventFlow.Application.Catalog;
using EventFlow.Application.Reporting;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Common;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Payments;
using EventFlow.Domain.Ticketing;
using EventFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EventFlow.Infrastructure.Reporting;

/// <summary>
/// Event reports, counted in the database (grouped queries), so big events stay quick. Everything is
/// derived from one query for the chosen bookings, so with or without a filter the figures agree.
/// </summary>
public sealed class EventReportService : IEventReportService
{
    private static readonly BookingStatus[] Holding = [BookingStatus.PendingPayment, BookingStatus.PaymentReview];

    private readonly AppDbContext _db;
    private readonly IEventAccessGuard _access;
    private readonly TimeProvider _clock;

    public EventReportService(AppDbContext db, IEventAccessGuard access, TimeProvider clock)
    {
        _db = db;
        _access = access;
        _clock = clock;
    }

    public async Task<EventSummaryReport> SummaryAsync(Guid ownerUserId, Guid eventId, ReportFilter filter, CancellationToken cancellationToken)
    {
        await _access.EnsureAsync(ownerUserId, eventId, EventOperation.ViewFinancials, cancellationToken);
        ArgumentNullException.ThrowIfNull(filter);
        var evt = await _db.Events.AsNoTracking().Where(e => e.Id == eventId)
            .Select(e => new { e.Id, e.Title, e.Status, e.TimeZoneId, e.Capacity, e.ReservedQuantity, e.ConfirmedQuantity })
            .SingleAsync(cancellationToken);
        var bookings = Selected(eventId, filter, evt.TimeZoneId);

        var byStatus = await bookings.GroupBy(b => b.Status).Select(g => new { Status = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Status, x => x.Count, cancellationToken);
        int Count(BookingStatus s) => byStatus.TryGetValue(s, out var n) ? n : 0;

        var sold = await bookings.Where(b => b.Status == BookingStatus.Confirmed).SelectMany(b => b.Items).SumAsync(i => (int?)i.Quantity, cancellationToken) ?? 0;
        var held = await bookings.Where(b => Holding.Contains(b.Status)).SelectMany(b => b.Items).SumAsync(i => (int?)i.Quantity, cancellationToken) ?? 0;

        var values = await bookings.Where(b => b.Status == BookingStatus.Confirmed)
            .GroupBy(b => b.CurrencyCode).Select(g => new { Currency = g.Key, Value = g.Sum(b => b.TotalAmount) })
            .ToListAsync(cancellationToken);
        var payments = await (from p in _db.Payments.AsNoTracking()
                              join b in bookings on p.BookingId equals b.Id
                              where PaymentStatusRules.MoneyReceivedStatuses.Contains(p.Status)
                              select new ReceivedPayment(p.CurrencyCode, p.Amount, p.RefundedAmount, b.FeeAmount))
            .ToListAsync(cancellationToken);
        var refunding = await (from r in _db.Refunds.AsNoTracking()
                               join b in bookings on r.BookingId equals b.Id
                               where r.Status == RefundStatus.Pending || r.Status == RefundStatus.Processing
                               group r by r.CurrencyCode into g
                               select new { Currency = g.Key, Amount = g.Sum(r => r.Amount) })
            .ToListAsync(cancellationToken);

        var tickets = from t in _db.IssuedTickets.AsNoTracking()
                      join b in bookings on t.BookingId equals b.Id
                      where t.Status == IssuedTicketStatus.Valid
                      select t;
        var valid = await tickets.CountAsync(cancellationToken);
        var inside = await (from c in _db.CheckIns
                            join t in tickets on c.IssuedTicketId equals t.Id
                            where c.Status == CheckInStatus.Active
                            select c.Id).CountAsync(cancellationToken);

        int? remaining = evt.Capacity is { } cap ? Math.Max(0, cap - evt.ReservedQuantity - evt.ConfirmedQuantity) : null;
        return new EventSummaryReport(
            evt.Id, evt.Title, evt.Status, evt.TimeZoneId,
            new BookingCounts(byStatus.Values.Sum(), Count(BookingStatus.Confirmed), Count(BookingStatus.PendingPayment),
                Count(BookingStatus.PaymentReview), Count(BookingStatus.Cancelled), Count(BookingStatus.Expired)),
            new PlaceCounts(evt.Capacity, sold, held, remaining),
            EventMoney.Summarize(values.Select(v => (v.Currency, v.Value)), payments, refunding.Select(r => (r.Currency, r.Amount))),
            new CheckInCounts(valid, inside, Math.Max(0, valid - inside), EventMoney.AttendanceRate(valid, inside)),
            _clock.GetUtcNow(),
            !filter.IsEmpty);
    }

    public async Task<EventSalesReport> SalesAsync(Guid ownerUserId, Guid eventId, ReportFilter filter, CancellationToken cancellationToken)
    {
        await _access.EnsureAsync(ownerUserId, eventId, EventOperation.ViewFinancials, cancellationToken);
        ArgumentNullException.ThrowIfNull(filter);
        var zoneId = await _db.Events.AsNoTracking().Where(e => e.Id == eventId).Select(e => e.TimeZoneId).SingleAsync(cancellationToken);
        var bookings = Selected(eventId, filter, zoneId);

        var lines = from i in _db.BookingItems.AsNoTracking()
                    join b in bookings on i.BookingId equals b.Id
                    select new { i.TicketTypeId, i.EventSlotId, i.BookingId, i.LineTotal, i.Quantity, b.Status };
        var soldLines = lines.Where(l => l.Status == BookingStatus.Confirmed);
        var heldLines = lines.Where(l => Holding.Contains(l.Status));

        var soldByTicket = await soldLines.Where(l => l.TicketTypeId != null).GroupBy(l => l.TicketTypeId)
            .Select(g => new Sold(g.Key!.Value, g.Sum(l => l.Quantity), g.Sum(l => l.LineTotal), g.Select(l => l.BookingId).Distinct().Count()))
            .ToDictionaryAsync(x => x.Id, cancellationToken);
        var heldByTicket = await heldLines.Where(l => l.TicketTypeId != null).GroupBy(l => l.TicketTypeId)
            .Select(g => new { Id = g.Key!.Value, Places = g.Sum(l => l.Quantity) }).ToDictionaryAsync(x => x.Id, x => x.Places, cancellationToken);
        var soldBySlot = await soldLines.Where(l => l.EventSlotId != null).GroupBy(l => l.EventSlotId)
            .Select(g => new Sold(g.Key!.Value, g.Sum(l => l.Quantity), g.Sum(l => l.LineTotal), g.Select(l => l.BookingId).Distinct().Count()))
            .ToDictionaryAsync(x => x.Id, cancellationToken);
        var heldBySlot = await heldLines.Where(l => l.EventSlotId != null).GroupBy(l => l.EventSlotId)
            .Select(g => new { Id = g.Key!.Value, Places = g.Sum(l => l.Quantity) }).ToDictionaryAsync(x => x.Id, x => x.Places, cancellationToken);

        var tickets = (await _db.TicketTypes.AsNoTracking().Where(t => t.EventId == eventId).OrderBy(t => t.SortOrder).ThenBy(t => t.Name)
                .ToListAsync(cancellationToken))
            .Select(t =>
            {
                var sold = soldByTicket.GetValueOrDefault(t.Id);
                return new TicketSales(t.Id, t.Name, t.Price, t.CurrencyCode, t.Status, t.AllocatedQuantity, sold?.Places ?? 0, heldByTicket.GetValueOrDefault(t.Id),
                    Math.Max(0, t.AllocatedQuantity - t.ReservedQuantity - t.ConfirmedQuantity), sold?.Value ?? 0m, sold?.Bookings ?? 0);
            })
            .ToList();
        var slots = (await _db.EventSlots.AsNoTracking().Where(s => s.EventId == eventId).OrderBy(s => s.StartsAtUtc).ThenBy(s => s.Name)
                .ToListAsync(cancellationToken))
            .Select(s =>
            {
                var sold = soldBySlot.GetValueOrDefault(s.Id);
                return new SlotSales(s.Id, s.Name, EventMappings.Instant(s.StartsAtUtc, zoneId), EventMappings.Instant(s.EndsAtUtc, zoneId), s.Status,
                    s.Capacity, sold?.Places ?? 0, heldBySlot.GetValueOrDefault(s.Id), Math.Max(0, s.Capacity - s.ReservedQuantity - s.ConfirmedQuantity),
                    sold?.Value ?? 0m, sold?.Bookings ?? 0);
            })
            .ToList();

        // Per day booked, in the event's own time zone: grouped here, as SQL cannot convert time zones portably.
        var confirmed = await bookings.Where(b => b.Status == BookingStatus.Confirmed)
            .Select(b => new { At = b.CreatedAtUtc, b.CurrencyCode, b.TotalAmount, Places = b.Items.Sum(i => i.Quantity) })
            .ToListAsync(cancellationToken);
        var zone = EventTime.FindZone(zoneId) ?? TimeZoneInfo.Utc;
        var daily = confirmed
            .GroupBy(b => (Date: DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(b.At, zone).DateTime), b.CurrencyCode))
            .OrderBy(g => g.Key.Date).ThenBy(g => g.Key.CurrencyCode, StringComparer.Ordinal)
            .Select(g => new DailySales(g.Key.Date, g.Key.CurrencyCode, g.Count(), g.Sum(b => b.Places), g.Sum(b => b.TotalAmount)))
            .ToList();

        return new EventSalesReport(eventId, zoneId, tickets, slots, daily);
    }

    private sealed record Sold(Guid Id, int Places, decimal Value, int Bookings);

    /// <summary>The bookings a report describes: the event's, narrowed by the filter (FR-DASH-07).</summary>
    private IQueryable<Booking> Selected(Guid eventId, ReportFilter filter, string timeZoneId)
    {
        if (filter.From is { } from && filter.To is { } to && from > to)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The start date is after the end date.", ErrorType.Validation,
                new Dictionary<string, string[]> { ["from"] = ["On or before the end date."] });
        }

        var bookings = _db.Bookings.AsNoTracking().Where(b => b.EventId == eventId);
        var zone = EventTime.FindZone(timeZoneId) ?? TimeZoneInfo.Utc;
        if (filter.From is { } start)
        {
            var since = StartOfDay(start, zone);
            bookings = bookings.Where(b => b.CreatedAtUtc >= since);
        }
        if (filter.To is { } end)
        {
            var before = StartOfDay(end.AddDays(1), zone);
            bookings = bookings.Where(b => b.CreatedAtUtc < before);
        }
        if (filter.TicketTypeId is { } ticket)
        {
            bookings = bookings.Where(b => b.Items.Any(i => i.TicketTypeId == ticket));
        }
        if (filter.SlotId is { } slot)
        {
            bookings = bookings.Where(b => b.Items.Any(i => i.EventSlotId == slot));
        }
        if (filter.BookingStatus is { } status)
        {
            bookings = bookings.Where(b => b.Status == status);
        }
        if (filter.PaymentStatus is { } paid)
        {
            // The booking's latest payment: earlier ones were abandoned when the payer started again.
            bookings = bookings.Where(b => _db.Payments.Where(p => p.BookingId == b.Id).OrderByDescending(p => p.CreatedAtUtc)
                .Select(p => (PaymentStatus?)p.Status).FirstOrDefault() == paid);
        }
        return bookings;
    }

    /// <summary>Midnight at the start of a calendar day in the event's zone, as an instant.</summary>
    private static DateTimeOffset StartOfDay(DateOnly day, TimeZoneInfo zone)
    {
        var local = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        return new DateTimeOffset(local, zone.GetUtcOffset(local));
    }
}
