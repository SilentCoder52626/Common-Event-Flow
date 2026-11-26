using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Inventory;
using EventFlow.UnitTests.Catalog;
using FluentAssertions;

namespace EventFlow.UnitTests.Inventory;

public class InventoryPublishRulesTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 10, 0, 0, 0, TimeSpan.Zero);
    private static readonly InventoryRules Npr = new(["NPR"], null);

    // Event: 20 Mar 2027, 18:00-21:00 Kathmandu, capacity 120 unless stated.
    private static Event Draft(
        BookingModel model = BookingModel.TicketsOnly,
        SlotCapacityPolicy policy = SlotCapacityPolicy.SharedEventCapacity,
        int? capacity = 120) =>
        Event.CreateDraft(Guid.NewGuid(),
            EventDraftTests.Valid(bookingModel: model, slotPolicy: policy, capacity: capacity) with { Venue = EventLocationTests.Venue() }, Now);

    private static TicketType Ticket(Event e, string name = "General", int quantity = 50, TicketStatus status = TicketStatus.Active) =>
        TicketType.Create(e, TicketTypeTests.Details(name, quantity: quantity, status: status), Npr, 0);

    private static EventSlot Slot(Event e, string name = "Workshop A", int capacity = 25, decimal? price = 300m) =>
        EventSlot.Create(e, EventSlotTests.Details(name, capacity: capacity, price: price, currency: price is null ? null : "NPR"), Npr);

    private static EventSlot ComboSlot(Event e, string name = "Workshop A", int capacity = 25) => Slot(e, name, capacity, price: null);

    private static IReadOnlyList<string> Problems(Event e, IReadOnlyCollection<TicketType>? tickets = null, IReadOnlyCollection<EventSlot>? slots = null) =>
        InventoryPublishRules.Problems(e, tickets ?? [], slots ?? []);

    /// <summary>Stands in for bookings (counters only change through SQL in production).</summary>
    private static void Hold(object item, int reserved, int confirmed)
    {
        item.GetType().GetProperty(nameof(TicketType.ReservedQuantity))!.SetValue(item, reserved);
        item.GetType().GetProperty(nameof(TicketType.ConfirmedQuantity))!.SetValue(item, confirmed);
    }

    private static void ChangeEvent(Event e, Func<EventDraftDetails, EventDraftDetails> change) =>
        e.UpdateDetails(change(EventDraftTests.Valid(categoryId: e.CategoryId, bookingModel: e.BookingModel, slotPolicy: e.SlotCapacityPolicy, capacity: e.Capacity)
            with
        { Venue = EventLocationTests.Venue() }), Now);

    // ---- Ready events -------------------------------------------------------------------------

    [Fact]
    public void A_ticket_event_with_a_ticket_on_sale_is_ready()
    {
        var e = Draft();
        Problems(e, [Ticket(e)]).Should().BeEmpty();
    }

    [Fact]
    public void A_slot_event_with_an_open_priced_slot_is_ready()
    {
        var e = Draft(BookingModel.SlotsOnly);
        Problems(e, slots: [Slot(e)]).Should().BeEmpty();
    }

    [Fact]
    public void A_combined_event_with_a_ticket_and_an_unpriced_slot_is_ready()
    {
        var e = Draft(BookingModel.TicketsAndSlots);
        Problems(e, [Ticket(e)], [ComboSlot(e)]).Should().BeEmpty();
    }

    // ---- The inventory matches the booking model ----------------------------------------------

    [Fact]
    public void Ticket_events_need_a_ticket_on_sale()
    {
        var e = Draft();

        Problems(e).Should().Equal("Add at least one ticket type that is on sale (status Active).");
        Problems(e, [Ticket(e, status: TicketStatus.Paused), Ticket(e, "Crew", status: TicketStatus.Hidden)])
            .Should().ContainSingle(p => p.Contains("on sale"), "paused and hidden tickets are not on public sale");
    }

    [Fact]
    public void Slot_events_need_an_open_slot()
    {
        var e = Draft(BookingModel.SlotsOnly);
        var closed = Slot(e);
        closed.Close(e);

        Problems(e, slots: [closed]).Should().Equal("Add at least one open time slot.");
    }

    [Fact]
    public void Combined_events_need_both()
        => Problems(Draft(BookingModel.TicketsAndSlots)).Should().BeEquivalentTo(
            "Add at least one ticket type that is on sale (status Active).", "Add at least one open time slot.");

    [Fact]
    public void Leftovers_from_an_earlier_booking_model_must_be_removed()
    {
        var e = Draft(BookingModel.TicketsAndSlots);
        var ticket = Ticket(e);
        var slots = new[] { ComboSlot(e, "Workshop A"), ComboSlot(e, "Workshop B") };

        ChangeEvent(e, d => d with { BookingModel = BookingModel.TicketsOnly });
        Problems(e, [ticket], slots).Should().Equal(
            "This event is booked by ticket only, but it has 2 time slots. Delete them or change the booking model.");

        ChangeEvent(e, d => d with { BookingModel = BookingModel.SlotsOnly });
        Problems(e, [ticket], slots).Should().Contain(
            "This event is booked by time slot only, but it has 1 ticket type. Delete them or change the booking model.");
    }

    [Fact]
    public void Slot_prices_must_follow_the_booking_model()
    {
        var e = Draft(BookingModel.SlotsOnly);
        var priced = Slot(e);
        ChangeEvent(e, d => d with { BookingModel = BookingModel.TicketsAndSlots });

        Problems(e, [Ticket(e)], [priced]).Should().ContainSingle()
            .Which.Should().Be("Time slot \"Workshop A\" has its own price, but here the ticket sets the price. Edit the slot and clear its price.");

        var combo = Draft(BookingModel.TicketsAndSlots);
        var unpriced = ComboSlot(combo);
        ChangeEvent(combo, d => d with { BookingModel = BookingModel.SlotsOnly });
        Problems(combo, slots: [unpriced]).Should().Equal("Time slot \"Workshop A\" has no price. Edit it and set one (0 for free).");
    }

    // ---- Times still fit the event ------------------------------------------------------------

    [Fact]
    public void Slots_left_outside_moved_event_dates_are_reported()
    {
        var e = Draft(BookingModel.SlotsOnly);
        var slot = Slot(e); // 18:00-19:00 on 20 March

        ChangeEvent(e, d => d with { StartsAtLocal = new DateTime(2027, 3, 21, 18, 0, 0), EndsAtLocal = new DateTime(2027, 3, 21, 21, 0, 0) });

        Problems(e, slots: [slot]).Should().Equal(
            "Time slot \"Workshop A\" is outside the event's start and end times. Edit the slot or the event's dates.");
    }

    [Fact]
    public void Cancelled_slots_outside_the_dates_do_not_matter()
    {
        var e = Draft(BookingModel.SlotsOnly);
        var cancelled = Slot(e, "Old session");
        cancelled.Cancel(e, "The trainer is unwell this week.", Now);
        ChangeEvent(e, d => d with { StartsAtLocal = new DateTime(2027, 3, 21, 18, 0, 0), EndsAtLocal = new DateTime(2027, 3, 21, 21, 0, 0) });
        var current = EventSlot.Create(e, EventSlotTests.Details() with
        {
            StartsAtLocal = new DateTime(2027, 3, 21, 18, 0, 0),
            EndsAtLocal = new DateTime(2027, 3, 21, 19, 0, 0),
        }, Npr);

        Problems(e, slots: [cancelled, current]).Should().BeEmpty();
    }

    [Fact]
    public void Ticket_sales_must_not_run_past_a_moved_event_end()
    {
        var e = Draft();
        var ticket = TicketType.Create(e, TicketTypeTests.Details(salesEnd: new DateTime(2027, 3, 20, 20, 0, 0)), Npr, 0);

        ChangeEvent(e, d => d with { StartsAtLocal = new DateTime(2027, 3, 15, 18, 0, 0), EndsAtLocal = new DateTime(2027, 3, 15, 21, 0, 0) });

        Problems(e, [ticket]).Should().Equal("Sales of ticket \"Early Bird\" are set to run after the event ends. Edit its sale dates.");
    }

    // ---- One currency -------------------------------------------------------------------------

    [Fact]
    public void Tickets_and_slots_must_share_one_currency()
    {
        var both = new InventoryRules(["NPR", "INR"], null);
        var e = Draft(BookingModel.SlotsOnly);
        var a = EventSlot.Create(e, EventSlotTests.Details("Morning"), both);
        var b = EventSlot.Create(e, EventSlotTests.Details("Evening", currency: "INR", startHour: 20, endHour: 21), both);

        Problems(e, slots: [a, b]).Should().Equal("Tickets and time slots use different currencies (INR, NPR). Use one currency.");
    }

    // ---- Allocations fit the event's capacity -------------------------------------------------

    [Fact]
    public void Ticket_allocations_may_fill_but_not_exceed_the_event()
    {
        var e = Draft(capacity: 120);

        Problems(e, [Ticket(e, "Early Bird", 50), Ticket(e, "General", 70)]).Should().BeEmpty();
        Problems(e, [Ticket(e, "Early Bird", 50), Ticket(e, "General", 71)]).Should().Equal(
            "Ticket allocations add up to 121 places, more than the event's capacity of 120. Reduce them or raise the capacity.");
    }

    [Fact]
    public void Retired_tickets_count_only_the_places_they_still_hold()
    {
        var e = Draft(capacity: 120);
        var retired = Ticket(e, "Early Bird", 100, TicketStatus.Inactive);
        Hold(retired, 0, 30);

        Problems(e, [retired, Ticket(e, "General", 90)]).Should().BeEmpty("30 sold + 90 on sale = 120");
        Problems(e, [retired, Ticket(e, "General", 91)]).Should().ContainSingle(p => p.Contains("121 places"));
    }

    [Fact]
    public void Paused_and_hidden_tickets_still_count()
    {
        var e = Draft(capacity: 100);
        Problems(e, [Ticket(e, "General", 60), Ticket(e, "Crew", 30, TicketStatus.Hidden), Ticket(e, "Late", 20, TicketStatus.Paused)])
            .Should().ContainSingle(p => p.Contains("110 places"));
    }

    [Fact]
    public void Without_an_event_limit_allocations_are_free()
    {
        var e = Draft(capacity: null);
        Problems(e, [Ticket(e, "General", 50_000), Ticket(e, "VIP", 50_000)]).Should().BeEmpty();
    }

    [Fact]
    public void Shared_capacity_slots_must_fit_the_event()
    {
        var e = Draft(BookingModel.SlotsOnly, capacity: 40);

        Problems(e, slots: [Slot(e, "Session A", 20), Slot(e, "Session B", 20)]).Should().BeEmpty();
        Problems(e, slots: [Slot(e, "Session A", 20), Slot(e, "Session B", 21)]).Should().ContainSingle()
            .Which.Should().StartWith("Time slots add up to 41 places, more than the event's capacity of 40.");
    }

    [Fact]
    public void Cancelled_slots_count_only_the_places_they_still_hold()
    {
        var e = Draft(BookingModel.SlotsOnly, capacity: 40);
        var cancelled = Slot(e, "Session A", 25);
        cancelled.Cancel(e, "The trainer is unwell this week.", Now);

        Problems(e, slots: [cancelled, Slot(e, "Session B", 25)]).Should().BeEmpty();
    }

    [Fact]
    public void Independent_sessions_do_not_use_an_event_capacity()
    {
        var withCapacity = Draft(BookingModel.SlotsOnly, SlotCapacityPolicy.IndependentSessions, capacity: 20);
        Problems(withCapacity, slots: [Slot(withCapacity, "Run 1", 20), Slot(withCapacity, "Run 2", 20)]).Should().Equal(
            "With independent sessions each time slot has its own capacity. Clear the event's overall capacity.");

        var without = Draft(BookingModel.SlotsOnly, SlotCapacityPolicy.IndependentSessions, capacity: null);
        Problems(without, slots: [Slot(without, "Run 1", 20), Slot(without, "Run 2", 20)]).Should().BeEmpty();
    }

    [Fact]
    public void Combined_events_check_tickets_always_and_slots_only_when_shared()
    {
        var shared = Draft(BookingModel.TicketsAndSlots, capacity: 100);
        Problems(shared, [Ticket(shared, "General", 100)], [ComboSlot(shared, "Session A", 60), ComboSlot(shared, "Session B", 60)])
            .Should().ContainSingle(p => p.StartsWith("Time slots add up to 120 places"));

        var independent = Draft(BookingModel.TicketsAndSlots, SlotCapacityPolicy.IndependentSessions, capacity: 100);
        Problems(independent, [Ticket(independent, "General", 100)], [ComboSlot(independent, "Session A", 60), ComboSlot(independent, "Session B", 60)])
            .Should().BeEmpty("each workshop limits itself; the ticket limits admission");
        Problems(independent, [Ticket(independent, "General", 101)], [ComboSlot(independent, "Session A", 60)])
            .Should().ContainSingle(p => p.StartsWith("Ticket allocations add up to 101"));
    }

    [Fact]
    public void Other_events_items_are_ignored()
    {
        var e = Draft();
        var other = Draft();
        Problems(e, [Ticket(other, "Foreign", 500)]).Should().Equal("Add at least one ticket type that is on sale (status Active).");
    }

    // ---- Wired into publishing ----------------------------------------------------------------

    [Fact]
    public void Publishing_refuses_with_every_problem_listed_and_changes_nothing()
    {
        var e = Draft(capacity: 10);

        var error = ((Action)(() => e.Publish(Now, PublishTestData.With(tickets: [Ticket(e, "General", 11)]))))
            .Should().Throw<DomainException>().Which;

        error.Code.Should().Be(ErrorCodes.EventNotPublishable);
        error.Errors["publish"].Should().ContainSingle(p => p.Contains("11 places"));
        e.Status.Should().Be(EventStatus.Draft);
        e.PublishedAtUtc.Should().BeNull();
    }

    [Fact]
    public void Republishing_checks_the_inventory_again()
    {
        var e = Draft();
        var ticket = Ticket(e);
        e.Publish(Now, PublishTestData.With(tickets: [ticket]));
        e.Unpublish();
        ticket.Update(e, TicketTypeTests.Details(status: TicketStatus.Inactive), Npr);

        ((Action)(() => e.Publish(Now, PublishTestData.With(tickets: [ticket])))).Should().Throw<DomainException>()
            .Which.Errors["publish"].Should().Contain(p => p.Contains("on sale"));
    }

    [Fact]
    public void The_checklist_shows_location_and_inventory_problems_together()
        => Event.CreateDraft(Guid.NewGuid(), EventDraftTests.Valid(), Now).MissingForPublish([], [])
            .Should().HaveCount(2).And.Contain(p => p.Contains("venue")).And.Contain(p => p.Contains("ticket type"));
}
