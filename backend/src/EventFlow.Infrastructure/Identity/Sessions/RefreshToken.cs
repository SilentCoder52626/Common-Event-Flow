namespace EventFlow.Infrastructure.Identity.Sessions;

/// <summary>
/// One rotation of a session's refresh token. Only the SHA-256 hash is stored, so a database
/// leak does not expose usable tokens. Each token can be exchanged exactly once.
/// </summary>
public sealed class RefreshToken
{
    public const int TokenHashLength = 64; // SHA-256 as lowercase hex

    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid SessionId { get; set; }

    public UserSession Session { get; set; } = null!;

    public string TokenHash { get; set; } = string.Empty;

    public DateTimeOffset CreatedAtUtc { get; set; }

    public DateTimeOffset ExpiresAtUtc { get; set; }

    /// <summary>
    /// Set when the token is exchanged for a new one. Also the optimistic-concurrency token, so two
    /// simultaneous refreshes with the same token cannot both succeed.
    /// </summary>
    public DateTimeOffset? ConsumedAtUtc { get; set; }

    public Guid? ReplacedByTokenId { get; set; }
}
