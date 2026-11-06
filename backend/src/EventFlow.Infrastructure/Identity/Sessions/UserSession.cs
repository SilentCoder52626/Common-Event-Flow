namespace EventFlow.Infrastructure.Identity.Sessions;

/// <summary>
/// One signed-in device or browser (FR-ACC-07). A session lives until it is revoked, reaches its
/// absolute lifetime, or its latest refresh token expires unused.
/// </summary>
public sealed class UserSession
{
    public const int UserAgentMaxLength = 512;
    public const int IpAddressMaxLength = 45; // IPv6 text form

    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid UserId { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }

    public DateTimeOffset LastUsedAtUtc { get; set; }

    /// <summary>Absolute end of the session; refreshing never extends it.</summary>
    public DateTimeOffset ExpiresAtUtc { get; set; }

    public DateTimeOffset? RevokedAtUtc { get; set; }

    public SessionRevocationReason? RevokedReason { get; set; }

    /// <summary>Shown to the user to recognise the device. Truncated; never used for security decisions.</summary>
    public string? UserAgent { get; set; }

    public string? IpAddress { get; set; }

    public List<RefreshToken> RefreshTokens { get; set; } = [];

    public bool IsActiveAt(DateTimeOffset now) => RevokedAtUtc is null && ExpiresAtUtc > now;

    public void Revoke(DateTimeOffset now, SessionRevocationReason reason)
    {
        if (RevokedAtUtc is not null)
        {
            return; // first revocation wins; keeps the original reason for audit
        }
        RevokedAtUtc = now;
        RevokedReason = reason;
    }
}

public enum SessionRevocationReason
{
    SignedOut,
    RevokedByUser,
    RefreshTokenReuse,
    SessionLimitReached,
    AccountInactive,
    PasswordChanged,
    RevokedByAdministrator,
}
