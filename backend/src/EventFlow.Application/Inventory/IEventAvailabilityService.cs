using EventFlow.Application.Catalog;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Inventory;

namespace EventFlow.Application.Inventory;

/// <summary>
/// Public, live availability of an event's tickets and slots (Phase 3.8). Only events the public can
/// see (published, or cancelled/completed after publishing); anything else is "not found".
/// </summary>
public interface IEventAvailabilityService
{
    Task<EventAvailabilityView> GetAsync(Guid eventId, CancellationToken cancellationToken);
}

public sealed record EventAvailabilityView(
    Guid EventId,
    EventStatus Status,
    EventBookingState BookingState,
    bool IsBookable,
    EventInstant? BookingOpensAt,
    EventInstant BookingClosesAt,
    BookingModel BookingModel,
    int? PlacesLeft,
    IReadOnlyList<TicketAvailabilityView> Tickets,
    IReadOnlyList<SlotAvailabilityView> Slots,
    DateTimeOffset CheckedAtUtc);

public sealed record TicketAvailabilityView(
    Guid Id,
    string Name,
    string? Description,
    decimal Price,
    string CurrencyCode,
    bool IsFree,
    int? PlacesLeft,
    int MinPerOrder,
    int MaxPerOrder,
    EventInstant? SalesStartAt,
    EventInstant? SalesEndAt,
    SaleState SaleState);

public sealed record SlotAvailabilityView(
    Guid Id,
    string Name,
    string? Description,
    string? Room,
    string? HostName,
    EventInstant StartsAt,
    EventInstant EndsAt,
    decimal? Price,
    string? CurrencyCode,
    int? PlacesLeft,
    int MinPerOrder,
    int MaxPerOrder,
    SaleState SaleState,
    string? CancellationReason);
