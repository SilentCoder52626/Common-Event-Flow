using EventFlow.Application.Catalog;
using EventFlow.Application.Common;
using FastEndpoints;

namespace EventFlow.Api.Features.Events;

/// <summary>Shared shape of the status-change endpoints (no body except cancel's reason).</summary>
public abstract class EventStatusEndpoint<TRequest> : Endpoint<TRequest, OrganizerEventResponse>
    where TRequest : notnull
{
    protected EventStatusEndpoint(IOrganizerEventService events, ICurrentUser currentUser)
    {
        Events = events;
        CurrentUser = currentUser;
    }

    protected IOrganizerEventService Events { get; }

    protected ICurrentUser CurrentUser { get; }

    protected void ConfigureRoute(string action, string summary, string description)
    {
        Post($"/organizer/events/{{eventId:guid}}/{action}");
        Version(1);
        Description(b => b
            .WithTags("Organizer events")
            .ProducesProblemDetails(StatusCodes.Status403Forbidden)
            .ProducesProblemDetails(StatusCodes.Status404NotFound)
            .ProducesProblemDetails(StatusCodes.Status409Conflict)
            .ProducesProblemDetails(StatusCodes.Status422UnprocessableEntity));
        Summary(s =>
        {
            s.Summary = summary;
            s.Description = description + " 409 INVALID_STATUS_TRANSITION if the event's current status does not allow it.";
        });
    }
}

public sealed class PublishEventEndpoint : EventStatusEndpoint<GetEventRequest>
{
    public PublishEventEndpoint(IOrganizerEventService events, ICurrentUser currentUser) : base(events, currentUser) { }

    public override void Configure() => ConfigureRoute(
        "publish",
        "Publish the event.",
        "Makes a draft or unpublished event public. 422 EVENT_NOT_PUBLISHABLE lists every blocker under errors.publish " +
        "(missing venue or join link, no organizer profile, inactive category, start in the past, booking already closed).");

    public override async Task HandleAsync(GetEventRequest req, CancellationToken ct) =>
        await Send.OkAsync(OrganizerEventResponse.From(await Events.PublishAsync(CurrentUser.RequireUserId(), req.EventId, ct)), ct);
}

public sealed class UnpublishEventEndpoint : EventStatusEndpoint<GetEventRequest>
{
    public UnpublishEventEndpoint(IOrganizerEventService events, ICurrentUser currentUser) : base(events, currentUser) { }

    public override void Configure() => ConfigureRoute(
        "unpublish",
        "Unpublish the event.",
        "Hides a published event from listings; it can be published again. Existing bookings stay valid.");

    public override async Task HandleAsync(GetEventRequest req, CancellationToken ct) =>
        await Send.OkAsync(OrganizerEventResponse.From(await Events.UnpublishAsync(CurrentUser.RequireUserId(), req.EventId, ct)), ct);
}

public sealed class CancelEventEndpoint : EventStatusEndpoint<CancelEventRequest>
{
    public CancelEventEndpoint(IOrganizerEventService events, ICurrentUser currentUser) : base(events, currentUser) { }

    public override void Configure() => ConfigureRoute(
        "cancel",
        "Cancel the event.",
        "Final: a cancelled event cannot be published or edited again. Body: { \"reason\": \"…\" } (10-500 characters, " +
        "shown to attendees).");

    public override async Task HandleAsync(CancelEventRequest req, CancellationToken ct) =>
        await Send.OkAsync(OrganizerEventResponse.From(await Events.CancelAsync(CurrentUser.RequireUserId(), req.EventId, req.Reason, ct)), ct);
}

public sealed class CompleteEventEndpoint : EventStatusEndpoint<GetEventRequest>
{
    public CompleteEventEndpoint(IOrganizerEventService events, ICurrentUser currentUser) : base(events, currentUser) { }

    public override void Configure() => ConfigureRoute(
        "complete",
        "Mark the event completed.",
        "Only after the event has ended. Final.");

    public override async Task HandleAsync(GetEventRequest req, CancellationToken ct) =>
        await Send.OkAsync(OrganizerEventResponse.From(await Events.CompleteAsync(CurrentUser.RequireUserId(), req.EventId, ct)), ct);
}
