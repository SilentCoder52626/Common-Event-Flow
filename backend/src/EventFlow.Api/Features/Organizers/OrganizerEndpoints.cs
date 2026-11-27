using EventFlow.Api.Features.Events;
using EventFlow.Application.Catalog;
using EventFlow.Application.Common;
using EventFlow.Application.Organizers;
using EventFlow.Domain.Common.Errors;
using FastEndpoints;

namespace EventFlow.Api.Features.Organizers;

public sealed class GetMyOrganizerProfileEndpoint : EndpointWithoutRequest<OwnOrganizerResponse>
{
    private readonly IOrganizerProfileService _profiles;
    private readonly ICurrentUser _currentUser;

    public GetMyOrganizerProfileEndpoint(IOrganizerProfileService profiles, ICurrentUser currentUser)
    {
        _profiles = profiles;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Get("/organizers/me");
        Version(1);
        Description(b => b.WithTags("Organizers").ProducesProblemDetails(StatusCodes.Status404NotFound));
        Summary(s =>
        {
            s.Summary = "Get my organizer profile.";
            s.Description = "404 ORGANIZER_PROFILE_NOT_FOUND until the profile is created with POST.";
        });
    }

    public override async Task HandleAsync(CancellationToken ct) =>
        await Send.OkAsync(OwnOrganizerResponse.From(await _profiles.GetMineAsync(_currentUser.RequireUserId(), ct)), ct);
}

public sealed class CreateMyOrganizerProfileEndpoint : Endpoint<OrganizerProfileRequest, OwnOrganizerResponse>
{
    private readonly IOrganizerProfileService _profiles;
    private readonly ICurrentUser _currentUser;

    public CreateMyOrganizerProfileEndpoint(IOrganizerProfileService profiles, ICurrentUser currentUser)
    {
        _profiles = profiles;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Post("/organizers/me");
        Version(1);
        Description(b => b
            .WithTags("Organizers")
            .Produces<OwnOrganizerResponse>(StatusCodes.Status201Created)
            .ProducesProblemDetails(StatusCodes.Status409Conflict));
        Summary(s =>
        {
            s.Summary = "Create my organizer profile.";
            s.Description =
                "Any signed-in user can create one (no approval needed). Every field is shown publicly. " +
                "URLs must be absolute http(s); the logo must be https. 409 ORGANIZER_PROFILE_EXISTS if one exists.";
        });
    }

    public override async Task HandleAsync(OrganizerProfileRequest req, CancellationToken ct)
    {
        var profile = await _profiles.CreateAsync(_currentUser.RequireUserId(), req.ToDetails(), ct);
        await Send.ResponseAsync(OwnOrganizerResponse.From(profile), StatusCodes.Status201Created, ct);
    }
}

public sealed class UpdateMyOrganizerProfileEndpoint : Endpoint<OrganizerProfileRequest, OwnOrganizerResponse>
{
    private readonly IOrganizerProfileService _profiles;
    private readonly ICurrentUser _currentUser;

    public UpdateMyOrganizerProfileEndpoint(IOrganizerProfileService profiles, ICurrentUser currentUser)
    {
        _profiles = profiles;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Put("/organizers/me");
        Version(1);
        Description(b => b.WithTags("Organizers").ProducesProblemDetails(StatusCodes.Status404NotFound));
        Summary(s =>
        {
            s.Summary = "Update my organizer profile.";
            s.Description = "Replaces all fields: omitted optional fields are cleared.";
        });
    }

    public override async Task HandleAsync(OrganizerProfileRequest req, CancellationToken ct)
    {
        var profile = await _profiles.UpdateAsync(_currentUser.RequireUserId(), req.ToDetails(), ct);
        await Send.OkAsync(OwnOrganizerResponse.From(profile), ct);
    }
}

public sealed class GetOrganizerRequest
{
    public Guid OrganizerId { get; set; }
}

public sealed class GetPublicOrganizerProfileEndpoint : Endpoint<GetOrganizerRequest, PublicOrganizerResponse>
{
    private readonly IOrganizerProfileService _profiles;

    public GetPublicOrganizerProfileEndpoint(IOrganizerProfileService profiles) => _profiles = profiles;

    public override void Configure()
    {
        Get("/organizers/{organizerId:guid}");
        Version(1);
        AllowAnonymous();
        Description(b => b.WithTags("Organizers").ProducesProblemDetails(StatusCodes.Status404NotFound));
        Summary(s =>
        {
            s.Summary = "Get an organizer's public profile.";
            s.Description = "Public; no sign-in needed. Contains only what the organizer published.";
        });
    }

    public override async Task HandleAsync(GetOrganizerRequest req, CancellationToken ct) =>
        await Send.OkAsync(PublicOrganizerResponse.From(await _profiles.GetPublicAsync(req.OrganizerId, ct)), ct);
}

public sealed class ListOrganizerEventsRequest
{
    public Guid OrganizerId { get; set; }

    /// <summary>upcoming (default) or past.</summary>
    public string? Period { get; set; }

    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;

    public OrganizerEventsPeriod ToPeriod() => Period?.Trim().ToLowerInvariant() switch
    {
        null or "" or "upcoming" => OrganizerEventsPeriod.Upcoming,
        "past" => OrganizerEventsPeriod.Past,
        _ => throw new DomainException(
            ErrorCodes.ValidationFailed,
            "The request has invalid filters.",
            ErrorType.Validation,
            new Dictionary<string, string[]> { ["period"] = ["Use upcoming or past."] }),
    };
}

/// <summary>Public: the events on an organizer's page.</summary>
public sealed class ListOrganizerEventsEndpoint : Endpoint<ListOrganizerEventsRequest, PageResponse<EventCardResponse>>
{
    private readonly IEventDiscoveryService _discovery;

    public ListOrganizerEventsEndpoint(IEventDiscoveryService discovery) => _discovery = discovery;

    public override void Configure()
    {
        Get("/organizers/{organizerId:guid}/events");
        Version(1);
        AllowAnonymous();
        Description(b => b
            .WithTags("Organizers")
            .ProducesProblemDetails(StatusCodes.Status400BadRequest)
            .ProducesProblemDetails(StatusCodes.Status404NotFound));
        Summary(s =>
        {
            s.Summary = "List an organizer's public events.";
            s.Description =
                "No sign-in needed. period=upcoming (default): published events not yet ended, soonest first. " +
                "period=past: ended events, most recent first. Same cards as GET /events. 404 when the organizer " +
                "has no public profile.";
        });
    }

    public override async Task HandleAsync(ListOrganizerEventsRequest req, CancellationToken ct)
    {
        var page = await _discovery.ListOrganizerEventsAsync(
            req.OrganizerId, req.ToPeriod(), new PageRequest(req.Page, req.PageSize), ct);
        await Send.OkAsync(PageResponse.From(page, EventCardResponse.From), ct);
    }
}
