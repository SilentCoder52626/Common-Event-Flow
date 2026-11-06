namespace EventFlow.Application.Identity;

/// <summary>Account registration and sign-in (FR-ACC-01..03). Failures throw DomainException.</summary>
public interface IIdentityService
{
    /// <summary>Creates an account. Any registered user can also organize events (FR-ACC-09).</summary>
    Task<UserSummary> RegisterAsync(RegisterUserCommand command, CancellationToken cancellationToken);

    /// <summary>
    /// Verifies credentials (with lockout), starts a session and issues tokens. Requires a
    /// confirmed email address.
    /// </summary>
    Task<LoginResult> LoginAsync(LoginCommand command, CancellationToken cancellationToken);

    /// <summary>Confirms the email address with the token from the verification email (FR-ACC-04).</summary>
    Task ConfirmEmailAsync(Guid userId, string token, CancellationToken cancellationToken);

    /// <summary>
    /// Sends a new verification email if the account exists and is unconfirmed. Completes
    /// silently otherwise.
    /// </summary>
    Task ResendEmailConfirmationAsync(string email, CancellationToken cancellationToken);

    /// <summary>
    /// Emails a single-use reset link if an active account exists (FR-ACC-05). Completes the same
    /// way whether or not it does, so the endpoint cannot be used to discover accounts.
    /// </summary>
    Task RequestPasswordResetAsync(string email, CancellationToken cancellationToken);

    /// <summary>
    /// Sets a new password with a reset token, then signs out every session and confirms the
    /// email (the link proved ownership of it).
    /// </summary>
    Task ResetPasswordAsync(Guid userId, string token, string newPassword, CancellationToken cancellationToken);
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
