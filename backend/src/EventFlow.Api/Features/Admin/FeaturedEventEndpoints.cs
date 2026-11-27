using EventFlow.Api.Features.Events;
using EventFlow.Api.Infrastructure.Authorization;
using EventFlow.Application.Catalog;
using EventFlow.Application.Common;
using EventFlow.Domain.Catalog;
using FastEndpoints;

namespace EventFlow.Api.Features.Admin;

public sealed record FeaturedEventResponse(
    Guid EventId,
    string Slug,
    string Title,
    EventStatus Status,
    EventInstantResponse StartsAt,
    DateTimeOffset FeaturedAtUtc,
    bool IsListed)
{
    public static FeaturedEventResponse From(FeaturedEventView v) =>
        new(v.EventId, v.Slug, v.Title, v.Status, EventInstantResponse.From(v.StartsAt), v.FeaturedAtUtc, v.IsListed);
}

public sealed class FeaturedEventRequest
{
    public Guid EventId { get; set; }
}

public sealed class ListFeaturedEventsEndpoint : EndpointWithoutRequest<IReadOnlyList<FeaturedEventResponse>>
{
    private readonly IFeaturedEventService _featured;

    public ListFeaturedEventsEndpoint(IFeaturedEventService featured) => _featured = featured;

    public override void Configure()
    {
        Get("/admin/featured-events");
        Version(1);
        Policies(AuthorizationPolicies.Admin);
        Description(b => b.WithTags("Admin"));
        Summary(s =>
        {
            s.Summary = "List featured picks.";
            s.Description = "Newest first. isListed is false for picks the public list skips (no longer published, or over).";
        });
    }

    public override async Task HandleAsync(CancellationToken ct) =>
        await Send.OkAsync((await _featured.ListAsync(ct)).Select(FeaturedEventResponse.From).ToList(), ct);
}

public sealed class FeatureEventEndpoint : Endpoint<FeaturedEventRequest, FeaturedEventResponse>
{
    private readonly IFeaturedEventService _featured;
    private readonly ICurrentUser _currentUser;

    public FeatureEventEndpoint(IFeaturedEventService featured, ICurrentUser currentUser)
    {
        _featured = featured;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Put("/admin/featured-events/{eventId:guid}");
        Version(1);
        Policies(AuthorizationPolicies.Admin);
        Description(b => b
            .WithTags("Admin")
            .ProducesProblemDetails(StatusCodes.Status404NotFound)
            .ProducesProblemDetails(StatusCodes.Status409Conflict));
        Summary(s =>
        {
            s.Summary = "Feature an event.";
            s.Description =
                "Adds a published, not yet ended event to GET /events/featured. Repeating it changes nothing. " +
                "409 EVENT_NOT_FEATURABLE for drafts, unpublished, cancelled or ended events. Audited.";
        });
    }

    public override async Task HandleAsync(FeaturedEventRequest req, CancellationToken ct) =>
        await Send.OkAsync(FeaturedEventResponse.From(await _featured.FeatureAsync(req.EventId, _currentUser.RequireUserId(), ct)), ct);
}

public sealed class UnfeatureEventEndpoint : Endpoint<FeaturedEventRequest>
{
    private readonly IFeaturedEventService _featured;

    public UnfeatureEventEndpoint(IFeaturedEventService featured) => _featured = featured;

    public override void Configure()
    {
        Delete("/admin/featured-events/{eventId:guid}");
        Version(1);
        Policies(AuthorizationPolicies.Admin);
        Description(b => b.WithTags("Admin").Produces(StatusCodes.Status204NoContent));
        Summary(s =>
        {
            s.Summary = "Stop featuring an event.";
            s.Description = "204 whether or not it was featured. Audited when a pick is removed.";
        });
    }

    public override async Task HandleAsync(FeaturedEventRequest req, CancellationToken ct)
    {
        await _featured.UnfeatureAsync(req.EventId, ct);
        await Send.NoContentAsync(ct);
    }
}
