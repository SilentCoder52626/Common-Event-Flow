using EventFlow.Domain.Catalog;
using EventFlow.Domain.Inventory;
using EventFlow.UnitTests.Catalog;
using FluentAssertions;

namespace EventFlow.UnitTests.Inventory;

public class BookabilityTests
{
    // Event: 20 Mar 2027 18:00-21:00 Kathmandu = 12:15-15:15 UTC. Published 10 Jan 2027.
    private static readonly DateTimeOffset Published = new(2027, 1, 10, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Starts = new(2027, 3, 20, 12, 15, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Ends = new(2027, 3, 20, 15, 15, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Meanwhile = new(2027, 2, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly InventoryRules Npr = new(["NPR"], null);
    private const string Reason = "The venue flooded and is closed for repairs.";

    private static Event Live(BookingModel model = BookingModel.TicketsOnly, DateTime? opens = null, DateTime? closes = null)
    {
        var e = Event.CreateDraft(Guid.NewGuid(),
            EventDraftTests.Valid(bookingModel: model, opens: opens, closes: closes) with { Venue = EventLocationTests.Venue() }, Published);
        e.Publish(Published, PublishTestData.Ready(e));
        return e;
    }

    private static TicketType Ticket(Event e, TicketStatus status = TicketStatus.Active, DateTime? salesStart = null, DateTime? salesEnd = null, int? min = null) =>
        TicketType.Create(e, TicketTypeTests.Details(status: status, salesStart: salesStart, salesEnd: salesEnd, min: min), Npr, 0);

    private static EventSlot Slot(Event e, int startHour = 19, DateTime? salesEnd = null) =>
        EventSlot.Create(e, EventSlotTests.Details(startHour: startHour, endHour: startHour + 1, salesEnd: salesEnd), Npr);

    // ---- The event ------------------------------------------------------------------------------

    [Fact]
    public void Booking_opens_on_publication_and_closes_when_the_event_starts_by_default()
    {
        var e = Live();

        Bookability.EventWindow(e).Should().Be((Published, Starts));
        Bookability.ForEvent(e, Published).Should().Be(EventBookingState.Open, "the opening instant is included");
        Bookability.ForEvent(e, Starts.AddTicks(-1)).Should().Be(EventBookingState.Open);
        Bookability.ForEvent(e, Starts).Should().Be(EventBookingState.Closed, "the closing instant is excluded");
    }

    [Fact]
    public void A_configured_window_is_respected()
    {
        // 1 Feb 09:00 to 1 Mar 09:00 Kathmandu (03:15 UTC).
        var e = Live(opens: new DateTime(2027, 2, 1, 9, 0, 0), closes: new DateTime(2027, 3, 1, 9, 0, 0));

        Bookability.ForEvent(e, new DateTimeOffset(2027, 2, 1, 3, 14, 0, TimeSpan.Zero)).Should().Be(EventBookingState.NotYetOpen);
        Bookability.ForEvent(e, new DateTimeOffset(2027, 2, 1, 3, 15, 0, TimeSpan.Zero)).Should().Be(EventBookingState.Open);
        Bookability.ForEvent(e, new DateTimeOffset(2027, 3, 1, 3, 15, 0, TimeSpan.Zero)).Should().Be(EventBookingState.Closed);
    }

    [Fact]
    public void Drafts_and_unpublished_events_take_no_bookings()
    {
        var draft = Event.CreateDraft(Guid.NewGuid(), EventDraftTests.Valid() with { Venue = EventLocationTests.Venue() }, Published);
        Bookability.ForEvent(draft, Meanwhile).Should().Be(EventBookingState.NotPublished);
        Bookability.EventWindow(draft).Opens.Should().Be(DateTimeOffset.MaxValue, "never opened");

        var e = Live();
        e.Unpublish();
        Bookability.ForEvent(e, Meanwhile).Should().Be(EventBookingState.NotPublished);
    }

    [Fact]
    public void Cancelled_and_finished_events_say_so()
    {
        var cancelled = Live();
        cancelled.Cancel(Reason, Meanwhile);
        Bookability.ForEvent(cancelled, Meanwhile).Should().Be(EventBookingState.Cancelled);

        Bookability.ForEvent(Live(closes: new DateTime(2027, 3, 20, 21, 0, 0)), Ends).Should().Be(EventBookingState.Ended);

        var completed = Live();
        completed.Complete(Ends);
        Bookability.ForEvent(completed, Ends).Should().Be(EventBookingState.Ended);
    }

    // ---- Tickets ----------------------------------------------------------------------------------

    [Fact]
    public void An_active_ticket_with_places_is_on_sale()
    {
        var e = Live();
        Bookability.ForTicket(e, Ticket(e), available: 10, Meanwhile).Should().Be(SaleState.OnSale);
        Bookability.ForTicket(e, Ticket(e), available: null, Meanwhile).Should().Be(SaleState.OnSale, "no limit");
    }

    [Theory]
    [InlineData(TicketStatus.Hidden)]
    [InlineData(TicketStatus.Inactive)]
    public void Hidden_and_retired_tickets_are_not_public(TicketStatus status)
    {
        var e = Live();
        Bookability.ForTicket(e, Ticket(e, status), 10, Meanwhile).Should().Be(SaleState.NotPublic);
    }

    [Fact]
    public void Paused_tickets_are_shown_as_paused_while_the_event_is_open()
    {
        var e = Live();
        var paused = Ticket(e, TicketStatus.Paused);

        Bookability.ForTicket(e, paused, 10, Meanwhile).Should().Be(SaleState.Paused);
        Bookability.ForTicket(e, paused, 10, Starts).Should().Be(SaleState.SalesEnded, "once booking closes, that is what matters");
    }

    [Fact]
    public void The_tickets_own_sale_window_applies_inside_the_events()
    {
        var e = Live();
        // Early Bird: 1 Feb 00:00 to 1 Mar 00:00 Kathmandu.
        var early = Ticket(e, salesStart: new DateTime(2027, 2, 1, 0, 0, 0), salesEnd: new DateTime(2027, 3, 1, 0, 0, 0));

        Bookability.ForTicket(e, early, 10, new DateTimeOffset(2027, 1, 31, 18, 14, 0, TimeSpan.Zero)).Should().Be(SaleState.NotYetOnSale);
        Bookability.ForTicket(e, early, 10, new DateTimeOffset(2027, 1, 31, 18, 15, 0, TimeSpan.Zero)).Should().Be(SaleState.OnSale);
        Bookability.ForTicket(e, early, 10, new DateTimeOffset(2027, 2, 28, 18, 15, 0, TimeSpan.Zero)).Should().Be(SaleState.SalesEnded);
    }

    [Fact]
    public void Sold_out_includes_fewer_places_than_the_minimum_order()
    {
        var e = Live();
        Bookability.ForTicket(e, Ticket(e), 0, Meanwhile).Should().Be(SaleState.SoldOut);

        var pairs = Ticket(e, min: 2);
        Bookability.ForTicket(e, pairs, 1, Meanwhile).Should().Be(SaleState.SoldOut, "one place cannot satisfy a minimum of two");
        Bookability.ForTicket(e, pairs, 2, Meanwhile).Should().Be(SaleState.OnSale);
    }

    [Fact]
    public void Event_states_override_ticket_states()
    {
        var e = Live(opens: new DateTime(2027, 2, 1, 9, 0, 0));
        var ticket = Ticket(e);

        Bookability.ForTicket(e, ticket, 10, Meanwhile.AddDays(-5)).Should().Be(SaleState.NotYetOnSale, "booking has not opened");
        Bookability.ForTicket(e, ticket, 10, Starts).Should().Be(SaleState.SalesEnded, "booking has closed");

        e.Cancel(Reason, Meanwhile);
        Bookability.ForTicket(e, ticket, 10, Meanwhile).Should().Be(SaleState.Cancelled);
    }

    // ---- Slots ------------------------------------------------------------------------------------

    [Fact]
    public void A_slot_sells_until_it_starts_unless_told_otherwise()
    {
        var e = Live(BookingModel.SlotsOnly, closes: new DateTime(2027, 3, 20, 21, 0, 0)); // booking open through the event
        var evening = Slot(e, startHour: 19); // 19:00 Kathmandu = 13:15 UTC

        Bookability.ForSlot(e, evening, 5, new DateTimeOffset(2027, 3, 20, 13, 14, 0, TimeSpan.Zero)).Should().Be(SaleState.OnSale,
            "a later session can still be booked after the event has begun");
        Bookability.ForSlot(e, evening, 5, new DateTimeOffset(2027, 3, 20, 13, 15, 0, TimeSpan.Zero)).Should().Be(SaleState.SalesEnded);

        var early = Slot(e, startHour: 19, salesEnd: new DateTime(2027, 3, 19, 12, 0, 0));
        Bookability.ForSlot(e, early, 5, new DateTimeOffset(2027, 3, 19, 6, 15, 0, TimeSpan.Zero)).Should().Be(SaleState.SalesEnded);
    }

    [Fact]
    public void Closed_cancelled_and_full_slots()
    {
        var e = Live(BookingModel.SlotsOnly);
        var closed = Slot(e);
        closed.Close(e);
        var cancelled = Slot(e);
        cancelled.Cancel(e, "The trainer is unwell this week.", Meanwhile);

        Bookability.ForSlot(e, closed, 5, Meanwhile).Should().Be(SaleState.Closed);
        Bookability.ForSlot(e, cancelled, 5, Meanwhile).Should().Be(SaleState.Cancelled);
        Bookability.ForSlot(e, cancelled, 5, Ends).Should().Be(SaleState.Cancelled, "cancelled stays cancelled");
        Bookability.ForSlot(e, Slot(e), 0, Meanwhile).Should().Be(SaleState.SoldOut);
    }

    [Fact]
    public void A_cancelled_event_cancels_its_slots_and_tickets()
    {
        var e = Live(BookingModel.TicketsAndSlots);
        var ticket = TicketType.Create(e, TicketTypeTests.Details(), Npr, 0);
        var slot = EventSlot.Create(e, EventSlotTests.Details(price: null, currency: null), Npr);
        e.Cancel(Reason, Meanwhile);

        Bookability.ForTicket(e, ticket, 10, Meanwhile).Should().Be(SaleState.Cancelled);
        Bookability.ForSlot(e, slot, 10, Meanwhile).Should().Be(SaleState.Cancelled);
    }
}
