using EventFlow.Application.Bookings;
using EventFlow.Application.Catalog;
using EventFlow.Application.Common;
using EventFlow.Application.Inventory;
using EventFlow.Application.Organizers;
using EventFlow.Application.Payments;
using EventFlow.Application.Reporting;
using EventFlow.Application.Ticketing;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Organizers;
using EventFlow.Domain.Payments;
using EventFlow.Infrastructure.Bookings;
using EventFlow.Infrastructure.Email;
using EventFlow.Infrastructure.Inventory;
using EventFlow.Infrastructure.Payments;
using EventFlow.Infrastructure.Persistence;
using EventFlow.Infrastructure.Reporting;
using EventFlow.Infrastructure.Ticketing;
using EventFlow.UnitTests.Catalog;
using EventFlow.UnitTests.Inventory;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace EventFlow.UnitTests.Reporting;

/// <summary>Organizer reports: the money rules on their own, then a whole event (Phase 9.1).</summary>
public sealed class EventReportTests : IAsyncDisposable
{
    private static readonly Guid Technology = Guid.Parse("0b6c1f0a-1d1e-4c51-9a01-000000000001");
    private static readonly CancellationToken None = CancellationToken.None;

    private readonly IdentityTestHost _host = new();

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private AppDbContext Db => _host.Get<AppDbContext>();

    // ---- The money rules --------------------------------------------------------------------------

    [Fact]
    public void Net_is_received_less_refunds_less_the_fee_on_what_was_kept()
    {
        var money = EventMoney.Summarize(
            [("NPR", 1650m)],
            [
                new ReceivedPayment("NPR", 1100m, 0m, 100m),   // kept in full: the whole fee
                new ReceivedPayment("NPR", 550m, 275m, 50m),   // half refunded: half the fee
                new ReceivedPayment("NPR", 330m, 330m, 30m),   // refunded in full: no fee
            ],
            [("NPR", 40m)]);

        money.Should().ContainSingle().Which.Should().Be(new MoneySummary(
            "NPR", BookingValue: 1650m, PaymentsReceived: 1980m, PaymentCount: 3, Refunded: 605m, RefundsInProgress: 40m, Fees: 125m, Net: 1250m));
    }

    [Fact]
    public void Each_currency_is_kept_apart_and_fees_round_to_the_smallest_unit()
    {
        var money = EventMoney.Summarize(
            [("USD", 30m), ("NPR", 0m)],
            [new ReceivedPayment("USD", 30m, 10m, 1m), new ReceivedPayment("JPY", 1000m, 333m, 100m)],
            []);

        money.Select(m => m.CurrencyCode).Should().Equal("JPY", "NPR", "USD");
        money.Single(m => m.CurrencyCode == "USD").Fees.Should().Be(0.67m, "1 × (1 − 10/30) rounded to cents");
        money.Single(m => m.CurrencyCode == "JPY").Fees.Should().Be(67m, "100 × (1 − 333/1000) rounded to whole yen");
        money.Single(m => m.CurrencyCode == "NPR").Should().Be(new MoneySummary("NPR", 0, 0, 0, 0, 0, 0, 0));
        EventMoney.Summarize([], [], []).Should().BeEmpty();
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(6, 1, 0.1667)]
    [InlineData(4, 4, 1)]
    public void Attendance_is_the_share_of_valid_tickets_checked_in(int valid, int inside, decimal rate) =>
        EventMoney.AttendanceRate(valid, inside).Should().Be(rate);

    // ---- A whole event ----------------------------------------------------------------------------

    private sealed record World(Guid Owner, Guid Stranger, Guid EventId, Guid Vip, Guid General, BookingView A, BookingView B, BookingView C, BookingView D, BookingView E);

    /// <summary>
    /// A 10% platform fee; VIP NPR 500 and free General tickets. A: 2 VIP paid. B: 1 VIP paid, then half refunded.
    /// C: 3 General, one checked in. D: 1 VIP waiting for payment. E: 1 General, cancelled by the attendee.
    /// </summary>
    private async Task<World> EventAsync()
    {
        var gateway = new SimulatedPaymentProvider(_host.Get<IDistributedCache>(),
            Options.Create(new AppUrlOptions { WebBaseUrl = TestNotifications.Web }), Options.Create(new PaymentOptions()));
        await _host.SeedAsync();
        var owner = (await _host.RegisterAsync("organizer@example.com", name: "Kiran Shrestha")).Id;
        await _host.Get<IOrganizerProfileService>().CreateAsync(owner, new OrganizerProfileDetails("KTM Tech Circle", null, null, null, null, null, null), None);
        var attendee = (await _host.RegisterAsync("asha@example.com")).Id;
        var stranger = (await _host.RegisterAsync("bikash@example.com", name: "Bikash Thapa")).Id;
        var e = await _host.Get<IOrganizerEventService>().CreateDraftAsync(owner,
            EventDraftTests.Valid(title: "Kathmandu Design Sprint", categoryId: Technology, starts: new DateTime(2027, 3, 20, 18, 0, 0), ends: new DateTime(2027, 3, 20, 21, 0, 0))
                with
            { Venue = EventLocationTests.Venue() }, None);
        var vip = (await _host.Get<ITicketTypeService>().CreateAsync(owner, e.Id, TicketTypeTests.Details("VIP", price: 500m, quantity: 20), None)).Id;
        var general = (await _host.Get<ITicketTypeService>().CreateAsync(owner, e.Id, TicketTypeTests.Details("General", price: 0m, quantity: 20), None)).Id;
        await _host.Get<IOrganizerEventService>().PublishAsync(owner, e.Id, None);

        var store = new FakeInventoryCounterStore(Db);
        var inventory = new InventoryReservationService(Db, store, _host.Clock, NullLogger<InventoryReservationService>.Instance);
        var registry = new PaymentProviderRegistry([gateway], Options.Create(new PaymentOptions { EnabledProviders = ["simulated"] }), new TestHostEnvironment());
        var refunds = new RefundService(Db, registry, _host.Clock, TestNotifications.For(_host), NullLogger<RefundService>.Instance);
        var processor = new PaymentProcessor(Db, inventory, store, refunds, _host.Clock, TestTickets.Issuer(Db), TestNotifications.For(_host), NullLogger<PaymentProcessor>.Instance);
        var pricing = new BookingPricingService(Db, new NoDiscounts(), Options.Create(new PricingOptions { PlatformFeePercent = 10m }));
        var bookings = new BookingService(Db, pricing, inventory, store, _host.Clock, TestPlatformSettings.Defaults,
            TestTickets.Issuer(Db), TestNotifications.For(_host), NullLogger<BookingService>.Instance);
        var payments = new PaymentService(Db, registry, processor, TestPlatformSettings.Defaults, _host.Clock, Options.Create(new AppUrlOptions { WebBaseUrl = TestNotifications.Web }), NullLogger<PaymentService>.Instance);
        var cancellations = new BookingCancellationService(Db, bookings, inventory, store, refunds, _host.Get<IEventAccessGuard>(), _host.Get<IAuditTrail>(),
            _host.Clock, TestTickets.Issuer(Db), TestNotifications.For(_host), NullLogger<BookingCancellationService>.Instance);
        var management = new RefundManagementService(Db, refunds, _host.Get<IEventAccessGuard>(), _host.Get<IAuditTrail>(), _host.Clock, NullLogger<RefundManagementService>.Instance);
        var keys = 0;

        async Task<BookingView> Book(Guid ticket, int places) =>
            (await bookings.CreateAsync(attendee, new CreateBookingCommand(e.Id, $"checkout-report-{++keys}", [new SelectedLine(ticket, null, places)], null), None)).Booking;
        async Task<PaymentView> Pay(BookingView booking)
        {
            var p = await payments.StartAsync(attendee, booking.Id, "simulated", $"pay-report-{++keys}", None);
            await gateway.CompleteAsync(p.Reference, SimulatedChoice.Pay, null, None);
            return await payments.VerifyMineAsync(attendee, p.Id, None);
        }

        _host.Clock.Now = new DateTimeOffset(2027, 3, 1, 4, 0, 0, TimeSpan.Zero);  // 1 March, 09:45 in Kathmandu
        var a = await Book(vip, 2);
        await Pay(a);
        _host.Clock.Now = new DateTimeOffset(2027, 3, 1, 20, 0, 0, TimeSpan.Zero); // already 2 March in Kathmandu
        var b = await Book(vip, 1);
        var paidB = await Pay(b);
        await management.RequestAsync(new RefundRequester(owner, false), paidB.Id, 275m, "Seat was behind a pillar.", None);
        var c = await Book(general, 3);
        var d = await Book(vip, 1);
        var eBooking = await Book(general, 1);
        await cancellations.CancelMineAsync(attendee, eBooking.Id, null, None);

        var firstOfC = await Db.IssuedTickets.AsNoTracking().Where(t => t.BookingId == c.Id).OrderBy(t => t.PublicCode).FirstAsync();
        _host.Clock.Now = new DateTimeOffset(2027, 3, 20, 12, 0, 0, TimeSpan.Zero);
        await new CheckInService(Db, _host.Get<IEventAccessGuard>(), store, _host.Get<IAuditTrail>(), _host.Clock, NullLogger<CheckInService>.Instance)
            .CheckInAsync(owner, e.Id, new CheckInInput(null, firstOfC.PublicCode), None);

        return new World(owner, stranger, e.Id, vip, general, a, b, c, d, eBooking);
    }

    private EventReportService Reports => new(Db, _host.Get<IEventAccessGuard>(), _host.Clock);

    [Fact]
    public async Task The_summary_counts_bookings_places_money_and_check_ins_each_for_what_it_is()
    {
        var w = await EventAsync();

        var report = await Reports.SummaryAsync(w.Owner, w.EventId, ReportFilter.None, None);

        report.Bookings.Should().Be(new BookingCounts(Total: 5, Confirmed: 3, PendingPayment: 1, PaymentReview: 0, Cancelled: 1, Expired: 0));
        report.Places.Should().Be(new PlaceCounts(Capacity: 120, Confirmed: 6, Held: 1, Remaining: 113), "places are attendees, not orders");
        report.Money.Should().ContainSingle().Which.Should().Be(new MoneySummary(
            "NPR", BookingValue: 1650m, PaymentsReceived: 1650m, PaymentCount: 2, Refunded: 275m, RefundsInProgress: 0m, Fees: 125m, Net: 1250m));
        report.CheckIns.Should().Be(new CheckInCounts(ValidTickets: 6, CheckedIn: 1, NotYetIn: 5, AttendanceRate: 0.1667m));
        report.Filtered.Should().BeFalse();
        report.Should().Match<EventSummaryReport>(r => r.Title == "Kathmandu Design Sprint" && r.Status == EventStatus.Published && r.TimeZoneId == "Asia/Kathmandu");
    }

    [Fact]
    public async Task Sales_are_split_by_ticket_type_and_by_day_in_the_events_time_zone()
    {
        var w = await EventAsync();

        var sales = await Reports.SalesAsync(w.Owner, w.EventId, ReportFilter.None, None);

        sales.Tickets.Select(t => (t.Name, t.Confirmed, t.Held, t.Remaining, t.SalesValue, t.Bookings)).Should().Equal(
            ("VIP", 3, 1, 16, 1500m, 2),
            ("General", 3, 0, 17, 0m, 1));
        sales.Slots.Should().BeEmpty();
        sales.Daily.Should().Equal(
            new DailySales(new DateOnly(2027, 3, 1), "NPR", Bookings: 1, Places: 2, Value: 1100m),
            new DailySales(new DateOnly(2027, 3, 2), "NPR", Bookings: 2, Places: 4, Value: 550m));
    }

    [Fact]
    public async Task Only_the_events_organizer_sees_its_reports()
    {
        var w = await EventAsync();

        foreach (var who in new[] { w.Stranger, Guid.NewGuid() })
        {
            var summary = async () => await Reports.SummaryAsync(who, w.EventId, ReportFilter.None, None);
            (await summary.Should().ThrowAsync<DomainException>()).Which.Code.Should().Be(ErrorCodes.ForbiddenEventAccess);
        }
        var sales = async () => await Reports.SalesAsync(w.Stranger, w.EventId, ReportFilter.None, None);
        (await sales.Should().ThrowAsync<DomainException>()).Which.Code.Should().Be(ErrorCodes.ForbiddenEventAccess);
    }

    [Fact]
    public async Task A_new_event_reports_zeros_rather_than_nothing()
    {
        await _host.SeedAsync();
        var owner = (await _host.RegisterAsync("organizer@example.com")).Id;
        var e = await _host.Get<IOrganizerEventService>().CreateDraftAsync(owner, EventDraftTests.Valid(categoryId: Technology), None);

        var report = await Reports.SummaryAsync(owner, e.Id, ReportFilter.None, None);

        report.Bookings.Should().Be(new BookingCounts(0, 0, 0, 0, 0, 0));
        report.Money.Should().BeEmpty();
        report.CheckIns.Should().Be(new CheckInCounts(0, 0, 0, 0));
        (await Reports.SalesAsync(owner, e.Id, ReportFilter.None, None)).Daily.Should().BeEmpty();
    }

    // ---- Filters (FR-DASH-07) ---------------------------------------------------------------------

    [Fact]
    public async Task A_ticket_filter_describes_only_the_bookings_with_that_ticket_but_keeps_capacity_event_wide()
    {
        var w = await EventAsync();
        var vipOnly = new ReportFilter(TicketTypeId: w.Vip);

        var report = await Reports.SummaryAsync(w.Owner, w.EventId, vipOnly, None);

        report.Filtered.Should().BeTrue();
        report.Bookings.Should().Be(new BookingCounts(Total: 3, Confirmed: 2, PendingPayment: 1, PaymentReview: 0, Cancelled: 0, Expired: 0));
        report.Places.Should().Be(new PlaceCounts(Capacity: 120, Confirmed: 3, Held: 1, Remaining: 113), "capacity is the whole event's");
        report.Money.Should().ContainSingle().Which.Should().Be(new MoneySummary(
            "NPR", BookingValue: 1650m, PaymentsReceived: 1650m, PaymentCount: 2, Refunded: 275m, RefundsInProgress: 0m, Fees: 125m, Net: 1250m));
        report.CheckIns.Should().Be(new CheckInCounts(ValidTickets: 3, CheckedIn: 0, NotYetIn: 3, AttendanceRate: 0m));

        var sales = await Reports.SalesAsync(w.Owner, w.EventId, vipOnly, None);
        sales.Tickets.Select(t => (t.Name, t.Confirmed, t.Held, t.Remaining, t.SalesValue, t.Bookings)).Should().Equal(
            ("VIP", 3, 1, 16, 1500m, 2),
            ("General", 0, 0, 17, 0m, 0));
    }

    [Fact]
    public async Task Dates_are_whole_days_booked_in_the_events_time_zone()
    {
        var w = await EventAsync();

        // A was booked at 04:00 UTC on 1 March; the rest at 20:00 UTC, already 2 March in Kathmandu.
        var first = await Reports.SummaryAsync(w.Owner, w.EventId, new ReportFilter(To: new DateOnly(2027, 3, 1)), None);
        first.Bookings.Total.Should().Be(1);
        first.Places.Confirmed.Should().Be(2);
        first.CheckIns.Should().Be(new CheckInCounts(2, 0, 2, 0m));

        var second = new ReportFilter(From: new DateOnly(2027, 3, 2), To: new DateOnly(2027, 3, 2));
        (await Reports.SummaryAsync(w.Owner, w.EventId, second, None)).Bookings.Should().Be(new BookingCounts(4, 2, 1, 0, 1, 0));
        (await Reports.SalesAsync(w.Owner, w.EventId, second, None)).Daily.Should().Equal(
            new DailySales(new DateOnly(2027, 3, 2), "NPR", Bookings: 2, Places: 4, Value: 550m));

        (await Reports.SummaryAsync(w.Owner, w.EventId, new ReportFilter(From: new DateOnly(2027, 3, 3)), None)).Bookings.Total.Should().Be(0);
    }

    [Fact]
    public async Task Booking_and_payment_status_filters_pick_those_bookings()
    {
        var w = await EventAsync();

        var cancelled = await Reports.SummaryAsync(w.Owner, w.EventId, new ReportFilter(BookingStatus: BookingStatus.Cancelled), None);
        cancelled.Bookings.Should().Be(new BookingCounts(1, 0, 0, 0, 1, 0));
        cancelled.Places.Confirmed.Should().Be(0);
        cancelled.Money.Should().BeEmpty("a free booking moved no money");

        var refunded = await Reports.SummaryAsync(w.Owner, w.EventId, new ReportFilter(PaymentStatus: PaymentStatus.PartiallyRefunded), None);
        refunded.Bookings.Total.Should().Be(1);
        refunded.Money.Should().ContainSingle().Which.Should().Be(new MoneySummary(
            "NPR", BookingValue: 550m, PaymentsReceived: 550m, PaymentCount: 1, Refunded: 275m, RefundsInProgress: 0m, Fees: 25m, Net: 250m));

        var combined = new ReportFilter(TicketTypeId: w.General, PaymentStatus: PaymentStatus.Succeeded);
        (await Reports.SummaryAsync(w.Owner, w.EventId, combined, None)).Bookings.Total.Should().Be(0, "free bookings have no payment");
    }

    [Fact]
    public async Task A_start_after_the_end_is_refused()
    {
        var w = await EventAsync();

        var report = async () => await Reports.SummaryAsync(w.Owner, w.EventId, new ReportFilter(new DateOnly(2027, 3, 5), new DateOnly(2027, 3, 1)), None);

        (await report.Should().ThrowAsync<DomainException>()).Which.Code.Should().Be(ErrorCodes.ValidationFailed);
    }
}
