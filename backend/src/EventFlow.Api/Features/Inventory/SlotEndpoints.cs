using EventFlow.Api.Features.Events;
using EventFlow.Application.Common;
using EventFlow.Application.Inventory;
using EventFlow.Domain.Inventory;
using FastEndpoints;

namespace EventFlow.Api.Features.Inventory;

/// <summary>Slot settings. Times are local wall-clock times in the event's time zone (no offset).</summary>
public class SlotRequest
{
    public Guid EventId { get; set; }
    public string? Name { get; set; }
    public string? Description { get; set; }

    /// <summary>Room or place within the venue, e.g. "Hall B".</summary>
    public string? Room { get; set; }

    /// <summary>Who runs the session, e.g. a trainer.</summary>
    public string? HostName { get; set; }

    /// <summary>Must lie within the event's start and end.</summary>
    public DateTime? StartsAtLocal { get; set; }

    public DateTime? EndsAtLocal { get; set; }
    public int? Capacity { get; set; }

    /// <summary>Slot-only events: the slot's price (0 = free). Ticket-and-slot events: leave empty.</summary>
    public decimal? Price { get; set; }

    public string? CurrencyCode { get; set; }
    public int? MinPerOrder { get; set; }
    public int? MaxPerOrder { get; set; }

    /// <summary>Optional; when empty the event's booking window applies.</summary>
    public DateTime? SalesStartAtLocal { get; set; }

    public DateTime? SalesEndAtLocal { get; set; }

    /// <summary>Open (default) or Closed. Use the cancel endpoint to cancel.</summary>
    public SlotStatus? Status { get; set; } = SlotStatus.Open;

    public SlotDetails ToDetails() => new(
        Name, Description, Room, HostName, StartsAtLocal, EndsAtLocal, Capacity, Price, CurrencyCode,
        MinPerOrder, MaxPerOrder, SalesStartAtLocal, SalesEndAtLocal, Status);
}

public sealed class UpdateSlotRequest : SlotRequest
{
    public Guid SlotId { get; set; }

    /// <summary>The slot's "version" from your last read.</summary>
    public string? Version { get; set; }
}

public sealed class SlotRouteRequest
{
    public Guid EventId { get; set; }
    public Guid SlotId { get; set; }
}

public sealed class CancelSlotRequest
{
    public Guid EventId { get; set; }
    public Guid SlotId { get; set; }

    /// <summary>10-500 characters; attendees will see it.</summary>
    public string? Reason { get; set; }
}

public sealed record SlotResponse(
    Guid Id,
    string Name,
    string? Description,
    string? Room,
    string? HostName,
    EventInstantResponse StartsAt,
    EventInstantResponse EndsAt,
    int Capacity,
    decimal? Price,
    string? CurrencyCode,
    int MinPerOrder,
    int MaxPerOrder,
    EventInstantResponse? SalesStartAt,
    EventInstantResponse? SalesEndAt,
    SlotStatus Status,
    string? CancellationReason,
    InventoryCountsResponse Inventory,
    string Version)
{
    public static SlotResponse From(SlotView s) => new(
        s.Id, s.Name, s.Description, s.Room, s.HostName,
        EventInstantResponse.From(s.StartsAt), EventInstantResponse.From(s.EndsAt),
        s.Capacity, s.Price, s.CurrencyCode, s.MinPerOrder, s.MaxPerOrder,
        EventInstantResponse.FromOptional(s.SalesStartAt), EventInstantResponse.FromOptional(s.SalesEndAt),
        s.Status, s.CancellationReason, InventoryCountsResponse.From(s.Inventory), s.Version);
}

public sealed class ListSlotsEndpoint : Endpoint<GetEventRequest, IReadOnlyList<SlotResponse>>
{
    private readonly ISlotService _slots;
    private readonly ICurrentUser _currentUser;

    public ListSlotsEndpoint(ISlotService slots, ICurrentUser currentUser)
    {
        _slots = slots;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Get("/organizer/events/{eventId:guid}/slots");
        Version(1);
        Description(b => b.WithTags("Organizer tickets & slots").ProducesProblemDetails(StatusCodes.Status403Forbidden));
        Summary(s => s.Summary = "List the event's time slots in schedule order.");
    }

    public override async Task HandleAsync(GetEventRequest req, CancellationToken ct) =>
        await Send.OkAsync((await _slots.ListAsync(_currentUser.RequireUserId(), req.EventId, ct)).Select(SlotResponse.From).ToList(), ct);
}

public sealed class CreateSlotEndpoint : Endpoint<SlotRequest, SlotResponse>
{
    private readonly ISlotService _slots;
    private readonly ICurrentUser _currentUser;

    public CreateSlotEndpoint(ISlotService slots, ICurrentUser currentUser)
    {
        _slots = slots;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Post("/organizer/events/{eventId:guid}/slots");
        Version(1);
        Description(b => b
            .WithTags("Organizer tickets & slots")
            .Produces<SlotResponse>(StatusCodes.Status201Created)
            .ProducesProblemDetails(StatusCodes.Status400BadRequest)
            .ProducesProblemDetails(StatusCodes.Status403Forbidden)
            .ProducesProblemDetails(StatusCodes.Status422UnprocessableEntity));
        Summary(s =>
        {
            s.Summary = "Add a time slot or session, e.g. \"Workshop A, 10:00-12:00\".";
            s.Description =
                "The slot must lie within the event. Slot-only events give each slot a price; in events with tickets " +
                "and slots the ticket sets the price. 422 SLOTS_NOT_USED if the event is booked by ticket only.";
        });
    }

    public override async Task HandleAsync(SlotRequest req, CancellationToken ct)
    {
        var created = await _slots.CreateAsync(_currentUser.RequireUserId(), req.EventId, req.ToDetails(), ct);
        await Send.ResponseAsync(SlotResponse.From(created), StatusCodes.Status201Created, ct);
    }
}

public sealed class UpdateSlotEndpoint : Endpoint<UpdateSlotRequest, SlotResponse>
{
    private readonly ISlotService _slots;
    private readonly ICurrentUser _currentUser;

    public UpdateSlotEndpoint(ISlotService slots, ICurrentUser currentUser)
    {
        _slots = slots;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Put("/organizer/events/{eventId:guid}/slots/{slotId:guid}");
        Version(1);
        Description(b => b
            .WithTags("Organizer tickets & slots")
            .ProducesProblemDetails(StatusCodes.Status400BadRequest)
            .ProducesProblemDetails(StatusCodes.Status409Conflict));
        Summary(s =>
        {
            s.Summary = "Edit a slot (including reopening a closed one via status).";
            s.Description = "Include \"version\" from your last read: 409 STALE_VERSION if it changed since.";
        });
    }

    public override async Task HandleAsync(UpdateSlotRequest req, CancellationToken ct) =>
        await Send.OkAsync(SlotResponse.From(
            await _slots.UpdateAsync(_currentUser.RequireUserId(), req.EventId, req.SlotId, req.ToDetails(), req.Version, ct)), ct);
}

public sealed class CloseSlotEndpoint : Endpoint<SlotRouteRequest, SlotResponse>
{
    private readonly ISlotService _slots;
    private readonly ICurrentUser _currentUser;

    public CloseSlotEndpoint(ISlotService slots, ICurrentUser currentUser)
    {
        _slots = slots;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Post("/organizer/events/{eventId:guid}/slots/{slotId:guid}/close");
        Version(1);
        Description(b => b.WithTags("Organizer tickets & slots").ProducesProblemDetails(StatusCodes.Status409Conflict));
        Summary(s => s.Summary = "Stop new bookings for a slot; existing bookings stay valid.");
    }

    public override async Task HandleAsync(SlotRouteRequest req, CancellationToken ct) =>
        await Send.OkAsync(SlotResponse.From(await _slots.CloseAsync(_currentUser.RequireUserId(), req.EventId, req.SlotId, ct)), ct);
}

public sealed class CancelSlotEndpoint : Endpoint<CancelSlotRequest, SlotResponse>
{
    private readonly ISlotService _slots;
    private readonly ICurrentUser _currentUser;

    public CancelSlotEndpoint(ISlotService slots, ICurrentUser currentUser)
    {
        _slots = slots;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Post("/organizer/events/{eventId:guid}/slots/{slotId:guid}/cancel");
        Version(1);
        Description(b => b
            .WithTags("Organizer tickets & slots")
            .ProducesProblemDetails(StatusCodes.Status400BadRequest)
            .ProducesProblemDetails(StatusCodes.Status409Conflict));
        Summary(s =>
        {
            s.Summary = "Cancel a slot for good, with a reason attendees will see.";
            s.Description = "Final: a cancelled slot cannot be reopened or edited.";
        });
    }

    public override async Task HandleAsync(CancelSlotRequest req, CancellationToken ct) =>
        await Send.OkAsync(SlotResponse.From(
            await _slots.CancelAsync(_currentUser.RequireUserId(), req.EventId, req.SlotId, req.Reason, ct)), ct);
}

public sealed class DeleteSlotEndpoint : Endpoint<SlotRouteRequest>
{
    private readonly ISlotService _slots;
    private readonly ICurrentUser _currentUser;

    public DeleteSlotEndpoint(ISlotService slots, ICurrentUser currentUser)
    {
        _slots = slots;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Delete("/organizer/events/{eventId:guid}/slots/{slotId:guid}");
        Version(1);
        Description(b => b
            .WithTags("Organizer tickets & slots")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblemDetails(StatusCodes.Status409Conflict));
        Summary(s =>
        {
            s.Summary = "Delete a slot of an unpublished event.";
            s.Description = "Once the event has been published, 409 SLOT_IN_USE: close or cancel it instead.";
        });
    }

    public override async Task HandleAsync(SlotRouteRequest req, CancellationToken ct)
    {
        await _slots.DeleteAsync(_currentUser.RequireUserId(), req.EventId, req.SlotId, ct);
        await Send.NoContentAsync(ct);
    }
}
