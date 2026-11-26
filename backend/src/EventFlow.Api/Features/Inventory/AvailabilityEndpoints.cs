using EventFlow.Api.Features.Events;
using EventFlow.Application.Inventory;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Inventory;
using FastEndpoints;

namespace EventFlow.Api.Features.Inventory;

public sealed record EventAvailabilityResponse(
    Guid EventId,
    EventStatus Status,
    EventBookingState BookingState,
    bool IsBookable,
    EventInstantResponse? BookingOpensAt,
    EventInstantResponse BookingClosesAt,
    BookingModel BookingModel,
    int? PlacesLeft,
    IReadOnlyList<TicketAvailabilityResponse> Tickets,
    IReadOnlyList<SlotAvailabilityResponse> Slots,
    DateTimeOffset CheckedAtUtc)
{
    public static EventAvailabilityResponse From(EventAvailabilityView v) => new(
        v.EventId, v.Status, v.BookingState, v.IsBookable,
        EventInstantResponse.FromOptional(v.BookingOpensAt), EventInstantResponse.From(v.BookingClosesAt),
        v.BookingModel, v.PlacesLeft,
        v.Tickets.Select(t => new TicketAvailabilityResponse(
            t.Id, t.Name, t.Description, t.Price, t.CurrencyCode, t.IsFree, t.PlacesLeft, t.MinPerOrder, t.MaxPerOrder,
            EventInstantResponse.FromOptional(t.SalesStartAt), EventInstantResponse.FromOptional(t.SalesEndAt), t.SaleState)).ToList(),
        v.Slots.Select(s => new SlotAvailabilityResponse(
            s.Id, s.Name, s.Description, s.Room, s.HostName, EventInstantResponse.From(s.StartsAt), EventInstantResponse.From(s.EndsAt),
            s.Price, s.CurrencyCode, s.PlacesLeft, s.MinPerOrder, s.MaxPerOrder, s.SaleState, s.CancellationReason)).ToList(),
        v.CheckedAtUtc);
}

public sealed record TicketAvailabilityResponse(
    Guid Id,
    string Name,
    string? Description,
    decimal Price,
    string CurrencyCode,
    bool IsFree,
    int? PlacesLeft,
    int MinPerOrder,
    int MaxPerOrder,
    EventInstantResponse? SalesStartAt,
    EventInstantResponse? SalesEndAt,
    SaleState SaleState);

public sealed record SlotAvailabilityResponse(
    Guid Id,
    string Name,
    string? Description,
    string? Room,
    string? HostName,
    EventInstantResponse StartsAt,
    EventInstantResponse EndsAt,
    decimal? Price,
    string? CurrencyCode,
    int? PlacesLeft,
    int MinPerOrder,
    int MaxPerOrder,
    SaleState SaleState,
    string? CancellationReason);

/// <summary>Public: what can be booked right now and how many places are left.</summary>
public sealed class GetEventAvailabilityEndpoint : Endpoint<GetEventRequest, EventAvailabilityResponse>
{
    private readonly IEventAvailabilityService _availability;

    public GetEventAvailabilityEndpoint(IEventAvailabilityService availability) => _availability = availability;

    public override void Configure()
    {
        Get("/events/{eventId:guid}/availability");
        Version(1);
        AllowAnonymous();
        Description(b => b
            .WithTags("Events")
            .Produces<EventAvailabilityResponse>()
            .ProducesProblemDetails(StatusCodes.Status404NotFound));
        Summary(s =>
        {
            s.Summary = "Live availability of an event's tickets and time slots.";
            s.Description =
                "No sign-in needed. Places left are already limited by the event's overall capacity. A ticket or slot " +
                "can be bought only when its saleState is OnSale; isBookable says whether anything can be booked now. " +
                "Changes with every booking, so it is never cached. Drafts and unpublished events are 404.";
        });
    }

    public override async Task HandleAsync(GetEventRequest req, CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "no-store";
        await Send.OkAsync(EventAvailabilityResponse.From(await _availability.GetAsync(req.EventId, ct)), ct);
    }
}
