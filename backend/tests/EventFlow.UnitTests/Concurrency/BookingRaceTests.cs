using EventFlow.Application.Bookings;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Inventory;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EventFlow.UnitTests.Concurrency;

/// <summary>
/// Many people booking the last places at the same moment, against real SQL Server (Phase 10.1):
/// nobody is ever sold a place that does not exist, and the counters, bookings and ledger agree.
/// </summary>
[Trait("Category", "SqlServer")]
public sealed class BookingRaceTests : IAsyncLifetime
{
    private static readonly CancellationToken None = CancellationToken.None;
    private static readonly string[] NoRoom = [ErrorCodes.TicketSoldOut, ErrorCodes.SlotSoldOut, ErrorCodes.EventCapacityExceeded];

    private SqlServerTestDatabase? _database;

    private RaceKit Kit { get; set; } = null!;

    public async Task InitializeAsync()
    {
        if (SqlServerTestDatabase.Server is null)
        {
            return; // every test here is skipped
        }
        _database = await SqlServerTestDatabase.CreateAsync();
        Kit = new RaceKit(_database.Host);
    }

    public async Task DisposeAsync()
    {
        if (_database is not null)
        {
            await _database.DisposeAsync();
        }
    }

    private static Task<(BookingView Booking, bool Replayed)> BookAsync(
        IServiceProvider services, Guid user, Guid eventId, string key, params SelectedLine[] lines) =>
        services.GetRequiredService<IBookingService>().CreateAsync(user, new CreateBookingCommand(eventId, key, lines, null), None);

    /// <summary>Every loser was refused for want of room, not for anything else.</summary>
    private static void LosersFoundNoRoom<T>(IEnumerable<Attempt<T>> attempts) =>
        attempts.Where(a => !a.Won).Should().OnlyContain(a => a.Error is DomainException && NoRoom.Contains(((DomainException)a.Error).Code),
            "losing a race means the places were gone, never a crash or a deadlock. Failures: {0}", attempts.Failures());

    [SqlServerFact]
    public async Task Forty_people_racing_for_five_places_get_exactly_five()
    {
        var (evt, ticket) = await Kit.TicketEventAsync(places: 5);
        var people = await Kit.UsersAsync(40, "fan");

        var attempts = await Kit.RaceAsync(40, (s, i) => BookAsync(s, people[i], evt, $"checkout-race-{i:0000}", new SelectedLine(ticket, null, 1)));

        attempts.Count(a => a.Won).Should().Be(5, attempts.Failures());
        LosersFoundNoRoom(attempts);
        (await Kit.TicketAsync(ticket)).Should().Be(new InventoryCounts(5, 5, 0));
        (await Kit.PlacesByStatusAsync(evt)).Should().Be((5, 0));
        (await Kit.LedgerAsync(ticket)).Should().Be((5, 0));
    }

    [SqlServerFact]
    public async Task Orders_of_several_places_never_overshoot_and_never_take_part_of_an_order()
    {
        var (evt, ticket) = await Kit.TicketEventAsync(places: 10);
        var people = await Kit.UsersAsync(25, "group");

        var attempts = await Kit.RaceAsync(25, (s, i) => BookAsync(s, people[i], evt, $"checkout-group-{i:0000}", new SelectedLine(ticket, null, 3)));

        attempts.Count(a => a.Won).Should().Be(3, "three orders of 3 fit in 10; a fourth would need 12. Failures: {0}", attempts.Failures());
        LosersFoundNoRoom(attempts);
        (await Kit.TicketAsync(ticket)).Should().Be(new InventoryCounts(10, 9, 0));
        (await Kit.LedgerAsync(ticket)).Should().Be((9, 0));
    }

    [SqlServerFact]
    public async Task Free_places_are_confirmed_at_once_and_still_never_oversold()
    {
        var (evt, ticket) = await Kit.TicketEventAsync(places: 8, price: 0m);
        var people = await Kit.UsersAsync(30, "free");

        var attempts = await Kit.RaceAsync(30, (s, i) => BookAsync(s, people[i], evt, $"checkout-free-{i:0000}", new SelectedLine(ticket, null, 1)));

        attempts.Where(a => a.Won).Should().HaveCount(8, attempts.Failures()).And.OnlyContain(a => a.Value.Booking.Status == BookingStatus.Confirmed);
        LosersFoundNoRoom(attempts);
        (await Kit.TicketAsync(ticket)).Should().Be(new InventoryCounts(8, 0, 8));
        (await Kit.PlacesByStatusAsync(evt)).Should().Be((0, 8));
        (await Kit.LedgerAsync(ticket)).Should().Be((0, 8));
        (await Kit.ReadAsync(db => db.IssuedTickets.CountAsync())).Should().Be(8, "one ticket per confirmed place");
    }

    [SqlServerFact]
    public async Task A_place_needs_both_its_ticket_and_its_session_and_a_failed_half_is_rolled_back()
    {
        // 6 passes, two sessions of 4: the passes run out first, and each session caps its own share.
        var (evt, pass, first, second) = await Kit.SessionEventAsync(tickets: 6, perSession: 4);
        var people = await Kit.UsersAsync(30, "session");

        var attempts = await Kit.RaceAsync(30, (s, i) =>
            BookAsync(s, people[i], evt, $"checkout-session-{i:0000}", new SelectedLine(pass, i % 3 == 0 ? second : first, 1)));

        var tickets = await Kit.TicketAsync(pass);
        var a = await Kit.SlotAsync(first);
        var b = await Kit.SlotAsync(second);
        LosersFoundNoRoom(attempts);
        attempts.Count(x => x.Won).Should().Be(6);
        a.Reserved.Should().BeLessThanOrEqualTo(4);
        b.Reserved.Should().BeLessThanOrEqualTo(4);
        tickets.Reserved.Should().Be(a.Reserved + b.Reserved, "no pass is held without its session, nor a session without its pass");
    }

    [SqlServerFact]
    public async Task One_person_cannot_beat_their_limit_with_parallel_requests()
    {
        var (evt, ticket) = await Kit.TicketEventAsync(places: 50, maxPerOrder: 3);
        var asha = (await Kit.UsersAsync(1, "asha"))[0];

        var attempts = await Kit.RaceAsync(12, (s, i) => BookAsync(s, asha, evt, $"checkout-tab-{i:0000}", new SelectedLine(ticket, null, 1)));

        attempts.Count(a => a.Won).Should().Be(3, "the per-person check and the hold happen under one lock. Failures: {0}", attempts.Failures());
        attempts.Where(a => !a.Won).Should().OnlyContain(a => a.Error is DomainException);
        (await Kit.TicketAsync(ticket)).Reserved.Should().Be(3);
    }

    [SqlServerFact]
    public async Task The_same_request_sent_many_times_at_once_makes_one_booking()
    {
        var (evt, ticket) = await Kit.TicketEventAsync(places: 50);
        var asha = (await Kit.UsersAsync(1, "asha"))[0];

        var attempts = await Kit.RaceAsync(10, (s, _) => BookAsync(s, asha, evt, "checkout-click-1", new SelectedLine(ticket, null, 2)));

        attempts.Should().OnlyContain(a => a.Won, "duplicates get the first booking back");
        attempts.Select(a => a.Value.Booking.Id).Distinct().Should().ContainSingle();
        attempts.Count(a => !a.Value.Replayed).Should().Be(1);
        (await Kit.TicketAsync(ticket)).Reserved.Should().Be(2);
        (await Kit.ReadAsync(db => db.Bookings.CountAsync(b => b.EventId == evt))).Should().Be(1);
    }
}
