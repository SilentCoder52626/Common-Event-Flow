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
}
