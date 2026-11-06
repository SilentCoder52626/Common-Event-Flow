using EventFlow.Application.Common;
using EventFlow.Application.Identity;
using FastEndpoints;

namespace EventFlow.Api.Features.Users;

public sealed record SessionResponse(
    Guid Id,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset LastUsedAtUtc,
    DateTimeOffset ExpiresAtUtc,
    string? UserAgent,
    string? IpAddress,
    bool IsCurrent);

public sealed class ListSessionsEndpoint : EndpointWithoutRequest<IReadOnlyList<SessionResponse>>
{
    private readonly ISessionService _sessions;
    private readonly ICurrentUser _currentUser;

    public ListSessionsEndpoint(ISessionService sessions, ICurrentUser currentUser)
    {
        _sessions = sessions;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Get("/users/me/sessions");
        Version(1);
        Description(b => b.WithTags("Users"));
        Summary(s =>
        {
            s.Summary = "List my active sessions.";
            s.Description = "Devices currently signed in to this account, most recently used first. `isCurrent` marks this device.";
        });
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var userId = _currentUser.UserId ?? throw new InvalidOperationException("Authenticated request without a user id.");
        var sessions = await _sessions.ListActiveAsync(userId, _currentUser.SessionId, ct);

        await Send.OkAsync(
            sessions.Select(s => new SessionResponse(
                s.Id, s.CreatedAtUtc, s.LastUsedAtUtc, s.ExpiresAtUtc, s.UserAgent, s.IpAddress, s.IsCurrent)).ToList(),
            ct);
    }
}

public sealed class RevokeSessionRequest
{
    public Guid SessionId { get; set; }
}

public sealed class RevokeSessionEndpoint : Endpoint<RevokeSessionRequest>
{
    private readonly ISessionService _sessions;
    private readonly ICurrentUser _currentUser;

    public RevokeSessionEndpoint(ISessionService sessions, ICurrentUser currentUser)
    {
        _sessions = sessions;
        _currentUser = currentUser;
    }

    public override void Configure()
    {
        Delete("/users/me/sessions/{sessionId:guid}");
        Version(1);
        Description(b => b
            .WithTags("Users")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblemDetails(StatusCodes.Status404NotFound));
        Summary(s =>
        {
            s.Summary = "Sign out one of my sessions.";
            s.Description =
                "Ends the session so its refresh token stops working. Its current access token stays valid until it " +
                "expires. Sessions of other users return 404.";
        });
    }

    public override async Task HandleAsync(RevokeSessionRequest req, CancellationToken ct)
    {
        var userId = _currentUser.UserId ?? throw new InvalidOperationException("Authenticated request without a user id.");
        await _sessions.RevokeAsync(userId, req.SessionId, ct);
        await Send.NoContentAsync(ct);
    }
}
