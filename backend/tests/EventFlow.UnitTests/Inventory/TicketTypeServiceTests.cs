using EventFlow.Application.Catalog;
using EventFlow.Application.Common;
using EventFlow.Application.Inventory;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Inventory;
using EventFlow.Infrastructure.Persistence;
using EventFlow.UnitTests.Catalog;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace EventFlow.UnitTests.Inventory;

public sealed class TicketTypeServiceTests : IAsyncDisposable
{
    private static readonly Guid Technology = Guid.Parse("0b6c1f0a-1d1e-4c51-9a01-000000000001");

    private readonly IdentityTestHost _host = new();

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private ITicketTypeService Tickets => _host.Get<ITicketTypeService>();

    private async Task<(Guid Owner, OrganizerEventView Event)> EventAsync()
    {
        await _host.SeedAsync();
        var owner = (await _host.RegisterAsync()).Id;
        var created = await _host.Get<IOrganizerEventService>().CreateDraftAsync(
            owner, EventDraftTests.Valid(categoryId: Technology) with { Venue = EventLocationTests.Venue() }, CancellationToken.None);
        return (owner, created);
    }

    private static async Task<DomainException> FailsAsync(Func<Task> act) =>
        (await act.Should().ThrowAsync<DomainException>()).Which;

    [Fact]
    public async Task Tickets_are_listed_in_the_order_they_were_added_with_local_sale_times()
    {
        var (owner, e) = await EventAsync();
        await Tickets.CreateAsync(owner, e.Id, TicketTypeTests.Details("Early Bird", 500m, salesEnd: new DateTime(2027, 3, 1, 23, 59, 0)), CancellationToken.None);
        await Tickets.CreateAsync(owner, e.Id, TicketTypeTests.Details("General", 1000m), CancellationToken.None);
        await Tickets.CreateAsync(owner, e.Id, TicketTypeTests.Details("VIP", 2500m, quantity: 30), CancellationToken.None);

        var list = await Tickets.ListAsync(owner, e.Id, CancellationToken.None);

        list.Select(t => t.Name).Should().Equal("Early Bird", "General", "VIP");
        list[0].SalesEndAt!.Local.Should().Be(new DateTimeOffset(2027, 3, 1, 23, 59, 0, new TimeSpan(5, 45, 0)));
    }

    [Fact]
    public async Task A_second_ticket_must_use_the_events_currency()
    {
        var (owner, e) = await EventAsync();
        await Tickets.CreateAsync(owner, e.Id, TicketTypeTests.Details(), CancellationToken.None);
        // INR is not even enabled by default; the point is the event already uses NPR.
        (await FailsAsync(() => Tickets.CreateAsync(owner, e.Id, TicketTypeTests.Details("Foreign", currency: "INR"), CancellationToken.None)))
            .Errors.Should().ContainKey("currencyCode");
    }

    [Fact]
    public async Task Updates_need_the_current_version()
    {
        var (owner, e) = await EventAsync();
        var created = await Tickets.CreateAsync(owner, e.Id, TicketTypeTests.Details(), CancellationToken.None);

        var updated = await Tickets.UpdateAsync(owner, e.Id, created.Id, TicketTypeTests.Details(price: 600m), created.Version, CancellationToken.None);

        updated.Price.Should().Be(600m);
        (await FailsAsync(() => Tickets.UpdateAsync(owner, e.Id, created.Id, TicketTypeTests.Details(price: 700m), created.Version, CancellationToken.None)))
            .Code.Should().Be(ErrorCodes.StaleVersion);
    }

    [Fact]
    public async Task Pausing_and_retiring_are_status_changes()
    {
        var (owner, e) = await EventAsync();
        var created = await Tickets.CreateAsync(owner, e.Id, TicketTypeTests.Details(), CancellationToken.None);

        var paused = await Tickets.UpdateAsync(owner, e.Id, created.Id, TicketTypeTests.Details(status: TicketStatus.Paused), created.Version, CancellationToken.None);

        paused.Status.Should().Be(TicketStatus.Paused);
    }

    [Fact]
    public async Task Tickets_of_a_never_published_event_can_be_deleted()
    {
        var (owner, e) = await EventAsync();
        var created = await Tickets.CreateAsync(owner, e.Id, TicketTypeTests.Details(), CancellationToken.None);

        await Tickets.DeleteAsync(owner, e.Id, created.Id, CancellationToken.None);

        (await Tickets.ListAsync(owner, e.Id, CancellationToken.None)).Should().BeEmpty();
    }

    [Fact]
    public async Task After_publishing_tickets_are_retired_not_deleted()
    {
        var (owner, e) = await EventAsync();
        var created = await Tickets.CreateAsync(owner, e.Id, TicketTypeTests.Details(), CancellationToken.None);
        await _host.Get<EventFlow.Application.Organizers.IOrganizerProfileService>().CreateAsync(
            owner, new EventFlow.Domain.Organizers.OrganizerProfileDetails("KTM Tech", null, null, null, null, null, null), CancellationToken.None);
        await _host.Get<IOrganizerEventService>().PublishAsync(owner, e.Id, CancellationToken.None);

        var error = await FailsAsync(() => Tickets.DeleteAsync(owner, e.Id, created.Id, CancellationToken.None));

        error.Code.Should().Be(ErrorCodes.TicketInUse);
        error.Message.Should().Contain("Inactive");
        (await Tickets.ListAsync(owner, e.Id, CancellationToken.None)).Should().ContainSingle();
    }

    [Fact]
    public async Task Another_events_ticket_id_is_not_found()
    {
        var (owner, e) = await EventAsync();
        var other = await _host.Get<IOrganizerEventService>().CreateDraftAsync(
            owner, EventDraftTests.Valid(title: "Other Event", categoryId: Technology), CancellationToken.None);
        var ticket = await Tickets.CreateAsync(owner, other.Id, TicketTypeTests.Details(), CancellationToken.None);

        (await FailsAsync(() => Tickets.DeleteAsync(owner, e.Id, ticket.Id, CancellationToken.None))).Type.Should().Be(ErrorType.NotFound);
    }

    [Fact]
    public async Task Ticket_changes_are_audited_including_quantity()
    {
        var (owner, e) = await EventAsync();
        var created = await Tickets.CreateAsync(owner, e.Id, TicketTypeTests.Details(), CancellationToken.None);

        await Tickets.UpdateAsync(owner, e.Id, created.Id, TicketTypeTests.Details(quantity: 80), created.Version, CancellationToken.None);

        var actions = await _host.Get<AppDbContext>().AuditLog.AsNoTracking()
            .Where(a => a.EntityId == created.Id).Select(a => new { a.Action, a.AfterJson }).ToListAsync();
        actions.Select(a => a.Action).Should().BeEquivalentTo(AuditActions.TicketCreated, AuditActions.TicketUpdated);
        actions.Single(a => a.Action == AuditActions.TicketUpdated).AfterJson.Should().Be("{\"allocatedQuantity\":80}");
    }
}
