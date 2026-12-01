using EventFlow.Application.Bookings;
using EventFlow.Application.Catalog;
using EventFlow.Application.Inventory;
using EventFlow.Application.Organizers;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Inventory;
using EventFlow.Domain.Organizers;
using EventFlow.Infrastructure.Bookings;
using EventFlow.Infrastructure.Inventory;
using EventFlow.Infrastructure.Persistence;
using EventFlow.UnitTests.Catalog;
using EventFlow.UnitTests.Inventory;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace EventFlow.UnitTests.Bookings;

public sealed class ReservationExpiryTests : IAsyncDisposable
{
    private static readonly Guid Technology = Guid.Parse("0b6c1f0a-1d1e-4c51-9a01-000000000001");
    private static readonly CancellationToken None = CancellationToken.None;
    private static readonly TimeSpan Hold = TimeSpan.FromMinutes(15);

    private readonly IdentityTestHost _host = new();
    private Guid _organizer;
    private Guid _eventId;
    private Guid _ticketId;
    private int _keys;

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private AppDbContext Db => _host.Get<AppDbContext>();

    private FakeInventoryCounterStore Store { get; set; } = null!;

    private InventoryReservationService Inventory()
    {
        Store = new FakeInventoryCounterStore(Db);
        return new InventoryReservationService(Db, Store, _host.Clock, NullLogger<InventoryReservationService>.Instance);
    }

    private ReservationExpiryService Expiry()
    {
        var inventory = Inventory();
        return new ReservationExpiryService(Db, inventory, Store, _host.Clock, NullLogger<ReservationExpiryService>.Instance);
    }

    /// <summary>A published event with one ticket (price as given, 20 places).</summary>
    private async Task SetUpAsync(decimal price = 500m)
    {
        await _host.SeedAsync();
        _organizer = (await _host.RegisterAsync("organizer@example.com")).Id;
        await _host.Get<IOrganizerProfileService>().CreateAsync(
            _organizer, new OrganizerProfileDetails("KTM Tech Circle", null, null, null, null, null, null), None);
        var e = await _host.Get<IOrganizerEventService>().CreateDraftAsync(_organizer,
            EventDraftTests.Valid(categoryId: Technology) with { Venue = EventLocationTests.Venue() }, None);
        _ticketId = (await _host.Get<ITicketTypeService>().CreateAsync(_organizer, e.Id, TicketTypeTests.Details("General", price: price, quantity: 20), None)).Id;
        await _host.Get<IOrganizerEventService>().PublishAsync(_organizer, e.Id, None);
        _eventId = e.Id;
    }

    private async Task<BookingView> BookAsync(int quantity = 2)
    {
        var inventory = Inventory();
        var service = new BookingService(
            Db, _host.Get<IBookingPricingService>(), inventory, Store, _host.Clock,
            Options.Create(new BookingOptions { ReservationMinutes = (int)Hold.TotalMinutes }), TestTickets.Issuer(Db), TestNotifications.For(_host), NullLogger<BookingService>.Instance);
        return (await service.CreateAsync(_organizer, new CreateBookingCommand(
            _eventId, $"checkout-expiry-{++_keys:0000}", [new SelectedLine(_ticketId, null, quantity)], null), None)).Booking;
    }

    private async Task<InventoryCounts> TicketAsync() => (await Db.TicketTypes.AsNoTracking().SingleAsync(t => t.Id == _ticketId)).Counts;

    private async Task<BookingStatus> StatusAsync(Guid id) => (await Db.Bookings.AsNoTracking().SingleAsync(b => b.Id == id)).Status;

    [Fact]
    public async Task Only_unpaid_bookings_past_their_deadline_expire_and_their_places_come_back()
    {
        await SetUpAsync();
        var early = await BookAsync(2);
        _host.Clock.Now += TimeSpan.FromMinutes(10);
        var later = await BookAsync(3);
        (await TicketAsync()).Should().Be(new InventoryCounts(20, 5, 0));

        _host.Clock.Now = early.ExpiresAtUtc!.Value; // the first hold has just run out; the second has 10 minutes left
        (await Expiry().ExpireDueAsync(100, None)).Should().Be(1);

        (await StatusAsync(early.Id)).Should().Be(BookingStatus.Expired);
        (await StatusAsync(later.Id)).Should().Be(BookingStatus.PendingPayment);
        (await TicketAsync()).Should().Be(new InventoryCounts(20, 3, 0));
        var history = await Db.BookingStatusHistory.AsNoTracking().Where(h => h.BookingId == early.Id).OrderBy(h => h.CreatedAtUtc).ToListAsync();
        history.Select(h => h.NewStatus).Should().Equal(BookingStatus.PendingPayment, BookingStatus.Expired);
        history[^1].Actor.Should().Be(BookingActor.System);
    }

    [Fact]
    public async Task Running_the_job_twice_releases_the_places_once()
    {
        await SetUpAsync();
        var booking = await BookAsync(4);
        _host.Clock.Now = booking.ExpiresAtUtc!.Value.AddMinutes(1);

        (await Expiry().ExpireDueAsync(100, None)).Should().Be(1);
        (await Expiry().ExpireDueAsync(100, None)).Should().Be(0);

        (await TicketAsync()).Should().Be(new InventoryCounts(20, 0, 0));
        var releases = await Db.InventoryLedger.AsNoTracking()
            .Where(l => l.BookingId == booking.Id && l.Movement == InventoryMovement.ReleaseReservation).ToListAsync();
        releases.Select(l => (l.Scope, l.Quantity)).Should().BeEquivalentTo(new[] { (InventoryScope.Event, 4), (InventoryScope.TicketType, 4) });
    }

    [Fact]
    public async Task A_payment_cannot_confirm_a_booking_that_expired_from_under_it()
    {
        await SetUpAsync();
        var booking = await BookAsync(2);
        _host.Clock.Now = booking.ExpiresAtUtc!.Value;

        // The payment handler loaded the booking just before the expiry job ran.
        await using var paymentScope = _host.NewScope();
        var paymentDb = paymentScope.ServiceProvider.GetRequiredService<AppDbContext>();
        var stale = await paymentDb.Bookings.SingleAsync(b => b.Id == booking.Id);

        (await Expiry().ExpireDueAsync(100, None)).Should().Be(1);

        stale.Confirm(_host.Clock.Now, BookingActor.System, reason: "Payment verified.");
        var act = () => paymentDb.SaveChangesAsync();
        await act.Should().ThrowAsync<DbUpdateConcurrencyException>("the version check stops the stale confirmation");
        (await StatusAsync(booking.Id)).Should().Be(BookingStatus.Expired);
    }

    [Fact]
    public async Task A_booking_paid_before_the_job_runs_is_left_alone()
    {
        await SetUpAsync();
        var booking = await BookAsync(2);
        var tracked = await Db.Bookings.SingleAsync(b => b.Id == booking.Id);
        tracked.Confirm(_host.Clock.Now, BookingActor.System);
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();

        _host.Clock.Now = booking.ExpiresAtUtc!.Value.AddHours(1);
        (await Expiry().ExpireDueAsync(100, None)).Should().Be(0);

        (await StatusAsync(booking.Id)).Should().Be(BookingStatus.Confirmed);
        Store.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Free_bookings_never_expire()
    {
        await SetUpAsync(price: 0m);
        var booking = await BookAsync(2);
        _host.Clock.Now += TimeSpan.FromDays(30);

        (await Expiry().ExpireDueAsync(100, None)).Should().Be(0);
        (await StatusAsync(booking.Id)).Should().Be(BookingStatus.Confirmed);
    }

    [Fact]
    public async Task Work_is_done_in_batches_oldest_first()
    {
        await SetUpAsync();
        var first = await BookAsync(1);
        _host.Clock.Now += TimeSpan.FromMinutes(1);
        var second = await BookAsync(1);
        _host.Clock.Now += TimeSpan.FromMinutes(1);
        var third = await BookAsync(1);
        _host.Clock.Now += TimeSpan.FromHours(1);

        (await Expiry().ExpireDueAsync(2, None)).Should().Be(2);
        (await StatusAsync(first.Id)).Should().Be(BookingStatus.Expired);
        (await StatusAsync(second.Id)).Should().Be(BookingStatus.Expired);
        (await StatusAsync(third.Id)).Should().Be(BookingStatus.PendingPayment);

        (await Expiry().ExpireDueAsync(2, None)).Should().Be(1);
        (await TicketAsync()).Should().Be(new InventoryCounts(20, 0, 0));
    }
}
