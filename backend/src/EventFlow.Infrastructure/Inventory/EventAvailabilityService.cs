using EventFlow.Application.Catalog;
using EventFlow.Application.Inventory;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Inventory;
using EventFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EventFlow.Infrastructure.Inventory;

public sealed class EventAvailabilityService : IEventAvailabilityService
{
    private static readonly EventStatus[] PublicStatuses = [EventStatus.Published, EventStatus.Cancelled, EventStatus.Completed];

    private readonly AppDbContext _db;
    private readonly TimeProvider _clock;

    public EventAvailabilityService(AppDbContext db, TimeProvider clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<EventAvailabilityView> GetAsync(Guid eventId, CancellationToken cancellationToken)
    {
        // Drafts, unpublished and suspended events answer exactly like unknown ids, so their existence does not leak.
        var evt = await _db.Events.AsNoTracking()
            .SingleOrDefaultAsync(
                e => e.Id == eventId && PublicStatuses.Contains(e.Status) && e.PublishedAtUtc != null && e.Moderation != EventModeration.Suspended,
                cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "Event not found.", ErrorType.NotFound);
        var tickets = await _db.TicketTypes.AsNoTracking()
            .Where(t => t.EventId == eventId && t.Status != TicketStatus.Hidden && t.Status != TicketStatus.Inactive)
            .OrderBy(t => t.SortOrder)
            .ToListAsync(cancellationToken);
        var slots = await _db.EventSlots.AsNoTracking()
            .Where(s => s.EventId == eventId)
            .OrderBy(s => s.StartsAtUtc).ThenBy(s => s.Name)
            .ToListAsync(cancellationToken);

        var now = _clock.GetUtcNow();
        var snapshot = InventorySnapshot.From(evt, tickets, slots);
        var zone = evt.TimeZoneId;
        EventInstant At(DateTimeOffset utc) => EventMappings.Instant(utc, zone);
        EventInstant? Maybe(DateTimeOffset? utc) => utc is { } u ? At(u) : null;

        var ticketViews = tickets.Select(t =>
        {
            var left = CapacityCalculator.AvailableForTicket(snapshot, t.Id);
            return new TicketAvailabilityView(
                t.Id, t.Name, t.Description, t.Price, t.CurrencyCode, t.IsFree, left, t.MinPerOrder, t.MaxPerOrder,
                Maybe(t.SalesStartAtUtc), Maybe(t.SalesEndAtUtc), Bookability.ForTicket(evt, t, left, now));
        }).ToList();
        var slotViews = slots.Select(s =>
        {
            var left = CapacityCalculator.AvailableForSlot(snapshot, s.Id);
            return new SlotAvailabilityView(
                s.Id, s.Name, s.Description, s.Room, s.HostName, At(s.StartsAtUtc), At(s.EndsAtUtc), s.Price, s.CurrencyCode,
                left, s.MinPerOrder, s.MaxPerOrder, Bookability.ForSlot(evt, s, left, now), s.CancellationReason);
        }).ToList();

        var state = Bookability.ForEvent(evt, now);
        var ticketOnSale = ticketViews.Any(t => t.SaleState == SaleState.OnSale);
        var slotOnSale = slotViews.Any(s => s.SaleState == SaleState.OnSale);
        var bookable = state == EventBookingState.Open && evt.BookingModel switch
        {
            BookingModel.TicketsOnly => ticketOnSale,
            BookingModel.SlotsOnly => slotOnSale,
            _ => ticketOnSale && slotOnSale,
        };
        var (opens, closes) = Bookability.EventWindow(evt);

        return new EventAvailabilityView(
            evt.Id, evt.Status, state, bookable,
            opens == DateTimeOffset.MaxValue ? null : At(opens), At(closes),
            evt.BookingModel,
            CapacityCalculator.EventCapacityApplies(snapshot) ? Math.Max(0, snapshot.Event.Available ?? 0) : null,
            ticketViews, slotViews, now);
    }
}
