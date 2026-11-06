namespace EventFlow.Application.Identity;

/// <summary>Account registration and sign-in (FR-ACC-01..03). Failures throw DomainException.</summary>
public interface IIdentityService
{
    /// <summary>Creates an account. Any registered user can also organize events (FR-ACC-09).</summary>
    Task<UserSummary> RegisterAsync(RegisterUserCommand command, CancellationToken cancellationToken);

    /// <summary>Verifies credentials (with lockout), starts a session and issues tokens.</summary>
    Task<LoginResult> LoginAsync(LoginCommand command, CancellationToken cancellationToken);
}

public sealed record RegisterUserCommand(string Name, string Email, string Password);

public sealed record LoginCommand(string Email, string Password, ClientInfo Client);

/// <summary>Describes the signing-in device so users can recognise their sessions.</summary>
public sealed record ClientInfo(string? UserAgent, string? IpAddress)
{
    public static readonly ClientInfo Unknown = new(null, null);
}

public sealed record UserSummary(Guid Id, string Email, string Name, bool EmailConfirmed, IReadOnlyList<string> Roles);

public sealed record AccessToken(string Token, DateTimeOffset ExpiresAtUtc);

/// <summary>Opaque refresh token value. Sent to the browser in an HttpOnly cookie only.</summary>
public sealed record IssuedRefreshToken(string Token, DateTimeOffset ExpiresAtUtc);

public sealed record LoginResult(AccessToken AccessToken, IssuedRefreshToken RefreshToken, Guid SessionId, UserSummary User);
