using EventFlow.Application.Inventory;
using EventFlow.Domain.Inventory;
using EventFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace EventFlow.Infrastructure.Inventory;

public sealed class InventoryReconciliation : IInventoryReconciliation
{
    private readonly AppDbContext _db;
    private readonly ILogger<InventoryReconciliation> _logger;

    public InventoryReconciliation(AppDbContext db, ILogger<InventoryReconciliation> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task<IReadOnlyList<InventoryMismatch>> CheckEventAsync(Guid eventId, CancellationToken cancellationToken)
    {
        // Stored counters of every unit of the event.
        var stored = new Dictionary<(InventoryScope, Guid), (int Reserved, int Confirmed)>();
        var evt = await _db.Events.AsNoTracking().Where(e => e.Id == eventId)
            .Select(e => new { e.ReservedQuantity, e.ConfirmedQuantity }).SingleOrDefaultAsync(cancellationToken);
        if (evt is null)
        {
            return [];
        }
        stored[(InventoryScope.Event, eventId)] = (evt.ReservedQuantity, evt.ConfirmedQuantity);

        foreach (var t in await _db.TicketTypes.AsNoTracking().Where(t => t.EventId == eventId)
                     .Select(t => new { t.Id, t.ReservedQuantity, t.ConfirmedQuantity }).ToListAsync(cancellationToken))
        {
            stored[(InventoryScope.TicketType, t.Id)] = (t.ReservedQuantity, t.ConfirmedQuantity);
        }
        foreach (var s in await _db.EventSlots.AsNoTracking().Where(s => s.EventId == eventId)
                     .Select(s => new { s.Id, s.ReservedQuantity, s.ConfirmedQuantity }).ToListAsync(cancellationToken))
        {
            stored[(InventoryScope.Slot, s.Id)] = (s.ReservedQuantity, s.ConfirmedQuantity);
        }

        // What the ledger implies, summed in the database per unit and movement.
        var movements = await _db.InventoryLedger.AsNoTracking()
            .Where(l => l.EventId == eventId)
            .GroupBy(l => new { l.Scope, l.TicketTypeId, l.EventSlotId, l.Movement })
            .Select(g => new { g.Key.Scope, g.Key.TicketTypeId, g.Key.EventSlotId, g.Key.Movement, Quantity = g.Sum(l => l.Quantity) })
            .ToListAsync(cancellationToken);
        var fromLedger = InventoryLedger.Sum(movements.Select(m => (
            m.Scope,
            m.Scope switch
            {
                InventoryScope.TicketType => m.TicketTypeId!.Value,
                InventoryScope.Slot => m.EventSlotId!.Value,
                _ => eventId,
            },
            m.Movement,
            m.Quantity)));

        var mismatches = stored.Keys.Union(fromLedger.Keys)
            .Select(key =>
            {
                var s = stored.GetValueOrDefault(key);
                var l = fromLedger.GetValueOrDefault(key);
                return s == l ? null : new InventoryMismatch(key.Item1, key.Item2, s.Reserved, s.Confirmed, l.Reserved, l.Confirmed);
            })
            .OfType<InventoryMismatch>()
            .ToList();

        if (mismatches.Count > 0)
        {
            _logger.LogWarning("Inventory of event {EventId} disagrees with its ledger for {Count} unit(s)", eventId, mismatches.Count);
        }
        return mismatches;
    }
}
