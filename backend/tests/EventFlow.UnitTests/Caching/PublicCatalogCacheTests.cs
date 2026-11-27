using System.Text;
using EventFlow.Infrastructure.Caching;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace EventFlow.UnitTests.Caching;

public sealed class PublicCatalogCacheTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    private readonly TestClock _clock = new(new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero));
    private readonly MemoryDistributedCache _store = new(Options.Create(new MemoryDistributedCacheOptions()));
    private int _loads;

    private PublicCatalogCache Cache(IDistributedCache? store = null) =>
        new(store ?? _store, _clock, NullLogger<PublicCatalogCache>.Instance);

    private Task<IReadOnlyList<string>> LoadAsync(CancellationToken _)
    {
        _loads++;
        return Task.FromResult<IReadOnlyList<string>>([$"load {_loads}"]);
    }

    [Fact]
    public async Task A_value_is_loaded_once_and_then_served_from_the_cache()
    {
        var cache = Cache();

        var first = await cache.GetOrLoadAsync("list:a", LoadAsync, None);
        var second = await cache.GetOrLoadAsync("list:a", LoadAsync, None);

        first.Should().Equal("load 1");
        second.Should().Equal("load 1");
        _loads.Should().Be(1);
        (await cache.GetOrLoadAsync("list:b", LoadAsync, None)).Should().Equal(["load 2"], "keys are cached separately");
    }

    [Fact]
    public async Task Invalidating_drops_every_entry_at_once()
    {
        var cache = Cache();
        await cache.GetOrLoadAsync("list:a", LoadAsync, None);
        await cache.GetOrLoadAsync("list:b", LoadAsync, None);

        await cache.InvalidateAsync(None);

        (await cache.GetOrLoadAsync("list:a", LoadAsync, None)).Should().Equal("load 3");
        (await cache.GetOrLoadAsync("list:b", LoadAsync, None)).Should().Equal("load 4");
    }

    [Fact]
    public async Task A_read_that_raced_with_an_invalidation_cannot_bring_old_data_back()
    {
        var cache = Cache();

        // The data changes (and the cache is invalidated) while this read is still loading.
        await cache.GetOrLoadAsync("list:a", async ct =>
        {
            await cache.InvalidateAsync(ct);
            return (IReadOnlyList<string>)["stale"];
        }, None);

        (await cache.GetOrLoadAsync("list:a", LoadAsync, None)).Should().Equal("load 1");
    }

    [Fact]
    public async Task An_unreachable_cache_falls_back_to_the_database_and_is_skipped_for_a_while()
    {
        var broken = new BrokenCache();
        var cache = Cache(broken);

        (await cache.GetOrLoadAsync("list:a", LoadAsync, None)).Should().Equal("load 1");
        broken.Calls.Should().Be(1, "the first failure starts the back-off");

        (await cache.GetOrLoadAsync("list:a", LoadAsync, None)).Should().Equal("load 2");
        await cache.Invoking(c => c.InvalidateAsync(None)).Should().NotThrowAsync();
        broken.Calls.Should().Be(1, "during the back-off the cache is not even tried, so requests are not slowed");

        _clock.Advance(PublicCatalogCache.OutageBackoff);
        (await cache.GetOrLoadAsync("list:a", LoadAsync, None)).Should().Equal("load 3");
        broken.Calls.Should().Be(2, "after the back-off the cache is tried again");
    }

    [Fact]
    public async Task The_cache_is_used_again_once_it_recovers()
    {
        var flaky = new BrokenCache();
        var cache = Cache(flaky);
        await cache.GetOrLoadAsync("list:a", LoadAsync, None);

        flaky.Inner = _store; // Redis is back
        _clock.Advance(PublicCatalogCache.OutageBackoff);
        await cache.GetOrLoadAsync("list:a", LoadAsync, None);
        (await cache.GetOrLoadAsync("list:a", LoadAsync, None)).Should().Equal("load 2");
        _loads.Should().Be(2);
    }

    [Fact]
    public async Task An_unreadable_entry_counts_as_a_miss()
    {
        var cache = Cache();
        await cache.GetOrLoadAsync("list:a", LoadAsync, None);
        var version = await _store.GetStringAsync(PublicCatalogCache.VersionKey);
        await _store.SetAsync($"catalog:{version}:list:a", Encoding.UTF8.GetBytes("{not json"));

        (await cache.GetOrLoadAsync("list:a", LoadAsync, None)).Should().Equal("load 2");
    }

    /// <summary>Fails every call (counted) until <see cref="Inner"/> is set, then passes calls through.</summary>
    private sealed class BrokenCache : IDistributedCache
    {
        public IDistributedCache? Inner { get; set; }

        public int Calls { get; private set; }

        private IDistributedCache Use()
        {
            Calls++;
            return Inner ?? throw new InvalidOperationException("Redis is down.");
        }

        public byte[]? Get(string key) => Use().Get(key);

        public Task<byte[]?> GetAsync(string key, CancellationToken token = default) => Use().GetAsync(key, token);

        public void Refresh(string key) => Use().Refresh(key);

        public Task RefreshAsync(string key, CancellationToken token = default) => Use().RefreshAsync(key, token);

        public void Remove(string key) => Use().Remove(key);

        public Task RemoveAsync(string key, CancellationToken token = default) => Use().RemoveAsync(key, token);

        public void Set(string key, byte[] value, DistributedCacheEntryOptions options) => Use().Set(key, value, options);

        public Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default) =>
            Use().SetAsync(key, value, options, token);
    }
}
