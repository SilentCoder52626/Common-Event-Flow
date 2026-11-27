using EventFlow.Application.Catalog;
using EventFlow.Application.Inventory;
using EventFlow.Application.Organizers;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Identity;
using EventFlow.Domain.Organizers;
using EventFlow.Infrastructure.Caching;
using EventFlow.Infrastructure.Persistence;
using EventFlow.UnitTests.Catalog;
using EventFlow.UnitTests.Inventory;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;

namespace EventFlow.UnitTests.Discovery;

/// <summary>Featured, upcoming and popular lists, featuring by administrators, and cache invalidation.</summary>
public sealed class EventListingTests : IAsyncDisposable
{
    private static readonly Guid Technology = Guid.Parse("0b6c1f0a-1d1e-4c51-9a01-000000000001");
    private static readonly Guid Admin = Guid.Parse("a0000000-0000-0000-0000-00000000000a");
    private static readonly CancellationToken None = CancellationToken.None;

    private readonly IdentityTestHost _host = new();
    private Guid _owner;

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private IOrganizerEventService Events => _host.Get<IOrganizerEventService>();

    private IEventDiscoveryService Discovery => _host.Get<IEventDiscoveryService>();

    private IFeaturedEventService Featured => _host.Get<IFeaturedEventService>();

    private async Task OrganizerAsync()
    {
        await _host.SeedAsync();
        _owner = (await _host.RegisterAsync()).Id;
        await _host.Get<IOrganizerProfileService>().CreateAsync(
            _owner, new OrganizerProfileDetails("KTM Tech Circle", null, null, null, null, null, null), None);
    }

    /// <summary>A published event on the given day of March 2027, 18:00-21:00 Kathmandu (12:15-15:15 UTC).</summary>
    private async Task<OrganizerEventView> EventAsync(string title, int day, bool publish = true)
    {
        var details = EventDraftTests.Valid(
            title: title,
            starts: new DateTime(2027, 3, day, 18, 0, 0),
            ends: new DateTime(2027, 3, day, 21, 0, 0),
            categoryId: Technology) with
        { Venue = EventLocationTests.Venue(), Online = null };
        var e = await Events.CreateDraftAsync(_owner, details, None);
        await _host.Get<ITicketTypeService>().CreateAsync(_owner, e.Id, TicketTypeTests.Details("General", price: 500m, quantity: 50), None);
        return publish ? await Events.PublishAsync(_owner, e.Id, None) : e;
    }

    private async Task<string[]> TitlesAsync(EventListing listing, int limit = 24) =>
        (await Discovery.ListAsync(listing, limit, None)).Select(c => c.Title).ToArray();

    /// <summary>Sets confirmed places the way bookings do: directly, without a tracked save.</summary>
    private async Task BookAsync(Guid eventId, int confirmed)
    {
        var db = _host.Get<AppDbContext>();
        var evt = await db.Events.SingleAsync(e => e.Id == eventId);
        TestInventory.Hold(evt, 0, confirmed);
        foreach (var t in db.TicketTypes.Where(t => t.EventId == eventId))
        {
            TestInventory.Hold(t, 0, confirmed);
        }
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
    }

    private Task<string?> CacheVersionAsync() => _host.Get<IDistributedCache>().GetStringAsync(PublicCatalogCache.VersionKey);

    // ---- Lists ------------------------------------------------------------------------------------

    [Fact]
    public async Task Upcoming_lists_published_events_that_have_not_started_soonest_first()
    {
        await OrganizerAsync();
        await EventAsync("Later", day: 25);
        await EventAsync("Sooner", day: 20);
        await EventAsync("Draft", day: 21, publish: false);

        (await TitlesAsync(EventListing.Upcoming)).Should().Equal("Sooner", "Later");
        (await TitlesAsync(EventListing.Upcoming, limit: 1)).Should().Equal("Sooner");
    }

    [Fact]
    public async Task An_event_that_has_started_is_no_longer_upcoming()
    {
        await OrganizerAsync();
        await EventAsync("Running", day: 20);
        await EventAsync("Later", day: 25);
        await _host.Get<IPublicCatalogCache>().InvalidateAsync(None);

        _host.Clock.Now = new DateTimeOffset(2027, 3, 20, 13, 0, 0, TimeSpan.Zero); // during "Running"

        (await TitlesAsync(EventListing.Upcoming)).Should().Equal("Later");
    }

    [Fact]
    public async Task Popular_orders_by_confirmed_places_and_skips_events_without_bookings()
    {
        await OrganizerAsync();
        var few = await EventAsync("Few Bookings", day: 20);
        var many = await EventAsync("Many Bookings", day: 25);
        await EventAsync("No Bookings", day: 22);
        await BookAsync(few.Id, 3);
        await BookAsync(many.Id, 30);

        (await TitlesAsync(EventListing.Popular)).Should().Equal("Many Bookings", "Few Bookings");
    }

    [Fact]
    public async Task Featured_shows_picks_newest_first_while_they_are_published_and_not_over()
    {
        await OrganizerAsync();
        var first = await EventAsync("First Pick", day: 20);
        var second = await EventAsync("Second Pick", day: 25);
        var unpublished = await EventAsync("Unpublished Pick", day: 22);
        await EventAsync("Not Picked", day: 21);

        await Featured.FeatureAsync(first.Id, Admin, None);
        _host.Clock.Now = _host.Clock.Now.AddMinutes(1);
        await Featured.FeatureAsync(unpublished.Id, Admin, None);
        _host.Clock.Now = _host.Clock.Now.AddMinutes(1);
        await Featured.FeatureAsync(second.Id, Admin, None);
        await Events.UnpublishAsync(_owner, unpublished.Id, None);

        (await TitlesAsync(EventListing.Featured)).Should().Equal("Second Pick", "First Pick");
        (await Featured.ListAsync(None)).Select(f => (f.Title, f.IsListed)).Should().Equal(
            ("Second Pick", true), ("Unpublished Pick", false), ("First Pick", true));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-5, 1)]
    [InlineData(500, 24)]
    public async Task The_limit_is_clamped(int limit, int expected)
    {
        await OrganizerAsync();
        for (var day = 1; day <= 26; day++)
        {
            await EventAsync($"Meetup {day}", day: day);
        }

        (await Discovery.ListAsync(EventListing.Upcoming, limit, None)).Should().HaveCount(expected);
    }

    // ---- Featuring ------------------------------------------------------------------------------

    [Fact]
    public async Task Featuring_is_idempotent_audited_and_reversible()
    {
        await OrganizerAsync();
        var e = await EventAsync("Pick", day: 20);
        var version = e.Version;

        var pick = await Featured.FeatureAsync(e.Id, Admin, None);
        _host.Clock.Now = _host.Clock.Now.AddHours(1);
        var again = await Featured.FeatureAsync(e.Id, Admin, None);

        again.FeaturedAtUtc.Should().Be(pick.FeaturedAtUtc, "featuring twice keeps the first pick");
        (await Events.GetAsync(_owner, e.Id, None)).Version.Should().Be(version, "curating never changes the organizer's version");
        (await Featured.UnfeatureAsync(e.Id, None)).Should().BeTrue();
        (await Featured.UnfeatureAsync(e.Id, None)).Should().BeFalse();
        (await TitlesAsync(EventListing.Featured)).Should().BeEmpty();

        var audit = await _host.Get<AppDbContext>().AuditLog.Where(a => a.EntityId == e.Id).Select(a => a.Action).ToListAsync();
        audit.Should().Contain(["event.featured", "event.unfeatured"]).And.ContainSingle(a => a == "event.featured");
    }

    [Fact]
    public async Task Only_published_events_that_are_not_over_can_be_featured()
    {
        await OrganizerAsync();
        var draft = await EventAsync("Draft", day: 20, publish: false);
        var cancelled = await EventAsync("Cancelled", day: 21);
        await Events.CancelAsync(_owner, cancelled.Id, "The venue is closed for repairs.", None);
        var past = await EventAsync("Past", day: 22);

        foreach (var id in new[] { draft.Id, cancelled.Id })
        {
            var act = () => Featured.FeatureAsync(id, Admin, None);
            (await act.Should().ThrowAsync<DomainException>()).Which.Code.Should().Be(ErrorCodes.EventNotFeaturable);
        }

        _host.Clock.Now = new DateTimeOffset(2027, 4, 1, 0, 0, 0, TimeSpan.Zero);
        var over = () => Featured.FeatureAsync(past.Id, Admin, None);
        (await over.Should().ThrowAsync<DomainException>()).Which.Code.Should().Be(ErrorCodes.EventNotFeaturable);

        var unknown = () => Featured.FeatureAsync(Guid.NewGuid(), Admin, None);
        (await unknown.Should().ThrowAsync<DomainException>()).Which.Code.Should().Be(ErrorCodes.NotFound);
    }

    // ---- Caching ----------------------------------------------------------------------------------

    [Fact]
    public async Task Lists_and_pages_are_cached_until_public_data_changes()
    {
        await OrganizerAsync();
        var e = await EventAsync("Sooner", day: 20);
        (await TitlesAsync(EventListing.Upcoming)).Should().Equal("Sooner");
        (await Discovery.GetBySlugAsync(e.Slug, None)).Title.Should().Be("Sooner");

        var version = await CacheVersionAsync();
        var store = _host.Get<IDistributedCache>();
        (await store.GetAsync($"catalog:{version}:list:Upcoming:24")).Should().NotBeNull();
        (await store.GetAsync($"catalog:{version}:event:{e.Slug}")).Should().NotBeNull();

        // Publishing another event is a tracked save, which invalidates: the next read sees it.
        await EventAsync("Later", day: 25);
        (await CacheVersionAsync()).Should().NotBe(version);
        (await TitlesAsync(EventListing.Upcoming)).Should().Equal("Sooner", "Later");
    }

    [Fact]
    public async Task Draft_work_does_not_invalidate_but_public_changes_do()
    {
        await OrganizerAsync();
        var published = await EventAsync("Public", day: 20);
        var before = await CacheVersionAsync();

        var draft = await Events.CreateDraftAsync(_owner, EventDraftTests.Valid(title: "New Draft", categoryId: Technology), None);
        (await CacheVersionAsync()).Should().Be(before, "a new draft (with its default policy) is not public");
        await Events.UpdateDetailsAsync(_owner, draft.Id, EventDraftTests.Valid(title: "Renamed Draft", categoryId: Technology), draft.Version, None);
        (await CacheVersionAsync()).Should().Be(before, "editing a draft is not public either");

        await Events.UnpublishAsync(_owner, published.Id, None);
        var afterUnpublish = await CacheVersionAsync();
        afterUnpublish.Should().NotBe(before);

        var user = await _host.Get<AppDbContext>().Users.SingleAsync(u => u.Id == _owner);
        user.Status = UserStatus.Suspended;
        await _host.Get<AppDbContext>().SaveChangesAsync();
        (await CacheVersionAsync()).Should().NotBe(afterUnpublish, "an organizer's account status changes their public pages");
    }
}
