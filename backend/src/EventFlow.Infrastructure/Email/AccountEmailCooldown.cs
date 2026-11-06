using System.Globalization;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;

namespace EventFlow.Infrastructure.Email;

/// <summary>
/// Limits how often one account can be sent the same kind of email. IP rate limits alone cannot
/// stop someone flooding a victim's inbox from many addresses; this can, and it also protects the
/// sending provider's quota. Shared through the distributed cache (Redis), so it holds across API
/// instances.
/// </summary>
public sealed class AccountEmailCooldown
{
    public static readonly TimeSpan Cooldown = TimeSpan.FromSeconds(60);

    private readonly IDistributedCache _cache;
    private readonly TimeProvider _clock;
    private readonly ILogger<AccountEmailCooldown> _logger;

    public AccountEmailCooldown(IDistributedCache cache, TimeProvider clock, ILogger<AccountEmailCooldown> logger)
    {
        _cache = cache;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>
    /// Returns true and starts the cooldown if no email of this kind was sent to the user within
    /// the cooldown; otherwise false. If the cache is unavailable, sending is allowed (and logged),
    /// so a cache outage never blocks account recovery.
    /// </summary>
    public async Task<bool> TryStartAsync(string purpose, Guid userId, CancellationToken cancellationToken)
    {
        var key = $"account-email:{purpose}:{userId:N}";
        var now = _clock.GetUtcNow();

        try
        {
            var last = await _cache.GetStringAsync(key, cancellationToken);
            if (last is not null
                && long.TryParse(last, NumberStyles.Integer, CultureInfo.InvariantCulture, out var ticks)
                && now - new DateTimeOffset(ticks, TimeSpan.Zero) < Cooldown)
            {
                _logger.LogInformation("Skipped {Purpose} email to user {UserId}: sent less than {Seconds}s ago", purpose, userId, Cooldown.TotalSeconds);
                return false;
            }

            await _cache.SetStringAsync(
                key,
                now.UtcTicks.ToString(CultureInfo.InvariantCulture),
                new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = Cooldown },
                cancellationToken);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Email cooldown unavailable; sending {Purpose} email to user {UserId} anyway", purpose, userId);
            return true;
        }
    }

    /// <summary>Ends the cooldown early, e.g. when the email could not be sent, so the user can retry at once.</summary>
    public async Task ReleaseAsync(string purpose, Guid userId, CancellationToken cancellationToken)
    {
        try
        {
            await _cache.RemoveAsync($"account-email:{purpose}:{userId:N}", cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Could not clear {Purpose} email cooldown for user {UserId}", purpose, userId);
        }
    }
}

public static class AccountEmailPurposes
{
    public const string Verification = "verify";
    public const string PasswordReset = "reset";
}
