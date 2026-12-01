using EventFlow.Application.Bookings;
using EventFlow.Application.Catalog;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Payments;
using EventFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace EventFlow.Infrastructure.Bookings;

/// <summary>
/// After an event is cancelled (a quick change for the organizer), its bookings are cancelled and
/// refunded here, a batch at a time, each booking in its own transaction: an event with thousands of
/// bookings never times out a request, and a crash part-way simply carries on at the next run.
/// </summary>
public sealed class EventCancellationProcessor : IEventCancellationProcessor
{
    private static readonly BookingStatus[] Active = [BookingStatus.PendingPayment, BookingStatus.Confirmed, BookingStatus.PaymentReview];

    private readonly AppDbContext _db;
    private readonly BookingCancellationService _cancellations;
    private readonly IEventAccessGuard _access;
    private readonly ILogger<EventCancellationProcessor> _logger;

    public EventCancellationProcessor(
        AppDbContext db, BookingCancellationService cancellations, IEventAccessGuard access, ILogger<EventCancellationProcessor> logger)
    {
        _db = db;
        _cancellations = cancellations;
        _access = access;
        _logger = logger;
    }

    public async Task<int> ProcessAsync(int batchSize, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);
        var due = await (from b in _db.Bookings.AsNoTracking()
                         join e in _db.Events on b.EventId equals e.Id
                         where e.Status == EventStatus.Cancelled && Active.Contains(b.Status)
                         orderby e.CancelledAtUtc, b.CreatedAtUtc
                         select new { b.Id, b.PublicBookingNumber, e.Title })
            .Take(batchSize)
            .ToListAsync(cancellationToken);

        foreach (var booking in due)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await _cancellations.CancelForCancelledEventAsync(booking.Id, booking.Title, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // One booking that cannot be done now (say, a refund already in progress) must not hold up
                // the others; it is tried again at the next run.
                _logger.LogWarning(ex, "Could not cancel booking {BookingNumber} with its cancelled event yet; trying again later",
                    booking.PublicBookingNumber);
            }
            finally
            {
                _db.ChangeTracker.Clear();
            }
        }
        return due.Count;
    }

    public async Task<EventCancellationProgress> ProgressAsync(Guid ownerUserId, Guid eventId, CancellationToken cancellationToken)
    {
        await _access.EnsureAsync(ownerUserId, eventId, EventOperation.ViewFinancials, cancellationToken);
        var evt = await _db.Events.AsNoTracking().Where(e => e.Id == eventId)
            .Select(e => new { e.Status, e.CancelledAtUtc }).SingleAsync(cancellationToken);
        if (evt.Status != EventStatus.Cancelled || evt.CancelledAtUtc is not { } cancelledAt)
        {
            return new EventCancellationProgress(false, 0, 0, 0, 0, 0, [], 0);
        }

        var bookings = _db.Bookings.AsNoTracking().Where(b => b.EventId == eventId);
        var remaining = await bookings.CountAsync(b => Active.Contains(b.Status), cancellationToken);
        var cancelled = await bookings.CountAsync(
            b => b.Status == BookingStatus.Cancelled && b.CancelledBy == BookingActor.System && b.CancelledAtUtc >= cancelledAt, cancellationToken);

        var refunds = await (from r in _db.Refunds.AsNoTracking()
                             join b in _db.Bookings on r.BookingId equals b.Id
                             where b.EventId == eventId && r.RequestedBy == BookingActor.System && r.RequestedAtUtc >= cancelledAt
                             select new { r.Status, r.Amount, r.CurrencyCode })
            .ToListAsync(cancellationToken);
        var disputed = await (from p in _db.Payments.AsNoTracking()
                              join b in _db.Bookings on p.BookingId equals b.Id
                              where b.EventId == eventId && p.Status == PaymentStatus.ReconciliationRequired
                              select p.Id)
            .CountAsync(cancellationToken);

        var failed = refunds.Count(r => r.Status == RefundStatus.Failed);
        return new EventCancellationProgress(
            true,
            remaining,
            cancelled,
            refunds.Count(r => RefundStatusRules.InFlight(r.Status)),
            refunds.Count(r => r.Status == RefundStatus.Succeeded),
            failed,
            refunds.Where(r => r.Status == RefundStatus.Succeeded).GroupBy(r => r.CurrencyCode)
                .Select(g => new MoneyTotal(g.Key, g.Sum(r => r.Amount))).OrderBy(m => m.CurrencyCode).ToList(),
            failed + disputed);
    }
}
