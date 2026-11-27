using System.Text.Json;
using EventFlow.Api.Features.Events;
using EventFlow.Api.Features.Organizers;
using EventFlow.Application.Catalog;
using EventFlow.Application.Common;
using EventFlow.Application.Inventory;
using EventFlow.Application.Organizers;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Identity;
using EventFlow.Domain.Organizers;
using EventFlow.Infrastructure.Persistence;
using EventFlow.UnitTests.Catalog;
using EventFlow.UnitTests.Inventory;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;

namespace EventFlow.UnitTests.Discovery;

/// <summary>The public event page (by slug) and an organizer's public event list.</summary>
public sealed class PublicEventPageTests : IAsyncDisposable
{
    private static readonly Guid Technology = Guid.Parse("0b6c1f0a-1d1e-4c51-9a01-000000000001");
    private static readonly CancellationToken None = CancellationToken.None;

    /// <summary>After every March 2027 test event has ended.</summary>
    private static readonly DateTimeOffset April2027 = new(2027, 4, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly IdentityTestHost _host = new();

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private IOrganizerEventService Events => _host.Get<IOrganizerEventService>();

    private IEventDiscoveryService Discovery => _host.Get<IEventDiscoveryService>();

    /// <summary>A registered user with a public organizer profile: (user id, profile id).</summary>
    private async Task<(Guid User, Guid Profile)> OrganizerAsync(string name = "KTM Tech Circle")
    {
        await _host.SeedAsync();
        var user = (await _host.RegisterAsync(email: $"{Guid.NewGuid():N}@example.com")).Id;
        var profile = await _host.Get<IOrganizerProfileService>().CreateAsync(
            user, new OrganizerProfileDetails(name, null, "https://cdn.example.com/logo.png", null, null, null, null), None);
        return (user, profile.Profile.Id);
    }

    private async Task<OrganizerEventView> EventAsync(
        Guid owner, string title, int day = 20, EventMode mode = EventMode.Hybrid, bool publish = true)
    {
        var details = EventDraftTests.Valid(
            title: title,
            starts: new DateTime(2027, 3, day, 18, 0, 0),
            ends: new DateTime(2027, 3, day, 21, 0, 0),
            categoryId: Technology,
            mode: mode) with
        {
            Venue = mode == EventMode.Online ? null : EventLocationTests.Venue(),
            Online = mode == EventMode.Physical ? null : EventLocationTests.Online(),
        };
        var e = await Events.CreateDraftAsync(owner, details, None);
        await _host.Get<ITicketTypeService>().CreateAsync(owner, e.Id, TicketTypeTests.Details("General", price: 500m, quantity: 50), None);
        return publish ? await Events.PublishAsync(owner, e.Id, None) : e;
    }

    private async Task SuspendAsync(Guid userId)
    {
        var db = _host.Get<AppDbContext>();
        var user = await db.Users.FindAsync(userId);
        user!.Status = UserStatus.Suspended;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
    }

    private async Task<string[]> OrganizerTitlesAsync(Guid profile, OrganizerEventsPeriod period) =>
        (await Discovery.ListOrganizerEventsAsync(profile, period, new PageRequest(1, 20), None)).Items.Select(c => c.Title).ToArray();

    // ---- The event page ---------------------------------------------------------------------------

    [Fact]
    public async Task A_published_event_is_found_by_its_slug_with_its_organizer_and_policy()
    {
        var (user, profile) = await OrganizerAsync();
        var e = await EventAsync(user, "Hybrid Summit");

        var page = await Discovery.GetBySlugAsync($"  {e.Slug.ToUpperInvariant()} ", None);

        page.Id.Should().Be(e.Id);
        page.Status.Should().Be(EventStatus.Published);
        page.CancellationReason.Should().BeNull();
        page.Organizer.Should().Be(new PublicOrganizerRef(profile, "KTM Tech Circle", "https://cdn.example.com/logo.png"));
        page.Policy!.Summary.Should().NotBeNullOrWhiteSpace();
        page.Venue!.City.Should().Be("Kathmandu");
        page.Online!.JoinDetailsSharedAfterBooking.Should().BeTrue();
        page.StartsAt.Local.Should().Be(new DateTimeOffset(2027, 3, 20, 18, 0, 0, new TimeSpan(5, 45, 0)));
    }

    [Fact]
    public async Task The_page_never_carries_the_join_link_or_the_owner_account()
    {
        var (user, _) = await OrganizerAsync();
        var e = await EventAsync(user, "Hybrid Summit");

        var json = JsonSerializer.Serialize(PublicEventResponse.From(await Discovery.GetBySlugAsync(e.Slug, None)));

        json.Should().NotContain("zoom.us/j").And.NotContain("TopSecretPass").And.NotContain("445566")
            .And.NotContain(user.ToString());
        EventLocationTests.PropertyNamesReachableFrom(typeof(PublicEventResponse)).Should().NotContain(
            ["JoinUrl", "JoinInstructions", "OrganizerUserId", "UserId", "CreatedByUserId", "UpdatedByUserId", "Version", "MissingForPublish"]);
    }

    [Fact]
    public async Task Drafts_unpublished_and_unknown_slugs_are_all_not_found()
    {
        var (user, _) = await OrganizerAsync();
        var draft = await EventAsync(user, "Draft Meetup", publish: false);
        var hidden = await EventAsync(user, "Hidden Meetup");
        await Events.UnpublishAsync(user, hidden.Id, None);

        foreach (var slug in new[] { draft.Slug, hidden.Slug, "no-such-event-abc123", "", new string('a', 200) })
        {
            var act = () => Discovery.GetBySlugAsync(slug, None);
            (await act.Should().ThrowAsync<DomainException>()).Which.Code.Should().Be(ErrorCodes.NotFound);
        }
    }

    [Fact]
    public async Task A_cancelled_event_stays_visible_with_its_reason()
    {
        var (user, _) = await OrganizerAsync();
        var e = await EventAsync(user, "Rained Out Fair");
        await Events.CancelAsync(user, e.Id, "Heavy monsoon flooding at the venue.", None);

        var page = await Discovery.GetBySlugAsync(e.Slug, None);

        page.Status.Should().Be(EventStatus.Cancelled);
        page.CancellationReason.Should().Be("Heavy monsoon flooding at the venue.");
    }

    [Fact]
    public async Task A_suspended_organizer_is_not_linked_from_the_page()
    {
        var (user, _) = await OrganizerAsync();
        var e = await EventAsync(user, "Hybrid Summit");
        await SuspendAsync(user);

        (await Discovery.GetBySlugAsync(e.Slug, None)).Organizer.Should().BeNull();
    }

    // ---- An organizer's events ----------------------------------------------------------------------

    [Fact]
    public async Task Upcoming_lists_only_this_organizers_published_events_soonest_first()
    {
        var (user, profile) = await OrganizerAsync();
        var (other, otherProfile) = await OrganizerAsync("Pokhara Makers");
        await EventAsync(user, "Later Meetup", day: 25);
        await EventAsync(user, "Sooner Meetup", day: 20);
        await EventAsync(user, "Draft Meetup", day: 21, publish: false);
        await EventAsync(other, "Someone Else's Meetup", day: 22);

        (await OrganizerTitlesAsync(profile, OrganizerEventsPeriod.Upcoming)).Should().Equal("Sooner Meetup", "Later Meetup");
        (await OrganizerTitlesAsync(otherProfile, OrganizerEventsPeriod.Upcoming)).Should().Equal("Someone Else's Meetup");

        // The same filter is available on the main search.
        var search = await Discovery.SearchAsync(new EventSearchCriteria(OrganizerId: profile), new PageRequest(1, 20), None);
        search.Items.Select(c => c.Title).Should().Equal("Sooner Meetup", "Later Meetup");
    }

    [Fact]
    public async Task Past_lists_ended_events_most_recent_first_without_cancelled_ones()
    {
        var (user, profile) = await OrganizerAsync();
        await EventAsync(user, "March 10", day: 10);
        var completed = await EventAsync(user, "March 15", day: 15);
        var cancelled = await EventAsync(user, "March 18", day: 18);
        await Events.CancelAsync(user, cancelled.Id, "The speaker could not travel.", None);
        await EventAsync(user, "March 25", day: 25);

        _host.Clock.Now = new DateTimeOffset(2027, 3, 20, 0, 0, 0, TimeSpan.Zero);
        await Events.CompleteAsync(user, completed.Id, None);

        (await OrganizerTitlesAsync(profile, OrganizerEventsPeriod.Past)).Should().Equal("March 15", "March 10");
        (await OrganizerTitlesAsync(profile, OrganizerEventsPeriod.Upcoming)).Should().Equal("March 25");

        _host.Clock.Now = April2027;
        var past = await Discovery.ListOrganizerEventsAsync(profile, OrganizerEventsPeriod.Past, new PageRequest(1, 20), None);
        past.Items.Select(c => c.Title).Should().Equal("March 25", "March 15", "March 10");
        past.Items.Should().OnlyContain(c => !c.HasAvailability);
    }

    [Fact]
    public async Task Unknown_and_suspended_organizers_are_not_found()
    {
        var (user, profile) = await OrganizerAsync();
        await EventAsync(user, "Hybrid Summit");

        var unknown = () => Discovery.ListOrganizerEventsAsync(Guid.NewGuid(), OrganizerEventsPeriod.Upcoming, new PageRequest(1, 20), None);
        (await unknown.Should().ThrowAsync<DomainException>()).Which.Code.Should().Be(ErrorCodes.NotFound);

        await SuspendAsync(user);
        var suspended = () => Discovery.ListOrganizerEventsAsync(profile, OrganizerEventsPeriod.Upcoming, new PageRequest(1, 20), None);
        (await suspended.Should().ThrowAsync<DomainException>()).Which.Code.Should().Be(ErrorCodes.NotFound);
    }

    [Theory]
    [InlineData(null, OrganizerEventsPeriod.Upcoming)]
    [InlineData("", OrganizerEventsPeriod.Upcoming)]
    [InlineData(" Upcoming ", OrganizerEventsPeriod.Upcoming)]
    [InlineData("PAST", OrganizerEventsPeriod.Past)]
    public void The_period_parameter_is_parsed_leniently(string? period, OrganizerEventsPeriod expected) =>
        new ListOrganizerEventsRequest { Period = period }.ToPeriod().Should().Be(expected);

    [Fact]
    public void An_unknown_period_is_reported_by_name()
    {
        var act = () => new ListOrganizerEventsRequest { Period = "someday" }.ToPeriod();

        act.Should().Throw<DomainException>().Which.Errors.Keys.Should().Equal("period");
    }
}
