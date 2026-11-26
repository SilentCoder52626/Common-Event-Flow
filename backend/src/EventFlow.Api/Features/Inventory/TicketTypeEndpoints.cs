using EventFlow.Api.Features.Events;
using EventFlow.Application.Common;
using EventFlow.Application.Inventory;
using EventFlow.Domain.Inventory;
using FastEndpoints;

namespace EventFlow.Api.Features.Inventory;

/// <summary>Ticket settings. Sale times are local wall-clock times in the event's time zone (no offset).</summary>
public class TicketTypeRequest
{
    public Guid EventId { get; set; }
    public string? Name { get; set; }
    public string? Description { get; set; }

    /// <summary>0 for a free ticket.</summary>
    public decimal? Price { get; set; }

    /// <summary>ISO 4217, e.g. "NPR". All tickets of an event share one currency.</summary>
    public string? CurrencyCode { get; set; }

    public int? AllocatedQuantity { get; set; }
    public int? MinPerOrder { get; set; }
    public int? MaxPerOrder { get; set; }

    /// <summary>Optional; when empty the event's booking window applies.</summary>
    public DateTime? SalesStartAtLocal { get; set; }

    public DateTime? SalesEndAtLocal { get; set; }

    /// <summary>Active (default), Paused, Hidden or Inactive.</summary>
    public TicketStatus? Status { get; set; } = TicketStatus.Active;

    public bool IsComplimentary { get; set; }

    public TicketDetails ToDetails() => new(
        Name, Description, Price, CurrencyCode, AllocatedQuantity, MinPerOrder, MaxPerOrder,
        SalesStartAtLocal, SalesEndAtLocal, Status, IsComplimentary);
}

public sealed class UpdateTicketTypeRequest : TicketTypeRequest
{
    public Guid TicketId { get; set; }

    /// <summary>The ticket's "version" from your last read.</summary>
    public string? Version { get; set; }
}

public sealed class TicketRequest
{
    public Guid EventId { get; set; }
    public Guid TicketId { get; set; }
}

/// <summary>
/// Live counters: places held by unpaid bookings (reserved), taken by confirmed bookings, and still
/// bookable (available; null when there is no limit).
/// </summary>
public sealed record InventoryCountsResponse(int Reserved, int Confirmed, int? Available)
{
    public static InventoryCountsResponse From(InventoryCountsView v) => new(v.Reserved, v.Confirmed, v.Available);
}

public sealed record TicketTypeResponse(
    Guid Id,
    string Name,
    string? Description,
    decimal Price,
    string CurrencyCode,
    bool IsFree,
    bool IsComplimentary,
    int AllocatedQuantity,
    int MinPerOrder,
    int MaxPerOrder,
    EventInstantResponse? SalesStartAt,
    EventInstantResponse? SalesEndAt,
    TicketStatus Status,
    int SortOrder,
    InventoryCountsResponse Inventory,
    string Version)
{
    public static TicketTypeResponse From(TicketTypeView t) => new(
        t.Id, t.Name, t.Description, t.Price, t.CurrencyCode, t.IsFree, t.IsComplimentary,
        t.AllocatedQuantity, t.MinPerOrder, t.MaxPerOrder,
        EventInstantResponse.FromOptional(t.SalesStartAt), EventInstantResponse.FromOptional(t.SalesEndAt),
        t.Status, t.SortOrder, InventoryCountsResponse.From(t.Inventory), t.Version);
}

public sealed class ListTicketTypesEndpoint : Endpoint<GetEventRequest, IReadOnlyList<TicketTypeResponse>>
{
    private readonly ITicketTypeService _tickets;
    private readonly ICurrentUser _currentUser;

    public ListTicketTypesEndpoint(ITicketTypeService tickets, ICurrentUser currentUser)
    {
        _tickets = tickets;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Get("/organizer/events/{eventId:guid}/tickets");
        Version(1);
        Description(b => b.WithTags("Organizer tickets & slots").ProducesProblemDetails(StatusCodes.Status403Forbidden));
        Summary(s => s.Summary = "List the event's ticket types, in display order.");
    }

    public override async Task HandleAsync(GetEventRequest req, CancellationToken ct) =>
        await Send.OkAsync((await _tickets.ListAsync(_currentUser.RequireUserId(), req.EventId, ct)).Select(TicketTypeResponse.From).ToList(), ct);
}

public sealed class CreateTicketTypeEndpoint : Endpoint<TicketTypeRequest, TicketTypeResponse>
{
    private readonly ITicketTypeService _tickets;
    private readonly ICurrentUser _currentUser;

    public CreateTicketTypeEndpoint(ITicketTypeService tickets, ICurrentUser currentUser)
    {
        _tickets = tickets;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Post("/organizer/events/{eventId:guid}/tickets");
        Version(1);
        Description(b => b
            .WithTags("Organizer tickets & slots")
            .Produces<TicketTypeResponse>(StatusCodes.Status201Created)
            .ProducesProblemDetails(StatusCodes.Status400BadRequest)
            .ProducesProblemDetails(StatusCodes.Status403Forbidden)
            .ProducesProblemDetails(StatusCodes.Status422UnprocessableEntity));
        Summary(s =>
        {
            s.Summary = "Add a ticket type, e.g. Early Bird or VIP.";
            s.Description =
                "Price 0 makes a free ticket. One currency per event; decimals follow the currency (NPR: 2). " +
                "422 TICKETS_NOT_USED if the event is booked by slot only.";
        });
    }

    public override async Task HandleAsync(TicketTypeRequest req, CancellationToken ct)
    {
        var created = await _tickets.CreateAsync(_currentUser.RequireUserId(), req.EventId, req.ToDetails(), ct);
        await Send.ResponseAsync(TicketTypeResponse.From(created), StatusCodes.Status201Created, ct);
    }
}

public sealed class UpdateTicketTypeEndpoint : Endpoint<UpdateTicketTypeRequest, TicketTypeResponse>
{
    private readonly ITicketTypeService _tickets;
    private readonly ICurrentUser _currentUser;

    public UpdateTicketTypeEndpoint(ITicketTypeService tickets, ICurrentUser currentUser)
    {
        _tickets = tickets;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Put("/organizer/events/{eventId:guid}/tickets/{ticketId:guid}");
        Version(1);
        Description(b => b
            .WithTags("Organizer tickets & slots")
            .ProducesProblemDetails(StatusCodes.Status400BadRequest)
            .ProducesProblemDetails(StatusCodes.Status409Conflict));
        Summary(s =>
        {
            s.Summary = "Edit a ticket type (including pausing or retiring it via status).";
            s.Description = "Include \"version\" from your last read: 409 STALE_VERSION if it changed since.";
        });
    }

    public override async Task HandleAsync(UpdateTicketTypeRequest req, CancellationToken ct) =>
        await Send.OkAsync(TicketTypeResponse.From(
            await _tickets.UpdateAsync(_currentUser.RequireUserId(), req.EventId, req.TicketId, req.ToDetails(), req.Version, ct)), ct);
}

public sealed class DeleteTicketTypeEndpoint : Endpoint<TicketRequest>
{
    private readonly ITicketTypeService _tickets;
    private readonly ICurrentUser _currentUser;

    public DeleteTicketTypeEndpoint(ITicketTypeService tickets, ICurrentUser currentUser)
    {
        _tickets = tickets;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Delete("/organizer/events/{eventId:guid}/tickets/{ticketId:guid}");
        Version(1);
        Description(b => b
            .WithTags("Organizer tickets & slots")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblemDetails(StatusCodes.Status409Conflict));
        Summary(s =>
        {
            s.Summary = "Delete a ticket type of an unpublished event.";
            s.Description = "Once the event has been published, 409 TICKET_IN_USE: set the status to Inactive instead.";
        });
    }

    public override async Task HandleAsync(TicketRequest req, CancellationToken ct)
    {
        await _tickets.DeleteAsync(_currentUser.RequireUserId(), req.EventId, req.TicketId, ct);
        await Send.NoContentAsync(ct);
    }
}
