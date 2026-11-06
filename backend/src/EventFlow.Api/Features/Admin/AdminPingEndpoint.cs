using EventFlow.Api.Infrastructure.Authorization;
using EventFlow.Application.Common;
using FastEndpoints;

namespace EventFlow.Api.Features.Admin;

public sealed record AdminPingResponse(string Status, Guid AdminUserId, DateTimeOffset ServerTimeUtc);

/// <summary>
/// Confirms the caller holds the Admin policy. Lets operators and the admin UI check access
/// before the admin features (Phase 9) exist.
/// </summary>
public sealed class AdminPingEndpoint : EndpointWithoutRequest<AdminPingResponse>
{
    private readonly ICurrentUser _currentUser;
    private readonly TimeProvider _clock;

    public AdminPingEndpoint(ICurrentUser currentUser, TimeProvider clock)
    {
        _currentUser = currentUser;
        _clock = clock;
    }

    public override void Configure()
    {
        Get("/admin/ping");
        Version(1);
        Policies(AuthorizationPolicies.Admin);
        Description(b => b
            .WithTags("Admin")
            .ProducesProblemDetails(StatusCodes.Status401Unauthorized)
            .ProducesProblemDetails(StatusCodes.Status403Forbidden));
        Summary(s =>
        {
            s.Summary = "Check administrator access.";
            s.Description = "200 for administrators, 403 FORBIDDEN for other signed-in users, 401 when signed out.";
        });
    }

    public override Task HandleAsync(CancellationToken ct) =>
        Send.OkAsync(new AdminPingResponse("ok", _currentUser.RequireUserId(), _clock.GetUtcNow()), ct);
}
