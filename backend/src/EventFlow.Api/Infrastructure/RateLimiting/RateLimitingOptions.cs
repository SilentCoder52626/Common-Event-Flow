using Microsoft.Extensions.Options;

namespace EventFlow.Api.Infrastructure.RateLimiting;

/// <summary>Per-client request limits (PRD §10.3), bound from the <c>RateLimiting</c> section.</summary>
public sealed class RateLimitingOptions
{
    public const string SectionName = "RateLimiting";

    /// <summary>Turn off only for load tests or special local setups.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Sign-in. Per-account lockout stops guessing one password; this stops spraying many accounts.</summary>
    public WindowLimit Login { get; set; } = new(10, 60);

    /// <summary>Registration. Generous enough for shared mobile-network IP addresses.</summary>
    public WindowLimit Register { get; set; } = new(10, 900);

    /// <summary>Requests that send email (verification resend, forgot password).</summary>
    public WindowLimit AccountEmail { get; set; } = new(5, 900);

    /// <summary>Requests that redeem an emailed token (verify email, reset password).</summary>
    public WindowLimit AccountToken { get; set; } = new(20, 900);

    /// <summary>Token refresh and sign-out. Several tabs refresh independently, so this is higher.</summary>
    public WindowLimit Session { get; set; } = new(60, 60);

    /// <summary>File uploads: each can be several megabytes, so these are limited more tightly.</summary>
    public WindowLimit Uploads { get; set; } = new(30, 600);

    /// <summary>
    /// Booking attempts per signed-in user (FR-BKG rate limit). Retries with the same idempotency key count
    /// too, so this stays well above what a person checking out needs.
    /// </summary>
    public WindowLimit Bookings { get; set; } = new(10, 60);

    /// <summary>Payment provider callbacks, per sending address. Generous: providers retry and send bursts.</summary>
    public WindowLimit Webhooks { get; set; } = new(120, 60);

    public IEnumerable<(string Policy, WindowLimit Limit)> All() =>
    [
        (RateLimitPolicies.Login, Login),
        (RateLimitPolicies.Register, Register),
        (RateLimitPolicies.AccountEmail, AccountEmail),
        (RateLimitPolicies.AccountToken, AccountToken),
        (RateLimitPolicies.Session, Session),
        (RateLimitPolicies.Uploads, Uploads),
        (RateLimitPolicies.Bookings, Bookings),
        (RateLimitPolicies.Webhooks, Webhooks),
    ];

    public WindowLimit For(string policy) => All().Single(p => p.Policy == policy).Limit;
}

/// <summary>At most <see cref="PermitLimit"/> requests per client in any sliding window of <see cref="WindowSeconds"/>.</summary>
public sealed class WindowLimit
{
    public WindowLimit()
    {
    }

    public WindowLimit(int permitLimit, int windowSeconds)
    {
        PermitLimit = permitLimit;
        WindowSeconds = windowSeconds;
    }

    public int PermitLimit { get; set; }

    public int WindowSeconds { get; set; }

    public TimeSpan Window => TimeSpan.FromSeconds(WindowSeconds);
}

public sealed class RateLimitingOptionsValidator : IValidateOptions<RateLimitingOptions>
{
    public ValidateOptionsResult Validate(string? name, RateLimitingOptions options)
    {
        var failures = options.All()
            .Where(p => p.Limit.PermitLimit < 1 || p.Limit.WindowSeconds < 1 || p.Limit.WindowSeconds > 86_400)
            .Select(p => $"RateLimiting:{p.Policy}: PermitLimit must be at least 1 and WindowSeconds between 1 and 86400.")
            .ToList();

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
