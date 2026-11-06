using EventFlow.Api.Infrastructure.RateLimiting;
using EventFlow.Application.Identity;
using EventFlow.Infrastructure.Identity.Sessions;
using FastEndpoints;
using Microsoft.Extensions.Options;

namespace EventFlow.Api.Features.Auth;

public sealed class LogoutEndpoint : EndpointWithoutRequest
{
    private readonly ISessionService _sessions;
    private readonly UserSessionOptions _options;

    public LogoutEndpoint(ISessionService sessions, IOptions<UserSessionOptions> options)
    {
        _sessions = sessions;
        _options = options.Value;
    }

    public override void Configure()
    {
        Post("/auth/logout");
        Options(x => x.RequireRateLimiting(RateLimitPolicies.Session));
        Version(1);
        AllowAnonymous(); // must work even after the access token has expired
        Description(b => b.WithTags("Auth").Produces(StatusCodes.Status204NoContent));
        Summary(s =>
        {
            s.Summary = "Sign out of this device.";
            s.Description =
                "Ends the session of the refresh cookie and clears the cookie. Always returns 204, even without a session. " +
                "Already-issued access tokens stay valid until they expire (at most the access token lifetime).";
        });
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        await _sessions.SignOutAsync(RefreshTokenCookie.Read(HttpContext.Request), ct);
        RefreshTokenCookie.Clear(HttpContext.Response, _options.CookieSecure);
        await Send.NoContentAsync(ct);
    }
}
