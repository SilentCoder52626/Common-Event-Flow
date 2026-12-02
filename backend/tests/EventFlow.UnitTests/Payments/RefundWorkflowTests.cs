using EventFlow.Application.Bookings;
using EventFlow.Application.Catalog;
using EventFlow.Application.Common;
using EventFlow.Application.Inventory;
using EventFlow.Application.Organizers;
using EventFlow.Application.Payments;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common;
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
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace EventFlow.UnitTests.Payments;

/// <summary>Refunds asked for by attendees (by cancelling), organizers and administrators (Phase 6.7).</summary>
public sealed class RefundWorkflowTests : IAsyncDisposable
{
    private static readonly Guid Technology = Guid.Parse("0b6c1f0a-1d1e-4c51-9a01-000000000001");
    private static readonly CancellationToken None = CancellationToken.None;

    private readonly IdentityTestHost _host = new();
    private SimulatedPaymentProvider _gateway = null!;
    private Refunds _provider = null!;
    private Guid _organizer;
    private Guid _attendee;
    private Guid _stranger;
    private Guid _eventId;
    private Guid _ticketId;
    private int _keys;

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private AppDbContext Db => _host.Get<AppDbContext>();

    private enum RefundAnswer
    {
        Succeed,
        Pending,
        Fail,
        Unreachable,
    }

    /// <summary>The simulated provider, whose refund answer can be chosen.</summary>
    private sealed class Refunds(SimulatedPaymentProvider inner) : IPaymentProvider
    {
        public RefundAnswer Answer { get; set; }

        public string Code => inner.Code;

        public PaymentProviderCapabilities Capabilities => inner.Capabilities;

        public Task<PaymentInitiation> InitiateAsync(InitiatePaymentRequest request, CancellationToken cancellationToken) => inner.InitiateAsync(request, cancellationToken);

        public Task<PaymentOutcome> VerifyAsync(VerifyPaymentRequest request, CancellationToken cancellationToken) => inner.VerifyAsync(request, cancellationToken);

        public Task<CallbackParseResult> ParseCallbackAsync(ProviderCallback callback, CancellationToken cancellationToken) => inner.ParseCallbackAsync(callback, cancellationToken);

        public Task<RefundOutcome> RefundAsync(RefundPaymentRequest request, CancellationToken cancellationToken) => Respond("SIMR-1");

        public Task<RefundOutcome> QueryRefundAsync(RefundLookup request, CancellationToken cancellationToken) => Respond(request.ProviderRefundReference);

        private Task<RefundOutcome> Respond(string? reference) => Answer switch
        {
            RefundAnswer.Succeed => Task.FromResult(new RefundOutcome(ProviderRefundStatus.Succeeded, reference, null)),
            RefundAnswer.Pending => Task.FromResult(new RefundOutcome(ProviderRefundStatus.Pending, reference, null)),
            RefundAnswer.Fail => Task.FromResult(new RefundOutcome(ProviderRefundStatus.Failed, reference, "Card account closed.")),
            _ => throw new HttpRequestException("Provider unreachable."),
        };
    }

    private sealed record Services(
        BookingService Bookings, PaymentService Payments, BookingCancellationService Cancellations, RefundManagementService Management, RefundService Refunds);

    private Services Build()
    {
        var store = new FakeInventoryCounterStore(Db);
        var inventory = new InventoryReservationService(Db, store, _host.Clock, NullLogger<InventoryReservationService>.Instance);
        var registry = new PaymentProviderRegistry([_provider], Options.Create(new PaymentOptions { EnabledProviders = ["simulated"] }), new TestHostEnvironment());
        var refunds = new RefundService(Db, registry, _host.Clock, TestNotifications.For(_host), NullLogger<RefundService>.Instance);
        var processor = new PaymentProcessor(Db, inventory, store, refunds, _host.Clock, TestTickets.Issuer(Db), TestNotifications.For(_host), NullLogger<PaymentProcessor>.Instance);
        var bookings = new BookingService(Db, _host.Get<IBookingPricingService>(), inventory, store, _host.Clock,
            TestPlatformSettings.Defaults, TestTickets.Issuer(Db), TestNotifications.For(_host), NullLogger<BookingService>.Instance);
        var guard = _host.Get<IEventAccessGuard>();
        var audit = _host.Get<IAuditTrail>();
        return new Services(
            bookings,
            new PaymentService(Db, registry, processor, TestPlatformSettings.Defaults, _host.Clock,
                Options.Create(new AppUrlOptions { WebBaseUrl = "https://events.example.test" }), NullLogger<PaymentService>.Instance),
            new BookingCancellationService(Db, bookings, inventory, store, refunds, guard, audit, _host.Clock, TestTickets.Issuer(Db), TestNotifications.For(_host), NullLogger<BookingCancellationService>.Instance),
            new RefundManagementService(Db, refunds, guard, audit, _host.Clock, NullLogger<RefundManagementService>.Instance),
            refunds);
    }

    /// <summary>A published event on 20 March 2027 with one ticket at <paramref name="price"/> and the given policy.</summary>
    private async Task SetUpAsync(PolicyDetails? policy = null, decimal price = 500m)
    {
        _gateway = new SimulatedPaymentProvider(_host.Get<IDistributedCache>(),
            Options.Create(new AppUrlOptions { WebBaseUrl = "https://events.example.test" }), Options.Create(new PaymentOptions()));
        _provider = new Refunds(_gateway);
        await _host.SeedAsync();
        _organizer = (await _host.RegisterAsync("organizer@example.com")).Id;
        await _host.Get<IOrganizerProfileService>().CreateAsync(_organizer, new OrganizerProfileDetails("KTM Tech Circle", null, null, null, null, null, null), None);
        _attendee = (await _host.RegisterAsync("asha@example.com")).Id;
        _stranger = (await _host.RegisterAsync("bikash@example.com")).Id;
        var e = await _host.Get<IOrganizerEventService>().CreateDraftAsync(_organizer,
            EventDraftTests.Valid(categoryId: Technology) with { Venue = EventLocationTests.Venue() }, None);
        _ticketId = (await _host.Get<ITicketTypeService>().CreateAsync(_organizer, e.Id, TicketTypeTests.Details("General", price: price, quantity: 20), None)).Id;
        if (policy is not null)
        {
            await _host.Get<IEventPolicyService>().UpdateAsync(_organizer, e.Id, 1, policy, None);
        }
        await _host.Get<IOrganizerEventService>().PublishAsync(_organizer, e.Id, None);
        _eventId = e.Id;
    }

    private static PolicyDetails RefundOf(int percent, bool organizerMayCancel = true) =>
        new(AttendeeCancellationAllowed: true, CancellationDeadlineHours: 24, RefundPercent: percent,
            OrganizerMayCancelBookings: organizerMayCancel, ReleaseInventoryOnCancellation: true, Terms: null);

    private async Task<BookingView> BookAsync(Services s, int places = 2) =>
        (await s.Bookings.CreateAsync(_attendee, new CreateBookingCommand(
            _eventId, $"checkout-refund-{++_keys:0000}", [new SelectedLine(_ticketId, null, places)], null), None)).Booking;

    /// <summary>A booking paid in full (or with <paramref name="paidAmount"/>) and verified.</summary>
    private async Task<(BookingView Booking, PaymentView Payment)> PaidAsync(Services s, int places = 2, decimal? paidAmount = null)
    {
        var booking = await BookAsync(s, places);
        var payment = await s.Payments.StartAsync(_attendee, booking.Id, "simulated", $"pay-refund-{_keys:0000}", None);
        await _gateway.CompleteAsync(payment.Reference, SimulatedChoice.Pay, paidAmount, None);
        return (booking, await s.Payments.VerifyMineAsync(_attendee, payment.Id, None));
    }

    private async Task<Payment> PaymentAsync(Guid id) => await Db.Payments.AsNoTracking().SingleAsync(p => p.Id == id);

    private async Task<List<Refund>> RefundsAsync() => await Db.Refunds.AsNoTracking().OrderBy(r => r.RequestedAtUtc).ToListAsync();

    private async Task<BookingStatus> BookingStatusAsync(Guid id) => (await Db.Bookings.AsNoTracking().SingleAsync(b => b.Id == id)).Status;

    private async Task<InventoryCounts> TicketAsync() => (await Db.TicketTypes.AsNoTracking().SingleAsync(t => t.Id == _ticketId)).Counts;

    private RefundRequester Organizer => new(_organizer, AsAdministrator: false);

    private static RefundRequester Admin => new(Guid.Parse("a0000000-0000-0000-0000-00000000000a"), AsAdministrator: true);

    private static async Task<DomainException> RefusedAsync(Func<Task> act) => (await act.Should().ThrowAsync<DomainException>()).Which;

    // ---- Attendee cancellation ------------------------------------------------------------------

    [Fact]
    public async Task Cancelling_a_paid_booking_refunds_the_policy_share_rounded_down()
    {
        await SetUpAsync(RefundOf(50), price: 333.33m);
        var s = Build();
        var (booking, payment) = await PaidAsync(s, places: 3); // NPR 999.99

        var detail = await s.Cancellations.CancelMineAsync(_attendee, booking.Id, "Can't make it.", None);

        detail.Booking.Status.Should().Be(BookingStatus.Cancelled);
        detail.Payment.Should().Match<BookingPaymentView>(p =>
            p.Id == payment.Id && p.Status == PaymentStatus.PartiallyRefunded && p.RefundedAmount == 499.99m && p.Amount == 999.99m);
        detail.Refunds.Should().ContainSingle().Which.Should().Match<BookingRefundView>(r => r.Amount == 499.99m && r.Status == RefundStatus.Succeeded);
        (await RefundsAsync()).Should().ContainSingle().Which.Should().Match<Refund>(r =>
            r.Amount == 499.99m && r.Status == RefundStatus.Succeeded && r.RequestedBy == BookingActor.Attendee && r.ProviderRefundReference == "SIMR-1");
        (await PaymentAsync(payment.Id)).Should().Match<Payment>(p => p.Status == PaymentStatus.PartiallyRefunded && p.RefundedAmount == 499.99m);
        (await TicketAsync()).Should().Be(new InventoryCounts(20, 0, 0), "the places went back on sale");
    }

    [Fact]
    public async Task A_full_refund_policy_gives_everything_back()
    {
        await SetUpAsync(RefundOf(100));
        var s = Build();
        var (booking, payment) = await PaidAsync(s);

        await s.Cancellations.CancelMineAsync(_attendee, booking.Id, null, None);

        (await PaymentAsync(payment.Id)).Should().Match<Payment>(p => p.Status == PaymentStatus.Refunded && p.RefundedAmount == 1000m);
    }

    [Fact]
    public async Task The_default_no_refund_policy_cancels_without_a_refund()
    {
        await SetUpAsync();
        var s = Build();
        var (booking, payment) = await PaidAsync(s);

        await s.Cancellations.CancelMineAsync(_attendee, booking.Id, null, None);

        (await BookingStatusAsync(booking.Id)).Should().Be(BookingStatus.Cancelled);
        (await RefundsAsync()).Should().BeEmpty();
        (await PaymentAsync(payment.Id)).Status.Should().Be(PaymentStatus.Succeeded);
    }

    [Fact]
    public async Task Cancelling_before_paying_has_nothing_to_refund()
    {
        await SetUpAsync(RefundOf(100));
        var s = Build();
        var booking = await BookAsync(s);

        await s.Cancellations.CancelMineAsync(_attendee, booking.Id, null, None);

        (await RefundsAsync()).Should().BeEmpty();
        (await TicketAsync()).Should().Be(new InventoryCounts(20, 0, 0));
    }

    [Fact]
    public async Task What_the_organizer_already_refunded_counts_towards_the_policy_share()
    {
        await SetUpAsync(RefundOf(50));
        var s = Build();
        var (booking, payment) = await PaidAsync(s);
        await s.Management.RequestAsync(Organizer, payment.Id, 300m, "Goodwill: late start.", None);

        await s.Cancellations.CancelMineAsync(_attendee, booking.Id, null, None);

        (await RefundsAsync()).Select(r => r.Amount).Should().Equal(300m, 200m);
        (await PaymentAsync(payment.Id)).RefundedAmount.Should().Be(500m, "half of what was paid, in total");
    }

    [Fact]
    public async Task When_the_provider_is_unreachable_the_cancellation_stands_and_the_refund_is_retried()
    {
        await SetUpAsync(RefundOf(100));
        var s = Build();
        var (booking, payment) = await PaidAsync(s);
        _provider.Answer = RefundAnswer.Unreachable;

        await s.Cancellations.CancelMineAsync(_attendee, booking.Id, null, None);

        (await BookingStatusAsync(booking.Id)).Should().Be(BookingStatus.Cancelled);
        (await RefundsAsync()).Should().ContainSingle().Which.Status.Should().Be(RefundStatus.Pending);
        (await PaymentAsync(payment.Id)).Status.Should().Be(PaymentStatus.RefundPending);

        _provider.Answer = RefundAnswer.Succeed;
        _host.Clock.Now += RefundService.RetryAfter;
        (await s.Refunds.ProgressInFlightAsync(10, None)).Should().Be(1);
        (await PaymentAsync(payment.Id)).Status.Should().Be(PaymentStatus.Refunded);
    }

    [Fact]
    public async Task A_cancellation_is_refused_while_another_refund_is_in_progress_and_changes_nothing()
    {
        await SetUpAsync(RefundOf(100));
        var s = Build();
        var (booking, payment) = await PaidAsync(s);
        _provider.Answer = RefundAnswer.Pending;
        await s.Management.RequestAsync(Organizer, payment.Id, 100m, "Parking was closed.", None);

        var refused = await RefusedAsync(() => s.Cancellations.CancelMineAsync(_attendee, booking.Id, null, None));

        refused.Code.Should().Be(ErrorCodes.RefundNotAllowed);
        (await BookingStatusAsync(booking.Id)).Should().Be(BookingStatus.Confirmed);
        (await TicketAsync()).Should().Be(new InventoryCounts(20, 0, 2));
        (await RefundsAsync()).Should().ContainSingle();
    }

    // ---- Organizer cancellation -----------------------------------------------------------------

    [Fact]
    public async Task The_organizer_cancels_a_booking_with_a_full_refund_and_it_is_audited()
    {
        await SetUpAsync(); // no refunds for attendees, but an organizer's cancellation refunds in full
        var s = Build();
        var (booking, payment) = await PaidAsync(s);

        var result = await s.Cancellations.CancelForOrganizerAsync(_organizer, _eventId, booking.Id, "Venue capacity reduced by the city.", None);

        result.Booking.Status.Should().Be(BookingStatus.Cancelled);
        result.Refund.Should().Match<RefundView>(r =>
            r.Amount == 1000m && r.Status == RefundStatus.Succeeded && r.RequestedBy == BookingActor.Organizer);
        (await PaymentAsync(payment.Id)).Status.Should().Be(PaymentStatus.Refunded);
        var history = await Db.BookingStatusHistory.AsNoTracking().Where(h => h.BookingId == booking.Id).OrderBy(h => h.CreatedAtUtc).ToListAsync();
        history.Last().Should().Match<BookingStatusChange>(h =>
            h.Actor == BookingActor.Organizer && h.ChangedByUserId == _organizer && h.Reason == "Venue capacity reduced by the city.");
        (await Db.AuditLog.AsNoTracking().Where(a => a.EntityId == booking.Id).Select(a => a.Action).ToListAsync())
            .Should().Equal(AuditActions.BookingCancelledByOrganizer);
    }

    [Fact]
    public async Task Only_the_events_organizer_can_cancel_and_only_its_own_bookings()
    {
        await SetUpAsync();
        var s = Build();
        var (booking, _) = await PaidAsync(s);

        (await RefusedAsync(() => s.Cancellations.CancelForOrganizerAsync(_stranger, _eventId, booking.Id, "Because.", None)))
            .Code.Should().Be(ErrorCodes.ForbiddenEventAccess);
        (await RefusedAsync(() => s.Cancellations.CancelForOrganizerAsync(_organizer, _eventId, Guid.NewGuid(), "Because.", None)))
            .Code.Should().Be(ErrorCodes.NotFound);
        (await BookingStatusAsync(booking.Id)).Should().Be(BookingStatus.Confirmed);
    }

    [Fact]
    public async Task The_organizer_must_give_a_reason_and_follow_the_policy()
    {
        await SetUpAsync(RefundOf(0, organizerMayCancel: false));
        var s = Build();
        var (booking, _) = await PaidAsync(s);
        var unpaid = await BookAsync(s);

        (await RefusedAsync(() => s.Cancellations.CancelForOrganizerAsync(_organizer, _eventId, booking.Id, "  ", None)))
            .Code.Should().Be(ErrorCodes.ValidationFailed);
        (await RefusedAsync(() => s.Cancellations.CancelForOrganizerAsync(_organizer, _eventId, booking.Id, "Overbooked.", None)))
            .Code.Should().Be(ErrorCodes.BookingNotCancellable);
        (await RefundsAsync()).Should().BeEmpty();

        // An unpaid hold is not covered by the policy: it can always be released.
        (await s.Cancellations.CancelForOrganizerAsync(_organizer, _eventId, unpaid.Id, "Overbooked.", None)).Refund.Should().BeNull();
    }

    // ---- Refunds by organizers and administrators -----------------------------------------------

    [Fact]
    public async Task Partial_refunds_add_up_to_at_most_what_was_paid()
    {
        await SetUpAsync();
        var s = Build();
        var (booking, payment) = await PaidAsync(s);

        (await s.Management.RequestAsync(Organizer, payment.Id, 300m, "Goodwill.", None)).Status.Should().Be(RefundStatus.Succeeded);
        (await s.Management.RequestAsync(Organizer, payment.Id, 200m, "More goodwill.", None)).Amount.Should().Be(200m);
        (await PaymentAsync(payment.Id)).Should().Match<Payment>(p => p.Status == PaymentStatus.PartiallyRefunded && p.RefundedAmount == 500m);

        foreach (var tooMuch in new[] { 500.01m, 0m, -5m, 10.005m })
        {
            (await RefusedAsync(() => s.Management.RequestAsync(Organizer, payment.Id, tooMuch, "Too much.", None)))
                .Code.Should().Be(ErrorCodes.RefundNotAllowed);
        }

        var rest = await s.Management.RequestAsync(Organizer, payment.Id, null, "The rest.", None);
        rest.Amount.Should().Be(500m);
        (await PaymentAsync(payment.Id)).Status.Should().Be(PaymentStatus.Refunded);
        (await RefusedAsync(() => s.Management.RequestAsync(Organizer, payment.Id, null, "Again.", None))).Code.Should().Be(ErrorCodes.RefundNotAllowed);
        (await BookingStatusAsync(booking.Id)).Should().Be(BookingStatus.Confirmed, "a refund alone does not cancel the booking");
        (await Db.AuditLog.AsNoTracking().CountAsync(a => a.EntityId == payment.Id && a.Action == AuditActions.RefundRequested)).Should().Be(3);
    }

    [Fact]
    public async Task One_refund_at_a_time_and_a_failed_one_can_be_asked_again()
    {
        await SetUpAsync();
        var s = Build();
        var (_, payment) = await PaidAsync(s);

        _provider.Answer = RefundAnswer.Pending;
        (await s.Management.RequestAsync(Organizer, payment.Id, 400m, "Partial.", None)).Status.Should().Be(RefundStatus.Processing);
        (await RefusedAsync(() => s.Management.RequestAsync(Organizer, payment.Id, 100m, "Another.", None))).Code.Should().Be(ErrorCodes.RefundNotAllowed);

        _provider.Answer = RefundAnswer.Fail;
        _host.Clock.Now += RefundService.RetryAfter;
        await s.Refunds.ProgressInFlightAsync(10, None);
        (await RefundsAsync()).Single().Should().Match<Refund>(r => r.Status == RefundStatus.Failed && r.FailureMessage == "Card account closed.");
        (await PaymentAsync(payment.Id)).Should().Match<Payment>(p => p.Status == PaymentStatus.Succeeded && p.RefundedAmount == 0m);

        _provider.Answer = RefundAnswer.Succeed;
        (await s.Management.RequestAsync(Organizer, payment.Id, 400m, "Trying again.", None)).Status.Should().Be(RefundStatus.Succeeded);
    }

    [Fact]
    public async Task Only_the_organizer_or_an_administrator_can_refund_and_a_reason_is_required()
    {
        await SetUpAsync();
        var s = Build();
        var (_, payment) = await PaidAsync(s);

        (await RefusedAsync(() => s.Management.RequestAsync(new RefundRequester(_stranger, false), payment.Id, null, "Mine now.", None)))
            .Code.Should().Be(ErrorCodes.ForbiddenEventAccess);
        (await RefusedAsync(() => s.Management.RequestAsync(new RefundRequester(_attendee, false), payment.Id, null, "Want it back.", None)))
            .Code.Should().Be(ErrorCodes.ForbiddenEventAccess, "attendees get refunds by cancelling, under the policy");
        (await RefusedAsync(() => s.Management.RequestAsync(Organizer, payment.Id, null, " ", None))).Code.Should().Be(ErrorCodes.ValidationFailed);
        (await RefusedAsync(() => s.Management.RequestAsync(Organizer, Guid.NewGuid(), null, "Hm.", None))).Code.Should().Be(ErrorCodes.NotFound);

        (await s.Management.RequestAsync(Admin, payment.Id, 100m, "Support ticket 1234.", None)).RequestedBy.Should().Be(BookingActor.Administrator);
    }

    [Fact]
    public async Task Payments_awaiting_reconciliation_are_refunded_by_administrators_only()
    {
        await SetUpAsync();
        var s = Build();
        var (booking, payment) = await PaidAsync(s, paidAmount: 10m); // paid the wrong amount
        payment.Status.Should().Be(PaymentStatus.ReconciliationRequired);
        (await BookingStatusAsync(booking.Id)).Should().Be(BookingStatus.PaymentReview);

        (await RefusedAsync(() => s.Management.RequestAsync(Organizer, payment.Id, null, "Give it back.", None)))
            .Code.Should().Be(ErrorCodes.RefundNotAllowed);

        (await s.Management.RequestAsync(Admin, payment.Id, null, "Wrong amount paid; returned.", None)).Amount.Should().Be(1000m);
    }

    // ---- Reading ----------------------------------------------------------------------------------

    [Fact]
    public async Task The_payer_and_the_organizer_see_a_payments_refunds_newest_first()
    {
        await SetUpAsync();
        var s = Build();
        var (_, payment) = await PaidAsync(s);
        await s.Management.RequestAsync(Organizer, payment.Id, 100m, "First.", None);
        _host.Clock.Now += TimeSpan.FromMinutes(1);
        await s.Management.RequestAsync(Organizer, payment.Id, 50m, "Second.", None);

        (await s.Management.ListAsync(new RefundRequester(_attendee, false), payment.Id, None)).Select(r => r.Reason).Should().Equal("Second.", "First.");
        (await s.Management.ListAsync(Organizer, payment.Id, None)).Should().HaveCount(2);
        (await s.Management.ListAsync(Admin, payment.Id, None)).Should().HaveCount(2);
        (await RefusedAsync(() => s.Management.ListAsync(new RefundRequester(_stranger, false), payment.Id, None)))
            .Code.Should().Be(ErrorCodes.ForbiddenEventAccess);
    }

    [Fact]
    public async Task The_organizer_lists_the_events_payments_with_what_is_still_refundable()
    {
        await SetUpAsync();
        var s = Build();
        var (first, paid) = await PaidAsync(s);
        await s.Management.RequestAsync(Organizer, paid.Id, 250m, "Goodwill.", None);
        _host.Clock.Now += TimeSpan.FromMinutes(1);
        var waiting = await BookAsync(s, places: 1);
        await s.Payments.StartAsync(_attendee, waiting.Id, "simulated", "pay-waiting", None);

        var page = await s.Management.ListEventPaymentsAsync(_organizer, _eventId, new PageRequest(1, 20), None);

        page.TotalCount.Should().Be(2);
        page.Items.Select(p => (p.BookingNumber, p.Status, p.Amount, p.RefundedAmount, p.Refundable, p.BookerName)).Should().Equal(
            (waiting.BookingNumber, PaymentStatus.Pending, 500m, 0m, 0m, "Asha Rai"),
            (first.BookingNumber, PaymentStatus.PartiallyRefunded, 1000m, 250m, 750m, "Asha Rai"));
        (await RefusedAsync(() => s.Management.ListEventPaymentsAsync(_stranger, _eventId, new PageRequest(), None)))
            .Code.Should().Be(ErrorCodes.ForbiddenEventAccess);
    }

    [Theory]
    [InlineData(333.339, "NPR", 333.33)]
    [InlineData(499.995, "NPR", 499.99)]
    [InlineData(100, "NPR", 100)]
    [InlineData(1499.9, "JPY", 1499)]
    [InlineData(1.2349, "KWD", 1.234)]
    public void Refund_shares_are_rounded_down_to_the_currencys_smallest_unit(decimal amount, string currency, decimal expected) =>
        Currencies.RoundDown(amount, currency).Should().Be(expected);
}
