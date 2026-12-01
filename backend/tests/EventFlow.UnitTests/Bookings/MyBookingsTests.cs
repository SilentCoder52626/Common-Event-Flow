using EventFlow.Application.Bookings;
using EventFlow.Application.Catalog;
using EventFlow.Application.Common;
using EventFlow.Application.Inventory;
using EventFlow.Application.Organizers;
using EventFlow.Application.Payments;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Inventory;
using EventFlow.Domain.Organizers;
using EventFlow.Infrastructure.Bookings;
using EventFlow.Infrastructure.Inventory;
using EventFlow.Infrastructure.Payments;
using EventFlow.Infrastructure.Persistence;
using EventFlow.UnitTests.Catalog;
using EventFlow.UnitTests.Inventory;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace EventFlow.UnitTests.Bookings;

/// <summary>My bookings: listing, the detail view and cancelling (Phase 5.7).</summary>
public sealed class MyBookingsTests : IAsyncDisposable
{
    private static readonly Guid Technology = Guid.Parse("0b6c1f0a-1d1e-4c51-9a01-000000000001");
    private static readonly CancellationToken None = CancellationToken.None;

    private readonly IdentityTestHost _host = new();
    private Guid _organizer;
    private Guid _asha;
    private Guid _bikash;
    private int _keys;

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private AppDbContext Db => _host.Get<AppDbContext>();

    private FakeInventoryCounterStore Store { get; set; } = null!;

    private BookingService Bookings()
    {
        Store = new FakeInventoryCounterStore(Db);
        var inventory = new InventoryReservationService(Db, Store, _host.Clock, NullLogger<InventoryReservationService>.Instance);
        return new BookingService(
            Db, _host.Get<IBookingPricingService>(), inventory, Store, _host.Clock,
            Options.Create(new BookingOptions()), TestTickets.Issuer(Db), TestNotifications.For(_host), NullLogger<BookingService>.Instance);
    }

    /// <summary>Cancelling, with no payment providers (these bookings are free or unpaid).</summary>
    private BookingCancellationService Cancellations()
    {
        var bookings = Bookings();
        var registry = new PaymentProviderRegistry([], Options.Create(new PaymentOptions()), new TestHostEnvironment());
        return new BookingCancellationService(Db, bookings,
            new InventoryReservationService(Db, Store, _host.Clock, NullLogger<InventoryReservationService>.Instance), Store,
            new RefundService(Db, registry, _host.Clock, TestNotifications.For(_host), NullLogger<RefundService>.Instance),
            _host.Get<IEventAccessGuard>(), _host.Get<IAuditTrail>(), _host.Clock, TestTickets.Issuer(Db), TestNotifications.For(_host), NullLogger<BookingCancellationService>.Instance);
    }

    /// <summary>A published hybrid event on 20 March 2027 (18:00 Kathmandu) with one ticket at the given price.</summary>
    private async Task<(Guid Event, Guid Ticket)> EventAsync(string title = "Hybrid Summit", decimal price = 0m, PolicyDetails? policy = null)
    {
        if (_organizer == Guid.Empty)
        {
            await _host.SeedAsync();
            _organizer = (await _host.RegisterAsync("organizer@example.com")).Id;
            await _host.Get<IOrganizerProfileService>().CreateAsync(
                _organizer, new OrganizerProfileDetails("KTM Tech Circle", null, null, null, null, null, null), None);
            _asha = (await _host.RegisterAsync("asha@example.com")).Id;
            _bikash = (await _host.RegisterAsync("bikash@example.com")).Id;
        }
        var e = await _host.Get<IOrganizerEventService>().CreateDraftAsync(_organizer,
            EventDraftTests.Valid(title: title, categoryId: Technology, mode: EventMode.Hybrid) with
            {
                Venue = EventLocationTests.Venue(),
                Online = EventLocationTests.Online(),
            }, None);
        var ticket = await _host.Get<ITicketTypeService>().CreateAsync(_organizer, e.Id, TicketTypeTests.Details("General", price: price, quantity: 20), None);
        if (policy is not null)
        {
            await _host.Get<IEventPolicyService>().UpdateAsync(_organizer, e.Id, 1, policy, None);
        }
        await _host.Get<IOrganizerEventService>().PublishAsync(_organizer, e.Id, None);
        return (e.Id, ticket.Id);
    }

    private async Task<BookingView> BookAsync(Guid userId, Guid eventId, Guid ticketId, int quantity = 2) =>
        (await Bookings().CreateAsync(userId, new CreateBookingCommand(
            eventId, $"checkout-mine-{++_keys:0000}", [new SelectedLine(ticketId, null, quantity)], null), None)).Booking;

    private async Task<InventoryCounts> TicketAsync(Guid id) => (await Db.TicketTypes.AsNoTracking().SingleAsync(t => t.Id == id)).Counts;

    private static async Task<DomainException> RefusedAsync(Func<Task> act) => (await act.Should().ThrowAsync<DomainException>()).Which;

    // ---- Listing and reading -------------------------------------------------------------------

    [Fact]
    public async Task My_bookings_are_listed_newest_first_and_only_mine()
    {
        var (summit, ticket) = await EventAsync("Hybrid Summit", price: 500m);
        var (meetup, free) = await EventAsync("Free Meetup");
        var older = await BookAsync(_asha, summit, ticket, 3);
        _host.Clock.Now += TimeSpan.FromMinutes(1);
        await BookAsync(_asha, meetup, free, 1);
        await BookAsync(_bikash, meetup, free, 1);

        var page = await Bookings().ListMineAsync(_asha, new PageRequest(1, 20), None);

        page.TotalCount.Should().Be(2);
        page.Items.Select(b => (b.EventTitle, b.Places, b.Status)).Should().Equal(
            ("Free Meetup", 1, BookingStatus.Confirmed), ("Hybrid Summit", 3, BookingStatus.PendingPayment));
        page.Items[1].Should().Match<BookingSummaryView>(b =>
            b.BookingNumber == older.BookingNumber && b.TotalAmount == 1500m && b.ExpiresAtUtc == older.ExpiresAtUtc);
        page.Items[0].ExpiresAtUtc.Should().BeNull("only bookings waiting for payment have a deadline");
        page.Items[0].StartsAt.Local.Should().Be(new DateTimeOffset(2027, 3, 20, 18, 0, 0, new TimeSpan(5, 45, 0)));
    }

    [Fact]
    public async Task Another_persons_booking_is_not_found()
    {
        var (e, ticket) = await EventAsync();
        var booking = await BookAsync(_asha, e, ticket);

        (await RefusedAsync(() => Bookings().GetMineAsync(_bikash, booking.Id, None))).Code.Should().Be(ErrorCodes.NotFound);
        (await RefusedAsync(() => Bookings().GetMineAsync(_asha, Guid.NewGuid(), None))).Code.Should().Be(ErrorCodes.NotFound);
        (await RefusedAsync(() => Cancellations().CancelMineAsync(_bikash, booking.Id, null, None))).Code.Should().Be(ErrorCodes.NotFound);
        (await Db.Bookings.AsNoTracking().SingleAsync()).Status.Should().Be(BookingStatus.Confirmed);
    }

    [Fact]
    public async Task The_detail_shows_the_event_the_policy_and_the_history()
    {
        var (e, ticket) = await EventAsync();
        var booking = await BookAsync(_asha, e, ticket);

        var detail = await Bookings().GetMineAsync(_asha, booking.Id, None);

        detail.Booking.Attendees.Should().HaveCount(2);
        detail.Event.Should().Match<BookedEventView>(v => v.Title == "Hybrid Summit" && v.Venue!.City == "Kathmandu" && v.Mode == EventMode.Hybrid);
        detail.Policy.Summary.Should().Be("Cancellation allowed until 24 hours before the event starts, without a refund.");
        detail.Policy.CanCancelNow.Should().BeTrue();
        detail.Policy.CancelUntilUtc.Should().Be(detail.Event.StartsAt.Utc.AddHours(-24));
        detail.History.Should().ContainSingle().Which.Should().Match<BookingStepView>(h => h.From == null && h.To == BookingStatus.Confirmed);
    }

    [Fact]
    public async Task Join_details_appear_only_for_a_confirmed_booking_of_an_event_going_ahead()
    {
        var (paidEvent, paidTicket) = await EventAsync("Paid Summit", price: 500m);
        var pending = await BookAsync(_asha, paidEvent, paidTicket);
        (await Bookings().GetMineAsync(_asha, pending.Id, None)).Event.Online.Should().BeNull("not paid yet");

        var (freeEvent, freeTicket) = await EventAsync("Free Summit");
        var confirmed = await BookAsync(_asha, freeEvent, freeTicket);
        (await Bookings().GetMineAsync(_asha, confirmed.Id, None)).Event.Online!.JoinUrl.Should().StartWith("https://zoom.us/j/");

        await _host.Get<IOrganizerEventService>().CancelAsync(_organizer, freeEvent, "The speaker could not travel.", None);
        (await Bookings().GetMineAsync(_asha, confirmed.Id, None)).Event.Online.Should().BeNull("the event was cancelled");
    }

    // ---- Cancelling ----------------------------------------------------------------------------

    [Fact]
    public async Task Cancelling_before_payment_gives_the_held_places_back()
    {
        var (e, ticket) = await EventAsync(price: 500m);
        var booking = await BookAsync(_asha, e, ticket, 3);

        var detail = await Cancellations().CancelMineAsync(_asha, booking.Id, "  Changed my plans.  ", None);

        detail.Booking.Status.Should().Be(BookingStatus.Cancelled);
        detail.CancellationReason.Should().Be("Changed my plans.");
        detail.Policy.CanCancelNow.Should().BeFalse();
        detail.History.Select(h => h.To).Should().Equal(BookingStatus.PendingPayment, BookingStatus.Cancelled);
        (await TicketAsync(ticket)).Should().Be(new InventoryCounts(20, 0, 0));
        (await Db.InventoryLedger.AsNoTracking().CountAsync(l => l.BookingId == booking.Id && l.Movement == InventoryMovement.ReleaseReservation))
            .Should().Be(2, "one row for the event counter and one for the ticket");
    }

    [Fact]
    public async Task Cancelling_a_confirmed_booking_in_time_puts_its_places_back_on_sale()
    {
        var (e, ticket) = await EventAsync();
        var booking = await BookAsync(_asha, e, ticket, 2);

        await Cancellations().CancelMineAsync(_asha, booking.Id, null, None);

        (await TicketAsync(ticket)).Should().Be(new InventoryCounts(20, 0, 0));
        Store.Calls.Should().OnlyContain(c => c.Movement == InventoryMovement.ReleaseConfirmed);
    }

    [Fact]
    public async Task After_the_deadline_a_confirmed_booking_cannot_be_cancelled_and_nothing_changes()
    {
        var (e, ticket) = await EventAsync();
        var booking = await BookAsync(_asha, e, ticket);
        var detail = await Bookings().GetMineAsync(_asha, booking.Id, None);
        _host.Clock.Now = detail.Policy.CancelUntilUtc!.Value.AddMinutes(1);

        (await Bookings().GetMineAsync(_asha, booking.Id, None)).Policy.CanCancelNow.Should().BeFalse();
        (await RefusedAsync(() => Cancellations().CancelMineAsync(_asha, booking.Id, null, None))).Code.Should().Be(ErrorCodes.BookingNotCancellable);

        (await Db.Bookings.AsNoTracking().SingleAsync()).Status.Should().Be(BookingStatus.Confirmed);
        (await TicketAsync(ticket)).Should().Be(new InventoryCounts(20, 0, 2));
    }

    [Fact]
    public async Task The_booking_keeps_the_policy_it_was_made_under()
    {
        var (e, ticket) = await EventAsync(policy: new PolicyDetails(true, 24, 0, true, ReleaseInventoryOnCancellation: false, null));
        var booking = await BookAsync(_asha, e, ticket, 2);
        // A later, stricter policy does not apply to this booking.
        await _host.Get<IEventPolicyService>().UpdateAsync(_organizer, e, 2, new PolicyDetails(false, null, 0, true, true, null), None);

        (await Bookings().GetMineAsync(_asha, booking.Id, None)).Policy.CanCancelNow.Should().BeTrue();
        await Cancellations().CancelMineAsync(_asha, booking.Id, null, None);

        (await TicketAsync(ticket)).Should().Be(new InventoryCounts(20, 0, 2), "this booking's policy keeps cancelled places off sale");
    }

    [Fact]
    public async Task A_cancelled_booking_cannot_be_cancelled_again()
    {
        var (e, ticket) = await EventAsync();
        var booking = await BookAsync(_asha, e, ticket);
        await Cancellations().CancelMineAsync(_asha, booking.Id, null, None);

        (await RefusedAsync(() => Cancellations().CancelMineAsync(_asha, booking.Id, null, None))).Code.Should().Be(ErrorCodes.InvalidStatusTransition);
        (await TicketAsync(ticket)).Should().Be(new InventoryCounts(20, 0, 0), "released once");
    }
}
