using EventFlow.Application.Catalog;
using EventFlow.Application.Inventory;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Inventory;
using EventFlow.Infrastructure.Inventory;
using EventFlow.Infrastructure.Persistence;
using EventFlow.UnitTests.Catalog;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace EventFlow.UnitTests.Inventory;

public sealed class InventoryReservationServiceTests : IAsyncDisposable
{
    private static readonly Guid Technology = Guid.Parse("0b6c1f0a-1d1e-4c51-9a01-000000000001");
    private static readonly CancellationToken None = CancellationToken.None;

    private readonly IdentityTestHost _host = new();
    private FakeInventoryCounterStore _store = null!;

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private AppDbContext Db => _host.Get<AppDbContext>();

    private InventoryReservationService Service()
    {
        _store = new FakeInventoryCounterStore(Db);
        return new InventoryReservationService(Db, _store, _host.Clock, NullLogger<InventoryReservationService>.Instance);
    }

    private sealed record Setup(Guid EventId, Guid TicketA, Guid TicketB, Guid SlotA, Guid SlotB);

    /// <summary>Event with capacity 10; tickets A (6) and B (6); for slot models, slots A (4) and B (4).</summary>
    private async Task<Setup> EventAsync(
        BookingModel model = BookingModel.TicketsOnly, SlotCapacityPolicy policy = SlotCapacityPolicy.SharedEventCapacity, int? capacity = 10)
    {
        await _host.SeedAsync();
        var owner = (await _host.RegisterAsync()).Id;
        var e = await _host.Get<IOrganizerEventService>().CreateDraftAsync(owner,
            EventDraftTests.Valid(categoryId: Technology, bookingModel: model, slotPolicy: policy, capacity: capacity)
                with
            { Venue = EventLocationTests.Venue() }, None);

        Guid ta = Guid.Empty, tb = Guid.Empty, sa = Guid.Empty, sb = Guid.Empty;
        if (model != BookingModel.SlotsOnly)
        {
            var tickets = _host.Get<ITicketTypeService>();
            ta = (await tickets.CreateAsync(owner, e.Id, TicketTypeTests.Details("Ticket A", quantity: 6), None)).Id;
            tb = (await tickets.CreateAsync(owner, e.Id, TicketTypeTests.Details("Ticket B", quantity: 6), None)).Id;
        }
        if (model != BookingModel.TicketsOnly)
        {
            var slots = _host.Get<ISlotService>();
            var priced = model == BookingModel.SlotsOnly;
            sa = (await slots.CreateAsync(owner, e.Id, EventSlotTests.Details("Slot A", 18, 19, 4, priced ? 300m : null, priced ? "NPR" : null), None)).Id;
            sb = (await slots.CreateAsync(owner, e.Id, EventSlotTests.Details("Slot B", 19, 20, 4, priced ? 300m : null, priced ? "NPR" : null), None)).Id;
        }
        Db.ChangeTracker.Clear();
        return new Setup(e.Id, ta, tb, sa, sb);
    }

    private async Task<InventoryCounts> CountsAsync(InventoryScope scope, Guid id)
    {
        Db.ChangeTracker.Clear();
        return scope switch
        {
            InventoryScope.Event => (await Db.Events.AsNoTracking().SingleAsync(e => e.Id == id)).Counts,
            InventoryScope.TicketType => (await Db.TicketTypes.AsNoTracking().SingleAsync(t => t.Id == id)).Counts,
            _ => (await Db.EventSlots.AsNoTracking().SingleAsync(s => s.Id == id)).Counts,
        };
    }

    private Task<List<InventoryLedgerEntry>> LedgerAsync(Guid eventId) =>
        Db.InventoryLedger.AsNoTracking().Where(l => l.EventId == eventId).ToListAsync();

    private static CapacityLine Ticket(Guid id, int q) => new(id, null, q);

    // ---- Reserving -------------------------------------------------------------------------------

    [Fact]
    public async Task Reserving_moves_every_counter_and_writes_a_ledger_row_for_each()
    {
        var s = await EventAsync();
        var booking = Guid.NewGuid();

        var demands = await Service().ReserveAsync(s.EventId, [Ticket(s.TicketA, 3)], booking, "idem-1", None);

        demands.Should().Equal(new InventoryDemand(InventoryScope.Event, s.EventId, 3), new InventoryDemand(InventoryScope.TicketType, s.TicketA, 3));
        (await CountsAsync(InventoryScope.Event, s.EventId)).Should().Be(new InventoryCounts(10, 3, 0));
        (await CountsAsync(InventoryScope.TicketType, s.TicketA)).Should().Be(new InventoryCounts(6, 3, 0));
        var ledger = await LedgerAsync(s.EventId);
        ledger.Should().HaveCount(2).And.OnlyContain(l =>
            l.Movement == InventoryMovement.Reserve && l.Quantity == 3 && l.BookingId == booking && l.ReferenceId == "idem-1"
            && l.CreatedAtUtc == _host.Clock.Now);
        _store.Transactions.Should().Be(1);
    }

    [Fact]
    public async Task Counters_are_moved_in_the_fixed_lock_order()
    {
        var s = await EventAsync(BookingModel.TicketsAndSlots);
        var service = Service();

        await service.ReserveAsync(s.EventId, [new(s.TicketB, s.SlotB, 1), new(s.TicketA, s.SlotA, 1)], null, null, None);

        var expected = new[]
        {
            (InventoryScope.Event, s.EventId),
            (InventoryScope.TicketType, s.TicketA < s.TicketB ? s.TicketA : s.TicketB),
            (InventoryScope.TicketType, s.TicketA < s.TicketB ? s.TicketB : s.TicketA),
            (InventoryScope.Slot, s.SlotA < s.SlotB ? s.SlotA : s.SlotB),
            (InventoryScope.Slot, s.SlotA < s.SlotB ? s.SlotB : s.SlotA),
        };
        _store.Calls.Select(c => (c.Scope, c.ItemId)).Should().Equal(expected);
    }

    [Fact]
    public async Task Not_enough_room_is_refused_before_anything_moves()
    {
        var s = await EventAsync();
        var service = Service();

        var act = () => service.ReserveAsync(s.EventId, [Ticket(s.TicketA, 7)], null, null, None);

        var error = (await act.Should().ThrowAsync<DomainException>()).Which;
        error.Code.Should().Be(ErrorCodes.TicketSoldOut);
        error.Errors["lines[0]"].Should().Equal("Only 6 place(s) are left for this ticket; 7 were requested.");
        _store.Calls.Should().BeEmpty();
        (await LedgerAsync(s.EventId)).Should().BeEmpty();
    }

    [Fact]
    public async Task Losing_a_race_on_a_later_counter_rolls_back_the_earlier_ones()
    {
        var s = await EventAsync(BookingModel.TicketsAndSlots);
        var service = Service();
        _store.RefuseOn = (InventoryScope.Slot, s.SlotA); // another booking took the last slot place first

        var act = () => service.ReserveAsync(s.EventId, [new(s.TicketA, s.SlotA, 2)], null, null, None);

        (await act.Should().ThrowAsync<DomainException>()).Which.Code.Should().Be(ErrorCodes.SlotSoldOut);
        _store.Calls.Select(c => c.Scope).Should().Equal(InventoryScope.Event, InventoryScope.TicketType, InventoryScope.Slot);
        (await CountsAsync(InventoryScope.Event, s.EventId)).Held.Should().Be(0, "the event move was rolled back");
        (await CountsAsync(InventoryScope.TicketType, s.TicketA)).Held.Should().Be(0, "the ticket move was rolled back");
        (await LedgerAsync(s.EventId)).Should().BeEmpty();
    }

    [Fact]
    public async Task The_last_places_go_to_one_booking_and_the_next_is_refused()
    {
        var s = await EventAsync();
        var service = Service();

        await service.ReserveAsync(s.EventId, [Ticket(s.TicketA, 6)], null, null, None);
        await service.ReserveAsync(s.EventId, [Ticket(s.TicketB, 4)], null, null, None);
        var act = () => service.ReserveAsync(s.EventId, [Ticket(s.TicketB, 1)], null, null, None);

        (await act.Should().ThrowAsync<DomainException>()).Which.Code.Should().Be(ErrorCodes.EventCapacityExceeded, "ticket B has room, the event has none");
        (await CountsAsync(InventoryScope.Event, s.EventId)).Should().Be(new InventoryCounts(10, 10, 0));
    }

    [Fact]
    public async Task Independent_sessions_leave_the_event_counter_alone()
    {
        var s = await EventAsync(BookingModel.SlotsOnly, SlotCapacityPolicy.IndependentSessions, capacity: null);

        await Service().ReserveAsync(s.EventId, [new(null, s.SlotA, 4)], null, null, None);

        _store.Calls.Should().ContainSingle().Which.Scope.Should().Be(InventoryScope.Slot);
        (await CountsAsync(InventoryScope.Event, s.EventId)).Held.Should().Be(0);
    }

    [Fact]
    public async Task Lines_that_do_not_fit_the_event_are_refused_as_invalid()
        => (await ((Func<Task>)(async () =>
        {
            var s = await EventAsync();
            await Service().ReserveAsync(s.EventId, [new(null, Guid.NewGuid(), 1)], null, null, None);
        })).Should().ThrowAsync<DomainException>()).Which.Code.Should().Be(ErrorCodes.ValidationFailed);

    [Fact]
    public async Task Unknown_events_are_not_found()
    {
        await _host.SeedAsync();
        (await ((Func<Task>)(() => Service().ReserveAsync(Guid.NewGuid(), [Ticket(Guid.NewGuid(), 1)], null, null, None)))
            .Should().ThrowAsync<DomainException>()).Which.Type.Should().Be(ErrorType.NotFound);
    }

    // ---- Confirming and releasing --------------------------------------------------------------

    [Fact]
    public async Task A_booking_life_cycle_keeps_counters_and_ledger_in_agreement()
    {
        var s = await EventAsync(BookingModel.TicketsAndSlots);
        var service = Service();
        var paid = new CapacityLine[] { new(s.TicketA, s.SlotA, 2) };
        var abandoned = new CapacityLine[] { new(s.TicketB, s.SlotB, 1) };

        await service.ReserveAsync(s.EventId, paid, Guid.NewGuid(), null, None);
        await service.ReserveAsync(s.EventId, abandoned, Guid.NewGuid(), null, None);
        await service.ConfirmAsync(s.EventId, paid, null, "payment-123", None);
        await service.ReleaseReservationAsync(s.EventId, abandoned, null, "expired", None);
        await service.ReleaseConfirmedAsync(s.EventId, [new(s.TicketA, s.SlotA, 1)], null, "cancelled", None);

        (await CountsAsync(InventoryScope.Event, s.EventId)).Should().Be(new InventoryCounts(10, 0, 1));
        (await CountsAsync(InventoryScope.TicketType, s.TicketA)).Should().Be(new InventoryCounts(6, 0, 1));
        (await CountsAsync(InventoryScope.TicketType, s.TicketB)).Should().Be(new InventoryCounts(6, 0, 0));
        (await CountsAsync(InventoryScope.Slot, s.SlotA)).Should().Be(new InventoryCounts(4, 0, 1));
        (await _host.Get<IInventoryReconciliation>().CheckEventAsync(s.EventId, None)).Should().BeEmpty("every counter change has its ledger row");
        (await LedgerAsync(s.EventId)).Should().HaveCount(15, "5 operations x 3 counters");
    }

    [Fact]
    public async Task Confirming_more_than_is_held_is_an_error_and_changes_nothing()
    {
        var s = await EventAsync();
        var service = Service();
        await service.ReserveAsync(s.EventId, [Ticket(s.TicketA, 2)], null, null, None);

        var act = () => service.ConfirmAsync(s.EventId, [Ticket(s.TicketA, 3)], null, null, None);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*Nothing was changed*");
        (await CountsAsync(InventoryScope.TicketType, s.TicketA)).Should().Be(new InventoryCounts(6, 2, 0));
        (await CountsAsync(InventoryScope.Event, s.EventId)).Should().Be(new InventoryCounts(10, 2, 0));
        (await LedgerAsync(s.EventId)).Should().HaveCount(2, "only the reservation's rows");
    }

    [Fact]
    public async Task Releasing_twice_is_caught()
    {
        var s = await EventAsync();
        var service = Service();
        await service.ReserveAsync(s.EventId, [Ticket(s.TicketA, 2)], null, null, None);
        await service.ReleaseReservationAsync(s.EventId, [Ticket(s.TicketA, 2)], null, null, None);

        await ((Func<Task>)(() => service.ReleaseReservationAsync(s.EventId, [Ticket(s.TicketA, 2)], null, null, None)))
            .Should().ThrowAsync<InvalidOperationException>();
        (await CountsAsync(InventoryScope.TicketType, s.TicketA)).Held.Should().Be(0, "never negative");
    }

    [Fact]
    public void The_real_store_is_registered()
        => _host.Get<IInventoryCounterStore>().Should().BeOfType<SqlInventoryCounterStore>();
}
