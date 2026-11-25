using EventFlow.Application.Catalog;
using EventFlow.Application.Common;
using FastEndpoints;

namespace EventFlow.Api.Features.Events;

public sealed class GetEventPolicyEndpoint : Endpoint<GetEventRequest, EventPolicyResponse>
{
    private readonly IEventPolicyService _policies;
    private readonly ICurrentUser _currentUser;

    public GetEventPolicyEndpoint(IEventPolicyService policies, ICurrentUser currentUser)
    {
        _policies = policies;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Get("/organizer/events/{eventId:guid}/policy");
        Version(1);
        Description(b => b.WithTags("Organizer events").ProducesProblemDetails(StatusCodes.Status403Forbidden));
        Summary(s => s.Summary = "Get the event's current cancellation and refund policy.");
    }

    public override async Task HandleAsync(GetEventRequest req, CancellationToken ct) =>
        await Send.OkAsync(EventPolicyResponse.From(await _policies.GetAsync(_currentUser.RequireUserId(), req.EventId, ct)), ct);
}

public sealed class UpdateEventPolicyEndpoint : Endpoint<UpdatePolicyRequest, EventPolicyResponse>
{
    private readonly IEventPolicyService _policies;
    private readonly ICurrentUser _currentUser;

    public UpdateEventPolicyEndpoint(IEventPolicyService policies, ICurrentUser currentUser)
    {
        _policies = policies;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Put("/organizer/events/{eventId:guid}/policy");
        Version(1);
        Description(b => b
            .WithTags("Organizer events")
            .ProducesProblemDetails(StatusCodes.Status400BadRequest)
            .ProducesProblemDetails(StatusCodes.Status403Forbidden)
            .ProducesProblemDetails(StatusCodes.Status409Conflict));
        Summary(s =>
        {
            s.Summary = "Change the event's cancellation and refund policy.";
            s.Description =
                "Creates the next policy version; earlier versions are kept, and bookings keep the version they were made " +
                "under. Include \"version\" (the current policy version): 409 STALE_VERSION if it changed since.";
        });
    }

    public override async Task HandleAsync(UpdatePolicyRequest req, CancellationToken ct) =>
        await Send.OkAsync(EventPolicyResponse.From(
            await _policies.UpdateAsync(_currentUser.RequireUserId(), req.EventId, req.Version, req.ToDetails(), ct)), ct);
}
