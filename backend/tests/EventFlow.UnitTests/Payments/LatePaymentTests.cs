using EventFlow.Application.Bookings;
using EventFlow.Application.Catalog;
using EventFlow.Application.Inventory;
using EventFlow.Application.Organizers;
using EventFlow.Application.Payments;
using EventFlow.Domain.Bookings;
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

/// <summary>The late-payment policy (FR-PAY-11) and the refunds it starts (Phase 6.4).</summary>
public sealed class LatePaymentTests : IAsyncDisposable
{
    private static readonly Guid Technology = Guid.Parse("0b6c1f0a-1d1e-4c51-9a01-000000000001");
    private static readonly CancellationToken None = CancellationToken.None;

    private readonly IdentityTestHost _host = new();
    private Guid _attendee;
    private Guid _other;
    private Guid _eventId;
    private Guid _ticketId;
    private int _keys;
    private SimulatedPaymentProvider _gateway = null!;
    private Refunding _provider = null!;

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private AppDbContext Db => _host.Get<AppDbContext>();

    /// <summary>The simulated provider with refunds that can be made to fail, stall or be unreachable.</summary>
    private sealed class Refunding(SimulatedPaymentProvider inner) : IPaymentProvider
    {
        public ProviderRefundStatus? RefundAnswer { get; set; }

        public ProviderRefundStatus? QueryAnswer { get; set; }

        public bool Unreachable { get; set; }

        public int Refunds { get; private set; }

        public string Code => inner.Code;

        public PaymentProviderCapabilities Capabilities => inner.Capabilities;

        public Task<PaymentInitiation> InitiateAsync(InitiatePaymentRequest request, CancellationToken cancellationToken) => inner.InitiateAsync(request, cancellationToken);

        public Task<PaymentOutcome> VerifyAsync(VerifyPaymentRequest request, CancellationToken cancellationToken) => inner.VerifyAsync(request, cancellationToken);

        public Task<CallbackParseResult> ParseCallbackAsync(ProviderCallback callback, CancellationToken cancellationToken) => inner.ParseCallbackAsync(callback, cancellationToken);

        public Task<RefundOutcome> RefundAsync(RefundPaymentRequest request, CancellationToken cancellationToken)
        {
            Refunds++;
            if (Unreachable)
            {
                throw new HttpRequestException("Provider down.");
            }
            return Task.FromResult(new RefundOutcome(RefundAnswer ?? ProviderRefundStatus.Succeeded, "REF-1", RefundAnswer == ProviderRefundStatus.Failed ? "Account closed." : null));
        }

        public Task<RefundOutcome> QueryRefundAsync(RefundLookup request, CancellationToken cancellationToken) =>
            Task.FromResult(new RefundOutcome(QueryAnswer ?? ProviderRefundStatus.Pending, request.ProviderRefundReference, null));
    }

    private sealed class Env : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Development";

        public string ApplicationName { get; set; } = "EventFlow.Api";

        public string ContentRootPath { get; set; } = ".";

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed record Services(PaymentService Payments, RefundService Refunds, FakeInventoryCounterStore Store);

    private Services Build()
    {
        var store = new FakeInventoryCounterStore(Db);
        var inventory = new InventoryReservationService(Db, store, _host.Clock, NullLogger<InventoryReservationService>.Instance);
        var registry = new PaymentProviderRegistry([_provider], Options.Create(new PaymentOptions { EnabledProviders = ["simulated"] }), new Env());
        var refunds = new RefundService(Db, registry, _host.Clock, TestNotifications.For(_host), NullLogger<RefundService>.Instance);
        var processor = new PaymentProcessor(Db, inventory, store, refunds, _host.Clock, TestTickets.Issuer(Db), TestNotifications.For(_host), NullLogger<PaymentProcessor>.Instance);
        return new Services(
            new PaymentService(Db, registry, processor, TestPlatformSettings.Defaults, _host.Clock,
                Options.Create(new AppUrlOptions { WebBaseUrl = "https://events.example.test" }), NullLogger<PaymentService>.Instance),
            refunds, store);
    }

    /// <summary>A published event (20 March 2027) with a NPR 500 ticket limited to <paramref name="places"/>.</summary>
    private async Task SetUpAsync(int places = 20)
    {
        _gateway = new SimulatedPaymentProvider(_host.Get<IDistributedCache>(),
            Options.Create(new AppUrlOptions { WebBaseUrl = "https://events.example.test" }), Options.Create(new PaymentOptions()));
        _provider = new Refunding(_gateway);
        await _host.SeedAsync();
        var organizer = (await _host.RegisterAsync("organizer@example.com")).Id;
        await _host.Get<IOrganizerProfileService>().CreateAsync(organizer, new OrganizerProfileDetails("KTM Tech Circle", null, null, null, null, null, null), None);
        _attendee = (await _host.RegisterAsync("asha@example.com")).Id;
        _other = (await _host.RegisterAsync("bikash@example.com")).Id;
        var e = await _host.Get<IOrganizerEventService>().CreateDraftAsync(organizer,
            EventDraftTests.Valid(categoryId: Technology) with { Venue = EventLocationTests.Venue() }, None);
        _ticketId = (await _host.Get<ITicketTypeService>().CreateAsync(organizer, e.Id, TicketTypeTests.Details("General", price: 500m, quantity: places, max: places), None)).Id;
        await _host.Get<IOrganizerEventService>().PublishAsync(organizer, e.Id, None);
        _eventId = e.Id;
    }

    private async Task<BookingView> BookAsync(Guid user, int quantity = 2)
    {
        var store = new FakeInventoryCounterStore(Db);
        var bookings = new BookingService(Db, _host.Get<IBookingPricingService>(),
            new InventoryReservationService(Db, store, _host.Clock, NullLogger<InventoryReservationService>.Instance), store, _host.Clock,
            TestPlatformSettings.Defaults, TestTickets.Issuer(Db), TestNotifications.For(_host), NullLogger<BookingService>.Instance);
        return (await bookings.CreateAsync(user, new CreateBookingCommand(
            _eventId, $"checkout-late-{++_keys:0000}", [new SelectedLine(_ticketId, null, quantity)], null), None)).Booking;
    }

    /// <summary>The attendee books 2 places and pays at the gateway, but the hold runs out before anyone verifies.</summary>
    private async Task<(BookingView Booking, PaymentView Payment)> PaidTooLateAsync(Services s)
    {
        var booking = await BookAsync(_attendee);
        var payment = await s.Payments.StartAsync(_attendee, booking.Id, "simulated", $"pay-late-{_keys:0000}", None);
        await _gateway.CompleteAsync(payment.Reference, SimulatedChoice.Pay, null, None);
        _host.Clock.Now = booking.ExpiresAtUtc!.Value;
        var expiry = new ReservationExpiryService(Db,
            new InventoryReservationService(Db, s.Store, _host.Clock, NullLogger<InventoryReservationService>.Instance),
            s.Store, _host.Clock, NullLogger<ReservationExpiryService>.Instance);
        (await expiry.ExpireDueAsync(10, None)).Should().Be(1);
        return (booking, payment);
    }

    private async Task<Booking> BookingAsync(Guid id) =>
        await Db.Bookings.AsNoTracking().Include(b => b.History).SingleAsync(b => b.Id == id);

    private async Task<Payment> PaymentAsync(Guid id) => await Db.Payments.AsNoTracking().SingleAsync(p => p.Id == id);

    private async Task<List<Refund>> RefundsAsync() => await Db.Refunds.AsNoTracking().ToListAsync();

    private async Task<InventoryCounts> TicketAsync() => (await Db.TicketTypes.AsNoTracking().SingleAsync(t => t.Id == _ticketId)).Counts;

    [Fact]
    public async Task When_the_places_were_sold_meanwhile_the_money_goes_back_and_the_booking_ends()
    {
        await SetUpAsync(places: 2);
        var s = Build();
        var (booking, payment) = await PaidTooLateAsync(s);
        await BookAsync(_other); // someone else takes both places in the meantime

        var verified = await s.Payments.VerifyMineAsync(_attendee, payment.Id, None);

        verified.Status.Should().Be(PaymentStatus.Refunded);
        var ended = await BookingAsync(booking.Id);
        ended.Status.Should().Be(BookingStatus.Cancelled);
        ended.History.Select(h => h.NewStatus).Should().Equal(
            BookingStatus.PendingPayment, BookingStatus.Expired, BookingStatus.PaymentReview, BookingStatus.Cancelled);
        ended.CancellationReason.Should().Contain("taken by someone else").And.Contain("refunded in full");
        (await RefundsAsync()).Should().ContainSingle().Which.Should().Match<Refund>(r =>
            r.Status == RefundStatus.Succeeded && r.Amount == 1000m && r.RequestedBy == BookingActor.System);
        (await TicketAsync()).Should().Be(new InventoryCounts(2, 2, 0), "the other booking keeps its places; nothing was oversold");
        (await Db.InventoryLedger.CountAsync(l => l.BookingId == booking.Id && l.Movement == InventoryMovement.Confirm)).Should().Be(0);
    }

    [Fact]
    public async Task When_the_event_has_started_the_money_goes_back()
    {
        await SetUpAsync();
        var s = Build();
        var (booking, payment) = await PaidTooLateAsync(s);
        _host.Clock.Now = new DateTimeOffset(2027, 3, 20, 13, 0, 0, TimeSpan.Zero); // during the event

        (await s.Payments.VerifyMineAsync(_attendee, payment.Id, None)).Status.Should().Be(PaymentStatus.Refunded);
        (await BookingAsync(booking.Id)).CancellationReason.Should().Contain("started, ended, was cancelled or is suspended");
        (await TicketAsync()).Should().Be(new InventoryCounts(20, 0, 0));
    }

    [Fact]
    public async Task Money_for_a_booking_already_cancelled_goes_back_and_the_booking_stays_cancelled()
    {
        await SetUpAsync();
        var s = Build();
        var booking = await BookAsync(_attendee);
        var payment = await s.Payments.StartAsync(_attendee, booking.Id, "simulated", "pay-late-0001", None);
        await _gateway.CompleteAsync(payment.Reference, SimulatedChoice.Pay, null, None);
        var tracked = await Db.Bookings.SingleAsync(b => b.Id == booking.Id);
        tracked.Cancel(_host.Clock.Now, BookingActor.Attendee, _attendee, "Changed my mind.");
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();

        (await s.Payments.VerifyMineAsync(_attendee, payment.Id, None)).Status.Should().Be(PaymentStatus.Refunded);

        var cancelled = await BookingAsync(booking.Id);
        cancelled.Status.Should().Be(BookingStatus.Cancelled);
        cancelled.CancellationReason.Should().Be("Changed my mind.", "the attendee's own cancellation stands");
    }

    [Fact]
    public async Task A_refund_that_cannot_reach_the_provider_is_sent_again_later()
    {
        await SetUpAsync(places: 2);
        var s = Build();
        var (booking, payment) = await PaidTooLateAsync(s);
        await BookAsync(_other);
        _provider.Unreachable = true;

        (await s.Payments.VerifyMineAsync(_attendee, payment.Id, None)).Status.Should().Be(PaymentStatus.RefundPending);
        (await BookingAsync(booking.Id)).Status.Should().Be(BookingStatus.PaymentReview);
        (await RefundsAsync()).Single().Status.Should().Be(RefundStatus.Pending);

        _provider.Unreachable = false;
        (await s.Refunds.ProgressInFlightAsync(10, None)).Should().Be(0, "too new: the request that created it may still be sending it");
        _host.Clock.Now += TimeSpan.FromMinutes(2);
        (await s.Refunds.ProgressInFlightAsync(10, None)).Should().Be(1);

        (await PaymentAsync(payment.Id)).Status.Should().Be(PaymentStatus.Refunded);
        (await BookingAsync(booking.Id)).Status.Should().Be(BookingStatus.Cancelled);
    }

    [Fact]
    public async Task A_refund_the_provider_is_still_processing_is_followed_up()
    {
        await SetUpAsync(places: 2);
        var s = Build();
        var (_, payment) = await PaidTooLateAsync(s);
        await BookAsync(_other);
        _provider.RefundAnswer = ProviderRefundStatus.Pending;

        await s.Payments.VerifyMineAsync(_attendee, payment.Id, None);
        (await RefundsAsync()).Single().Should().Match<Refund>(r => r.Status == RefundStatus.Processing && r.ProviderRefundReference == "REF-1");

        _host.Clock.Now += TimeSpan.FromMinutes(2);
        await s.Refunds.ProgressInFlightAsync(10, None);
        (await RefundsAsync()).Single().Status.Should().Be(RefundStatus.Processing, "the provider still says pending");

        _provider.QueryAnswer = ProviderRefundStatus.Succeeded;
        await s.Refunds.ProgressInFlightAsync(10, None);
        (await RefundsAsync()).Single().Status.Should().Be(RefundStatus.Succeeded);
        (await PaymentAsync(payment.Id)).Status.Should().Be(PaymentStatus.Refunded);
    }

    [Fact]
    public async Task A_refund_the_provider_declines_is_left_for_a_person()
    {
        await SetUpAsync(places: 2);
        var s = Build();
        var (booking, payment) = await PaidTooLateAsync(s);
        await BookAsync(_other);
        _provider.RefundAnswer = ProviderRefundStatus.Failed;

        await s.Payments.VerifyMineAsync(_attendee, payment.Id, None);

        (await RefundsAsync()).Single().Should().Match<Refund>(r => r.Status == RefundStatus.Failed && r.FailureMessage == "Account closed.");
        (await PaymentAsync(payment.Id)).Should().Match<Payment>(p => p.Status == PaymentStatus.Succeeded && p.RefundedAmount == 0m);
        (await BookingAsync(booking.Id)).Status.Should().Be(BookingStatus.PaymentReview);
    }

    [Fact]
    public async Task Repeated_news_of_the_late_payment_starts_no_second_refund()
    {
        await SetUpAsync(places: 2);
        var s = Build();
        var (_, payment) = await PaidTooLateAsync(s);
        await BookAsync(_other);
        await s.Payments.VerifyMineAsync(_attendee, payment.Id, None);

        var callback = (await _gateway.CallbackForAsync(payment.Reference, None))!;
        var callbacks = new PaymentCallbackHandler(Db,
            new PaymentProviderRegistry([_provider], Options.Create(new PaymentOptions { EnabledProviders = ["simulated"] }), new Env()),
            new PaymentProcessor(Db, new InventoryReservationService(Db, s.Store, _host.Clock, NullLogger<InventoryReservationService>.Instance),
                s.Store, s.Refunds, _host.Clock, TestTickets.Issuer(Db), TestNotifications.For(_host), NullLogger<PaymentProcessor>.Instance),
            _host.Clock, Options.Create(new AppUrlOptions { WebBaseUrl = "https://events.example.test" }), NullLogger<PaymentCallbackHandler>.Instance);
        (await callbacks.HandleAsync("simulated", callback, None)).Status.Should().Be(CallbackProcessingStatus.Duplicate);

        (await RefundsAsync()).Should().ContainSingle();
        _provider.Refunds.Should().Be(1);
    }
}
