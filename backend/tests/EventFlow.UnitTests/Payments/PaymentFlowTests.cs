using EventFlow.Application.Bookings;
using EventFlow.Application.Catalog;
using EventFlow.Application.Inventory;
using EventFlow.Application.Organizers;
using EventFlow.Application.Payments;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Inventory;
using EventFlow.Domain.Organizers;
using EventFlow.Domain.Payments;
using EventFlow.Infrastructure.Bookings;
using EventFlow.Infrastructure.Email;
using EventFlow.Infrastructure.Inventory;
using EventFlow.Infrastructure.Payments;
using EventFlow.Infrastructure.Persistence;
using EventFlow.UnitTests.Catalog;
using EventFlow.UnitTests.Inventory;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace EventFlow.UnitTests.Payments;

/// <summary>Starting, completing and verifying payments with the simulated provider (Phase 6.2).</summary>
public sealed class PaymentFlowTests : IAsyncDisposable
{
    private static readonly Guid Technology = Guid.Parse("0b6c1f0a-1d1e-4c51-9a01-000000000001");
    private static readonly CancellationToken None = CancellationToken.None;

    private readonly IdentityTestHost _host = new();
    private Guid _organizer;
    private Guid _attendee;
    private Guid _eventId;
    private Guid _ticketId;
    private int _keys;

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private AppDbContext Db => _host.Get<AppDbContext>();

    private FakeInventoryCounterStore Store { get; set; } = null!;

    private SimulatedPaymentProvider Simulated => new(_host.Get<IDistributedCache>(), Options.Create(new AppUrlOptions { WebBaseUrl = "https://events.example.test" }), Options.Create(new PaymentOptions()));

    private sealed class Env(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;

        public string ApplicationName { get; set; } = "EventFlow.Api";

        public string ContentRootPath { get; set; } = ".";

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    /// <summary>A real provider stand-in that can be made to fail when starting.</summary>
    private sealed class OtherProvider : IPaymentProvider
    {
        public bool Broken { get; set; }

        public string Code => "otherpay";

        public PaymentProviderCapabilities Capabilities { get; } = new("Other Pay", false, true, false, ["NPR"]);

        public Task<PaymentInitiation> InitiateAsync(InitiatePaymentRequest request, CancellationToken cancellationToken) =>
            Broken
                ? throw new HttpRequestException("Provider down.")
                : Task.FromResult(new PaymentInitiation(new Uri("https://pay.example.test/checkout"), "POST",
                    new Dictionary<string, string> { ["ref"] = request.MerchantReference }, "op-session-1", null));

        public Task<PaymentOutcome> VerifyAsync(VerifyPaymentRequest request, CancellationToken cancellationToken) =>
            Task.FromResult(new PaymentOutcome(ProviderPaymentStatus.Pending, request.MerchantReference));

        public Task<CallbackParseResult> ParseCallbackAsync(ProviderCallback callback, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<RefundOutcome> RefundAsync(RefundPaymentRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<RefundOutcome> QueryRefundAsync(RefundLookup request, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private readonly OtherProvider _other = new();

    private (PaymentService Service, SimulatedPaymentProvider Gateway) Payments(params string[] enabled)
    {
        Store = new FakeInventoryCounterStore(Db);
        var inventory = new InventoryReservationService(Db, Store, _host.Clock, NullLogger<InventoryReservationService>.Instance);
        var gateway = Simulated;
        var registry = new PaymentProviderRegistry([gateway, _other],
            Options.Create(new PaymentOptions { EnabledProviders = enabled.Length == 0 ? ["simulated", "otherpay"] : [.. enabled] }),
            new Env("Development"));
        var refunds = new RefundService(Db, registry, _host.Clock, TestNotifications.For(_host), NullLogger<RefundService>.Instance);
        var processor = new PaymentProcessor(Db, inventory, Store, refunds, _host.Clock, TestTickets.Issuer(Db), TestNotifications.For(_host), NullLogger<PaymentProcessor>.Instance);
        var service = new PaymentService(Db, registry, processor, TestPlatformSettings.Defaults, _host.Clock,
            Options.Create(new AppUrlOptions { WebBaseUrl = "https://events.example.test" }), NullLogger<PaymentService>.Instance);
        return (service, gateway);
    }

    private async Task SetUpAsync(decimal price = 500m)
    {
        await _host.SeedAsync();
        _organizer = (await _host.RegisterAsync("organizer@example.com")).Id;
        await _host.Get<IOrganizerProfileService>().CreateAsync(
            _organizer, new OrganizerProfileDetails("KTM Tech Circle", null, null, null, null, null, null), None);
        _attendee = (await _host.RegisterAsync("asha@example.com")).Id;
        var e = await _host.Get<IOrganizerEventService>().CreateDraftAsync(_organizer,
            EventDraftTests.Valid(categoryId: Technology) with { Venue = EventLocationTests.Venue() }, None);
        _ticketId = (await _host.Get<ITicketTypeService>().CreateAsync(_organizer, e.Id, TicketTypeTests.Details("General", price: price, quantity: 20), None)).Id;
        await _host.Get<IOrganizerEventService>().PublishAsync(_organizer, e.Id, None);
        _eventId = e.Id;
    }

    private async Task<BookingView> BookAsync(Guid? user = null, int quantity = 2)
    {
        Store = new FakeInventoryCounterStore(Db);
        var inventory = new InventoryReservationService(Db, Store, _host.Clock, NullLogger<InventoryReservationService>.Instance);
        var bookings = new BookingService(Db, _host.Get<IBookingPricingService>(), inventory, Store, _host.Clock,
            TestPlatformSettings.Defaults, TestTickets.Issuer(Db), TestNotifications.For(_host), NullLogger<BookingService>.Instance);
        return (await bookings.CreateAsync(user ?? _attendee, new CreateBookingCommand(
            _eventId, $"checkout-pay-{++_keys:0000}", [new SelectedLine(_ticketId, null, quantity)], null), None)).Booking;
    }

    private async Task<InventoryCounts> TicketAsync() => (await Db.TicketTypes.AsNoTracking().SingleAsync(t => t.Id == _ticketId)).Counts;

    private async Task<BookingStatus> BookingStatusAsync(Guid id) => (await Db.Bookings.AsNoTracking().SingleAsync(b => b.Id == id)).Status;

    private static async Task<DomainException> RefusedAsync(Func<Task> act) => (await act.Should().ThrowAsync<DomainException>()).Which;

    // ---- Starting ------------------------------------------------------------------------------

    [Fact]
    public async Task Starting_sends_the_payer_to_the_simulated_gateway_for_the_bookings_total()
    {
        await SetUpAsync();
        var booking = await BookAsync(quantity: 2);
        var (payments, gateway) = Payments();

        var payment = await payments.StartAsync(_attendee, booking.Id, "Simulated", "pay-click-0001", None);

        payment.Should().Match<PaymentView>(p =>
            p.Status == PaymentStatus.Pending && p.Amount == 1000m && p.CurrencyCode == "NPR" && p.IsSimulated && p.Provider == "simulated"
            && p.BookingNumber == booking.BookingNumber && p.BookingStatus == BookingStatus.PendingPayment);
        payment.Redirect!.Url.Should().Be(new Uri($"https://events.example.test/pay/simulated/{payment.Reference}"));
        payment.Redirect.Method.Should().Be("GET");
        var session = (await gateway.GetAsync(payment.Reference, None))!;
        session.Should().Match<SimulatedSession>(s => s.Amount == 1000m && s.Status == "Pending" && s.BookingNumber == booking.BookingNumber);
        session.ReturnUrl.Should().Be(new Uri($"https://events.example.test/bookings/{booking.Id}?payment={payment.Id}"));
    }

    [Fact]
    public async Task Retrying_a_click_returns_the_same_payment_and_destination()
    {
        await SetUpAsync();
        var booking = await BookAsync();
        var (payments, _) = Payments();

        var first = await payments.StartAsync(_attendee, booking.Id, "otherpay", "pay-click-0001", None);
        var again = await payments.StartAsync(_attendee, booking.Id, "otherpay", "pay-click-0001", None);
        var secondClick = await payments.StartAsync(_attendee, booking.Id, "otherpay", "pay-click-0002", None);

        again.Should().BeEquivalentTo(first);
        first.Redirect!.Method.Should().Be("POST");
        first.Redirect.Fields.Should().Equal(new Dictionary<string, string> { ["ref"] = first.Reference });
        secondClick.Id.Should().Be(first.Id, "a booking keeps one open payment per provider");
        (await Db.PaymentAttempts.CountAsync()).Should().Be(2);
        (await Db.Payments.AsNoTracking().SingleAsync()).ProviderTransactionId.Should().Be("op-session-1");
    }

    [Fact]
    public async Task Switching_provider_abandons_the_unpaid_payment()
    {
        await SetUpAsync();
        var booking = await BookAsync();
        var (payments, _) = Payments();
        var simulated = await payments.StartAsync(_attendee, booking.Id, "simulated", "pay-click-0001", None);

        var other = await payments.StartAsync(_attendee, booking.Id, "otherpay", "pay-click-0002", None);

        other.Id.Should().NotBe(simulated.Id);
        (await Db.Payments.AsNoTracking().SingleAsync(p => p.Id == simulated.Id)).Should().Match<Payment>(p =>
            p.Status == PaymentStatus.Cancelled && p.FailureCode == "ABANDONED");
    }

    [Fact]
    public async Task Only_the_owners_unpaid_booking_can_be_paid_and_only_with_a_method_that_is_on()
    {
        await SetUpAsync();
        var booking = await BookAsync();
        var (payments, _) = Payments("simulated");

        (await RefusedAsync(() => payments.StartAsync(_organizer, booking.Id, "simulated", "pay-click-0001", None))).Code.Should().Be(ErrorCodes.NotFound);
        (await RefusedAsync(() => payments.StartAsync(_attendee, booking.Id, "otherpay", "pay-click-0002", None))).Code.Should().Be(ErrorCodes.PaymentProviderUnavailable);
        (await RefusedAsync(() => payments.StartAsync(_attendee, booking.Id, "simulated", "short", None))).Errors.Should().ContainKey("idempotencyKey");

        _host.Clock.Now = booking.ExpiresAtUtc!.Value;
        var late = await RefusedAsync(() => payments.StartAsync(_attendee, booking.Id, "simulated", "pay-click-0003", None));
        late.Code.Should().Be(ErrorCodes.PaymentNotAllowed);
        late.Message.Should().Contain("run out");
    }

    [Fact]
    public async Task A_free_booking_has_nothing_to_pay()
    {
        await SetUpAsync(price: 0m);
        var booking = await BookAsync();
        var (payments, _) = Payments();

        (await RefusedAsync(() => payments.StartAsync(_attendee, booking.Id, "simulated", "pay-click-0001", None))).Code.Should().Be(ErrorCodes.PaymentNotAllowed);
    }

    [Fact]
    public async Task A_provider_that_cannot_start_is_reported_and_the_attempt_marked_failed()
    {
        await SetUpAsync();
        var booking = await BookAsync();
        var (payments, _) = Payments();
        _other.Broken = true;

        (await RefusedAsync(() => payments.StartAsync(_attendee, booking.Id, "otherpay", "pay-click-0001", None))).Code.Should().Be(ErrorCodes.PaymentProviderUnavailable);
        (await Db.PaymentAttempts.AsNoTracking().SingleAsync()).Status.Should().Be(PaymentAttemptStatus.Failed);
    }

    // ---- Paying and verifying ------------------------------------------------------------------

    [Fact]
    public async Task A_verified_simulated_payment_confirms_the_booking_and_its_places()
    {
        await SetUpAsync();
        var booking = await BookAsync(quantity: 2);
        var (payments, gateway) = Payments();
        var payment = await payments.StartAsync(_attendee, booking.Id, "simulated", "pay-click-0001", None);
        (await TicketAsync()).Should().Be(new InventoryCounts(20, 2, 0));

        var back = await gateway.CompleteAsync(payment.Reference, SimulatedChoice.Pay, null, None);
        back.Should().Be(new Uri($"https://events.example.test/bookings/{booking.Id}?payment={payment.Id}"));
        (await BookingStatusAsync(booking.Id)).Should().Be(BookingStatus.PendingPayment, "nothing changes until the platform verifies");

        var verified = await payments.VerifyMineAsync(_attendee, payment.Id, None);

        verified.Should().Match<PaymentView>(p => p.Status == PaymentStatus.Succeeded && p.BookingStatus == BookingStatus.Confirmed && p.Redirect == null);
        (await TicketAsync()).Should().Be(new InventoryCounts(20, 0, 2));
        var history = await Db.BookingStatusHistory.AsNoTracking().Where(h => h.BookingId == booking.Id).OrderBy(h => h.CreatedAtUtc).ToListAsync();
        history[^1].Should().Match<BookingStatusChange>(h => h.NewStatus == BookingStatus.Confirmed && h.Actor == BookingActor.System && h.Reason!.Contains(payment.Reference));
    }

    [Fact]
    public async Task Verifying_again_changes_nothing()
    {
        await SetUpAsync();
        var booking = await BookAsync();
        var (payments, gateway) = Payments();
        var payment = await payments.StartAsync(_attendee, booking.Id, "simulated", "pay-click-0001", None);
        await gateway.CompleteAsync(payment.Reference, SimulatedChoice.Pay, null, None);
        await payments.VerifyMineAsync(_attendee, payment.Id, None);
        var confirmations = await Db.InventoryLedger.CountAsync(l => l.BookingId == booking.Id && l.Movement == InventoryMovement.Confirm);

        var again = await payments.VerifyMineAsync(_attendee, payment.Id, None);

        again.Status.Should().Be(PaymentStatus.Succeeded);
        (await Db.InventoryLedger.CountAsync(l => l.BookingId == booking.Id && l.Movement == InventoryMovement.Confirm)).Should().Be(confirmations);
        (await TicketAsync()).Should().Be(new InventoryCounts(20, 0, 2));
        (await RefusedAsync(() => payments.StartAsync(_attendee, booking.Id, "simulated", "pay-click-0002", None))).Code.Should().Be(ErrorCodes.PaymentNotAllowed);
    }

    [Fact]
    public async Task A_payment_for_the_wrong_amount_puts_the_booking_under_review_and_keeps_its_places_held()
    {
        await SetUpAsync();
        var booking = await BookAsync(quantity: 2);
        var (payments, gateway) = Payments();
        var payment = await payments.StartAsync(_attendee, booking.Id, "simulated", "pay-click-0001", None);
        await gateway.CompleteAsync(payment.Reference, SimulatedChoice.Pay, 10m, None);

        var verified = await payments.VerifyMineAsync(_attendee, payment.Id, None);

        verified.Should().Match<PaymentView>(p => p.Status == PaymentStatus.ReconciliationRequired && p.BookingStatus == BookingStatus.PaymentReview);
        verified.FailureMessage.Should().Contain("1000");
        (await TicketAsync()).Should().Be(new InventoryCounts(20, 2, 0));
    }

    [Theory]
    [InlineData(SimulatedChoice.Fail, PaymentStatus.Failed)]
    [InlineData(SimulatedChoice.Cancel, PaymentStatus.Cancelled)]
    public async Task A_declined_or_cancelled_payment_leaves_the_booking_waiting_and_can_be_retried(SimulatedChoice choice, PaymentStatus expected)
    {
        await SetUpAsync();
        var booking = await BookAsync();
        var (payments, gateway) = Payments();
        var payment = await payments.StartAsync(_attendee, booking.Id, "simulated", "pay-click-0001", None);
        await gateway.CompleteAsync(payment.Reference, choice, null, None);

        var verified = await payments.VerifyMineAsync(_attendee, payment.Id, None);

        verified.Should().Match<PaymentView>(p => p.Status == expected && p.BookingStatus == BookingStatus.PendingPayment && p.FailureMessage != null);
        var retry = await payments.StartAsync(_attendee, booking.Id, "simulated", "pay-click-0002", None);
        retry.Id.Should().NotBe(payment.Id);
        retry.Status.Should().Be(PaymentStatus.Pending);
    }

    [Fact]
    public async Task Verifying_before_paying_reports_it_still_pending()
    {
        await SetUpAsync();
        var booking = await BookAsync();
        var (payments, _) = Payments();
        var payment = await payments.StartAsync(_attendee, booking.Id, "simulated", "pay-click-0001", None);

        (await payments.VerifyMineAsync(_attendee, payment.Id, None)).Should().Match<PaymentView>(p =>
            p.Status == PaymentStatus.Pending && p.BookingStatus == BookingStatus.PendingPayment && p.Redirect != null);
        (await RefusedAsync(() => payments.VerifyMineAsync(_organizer, payment.Id, None))).Code.Should().Be(ErrorCodes.NotFound);
    }

    [Fact]
    public async Task Money_after_the_hold_ended_takes_the_places_again_when_they_are_still_free()
    {
        await SetUpAsync();
        var booking = await BookAsync();
        var (payments, gateway) = Payments();
        var payment = await payments.StartAsync(_attendee, booking.Id, "simulated", "pay-click-0001", None);
        await gateway.CompleteAsync(payment.Reference, SimulatedChoice.Pay, null, None);

        // The expiry job runs before the payer returns.
        _host.Clock.Now = booking.ExpiresAtUtc!.Value;
        var expiry = new ReservationExpiryService(Db,
            new InventoryReservationService(Db, Store, _host.Clock, NullLogger<InventoryReservationService>.Instance),
            Store, _host.Clock, NullLogger<ReservationExpiryService>.Instance);
        (await expiry.ExpireDueAsync(10, None)).Should().Be(1);
        (await TicketAsync()).Should().Be(new InventoryCounts(20, 0, 0));

        var verified = await payments.VerifyMineAsync(_attendee, payment.Id, None);

        verified.Should().Match<PaymentView>(p => p.Status == PaymentStatus.Succeeded && p.BookingStatus == BookingStatus.Confirmed);
        (await TicketAsync()).Should().Be(new InventoryCounts(20, 0, 2), "the places were taken again and confirmed");
    }

    [Fact]
    public async Task Only_methods_that_are_on_are_listed()
    {
        await SetUpAsync();
        (await Payments("simulated").Service.MethodsAsync(None)).Should().Equal(new PaymentMethodView("simulated", "Simulated payment (test money)", true));
    }
}
