using EventFlow.Application.Bookings;
using EventFlow.Application.Inventory;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Inventory;
using EventFlow.Infrastructure.Inventory;
using EventFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace EventFlow.Infrastructure.Bookings;

/// <summary>
/// Exactly-once release (PRD §7.4): each booking is expired in its own transaction that first saves
/// the new status with the booking's version check, then releases its places. A booking that changed
/// meanwhile (paid, cancelled, or expired by another run) fails the version check, and that
/// transaction rolls back without releasing anything. A booking already expired is never selected.
/// </summary>
public sealed class ReservationExpiryService : IReservationExpiryService
{
    private readonly AppDbContext _db;
    private readonly IInventoryReservationService _inventory;
    private readonly IInventoryCounterStore _transactions;
    private readonly TimeProvider _clock;
    private readonly ILogger<ReservationExpiryService> _logger;

    public ReservationExpiryService(
        AppDbContext db, IInventoryReservationService inventory, IInventoryCounterStore transactions, TimeProvider clock,
        ILogger<ReservationExpiryService> logger)
    {
        _db = db;
        _inventory = inventory;
        _transactions = transactions;
        _clock = clock;
        _logger = logger;
    }

    public async Task<int> ExpireDueAsync(int batchSize, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);
        var now = _clock.GetUtcNow();

        // The filtered index IX_Bookings_PendingExpiry serves exactly this query.
        var due = await _db.Bookings.AsNoTracking()
            .Where(b => b.Status == BookingStatus.PendingPayment && b.ExpiresAtUtc <= now)
            .OrderBy(b => b.ExpiresAtUtc)
            .Select(b => b.Id)
            .Take(batchSize)
            .ToListAsync(cancellationToken);

        var expired = 0;
        foreach (var id in due)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                if (await ExpireOneAsync(id, now, cancellationToken))
                {
                    expired++;
                }
            }
            catch (DbUpdateConcurrencyException)
            {
                // Someone else changed this booking first (payment, cancellation or another expiry run).
                _logger.LogInformation("Booking {BookingId} changed while expiring; left as it is now", id);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // One bad booking must not stop the others; it is retried on the next run.
                _logger.LogError(ex, "Could not expire booking {BookingId}", id);
            }
            finally
            {
                _db.ChangeTracker.Clear();
            }
        }
        return expired;
    }

    private Task<bool> ExpireOneAsync(Guid bookingId, DateTimeOffset now, CancellationToken cancellationToken) =>
        _transactions.InTransactionAsync(async ct =>
        {
            _db.ChangeTracker.Clear(); // a retried attempt starts clean
            var booking = await _db.Bookings.Include(b => b.Items).SingleOrDefaultAsync(b => b.Id == bookingId, ct);
            if (booking is null || booking.Status != BookingStatus.PendingPayment || booking.ExpiresAtUtc > now)
            {
                return false; // already handled since it was selected
            }

            var transition = booking.Expire(now);
            await _db.SaveChangesAsync(ct); // the version check: fails if the booking changed meanwhile

            if (transition.Effect == InventoryEffect.ReleaseReserved)
            {
                var lines = booking.Items.Select(i => new CapacityLine(i.TicketTypeId, i.EventSlotId, i.Quantity)).ToList();
                await _inventory.ReleaseReservationAsync(booking.EventId, lines, booking.Id, booking.PublicBookingNumber, ct);
            }

            _logger.LogInformation(
                "Booking {BookingNumber} ({BookingId}) expired unpaid; {Places} places released",
                booking.PublicBookingNumber, booking.Id, booking.Places);
            return true;
        }, cancellationToken);
}
