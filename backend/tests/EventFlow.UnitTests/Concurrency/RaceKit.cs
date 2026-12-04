using EventFlow.Application.Catalog;
using EventFlow.Application.Inventory;
using EventFlow.Application.Organizers;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Identity;
using EventFlow.Domain.Inventory;
using EventFlow.Domain.Organizers;
using EventFlow.Infrastructure.Identity;
using EventFlow.Infrastructure.Persistence;
using EventFlow.UnitTests.Catalog;
using EventFlow.UnitTests.Inventory;
using EventFlow.UnitTests.TestDoubles;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EventFlow.UnitTests.Concurrency;

/// <summary>Setup, racing and bookkeeping checks shared by the SQL Server concurrency tests.</summary>
internal sealed class RaceKit
{
    private static readonly Guid Technology = Guid.Parse("0b6c1f0a-1d1e-4c51-9a01-000000000001");
    private static readonly CancellationToken None = CancellationToken.None;
    private readonly IdentityTestHost _host;
    private Guid _organizer;

    public RaceKit(IdentityTestHost host) => _host = host;

    /// <summary>A published event with one ticket type; the event's capacity is the ticket's quantity.</summary>
    public async Task<(Guid EventId, Guid TicketId)> TicketEventAsync(int places, decimal price = 500m, int? maxPerOrder = null)
    {
        var evt = await DraftAsync(EventDraftTests.Valid(categoryId: Technology, capacity: places) with { Venue = EventLocationTests.Venue() });
        var ticket = await _host.Get<ITicketTypeService>().CreateAsync(
            _organizer, evt, TicketTypeTests.Details("General", price: price, quantity: places, max: maxPerOrder), None);
        await _host.Get<IOrganizerEventService>().PublishAsync(_organizer, evt, None);
        return (evt, ticket.Id);
    }

    /// <summary>A published tickets-and-sessions event: one ticket type and two sessions, each taken with the ticket.</summary>
    public async Task<(Guid EventId, Guid TicketId, Guid SlotA, Guid SlotB)> SessionEventAsync(int tickets, int perSession)
    {
        var evt = await DraftAsync(EventDraftTests.Valid(
                categoryId: Technology, capacity: tickets, bookingModel: BookingModel.TicketsAndSlots, slotPolicy: SlotCapacityPolicy.IndependentSessions)
            with
        { Venue = EventLocationTests.Venue() });
        var ticket = await _host.Get<ITicketTypeService>().CreateAsync(_organizer, evt, TicketTypeTests.Details("Pass", price: 500m, quantity: tickets), None);
        var slots = _host.Get<ISlotService>();
        var a = await slots.CreateAsync(_organizer, evt, EventSlotTests.Details("First half", 18, 19, capacity: perSession, price: null, currency: null), None);
        var b = await slots.CreateAsync(_organizer, evt, EventSlotTests.Details("Second half", 19, 21, capacity: perSession, price: null, currency: null), None);
        await _host.Get<IOrganizerEventService>().PublishAsync(_organizer, evt, None);
        return (evt, ticket.Id, a.Id, b.Id);
    }

    private async Task<Guid> DraftAsync(EventDraftDetails details)
    {
        if (_organizer == Guid.Empty)
        {
            _organizer = (await UsersAsync(1, "organizer"))[0];
            await _host.Get<IOrganizerProfileService>().CreateAsync(
                _organizer, new OrganizerProfileDetails("KTM Tech Circle", null, null, null, null, null, null), None);
        }
        return (await _host.Get<IOrganizerEventService>().CreateDraftAsync(_organizer, details, None)).Id;
    }

    /// <summary>Active, verified accounts (no password: nobody signs in here, and hashing would only slow the setup).</summary>
    public async Task<List<Guid>> UsersAsync(int count, string prefix)
    {
        var ids = new List<Guid>();
        var users = _host.Get<UserManager<ApplicationUser>>();
        for (var i = 0; i < count; i++)
        {
            var email = $"{prefix}{i}-{Guid.NewGuid():N}@example.com";
            var user = new ApplicationUser { UserName = email, Email = email, Name = $"{prefix} {i}", EmailConfirmed = true, Status = UserStatus.Active };
            var result = await users.CreateAsync(user);
            if (!result.Succeeded)
            {
                throw new InvalidOperationException(string.Join("; ", result.Errors.Select(e => e.Description)));
            }
            ids.Add(user.Id);
        }
        return ids;
    }

    /// <summary>
    /// Runs every worker at the same moment, each in its own scope (its own request, DbContext and
    /// connection), and returns what each produced or threw.
    /// </summary>
    public async Task<Attempt<T>[]> RaceAsync<T>(int workers, Func<IServiceProvider, int, Task<T>> work)
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var runs = Enumerable.Range(0, workers).Select(i => Task.Run(async () =>
        {
            await using var scope = _host.NewScope();
            await gate.Task;
            try
            {
                return new Attempt<T>(await work(scope.ServiceProvider, i), null);
            }
#pragma warning disable CA1031 // A race's losers are expected to throw; each outcome is checked by the test.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                return new Attempt<T>(default, ex);
            }
        })).ToList();
        await Task.Delay(50); // let every worker reach the gate
        gate.SetResult();
        return await Task.WhenAll(runs);
    }

    /// <summary>A fresh read, as the next request would see it.</summary>
    public async Task<T> ReadAsync<T>(Func<AppDbContext, Task<T>> read)
    {
        await using var scope = _host.NewScope();
        return await read(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    public Task<InventoryCounts> TicketAsync(Guid ticketId) =>
        ReadAsync(async db => (await db.TicketTypes.AsNoTracking().SingleAsync(t => t.Id == ticketId)).Counts);

    public Task<InventoryCounts> SlotAsync(Guid slotId) =>
        ReadAsync(async db => (await db.EventSlots.AsNoTracking().SingleAsync(s => s.Id == slotId)).Counts);

    /// <summary>Places held and confirmed by the event's bookings, as their statuses say.</summary>
    public Task<(int Held, int Confirmed)> PlacesByStatusAsync(Guid eventId) =>
        ReadAsync(async db =>
        {
            // Places is counted from the items, so they are loaded with the bookings.
            var bookings = await db.Bookings.AsNoTracking().Include(b => b.Items).Where(b => b.EventId == eventId).ToListAsync();
            return (bookings.Where(b => b.Status == BookingStatus.PendingPayment).Sum(b => b.Places),
                bookings.Where(b => b.Status == BookingStatus.Confirmed).Sum(b => b.Places));
        });

    /// <summary>
    /// The ticket's counters replayed from its ledger: every movement recorded exactly once means the
    /// replay lands on the stored counters.
    /// </summary>
    public Task<(int Reserved, int Confirmed)> LedgerAsync(Guid ticketId) =>
        ReadAsync(async db =>
        {
            var moves = await db.InventoryLedger.AsNoTracking()
                .Where(l => l.Scope == InventoryScope.TicketType && l.TicketTypeId == ticketId)
                .Select(l => new { l.Movement, l.Quantity }).ToListAsync();
            int Sum(InventoryMovement m) => moves.Where(x => x.Movement == m).Sum(x => x.Quantity);
            return (Sum(InventoryMovement.Reserve) - Sum(InventoryMovement.ReleaseReservation) - Sum(InventoryMovement.Confirm),
                Sum(InventoryMovement.Confirm) - Sum(InventoryMovement.ReleaseConfirmed));
        });
}

/// <summary>One worker's result: a value, or what it threw.</summary>
internal sealed record Attempt<T>(T? Value, Exception? Error)
{
    public bool Won => Error is null;
}

internal static class Attempts
{
    /// <summary>The distinct failures, for assertion messages: "TICKET_SOLD_OUT x35; ...".</summary>
    public static string Failures<T>(this IEnumerable<Attempt<T>> attempts) =>
        string.Join("; ", attempts.Where(a => !a.Won)
            .GroupBy(a => a.Error is EventFlow.Domain.Common.Errors.DomainException d
                ? $"{d.Code}: {d.Message} {string.Join(" ", d.Errors.Select(e => $"[{e.Key}: {string.Join(" ", e.Value)}]"))}"
                : $"{a.Error!.GetType().Name}: {a.Error.Message}")
            .Select(g => $"{g.Key} x{g.Count()}"));
}
