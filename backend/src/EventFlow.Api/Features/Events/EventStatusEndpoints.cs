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

public sealed record MoneyTotalResponse(string CurrencyCode, decimal Amount);

public sealed record EventCancellationProgressResponse(
    bool EventCancelled,
    int BookingsRemaining,
    int BookingsCancelled,
    int RefundsInProgress,
    int RefundsSucceeded,
    int RefundsFailed,
    IReadOnlyList<MoneyTotalResponse> Refunded,
    int NeedsAttention);

/// <summary>How the cancellation of one of my events is going (PRD §13.6 step 8).</summary>
public sealed class EventCancellationProgressEndpoint : Endpoint<GetEventRequest, EventCancellationProgressResponse>
{
    private readonly EventFlow.Application.Bookings.IEventCancellationProcessor _processor;
    private readonly ICurrentUser _currentUser;

    public EventCancellationProgressEndpoint(EventFlow.Application.Bookings.IEventCancellationProcessor processor, ICurrentUser currentUser)
    {
        _processor = processor;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Get("/organizer/events/{eventId:guid}/cancellation");
        Version(1);
        Description(b => b.WithTags("Organizer events").ProducesProblemDetails(StatusCodes.Status403Forbidden));
        Summary(s =>
        {
            s.Summary = "How the cancellation of my event is going.";
            s.Description =
                "After cancelling, bookings are cancelled and refunded in full in the background. bookingsRemaining: still to do. " +
                "refunds*: refunds started by the cancellation; refunded: the total returned so far. needsAttention: failed refunds and " +
                "payments under dispute, which an administrator settles. eventCancelled false: nothing to report.";
        });
    }

    public override async Task HandleAsync(GetEventRequest req, CancellationToken ct)
    {
        var p = await _processor.ProgressAsync(_currentUser.RequireUserId(), req.EventId, ct);
        await Send.OkAsync(new EventCancellationProgressResponse(
            p.EventCancelled, p.BookingsRemaining, p.BookingsCancelled, p.RefundsInProgress, p.RefundsSucceeded, p.RefundsFailed,
            p.Refunded.Select(m => new MoneyTotalResponse(m.CurrencyCode, m.Amount)).ToList(), p.NeedsAttention), ct);
    }
}
