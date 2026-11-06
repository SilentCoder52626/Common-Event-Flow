namespace EventFlow.Infrastructure.Identity.Sessions;

/// <summary>Refresh-token and session settings, bound from the <c>Sessions</c> configuration section.</summary>
public sealed class UserSessionOptions
{
    public const string SectionName = "Sessions";

    /// <summary>Sliding lifetime of each refresh token; an unused session ends after this.</summary>
    public int RefreshTokenLifetimeDays { get; set; } = 14;

    /// <summary>Absolute session lifetime; the user must sign in again after this.</summary>
    public int SessionMaxLifetimeDays { get; set; } = 30;

    /// <summary>
    /// A consumed token presented again within this window is treated as a harmless race between
    /// browser tabs (rejected, session kept). Later reuse is treated as theft (session revoked).
    /// </summary>
    public int ReuseGraceSeconds { get; set; } = 30;

    /// <summary>Signing in beyond this many active sessions ends the least recently used one.</summary>
    public int MaxActiveSessionsPerUser { get; set; } = 10;

    /// <summary>Send the refresh cookie only over HTTPS. Keep true everywhere except special local setups.</summary>
    public bool CookieSecure { get; set; } = true;
}
