using System.Security.Cryptography;
using System.Text;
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

/// <summary>Provider callbacks and the open-payment re-check (Phase 6.3).</summary>
public sealed class PaymentCallbackTests : IAsyncDisposable
{
    private const string Secret = "test-webhook-secret";
    private static readonly Guid Technology = Guid.Parse("0b6c1f0a-1d1e-4c51-9a01-000000000001");
    private static readonly CancellationToken None = CancellationToken.None;

    private readonly IdentityTestHost _host = new();
    private Guid _attendee;
    private Guid _eventId;
    private Guid _ticketId;
    private int _keys;

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private AppDbContext Db => _host.Get<AppDbContext>();

    /// <summary>The simulated provider, counting how often it is asked and able to fail on demand.</summary>
    private sealed class Counting(SimulatedPaymentProvider inner) : IPaymentProvider
    {
        public int Verifications { get; private set; }

        public bool VerifyFails { get; set; }

        public string Code => inner.Code;

        public PaymentProviderCapabilities Capabilities => inner.Capabilities;

        public Task<PaymentInitiation> InitiateAsync(InitiatePaymentRequest request, CancellationToken cancellationToken) => inner.InitiateAsync(request, cancellationToken);

        public Task<PaymentOutcome> VerifyAsync(VerifyPaymentRequest request, CancellationToken cancellationToken)
        {
            Verifications++;
            return VerifyFails ? throw new HttpRequestException("Gateway unreachable.") : inner.VerifyAsync(request, cancellationToken);
        }

        public Task<CallbackParseResult> ParseCallbackAsync(ProviderCallback callback, CancellationToken cancellationToken) => inner.ParseCallbackAsync(callback, cancellationToken);

        public Task<RefundOutcome> RefundAsync(RefundPaymentRequest request, CancellationToken cancellationToken) => inner.RefundAsync(request, cancellationToken);

        public Task<RefundOutcome> QueryRefundAsync(RefundLookup request, CancellationToken cancellationToken) => inner.QueryRefundAsync(request, cancellationToken);
    }

    private sealed class Env : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Development";

        public string ApplicationName { get; set; } = "EventFlow.Api";

        public string ContentRootPath { get; set; } = ".";

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private SimulatedPaymentProvider _gateway = null!;
    private Counting _provider = null!;

    private sealed record Services(PaymentService Payments, PaymentCallbackHandler Callbacks, PaymentReconciliation Reconciliation);

    private Services Build(params string[] enabled)
    {
        var store = new FakeInventoryCounterStore(Db);
        var inventory = new InventoryReservationService(Db, store, _host.Clock, NullLogger<InventoryReservationService>.Instance);
        var registry = new PaymentProviderRegistry([_provider],
            Options.Create(new PaymentOptions { EnabledProviders = enabled.Length == 0 ? ["simulated"] : [.. enabled] }), new Env());
        var refunds = new RefundService(Db, registry, _host.Clock, TestNotifications.For(_host), NullLogger<RefundService>.Instance);
        var processor = new PaymentProcessor(Db, inventory, store, refunds, _host.Clock, TestTickets.Issuer(Db), TestNotifications.For(_host), NullLogger<PaymentProcessor>.Instance);
        return new Services(
            new PaymentService(Db, registry, processor, TestPlatformSettings.Defaults, _host.Clock,
                Options.Create(new AppUrlOptions { WebBaseUrl = "https://events.example.test" }), NullLogger<PaymentService>.Instance),
            new PaymentCallbackHandler(Db, registry, processor, _host.Clock, Options.Create(new AppUrlOptions { WebBaseUrl = "https://events.example.test" }), NullLogger<PaymentCallbackHandler>.Instance),
            new PaymentReconciliation(Db, registry, processor, refunds, _host.Clock, NullLogger<PaymentReconciliation>.Instance));
    }

    private async Task SetUpAsync()
    {
        _gateway = new SimulatedPaymentProvider(_host.Get<IDistributedCache>(),
            Options.Create(new AppUrlOptions { WebBaseUrl = "https://events.example.test" }),
            Options.Create(new PaymentOptions { SimulatedWebhookSecret = Secret }));
        _provider = new Counting(_gateway);
        await _host.SeedAsync();
        var organizer = (await _host.RegisterAsync("organizer@example.com")).Id;
        await _host.Get<IOrganizerProfileService>().CreateAsync(organizer, new OrganizerProfileDetails("KTM Tech Circle", null, null, null, null, null, null), None);
        _attendee = (await _host.RegisterAsync("asha@example.com")).Id;
        var e = await _host.Get<IOrganizerEventService>().CreateDraftAsync(organizer,
            EventDraftTests.Valid(categoryId: Technology) with { Venue = EventLocationTests.Venue() }, None);
        _ticketId = (await _host.Get<ITicketTypeService>().CreateAsync(organizer, e.Id, TicketTypeTests.Details("General", price: 500m, quantity: 20), None)).Id;
        await _host.Get<IOrganizerEventService>().PublishAsync(organizer, e.Id, None);
        _eventId = e.Id;
    }

    /// <summary>An unpaid booking of 2 places (NPR 1,000) and a started simulated payment for it.</summary>
    private async Task<(BookingView Booking, PaymentView Payment)> StartedAsync(Services services)
    {
        var store = new FakeInventoryCounterStore(Db);
        var bookings = new BookingService(Db, _host.Get<IBookingPricingService>(),
            new InventoryReservationService(Db, store, _host.Clock, NullLogger<InventoryReservationService>.Instance), store, _host.Clock,
            TestPlatformSettings.Defaults, TestTickets.Issuer(Db), TestNotifications.For(_host), NullLogger<BookingService>.Instance);
        var booking = (await bookings.CreateAsync(_attendee, new CreateBookingCommand(
            _eventId, $"checkout-cb-{++_keys:0000}", [new SelectedLine(_ticketId, null, 2)], null), None)).Booking;
        var payment = await services.Payments.StartAsync(_attendee, booking.Id, "simulated", $"pay-cb-{_keys:0000}", None);
        return (booking, payment);
    }

    private async Task<ProviderCallback> PaidCallbackAsync(string reference, decimal? paidAmount = null)
    {
        await _gateway.CompleteAsync(reference, SimulatedChoice.Pay, paidAmount, None);
        return (await _gateway.CallbackForAsync(reference, None))!;
    }

    private static ProviderCallback Signed(string reference, string evt, string transaction, string secret = Secret, Dictionary<string, string>? extra = null)
    {
        var signature = Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{reference}|{evt}|{transaction}")));
        var form = new Dictionary<string, string> { ["reference"] = reference, ["event"] = evt, ["transaction"] = transaction, ["signature"] = signature };
        foreach (var (k, v) in extra ?? [])
        {
            form[k] = v;
        }
        return new ProviderCallback(new Dictionary<string, string>(), form, new Dictionary<string, string>(), null);
    }

    private async Task<BookingStatus> BookingStatusAsync(Guid id) => (await Db.Bookings.AsNoTracking().SingleAsync(b => b.Id == id)).Status;

    private async Task<PaymentStatus> PaymentStatusAsync(Guid id) => (await Db.Payments.AsNoTracking().SingleAsync(p => p.Id == id)).Status;

    private async Task<InventoryCounts> TicketAsync() => (await Db.TicketTypes.AsNoTracking().SingleAsync(t => t.Id == _ticketId)).Counts;

    private async Task<List<PaymentCallbackLog>> LogAsync() => await Db.PaymentCallbackLog.AsNoTracking().OrderBy(c => c.ReceivedAtUtc).ToListAsync();

    // ---- Callbacks -------------------------------------------------------------------------------

    [Fact]
    public async Task A_signed_callback_is_verified_with_the_provider_and_confirms_the_booking()
    {
        await SetUpAsync();
        var services = Build();
        var (booking, payment) = await StartedAsync(services);

        var result = await services.Callbacks.HandleAsync("simulated", await PaidCallbackAsync(payment.Reference), None);

        result.Status.Should().Be(CallbackProcessingStatus.Processed);
        _provider.Verifications.Should().Be(1);
        (await BookingStatusAsync(booking.Id)).Should().Be(BookingStatus.Confirmed);
        (await TicketAsync()).Should().Be(new InventoryCounts(20, 0, 2));
        (await LogAsync()).Should().ContainSingle().Which.Should().Match<PaymentCallbackLog>(l =>
            l.PaymentId == payment.Id && l.ProcessingStatus == CallbackProcessingStatus.Processed && l.ExternalEventId == $"{payment.Reference}:Paid");
    }

    [Fact]
    public async Task A_replayed_callback_has_no_effect_and_the_provider_is_not_asked_again()
    {
        await SetUpAsync();
        var services = Build();
        var (booking, payment) = await StartedAsync(services);
        var callback = await PaidCallbackAsync(payment.Reference);
        await services.Callbacks.HandleAsync("simulated", callback, None);

        var replay = await services.Callbacks.HandleAsync("simulated", callback, None);
        var reworded = await services.Callbacks.HandleAsync("simulated",
            Signed(payment.Reference, "Paid", callback.Form["transaction"], extra: new() { ["note"] = "retry" }), None);

        replay.Status.Should().Be(CallbackProcessingStatus.Duplicate);
        reworded.Status.Should().Be(CallbackProcessingStatus.Duplicate, "the same provider event, even if the payload differs");
        _provider.Verifications.Should().Be(1);
        (await LogAsync()).Select(l => l.ProcessingStatus).Should().Equal(
            CallbackProcessingStatus.Processed, CallbackProcessingStatus.Duplicate, CallbackProcessingStatus.Duplicate);
        (await TicketAsync()).Should().Be(new InventoryCounts(20, 0, 2), "confirmed once");

        // The payer returning afterwards changes nothing either.
        (await services.Payments.VerifyMineAsync(_attendee, payment.Id, None)).BookingStatus.Should().Be(BookingStatus.Confirmed);
        (await Db.InventoryLedger.CountAsync(l => l.BookingId == booking.Id && l.Movement == InventoryMovement.Confirm)).Should().Be(2);
    }

    [Fact]
    public async Task A_forged_or_tampered_callback_is_rejected_and_changes_nothing()
    {
        await SetUpAsync();
        var services = Build();
        var (booking, payment) = await StartedAsync(services);

        var forged = await services.Callbacks.HandleAsync("simulated", Signed(payment.Reference, "Paid", "SIM-X", secret: "guessed"), None);
        var unsigned = await services.Callbacks.HandleAsync("simulated",
            new ProviderCallback(new Dictionary<string, string>(), new Dictionary<string, string> { ["reference"] = payment.Reference, ["event"] = "Paid" },
                new Dictionary<string, string>(), null), None);
        var garbled = await services.Callbacks.HandleAsync("simulated",
            Signed(payment.Reference, "Paid", "SIM-X") with { Form = new Dictionary<string, string> { ["reference"] = payment.Reference, ["event"] = "Paid", ["signature"] = "zz" } }, None);

        new[] { forged, unsigned, garbled }.Should().OnlyContain(r => r.Status == CallbackProcessingStatus.Rejected);
        _provider.Verifications.Should().Be(0);
        (await PaymentStatusAsync(payment.Id)).Should().Be(PaymentStatus.Pending);
        (await BookingStatusAsync(booking.Id)).Should().Be(BookingStatus.PendingPayment);
        (await LogAsync()).Should().OnlyContain(l => l.ProcessingStatus == CallbackProcessingStatus.Rejected && l.FailureReason != null);
    }

    [Fact]
    public async Task An_authentic_callback_saying_paid_is_still_not_believed_without_the_provider()
    {
        await SetUpAsync();
        var services = Build();
        var (booking, payment) = await StartedAsync(services);

        // Correctly signed, but the gateway itself has no payment: verification says still pending.
        var result = await services.Callbacks.HandleAsync("simulated", Signed(payment.Reference, "Paid", "SIM-FAKE"), None);

        result.Status.Should().Be(CallbackProcessingStatus.Duplicate);
        result.Message.Should().Be("No change.");
        (await PaymentStatusAsync(payment.Id)).Should().Be(PaymentStatus.Pending);
        (await BookingStatusAsync(booking.Id)).Should().Be(BookingStatus.PendingPayment);
    }

    [Fact]
    public async Task A_callback_about_an_unknown_payment_is_rejected()
    {
        await SetUpAsync();
        var services = Build();

        (await services.Callbacks.HandleAsync("simulated", Signed("EFP-NOSUCHPAYMNT", "Paid", "SIM-1"), None)).Should().Be(
            new CallbackHandling(CallbackProcessingStatus.Rejected, "Unknown payment."));
    }

    [Fact]
    public async Task A_callback_for_the_wrong_amount_puts_the_booking_under_review()
    {
        await SetUpAsync();
        var services = Build();
        var (booking, payment) = await StartedAsync(services);

        await services.Callbacks.HandleAsync("simulated", await PaidCallbackAsync(payment.Reference, paidAmount: 999m), None);

        (await PaymentStatusAsync(payment.Id)).Should().Be(PaymentStatus.ReconciliationRequired);
        (await BookingStatusAsync(booking.Id)).Should().Be(BookingStatus.PaymentReview);
        (await TicketAsync()).Should().Be(new InventoryCounts(20, 2, 0));
    }

    [Fact]
    public async Task Callbacks_for_a_switched_off_provider_are_refused()
    {
        await SetUpAsync();
        var services = Build("otherpay");

        var act = () => services.Callbacks.HandleAsync("simulated", Signed("EFP-X", "Paid", "SIM-1"), None);

        (await act.Should().ThrowAsync<DomainException>()).Which.Code.Should().Be(ErrorCodes.PaymentProviderUnavailable);
    }

    [Fact]
    public async Task A_failure_while_handling_is_logged_so_the_providers_retry_is_processed()
    {
        await SetUpAsync();
        var services = Build();
        var (booking, payment) = await StartedAsync(services);
        var callback = await PaidCallbackAsync(payment.Reference);
        _provider.VerifyFails = true;

        var act = () => services.Callbacks.HandleAsync("simulated", callback, None);

        await act.Should().ThrowAsync<HttpRequestException>();
        (await LogAsync()).Should().ContainSingle().Which.ProcessingStatus.Should().Be(CallbackProcessingStatus.Failed);

        _provider.VerifyFails = false;
        (await services.Callbacks.HandleAsync("simulated", callback, None)).Status.Should().Be(CallbackProcessingStatus.Processed, "a failed attempt is not a replay");
        (await BookingStatusAsync(booking.Id)).Should().Be(BookingStatus.Confirmed);
    }

    // ---- Re-checking open payments ----------------------------------------------------------------

    [Fact]
    public async Task A_payment_nobody_reported_back_is_found_by_the_recheck()
    {
        await SetUpAsync();
        var services = Build();
        var (booking, payment) = await StartedAsync(services);
        await _gateway.CompleteAsync(payment.Reference, SimulatedChoice.Pay, null, None); // no callback, payer never returns

        (await services.Reconciliation.RecheckOpenPaymentsAsync(10, None)).Should().Be(0, "too new: the payer may still be on their way back");

        _host.Clock.Now += TimeSpan.FromMinutes(2);
        (await services.Reconciliation.RecheckOpenPaymentsAsync(10, None)).Should().Be(1);

        (await BookingStatusAsync(booking.Id)).Should().Be(BookingStatus.Confirmed);
        (await services.Reconciliation.RecheckOpenPaymentsAsync(10, None)).Should().Be(0, "settled payments are not checked again");
    }

    [Fact]
    public async Task Rechecks_take_turns_and_stop_after_a_day()
    {
        await SetUpAsync();
        var services = Build();
        var (_, first) = await StartedAsync(services);
        var (_, second) = await StartedAsync(services);
        _host.Clock.Now += TimeSpan.FromMinutes(5);

        await services.Reconciliation.RecheckOpenPaymentsAsync(1, None);
        await services.Reconciliation.RecheckOpenPaymentsAsync(1, None);

        var checkedAt = await Db.Payments.AsNoTracking().ToDictionaryAsync(p => p.Id, p => p.LastCheckedAtUtc);
        checkedAt[first.Id].Should().NotBeNull();
        checkedAt[second.Id].Should().NotBeNull("the second run moves on to the one not yet checked");

        _host.Clock.Now += TimeSpan.FromDays(2);
        (await services.Reconciliation.RecheckOpenPaymentsAsync(10, None)).Should().Be(0, "after a day a person reconciles it");
    }

    [Fact]
    public async Task Payments_with_a_provider_that_is_off_are_left_alone()
    {
        await SetUpAsync();
        await StartedAsync(Build());
        _host.Clock.Now += TimeSpan.FromMinutes(5);

        (await Build("otherpay").Reconciliation.RecheckOpenPaymentsAsync(10, None)).Should().Be(0);
        _provider.Verifications.Should().Be(0);
    }
}
