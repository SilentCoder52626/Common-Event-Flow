namespace EventFlow.Domain.Inventory;

/// <summary>Which inventory unit a counter or ledger row belongs to (PRD §8.4).</summary>
public enum InventoryScope
{
    /// <summary>The event's overall capacity.</summary>
    Event,

    TicketType,

    Slot,
}

/// <summary>A change to one inventory unit's counters (PRD §8.4, §12.3).</summary>
public enum InventoryMovement
{
    /// <summary>Places held for an unpaid or in-progress booking: reserved +n.</summary>
    Reserve,

    /// <summary>A hold ends without a booking (expired, abandoned, payment failed): reserved -n.</summary>
    ReleaseReservation,

    /// <summary>A held booking is confirmed: reserved -n, confirmed +n.</summary>
    Confirm,

    /// <summary>A confirmed booking is cancelled and its places go back on sale: confirmed -n.</summary>
    ReleaseConfirmed,
}

/// <summary>
/// The counters of one inventory unit. <see cref="Total"/> is null for an event without an overall
/// limit. Invariants (also enforced by database check constraints): counters are never negative,
/// and reserved + confirmed never exceeds the total.
/// </summary>
public readonly record struct InventoryCounts(int? Total, int Reserved, int Confirmed)
{
    public static readonly InventoryCounts Empty = new(null, 0, 0);

    /// <summary>Places counted against the total: reserved plus confirmed.</summary>
    public int Held => Reserved + Confirmed;

    /// <summary>Places still bookable; null when there is no limit.</summary>
    public int? Available => Total - Held;

    /// <summary>How a movement of <paramref name="quantity"/> changes (reserved, confirmed).</summary>
    public static (int Reserved, int Confirmed) Delta(InventoryMovement movement, int quantity) => movement switch
    {
        InventoryMovement.Reserve => (quantity, 0),
        InventoryMovement.ReleaseReservation => (-quantity, 0),
        InventoryMovement.Confirm => (-quantity, quantity),
        InventoryMovement.ReleaseConfirmed => (0, -quantity),
        _ => throw new ArgumentOutOfRangeException(nameof(movement), movement, "Unknown inventory movement."),
    };

    /// <summary>Why the movement is impossible, or null when it can be applied.</summary>
    public string? Problem(InventoryMovement movement, int quantity)
    {
        if (quantity <= 0)
        {
            return "Quantity must be positive.";
        }

        var (dr, dc) = Delta(movement, quantity);
        var reserved = Reserved + dr;
        var confirmed = Confirmed + dc;
        return reserved < 0 ? $"Only {Reserved} place(s) are reserved."
            : confirmed < 0 ? $"Only {Confirmed} place(s) are confirmed."
            : Total is { } total && reserved + confirmed > total ? $"Only {Available} place(s) are available."
            : null;
    }

    public bool CanApply(InventoryMovement movement, int quantity) => Problem(movement, quantity) is null;

    /// <summary>The counters after the movement; throws if it would break an invariant.</summary>
    public InventoryCounts Apply(InventoryMovement movement, int quantity)
    {
        if (Problem(movement, quantity) is { } problem)
        {
            throw new InvalidOperationException($"Cannot {movement} {quantity}: {problem}");
        }

        var (dr, dc) = Delta(movement, quantity);
        return this with { Reserved = Reserved + dr, Confirmed = Confirmed + dc };
    }
}
