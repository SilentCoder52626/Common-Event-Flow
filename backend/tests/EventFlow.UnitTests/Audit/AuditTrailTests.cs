using System.Text.Json;
using EventFlow.Application.Catalog;
using EventFlow.Application.Common;
using EventFlow.Application.Identity;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Identity;
using EventFlow.Infrastructure.Audit;
using EventFlow.Infrastructure.Persistence;
using EventFlow.UnitTests.Catalog;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace EventFlow.UnitTests.Audit;

public sealed class AuditTrailTests : IAsyncDisposable
{
    private static readonly Guid Technology = Guid.Parse("0b6c1f0a-1d1e-4c51-9a01-000000000001");

    private readonly IdentityTestHost _host = new();

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private AppDbContext Db => _host.Get<AppDbContext>();

    private Task<List<AuditEntry>> EntriesAsync(string? action = null) =>
        Db.AuditLog.AsNoTracking().Where(a => action == null || a.Action == action).OrderBy(a => a.CreatedAtUtc).ToListAsync();

    private static JsonElement Json(string? value) => JsonDocument.Parse(value!).RootElement;

    private async Task<(Guid Owner, OrganizerEventView Event)> EventAsync(EventDraftDetails? details = null)
    {
        await _host.SeedAsync();
        var owner = (await _host.RegisterAsync()).Id;
        _host.CurrentUser.UserId = owner; // the organizer is the signed-in user
        var created = await _host.Get<IOrganizerEventService>().CreateDraftAsync(
            owner, details ?? EventDraftTests.Valid(categoryId: Technology), CancellationToken.None);
        return (owner, created);
    }

    [Fact]
    public async Task An_entry_records_actor_target_time_correlation_and_values()
    {
        _host.CurrentUser.UserId = Guid.NewGuid();
        var target = Guid.NewGuid();

        _host.Get<IAuditTrail>().Record("test.action", "Thing", target, new { a = 1 }, new { a = 2 });
        await Db.SaveChangesAsync();

        var entry = (await EntriesAsync()).Single();
        entry.ActorUserId.Should().Be(_host.CurrentUser.UserId);
        entry.EntityType.Should().Be("Thing");
        entry.EntityId.Should().Be(target);
        entry.CorrelationId.Should().Be("test-correlation-id");
        entry.CreatedAtUtc.Should().Be(_host.Clock.Now);
        entry.BeforeJson.Should().Be("{\"a\":1}");
        entry.AfterJson.Should().Be("{\"a\":2}");
    }

    [Fact]
    public async Task Entries_are_saved_only_together_with_the_change()
    {
        _host.Get<IAuditTrail>().Record("test.action", "Thing", Guid.NewGuid());

        (await EntriesAsync()).Should().BeEmpty("nothing is written until the unit of work is saved");
    }

    [Fact]
    public async Task Entries_cannot_be_changed_or_deleted()
    {
        _host.Get<IAuditTrail>().Record("test.action", "Thing", Guid.NewGuid());
        await Db.SaveChangesAsync();
        var entry = await Db.AuditLog.SingleAsync();

        entry.Action = "tampered";
        (await ((Func<Task>)(() => Db.SaveChangesAsync())).Should().ThrowAsync<InvalidOperationException>())
            .Which.Message.Should().Contain("append-only");

        Db.Entry(entry).State = EntityState.Unchanged;
        Db.AuditLog.Remove(entry);
        await ((Func<Task>)(() => Db.SaveChangesAsync())).Should().ThrowAsync<InvalidOperationException>();
    }

    // ---- What the services record --------------------------------------------------------------

    [Fact]
    public async Task Creating_an_event_is_recorded_by_its_organizer()
    {
        var (owner, e) = await EventAsync();

        var entry = (await EntriesAsync(AuditActions.EventCreated)).Single();
        entry.ActorUserId.Should().Be(owner);
        entry.EntityId.Should().Be(e.Id);
        Json(entry.AfterJson).GetProperty("title").GetString().Should().Be("Kathmandu Tech Meetup");
    }

    [Fact]
    public async Task Status_changes_record_before_and_after_with_the_cancellation_reason()
    {
        var (owner, e) = await EventAsync();

        await _host.Get<IOrganizerEventService>().CancelAsync(owner, e.Id, "Cancelled because the hall is flooded.", CancellationToken.None);

        var entry = (await EntriesAsync(AuditActions.EventStatusChanged)).Single();
        Json(entry.BeforeJson).GetProperty("status").GetString().Should().Be("Draft");
        Json(entry.AfterJson).GetProperty("status").GetString().Should().Be("Cancelled");
        Json(entry.AfterJson).GetProperty("reason").GetString().Should().Be("Cancelled because the hall is flooded.");
    }

    [Fact]
    public async Task A_refused_change_leaves_no_audit_entry()
    {
        var (owner, e) = await EventAsync(); // no venue, no organizer profile: cannot publish

        await ((Func<Task>)(() => _host.Get<IOrganizerEventService>().PublishAsync(owner, e.Id, CancellationToken.None)))
            .Should().ThrowAsync<DomainException>();

        (await EntriesAsync(AuditActions.EventStatusChanged)).Should().BeEmpty();
    }

    [Fact]
    public async Task Detail_edits_record_only_the_fields_that_changed()
    {
        var (owner, e) = await EventAsync();

        await _host.Get<IOrganizerEventService>().UpdateDetailsAsync(
            owner, e.Id, EventDraftTests.Valid(title: "Kathmandu AI Meetup", capacity: 200, categoryId: Technology), e.Version, CancellationToken.None);

        var entry = (await EntriesAsync(AuditActions.EventDetailsUpdated)).Single();
        Json(entry.BeforeJson).EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo("title", "capacity");
        Json(entry.AfterJson).GetProperty("capacity").GetInt32().Should().Be(200);
    }

    [Fact]
    public async Task Location_changes_never_record_the_private_join_link()
    {
        var (owner, e) = await EventAsync();

        await _host.Get<IOrganizerEventService>().SetLocationAsync(
            owner, e.Id, EventMode.Online, null, EventLocationTests.Online(), CancellationToken.None);

        var entry = (await EntriesAsync(AuditActions.EventLocationUpdated)).Single();
        (entry.BeforeJson + entry.AfterJson).Should().NotContain("zoom.us").And.NotContain("TopSecretPass").And.NotContain("445566");
        Json(entry.AfterJson).GetProperty("mode").GetString().Should().Be("Online");
        Json(entry.AfterJson).GetProperty("joinLinkFingerprint").GetString().Should().MatchRegex("^[0-9a-f]{8}$");
    }

    [Fact]
    public async Task Policy_changes_record_old_and_new_versions()
    {
        var (owner, e) = await EventAsync();

        await _host.Get<IEventPolicyService>().UpdateAsync(
            owner, e.Id, 1, new PolicyDetails(true, 72, 50, true, false, "Half refund."), CancellationToken.None);

        var entry = (await EntriesAsync(AuditActions.EventPolicyChanged)).Single();
        Json(entry.BeforeJson).GetProperty("refundPercent").GetInt32().Should().Be(0);
        Json(entry.AfterJson).GetProperty("version").GetInt32().Should().Be(2);
        Json(entry.AfterJson).GetProperty("refundPercent").GetInt32().Should().Be(50);
    }

    [Fact]
    public async Task Category_changes_are_recorded()
    {
        var categories = _host.Get<ICategoryService>();
        var created = await categories.CreateAsync(new CategoryDetails("Photography", null, null, 5, true), CancellationToken.None);

        await categories.UpdateAsync(created.Id, new CategoryDetails("Photography", null, null, 5, false), CancellationToken.None);

        (await EntriesAsync(AuditActions.CategoryCreated)).Should().ContainSingle();
        var update = (await EntriesAsync(AuditActions.CategoryUpdated)).Single();
        Json(update.AfterJson).EnumerateObject().Select(p => p.Name).Should().Equal("isActive");
    }

    [Fact]
    public async Task Role_grants_from_the_operator_command_are_recorded_as_system_actions()
    {
        await _host.SeedAsync();
        var user = (await _host.RegisterAsync()).Id;
        _host.CurrentUser.UserId = null; // operator CLI: no signed-in user

        await _host.Get<IRoleAdministration>().GrantAsync("asha@example.com", PlatformRoles.Admin, CancellationToken.None);
        await _host.Get<IRoleAdministration>().RevokeAsync("asha@example.com", PlatformRoles.Admin, CancellationToken.None);

        var changes = (await EntriesAsync(AuditActions.UserRoleChanged)).OrderBy(e => e.CreatedAtUtc).ThenBy(e => e.Id).ToList();
        changes.Should().HaveCount(2).And.OnlyContain(e => e.ActorUserId == null && e.EntityId == user);
        var roles = changes.Select(e => (Json(e.BeforeJson).GetProperty("role").GetString(), Json(e.AfterJson).GetProperty("role").GetString())).ToList();
        roles.Should().BeEquivalentTo([("User", "Admin"), ("Admin", "User")]);
        changes.Should().OnlyContain(e => Json(e.AfterJson).GetProperty("reason").GetString()!.Contains("operator command"));
    }
}
