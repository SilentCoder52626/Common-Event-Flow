using EventFlow.Domain.Inventory;
using EventFlow.Infrastructure.Inventory;
using EventFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EventFlow.UnitTests.TestDoubles;

/// <summary>
/// Stands in for SQL Server: applies each move to the tracked row with the same rules as the
/// conditional UPDATE, and "rolls back" by discarding unsaved changes when the work throws.
/// </summary>
public sealed class FakeInventoryCounterStore : IInventoryCounterStore
{
    private readonly AppDbContext _db;

    public FakeInventoryCounterStore(AppDbContext db) => _db = db;

    public List<(InventoryScope Scope, Guid ItemId, InventoryMovement Movement, int Quantity)> Calls { get; } = [];

    public int Transactions { get; private set; }

    /// <summary>Locks taken, in order (the in-memory database runs one request at a time, so they only record).</summary>
    public List<string> Locks { get; } = [];

    public Task LockAsync(string resource, CancellationToken cancellationToken)
    {
        Locks.Add(resource);
        return Task.CompletedTask;
    }

    /// <summary>Make this counter refuse, as if another booking had just taken its places.</summary>
    public (InventoryScope Scope, Guid ItemId)? RefuseOn { get; set; }

    /// <summary>Runs once before the first move, e.g. to let a "concurrent" request finish first.</summary>
    public Func<Task>? BeforeFirstMove { get; set; }

    public async Task<T> InTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        Transactions++;
        try
        {
            return await work(cancellationToken);
        }
        catch
        {
            _db.ChangeTracker.Clear(); // nothing was saved; drop the moves made so far
            throw;
        }
    }

    public async Task<bool> TryMoveAsync(
        InventoryScope scope, Guid eventId, Guid itemId, InventoryMovement movement, int quantity, CancellationToken cancellationToken)
    {
        if (BeforeFirstMove is { } before)
        {
            BeforeFirstMove = null;
            await before();
        }
        Calls.Add((scope, itemId, movement, quantity));
        if (RefuseOn == (scope, itemId))
        {
            return false;
        }

        object? row = scope switch
        {
            InventoryScope.Event => await _db.Events.SingleOrDefaultAsync(e => e.Id == eventId, cancellationToken),
            InventoryScope.TicketType => await _db.TicketTypes.SingleOrDefaultAsync(t => t.Id == itemId && t.EventId == eventId, cancellationToken),
            _ => await _db.EventSlots.SingleOrDefaultAsync(s => s.Id == itemId && s.EventId == eventId, cancellationToken),
        };
        var counts = row switch
        {
            Domain.Catalog.Event e => e.Counts,
            TicketType t => t.Counts,
            EventSlot s => s.Counts,
            _ => (InventoryCounts?)null,
        };
        if (row is null || counts is not { } current || !current.CanApply(movement, quantity))
        {
            return false;
        }

        var next = current.Apply(movement, quantity);
        _db.Entry(row).Property("ReservedQuantity").CurrentValue = next.Reserved;
        _db.Entry(row).Property("ConfirmedQuantity").CurrentValue = next.Confirmed;
        return true;
    }
}
