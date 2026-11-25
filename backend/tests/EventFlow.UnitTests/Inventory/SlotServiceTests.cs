using EventFlow.Application.Catalog;
using EventFlow.Application.Common;
using EventFlow.Application.Inventory;
using EventFlow.Application.Organizers;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Inventory;
using EventFlow.Domain.Organizers;
using EventFlow.Infrastructure.Persistence;
using EventFlow.UnitTests.Catalog;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace EventFlow.UnitTests.Inventory;

public sealed class SlotServiceTests : IAsyncDisposable
{
    private static readonly Guid Technology = Guid.Parse("0b6c1f0a-1d1e-4c51-9a01-000000000001");
    private static readonly CancellationToken None = CancellationToken.None;

    private readonly IdentityTestHost _host = new();

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private ISlotService Slots => _host.Get<ISlotService>();

    private async Task<(Guid Owner, OrganizerEventView Event)> EventAsync(BookingModel model = BookingModel.SlotsOnly)
    {
        await _host.SeedAsync();
        var owner = (await _host.RegisterAsync()).Id;
        var created = await _host.Get<IOrganizerEventService>().CreateDraftAsync(
            owner, EventDraftTests.Valid(categoryId: Technology, bookingModel: model) with { Venue = EventLocationTests.Venue() }, None);
        return (owner, created);
    }

    private async Task PublishAsync(Guid owner, Guid eventId)
    {
        await _host.Get<IOrganizerProfileService>().CreateAsync(
            owner, new OrganizerProfileDetails("KTM Tech", null, null, null, null, null, null), None);
        await _host.Get<IOrganizerEventService>().PublishAsync(owner, eventId, None);
    }

    private static async Task<DomainException> FailsAsync(Func<Task> act) =>
        (await act.Should().ThrowAsync<DomainException>()).Which;

    [Fact]
    public async Task Slots_are_listed_in_schedule_order_with_local_times()
    {
        var (owner, e) = await EventAsync();
        await Slots.CreateAsync(owner, e.Id, EventSlotTests.Details("Evening", 20, 21), None);
        await Slots.CreateAsync(owner, e.Id, EventSlotTests.Details("Opening", 18, 19), None);

        var list = await Slots.ListAsync(owner, e.Id, None);

        list.Select(s => s.Name).Should().Equal("Opening", "Evening");
        list[0].StartsAt.Local.Should().Be(new DateTimeOffset(2027, 3, 20, 18, 0, 0, new TimeSpan(5, 45, 0)));
    }

    [Fact]
    public async Task Slots_and_tickets_share_the_events_currency()
    {
        var (owner, e) = await EventAsync();
        await Slots.CreateAsync(owner, e.Id, EventSlotTests.Details(), None);

        (await FailsAsync(() => Slots.CreateAsync(owner, e.Id, EventSlotTests.Details("Other", currency: "INR"), None)))
            .Errors.Should().ContainKey("currencyCode");
    }

    [Fact]
    public async Task A_ticket_must_use_the_currency_already_used_by_slots()
    {
        var (owner, e) = await EventAsync(BookingModel.TicketsAndSlots);
        // Ticket-and-slot slots carry no price, so they never fix the currency; the first ticket does.
        await Slots.CreateAsync(owner, e.Id, EventSlotTests.Details(price: null, currency: null), None);
        await _host.Get<ITicketTypeService>().CreateAsync(owner, e.Id, TicketTypeTests.Details(), None);

        (await FailsAsync(() => _host.Get<ITicketTypeService>().CreateAsync(owner, e.Id, TicketTypeTests.Details("VIP", currency: "INR"), None)))
            .Errors.Should().ContainKey("currencyCode");
    }

    [Fact]
    public async Task Updates_need_the_current_version()
    {
        var (owner, e) = await EventAsync();
        var created = await Slots.CreateAsync(owner, e.Id, EventSlotTests.Details(), None);

        (await FailsAsync(() => Slots.UpdateAsync(owner, e.Id, created.Id, EventSlotTests.Details(), null, None)))
            .Errors.Should().ContainKey("version");

        var updated = await Slots.UpdateAsync(owner, e.Id, created.Id, EventSlotTests.Details(capacity: 40), created.Version, None);

        updated.Capacity.Should().Be(40);
        updated.Version.Should().NotBe(created.Version);
        (await FailsAsync(() => Slots.UpdateAsync(owner, e.Id, created.Id, EventSlotTests.Details(capacity: 50), created.Version, None)))
            .Code.Should().Be(ErrorCodes.StaleVersion);
    }

    [Fact]
    public async Task Close_and_cancel_are_saved_and_audited()
    {
        var (owner, e) = await EventAsync();
        var created = await Slots.CreateAsync(owner, e.Id, EventSlotTests.Details(), None);

        (await Slots.CloseAsync(owner, e.Id, created.Id, None)).Status.Should().Be(SlotStatus.Closed);
        var cancelled = await Slots.CancelAsync(owner, e.Id, created.Id, "The trainer is unwell this week.", None);

        cancelled.Status.Should().Be(SlotStatus.Cancelled);
        cancelled.CancellationReason.Should().Be("The trainer is unwell this week.");
        (await Slots.ListAsync(owner, e.Id, None)).Single().Status.Should().Be(SlotStatus.Cancelled);

        var actions = await _host.Get<AppDbContext>().AuditLog.AsNoTracking()
            .Where(a => a.EntityId == created.Id).Select(a => a.Action).ToListAsync();
        actions.Should().BeEquivalentTo(AuditActions.SlotCreated, AuditActions.SlotUpdated, AuditActions.SlotCancelled);
    }

    [Fact]
    public async Task Slots_of_a_never_published_event_can_be_deleted()
    {
        var (owner, e) = await EventAsync();
        var created = await Slots.CreateAsync(owner, e.Id, EventSlotTests.Details(), None);

        await Slots.DeleteAsync(owner, e.Id, created.Id, None);

        (await Slots.ListAsync(owner, e.Id, None)).Should().BeEmpty();
    }

    [Fact]
    public async Task After_publishing_slots_are_closed_or_cancelled_not_deleted()
    {
        var (owner, e) = await EventAsync();
        var created = await Slots.CreateAsync(owner, e.Id, EventSlotTests.Details(), None);
        await PublishAsync(owner, e.Id);

        (await FailsAsync(() => Slots.DeleteAsync(owner, e.Id, created.Id, None))).Code.Should().Be(ErrorCodes.SlotInUse);
        (await Slots.ListAsync(owner, e.Id, None)).Should().ContainSingle();
    }

    [Fact]
    public async Task Another_events_slot_id_is_not_found()
    {
        var (owner, e) = await EventAsync();
        var other = await _host.Get<IOrganizerEventService>().CreateDraftAsync(
            owner, EventDraftTests.Valid(title: "Other Event", categoryId: Technology, bookingModel: BookingModel.SlotsOnly), None);
        var slot = await Slots.CreateAsync(owner, other.Id, EventSlotTests.Details(), None);

        (await FailsAsync(() => Slots.CloseAsync(owner, e.Id, slot.Id, None))).Type.Should().Be(ErrorType.NotFound);
    }

    [Fact]
    public async Task Other_users_cannot_touch_the_slots()
    {
        var (owner, e) = await EventAsync();
        await Slots.CreateAsync(owner, e.Id, EventSlotTests.Details(), None);
        var stranger = (await _host.RegisterAsync("stranger@example.com")).Id;

        (await FailsAsync(() => Slots.ListAsync(stranger, e.Id, None))).Code.Should().Be(ErrorCodes.ForbiddenEventAccess);
    }
}
