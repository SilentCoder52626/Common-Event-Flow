using EventFlow.Application.Inventory;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Inventory;
using EventFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace EventFlow.Infrastructure.Inventory;

public sealed class InventoryReservationService : IInventoryReservationService
{
    private readonly AppDbContext _db;
    private readonly IInventoryCounterStore _counters;
    private readonly TimeProvider _clock;
    private readonly ILogger<InventoryReservationService> _logger;

    public InventoryReservationService(
        AppDbContext db, IInventoryCounterStore counters, TimeProvider clock, ILogger<InventoryReservationService> logger)
    {
        _db = db;
        _counters = counters;
        _clock = clock;
        _logger = logger;
    }

    public async Task<IReadOnlyList<InventoryDemand>> ReserveAsync(
        Guid eventId, IReadOnlyList<CapacityLine> lines, Guid? bookingId, string? referenceId, CancellationToken cancellationToken)
    {
        // Check first for a precise answer (which line, how many are left) without touching anything.
        var demands = CapacityCalculator.Require(await SnapshotAsync(eventId, cancellationToken), lines);

        var failed = await MoveAllAsync(eventId, InventoryMovement.Reserve, demands, bookingId, referenceId, cancellationToken);
        if (failed is null)
        {
            return demands;
        }

        // Another booking took the places between the check and the update. Report the state as it is now.
        var plan = CapacityCalculator.Plan(await SnapshotAsync(eventId, cancellationToken), lines);
        _logger.LogInformation("Reservation for event {EventId} lost a race for {Scope} {ItemId}", eventId, failed.Value.Scope, failed.Value.ItemId);
        throw CapacityCalculator.NotEnoughPlaces(lines, plan.IsSatisfiable
            ? [new InventoryShortfall(failed.Value.Scope, failed.Value.ItemId, failed.Value.Quantity, 0)]
            : plan.Shortfalls);
    }

    public Task ConfirmAsync(Guid eventId, IReadOnlyList<CapacityLine> lines, Guid? bookingId, string? referenceId, CancellationToken cancellationToken) =>
        MoveHeldAsync(eventId, InventoryMovement.Confirm, lines, bookingId, referenceId, cancellationToken);

    public Task ReleaseReservationAsync(Guid eventId, IReadOnlyList<CapacityLine> lines, Guid? bookingId, string? referenceId, CancellationToken cancellationToken) =>
        MoveHeldAsync(eventId, InventoryMovement.ReleaseReservation, lines, bookingId, referenceId, cancellationToken);

    public Task ReleaseConfirmedAsync(Guid eventId, IReadOnlyList<CapacityLine> lines, Guid? bookingId, string? referenceId, CancellationToken cancellationToken) =>
        MoveHeldAsync(eventId, InventoryMovement.ReleaseConfirmed, lines, bookingId, referenceId, cancellationToken);

    /// <summary>
    /// Movements of places a booking already holds. They cannot run short unless the counters and
    /// the bookings disagree (a bug, or a double release the caller should have prevented), so a
    /// failure is an error, not a business outcome; nothing is changed.
    /// </summary>
    private async Task MoveHeldAsync(
        Guid eventId, InventoryMovement movement, IReadOnlyList<CapacityLine> lines, Guid? bookingId, string? referenceId,
        CancellationToken cancellationToken)
    {
        var demands = CapacityCalculator.Demands(await SnapshotAsync(eventId, cancellationToken), lines);
        var failed = await MoveAllAsync(eventId, movement, demands, bookingId, referenceId, cancellationToken);
        if (failed is { } f)
        {
            _logger.LogError(
                "Inventory {Movement} of {Quantity} for {Scope} {ItemId} (event {EventId}, booking {BookingId}) does not match the counters",
                movement, f.Quantity, f.Scope, f.ItemId, eventId, bookingId);
            throw new InvalidOperationException(
                $"Cannot {movement} {f.Quantity} on {f.Scope} {f.ItemId}: the counters do not hold that many. Nothing was changed.");
        }
    }

    /// <summary>
    /// Moves every counter in the calculator's fixed order inside one transaction, then writes the
    /// ledger rows. Returns the first demand that could not move (everything rolled back), or null.
    /// </summary>
    private async Task<InventoryDemand?> MoveAllAsync(
        Guid eventId, InventoryMovement movement, IReadOnlyList<InventoryDemand> demands, Guid? bookingId, string? referenceId,
        CancellationToken cancellationToken)
    {
        try
        {
            await _counters.InTransactionAsync(async ct =>
            {
                foreach (var demand in demands)
                {
                    if (!await _counters.TryMoveAsync(demand.Scope, eventId, demand.ItemId, movement, demand.Quantity, ct))
                    {
                        throw new CounterRefused(demand); // abandons the transaction: earlier moves roll back
                    }
                }

                var now = _clock.GetUtcNow();
                var entries = demands
                    .Select(d => InventoryLedgerEntry.Create(eventId, d.Scope, d.ItemId, movement, d.Quantity, bookingId, referenceId, now))
                    .ToList();
                _db.InventoryLedger.AddRange(entries);
                try
                {
                    await _db.SaveChangesAsync(ct);
                }
                catch
                {
                    // A retried attempt must not save this attempt's rows a second time.
                    entries.ForEach(e => _db.Entry(e).State = EntityState.Detached);
                    throw;
                }
                return true;
            }, cancellationToken);
            return null;
        }
        catch (CounterRefused refused)
        {
            return refused.Demand;
        }
    }

    private async Task<InventorySnapshot> SnapshotAsync(Guid eventId, CancellationToken cancellationToken)
    {
        var evt = await _db.Events.AsNoTracking().SingleOrDefaultAsync(e => e.Id == eventId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "Event not found.", ErrorType.NotFound);
        var tickets = await _db.TicketTypes.AsNoTracking().Where(t => t.EventId == eventId).ToListAsync(cancellationToken);
        var slots = await _db.EventSlots.AsNoTracking().Where(s => s.EventId == eventId).ToListAsync(cancellationToken);
        return InventorySnapshot.From(evt, tickets, slots);
    }

    /// <summary>Internal signal: one counter refused, so the whole transaction is abandoned.</summary>
    private sealed class CounterRefused(InventoryDemand demand) : Exception
    {
        public InventoryDemand Demand { get; } = demand;
    }
}
