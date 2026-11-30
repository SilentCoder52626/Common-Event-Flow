using System.Data;
using EventFlow.Domain.Inventory;
using EventFlow.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace EventFlow.Infrastructure.Inventory;

/// <summary>
/// Moves counters with conditional atomic UPDATEs (PRD §8.3), e.g. for a ticket reservation:
/// <c>UPDATE TicketTypes SET ReservedQuantity = ReservedQuantity + @q WHERE Id = @id AND EventId = @e
/// AND AllocatedQuantity - ReservedQuantity - ConfirmedQuantity &gt;= @q</c>. The row lock is held
/// until the transaction ends, and the table's check constraints stay as a final guard.
/// These updates bypass change tracking on purpose: a booking does not change an item's version.
/// </summary>
public sealed class SqlInventoryCounterStore : IInventoryCounterStore
{
    /// <summary>Longer than any booking transaction should take; a timeout means something is stuck.</summary>
    public static readonly TimeSpan LockTimeout = TimeSpan.FromSeconds(10);

    private readonly AppDbContext _db;

    public SqlInventoryCounterStore(AppDbContext db) => _db = db;

    public async Task<T> InTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        if (_db.Database.CurrentTransaction is not null)
        {
            return await work(cancellationToken); // the caller owns the transaction (and its retries)
        }

        var strategy = _db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async ct =>
        {
            await using var transaction = await _db.Database.BeginTransactionAsync(ct);
            var result = await work(ct);
            await transaction.CommitAsync(ct);
            return result;
        }, cancellationToken);
    }

    public async Task LockAsync(string resource, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resource);
        if (_db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Take locks inside InTransactionAsync: they are released when the transaction ends.");
        }

        var result = new SqlParameter("@result", SqlDbType.Int) { Direction = ParameterDirection.Output };
        await _db.Database.ExecuteSqlRawAsync(
            "EXEC @result = sp_getapplock @Resource = @resource, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = @timeout",
            [result, new SqlParameter("@resource", resource), new SqlParameter("@timeout", (int)LockTimeout.TotalMilliseconds)],
            cancellationToken);
        // 0: granted at once, 1: granted after waiting; negative: timed out, cancelled or deadlock victim.
        if (result.Value is not int code || code < 0)
        {
            throw new TimeoutException($"Could not lock '{resource}' within {LockTimeout.TotalSeconds}s (sp_getapplock returned {result.Value}).");
        }
    }

    public Task<bool> TryMoveAsync(
        InventoryScope scope, Guid eventId, Guid itemId, InventoryMovement movement, int quantity, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);
        return scope switch
        {
            InventoryScope.Event => MoveEventAsync(eventId, movement, quantity, cancellationToken),
            InventoryScope.TicketType => MoveTicketAsync(eventId, itemId, movement, quantity, cancellationToken),
            InventoryScope.Slot => MoveSlotAsync(eventId, itemId, movement, quantity, cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(scope), scope, "Unknown inventory scope."),
        };
    }

    private async Task<bool> MoveEventAsync(Guid eventId, InventoryMovement movement, int q, CancellationToken ct)
    {
        var row = _db.Events.Where(e => e.Id == eventId);
        var rows = movement switch
        {
            InventoryMovement.Reserve => await row
                .Where(e => e.Capacity == null || e.Capacity - e.ReservedQuantity - e.ConfirmedQuantity >= q)
                .ExecuteUpdateAsync(s => s.SetProperty(e => e.ReservedQuantity, e => e.ReservedQuantity + q), ct),
            InventoryMovement.ReleaseReservation => await row.Where(e => e.ReservedQuantity >= q)
                .ExecuteUpdateAsync(s => s.SetProperty(e => e.ReservedQuantity, e => e.ReservedQuantity - q), ct),
            InventoryMovement.Confirm => await row.Where(e => e.ReservedQuantity >= q)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(e => e.ReservedQuantity, e => e.ReservedQuantity - q)
                    .SetProperty(e => e.ConfirmedQuantity, e => e.ConfirmedQuantity + q), ct),
            InventoryMovement.ReleaseConfirmed => await row.Where(e => e.ConfirmedQuantity >= q)
                .ExecuteUpdateAsync(s => s.SetProperty(e => e.ConfirmedQuantity, e => e.ConfirmedQuantity - q), ct),
            _ => throw new ArgumentOutOfRangeException(nameof(movement), movement, "Unknown inventory movement."),
        };
        return rows == 1;
    }

    private async Task<bool> MoveTicketAsync(Guid eventId, Guid ticketId, InventoryMovement movement, int q, CancellationToken ct)
    {
        var row = _db.TicketTypes.Where(t => t.Id == ticketId && t.EventId == eventId);
        var rows = movement switch
        {
            InventoryMovement.Reserve => await row
                .Where(t => t.AllocatedQuantity - t.ReservedQuantity - t.ConfirmedQuantity >= q)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.ReservedQuantity, t => t.ReservedQuantity + q), ct),
            InventoryMovement.ReleaseReservation => await row.Where(t => t.ReservedQuantity >= q)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.ReservedQuantity, t => t.ReservedQuantity - q), ct),
            InventoryMovement.Confirm => await row.Where(t => t.ReservedQuantity >= q)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(t => t.ReservedQuantity, t => t.ReservedQuantity - q)
                    .SetProperty(t => t.ConfirmedQuantity, t => t.ConfirmedQuantity + q), ct),
            InventoryMovement.ReleaseConfirmed => await row.Where(t => t.ConfirmedQuantity >= q)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.ConfirmedQuantity, t => t.ConfirmedQuantity - q), ct),
            _ => throw new ArgumentOutOfRangeException(nameof(movement), movement, "Unknown inventory movement."),
        };
        return rows == 1;
    }

    private async Task<bool> MoveSlotAsync(Guid eventId, Guid slotId, InventoryMovement movement, int q, CancellationToken ct)
    {
        var row = _db.EventSlots.Where(s => s.Id == slotId && s.EventId == eventId);
        var rows = movement switch
        {
            InventoryMovement.Reserve => await row
                .Where(s => s.Capacity - s.ReservedQuantity - s.ConfirmedQuantity >= q)
                .ExecuteUpdateAsync(u => u.SetProperty(s => s.ReservedQuantity, s => s.ReservedQuantity + q), ct),
            InventoryMovement.ReleaseReservation => await row.Where(s => s.ReservedQuantity >= q)
                .ExecuteUpdateAsync(u => u.SetProperty(s => s.ReservedQuantity, s => s.ReservedQuantity - q), ct),
            InventoryMovement.Confirm => await row.Where(s => s.ReservedQuantity >= q)
                .ExecuteUpdateAsync(u => u
                    .SetProperty(s => s.ReservedQuantity, s => s.ReservedQuantity - q)
                    .SetProperty(s => s.ConfirmedQuantity, s => s.ConfirmedQuantity + q), ct),
            InventoryMovement.ReleaseConfirmed => await row.Where(s => s.ConfirmedQuantity >= q)
                .ExecuteUpdateAsync(u => u.SetProperty(s => s.ConfirmedQuantity, s => s.ConfirmedQuantity - q), ct),
            _ => throw new ArgumentOutOfRangeException(nameof(movement), movement, "Unknown inventory movement."),
        };
        return rows == 1;
    }
}
