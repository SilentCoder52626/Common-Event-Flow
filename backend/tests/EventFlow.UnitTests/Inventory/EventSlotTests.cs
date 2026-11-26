using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Inventory;
using FluentAssertions;

namespace EventFlow.UnitTests.Inventory;

public class EventSlotTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 10, 0, 0, 0, TimeSpan.Zero);
    private static readonly InventoryRules Npr = new(["NPR"], null);

    // Event: 20 Mar 2027, 18:00-21:00 Kathmandu (12:15-15:15 UTC).
    private static Event SlotsOnly() => TicketTypeTests.Draft(BookingModel.SlotsOnly);

    private static Event TicketsAndSlots() => TicketTypeTests.Draft(BookingModel.TicketsAndSlots);

    internal static SlotDetails Details(
        string? name = "Workshop A", int startHour = 18, int endHour = 19, int? capacity = 25,
        decimal? price = 300m, string? currency = "NPR", int? min = null, int? max = null,
        DateTime? salesStart = null, DateTime? salesEnd = null, SlotStatus? status = SlotStatus.Open) =>
        new(name, "Hands-on session.", "Hall B", "Asha Rai",
            new DateTime(2027, 3, 20, startHour, 0, 0), new DateTime(2027, 3, 20, endHour, 0, 0),
            capacity, price, currency, min, max, salesStart, salesEnd, status);

    private static Dictionary<string, string[]> ErrorsOf(Action act)
    {
        var error = act.Should().Throw<DomainException>().Which;
        error.Code.Should().Be(ErrorCodes.ValidationFailed);
        return error.Errors.ToDictionary(e => e.Key, e => e.Value);
    }

    private static DomainException Refused(Action act) => act.Should().Throw<DomainException>().Which;

    [Fact]
    public void A_valid_slot_stores_utc_times_and_sensible_defaults()
    {
        var evt = SlotsOnly();

        var slot = EventSlot.Create(evt, Details(currency: " npr "), Npr);

        slot.EventId.Should().Be(evt.Id);
        slot.StartsAtUtc.Should().Be(new DateTimeOffset(2027, 3, 20, 12, 15, 0, TimeSpan.Zero));
        slot.EndsAtUtc.Should().Be(new DateTimeOffset(2027, 3, 20, 13, 15, 0, TimeSpan.Zero));
        slot.CurrencyCode.Should().Be("NPR");
        slot.MinPerOrder.Should().Be(1);
        slot.MaxPerOrder.Should().Be(10);
        slot.Status.Should().Be(SlotStatus.Open);
        slot.Room.Should().Be("Hall B");
        slot.HostName.Should().Be("Asha Rai");
    }

    [Fact]
    public void Ticket_only_events_have_no_slots()
        => Refused(() => EventSlot.Create(TicketTypeTests.Draft(), Details(), Npr)).Code.Should().Be(ErrorCodes.SlotsNotUsed);

    [Fact]
    public void Slots_must_take_place_within_the_event()
    {
        ErrorsOf(() => EventSlot.Create(SlotsOnly(), Details(startHour: 17, endHour: 19), Npr)).Should().ContainKey("startsAtLocal");
        ErrorsOf(() => EventSlot.Create(SlotsOnly(), Details(startHour: 20, endHour: 22), Npr)).Should().ContainKey("startsAtLocal");
        EventSlot.Create(SlotsOnly(), Details(startHour: 18, endHour: 21), Npr).Should().NotBeNull("the whole event is fine");
    }

    [Fact]
    public void Slots_must_end_after_they_start()
        => ErrorsOf(() => EventSlot.Create(SlotsOnly(), Details(startHour: 19, endHour: 19), Npr)).Should().ContainKey("endsAtLocal");

    [Fact]
    public void Times_are_required()
        => ErrorsOf(() => EventSlot.Create(SlotsOnly(), Details() with { StartsAtLocal = null, EndsAtLocal = null }, Npr))
            .Keys.Should().Contain(["startsAtLocal", "endsAtLocal"]);

    [Fact]
    public void Times_sent_with_an_offset_are_rejected()
        => ErrorsOf(() => EventSlot.Create(SlotsOnly(), Details() with { StartsAtLocal = new DateTime(2027, 3, 20, 18, 0, 0, DateTimeKind.Utc) }, Npr))
            .Should().ContainKey("startsAtLocal");

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(100_001)]
    public void Capacity_must_be_positive_and_bounded(int? capacity)
        => ErrorsOf(() => EventSlot.Create(SlotsOnly(), Details(capacity: capacity), Npr)).Should().ContainKey("capacity");

    [Fact]
    public void Per_order_limits_must_fit_the_capacity()
    {
        EventSlot.Create(SlotsOnly(), Details(capacity: 4), Npr).MaxPerOrder.Should().Be(4);
        ErrorsOf(() => EventSlot.Create(SlotsOnly(), Details(min: 3, max: 2), Npr)).Should().NotBeEmpty();
    }

    [Fact]
    public void Slot_only_events_price_each_slot()
    {
        EventSlot.Create(SlotsOnly(), Details(price: 0m), Npr).Price.Should().Be(0m, "a free slot");
        ErrorsOf(() => EventSlot.Create(SlotsOnly(), Details(price: null), Npr)).Should().ContainKey("price");
        ErrorsOf(() => EventSlot.Create(SlotsOnly(), Details(price: 10.555m), Npr)).Should().ContainKey("price");
        ErrorsOf(() => EventSlot.Create(SlotsOnly(), Details(currency: "USD"), Npr)).Should().ContainKey("currencyCode");
    }

    [Fact]
    public void In_ticket_and_slot_events_the_ticket_sets_the_price()
    {
        var slot = EventSlot.Create(TicketsAndSlots(), Details(price: null, currency: null), Npr);
        slot.Price.Should().BeNull();
        slot.CurrencyCode.Should().BeNull();

        ErrorsOf(() => EventSlot.Create(TicketsAndSlots(), Details(), Npr)).Should().ContainKey("price");
    }

    [Fact]
    public void All_slots_of_an_event_share_one_currency()
    {
        var both = new InventoryRules(["NPR", "INR"], EventCurrency: "NPR");
        ErrorsOf(() => EventSlot.Create(SlotsOnly(), Details(currency: "INR"), both)).Should().ContainKey("currencyCode");
    }

    [Fact]
    public void Sales_must_end_by_the_time_the_slot_ends()
    {
        ErrorsOf(() => EventSlot.Create(SlotsOnly(), Details(salesEnd: new DateTime(2027, 3, 20, 19, 30, 0)), Npr))
            .Should().ContainKey("salesEndAtLocal");
        EventSlot.Create(SlotsOnly(), Details(salesEnd: new DateTime(2027, 3, 20, 18, 30, 0)), Npr)
            .SalesEndAtUtc.Should().Be(new DateTimeOffset(2027, 3, 20, 12, 45, 0, TimeSpan.Zero));
    }

    [Fact]
    public void Every_problem_is_reported_together()
        => ErrorsOf(() => EventSlot.Create(SlotsOnly(), new SlotDetails(null, null, null, null, null, null, null, null, null, null, null, null, null, null), Npr))
            .Keys.Should().Contain(["name", "startsAtLocal", "endsAtLocal", "capacity", "price", "status"]);

    [Fact]
    public void Cancelled_cannot_be_set_through_an_edit()
        => ErrorsOf(() => EventSlot.Create(SlotsOnly(), Details(status: SlotStatus.Cancelled), Npr)).Should().ContainKey("status");

    [Fact]
    public void Closing_stops_bookings_and_an_edit_can_reopen()
    {
        var evt = SlotsOnly();
        var slot = EventSlot.Create(evt, Details(), Npr);

        slot.Close(evt);
        slot.Status.Should().Be(SlotStatus.Closed);
        Refused(() => slot.Close(evt)).Code.Should().Be(ErrorCodes.InvalidStatusTransition);

        slot.Update(evt, Details(status: SlotStatus.Open), Npr);
        slot.Status.Should().Be(SlotStatus.Open);
    }

    [Fact]
    public void Cancelling_needs_a_reason_and_is_final()
    {
        var evt = SlotsOnly();
        var slot = EventSlot.Create(evt, Details(), Npr);

        ErrorsOf(() => slot.Cancel(evt, "too short", Now)).Should().ContainKey("reason");
        slot.Status.Should().Be(SlotStatus.Open);

        slot.Cancel(evt, "  The trainer is unwell this week.  ", Now);

        slot.Status.Should().Be(SlotStatus.Cancelled);
        slot.CancellationReason.Should().Be("The trainer is unwell this week.");
        slot.CancelledAtUtc.Should().Be(Now);
        Refused(() => slot.Update(evt, Details(), Npr)).Code.Should().Be(ErrorCodes.InvalidStatusTransition);
        Refused(() => slot.Close(evt)).Code.Should().Be(ErrorCodes.InvalidStatusTransition);
        Refused(() => slot.Cancel(evt, "Cancelled a second time.", Now)).Code.Should().Be(ErrorCodes.InvalidStatusTransition);
    }

    [Fact]
    public void Slots_of_final_events_cannot_change()
    {
        var evt = SlotsOnly();
        var slot = EventSlot.Create(evt, Details(), Npr);
        evt.Cancel("Cancelled because of the transport strike.", Now);

        Refused(() => slot.Update(evt, Details(capacity: 30), Npr)).Code.Should().Be(ErrorCodes.EventNotEditable);
        Refused(() => slot.Close(evt)).Code.Should().Be(ErrorCodes.EventNotEditable);
    }

    [Fact]
    public void The_currency_is_locked_once_the_event_has_been_published()
    {
        var evt = SlotsOnly();
        var both = new InventoryRules(["NPR", "INR"], null);
        var slot = EventSlot.Create(evt, Details(), both);
        evt.Publish(Now, PublishTestData.With(slots: [slot]));

        ErrorsOf(() => slot.Update(evt, Details(currency: "INR"), both)).Should().ContainKey("currencyCode");
        slot.Update(evt, Details(price: 250m), both);
        slot.Price.Should().Be(250m);
    }

    [Fact]
    public void Invalid_updates_change_nothing()
    {
        var evt = SlotsOnly();
        var slot = EventSlot.Create(evt, Details(), Npr);

        ErrorsOf(() => slot.Update(evt, Details(capacity: 0, name: "X"), Npr));
        slot.Capacity.Should().Be(25);
        slot.Name.Should().Be("Workshop A");
    }

    [Fact]
    public void A_slot_cannot_be_moved_to_another_event()
    {
        var slot = EventSlot.Create(SlotsOnly(), Details(), Npr);
        ((Action)(() => slot.Update(SlotsOnly(), Details(), Npr))).Should().Throw<InvalidOperationException>();
    }
}
