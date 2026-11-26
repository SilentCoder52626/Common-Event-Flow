using EventFlow.Domain.Inventory;

namespace EventFlow.Application.Inventory;

/// <summary>
/// Compares stored inventory counters with what the ledger says they should be (PRD §12.3). A
/// system/admin check (no event-access guard); used by the admin monitor in Phase 9.5.
/// </summary>
public interface IInventoryReconciliation
{
    /// <summary>Every counter of the event (event, ticket types, slots) that disagrees with its ledger.</summary>
    Task<IReadOnlyList<InventoryMismatch>> CheckEventAsync(Guid eventId, CancellationToken cancellationToken);
}

public sealed record InventoryMismatch(
    InventoryScope Scope,
    Guid ItemId,
    int StoredReserved,
    int StoredConfirmed,
    int LedgerReserved,
    int LedgerConfirmed);
