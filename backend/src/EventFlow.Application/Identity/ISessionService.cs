namespace EventFlow.Application.Identity;

/// <summary>Refresh-token sessions (FR-ACC-07). Failures throw DomainException.</summary>
public interface ISessionService
{
    /// <summary>
    /// Exchanges a refresh token for new tokens (rotation). The presented token can never be used
    /// again; presenting it again later revokes the whole session as a suspected theft.
    /// </summary>
    Task<LoginResult> RefreshAsync(string refreshToken, ClientInfo client, CancellationToken cancellationToken);

    /// <summary>Ends the session the refresh token belongs to. Unknown tokens are ignored.</summary>
    Task SignOutAsync(string? refreshToken, CancellationToken cancellationToken);

    Task<IReadOnlyList<SessionSummary>> ListActiveAsync(Guid userId, Guid? currentSessionId, CancellationToken cancellationToken);

    /// <summary>Ends one of the user's own sessions. A session of another user is reported as not found.</summary>
    Task RevokeAsync(Guid userId, Guid sessionId, CancellationToken cancellationToken);

    /// <summary>Ends all of a user's sessions, optionally keeping one (e.g. after a password change).</summary>
    Task<int> RevokeAllAsync(Guid userId, Guid? exceptSessionId, CancellationToken cancellationToken);
}

public sealed record SessionSummary(
    Guid Id,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset LastUsedAtUtc,
    DateTimeOffset ExpiresAtUtc,
    string? UserAgent,
    string? IpAddress,
    bool IsCurrent);
