using EventFlow.Domain.Bookings;
using EventFlow.Infrastructure.Caching;
using EventFlow.Infrastructure.Persistence;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;

namespace EventFlow.UnitTests.Bookings;

public sealed class BookingPersistenceTests : IAsyncDisposable
{
    private static readonly DateTimeOffset Now = new(2027, 3, 1, 10, 0, 0, TimeSpan.Zero);

    private readonly IdentityTestHost _host = new();

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private async Task<Guid> SaveAsync(Booking booking)
    {
        await _host.SeedAsync();
        var db = _host.Get<AppDbContext>();
        db.Bookings.Add(booking);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        return booking.Id;
    }

    private Task<Booking> LoadAsync(Guid id) => _host.Get<AppDbContext>().Bookings
        .Include(b => b.Items).Include(b => b.Attendees).Include(b => b.History)
        .SingleAsync(b => b.Id == id);

    [Fact]
    public async Task A_booking_round_trips_with_its_lines_attendees_policy_and_history()
    {
        var created = Booking.Create(BookingTests.Draft(), Now, TimeSpan.FromMinutes(15)).Booking;

        var loaded = await LoadAsync(await SaveAsync(created));

        loaded.PublicBookingNumber.Should().Be(created.PublicBookingNumber);
        loaded.Policy.Should().Be(created.Policy);
        loaded.Items.Should().ContainSingle().Which.LineTotal.Should().Be(1000m);
        loaded.Attendees.Select(a => a.FullName).Should().BeEquivalentTo("Asha Rai", "Bikash Thapa");
        loaded.History.Should().ContainSingle().Which.NewStatus.Should().Be(BookingStatus.PendingPayment);
        loaded.Hold.Should().Be(InventoryHold.Reserved);
    }

    [Fact]
    public async Task Status_changes_append_history_and_renew_the_version()
    {
        var id = await SaveAsync(Booking.Create(BookingTests.Draft(), Now, TimeSpan.FromMinutes(15)).Booking);
        var db = _host.Get<AppDbContext>();
        var booking = await LoadAsync(id);
        var stamp = booking.ConcurrencyStamp;

        booking.Confirm(Now.AddMinutes(5), BookingActor.System, reason: "Payment verified.");
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var reloaded = await LoadAsync(id);
        reloaded.Status.Should().Be(BookingStatus.Confirmed);
        reloaded.ConcurrencyStamp.Should().NotBe(stamp);
        reloaded.History.OrderBy(h => h.CreatedAtUtc).Select(h => h.NewStatus)
            .Should().Equal(BookingStatus.PendingPayment, BookingStatus.Confirmed);
    }

    [Fact]
    public async Task History_rows_can_never_be_rewritten()
    {
        var id = await SaveAsync(Booking.Create(BookingTests.Draft(), Now, TimeSpan.FromMinutes(15)).Booking);
        var db = _host.Get<AppDbContext>();
        var step = await db.BookingStatusHistory.SingleAsync(h => h.BookingId == id);

        db.BookingStatusHistory.Remove(step);
        var act = () => db.SaveChangesAsync();

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task Saving_bookings_does_not_clear_the_public_catalog_cache()
    {
        await _host.SeedAsync();
        var cache = _host.Get<IDistributedCache>();
        await cache.SetStringAsync(PublicCatalogCache.VersionKey, "v1");

        await SaveAsync(Booking.Create(BookingTests.Draft(), Now, TimeSpan.FromMinutes(15)).Booking);

        (await cache.GetStringAsync(PublicCatalogCache.VersionKey)).Should().Be("v1");
    }
}
