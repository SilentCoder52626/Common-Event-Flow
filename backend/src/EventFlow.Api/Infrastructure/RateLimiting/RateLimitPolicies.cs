namespace EventFlow.Api.Infrastructure.RateLimiting;

/// <summary>Named rate-limit policies; endpoints opt in with <c>RequireRateLimiting(name)</c>.</summary>
public static class RateLimitPolicies
{
    public const string Login = "Login";
    public const string Register = "Register";
    public const string AccountEmail = "AccountEmail";
    public const string AccountToken = "AccountToken";
    public const string Session = "Session";
    public const string Uploads = "Uploads";
    public const string Bookings = "Bookings";
    public const string Webhooks = "Webhooks";

    /// <summary>Policies counted per signed-in user (falling back to the client address), not per address.</summary>
    public static readonly IReadOnlySet<string> PerUser = new HashSet<string>(StringComparer.Ordinal) { Bookings };
}
