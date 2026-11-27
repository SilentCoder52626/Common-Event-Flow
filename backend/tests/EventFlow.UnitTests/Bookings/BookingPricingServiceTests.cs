using EventFlow.Api.Features.Bookings;
using EventFlow.Application.Bookings;
using EventFlow.Application.Catalog;
using EventFlow.Application.Inventory;
using EventFlow.Application.Organizers;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Inventory;
using EventFlow.Domain.Organizers;
using EventFlow.Infrastructure.Bookings;
using EventFlow.Infrastructure.Persistence;
using EventFlow.UnitTests.Catalog;
using EventFlow.UnitTests.Inventory;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;
using Microsoft.Extensions.Options;

namespace EventFlow.UnitTests.Bookings;

public sealed class BookingPricingServiceTests : IAsyncDisposable
{
    private static readonly Guid Technology = Guid.Parse("0b6c1f0a-1d1e-4c51-9a01-000000000001");
    private static readonly CancellationToken None = CancellationToken.None;

    private readonly IdentityTestHost _host = new();
    private Guid _owner;

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private IOrganizerEventService Events => _host.Get<IOrganizerEventService>();

    private BookingPricingService Pricing(PricingOptions? options = null, IDiscountPolicy? discounts = null) =>
        new(_host.Get<AppDbContext>(), discounts ?? new NoDiscounts(), Options.Create(options ?? new PricingOptions()));

    private async Task<OrganizerEventView> DraftAsync(BookingModel model)
    {
        await _host.SeedAsync();
        if (_owner == Guid.Empty)
        {
            _owner = (await _host.RegisterAsync()).Id;
            await _host.Get<IOrganizerProfileService>().CreateAsync(
                _owner, new OrganizerProfileDetails("KTM Tech Circle", null, null, null, null, null, null), None);
        }
        return await Events.CreateDraftAsync(_owner, EventDraftTests.Valid(
            starts: new DateTime(2027, 3, 20, 6, 0, 0), ends: new DateTime(2027, 3, 20, 21, 0, 0),
            categoryId: Technology, bookingModel: model) with
        { Venue = EventLocationTests.Venue() }, None);
    }

    private Task<TicketTypeView> TicketAsync(Guid eventId, string name, decimal price, TicketStatus status = TicketStatus.Active) =>
        _host.Get<ITicketTypeService>().CreateAsync(_owner, eventId, TicketTypeTests.Details(name, price: price, quantity: 20, status: status), None);

    private Task<SlotView> SlotAsync(Guid eventId, string name, decimal? price, int hour = 18) =>
        _host.Get<ISlotService>().CreateAsync(_owner, eventId,
            EventSlotTests.Details(name, startHour: hour, endHour: hour + 1, capacity: 10, price: price, currency: price is null ? null : "NPR"), None);

    private Task<OrganizerEventView> PublishAsync(Guid eventId) => Events.PublishAsync(_owner, eventId, None);

    private static DomainException Refused(Func<Task> act) => act.Should().ThrowAsync<DomainException>().GetAwaiter().GetResult().Which;

    [Fact]
    public async Task Tickets_are_priced_from_the_server_records()
    {
        var e = await DraftAsync(BookingModel.TicketsOnly);
        var general = await TicketAsync(e.Id, "General", 500m);
        var vip = await TicketAsync(e.Id, "VIP", 2500m);
        await PublishAsync(e.Id);

        var quote = await Pricing().QuoteAsync(e.Id, [new(general.Id, null, 2), new(vip.Id, null, 1)], null, None);

        quote.CurrencyCode.Should().Be("NPR");
        quote.Lines.Select(l => (l.Description, l.UnitPrice, l.LineTotal)).Should().Equal(("General", 500m, 1000m), ("VIP", 2500m, 2500m));
        quote.TotalAmount.Should().Be(3500m);
    }

    [Fact]
    public async Task Slot_events_price_the_slot_and_describe_it_in_the_event_zone()
    {
        var e = await DraftAsync(BookingModel.SlotsOnly);
        var slot = await SlotAsync(e.Id, "Yoga", 300m, hour: 7);
        await PublishAsync(e.Id);

        var quote = await Pricing().QuoteAsync(e.Id, [new(null, slot.Id, 3)], null, None);

        quote.Lines.Single().Should().Match<PriceLine>(l =>
            l.Description == "Yoga · Sat 20 Mar 2027 07:00" && l.UnitPrice == 300m && l.Quantity == 3);
        quote.TotalAmount.Should().Be(900m);
    }

    [Fact]
    public async Task In_events_with_tickets_and_slots_the_ticket_sets_the_price()
    {
        var e = await DraftAsync(BookingModel.TicketsAndSlots);
        var pass = await TicketAsync(e.Id, "Conference pass", 1500m);
        var workshop = await SlotAsync(e.Id, "Workshop A", null);
        await PublishAsync(e.Id);

        var quote = await Pricing().QuoteAsync(e.Id, [new(pass.Id, workshop.Id, 1)], null, None);

        quote.Lines.Single().Should().Match<PriceLine>(l =>
            l.Description == "Conference pass · Workshop A · Sat 20 Mar 2027 18:00" && l.UnitPrice == 1500m
            && l.TicketTypeId == pass.Id && l.EventSlotId == workshop.Id);
    }

    [Fact]
    public async Task Fees_tax_and_discounts_come_from_settings_and_the_discount_hook()
    {
        var e = await DraftAsync(BookingModel.TicketsOnly);
        var general = await TicketAsync(e.Id, "General", 500m);
        await PublishAsync(e.Id);
        var options = new PricingOptions { PlatformFeePercent = 2m, PlatformFixedFee = { ["NPR"] = 15m }, TaxPercent = 13m };
        var discounts = new FixedDiscount(100m);

        var quote = await Pricing(options, discounts).QuoteAsync(e.Id, [new(general.Id, null, 2)], Guid.NewGuid(), None);

        // 1000 - 100 = 900; fee 18 + 15 = 33; tax 117
        quote.Should().Match<PriceQuote>(q => q.DiscountAmount == 100m && q.FeeAmount == 33m && q.TaxAmount == 117m && q.TotalAmount == 1050m);
        discounts.Seen!.Should().Match<DiscountContext>(c => c.EventId == e.Id && c.Subtotal == 1000m && c.CurrencyCode == "NPR");
    }

    [Fact]
    public async Task Each_line_must_fit_the_booking_model()
    {
        var e = await DraftAsync(BookingModel.TicketsAndSlots);
        var pass = await TicketAsync(e.Id, "Conference pass", 1500m);
        var workshop = await SlotAsync(e.Id, "Workshop A", null);
        await PublishAsync(e.Id);

        Refused(() => Pricing().QuoteAsync(e.Id, [new(pass.Id, null, 1), new(null, workshop.Id, 1), new(pass.Id, workshop.Id, 0)], null, None))
            .Errors.Keys.Should().BeEquivalentTo("lines[0].eventSlotId", "lines[1].ticketTypeId", "lines[2].quantity");
    }

    [Fact]
    public async Task Tickets_and_slots_of_other_events_hidden_tickets_and_repeats_are_refused()
    {
        var other = await DraftAsync(BookingModel.TicketsOnly);
        var foreign = await TicketAsync(other.Id, "Elsewhere", 100m);
        await PublishAsync(other.Id);
        var e = await DraftAsync(BookingModel.TicketsOnly);
        var general = await TicketAsync(e.Id, "General", 500m);
        var hidden = await TicketAsync(e.Id, "Staff", 0m, TicketStatus.Hidden);
        await PublishAsync(e.Id);

        Refused(() => Pricing().QuoteAsync(e.Id,
            [new(foreign.Id, null, 1), new(hidden.Id, null, 1), new(general.Id, null, 1), new(general.Id, null, 2), new(general.Id, Guid.NewGuid(), 1)], null, None))
            .Errors.Keys.Should().BeEquivalentTo("lines[0].ticketTypeId", "lines[1].ticketTypeId", "lines[3]", "lines[4].eventSlotId");
    }

    [Fact]
    public async Task Only_published_events_can_be_priced()
    {
        var e = await DraftAsync(BookingModel.TicketsOnly);
        var general = await TicketAsync(e.Id, "General", 500m);

        Refused(() => Pricing().QuoteAsync(e.Id, [new(general.Id, null, 1)], null, None)).Code.Should().Be(ErrorCodes.NotFound);
        Refused(() => Pricing().QuoteAsync(Guid.NewGuid(), [new(general.Id, null, 1)], null, None)).Code.Should().Be(ErrorCodes.NotFound);
    }

    [Fact]
    public async Task Empty_and_oversized_selections_are_refused()
    {
        var e = await DraftAsync(BookingModel.TicketsOnly);
        var general = await TicketAsync(e.Id, "General", 500m);
        await PublishAsync(e.Id);

        Refused(() => Pricing().QuoteAsync(e.Id, [], null, None)).Errors.Should().ContainKey("lines");
        Refused(() => Pricing().QuoteAsync(e.Id, [new(general.Id, null, Booking.MaxPlaces + 1)], null, None)).Errors.Should().ContainKey("lines");
    }

    [Fact]
    public void The_request_contract_has_no_way_to_send_a_price()
    {
        var fields = typeof(QuoteRequest).GetProperties().Concat(typeof(QuoteLineRequest).GetProperties()).Select(p => p.Name);
        fields.Should().BeEquivalentTo("EventId", "Lines", "TicketTypeId", "EventSlotId", "Quantity");
        typeof(SelectedLine).GetProperties().Select(p => p.Name).Should().BeEquivalentTo("TicketTypeId", "EventSlotId", "Quantity");
    }

    [Theory]
    [InlineData(-1, 0, "PlatformFeePercent")]
    [InlineData(0, 101, "TaxPercent")]
    public void Wrong_pricing_settings_stop_the_app_from_starting(decimal fee, decimal tax, string named)
    {
        var result = new PricingOptionsValidator().Validate(null, new PricingOptions { PlatformFeePercent = fee, TaxPercent = tax });

        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain(named);
    }

    [Fact]
    public void Fixed_fees_must_be_valid_amounts_in_known_currencies()
    {
        var result = new PricingOptionsValidator().Validate(null, new PricingOptions
        {
            PlatformFixedFee = { ["NPR"] = 10.555m, ["XYZ"] = 1m, ["JPY"] = 30m },
        });

        result.FailureMessage.Should().Contain("PlatformFixedFee:NPR").And.Contain("PlatformFixedFee:XYZ").And.NotContain("JPY");
        new PricingOptionsValidator().Validate(null, new PricingOptions()).Succeeded.Should().BeTrue("the launch default is no fee and no tax");
    }

    private sealed class FixedDiscount(decimal amount) : IDiscountPolicy
    {
        public DiscountContext? Seen { get; private set; }

        public Task<PriceDiscount?> FindAsync(DiscountContext context, CancellationToken cancellationToken)
        {
            Seen = context;
            return Task.FromResult<PriceDiscount?>(new PriceDiscount(amount, "Test discount"));
        }
    }
}
