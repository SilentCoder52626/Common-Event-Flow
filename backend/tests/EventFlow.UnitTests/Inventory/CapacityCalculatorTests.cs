using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Inventory;
using FluentAssertions;

namespace EventFlow.UnitTests.Inventory;

public class CapacityCalculatorTests
{
    // Ids chosen so their sort order is known: A < B.
    private static readonly Guid EventId = Guid.Parse("00000000-0000-0000-0000-0000000000e0");
    private static readonly Guid TicketA = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    private static readonly Guid TicketB = Guid.Parse("00000000-0000-0000-0000-0000000000b1");
    private static readonly Guid SlotA = Guid.Parse("00000000-0000-0000-0000-0000000000a2");
    private static readonly Guid SlotB = Guid.Parse("00000000-0000-0000-0000-0000000000b2");

    private static InventorySnapshot Snapshot(
        BookingModel model,
        SlotCapacityPolicy policy = SlotCapacityPolicy.SharedEventCapacity,
        InventoryCounts? evt = null,
        InventoryCounts? ticketA = null,
        InventoryCounts? ticketB = null,
        InventoryCounts? slotA = null,
        InventoryCounts? slotB = null) =>
        new(EventId, model, policy, evt ?? new InventoryCounts(100, 0, 0),
            model == BookingModel.SlotsOnly ? new Dictionary<Guid, InventoryCounts>()
                : new Dictionary<Guid, InventoryCounts> { [TicketA] = ticketA ?? new(50, 0, 0), [TicketB] = ticketB ?? new(50, 0, 0) },
            model == BookingModel.TicketsOnly ? new Dictionary<Guid, InventoryCounts>()
                : new Dictionary<Guid, InventoryCounts> { [SlotA] = slotA ?? new(20, 0, 0), [SlotB] = slotB ?? new(20, 0, 0) });

    private static CapacityLine Ticket(Guid id, int quantity) => new(id, null, quantity);

    private static CapacityLine Slot(Guid id, int quantity) => new(null, id, quantity);

    private static CapacityLine Both(Guid ticket, Guid slot, int quantity) => new(ticket, slot, quantity);

    private static InventoryDemand D(InventoryScope scope, Guid id, int quantity) => new(scope, id, quantity);

    private static Dictionary<string, string[]> InvalidLines(InventorySnapshot snapshot, params CapacityLine[] lines)
    {
        var error = ((Action)(() => CapacityCalculator.Demands(snapshot, lines))).Should().Throw<DomainException>().Which;
        error.Code.Should().Be(ErrorCodes.ValidationFailed);
        return error.Errors.ToDictionary(e => e.Key, e => e.Value);
    }

    // ---- When does event capacity apply? ------------------------------------------------------

    [Theory]
    [InlineData(BookingModel.TicketsOnly, SlotCapacityPolicy.SharedEventCapacity, true)]
    [InlineData(BookingModel.TicketsOnly, SlotCapacityPolicy.IndependentSessions, true)]
    [InlineData(BookingModel.SlotsOnly, SlotCapacityPolicy.SharedEventCapacity, true)]
    [InlineData(BookingModel.SlotsOnly, SlotCapacityPolicy.IndependentSessions, false)]
    [InlineData(BookingModel.TicketsAndSlots, SlotCapacityPolicy.SharedEventCapacity, true)]
    [InlineData(BookingModel.TicketsAndSlots, SlotCapacityPolicy.IndependentSessions, true)]
    public void Event_capacity_applies_unless_slots_are_independent_sessions_of_a_slot_only_event(
        BookingModel model, SlotCapacityPolicy policy, bool applies)
    {
        CapacityCalculator.EventCapacityApplies(model, policy, eventCapacity: 100).Should().Be(applies);
        CapacityCalculator.EventCapacityApplies(model, policy, eventCapacity: null).Should().BeFalse("no limit, nothing to count against");
    }

    // ---- Which counters a booking uses --------------------------------------------------------

    [Fact]
    public void Ticket_bookings_take_from_the_ticket_and_the_event()
        => CapacityCalculator.Demands(Snapshot(BookingModel.TicketsOnly), [Ticket(TicketA, 3)])
            .Should().Equal(D(InventoryScope.Event, EventId, 3), D(InventoryScope.TicketType, TicketA, 3));

    [Fact]
    public void Without_an_event_limit_the_event_is_still_counted_but_never_short()
    {
        // Counting anyway keeps the event's counter true, so a limit added later is checked correctly.
        var snapshot = Snapshot(BookingModel.TicketsOnly, evt: new InventoryCounts(null, 400, 9_000));

        var plan = CapacityCalculator.Plan(snapshot, [Ticket(TicketA, 3)]);

        plan.Demands.Should().Equal(D(InventoryScope.Event, EventId, 3), D(InventoryScope.TicketType, TicketA, 3));
        plan.IsSatisfiable.Should().BeTrue();
    }

    [Theory]
    [InlineData(BookingModel.TicketsOnly, SlotCapacityPolicy.IndependentSessions, true)]
    [InlineData(BookingModel.SlotsOnly, SlotCapacityPolicy.SharedEventCapacity, true)]
    [InlineData(BookingModel.SlotsOnly, SlotCapacityPolicy.IndependentSessions, false)]
    [InlineData(BookingModel.TicketsAndSlots, SlotCapacityPolicy.IndependentSessions, true)]
    public void The_event_counter_is_used_unless_sessions_are_independent_and_slot_only(
        BookingModel model, SlotCapacityPolicy policy, bool used)
        => CapacityCalculator.UsesEventCounter(model, policy).Should().Be(used);

    [Fact]
    public void Shared_capacity_slots_take_from_the_slot_and_the_event()
        => CapacityCalculator.Demands(Snapshot(BookingModel.SlotsOnly), [Slot(SlotA, 2)])
            .Should().Equal(D(InventoryScope.Event, EventId, 2), D(InventoryScope.Slot, SlotA, 2));

    [Fact]
    public void Independent_sessions_take_only_from_their_slot()
        => CapacityCalculator.Demands(Snapshot(BookingModel.SlotsOnly, SlotCapacityPolicy.IndependentSessions), [Slot(SlotA, 2)])
            .Should().Equal(D(InventoryScope.Slot, SlotA, 2));

    [Theory]
    [InlineData(SlotCapacityPolicy.SharedEventCapacity)]
    [InlineData(SlotCapacityPolicy.IndependentSessions)]
    public void A_ticket_and_slot_line_takes_event_capacity_once_not_twice(SlotCapacityPolicy policy)
        => CapacityCalculator.Demands(Snapshot(BookingModel.TicketsAndSlots, policy), [Both(TicketA, SlotA, 2)])
            .Should().Equal(D(InventoryScope.Event, EventId, 2), D(InventoryScope.TicketType, TicketA, 2), D(InventoryScope.Slot, SlotA, 2));

    [Fact]
    public void Lines_are_summed_per_unit_in_a_fixed_lock_order()
    {
        var demands = CapacityCalculator.Demands(
            Snapshot(BookingModel.TicketsAndSlots),
            [Both(TicketB, SlotA, 1), Both(TicketA, SlotB, 2), Both(TicketB, SlotB, 3)]);

        demands.Should().Equal(
            D(InventoryScope.Event, EventId, 6),
            D(InventoryScope.TicketType, TicketA, 2),
            D(InventoryScope.TicketType, TicketB, 4),
            D(InventoryScope.Slot, SlotA, 1),
            D(InventoryScope.Slot, SlotB, 5));
    }

    // ---- Is there room? -----------------------------------------------------------------------

    [Fact]
    public void The_last_places_can_be_booked()
    {
        var plan = CapacityCalculator.Plan(
            Snapshot(BookingModel.TicketsOnly, evt: new InventoryCounts(100, 10, 87), ticketA: new InventoryCounts(50, 2, 45)),
            [Ticket(TicketA, 3)]);

        plan.IsSatisfiable.Should().BeTrue();
    }

    [Fact]
    public void Reserved_places_count_against_availability()
    {
        var plan = CapacityCalculator.Plan(Snapshot(BookingModel.TicketsOnly, ticketA: new InventoryCounts(50, 48, 0)), [Ticket(TicketA, 3)]);

        plan.Shortfalls.Should().Equal(new InventoryShortfall(InventoryScope.TicketType, TicketA, 3, 2));
    }

    [Fact]
    public void A_ticket_with_room_cannot_exceed_a_full_event()
    {
        var snapshot = Snapshot(BookingModel.TicketsOnly, evt: new InventoryCounts(100, 0, 100));

        var error = ((Action)(() => CapacityCalculator.Require(snapshot, [Ticket(TicketA, 1)]))).Should().Throw<DomainException>().Which;

        error.Code.Should().Be(ErrorCodes.EventCapacityExceeded);
        error.Type.Should().Be(ErrorType.Conflict);
        error.Errors["lines[0]"].Should().Equal("No places are left for the event.");
    }

    [Fact]
    public void A_full_slot_blocks_a_combined_booking_even_when_the_ticket_has_room()
    {
        var snapshot = Snapshot(BookingModel.TicketsAndSlots, slotA: new InventoryCounts(20, 5, 14));

        var error = ((Action)(() => CapacityCalculator.Require(snapshot, [Both(TicketA, SlotA, 2)]))).Should().Throw<DomainException>().Which;

        error.Code.Should().Be(ErrorCodes.SlotSoldOut);
        error.Errors["lines[0]"].Should().Equal("Only 1 place(s) are left for this time slot; 2 were requested.");
    }

    [Fact]
    public void A_full_ticket_blocks_a_combined_booking_even_when_the_slot_has_room()
        => ((Action)(() => CapacityCalculator.Require(
                Snapshot(BookingModel.TicketsAndSlots, ticketA: new InventoryCounts(50, 0, 50)), [Both(TicketA, SlotA, 1)])))
            .Should().Throw<DomainException>().Which.Code.Should().Be(ErrorCodes.TicketSoldOut);

    [Fact]
    public void When_several_units_run_out_the_broadest_is_named_and_each_line_says_why()
    {
        var snapshot = Snapshot(
            BookingModel.TicketsAndSlots,
            evt: new InventoryCounts(100, 0, 99), ticketA: new InventoryCounts(50, 0, 50), slotB: new InventoryCounts(20, 0, 20));

        var error = ((Action)(() => CapacityCalculator.Require(snapshot, [Both(TicketA, SlotA, 1), Both(TicketB, SlotB, 1)])))
            .Should().Throw<DomainException>().Which;

        error.Code.Should().Be(ErrorCodes.EventCapacityExceeded);
        error.Errors["lines[0]"].Should().Equal(
            "Only 1 place(s) are left for the event; 2 were requested.", "No places are left for this ticket.");
        error.Errors["lines[1]"].Should().Equal(
            "Only 1 place(s) are left for the event; 2 were requested.", "No places are left for this time slot.");
    }

    [Fact]
    public void Lines_sharing_a_unit_are_checked_together()
    {
        var plan = CapacityCalculator.Plan(
            Snapshot(BookingModel.TicketsOnly, ticketA: new InventoryCounts(50, 0, 45)), [Ticket(TicketA, 3), Ticket(TicketA, 3)]);

        plan.Shortfalls.Should().Equal(new InventoryShortfall(InventoryScope.TicketType, TicketA, 6, 5));
        ((Action)(() => throw CapacityCalculator.NotEnoughPlaces([Ticket(TicketA, 3), Ticket(TicketA, 3)], plan.Shortfalls)))
            .Should().Throw<DomainException>().Which.Errors.Keys.Should().BeEquivalentTo("lines[0]", "lines[1]");
    }

    [Fact]
    public void Shared_capacity_slots_are_limited_by_the_event()
    {
        var plan = CapacityCalculator.Plan(
            Snapshot(BookingModel.SlotsOnly, evt: new InventoryCounts(30, 0, 29)), [Slot(SlotA, 2)]);

        plan.Shortfalls.Should().ContainSingle(s => s.Scope == InventoryScope.Event && s.Available == 1);
    }

    [Fact]
    public void Independent_sessions_ignore_the_event_counter_and_each_other()
    {
        var snapshot = Snapshot(
            BookingModel.SlotsOnly, SlotCapacityPolicy.IndependentSessions,
            evt: new InventoryCounts(20, 0, 20), slotA: new InventoryCounts(20, 0, 20));

        CapacityCalculator.Plan(snapshot, [Slot(SlotB, 20)]).IsSatisfiable.Should().BeTrue("session B is a separate run");
        CapacityCalculator.Plan(snapshot, [Slot(SlotA, 1)]).Shortfalls.Should().Equal(new InventoryShortfall(InventoryScope.Slot, SlotA, 1, 0));
    }

    [Fact]
    public void Require_returns_the_demands_when_everything_fits()
        => CapacityCalculator.Require(Snapshot(BookingModel.SlotsOnly), [Slot(SlotA, 1)]).Should().HaveCount(2);

    [Fact]
    public void A_shortfall_report_needs_a_shortfall()
        => ((Action)(() => CapacityCalculator.NotEnoughPlaces([Ticket(TicketA, 1)], []))).Should().Throw<ArgumentException>();

    // ---- Lines must fit the event -------------------------------------------------------------

    [Fact]
    public void A_booking_needs_at_least_one_line_and_not_too_many()
    {
        InvalidLines(Snapshot(BookingModel.TicketsOnly)).Should().ContainKey("lines");
        InvalidLines(Snapshot(BookingModel.TicketsOnly), Enumerable.Repeat(Ticket(TicketA, 1), CapacityCalculator.MaxLines + 1).ToArray())
            .Should().ContainKey("lines");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-2)]
    [InlineData(100_001)]
    public void Quantities_must_be_sensible(int quantity)
        => InvalidLines(Snapshot(BookingModel.TicketsOnly), Ticket(TicketA, quantity)).Should().ContainKey("lines[0].quantity");

    [Fact]
    public void Each_line_must_match_the_booking_model()
    {
        InvalidLines(Snapshot(BookingModel.TicketsOnly), Slot(SlotA, 1)).Keys
            .Should().BeEquivalentTo("lines[0].ticketTypeId", "lines[0].slotId");
        InvalidLines(Snapshot(BookingModel.SlotsOnly), Ticket(TicketA, 1)).Keys
            .Should().BeEquivalentTo("lines[0].ticketTypeId", "lines[0].slotId");
        InvalidLines(Snapshot(BookingModel.TicketsAndSlots), Ticket(TicketA, 1), Slot(SlotA, 1)).Keys
            .Should().BeEquivalentTo("lines[0].slotId", "lines[1].ticketTypeId");
    }

    [Fact]
    public void Tickets_and_slots_of_other_events_are_refused()
    {
        var errors = InvalidLines(Snapshot(BookingModel.TicketsAndSlots), Both(Guid.NewGuid(), Guid.NewGuid(), 1));

        errors["lines[0].ticketTypeId"].Should().Equal("This ticket is not part of the event.");
        errors["lines[0].slotId"].Should().Equal("This time slot is not part of the event.");
    }

    // ---- What is still bookable ---------------------------------------------------------------

    [Fact]
    public void Ticket_availability_is_capped_by_the_event()
    {
        var snapshot = Snapshot(BookingModel.TicketsOnly, evt: new InventoryCounts(100, 5, 90), ticketA: new InventoryCounts(50, 0, 10));

        CapacityCalculator.AvailableForTicket(snapshot, TicketA).Should().Be(5);
        CapacityCalculator.AvailableForTicket(snapshot, Guid.NewGuid()).Should().Be(0, "unknown tickets are not bookable");
    }

    [Fact]
    public void Slot_availability_follows_the_capacity_rule()
    {
        var full = new InventoryCounts(20, 0, 20);

        CapacityCalculator.AvailableForSlot(Snapshot(BookingModel.SlotsOnly, evt: full), SlotA).Should().Be(0);
        CapacityCalculator.AvailableForSlot(Snapshot(BookingModel.SlotsOnly, SlotCapacityPolicy.IndependentSessions, evt: full), SlotA)
            .Should().Be(20);
    }

    [Fact]
    public void Availability_is_never_negative_even_if_counters_disagree()
        => CapacityCalculator.AvailableForTicket(
                Snapshot(BookingModel.TicketsOnly, ticketA: new InventoryCounts(10, 0, 12)), TicketA)
            .Should().Be(0);

    // ---- Snapshot from entities ---------------------------------------------------------------

    [Fact]
    public void A_snapshot_holds_the_events_own_inventory_only()
    {
        var rules = new InventoryRules(["NPR"], null);
        var evt = TicketTypeTests.Draft(BookingModel.TicketsAndSlots);
        var other = TicketTypeTests.Draft(BookingModel.TicketsAndSlots);
        var ticket = TicketType.Create(evt, TicketTypeTests.Details(quantity: 40), rules, 0);
        var foreign = TicketType.Create(other, TicketTypeTests.Details(), rules, 0);
        var slot = EventSlot.Create(evt, EventSlotTests.Details(price: null, currency: null, capacity: 15), rules);

        var snapshot = InventorySnapshot.From(evt, [ticket, foreign], [slot]);

        snapshot.Tickets.Should().ContainSingle().Which.Should().Be(new KeyValuePair<Guid, InventoryCounts>(ticket.Id, new InventoryCounts(40, 0, 0)));
        snapshot.Slots[slot.Id].Should().Be(new InventoryCounts(15, 0, 0));
        snapshot.Event.Should().Be(new InventoryCounts(120, 0, 0));
        CapacityCalculator.Demands(snapshot, [Both(ticket.Id, slot.Id, 2)]).Should().HaveCount(3);
    }
}
