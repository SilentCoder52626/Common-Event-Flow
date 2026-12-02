using EventFlow.Application.Admin;
using EventFlow.Application.Common;
using EventFlow.Domain.Common.Errors;
using EventFlow.Infrastructure.Admin;
using EventFlow.Infrastructure.Persistence;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;

namespace EventFlow.UnitTests.Admin;

/// <summary>The audit log viewer (Phase 9.5, FR-ADM-06).</summary>
public sealed class AuditLogTests : IAsyncDisposable
{
    private static readonly CancellationToken None = CancellationToken.None;
    private static readonly Guid EventA = Guid.NewGuid();
    private static readonly Guid EventB = Guid.NewGuid();
    private static readonly Guid UserC = Guid.NewGuid();

    private readonly IdentityTestHost _host = new();
    private Guid _admin;
    private Guid _organizer;
    private DateTimeOffset _start;

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private AppDbContext Db => _host.Get<AppDbContext>();

    private AuditLogService Log => new(Db);

    /// <summary>Four entries a minute apart: organizer on A, admin on A, admin on user C, organizer on B.</summary>
    private async Task SeedAsync()
    {
        await _host.SeedAsync();
        _admin = (await _host.RegisterAsync("admin@example.com", name: "Mira Admin")).Id;
        _organizer = (await _host.RegisterAsync("organizer@example.com", name: "Kiran Shrestha")).Id;
        _start = _host.Clock.GetUtcNow();
        await RecordAsync(_organizer, AuditActions.EventStatusChanged, "Event", EventA, new { status = "Draft" }, new { status = "Published" });
        await RecordAsync(_admin, AuditActions.EventModerated, "Event", EventA, new { moderation = "None" }, new { moderation = "Hidden", reason = "Reported as spam." });
        await RecordAsync(_admin, AuditActions.UserSuspended, "User", UserC, null, new { reason = "Ticket touting." });
        await RecordAsync(_organizer, AuditActions.EventStatusChanged, "Event", EventB, null, null);
    }

    private async Task RecordAsync(Guid actor, string action, string type, Guid id, object? before, object? after)
    {
        _host.Clock.Advance(TimeSpan.FromMinutes(1));
        _host.CurrentUser.UserId = actor;
        _host.Get<IAuditTrail>().Record(action, type, id, before, after);
        await Db.SaveChangesAsync(None);
    }

    private async Task<string[]> FindAsync(AuditLogQuery query) =>
        (await Log.SearchAsync(query, new PageRequest(), None)).Items.Select(r => $"{r.Action} {r.EntityId}").ToArray();

    [Fact]
    public async Task Entries_come_newest_first_with_who_did_it_and_the_snapshots()
    {
        await SeedAsync();

        var page = await Log.SearchAsync(new AuditLogQuery(), new PageRequest(1, 3), None);

        page.TotalCount.Should().Be(4);
        page.Items.Select(r => r.Action).Should().Equal(AuditActions.EventStatusChanged, AuditActions.UserSuspended, AuditActions.EventModerated);
        var moderated = page.Items[2];
        moderated.Should().Match<AuditLogRecord>(r => r.ActorUserId == _admin && r.ActorName == "Mira Admin" && r.ActorEmail == "admin@example.com"
            && r.EntityType == "Event" && r.EntityId == EventA);
        moderated.Before!.Value.GetProperty("moderation").GetString().Should().Be("None");
        moderated.After!.Value.GetProperty("reason").GetString().Should().Be("Reported as spam.");
        page.Items[0].Before.Should().BeNull();
        page.Items[0].After.Should().BeNull();
    }

    [Fact]
    public async Task Every_filter_narrows_the_list()
    {
        await SeedAsync();

        (await FindAsync(new AuditLogQuery(Action: " event.status_changed "))).Should().Equal($"event.status_changed {EventB}", $"event.status_changed {EventA}");
        (await FindAsync(new AuditLogQuery(EntityType: "User"))).Should().Equal($"user.suspended {UserC}");
        (await FindAsync(new AuditLogQuery(EntityId: EventA))).Should().Equal($"event.moderated {EventA}", $"event.status_changed {EventA}");
        (await FindAsync(new AuditLogQuery(ActorUserId: _admin))).Should().Equal($"user.suspended {UserC}", $"event.moderated {EventA}");
        (await FindAsync(new AuditLogQuery(From: _start.AddMinutes(2), To: _start.AddMinutes(4))))
            .Should().Equal([$"user.suspended {UserC}", $"event.moderated {EventA}"], "from is inclusive and to exclusive");
        (await FindAsync(new AuditLogQuery(Action: "event.deleted"))).Should().BeEmpty();
    }

    [Fact]
    public async Task A_range_that_ends_before_it_starts_is_refused()
    {
        await SeedAsync();

        var act = () => Log.SearchAsync(new AuditLogQuery(From: _start, To: _start), new PageRequest(), None);

        (await act.Should().ThrowAsync<DomainException>()).Which.Errors.Should().ContainKey("from");
    }

    [Fact]
    public async Task The_action_filter_offers_the_actions_recorded_so_far()
    {
        await SeedAsync();

        (await Log.ActionsAsync(None)).Should().Equal(AuditActions.EventModerated, AuditActions.EventStatusChanged, AuditActions.UserSuspended);
    }
}
