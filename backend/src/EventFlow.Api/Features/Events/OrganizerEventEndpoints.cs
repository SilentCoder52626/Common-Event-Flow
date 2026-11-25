using EventFlow.Application.Catalog;
using EventFlow.Application.Common;
using FastEndpoints;

namespace EventFlow.Api.Features.Events;

public sealed class CreateEventEndpoint : Endpoint<CreateEventRequest, OrganizerEventResponse>
{
    private readonly IOrganizerEventService _events;
    private readonly ICurrentUser _currentUser;

    public CreateEventEndpoint(IOrganizerEventService events, ICurrentUser currentUser)
    {
        _events = events;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Post("/organizer/events");
        Version(1);
        Description(b => b
            .WithTags("Organizer events")
            .Produces<OrganizerEventResponse>(StatusCodes.Status201Created)
            .ProducesProblemDetails(StatusCodes.Status400BadRequest));
        Summary(s =>
        {
            s.Summary = "Create a draft event.";
            s.Description =
                "Any signed-in user can organize (FR-ACC-09). Dates are local wall-clock times in timeZoneId " +
                "(e.g. \"2026-12-20T18:00\" with \"Asia/Kathmandu\"), never with an offset. The draft is private " +
                "until published.";
        });
    }

    public override async Task HandleAsync(CreateEventRequest req, CancellationToken ct)
    {
        var created = await _events.CreateDraftAsync(_currentUser.RequireUserId(), req.ToDetails(), ct);
        await Send.ResponseAsync(OrganizerEventResponse.From(created), StatusCodes.Status201Created, ct);
    }
}

public sealed class GetEventRequest
{
    public Guid EventId { get; set; }
}

public sealed class GetOrganizerEventEndpoint : Endpoint<GetEventRequest, OrganizerEventResponse>
{
    private readonly IOrganizerEventService _events;
    private readonly ICurrentUser _currentUser;

    public GetOrganizerEventEndpoint(IOrganizerEventService events, ICurrentUser currentUser)
    {
        _events = events;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Get("/organizer/events/{eventId:guid}");
        Version(1);
        Description(b => b
            .WithTags("Organizer events")
            .ProducesProblemDetails(StatusCodes.Status403Forbidden)
            .ProducesProblemDetails(StatusCodes.Status404NotFound));
        Summary(s =>
        {
            s.Summary = "Get one of my events, including drafts.";
            s.Description = "403 FORBIDDEN_EVENT_ACCESS if the event belongs to someone else.";
        });
    }

    public override async Task HandleAsync(GetEventRequest req, CancellationToken ct) =>
        await Send.OkAsync(OrganizerEventResponse.From(await _events.GetAsync(_currentUser.RequireUserId(), req.EventId, ct)), ct);
}

public sealed class ListMyEventsRequest
{
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}

public sealed class ListOrganizerEventsEndpoint : Endpoint<ListMyEventsRequest, PageResponse<OrganizerEventSummaryResponse>>
{
    private readonly IOrganizerEventService _events;
    private readonly ICurrentUser _currentUser;

    public ListOrganizerEventsEndpoint(IOrganizerEventService events, ICurrentUser currentUser)
    {
        _events = events;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Get("/organizer/events");
        Version(1);
        Description(b => b.WithTags("Organizer events"));
        Summary(s =>
        {
            s.Summary = "List my events.";
            s.Description = $"Soonest first. Query: page (from 1), pageSize (1-{PageRequest.MaxPageSize}, default 20).";
        });
    }

    public override async Task HandleAsync(ListMyEventsRequest req, CancellationToken ct)
    {
        var page = await _events.ListAsync(_currentUser.RequireUserId(), new PageRequest(req.Page, req.PageSize), ct);
        await Send.OkAsync(
            PageResponse.From(page, e => new OrganizerEventSummaryResponse(
                e.Id, e.Slug, e.Title, e.Status, e.Mode, e.CategoryName, e.TimeZoneId, EventInstantResponse.From(e.StartsAt))),
            ct);
    }
}

public sealed class SetEventLocationEndpoint : Endpoint<SetEventLocationRequest, OrganizerEventResponse>
{
    private readonly IOrganizerEventService _events;
    private readonly ICurrentUser _currentUser;

    public SetEventLocationEndpoint(IOrganizerEventService events, ICurrentUser currentUser)
    {
        _events = events;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Put("/organizer/events/{eventId:guid}/location");
        Version(1);
        Description(b => b
            .WithTags("Organizer events")
            .ProducesProblemDetails(StatusCodes.Status400BadRequest)
            .ProducesProblemDetails(StatusCodes.Status403Forbidden)
            .ProducesProblemDetails(StatusCodes.Status404NotFound));
        Summary(s =>
        {
            s.Summary = "Set where the event happens.";
            s.Description =
                "Replaces mode, venue and online access together. Physical: venue only. Online: online access only. " +
                "Hybrid: both. The join link and join instructions are private and never appear in public event views.";
        });
    }

    public override async Task HandleAsync(SetEventLocationRequest req, CancellationToken ct)
    {
        var updated = await _events.SetLocationAsync(
            _currentUser.RequireUserId(), req.EventId, req.Mode, req.Venue?.ToDetails(), req.Online?.ToDetails(), ct);
        await Send.OkAsync(OrganizerEventResponse.From(updated), ct);
    }
}

public sealed class UpdateEventEndpoint : Endpoint<UpdateEventRequest, OrganizerEventResponse>
{
    private readonly IOrganizerEventService _events;
    private readonly ICurrentUser _currentUser;

    public UpdateEventEndpoint(IOrganizerEventService events, ICurrentUser currentUser)
    {
        _events = events;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Put("/organizer/events/{eventId:guid}");
        Version(1);
        Description(b => b
            .WithTags("Organizer events")
            .ProducesProblemDetails(StatusCodes.Status400BadRequest)
            .ProducesProblemDetails(StatusCodes.Status403Forbidden)
            .ProducesProblemDetails(StatusCodes.Status404NotFound)
            .ProducesProblemDetails(StatusCodes.Status409Conflict)
            .ProducesProblemDetails(StatusCodes.Status422UnprocessableEntity));
        Summary(s =>
        {
            s.Summary = "Edit an event's details.";
            s.Description =
                "Replaces title, texts, category, format, times, booking window, capacity and booking setup (location has " +
                "its own endpoint). Include \"version\" from your last read: 409 STALE_VERSION if the event changed since. " +
                "After publishing, bookingModel, slotCapacityPolicy and timeZoneId are locked (422 EVENT_FIELD_LOCKED). " +
                "A changed start must be in the future.";
        });
    }

    public override async Task HandleAsync(UpdateEventRequest req, CancellationToken ct)
    {
        var updated = await _events.UpdateDetailsAsync(_currentUser.RequireUserId(), req.EventId, req.ToDetails(), req.Version, ct);
        await Send.OkAsync(OrganizerEventResponse.From(updated), ct);
    }
}
