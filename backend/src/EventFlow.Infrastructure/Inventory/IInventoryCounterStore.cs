using EventFlow.Domain.Inventory;

namespace EventFlow.Infrastructure.Inventory;

/// <summary>
/// The database side of moving inventory counters, kept separate so the reservation logic can be
/// unit-tested without SQL Server (the in-memory provider has neither transactions nor
/// ExecuteUpdate).
/// </summary>
public interface IInventoryCounterStore
{
    /// <summary>
    /// Runs <paramref name="work"/> in one database transaction and commits if it returns normally;
    /// any exception rolls everything back. Transient faults (including deadlocks) retry the whole
    /// work. Joins the caller's transaction if one is already open.
    /// </summary>
    Task<T> InTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken);

    /// <summary>
    /// Applies one movement to one counter with a single conditional UPDATE. Returns false, changing
    /// nothing, if the counter cannot take it (not enough room, or not enough reserved/confirmed).
    /// </summary>
    Task<bool> TryMoveAsync(
        InventoryScope scope, Guid eventId, Guid itemId, InventoryMovement movement, int quantity, CancellationToken cancellationToken);

    /// <summary>
    /// Inside <see cref="InTransactionAsync{T}"/>: waits for an exclusive lock on
    /// <paramref name="resource"/>, held until the transaction ends. Serializes check-then-act work
    /// that no row lock covers, e.g. one person's limit across their bookings.
    /// </summary>
    Task LockAsync(string resource, CancellationToken cancellationToken);
}
