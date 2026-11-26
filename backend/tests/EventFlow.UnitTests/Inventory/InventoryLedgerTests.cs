using EventFlow.Application.Inventory;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Inventory;
using EventFlow.Infrastructure.Persistence;
using EventFlow.UnitTests.Catalog;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace EventFlow.UnitTests.Inventory;

public sealed class InventoryLedgerTests : IAsyncDisposable
{
    private static readonly Guid Technology = Guid.Parse("0b6c1f0a-1d1e-4c51-9a01-000000000001");
    private static readonly DateTimeOffset Now = new(2027, 1, 10, 0, 0, 0, TimeSpan.Zero);
    private static readonly CancellationToken None = CancellationToken.None;

    private readonly IdentityTestHost _host = new();

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private static InventoryLedgerEntry Entry(Guid eventId, InventoryScope scope, Guid itemId, InventoryMovement movement, int quantity) =>
        InventoryLedgerEntry.Create(eventId, scope, itemId, movement, quantity, bookingId: Guid.NewGuid(), referenceId: null, Now);

    // ---- Ledger rows -------------------------------------------------------------------------

    [Fact]
    public void A_row_sets_only_the_id_that_matches_its_scope()
    {
        var eventId = Guid.NewGuid();
        var ticketId = Guid.NewGuid();
        var slotId = Guid.NewGuid();

        var ticket = Entry(eventId, InventoryScope.TicketType, ticketId, InventoryMovement.Reserve, 2);
        ticket.TicketTypeId.Should().Be(ticketId);
        ticket.EventSlotId.Should().BeNull();
        ticket.ItemId.Should().Be(ticketId);

        var slot = Entry(eventId, InventoryScope.Slot, slotId, InventoryMovement.Reserve, 2);
        (slot.TicketTypeId, slot.EventSlotId, slot.ItemId).Should().Be((null, slotId, slotId));

        var evt = Entry(eventId, InventoryScope.Event, eventId, InventoryMovement.Reserve, 2);
        (evt.TicketTypeId, evt.EventSlotId, evt.ItemId).Should().Be((null, null, eventId));
    }

    [Fact]
    public void Invalid_rows_are_refused()
    {
        var eventId = Guid.NewGuid();
        Action zero = () => Entry(eventId, InventoryScope.Event, eventId, InventoryMovement.Reserve, 0);
        Action wrongEvent = () => Entry(eventId, InventoryScope.Event, Guid.NewGuid(), InventoryMovement.Reserve, 1);
        Action unknown = () => Entry(eventId, (InventoryScope)9, eventId, InventoryMovement.Reserve, 1);
        Action longRef = () => InventoryLedgerEntry.Create(
            eventId, InventoryScope.Event, eventId, InventoryMovement.Reserve, 1, null, new string('r', 101), Now);

        zero.Should().Throw<ArgumentOutOfRangeException>();
        wrongEvent.Should().Throw<ArgumentException>();
        unknown.Should().Throw<ArgumentOutOfRangeException>();
        longRef.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Summing_the_ledger_rebuilds_each_units_counters_in_any_order()
    {
        var eventId = Guid.NewGuid();
        var ticketId = Guid.NewGuid();
        var rows = new[]
        {
            Entry(eventId, InventoryScope.TicketType, ticketId, InventoryMovement.Confirm, 3), // same transaction as the reserve
            Entry(eventId, InventoryScope.TicketType, ticketId, InventoryMovement.Reserve, 3),
            Entry(eventId, InventoryScope.TicketType, ticketId, InventoryMovement.Reserve, 2),
            Entry(eventId, InventoryScope.TicketType, ticketId, InventoryMovement.ReleaseReservation, 2),
            Entry(eventId, InventoryScope.TicketType, ticketId, InventoryMovement.ReleaseConfirmed, 1),
            Entry(eventId, InventoryScope.Event, eventId, InventoryMovement.Reserve, 4),
        };

        var sums = InventoryLedger.Sum(rows);

        sums[(InventoryScope.TicketType, ticketId)].Should().Be((0, 2));
        sums[(InventoryScope.Event, eventId)].Should().Be((4, 0));
    }

    // ---- Persistence -------------------------------------------------------------------------

    private async Task<(Event Event, TicketType Ticket, EventSlot Slot)> SeedAsync()
    {
        await _host.SeedAsync();
        var owner = (await _host.RegisterAsync()).Id;
        var view = await _host.Get<EventFlow.Application.Catalog.IOrganizerEventService>().CreateDraftAsync(
            owner, EventDraftTests.Valid(categoryId: Technology, bookingModel: BookingModel.TicketsAndSlots) with { Venue = EventLocationTests.Venue() }, None);
        var ticketView = await _host.Get<ITicketTypeService>().CreateAsync(owner, view.Id, TicketTypeTests.Details(), None);
        var slotView = await _host.Get<ISlotService>().CreateAsync(owner, view.Id, EventSlotTests.Details(price: null, currency: null), None);

        var db = _host.Get<AppDbContext>();
        return (await db.Events.SingleAsync(e => e.Id == view.Id),
                await db.TicketTypes.SingleAsync(t => t.Id == ticketView.Id),
                await db.EventSlots.SingleAsync(s => s.Id == slotView.Id));
    }

    /// <summary>Stands in for the atomic SQL counter update of Phase 3.7 (the InMemory provider has no raw SQL).</summary>
    private static void SetCounters(AppDbContext db, object entity, int reserved, int confirmed)
    {
        db.Entry(entity).Property("ReservedQuantity").CurrentValue = reserved;
        db.Entry(entity).Property("ConfirmedQuantity").CurrentValue = confirmed;
    }

    private Task<IReadOnlyList<InventoryMismatch>> CheckAsync(Guid eventId) =>
        _host.Get<IInventoryReconciliation>().CheckEventAsync(eventId, None);

    [Fact]
    public async Task New_inventory_starts_empty_and_consistent()
    {
        var (evt, ticket, slot) = await SeedAsync();

        (evt.Counts, ticket.Counts, slot.Counts).Should().Be((new InventoryCounts(120, 0, 0), new InventoryCounts(50, 0, 0), new InventoryCounts(25, 0, 0)));
        (await CheckAsync(evt.Id)).Should().BeEmpty();
    }

    [Fact]
    public async Task Counters_that_match_the_ledger_reconcile()
    {
        var (evt, ticket, slot) = await SeedAsync();
        var db = _host.Get<AppDbContext>();
        db.InventoryLedger.AddRange(
            Entry(evt.Id, InventoryScope.Event, evt.Id, InventoryMovement.Reserve, 3),
            Entry(evt.Id, InventoryScope.TicketType, ticket.Id, InventoryMovement.Reserve, 3),
            Entry(evt.Id, InventoryScope.Slot, slot.Id, InventoryMovement.Reserve, 3),
            Entry(evt.Id, InventoryScope.Event, evt.Id, InventoryMovement.Confirm, 2),
            Entry(evt.Id, InventoryScope.TicketType, ticket.Id, InventoryMovement.Confirm, 2),
            Entry(evt.Id, InventoryScope.Slot, slot.Id, InventoryMovement.Confirm, 2));
        SetCounters(db, evt, 1, 2);
        SetCounters(db, ticket, 1, 2);
        SetCounters(db, slot, 1, 2);
        await db.SaveChangesAsync();

        (await CheckAsync(evt.Id)).Should().BeEmpty();
    }

    [Fact]
    public async Task Drift_between_counters_and_ledger_is_reported_per_unit()
    {
        var (evt, ticket, slot) = await SeedAsync();
        var db = _host.Get<AppDbContext>();
        db.InventoryLedger.Add(Entry(evt.Id, InventoryScope.TicketType, ticket.Id, InventoryMovement.Reserve, 2));
        SetCounters(db, slot, 1, 0); // counter moved without a ledger row
        await db.SaveChangesAsync();

        var mismatches = await CheckAsync(evt.Id);

        mismatches.Should().BeEquivalentTo(new[]
        {
            new InventoryMismatch(InventoryScope.TicketType, ticket.Id, 0, 0, 2, 0),
            new InventoryMismatch(InventoryScope.Slot, slot.Id, 1, 0, 0, 0),
        });
    }

    [Fact]
    public async Task Unknown_events_have_nothing_to_reconcile()
        => (await CheckAsync(Guid.NewGuid())).Should().BeEmpty();

    [Fact]
    public async Task Ledger_rows_cannot_be_changed_or_deleted()
    {
        var (evt, _, _) = await SeedAsync();
        var db = _host.Get<AppDbContext>();
        var row = Entry(evt.Id, InventoryScope.Event, evt.Id, InventoryMovement.Reserve, 1);
        db.InventoryLedger.Add(row);
        await db.SaveChangesAsync();

        db.Entry(row).Property(r => r.Quantity).CurrentValue = 5;
        (await ((Func<Task>)(() => db.SaveChangesAsync())).Should().ThrowAsync<InvalidOperationException>())
            .Which.Message.Should().Contain("InventoryLedgerEntry records are append-only");

        db.Entry(row).State = EntityState.Unchanged;
        db.InventoryLedger.Remove(row);
        await ((Func<Task>)(() => db.SaveChangesAsync())).Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task Editing_a_ticket_leaves_its_counters_alone()
    {
        var (evt, ticket, _) = await SeedAsync();
        var db = _host.Get<AppDbContext>();
        SetCounters(db, ticket, 4, 6);
        await db.SaveChangesAsync();
        var owner = evt.OrganizerUserId;
        var version = ticket.ConcurrencyStamp.ToString("N");
        db.ChangeTracker.Clear();

        var updated = await _host.Get<ITicketTypeService>().UpdateAsync(
            owner, evt.Id, ticket.Id, TicketTypeTests.Details(price: 650m), version, None);

        updated.Inventory.Should().Be(new InventoryCountsView(4, 6, 40));
    }
}
