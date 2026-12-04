using EventFlow.Application.Bookings;
using EventFlow.Application.Payments;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Inventory;
using EventFlow.Domain.Payments;
using EventFlow.Domain.Ticketing;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace EventFlow.UnitTests.Concurrency;

/// <summary>
/// Expiry, payment confirmations and new bookings colliding over the same places, against real SQL
/// Server (Phase 10.1): each booking ends in one consistent state, places are released or confirmed
/// exactly once, and late money is either honoured with free places or refunded in full.
/// </summary>
[Trait("Category", "SqlServer")]
public sealed class PaymentRaceTests : IAsyncLifetime
{
    private static readonly CancellationToken None = CancellationToken.None;
    private static readonly TimeSpan PastTheHold = TimeSpan.FromMinutes(16); // holds last 15 minutes

    private readonly ITestOutputHelper _output;
    private SqlServerTestDatabase? _database;

    public PaymentRaceTests(ITestOutputHelper output) => _output = output;

    private RaceKit Kit { get; set; } = null!;

    private IdentityTestHost Host => _database!.Host;

    public async Task InitializeAsync()
    {
        if (SqlServerTestDatabase.Server is null)
        {
            return;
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

    private sealed record Held(Guid User, Guid BookingId, Guid PaymentId, int Places);

    /// <summary>Each person books and pays at the gateway, but the platform has not heard back yet.</summary>
    private async Task<List<Held>> PaidButUnconfirmedAsync(Guid evt, Guid ticket, IReadOnlyList<Guid> people, int places = 1)
    {
        var held = new List<Held>();
        foreach (var (user, i) in people.Select((u, i) => (u, i)))
        {
            await using var scope = Host.NewScope();
            var services = scope.ServiceProvider;
            var booking = (await services.GetRequiredService<IBookingService>().CreateAsync(user,
                new CreateBookingCommand(evt, $"checkout-held-{i:0000}", [new SelectedLine(ticket, null, places)], null), None)).Booking;
            var payment = await services.GetRequiredService<IPaymentService>().StartAsync(user, booking.Id, "simulated", $"pay-held-{i:0000}", None);
            await services.GetRequiredService<ISimulatedGateway>().CompleteAsync(payment.Reference, SimulatedChoice.Pay, null, None);
            held.Add(new Held(user, booking.Id, payment.Id, places));
        }
        return held;
    }

    private static Task<PaymentView> VerifyAsync(IServiceProvider services, Held h) =>
        services.GetRequiredService<IPaymentService>().VerifyMineAsync(h.User, h.PaymentId, None);

    private static Task<int> ExpireAsync(IServiceProvider services) =>
        services.GetRequiredService<IReservationExpiryService>().ExpireDueAsync(100, None);

    [SqlServerFact]
    public async Task Expiry_runs_racing_each_other_release_each_hold_once()
    {
        var (evt, ticket) = await Kit.TicketEventAsync(places: 30);
        var people = await Kit.UsersAsync(15, "late");
        await using (var scope = Host.NewScope())
        {
            foreach (var (user, i) in people.Select((u, i) => (u, i)))
            {
                await scope.ServiceProvider.GetRequiredService<IBookingService>().CreateAsync(user,
                    new CreateBookingCommand(evt, $"checkout-unpaid-{i:0000}", [new SelectedLine(ticket, null, 1)], null), None);
            }
        }
        Host.Clock.Advance(PastTheHold);

        var runs = await Kit.RaceAsync(4, (s, _) => ExpireAsync(s));

        runs.Should().OnlyContain(r => r.Won, runs.Failures());
        runs.Sum(r => r.Value).Should().Be(15, "each booking is expired by exactly one run");
        (await Kit.TicketAsync(ticket)).Should().Be(new InventoryCounts(30, 0, 0));
        (await Kit.LedgerAsync(ticket)).Should().Be((0, 0));
        (await Kit.ReadAsync(db => db.InventoryLedger.CountAsync(l =>
            l.TicketTypeId == ticket && l.Movement == InventoryMovement.ReleaseReservation))).Should().Be(15);
        (await Kit.ReadAsync(db => db.Bookings.CountAsync(b => b.EventId == evt && b.Status == BookingStatus.Expired))).Should().Be(15);
    }

    [SqlServerFact]
    public async Task The_same_payment_confirmed_many_times_at_once_confirms_once()
    {
        var (evt, ticket) = await Kit.TicketEventAsync(places: 10);
        var asha = await Kit.UsersAsync(1, "asha");
        var held = (await PaidButUnconfirmedAsync(evt, ticket, asha, places: 3)).Single();

        // The payer's return, the provider's callbacks and the reconciliation job, all at once.
        var checks = await Kit.RaceAsync(8, (s, _) => VerifyAsync(s, held));

        checks.Should().OnlyContain(c => c.Won, checks.Failures());
        checks.Should().OnlyContain(c => c.Value!.Status == PaymentStatus.Succeeded && c.Value.BookingStatus == BookingStatus.Confirmed);
        (await Kit.TicketAsync(ticket)).Should().Be(new InventoryCounts(10, 0, 3));
        (await Kit.LedgerAsync(ticket)).Should().Be((0, 3));
        (await Kit.ReadAsync(db => db.IssuedTickets.CountAsync(t => t.BookingId == held.BookingId))).Should().Be(3, "one ticket per place, issued once");
    }

    [SqlServerFact]
    public async Task Expiry_late_payments_and_new_bookings_colliding_never_oversell_and_leave_nobody_paid_without_a_place_or_a_refund()
    {
        // Ten places, ten people who paid just as their holds ran out, and ten newcomers wanting the
        // same places. Expiry frees the places; a late payment takes its place back only if it is
        // still free, else it is refunded; newcomers take what is free when they arrive.
        var (evt, ticket) = await Kit.TicketEventAsync(places: 10);
        var held = await PaidButUnconfirmedAsync(evt, ticket, await Kit.UsersAsync(10, "payer"));
        var newcomers = await Kit.UsersAsync(10, "newcomer");
        Host.Clock.Advance(PastTheHold);

        // 3 expiry runs, 10 late confirmations and 10 new bookings, released together.
        var race = await Kit.RaceAsync(23, async (s, i) => i switch
        {
            < 3 => (object)await ExpireAsync(s),
            < 13 => await VerifyAsync(s, held[i - 3]),
            _ => (await s.GetRequiredService<IBookingService>().CreateAsync(newcomers[i - 13],
                new CreateBookingCommand(evt, $"checkout-new-{i:0000}", [new SelectedLine(ticket, null, 1)], null), None)).Booking,
        });

        // Expiry and confirmations must not fail; newcomers may only lose for want of room.
        race.Take(13).Should().OnlyContain(r => r.Won, race.Failures());
        race.Skip(13).Where(r => !r.Won).Should().OnlyContain(r => r.Error is EventFlow.Domain.Common.Errors.DomainException, race.Failures());

        // Whatever the order, the counters equal what the bookings say, within the ten places.
        var counts = await Kit.TicketAsync(ticket);
        var (heldPlaces, confirmedPlaces) = await Kit.PlacesByStatusAsync(evt);
        counts.Reserved.Should().Be(heldPlaces);
        counts.Confirmed.Should().Be(confirmedPlaces);
        (counts.Reserved + counts.Confirmed).Should().BeLessThanOrEqualTo(10, "never oversold");
        (await Kit.LedgerAsync(ticket)).Should().Be((counts.Reserved, counts.Confirmed), "every movement recorded exactly once");
        (await Kit.ReadAsync(db => db.IssuedTickets.CountAsync(t => t.Status == IssuedTicketStatus.Valid))).Should().Be(counts.Confirmed);

        // Everyone who paid has a confirmed place, or a full refund (the booking is closed once it lands).
        var honoured = 0;
        foreach (var h in held)
        {
            var (booking, payment, refunds) = await Kit.ReadAsync(async db => (
                await db.Bookings.AsNoTracking().SingleAsync(b => b.Id == h.BookingId),
                await db.Payments.AsNoTracking().SingleAsync(p => p.Id == h.PaymentId),
                await db.Refunds.AsNoTracking().Where(r => r.PaymentId == h.PaymentId).ToListAsync()));
            if (booking.Status == BookingStatus.Confirmed)
            {
                honoured++;
                payment.Status.Should().Be(PaymentStatus.Succeeded);
                refunds.Should().BeEmpty();
            }
            else
            {
                booking.Status.Should().BeOneOf([BookingStatus.PaymentReview, BookingStatus.Cancelled], "paid too late for a place that was taken");
                refunds.Sum(r => r.Amount).Should().Be(payment.Amount, "the late money goes back in full");
                refunds.Should().NotContain(r => r.Status == RefundStatus.Failed);
            }
        }
        var newcomersIn = race.Skip(13).Count(r => r.Won);
        _output.WriteLine($"This run: {honoured} late payments honoured, {held.Count - honoured} refunded, {newcomersIn} newcomers booked.");
        (honoured + newcomersIn).Should().BeLessThanOrEqualTo(10);
    }
}
