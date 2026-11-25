using EventFlow.Application.Catalog;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common.Errors;
using EventFlow.Infrastructure.Persistence;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EventFlow.UnitTests.Catalog;

public sealed class EventPolicyServiceTests : IAsyncDisposable
{
    private static readonly Guid Technology = Guid.Parse("0b6c1f0a-1d1e-4c51-9a01-000000000001");

    private readonly IdentityTestHost _host = new();

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private IEventPolicyService Policies => _host.Get<IEventPolicyService>();

    private static PolicyDetails NoRefund() => new(true, 72, 0, true, false, "No refunds; tickets are transferable.");

    private async Task<(Guid Owner, OrganizerEventView Event)> EventAsync()
    {
        await _host.SeedAsync();
        var owner = (await _host.RegisterAsync()).Id;
        var created = await _host.Get<IOrganizerEventService>().CreateDraftAsync(
            owner, EventDraftTests.Valid(categoryId: Technology), CancellationToken.None);
        return (owner, created);
    }

    private static async Task<DomainException> FailsAsync(Func<Task> act) =>
        (await act.Should().ThrowAsync<DomainException>()).Which;

    [Fact]
    public async Task Every_new_event_starts_with_the_default_policy()
    {
        var (owner, e) = await EventAsync();

        e.Policy!.Version.Should().Be(1);
        e.Policy.Summary.Should().Be("Cancellation allowed until 24 hours before the event starts, without a refund.");
        (await Policies.GetAsync(owner, e.Id, CancellationToken.None)).Should().BeEquivalentTo(e.Policy);
    }

    [Fact]
    public async Task An_update_adds_version_two_and_keeps_version_one()
    {
        var (owner, e) = await EventAsync();

        var v2 = await Policies.UpdateAsync(owner, e.Id, 1, NoRefund(), CancellationToken.None);

        v2.Version.Should().Be(2);
        v2.Summary.Should().Be("Cancellation allowed until 3 days before the event starts, without a refund.");
        var versions = await _host.Get<AppDbContext>().EventPolicies.AsNoTracking()
            .Where(p => p.EventId == e.Id).OrderBy(p => p.Version).ToListAsync();
        versions.Select(p => p.CancellationDeadlineHours).Should().Equal(24, 72);
        (await _host.Get<IOrganizerEventService>().GetAsync(owner, e.Id, CancellationToken.None)).Policy!.Version.Should().Be(2);
    }

    [Fact]
    public async Task Updating_from_an_outdated_version_is_refused()
    {
        var (owner, e) = await EventAsync();
        await Policies.UpdateAsync(owner, e.Id, 1, NoRefund(), CancellationToken.None);

        (await FailsAsync(() => Policies.UpdateAsync(owner, e.Id, 1, NoRefund(), CancellationToken.None)))
            .Code.Should().Be(ErrorCodes.StaleVersion);
    }

    [Fact]
    public async Task Two_editors_from_the_same_version_cannot_both_create_version_two()
    {
        var (owner, e) = await EventAsync();
        await using var a = _host.NewScope();
        await using var b = _host.NewScope();

        await a.ServiceProvider.GetRequiredService<IEventPolicyService>().UpdateAsync(owner, e.Id, 1, NoRefund(), CancellationToken.None);
        var error = await FailsAsync(() => b.ServiceProvider.GetRequiredService<IEventPolicyService>()
            .UpdateAsync(owner, e.Id, 1, new PolicyDetails(false, null, 0, true, true, null), CancellationToken.None));

        error.Code.Should().Be(ErrorCodes.StaleVersion);
    }

    [Fact]
    public async Task A_version_is_required()
    {
        var (owner, e) = await EventAsync();

        (await FailsAsync(() => Policies.UpdateAsync(owner, e.Id, null, NoRefund(), CancellationToken.None)))
            .Errors.Should().ContainKey("version");
    }

    [Fact]
    public async Task Final_events_keep_their_policy()
    {
        var (owner, e) = await EventAsync();
        await _host.Get<IOrganizerEventService>().CancelAsync(owner, e.Id, "Cancelled due to the national holiday.", CancellationToken.None);

        (await FailsAsync(() => Policies.UpdateAsync(owner, e.Id, 1, NoRefund(), CancellationToken.None)))
            .Code.Should().Be(ErrorCodes.EventNotEditable);
    }

    [Fact]
    public async Task Other_users_can_neither_read_nor_change_the_policy()
    {
        var (_, e) = await EventAsync();
        var other = (await _host.RegisterAsync("bikash@example.com")).Id;

        (await FailsAsync(() => Policies.GetAsync(other, e.Id, CancellationToken.None))).Code.Should().Be(ErrorCodes.ForbiddenEventAccess);
        (await FailsAsync(() => Policies.UpdateAsync(other, e.Id, 1, NoRefund(), CancellationToken.None)))
            .Code.Should().Be(ErrorCodes.ForbiddenEventAccess);
    }

    [Fact]
    public void The_public_view_shows_what_attendees_need_but_not_organizer_settings()
    {
        var e = Event.CreateDraft(Guid.NewGuid(), EventDraftTests.Valid(), new DateTimeOffset(2027, 1, 10, 0, 0, 0, TimeSpan.Zero));
        var category = EventCategory.Create(new CategoryDetails("Technology", null, null, 1, true));
        var policy = EventPolicy.CreateDefault(e.Id).Next(NoRefund());

        var view = EventMappings.ToPublicView(e, category, policy: policy).Policy!;

        view.Summary.Should().Contain("without a refund");
        view.Terms.Should().Be("No refunds; tickets are transferable.");
        typeof(PublicPolicyView).GetProperties().Select(p => p.Name)
            .Should().NotContain(["OrganizerMayCancelBookings", "ReleaseInventoryOnCancellation"]);
    }
}
