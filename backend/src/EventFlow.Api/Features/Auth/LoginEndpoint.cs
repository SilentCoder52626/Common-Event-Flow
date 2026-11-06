using EventFlow.Api.Infrastructure.RateLimiting;
using EventFlow.Application.Identity;
using EventFlow.Infrastructure.Identity;
using EventFlow.Infrastructure.Identity.Sessions;
using FastEndpoints;
using FluentValidation;
using Microsoft.Extensions.Options;

namespace EventFlow.Api.Features.Auth;

public sealed class LoginRequest
{
    public string Email { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
}

public sealed class LoginRequestValidator : Validator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().MaximumLength(256);
        RuleFor(x => x.Password).NotEmpty().MaximumLength(IdentityPolicy.PasswordMaxLength);
    }
}

public sealed class LoginEndpoint : Endpoint<LoginRequest, AuthResponse>
{
    private readonly IIdentityService _identity;
    private readonly TimeProvider _clock;
    private readonly UserSessionOptions _sessions;

    public LoginEndpoint(IIdentityService identity, TimeProvider clock, IOptions<UserSessionOptions> sessions)
    {
        _identity = identity;
        _clock = clock;
        _sessions = sessions.Value;
    }

    public override void Configure()
    {
        Post("/auth/login");
        Options(x => x.RequireRateLimiting(RateLimitPolicies.Login));
        Version(1);
        AllowAnonymous();
        Description(b => b
            .WithTags("Auth")
            .ProducesProblemDetails(StatusCodes.Status401Unauthorized)
            .ProducesProblemDetails(StatusCodes.Status403Forbidden));
        Summary(s =>
        {
            s.Summary = "Sign in with email and password.";
            s.Description =
                "Returns a short-lived bearer access token and sets the refresh token as an HttpOnly cookie " +
                $"(`{RefreshTokenCookie.Name}`, path `{RefreshTokenCookie.Path}`). Errors: 401 INVALID_CREDENTIALS; " +
                $"403 ACCOUNT_LOCKED (after {IdentityPolicy.MaxFailedSignInAttempts} failed attempts), ACCOUNT_SUSPENDED or ACCOUNT_DEACTIVATED.";
        });
    }

    public override async Task HandleAsync(LoginRequest req, CancellationToken ct)
    {
        var result = await _identity.LoginAsync(
            new LoginCommand(req.Email, req.Password, ClientInfoFactory.From(HttpContext)), ct);

        RefreshTokenCookie.Write(HttpContext.Response, result.RefreshToken, _sessions.CookieSecure);
        await Send.OkAsync(AuthResponse.From(result, _clock.GetUtcNow()), ct);
    }
}
