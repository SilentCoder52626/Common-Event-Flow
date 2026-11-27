using System.Text.Json;
using EventFlow.Application.Catalog;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;

namespace EventFlow.Infrastructure.Caching;

/// <summary>
/// <see cref="IPublicCatalogCache"/> on the distributed cache (Redis). Keys carry a version token;
/// invalidating replaces the token, so every older entry is unreachable at once (and then expires)
/// without listing or deleting keys. A read that raced with an invalidation can only write under
/// the old token, so it can never bring stale data back.
/// <para>
/// When the cache fails, it is skipped for <see cref="OutageBackoff"/>: each call to an
/// unreachable Redis waits for the connect timeout (seconds), which must not be added to every
/// request during an outage. Reads then go straight to the database, and one warning is logged
/// per back-off window.
/// </para>
/// </summary>
public sealed class PublicCatalogCache : IPublicCatalogCache
{
    public static readonly TimeSpan EntryLifetime = TimeSpan.FromSeconds(60);

    public static readonly TimeSpan OutageBackoff = TimeSpan.FromSeconds(30);

    /// <summary>Holds the current version token; entry keys are "catalog:{token}:{key}".</summary>
    public const string VersionKey = "catalog:version";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly IDistributedCache _cache;
    private readonly TimeProvider _clock;
    private readonly ILogger<PublicCatalogCache> _logger;

    /// <summary>UTC ticks until which the cache is skipped after a failure (0: in use).</summary>
    private long _skipUntilTicks;

    public PublicCatalogCache(IDistributedCache cache, TimeProvider clock, ILogger<PublicCatalogCache> logger)
    {
        _cache = cache;
        _clock = clock;
        _logger = logger;
    }

    public async Task<T> GetOrLoadAsync<T>(string key, Func<CancellationToken, Task<T>> load, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(load);
        if (IsSkipped())
        {
            return await load(cancellationToken);
        }

        string? entryKey = null;
        try
        {
            var version = await _cache.GetStringAsync(VersionKey, cancellationToken);
            if (version is null)
            {
                version = NewVersion();
                await _cache.SetStringAsync(VersionKey, version, cancellationToken);
            }
            entryKey = $"catalog:{version}:{key}";

            var cached = await _cache.GetAsync(entryKey, cancellationToken);
            if (cached is not null)
            {
                return JsonSerializer.Deserialize<T>(cached, Json)!;
            }
        }
        catch (JsonException ex)
        {
            // An entry written by an older code version: treat it as a miss and overwrite it.
            _logger.LogInformation(ex, "Unreadable catalog cache entry {CacheKey}; reloading", key);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Fail(ex, $"read of {key}");
            entryKey = null;
        }

        var value = await load(cancellationToken);

        if (entryKey is not null)
        {
            try
            {
                await _cache.SetAsync(
                    entryKey,
                    JsonSerializer.SerializeToUtf8Bytes(value, Json),
                    new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = EntryLifetime },
                    cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Fail(ex, $"write of {key}");
            }
        }
        return value;
    }

    public async Task InvalidateAsync(CancellationToken cancellationToken)
    {
        // While skipped, saves are not slowed down either; entries still expire within EntryLifetime.
        if (IsSkipped())
        {
            return;
        }
        try
        {
            await _cache.SetStringAsync(VersionKey, NewVersion(), cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The change is saved; visitors may see the old version until entries expire.
            Fail(ex, "invalidation");
        }
    }

    private bool IsSkipped() => _clock.GetUtcNow().UtcTicks < Interlocked.Read(ref _skipUntilTicks);

    private void Fail(Exception ex, string operation)
    {
        var until = _clock.GetUtcNow().Add(OutageBackoff).UtcTicks;
        var previous = Interlocked.Exchange(ref _skipUntilTicks, until);
        if (_clock.GetUtcNow().UtcTicks >= previous)
        {
            // First failure of this window; later ones within it are not logged again.
            _logger.LogWarning(
                ex, "Catalog cache unavailable ({Operation}); using the database for {Seconds}s, cached entries expire within {Lifetime}s",
                operation, OutageBackoff.TotalSeconds, EntryLifetime.TotalSeconds);
        }
    }

    private static string NewVersion() => Guid.NewGuid().ToString("N");
}
