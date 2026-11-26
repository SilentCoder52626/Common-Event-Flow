using EventFlow.Application.Catalog;
using EventFlow.Application.Common;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common.Errors;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace EventFlow.UnitTests.Catalog;

public sealed class OrganizerEventServiceTests : IAsyncDisposable
{
    private static readonly Guid Technology = Guid.Parse("0b6c1f0a-1d1e-4c51-9a01-000000000001");

    private readonly IdentityTestHost _host = new();

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private IOrganizerEventService Events => _host.Get<IOrganizerEventService>();

    private static EventDraftDetails Draft(string title = "Kathmandu Tech Meetup", int month = 3, Guid? categoryId = null) =>
        EventDraftTests.Valid(title: title, categoryId: categoryId ?? Technology,
            starts: new DateTime(2027, month, 20, 18, 0, 0), ends: new DateTime(2027, month, 20, 21, 0, 0));

    private async Task<Guid> OrganizerAsync(string email = "asha@example.com")
    {
        await _host.SeedAsync();
        return (await _host.RegisterAsync(email)).Id;
    }

    private static async Task<DomainException> FailsAsync(Func<Task> act) =>
        (await act.Should().ThrowAsync<DomainException>()).Which;

    [Fact]
    public async Task Create_returns_the_draft_with_utc_and_local_times()
    {
        var organizer = await OrganizerAsync();

        var created = await Events.CreateDraftAsync(organizer, Draft(), CancellationToken.None);

        created.Status.Should().Be(EventStatus.Draft);
        created.Category.Name.Should().Be("Technology");
        created.StartsAt.Utc.Should().Be(new DateTimeOffset(2027, 3, 20, 12, 15, 0, TimeSpan.Zero));
        created.StartsAt.Local.Should().Be(new DateTimeOffset(2027, 3, 20, 18, 0, 0, new TimeSpan(5, 45, 0)));
        created.StartsAt.Local.Offset.Should().Be(new TimeSpan(5, 45, 0));
        created.CreatedAtUtc.Should().Be(_host.Clock.Now);
    }

    [Fact]
    public async Task The_owner_can_read_their_draft()
    {
        var organizer = await OrganizerAsync();
        var created = await Events.CreateDraftAsync(organizer, Draft(), CancellationToken.None);

        (await Events.GetAsync(organizer, created.Id, CancellationToken.None)).Should().BeEquivalentTo(created);
    }

    [Fact]
    public async Task Other_users_are_forbidden_from_someone_elses_draft()
    {
        var owner = await OrganizerAsync();
        var other = (await _host.RegisterAsync("bikash@example.com")).Id;
        var created = await Events.CreateDraftAsync(owner, Draft(), CancellationToken.None);

        var error = await FailsAsync(() => Events.GetAsync(other, created.Id, CancellationToken.None));

        error.Code.Should().Be(ErrorCodes.ForbiddenEventAccess);
        error.Type.Should().Be(ErrorType.Forbidden);
        (await Events.ListAsync(other, new PageRequest(), CancellationToken.None)).TotalCount.Should().Be(0);
    }

    [Fact]
    public async Task Unknown_and_inactive_categories_are_refused()
    {
        var organizer = await OrganizerAsync();
        var categories = _host.Get<ICategoryService>();
        var hidden = await categories.CreateAsync(new CategoryDetails("Hidden Things", null, null, 1, false), CancellationToken.None);

        (await FailsAsync(() => Events.CreateDraftAsync(organizer, Draft(categoryId: Guid.NewGuid()), CancellationToken.None)))
            .Errors.Should().ContainKey("categoryId");
        (await FailsAsync(() => Events.CreateDraftAsync(organizer, Draft(categoryId: hidden.Id), CancellationToken.None)))
            .Errors.Should().ContainKey("categoryId");
    }

    [Fact]
    public async Task My_events_are_listed_soonest_first_with_paging()
    {
        var organizer = await OrganizerAsync();
        foreach (var month in new[] { 6, 3, 9, 4, 5 })
        {
            await Events.CreateDraftAsync(organizer, Draft($"Meetup month {month}", month), CancellationToken.None);
        }

        var first = await Events.ListAsync(organizer, new PageRequest(page: 1, pageSize: 2), CancellationToken.None);
        var last = await Events.ListAsync(organizer, new PageRequest(page: 3, pageSize: 2), CancellationToken.None);

        first.TotalCount.Should().Be(5);
        first.TotalPages.Should().Be(3);
        first.HasNextPage.Should().BeTrue();
        first.Items.Select(e => e.Title).Should().Equal("Meetup month 3", "Meetup month 4");
        last.Items.Select(e => e.Title).Should().Equal("Meetup month 9");
        last.HasNextPage.Should().BeFalse();
    }

    [Theory]
    [InlineData(0, 0, 1, 1)]
    [InlineData(-3, 500, 1, 100)]
    [InlineData(2, 25, 2, 25)]
    public void Page_requests_are_clamped_to_safe_bounds(int page, int size, int expectedPage, int expectedSize)
    {
        var request = new PageRequest(page, size);

        request.Page.Should().Be(expectedPage);
        request.PageSize.Should().Be(expectedSize);
    }

    [Fact]
    public async Task A_hybrid_event_keeps_its_venue_and_online_access_when_read_back()
    {
        var organizer = await OrganizerAsync();
        var created = await Events.CreateDraftAsync(
            organizer,
            Draft() with { Mode = EventMode.Hybrid, Venue = EventLocationTests.Venue(), Online = EventLocationTests.Online() },
            CancellationToken.None);

        await using var scope = _host.NewScope();
        var fresh = await scope.ServiceProvider.GetRequiredService<IOrganizerEventService>()
            .GetAsync(organizer, created.Id, CancellationToken.None);

        fresh.Venue!.VenueName.Should().Be("Hotel Annapurna");
        fresh.Online!.JoinUrl.Should().StartWith("https://zoom.us/j/");
        fresh.MissingForPublish.Should().ContainSingle("the location is complete; only tickets are missing")
            .Which.Should().Contain("ticket type");
    }

    [Fact]
    public async Task Changing_the_location_switches_mode_and_records_the_update()
    {
        var organizer = await OrganizerAsync();
        var created = await Events.CreateDraftAsync(organizer, Draft() with { Venue = EventLocationTests.Venue() }, CancellationToken.None);
        _host.Clock.Advance(TimeSpan.FromMinutes(10));

        // A separate request, as in production (each request has its own database context).
        await using var request = _host.NewScope();
        var updated = await request.ServiceProvider.GetRequiredService<IOrganizerEventService>().SetLocationAsync(
            organizer, created.Id, EventMode.Online, null, EventLocationTests.Online(), CancellationToken.None);

        updated.Mode.Should().Be(EventMode.Online);
        updated.Venue.Should().BeNull();
        updated.Online!.Platform.Should().Be(MeetingPlatform.Zoom);
        updated.UpdatedAtUtc.Should().Be(_host.Clock.Now);

        await using var scope = _host.NewScope();
        (await scope.ServiceProvider.GetRequiredService<IOrganizerEventService>().GetAsync(organizer, created.Id, CancellationToken.None))
            .Venue.Should().BeNull("the venue row is removed, not just hidden");
    }

    [Fact]
    public async Task Only_the_owner_can_change_the_location()
    {
        var owner = await OrganizerAsync();
        var other = (await _host.RegisterAsync("bikash@example.com")).Id;
        var created = await Events.CreateDraftAsync(owner, Draft(), CancellationToken.None);

        (await FailsAsync(() => Events.SetLocationAsync(other, created.Id, EventMode.Online, null, EventLocationTests.Online(), CancellationToken.None)))
            .Code.Should().Be(ErrorCodes.ForbiddenEventAccess);
        (await Events.GetAsync(owner, created.Id, CancellationToken.None)).Mode.Should().Be(EventMode.Physical, "nothing changed");
    }

    [Fact]
    public async Task Changing_only_the_venue_still_records_the_update()
    {
        var organizer = await OrganizerAsync();
        var created = await Events.CreateDraftAsync(organizer, Draft() with { Venue = EventLocationTests.Venue() }, CancellationToken.None);
        _host.Clock.Advance(TimeSpan.FromMinutes(3));

        var moved = await Events.SetLocationAsync(
            organizer, created.Id, EventMode.Physical,
            EventLocationTests.Venue() with { VenueName = "Nepal Academy Hall", City = "Lalitpur" }, null, CancellationToken.None);

        moved.Venue!.City.Should().Be("Lalitpur");
        moved.UpdatedAtUtc.Should().Be(_host.Clock.Now, "the event itself is marked changed when only its venue changes");

        await using var scope = _host.NewScope();
        (await scope.ServiceProvider.GetRequiredService<IOrganizerEventService>().GetAsync(organizer, created.Id, CancellationToken.None))
            .Venue!.VenueName.Should().Be("Nepal Academy Hall");
    }

    // ---- Status changes ------------------------------------------------------------------------

    private async Task<OrganizerEventView> PublishableDraftAsync(Guid organizer)
    {
        var draft = await Events.CreateDraftAsync(organizer, Draft() with { Venue = EventLocationTests.Venue() }, CancellationToken.None);
        await AddTicketAsync(organizer, draft.Id);
        return await Events.GetAsync(organizer, draft.Id, CancellationToken.None);
    }

    private Task<EventFlow.Application.Inventory.TicketTypeView> AddTicketAsync(Guid organizer, Guid eventId) =>
        _host.Get<EventFlow.Application.Inventory.ITicketTypeService>().CreateAsync(
            organizer, eventId, EventFlow.UnitTests.Inventory.TicketTypeTests.Details(), CancellationToken.None);

    private async Task CreateOrganizerProfileAsync(Guid organizer) =>
        await _host.Get<EventFlow.Application.Organizers.IOrganizerProfileService>().CreateAsync(
            organizer, new EventFlow.Domain.Organizers.OrganizerProfileDetails("KTM Tech", null, null, null, null, null, null),
            CancellationToken.None);

    [Fact]
    public async Task Publishing_requires_an_organizer_profile()
    {
        var organizer = await OrganizerAsync();
        var draft = await PublishableDraftAsync(organizer);

        var error = await FailsAsync(() => Events.PublishAsync(organizer, draft.Id, CancellationToken.None));

        error.Code.Should().Be(ErrorCodes.EventNotPublishable);
        error.Errors["publish"].Should().ContainSingle(m => m.Contains("organizer profile"));
    }

    [Fact]
    public async Task A_complete_draft_publishes_and_offers_the_next_moves()
    {
        var organizer = await OrganizerAsync();
        await CreateOrganizerProfileAsync(organizer);
        var draft = await PublishableDraftAsync(organizer);
        draft.NextStatuses.Should().Equal(EventStatus.Published, EventStatus.Cancelled);

        var published = await Events.PublishAsync(organizer, draft.Id, CancellationToken.None);

        published.Status.Should().Be(EventStatus.Published);
        published.PublishedAtUtc.Should().Be(_host.Clock.Now);
        published.NextStatuses.Should().Equal(EventStatus.Unpublished, EventStatus.Cancelled, EventStatus.Completed);
    }

    [Fact]
    public async Task Publishing_fails_if_the_category_was_deactivated_meanwhile()
    {
        var organizer = await OrganizerAsync();
        await CreateOrganizerProfileAsync(organizer);
        var categories = _host.Get<ICategoryService>();
        var temp = await categories.CreateAsync(new CategoryDetails("Pop-up Markets", null, null, 5, true), CancellationToken.None);
        var draft = await Events.CreateDraftAsync(
            organizer, Draft(categoryId: temp.Id) with { Venue = EventLocationTests.Venue() }, CancellationToken.None);
        await categories.UpdateAsync(temp.Id, new CategoryDetails("Pop-up Markets", null, null, 5, false), CancellationToken.None);

        (await FailsAsync(() => Events.PublishAsync(organizer, draft.Id, CancellationToken.None)))
            .Errors["publish"].Should().ContainSingle(m => m.Contains("category"));
    }

    [Fact]
    public async Task Cancel_is_persisted_with_its_reason_and_is_final()
    {
        var organizer = await OrganizerAsync();
        var draft = await PublishableDraftAsync(organizer);

        var cancelled = await Events.CancelAsync(organizer, draft.Id, "Speaker unavailable; we will reschedule.", CancellationToken.None);

        cancelled.Status.Should().Be(EventStatus.Cancelled);
        cancelled.CancellationReason.Should().Be("Speaker unavailable; we will reschedule.");
        cancelled.NextStatuses.Should().BeEmpty();
        (await FailsAsync(() => Events.PublishAsync(organizer, draft.Id, CancellationToken.None)))
            .Code.Should().Be(ErrorCodes.InvalidStatusTransition);
    }

    [Fact]
    public async Task Other_users_cannot_change_the_status()
    {
        var owner = await OrganizerAsync();
        var other = (await _host.RegisterAsync("bikash@example.com")).Id;
        var draft = await PublishableDraftAsync(owner);

        (await FailsAsync(() => Events.CancelAsync(other, draft.Id, "Not my event but cancelling.", CancellationToken.None)))
            .Code.Should().Be(ErrorCodes.ForbiddenEventAccess);
        (await Events.GetAsync(owner, draft.Id, CancellationToken.None)).Status.Should().Be(EventStatus.Draft);
    }

    // ---- Editing with version checks -----------------------------------------------------------

    [Fact]
    public async Task Editing_with_the_current_version_succeeds_and_returns_a_new_version()
    {
        var organizer = await OrganizerAsync();
        var created = await Events.CreateDraftAsync(organizer, Draft(), CancellationToken.None);

        var updated = await Events.UpdateDetailsAsync(
            organizer, created.Id, Draft("Kathmandu Tech Meetup: March"), created.Version, CancellationToken.None);

        updated.Title.Should().Be("Kathmandu Tech Meetup: March");
        updated.Version.Should().NotBe(created.Version);
    }

    [Fact]
    public async Task Editing_from_an_outdated_version_is_refused()
    {
        var organizer = await OrganizerAsync();
        var created = await Events.CreateDraftAsync(organizer, Draft(), CancellationToken.None);
        await Events.UpdateDetailsAsync(organizer, created.Id, Draft("First edit"), created.Version, CancellationToken.None);

        var error = await FailsAsync(() => Events.UpdateDetailsAsync(
            organizer, created.Id, Draft("Second edit, from a stale screen"), created.Version, CancellationToken.None));

        error.Code.Should().Be(ErrorCodes.StaleVersion);
        error.Type.Should().Be(ErrorType.Conflict);
        (await Events.GetAsync(organizer, created.Id, CancellationToken.None)).Title.Should().Be("First edit");
    }

    [Fact]
    public async Task Two_editors_saving_from_the_same_version_cannot_both_win()
    {
        var organizer = await OrganizerAsync();
        var created = await Events.CreateDraftAsync(organizer, Draft(), CancellationToken.None);
        await using var editorA = _host.NewScope();
        await using var editorB = _host.NewScope();
        var a = editorA.ServiceProvider.GetRequiredService<IOrganizerEventService>();
        var b = editorB.ServiceProvider.GetRequiredService<IOrganizerEventService>();

        await a.UpdateDetailsAsync(organizer, created.Id, Draft("Editor A"), created.Version, CancellationToken.None);
        var error = await FailsAsync(() => b.UpdateDetailsAsync(organizer, created.Id, Draft("Editor B"), created.Version, CancellationToken.None));

        error.Code.Should().Be(ErrorCodes.StaleVersion);
        (await Events.GetAsync(organizer, created.Id, CancellationToken.None)).Title.Should().Be("Editor A");
    }

    [Fact]
    public async Task Location_and_status_changes_also_move_the_version_forward()
    {
        var organizer = await OrganizerAsync();
        var created = await Events.CreateDraftAsync(organizer, Draft(), CancellationToken.None);

        var located = await Events.SetLocationAsync(organizer, created.Id, EventMode.Physical, EventLocationTests.Venue(), null, CancellationToken.None);
        await CreateOrganizerProfileAsync(organizer);
        await AddTicketAsync(organizer, created.Id);
        var published = await Events.PublishAsync(organizer, created.Id, CancellationToken.None);

        new[] { created.Version, located.Version, published.Version }.Should().OnlyHaveUniqueItems();
        (await FailsAsync(() => Events.UpdateDetailsAsync(organizer, created.Id, Draft("Stale"), located.Version, CancellationToken.None)))
            .Code.Should().Be(ErrorCodes.StaleVersion);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-version")]
    public async Task Edits_without_a_valid_version_are_rejected(string? version)
    {
        var organizer = await OrganizerAsync();
        var created = await Events.CreateDraftAsync(organizer, Draft(), CancellationToken.None);

        (await FailsAsync(() => Events.UpdateDetailsAsync(organizer, created.Id, Draft(), version, CancellationToken.None)))
            .Errors.Should().ContainKey("version");
    }

    [Fact]
    public async Task Switching_to_an_inactive_category_is_refused_but_keeping_one_is_fine()
    {
        var organizer = await OrganizerAsync();
        var categories = _host.Get<ICategoryService>();
        var retiring = await categories.CreateAsync(new CategoryDetails("Retiring Soon", null, null, 5, true), CancellationToken.None);
        var hidden = await categories.CreateAsync(new CategoryDetails("Already Hidden", null, null, 5, false), CancellationToken.None);
        var created = await Events.CreateDraftAsync(organizer, Draft(categoryId: retiring.Id), CancellationToken.None);
        await categories.UpdateAsync(retiring.Id, new CategoryDetails("Retiring Soon", null, null, 5, false), CancellationToken.None);

        var kept = await Events.UpdateDetailsAsync(organizer, created.Id, Draft("Renamed", categoryId: retiring.Id), created.Version, CancellationToken.None);
        kept.Title.Should().Be("Renamed");

        (await FailsAsync(() => Events.UpdateDetailsAsync(organizer, created.Id, Draft(categoryId: hidden.Id), kept.Version, CancellationToken.None)))
            .Errors.Should().ContainKey("categoryId");
    }
}
