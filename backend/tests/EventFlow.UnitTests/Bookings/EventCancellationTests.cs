using EventFlow.Application.Bookings;
using EventFlow.Application.Catalog;
using EventFlow.Application.Common;
using EventFlow.Application.Inventory;
using EventFlow.Application.Organizers;
using EventFlow.Application.Payments;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Inventory;
using EventFlow.Domain.Organizers;
using EventFlow.Domain.Payments;
using EventFlow.Domain.Ticketing;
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

namespace EventFlow.UnitTests.Bookings;

/// <summary>Cancelling an event: its bookings cancelled and refunded in the background (Phase 8.4, PRD §13.6).</summary>
public sealed class EventCancellationTests : IAsyncDisposable
{
    private static readonly Guid Technology = Guid.Parse("0b6c1f0a-1d1e-4c51-9a01-000000000001");
    private static readonly CancellationToken None = CancellationToken.None;

    private readonly IdentityTestHost _host = new();
    private SimulatedPaymentProvider _gateway = null!;
    private Guid _organizer;
    private Guid _attendee;
    private Guid _stranger;
    private Guid _eventId;
    private Guid _paidTicket;
    private Guid _freeTicket;
    private int _keys;

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private AppDbContext Db => _host.Get<AppDbContext>();

    private sealed record Services(BookingService Bookings, PaymentService Payments, BookingCancellationService Cancellations, EventCancellationProcessor Processor);

    private Services Build()
    {
        var store = new FakeInventoryCounterStore(Db);
        var inventory = new InventoryReservationService(Db, store, _host.Clock, NullLogger<InventoryReservationService>.Instance);
        var registry = new PaymentProviderRegistry([_gateway], Options.Create(new PaymentOptions { EnabledProviders = ["simulated"] }), new TestHostEnvironment());
        var refunds = new RefundService(Db, registry, _host.Clock, TestNotifications.For(_host), NullLogger<RefundService>.Instance);
        var processor = new PaymentProcessor(Db, inventory, store, refunds, _host.Clock, TestTickets.Issuer(Db), TestNotifications.For(_host), NullLogger<PaymentProcessor>.Instance);
        var bookings = new BookingService(Db, _host.Get<IBookingPricingService>(), inventory, store, _host.Clock,
            TestPlatformSettings.Defaults, TestTickets.Issuer(Db), TestNotifications.For(_host), NullLogger<BookingService>.Instance);
        var cancellations = new BookingCancellationService(Db, bookings, inventory, store, refunds, _host.Get<IEventAccessGuard>(), _host.Get<IAuditTrail>(),
            _host.Clock, TestTickets.Issuer(Db), TestNotifications.For(_host), NullLogger<BookingCancellationService>.Instance);
        return new Services(
            bookings,
            new PaymentService(Db, registry, processor, TestPlatformSettings.Defaults, _host.Clock, Options.Create(new AppUrlOptions { WebBaseUrl = TestNotifications.Web }), NullLogger<PaymentService>.Instance),
            cancellations,
            new EventCancellationProcessor(Db, cancellations, _host.Get<IEventAccessGuard>(), NullLogger<EventCancellationProcessor>.Instance));
    }

    /// <summary>A published event with a paid (NPR 500) and a free ticket type, and a no-refund policy for attendees.</summary>
    private async Task SetUpAsync()
    {
        _gateway = new SimulatedPaymentProvider(_host.Get<IDistributedCache>(),
            Options.Create(new AppUrlOptions { WebBaseUrl = TestNotifications.Web }), Options.Create(new PaymentOptions()));
        await _host.SeedAsync();
        _organizer = (await _host.RegisterAsync("organizer@example.com", name: "Kiran Shrestha")).Id;
        await _host.Get<IOrganizerProfileService>().CreateAsync(_organizer, new OrganizerProfileDetails("KTM Tech Circle", null, null, null, null, null, null), None);
        _attendee = (await _host.RegisterAsync("asha@example.com", name: "Asha Rai")).Id;
        _stranger = (await _host.RegisterAsync("bikash@example.com", name: "Bikash Thapa")).Id;
        var e = await _host.Get<IOrganizerEventService>().CreateDraftAsync(_organizer,
            EventDraftTests.Valid(title: "Kathmandu Design Sprint", categoryId: Technology) with { Venue = EventLocationTests.Venue() }, None);
        _paidTicket = (await _host.Get<ITicketTypeService>().CreateAsync(_organizer, e.Id, TicketTypeTests.Details("VIP", price: 500m, quantity: 20), None)).Id;
        _freeTicket = (await _host.Get<ITicketTypeService>().CreateAsync(_organizer, e.Id, TicketTypeTests.Details("General", price: 0m, quantity: 20), None)).Id;
        await _host.Get<IOrganizerEventService>().PublishAsync(_organizer, e.Id, None);
        _eventId = e.Id;
    }

    private async Task<BookingView> BookAsync(Services s, Guid ticket, int places = 2) =>
        (await s.Bookings.CreateAsync(_attendee, new CreateBookingCommand(_eventId, $"checkout-cxl-{++_keys:0000}", [new SelectedLine(ticket, null, places)], null), None)).Booking;

    private async Task<(BookingView Booking, PaymentView Payment)> PaidAsync(Services s, decimal? paidAmount = null)
    {
        var booking = await BookAsync(s, _paidTicket);
        var payment = await s.Payments.StartAsync(_attendee, booking.Id, "simulated", $"pay-cxl-{_keys:0000}", None);
        await _gateway.CompleteAsync(payment.Reference, SimulatedChoice.Pay, paidAmount, None);
        return (booking, await s.Payments.VerifyMineAsync(_attendee, payment.Id, None));
    }

    private async Task CancelEventAsync() =>
        await _host.Get<IOrganizerEventService>().CancelAsync(_organizer, _eventId, "The venue flooded overnight.", None);

    private async Task<Booking> BookingAsync(Guid id) => await Db.Bookings.AsNoTracking().SingleAsync(b => b.Id == id);

    private async Task<InventoryCounts> CountsAsync(Guid ticket) => (await Db.TicketTypes.AsNoTracking().SingleAsync(t => t.Id == ticket)).Counts;

    private static async Task<DomainException> RefusedAsync(Func<Task> act) => (await act.Should().ThrowAsync<DomainException>()).Which;

    [Fact]
    public async Task Every_active_booking_is_cancelled_paid_ones_refunded_in_full_and_tickets_voided()
    {
        await SetUpAsync();
        var s = Build();
        var (paid, payment) = await PaidAsync(s);
        var free = await BookAsync(s, _freeTicket);
        var unpaid = await BookAsync(s, _paidTicket, places: 1);
        var dropped = await BookAsync(s, _freeTicket, places: 1);
        await s.Cancellations.CancelMineAsync(_attendee, dropped.Id, "Changed my mind.", None);
        _host.Email.Clear();

        await CancelEventAsync();
        (await s.Processor.ProgressAsync(_organizer, _eventId, None)).Should().Match<EventCancellationProgress>(p =>
            p.EventCancelled && p.BookingsRemaining == 3 && p.BookingsCancelled == 0 && p.RefundsSucceeded == 0);

        (await s.Processor.ProcessAsync(10, None)).Should().Be(3);

        foreach (var id in new[] { paid.Id, free.Id, unpaid.Id })
        {
            (await BookingAsync(id)).Should().Match<Booking>(b =>
                b.Status == BookingStatus.Cancelled && b.CancelledBy == BookingActor.System
                && b.CancellationReason == "The event \"Kathmandu Design Sprint\" was cancelled by its organizer.");
        }
        (await BookingAsync(dropped.Id)).CancelledBy.Should().Be(BookingActor.Attendee, "already cancelled: left alone");
        (await Db.IssuedTickets.AsNoTracking().Where(t => t.EventId == _eventId).ToListAsync()).Should().OnlyContain(t => t.Status == IssuedTicketStatus.Void);
        (await Db.Payments.AsNoTracking().SingleAsync(p => p.Id == payment.Id)).Should().Match<Payment>(p =>
            p.Status == PaymentStatus.Refunded && p.RefundedAmount == 1000m, "in full, although the event's policy gives attendees no refund");
        (await Db.Refunds.AsNoTracking().SingleAsync()).Should().Match<Refund>(r =>
            r.RequestedBy == BookingActor.System && r.Reason == $"Booking {paid.BookingNumber} cancelled because its event was cancelled.");
        (await CountsAsync(_paidTicket)).Should().Be(new InventoryCounts(20, 0, 0));
        (await CountsAsync(_freeTicket)).Should().Be(new InventoryCounts(20, 0, 0));
        var history = await Db.BookingStatusHistory.AsNoTracking().Where(h => h.BookingId == paid.Id).OrderBy(h => h.CreatedAtUtc).ToListAsync();
        history.Last().Should().Match<BookingStatusChange>(h => h.Actor == BookingActor.System && h.ChangedByUserId == null);

        // One cancellation email per person (Phase 8.2) and the refund's own email; no per-booking receipts.
        _host.Email.Sent.Select(m => m.Subject).Should().BeEquivalentTo(["Cancelled: Kathmandu Design Sprint", "Refund completed: NPR 1,000.00"]);

        (await s.Processor.ProgressAsync(_organizer, _eventId, None)).Should().BeEquivalentTo(new EventCancellationProgress(
            true, 0, 3, 0, 1, 0, [new MoneyTotal("NPR", 1000m)], 0));
    }

    [Fact]
    public async Task Running_again_changes_nothing_and_batches_work_through_everything()
    {
        await SetUpAsync();
        var s = Build();
        for (var i = 0; i < 3; i++)
        {
            await BookAsync(s, _freeTicket, places: 1);
        }
        await PaidAsync(s);
        await CancelEventAsync();

        (await s.Processor.ProcessAsync(2, None)).Should().Be(2);
        (await s.Processor.ProcessAsync(2, None)).Should().Be(2);
        (await s.Processor.ProcessAsync(2, None)).Should().Be(0);

        (await Db.Bookings.CountAsync(b => b.Status != BookingStatus.Cancelled)).Should().Be(0);
        (await Db.Refunds.CountAsync()).Should().Be(1, "never refunded twice");
    }

    [Fact]
    public async Task A_disputed_payment_is_left_for_a_person_and_counted_as_needing_attention()
    {
        await SetUpAsync();
        var s = Build();
        var (disputed, payment) = await PaidAsync(s, paidAmount: 10m);
        (await BookingAsync(disputed.Id)).Status.Should().Be(BookingStatus.PaymentReview);

        await CancelEventAsync();
        await s.Processor.ProcessAsync(10, None);

        (await BookingAsync(disputed.Id)).Status.Should().Be(BookingStatus.Cancelled);
        (await Db.Payments.AsNoTracking().SingleAsync(p => p.Id == payment.Id)).Status.Should().Be(PaymentStatus.ReconciliationRequired,
            "what was received is in question: an administrator settles it");
        (await Db.Refunds.AnyAsync()).Should().BeFalse();
        (await s.Processor.ProgressAsync(_organizer, _eventId, None)).NeedsAttention.Should().Be(1);
    }

    [Fact]
    public async Task A_cancelled_event_takes_no_payments_and_money_arriving_late_goes_back()
    {
        await SetUpAsync();
        var s = Build();
        var waiting = await BookAsync(s, _paidTicket);
        var started = await s.Payments.StartAsync(_attendee, waiting.Id, "simulated", "pay-before-cancel", None);
        var notStarted = await BookAsync(s, _paidTicket, places: 1);

        await CancelEventAsync();

        (await RefusedAsync(() => s.Payments.StartAsync(_attendee, notStarted.Id, "simulated", "pay-after-cancel", None)))
            .Code.Should().Be(ErrorCodes.PaymentNotAllowed);

        await s.Processor.ProcessAsync(10, None);
        // The payer finishes on the gateway after all: the booking is gone, so it is refunded in full.
        await _gateway.CompleteAsync(started.Reference, SimulatedChoice.Pay, null, None);
        await s.Payments.VerifyMineAsync(_attendee, started.Id, None);

        (await Db.Payments.AsNoTracking().SingleAsync(p => p.Id == started.Id)).Status.Should().Be(PaymentStatus.Refunded);
        (await BookingAsync(waiting.Id)).Status.Should().Be(BookingStatus.Cancelled);
    }

    [Fact]
    public async Task Only_the_organizer_sees_the_progress_and_a_live_event_has_none()
    {
        await SetUpAsync();
        var s = Build();

        (await s.Processor.ProgressAsync(_organizer, _eventId, None)).EventCancelled.Should().BeFalse();
        (await RefusedAsync(() => s.Processor.ProgressAsync(_stranger, _eventId, None))).Code.Should().Be(ErrorCodes.ForbiddenEventAccess);
        (await s.Processor.ProcessAsync(10, None)).Should().Be(0, "nothing is cancelled");
    }
}
