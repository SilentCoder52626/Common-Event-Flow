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

public sealed class TicketTypeService : ITicketTypeService
{
    private readonly AppDbContext _db;
    private readonly IEventAccessGuard _access;
    private readonly IAuditTrail _audit;
    private readonly CurrencyOptions _currencies;
    private readonly ILogger<TicketTypeService> _logger;

    public TicketTypeService(
        AppDbContext db, IEventAccessGuard access, IAuditTrail audit, IOptions<CurrencyOptions> currencies,
        ILogger<TicketTypeService> logger)
    {
        _db = db;
        _access = access;
        _audit = audit;
        _currencies = currencies.Value;
        _logger = logger;
    }

    public async Task<IReadOnlyList<TicketTypeView>> ListAsync(Guid organizerUserId, Guid eventId, CancellationToken cancellationToken)
    {
        await _access.EnsureAsync(organizerUserId, eventId, EventOperation.View, cancellationToken);
        var zone = await _db.Events.Where(e => e.Id == eventId).Select(e => e.TimeZoneId).SingleAsync(cancellationToken);
        var tickets = await _db.TicketTypes.AsNoTracking()
            .Where(t => t.EventId == eventId)
            .OrderBy(t => t.SortOrder).ThenBy(t => t.CreatedAtUtc)
            .ToListAsync(cancellationToken);
        return tickets.Select(t => ToView(t, zone)).ToList();
    }

    public async Task<TicketTypeView> CreateAsync(
        Guid organizerUserId, Guid eventId, TicketDetails details, CancellationToken cancellationToken)
    {
        await _access.EnsureAsync(organizerUserId, eventId, EventOperation.ManageInventory, cancellationToken);
        var evt = await LoadEventAsync(eventId, cancellationToken);

        var sortOrders = await _db.TicketTypes.AsNoTracking()
            .Where(t => t.EventId == eventId)
            .Select(t => t.SortOrder)
            .ToListAsync(cancellationToken);

        var ticket = TicketType.Create(
            evt, details, Rules(await EventCurrency.OfAsync(_db, eventId, null, cancellationToken)),
            sortOrder: sortOrders.Count == 0 ? 0 : sortOrders.Max() + 1);

        _db.TicketTypes.Add(ticket);
        _audit.Record(AuditActions.TicketCreated, nameof(TicketType), ticket.Id, after: Snapshot(ticket));
        await _db.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Ticket type {TicketTypeId} created for event {EventId}", ticket.Id, eventId);
        return ToView(ticket, evt.TimeZoneId);
    }

    public async Task<TicketTypeView> UpdateAsync(
        Guid organizerUserId, Guid eventId, Guid ticketTypeId, TicketDetails details, string? version,
        CancellationToken cancellationToken)
    {
        await _access.EnsureAsync(organizerUserId, eventId, EventOperation.ManageInventory, cancellationToken);

        if (!Guid.TryParseExact(version, "N", out var expected))
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed, "Send the version you last loaded.", ErrorType.Validation,
                new Dictionary<string, string[]> { ["version"] = ["Required: the ticket's 'version' from your last read."] });
        }

        var evt = await LoadEventAsync(eventId, cancellationToken);
        var ticket = await FindAsync(eventId, ticketTypeId, cancellationToken);
        if (ticket.ConcurrencyStamp != expected)
        {
            throw StaleVersion();
        }
        _db.Entry(ticket).Property(t => t.ConcurrencyStamp).OriginalValue = expected;

        var otherCurrency = await EventCurrency.OfAsync(_db, eventId, ticketTypeId, cancellationToken);

        var before = Snapshot(ticket);
        ticket.Update(evt, details, Rules(otherCurrency));
        var (changedBefore, changedAfter) = AuditDiff.Changes(before, Snapshot(ticket));
        if (changedAfter is not null)
        {
            _audit.Record(AuditActions.TicketUpdated, nameof(TicketType), ticket.Id, changedBefore, changedAfter);
        }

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
        return ToView(ticket, evt.TimeZoneId);
    }

    public async Task DeleteAsync(Guid organizerUserId, Guid eventId, Guid ticketTypeId, CancellationToken cancellationToken)
    {
        await _access.EnsureAsync(organizerUserId, eventId, EventOperation.ManageInventory, cancellationToken);
        var evt = await LoadEventAsync(eventId, cancellationToken);
        var ticket = await FindAsync(eventId, ticketTypeId, cancellationToken);

        // Once an event has been public, bookings may refer to its tickets: retire, don't delete (PRD §15.5).
        if (evt.HasBeenPublished)
        {
            throw new DomainException(
                ErrorCodes.TicketInUse,
                "This event has been published, so bookings may refer to this ticket. Set its status to Inactive instead.",
                ErrorType.Conflict);
        }

        _db.TicketTypes.Remove(ticket);
        _audit.Record(AuditActions.TicketDeleted, nameof(TicketType), ticket.Id, before: Snapshot(ticket));
        await _db.SaveChangesAsync(cancellationToken);
    }

    private InventoryRules Rules(string? eventCurrency) => new(_currencies.EffectiveCurrencies(), eventCurrency);

    private async Task<Event> LoadEventAsync(Guid eventId, CancellationToken cancellationToken) =>
        await _db.Events.AsNoTracking().SingleAsync(e => e.Id == eventId, cancellationToken);

    /// <summary>Scoped to the event: another event's ticket id behaves like a missing one.</summary>
    private async Task<TicketType> FindAsync(Guid eventId, Guid ticketTypeId, CancellationToken cancellationToken) =>
        await _db.TicketTypes.SingleOrDefaultAsync(t => t.Id == ticketTypeId && t.EventId == eventId, cancellationToken)
        ?? throw new DomainException(ErrorCodes.NotFound, "Ticket type not found.", ErrorType.NotFound);

    private static Dictionary<string, object?> Snapshot(TicketType t) => new()
    {
        ["name"] = t.Name,
        ["price"] = t.Price,
        ["currencyCode"] = t.CurrencyCode,
        ["allocatedQuantity"] = t.AllocatedQuantity,
        ["minPerOrder"] = t.MinPerOrder,
        ["maxPerOrder"] = t.MaxPerOrder,
        ["salesStartAtUtc"] = t.SalesStartAtUtc,
        ["salesEndAtUtc"] = t.SalesEndAtUtc,
        ["status"] = t.Status,
        ["isComplimentary"] = t.IsComplimentary,
    };

    private static TicketTypeView ToView(TicketType t, string timeZoneId) => new(
        t.Id, t.Name, t.Description, t.Price, t.CurrencyCode, t.IsFree, t.IsComplimentary,
        t.AllocatedQuantity, t.MinPerOrder, t.MaxPerOrder,
        t.SalesStartAtUtc is { } s ? EventMappings.Instant(s, timeZoneId) : null,
        t.SalesEndAtUtc is { } e ? EventMappings.Instant(e, timeZoneId) : null,
        t.Status, t.SortOrder, InventoryCountsView.From(t.Counts), t.ConcurrencyStamp.ToString("N"));

    private static DomainException StaleVersion() => new(
        ErrorCodes.StaleVersion,
        "This ticket was changed since you opened it. Reload to see the latest version, then reapply your edit.",
        ErrorType.Conflict);
}
