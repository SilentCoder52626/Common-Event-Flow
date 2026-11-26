using EventFlow.Application.Inventory;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Inventory;
using EventFlow.UnitTests.Catalog;
using FluentAssertions;

namespace EventFlow.UnitTests.Inventory;

public class TicketTypeTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 10, 0, 0, 0, TimeSpan.Zero);
    private static readonly InventoryRules Npr = new(["NPR"], null);

    // Event: 20 Mar 2027, 18:00-21:00 Kathmandu (12:15-15:15 UTC).
    internal static Event Draft(BookingModel model = BookingModel.TicketsOnly) =>
        Event.CreateDraft(Guid.NewGuid(), EventDraftTests.Valid(bookingModel: model) with { Venue = EventLocationTests.Venue() }, Now);

    internal static TicketDetails Details(
        string? name = "Early Bird", decimal? price = 500m, string? currency = "NPR", int? quantity = 50,
        int? min = null, int? max = null, DateTime? salesStart = null, DateTime? salesEnd = null,
        TicketStatus? status = TicketStatus.Active, bool complimentary = false) =>
        new(name, "Limited early price.", price, currency, quantity, min, max, salesStart, salesEnd, status, complimentary);

    private static Dictionary<string, string[]> ErrorsOf(Action act)
    {
        var error = act.Should().Throw<DomainException>().Which;
        error.Code.Should().Be(ErrorCodes.ValidationFailed);
        return error.Errors.ToDictionary(e => e.Key, e => e.Value);
    }

    [Fact]
    public void A_valid_ticket_gets_sensible_per_order_defaults()
    {
        var evt = Draft();

        var ticket = TicketType.Create(evt, Details(currency: " npr "), Npr, sortOrder: 0);

        ticket.EventId.Should().Be(evt.Id);
        ticket.CurrencyCode.Should().Be("NPR");
        ticket.MinPerOrder.Should().Be(1);
        ticket.MaxPerOrder.Should().Be(10);
        ticket.Status.Should().Be(TicketStatus.Active);
        ticket.IsFree.Should().BeFalse();
    }

    [Fact]
    public void Max_per_order_defaults_to_the_quantity_when_smaller()
        => TicketType.Create(Draft(), Details(quantity: 4), Npr, 0).MaxPerOrder.Should().Be(4);

    [Fact]
    public void A_price_of_zero_is_a_free_ticket()
        => TicketType.Create(Draft(), Details(price: 0m), Npr, 0).IsFree.Should().BeTrue();

    [Fact]
    public void Complimentary_tickets_must_be_free()
    {
        ErrorsOf(() => TicketType.Create(Draft(), Details(price: 100m, complimentary: true), Npr, 0)).Should().ContainKey("price");
        TicketType.Create(Draft(), Details(price: 0m, complimentary: true), Npr, 0).IsComplimentary.Should().BeTrue();
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(10_000_001)]
    public void Prices_must_be_within_range(decimal price)
        => ErrorsOf(() => TicketType.Create(Draft(), Details(price: price), Npr, 0)).Should().ContainKey("price");

    [Fact]
    public void Prices_follow_the_currencys_decimal_places()
    {
        TicketType.Create(Draft(), Details(price: 499.99m), Npr, 0).Price.Should().Be(499.99m);
        ErrorsOf(() => TicketType.Create(Draft(), Details(price: 499.995m), Npr, 0)).Should().ContainKey("price");

        var yen = new InventoryRules(["JPY"], null);
        ErrorsOf(() => TicketType.Create(Draft(), Details(price: 1000.5m, currency: "JPY"), yen, 0)).Should().ContainKey("price");
        TicketType.Create(Draft(), Details(price: 1000m, currency: "JPY"), yen, 0).Price.Should().Be(1000m);
    }

    [Theory]
    [InlineData("USD")]  // known, but not enabled
    [InlineData("ABC")]  // not a currency
    [InlineData(null)]
    public void Only_enabled_currencies_are_accepted(string? currency)
        => ErrorsOf(() => TicketType.Create(Draft(), Details(currency: currency), Npr, 0)).Should().ContainKey("currencyCode");

    [Fact]
    public void All_tickets_of_an_event_share_one_currency()
        => ErrorsOf(() => TicketType.Create(Draft(), Details(currency: "INR"), new InventoryRules(["NPR", "INR"], "NPR"), 1))
            .Should().ContainKey("currencyCode");

    [Theory]
    [InlineData(0)]
    [InlineData(100_001)]
    public void Quantity_must_be_positive_and_bounded(int quantity)
        => ErrorsOf(() => TicketType.Create(Draft(), Details(quantity: quantity), Npr, 0)).Should().ContainKey("allocatedQuantity");

    [Fact]
    public void Per_order_limits_must_be_consistent()
    {
        ErrorsOf(() => TicketType.Create(Draft(), Details(min: 0), Npr, 0)).Should().ContainKey("minPerOrder");
        ErrorsOf(() => TicketType.Create(Draft(), Details(min: 5, max: 2), Npr, 0)).Should().ContainKey("maxPerOrder");
        ErrorsOf(() => TicketType.Create(Draft(), Details(quantity: 3, max: 8), Npr, 0)).Should().ContainKey("maxPerOrder");
        ErrorsOf(() => TicketType.Create(Draft(), Details(quantity: 500, max: 101), Npr, 0)).Should().ContainKey("maxPerOrder");
    }

    [Fact]
    public void Sale_window_is_entered_in_the_events_time_zone()
    {
        var ticket = TicketType.Create(Draft(),
            Details(salesStart: new DateTime(2027, 2, 1, 9, 0, 0), salesEnd: new DateTime(2027, 3, 1, 23, 59, 0)), Npr, 0);

        ticket.SalesStartAtUtc.Should().Be(new DateTimeOffset(2027, 2, 1, 3, 15, 0, TimeSpan.Zero));
        ticket.SalesEndAtUtc.Should().Be(new DateTimeOffset(2027, 3, 1, 18, 14, 0, TimeSpan.Zero));
    }

    [Fact]
    public void Sale_window_must_be_ordered_and_end_by_the_event_end()
    {
        ErrorsOf(() => TicketType.Create(Draft(),
                Details(salesStart: new DateTime(2027, 3, 1, 9, 0, 0), salesEnd: new DateTime(2027, 2, 1, 9, 0, 0)), Npr, 0))
            .Should().ContainKey("salesEndAtLocal");
        ErrorsOf(() => TicketType.Create(Draft(), Details(salesEnd: new DateTime(2027, 3, 20, 21, 30, 0)), Npr, 0))
            .Should().ContainKey("salesEndAtLocal");
        TicketType.Create(Draft(), Details(salesEnd: new DateTime(2027, 3, 20, 21, 0, 0)), Npr, 0)
            .SalesEndAtUtc.Should().NotBeNull("sales may run until the event ends");
    }

    [Fact]
    public void Every_problem_is_reported_together()
        => ErrorsOf(() => TicketType.Create(Draft(), Details(name: "X", price: -5, currency: "XYZ", quantity: 0, status: (TicketStatus)9), Npr, 0))
            .Keys.Should().Contain(["name", "price", "currencyCode", "allocatedQuantity", "status"]);

    [Fact]
    public void Slot_only_events_have_no_tickets()
        => ((Action)(() => TicketType.Create(Draft(BookingModel.SlotsOnly), Details(), Npr, 0)))
            .Should().Throw<DomainException>().Which.Code.Should().Be(ErrorCodes.TicketsNotUsed);

    [Fact]
    public void Tickets_and_slots_events_accept_tickets()
        => TicketType.Create(Draft(BookingModel.TicketsAndSlots), Details(), Npr, 0).Should().NotBeNull();

    [Fact]
    public void Tickets_of_final_events_cannot_change()
    {
        var evt = Draft();
        var ticket = TicketType.Create(evt, Details(), Npr, 0);
        evt.Cancel("Cancelled because of the transport strike.", Now);

        ((Action)(() => ticket.Update(evt, Details(price: 400m), Npr)))
            .Should().Throw<DomainException>().Which.Code.Should().Be(ErrorCodes.EventNotEditable);
    }

    [Fact]
    public void The_currency_is_locked_once_the_event_has_been_published()
    {
        var evt = Draft();
        var both = new InventoryRules(["NPR", "INR"], null);
        var ticket = TicketType.Create(evt, Details(), both, 0);
        evt.Publish(Now, PublishTestData.With(tickets: [ticket]));

        ErrorsOf(() => ticket.Update(evt, Details(currency: "INR"), both)).Should().ContainKey("currencyCode");
        ticket.Update(evt, Details(price: 450m, status: TicketStatus.Paused), both);
        ticket.Price.Should().Be(450m, "prices may still change; bookings keep the price they paid");
        ticket.Status.Should().Be(TicketStatus.Paused);
    }

    [Fact]
    public void Invalid_updates_change_nothing()
    {
        var evt = Draft();
        var ticket = TicketType.Create(evt, Details(), Npr, 0);

        ErrorsOf(() => ticket.Update(evt, Details(quantity: 0), Npr));
        ticket.AllocatedQuantity.Should().Be(50);
    }

    [Fact]
    public void A_ticket_cannot_be_moved_to_another_event()
    {
        var ticket = TicketType.Create(Draft(), Details(), Npr, 0);

        ((Action)(() => ticket.Update(Draft(), Details(), Npr))).Should().Throw<InvalidOperationException>();
    }

    [Theory]
    [InlineData("NPR", 2)]
    [InlineData("JPY", 0)]
    [InlineData("KWD", 3)]
    public void Currencies_know_their_decimal_places(string code, int decimals)
        => Currencies.DecimalsOf(code).Should().Be(decimals);

    [Fact]
    public void Configured_currencies_default_to_npr_and_are_deduplicated()
    {
        new CurrencyOptions().EffectiveCurrencies().Should().Equal("NPR");
        new CurrencyOptions { Enabled = ["NPR", "npr ", "INR"] }.EffectiveCurrencies().Should().Equal("NPR", "INR");
    }
}
