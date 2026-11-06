using EventFlow.Api.Infrastructure.Errors;
using EventFlow.Api.Infrastructure.RateLimiting;
using EventFlow.Application.Identity;
using EventFlow.Domain.Common.Errors;
using EventFlow.Infrastructure.Identity.Sessions;
using FastEndpoints;
using Microsoft.Extensions.Options;

namespace EventFlow.Api.Features.Auth;

public sealed class RefreshEndpoint : EndpointWithoutRequest<AuthResponse>
{
    private readonly ISessionService _sessions;
    private readonly TimeProvider _clock;
    private readonly UserSessionOptions _options;

    public RefreshEndpoint(ISessionService sessions, TimeProvider clock, IOptions<UserSessionOptions> options)
    {
        _sessions = sessions;
        _clock = clock;
        _options = options.Value;
    }

    public override void Configure()
    {
        Post("/auth/refresh");
        Options(x => x.RequireRateLimiting(RateLimitPolicies.Session));
        Version(1);
        AllowAnonymous(); // the refresh cookie is the credential; the access token may have expired
        Description(b => b
            .WithTags("Auth")
            .ProducesProblemDetails(StatusCodes.Status401Unauthorized));
        Summary(s =>
        {
            s.Summary = "Exchange the refresh cookie for a new access token.";
            s.Description =
                $"Reads the `{RefreshTokenCookie.Name}` cookie, rotates it (the old value stops working) and returns " +
                "a new access token. 401 INVALID_REFRESH_TOKEN means the session has ended; sign in again. " +
                "401 REFRESH_TOKEN_ROTATED means a parallel request (another tab) just refreshed: retry once, do not sign out.";
        });
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        LoginResult result;
        try
        {
            result = await _sessions.RefreshAsync(
                RefreshTokenCookie.Read(HttpContext.Request) ?? string.Empty, ClientInfoFactory.From(HttpContext), ct);
        }
        catch (DomainException failure)
        {
            // The cookie is useless now; remove it so the browser stops sending it. The error is
            // written here rather than rethrown, because the exception handler would clear the
            // response headers, including this cookie deletion.
            // Exception: after a lost race the browser likely already holds the newer cookie from
            // the winning request, and clearing it would sign every tab out.
            if (failure.Code != ErrorCodes.RefreshTokenRotated)
            {
                RefreshTokenCookie.Clear(HttpContext.Response, _options.CookieSecure);
            }
            Logger.LogInformation("Refresh rejected with {ErrorCode}", failure.Code);
            await ApiProblems.WriteAsync(HttpContext, ApiProblems.FromDomainException(HttpContext, failure), ct);
            return;
        }

        RefreshTokenCookie.Write(HttpContext.Response, result.RefreshToken, _options.CookieSecure);
        await Send.OkAsync(AuthResponse.From(result, _clock.GetUtcNow()), ct);
    }
}
