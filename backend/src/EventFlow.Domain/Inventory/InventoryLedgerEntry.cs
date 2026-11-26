using EventFlow.Domain.Common;

namespace EventFlow.Domain.Inventory;

/// <summary>
/// One movement of one inventory unit's counters (PRD §12.3 "inventory ledger"). Written in the
/// same transaction as the counter update, never changed afterwards, so summing the ledger must
/// reproduce the stored counters (see <see cref="InventoryLedger.Sum(IEnumerable{InventoryLedgerEntry})"/>).
/// </summary>
public sealed class InventoryLedgerEntry : IAppendOnly
{
    public const int ReferenceMaxLength = 100;

    private InventoryLedgerEntry()
    {
        // for EF Core
    }

    public Guid Id { get; private set; } = Guid.NewGuid();

    public Guid EventId { get; private set; }

    public InventoryScope Scope { get; private set; }

    /// <summary>Set when <see cref="Scope"/> is TicketType.</summary>
    public Guid? TicketTypeId { get; private set; }

    /// <summary>Set when <see cref="Scope"/> is Slot.</summary>
    public Guid? EventSlotId { get; private set; }

    /// <summary>The booking that caused the movement (bookings arrive in Phase 5).</summary>
    public Guid? BookingId { get; private set; }

    public InventoryMovement Movement { get; private set; }

    /// <summary>Always positive; the direction comes from <see cref="Movement"/>.</summary>
    public int Quantity { get; private set; }

    /// <summary>What triggered it, e.g. a payment reference or job run id.</summary>
    public string? ReferenceId { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    /// <summary>The counted unit: the event, ticket type or slot id.</summary>
    public Guid ItemId => Scope switch
    {
        InventoryScope.TicketType => TicketTypeId!.Value,
        InventoryScope.Slot => EventSlotId!.Value,
        _ => EventId,
    };

    public static InventoryLedgerEntry Create(
        Guid eventId, InventoryScope scope, Guid itemId, InventoryMovement movement, int quantity,
        Guid? bookingId, string? referenceId, DateTimeOffset now)
    {
        if (!Enum.IsDefined(scope))
        {
            throw new ArgumentOutOfRangeException(nameof(scope), scope, "Unknown inventory scope.");
        }
        if (!Enum.IsDefined(movement))
        {
            throw new ArgumentOutOfRangeException(nameof(movement), movement, "Unknown inventory movement.");
        }
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);
        if (scope == InventoryScope.Event && itemId != eventId)
        {
            throw new ArgumentException("An event-scope movement must name the event itself.", nameof(itemId));
        }
        if (referenceId is { Length: > ReferenceMaxLength })
        {
            throw new ArgumentException($"Reference ids are at most {ReferenceMaxLength} characters.", nameof(referenceId));
        }

        return new InventoryLedgerEntry
        {
            EventId = eventId,
            Scope = scope,
            TicketTypeId = scope == InventoryScope.TicketType ? itemId : null,
            EventSlotId = scope == InventoryScope.Slot ? itemId : null,
            BookingId = bookingId,
            Movement = movement,
            Quantity = quantity,
            ReferenceId = referenceId,
            CreatedAtUtc = now,
        };
    }
}

/// <summary>Rebuilds counters from ledger rows, for reconciliation (PRD §12.3).</summary>
public static class InventoryLedger
{
    /// <summary>
    /// Reserved/confirmed per unit implied by the movements. Order-independent (movements written
    /// in one transaction share a timestamp), so a negative result is possible and itself means
    /// the ledger is inconsistent; reconciliation reports it.
    /// </summary>
    public static IReadOnlyDictionary<(InventoryScope Scope, Guid ItemId), (int Reserved, int Confirmed)> Sum(
        IEnumerable<InventoryLedgerEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        return Sum(entries.Select(e => (e.Scope, e.ItemId, e.Movement, e.Quantity)));
    }

    public static IReadOnlyDictionary<(InventoryScope Scope, Guid ItemId), (int Reserved, int Confirmed)> Sum(
        IEnumerable<(InventoryScope Scope, Guid ItemId, InventoryMovement Movement, int Quantity)> movements)
    {
        ArgumentNullException.ThrowIfNull(movements);
        var sums = new Dictionary<(InventoryScope, Guid), (int Reserved, int Confirmed)>();
        foreach (var (scope, itemId, movement, quantity) in movements)
        {
            var (dr, dc) = InventoryCounts.Delta(movement, quantity);
            var current = sums.GetValueOrDefault((scope, itemId));
            sums[(scope, itemId)] = (current.Reserved + dr, current.Confirmed + dc);
        }
        return sums;
    }
}
