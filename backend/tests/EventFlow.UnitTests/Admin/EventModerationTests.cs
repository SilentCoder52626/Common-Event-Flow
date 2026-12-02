using EventFlow.Application.Admin;
using EventFlow.Application.Catalog;
using EventFlow.Application.Common;
using EventFlow.Application.Inventory;
using EventFlow.Application.Organizers;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Inventory;
using EventFlow.Domain.Organizers;
using EventFlow.Infrastructure.Admin;
using EventFlow.Infrastructure.Persistence;
using EventFlow.UnitTests.Catalog;
using EventFlow.UnitTests.Inventory;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace EventFlow.UnitTests.Admin;

/// <summary>Administrators hiding, suspending, restoring and removing events (Phase 9.4, FR-ADM-02/03).</summary>
public sealed class EventModerationTests : IAsyncDisposable
{
    private static readonly Guid Technology = Guid.Parse("0b6c1f0a-1d1e-4c51-9a01-000000000001");
    private static readonly CancellationToken None = CancellationToken.None;
    private const string Reason = "Reported as a scam by three attendees.";

    private readonly IdentityTestHost _host = new();
    private Guid _owner;
    private Guid _admin;

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private AppDbContext Db => _host.Get<AppDbContext>();

    private IOrganizerEventService Events => _host.Get<IOrganizerEventService>();

    private IEventDiscoveryService Discovery => _host.Get<IEventDiscoveryService>();

    private AdminEventService Admin => new(Db, _host.Get<IAuditTrail>(), TestNotifications.For(_host), _host.Clock, NullLogger<AdminEventService>.Instance);

    private async Task<OrganizerEventView> PublishedAsync(string title = "Kathmandu Design Sprint", bool publish = true)
    {
        if (_owner == Guid.Empty)
        {
            await _host.SeedAsync();
            _owner = (await _host.RegisterAsync("organizer@example.com", name: "Kiran Shrestha")).Id;
            _admin = (await _host.RegisterAsync("admin@example.com", name: "Mira Admin")).Id;
            await _host.Get<IOrganizerProfileService>().CreateAsync(_owner, new OrganizerProfileDetails("KTM Tech Circle", null, null, null, null, null, null), None);
        }
        var e = await Events.CreateDraftAsync(_owner,
            EventDraftTests.Valid(title: title, categoryId: Technology, starts: new DateTime(2027, 3, 20, 18, 0, 0), ends: new DateTime(2027, 3, 20, 21, 0, 0))
                with
            { Venue = EventLocationTests.Venue() }, None);
        await _host.Get<ITicketTypeService>().CreateAsync(_owner, e.Id, TicketTypeTests.Details("General", price: 0m, quantity: 20), None);
        return publish ? await Events.PublishAsync(_owner, e.Id, None) : e;
    }

    private async Task<string[]> ListedAsync() =>
        (await Discovery.SearchAsync(new EventSearchCriteria(), new PageRequest(), None)).Items.Select(c => c.Title).ToArray();

    private static async Task<DomainException> FailsAsync(Func<Task> act) => (await act.Should().ThrowAsync<DomainException>()).Which;

    // ---- The rule on its own -------------------------------------------------------------------------

    [Fact]
    public async Task Every_moderation_needs_a_reason_and_a_change()
    {
        var e = await PublishedAsync();

        (await FailsAsync(() => Admin.ModerateAsync(_admin, e.Id, ModerationAction.Hide, "  spam  ", None))).Errors.Should().ContainKey("reason");
        (await FailsAsync(() => Admin.ModerateAsync(_admin, e.Id, ModerationAction.Restore, Reason, None))).Code.Should().Be(ErrorCodes.InvalidStatusTransition);
        await Admin.ModerateAsync(_admin, e.Id, ModerationAction.Hide, Reason, None);
        (await FailsAsync(() => Admin.ModerateAsync(_admin, e.Id, ModerationAction.Hide, Reason, None))).Code.Should().Be(ErrorCodes.InvalidStatusTransition);
        (await FailsAsync(() => Admin.ModerateAsync(_admin, Guid.NewGuid(), ModerationAction.Hide, Reason, None))).Code.Should().Be(ErrorCodes.NotFound);
        (await FailsAsync(() => Admin.ModerateAsync(_admin, e.Id, (ModerationAction)42, Reason, None))).Code.Should().Be(ErrorCodes.ValidationFailed);
    }

    [Fact]
    public async Task A_draft_has_never_been_public_so_there_is_nothing_to_hide()
    {
        var draft = await PublishedAsync(publish: false);

        (await FailsAsync(() => Admin.ModerateAsync(_admin, draft.Id, ModerationAction.Suspend, Reason, None))).Code.Should().Be(ErrorCodes.InvalidStatusTransition);
    }

    // ---- What visitors see ---------------------------------------------------------------------------

    [Fact]
    public async Task A_hidden_event_leaves_search_but_its_link_still_works()
    {
        var e = await PublishedAsync();
        await PublishedAsync("Pokhara Product Day");

        var row = await Admin.ModerateAsync(_admin, e.Id, ModerationAction.Hide, Reason, None);

        row.Moderation.Should().Be(EventModeration.Hidden);
        (await ListedAsync()).Should().Equal("Pokhara Product Day");
        (await Discovery.ListAsync(EventListing.Upcoming, 10, None)).Select(c => c.Title).Should().Equal("Pokhara Product Day");
        (await Discovery.GetBySlugAsync(e.Slug, None)).Title.Should().Be("Kathmandu Design Sprint");
        (await _host.Get<IEventAvailabilityService>().GetAsync(e.Id, None)).Should().NotBeNull("people with the link can still book");
    }

    [Fact]
    public async Task A_suspended_event_is_gone_from_the_public_site_and_cannot_be_booked_or_featured()
    {
        var e = await PublishedAsync();

        await Admin.ModerateAsync(_admin, e.Id, ModerationAction.Suspend, Reason, None);

        (await ListedAsync()).Should().BeEmpty();
        (await FailsAsync(() => Discovery.GetBySlugAsync(e.Slug, None))).Code.Should().Be(ErrorCodes.NotFound);
        (await FailsAsync(() => _host.Get<IEventAvailabilityService>().GetAsync(e.Id, None))).Code.Should().Be(ErrorCodes.NotFound);
        (await FailsAsync(() => Discovery.GetAttendeeFormAsync(e.Id, None))).Code.Should().Be(ErrorCodes.NotFound);
        (await FailsAsync(() => _host.Get<IFeaturedEventService>().FeatureAsync(e.Id, _admin, None))).Code.Should().Be(ErrorCodes.EventNotFeaturable);
        var evt = await Db.Events.AsNoTracking().SingleAsync(x => x.Id == e.Id);
        Bookability.ForEvent(evt, _host.Clock.GetUtcNow()).Should().Be(EventBookingState.NotPublished);
    }

    [Fact]
    public async Task The_organizer_sees_why_and_cannot_republish_a_suspended_event_until_it_is_restored()
    {
        var e = await PublishedAsync();
        await Admin.ModerateAsync(_admin, e.Id, ModerationAction.Suspend, Reason, None);

        var mine = await Events.GetAsync(_owner, e.Id, None);
        mine.Moderation.Should().Be(EventModeration.Suspended);
        mine.ModerationReason.Should().Be(Reason);
        await Events.UnpublishAsync(_owner, e.Id, None);
        var publish = await FailsAsync(() => Events.PublishAsync(_owner, e.Id, None));
        publish.Code.Should().Be(ErrorCodes.EventNotPublishable);
        publish.Errors!["publish"].Should().Contain($"An administrator suspended this event: {Reason}");

        await Admin.ModerateAsync(_admin, e.Id, ModerationAction.Restore, "Organizer showed the venue booking.", None);

        (await Events.PublishAsync(_owner, e.Id, None)).Moderation.Should().Be(EventModeration.None);
        (await Events.GetAsync(_owner, e.Id, None)).ModerationReason.Should().BeNull();
        (await ListedAsync()).Should().Equal("Kathmandu Design Sprint");
    }

    [Fact]
    public async Task Each_action_is_audited_with_its_reason_and_the_organizer_is_told()
    {
        var e = await PublishedAsync();
        _host.CurrentUser.UserId = _admin;
        _host.Email.Clear();

        await Admin.ModerateAsync(_admin, e.Id, ModerationAction.Suspend, Reason, None);

        var entry = await Db.AuditLog.AsNoTracking().SingleAsync(a => a.Action == AuditActions.EventModerated);
        entry.ActorUserId.Should().Be(_admin);
        entry.EntityId.Should().Be(e.Id);
        entry.BeforeJson.Should().Contain("\"moderation\":\"None\"");
        entry.AfterJson.Should().Contain("\"action\":\"Suspend\"").And.Contain(Reason);
        var email = _host.Email.LastTo("organizer@example.com");
        email.Subject.Should().Be("Suspended: Kathmandu Design Sprint");
        email.TextBody.Should().Contain(Reason);
    }

    [Fact]
    public async Task Removing_an_event_cancels_it_as_the_platform_and_tells_its_organizer()
    {
        var e = await PublishedAsync();
        _host.Email.Clear();

        var row = await Admin.ModerateAsync(_admin, e.Id, ModerationAction.Remove, Reason, None);

        row.Status.Should().Be(EventStatus.Cancelled);
        var evt = await Db.Events.AsNoTracking().SingleAsync(x => x.Id == e.Id);
        evt.CancellationReason.Should().Be(Reason);
        var audit = await Db.AuditLog.AsNoTracking().Where(a => a.EntityId == e.Id).ToListAsync();
        audit.Should().ContainSingle(a => a.Action == AuditActions.EventStatusChanged && a.AfterJson!.Contains("Cancelled") && a.AfterJson.Contains(Reason));
        audit.Should().ContainSingle(a => a.Action == AuditActions.EventModerated).Which.AfterJson.Should().Contain("\"action\":\"Remove\"");
        _host.Email.LastTo("organizer@example.com").Subject.Should().Be("Cancelled by an administrator: Kathmandu Design Sprint");
        (await FailsAsync(() => Admin.ModerateAsync(_admin, e.Id, ModerationAction.Remove, Reason, None))).Code.Should().Be(ErrorCodes.InvalidStatusTransition);
    }

    // ---- The administrators' list ----------------------------------------------------------------------

    [Fact]
    public async Task Administrators_find_any_event_by_title_or_organizer_and_by_state()
    {
        var sprint = await PublishedAsync();
        await PublishedAsync("Pokhara Product Day", publish: false);
        await Admin.ModerateAsync(_admin, sprint.Id, ModerationAction.Hide, Reason, None);

        async Task<string[]> Titles(AdminEventQuery q) =>
            (await Admin.SearchAsync(q, new PageRequest(), None)).Items.Select(r => r.Title).ToArray();

        (await Titles(new AdminEventQuery())).Should().BeEquivalentTo("Kathmandu Design Sprint", "Pokhara Product Day");
        (await Titles(new AdminEventQuery("pokhara"))).Should().Equal("Pokhara Product Day");
        (await Titles(new AdminEventQuery("organizer@EXAMPLE"))).Should().HaveCount(2);
        (await Titles(new AdminEventQuery(Status: EventStatus.Draft))).Should().Equal("Pokhara Product Day");
        (await Titles(new AdminEventQuery(Moderation: EventModeration.Hidden))).Should().Equal("Kathmandu Design Sprint");
        (await Titles(new AdminEventQuery("100%_off"))).Should().BeEmpty("wildcards are matched literally");

        var row = (await Admin.SearchAsync(new AdminEventQuery("sprint"), new PageRequest(), None)).Items.Single();
        row.Should().Match<AdminEventRow>(r => r.OrganizerName == "KTM Tech Circle" && r.OrganizerEmail == "organizer@example.com"
            && r.ModerationReason == Reason && r.ConfirmedPlaces == 0);
    }
}
