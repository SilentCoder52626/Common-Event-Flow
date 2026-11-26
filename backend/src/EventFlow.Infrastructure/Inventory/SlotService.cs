using EventFlow.Application.Catalog;
using EventFlow.Application.Common;
using EventFlow.Application.Inventory;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Inventory;
using EventFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EventFlow.Infrastructure.Inventory;

public sealed class SlotService : ISlotService
{
    private readonly AppDbContext _db;
    private readonly IEventAccessGuard _access;
    private readonly IAuditTrail _audit;
    private readonly CurrencyOptions _currencies;
    private readonly TimeProvider _clock;
    private readonly ILogger<SlotService> _logger;

    public SlotService(
        AppDbContext db, IEventAccessGuard access, IAuditTrail audit, IOptions<CurrencyOptions> currencies,
        TimeProvider clock, ILogger<SlotService> logger)
    {
        _db = db;
        _access = access;
        _audit = audit;
        _currencies = currencies.Value;
        _clock = clock;
        _logger = logger;
    }

    public async Task<IReadOnlyList<SlotView>> ListAsync(Guid organizerUserId, Guid eventId, CancellationToken cancellationToken)
    {
        await _access.EnsureAsync(organizerUserId, eventId, EventOperation.View, cancellationToken);
        var zone = await _db.Events.Where(e => e.Id == eventId).Select(e => e.TimeZoneId).SingleAsync(cancellationToken);
        var slots = await _db.EventSlots.AsNoTracking()
            .Where(s => s.EventId == eventId)
            .OrderBy(s => s.StartsAtUtc).ThenBy(s => s.Name)
            .ToListAsync(cancellationToken);
        return slots.Select(s => ToView(s, zone)).ToList();
    }

    public async Task<SlotView> CreateAsync(Guid organizerUserId, Guid eventId, SlotDetails details, CancellationToken cancellationToken)
    {
        await _access.EnsureAsync(organizerUserId, eventId, EventOperation.ManageInventory, cancellationToken);
        var evt = await LoadEventAsync(eventId, cancellationToken);

        var slot = EventSlot.Create(evt, details, await RulesAsync(eventId, excludingId: null, cancellationToken));
        _db.EventSlots.Add(slot);
        _audit.Record(AuditActions.SlotCreated, nameof(EventSlot), slot.Id, after: Snapshot(slot));
        await _db.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Slot {SlotId} created for event {EventId}", slot.Id, eventId);
        return ToView(slot, evt.TimeZoneId);
    }

    public async Task<SlotView> UpdateAsync(
        Guid organizerUserId, Guid eventId, Guid slotId, SlotDetails details, string? version, CancellationToken cancellationToken)
    {
        await _access.EnsureAsync(organizerUserId, eventId, EventOperation.ManageInventory, cancellationToken);

        if (!Guid.TryParseExact(version, "N", out var expected))
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "Send the version you last loaded.", ErrorType.Validation,
                new Dictionary<string, string[]> { ["version"] = ["Required: the slot's 'version' from your last read."] });
        }

        var evt = await LoadEventAsync(eventId, cancellationToken);
        var slot = await FindAsync(eventId, slotId, cancellationToken);
        if (slot.ConcurrencyStamp != expected)
        {
            throw StaleVersion();
        }
        _db.Entry(slot).Property(s => s.ConcurrencyStamp).OriginalValue = expected;

        var before = Snapshot(slot);
        slot.Update(evt, details, await RulesAsync(eventId, slotId, cancellationToken));
        RecordChanges(AuditActions.SlotUpdated, slot, before);
        return await SaveAsync(slot, evt.TimeZoneId, cancellationToken);
    }

    public async Task<SlotView> CloseAsync(Guid organizerUserId, Guid eventId, Guid slotId, CancellationToken cancellationToken)
    {
        await _access.EnsureAsync(organizerUserId, eventId, EventOperation.ManageInventory, cancellationToken);
        var evt = await LoadEventAsync(eventId, cancellationToken);
        var slot = await FindAsync(eventId, slotId, cancellationToken);

        var before = Snapshot(slot);
        slot.Close(evt);
        RecordChanges(AuditActions.SlotUpdated, slot, before);
        return await SaveAsync(slot, evt.TimeZoneId, cancellationToken);
    }

    public async Task<SlotView> CancelAsync(
        Guid organizerUserId, Guid eventId, Guid slotId, string? reason, CancellationToken cancellationToken)
    {
        await _access.EnsureAsync(organizerUserId, eventId, EventOperation.ManageInventory, cancellationToken);
        var evt = await LoadEventAsync(eventId, cancellationToken);
        var slot = await FindAsync(eventId, slotId, cancellationToken);

        var before = Snapshot(slot);
        slot.Cancel(evt, reason, _clock.GetUtcNow());
        // Attendees of the slot are notified in Phase 8 (FR-SLT-10).
        _audit.Record(AuditActions.SlotCancelled, nameof(EventSlot), slot.Id,
            before: new { status = before["status"] }, after: new { status = slot.Status, reason = slot.CancellationReason });
        return await SaveAsync(slot, evt.TimeZoneId, cancellationToken);
    }

    public async Task DeleteAsync(Guid organizerUserId, Guid eventId, Guid slotId, CancellationToken cancellationToken)
    {
        await _access.EnsureAsync(organizerUserId, eventId, EventOperation.ManageInventory, cancellationToken);
        var evt = await LoadEventAsync(eventId, cancellationToken);
        var slot = await FindAsync(eventId, slotId, cancellationToken);

        if (evt.HasBeenPublished)
        {
            throw new DomainException(
                ErrorCodes.SlotInUse,
                "This event has been published, so bookings may refer to this slot. Close or cancel it instead.",
                ErrorType.Conflict);
        }

        _db.EventSlots.Remove(slot);
        _audit.Record(AuditActions.SlotDeleted, nameof(EventSlot), slot.Id, before: Snapshot(slot));
        await _db.SaveChangesAsync(cancellationToken);
    }

    private async Task<SlotView> SaveAsync(EventSlot slot, string timeZoneId, CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw StaleVersion();
        }
        catch (DbUpdateException ex) when (InventoryConstraintViolation.Translate(ex) is { } tooLow)
        {
            throw tooLow;
        }
        return ToView(slot, timeZoneId);
    }

    private void RecordChanges(string action, EventSlot slot, Dictionary<string, object?> before)
    {
        var (changedBefore, changedAfter) = AuditDiff.Changes(before, Snapshot(slot));
        if (changedAfter is not null)
        {
            _audit.Record(action, nameof(EventSlot), slot.Id, changedBefore, changedAfter);
        }
    }

    private async Task<InventoryRules> RulesAsync(Guid eventId, Guid? excludingId, CancellationToken cancellationToken) =>
        new(_currencies.EffectiveCurrencies(), await EventCurrency.OfAsync(_db, eventId, excludingId, cancellationToken));

    private async Task<Event> LoadEventAsync(Guid eventId, CancellationToken cancellationToken) =>
        await _db.Events.AsNoTracking().SingleAsync(e => e.Id == eventId, cancellationToken);

    private async Task<EventSlot> FindAsync(Guid eventId, Guid slotId, CancellationToken cancellationToken) =>
        await _db.EventSlots.SingleOrDefaultAsync(s => s.Id == slotId && s.EventId == eventId, cancellationToken)
        ?? throw new DomainException(ErrorCodes.NotFound, "Slot not found.", ErrorType.NotFound);

    private static Dictionary<string, object?> Snapshot(EventSlot s) => new()
    {
        ["name"] = s.Name,
        ["startsAtUtc"] = s.StartsAtUtc,
        ["endsAtUtc"] = s.EndsAtUtc,
        ["capacity"] = s.Capacity,
        ["price"] = s.Price,
        ["currencyCode"] = s.CurrencyCode,
        ["minPerOrder"] = s.MinPerOrder,
        ["maxPerOrder"] = s.MaxPerOrder,
        ["salesStartAtUtc"] = s.SalesStartAtUtc,
        ["salesEndAtUtc"] = s.SalesEndAtUtc,
        ["status"] = s.Status,
    };

    private static SlotView ToView(EventSlot s, string zone) => new(
        s.Id, s.Name, s.Description, s.Room, s.HostName,
        EventMappings.Instant(s.StartsAtUtc, zone), EventMappings.Instant(s.EndsAtUtc, zone),
        s.Capacity, s.Price, s.CurrencyCode, s.MinPerOrder, s.MaxPerOrder,
        s.SalesStartAtUtc is { } a ? EventMappings.Instant(a, zone) : null,
        s.SalesEndAtUtc is { } b ? EventMappings.Instant(b, zone) : null,
        s.Status, s.CancellationReason, InventoryCountsView.From(s.Counts), s.ConcurrencyStamp.ToString("N"));

    private static DomainException StaleVersion() => new(
        ErrorCodes.StaleVersion,
        "This slot was changed since you opened it. Reload to see the latest version, then reapply your edit.",
        ErrorType.Conflict);
}
