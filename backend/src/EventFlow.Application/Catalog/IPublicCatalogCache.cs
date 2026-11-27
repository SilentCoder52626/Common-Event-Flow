namespace EventFlow.Application.Catalog;

/// <summary>
/// Short-lived shared cache for public catalog reads (categories, event pages, home-page lists).
/// Every save that changes public catalog data invalidates all of it at once; entries also expire
/// after a minute, which bounds how stale booking-driven facts (places left,
/// popularity) can be. Never used for availability, bookings or payments. A cache outage only
/// makes reads slower: values are then loaded from the database.
/// </summary>
public interface IPublicCatalogCache
{
    /// <summary>The cached value for <paramref name="key"/>, or the result of <paramref name="load"/> (then cached).</summary>
    Task<T> GetOrLoadAsync<T>(string key, Func<CancellationToken, Task<T>> load, CancellationToken cancellationToken);

    /// <summary>Drops every cached entry.</summary>
    Task InvalidateAsync(CancellationToken cancellationToken);
}
