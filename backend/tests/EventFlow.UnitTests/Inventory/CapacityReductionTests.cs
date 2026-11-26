using EventFlow.Application.Inventory;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Inventory;
using EventFlow.Infrastructure.Persistence;
using EventFlow.UnitTests.Catalog;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace EventFlow.UnitTests.Inventory;

public sealed class CapacityReductionTests : IAsyncDisposable
{
    private static readonly DateTimeOffset Now = new(2027, 1, 10, 0, 0, 0, TimeSpan.Zero);
    private static readonly InventoryRules Npr = new(["NPR"], null);
    private static readonly Guid Technology = Guid.Parse("0b6c1f0a-1d1e-4c51-9a01-000000000001");

    private readonly IdentityTestHost _host = new();

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private static DomainException TooLow(Action act)
    {
        var error = act.Should().Throw<DomainException>().Which;
        error.Code.Should().Be(ErrorCodes.CapacityBelowBooked);
        error.Type.Should().Be(ErrorType.Conflict);
        return error;
    }

    private static void ChangeCapacity(Event e, int? capacity) =>
        e.UpdateDetails(EventDraftTests.Valid(categoryId: e.CategoryId, capacity: capacity, bookingModel: e.BookingModel), Now);

    // ---- Tickets -------------------------------------------------------------------------------

    [Fact]
    public void A_ticket_can_shrink_to_exactly_what_is_held_but_not_below()
    {
        var evt = TicketTypeTests.Draft();
        var ticket = TicketType.Create(evt, TicketTypeTests.Details(quantity: 50), Npr, 0);
        TestInventory.Hold(ticket, reserved: 10, confirmed: 20);

        ticket.Update(evt, TicketTypeTests.Details(quantity: 30), Npr);
        ticket.AllocatedQuantity.Should().Be(30, "sold out, but every booking still fits");

        var error = TooLow(() => ticket.Update(evt, TicketTypeTests.Details(quantity: 29, price: 999m), Npr));
        error.Message.Should().Be("30 place(s) of this ticket are already booked or held, so its capacity cannot go below 30.");
        error.Errors["allocatedQuantity"].Should().Equal("At least 30: that many places are already booked or held.");
        (ticket.AllocatedQuantity, ticket.Price).Should().Be((30, 500m), "a refused edit changes nothing");
    }

    [Fact]
    public void A_ticket_can_always_grow_or_change_other_fields()
    {
        var evt = TicketTypeTests.Draft();
        var ticket = TicketType.Create(evt, TicketTypeTests.Details(quantity: 50), Npr, 0);
        TestInventory.Hold(ticket, 0, 50);

        ticket.Update(evt, TicketTypeTests.Details(quantity: 80, price: 650m), Npr);

        (ticket.AllocatedQuantity, ticket.Price).Should().Be((80, 650m));
    }

    [Fact]
    public void Invalid_fields_are_reported_before_the_capacity_rule()
    {
        var evt = TicketTypeTests.Draft();
        var ticket = TicketType.Create(evt, TicketTypeTests.Details(quantity: 50), Npr, 0);
        TestInventory.Hold(ticket, 0, 40);

        ((Action)(() => ticket.Update(evt, TicketTypeTests.Details(name: "X", quantity: 10), Npr)))
            .Should().Throw<DomainException>().Which.Code.Should().Be(ErrorCodes.ValidationFailed);
    }

    // ---- Slots ---------------------------------------------------------------------------------

    [Fact]
    public void A_slot_cannot_shrink_below_its_bookings()
    {
        var evt = TicketTypeTests.Draft(BookingModel.SlotsOnly);
        var slot = EventSlot.Create(evt, EventSlotTests.Details(capacity: 25), Npr);
        TestInventory.Hold(slot, 3, 12);

        TooLow(() => slot.Update(evt, EventSlotTests.Details(capacity: 14), Npr)).Errors.Should().ContainKey("capacity")
            .WhoseValue.Should().Equal("At least 15: that many places are already booked or held.");
        slot.Update(evt, EventSlotTests.Details(capacity: 15), Npr);
        slot.Capacity.Should().Be(15);
    }

    // ---- The event ------------------------------------------------------------------------------

    [Fact]
    public void The_event_capacity_cannot_go_below_its_attendees()
    {
        var evt = TicketTypeTests.Draft();
        TestInventory.Hold(evt, 5, 75);

        TooLow(() => ChangeCapacity(evt, 79)).Message.Should().Contain("of the event");
        evt.Capacity.Should().Be(120);

        ChangeCapacity(evt, 80);
        evt.Capacity.Should().Be(80);
    }

    [Fact]
    public void Removing_the_limit_is_always_allowed()
    {
        var evt = TicketTypeTests.Draft();
        TestInventory.Hold(evt, 0, 120);

        ChangeCapacity(evt, null);

        evt.Capacity.Should().BeNull();
    }

    [Fact]
    public void A_limit_added_later_must_cover_the_places_already_taken()
    {
        var evt = Event.CreateDraft(Guid.NewGuid(), EventDraftTests.Valid(capacity: null) with { Venue = EventLocationTests.Venue() }, Now);
        TestInventory.Hold(evt, 0, 150); // counted even without a limit (see CapacityCalculator.UsesEventCounter)

        TooLow(() => ChangeCapacity(evt, 100));
        ChangeCapacity(evt, 150);
        evt.Capacity.Should().Be(150);
    }

    // ---- Through the services ---------------------------------------------------------------------

    [Fact]
    public async Task The_ticket_service_refuses_a_cut_below_bookings_and_keeps_the_ticket()
    {
        await _host.SeedAsync();
        var owner = (await _host.RegisterAsync()).Id;
        var e = await _host.Get<EventFlow.Application.Catalog.IOrganizerEventService>().CreateDraftAsync(
            owner, EventDraftTests.Valid(categoryId: Technology) with { Venue = EventLocationTests.Venue() }, CancellationToken.None);
        var tickets = _host.Get<ITicketTypeService>();
        var created = await tickets.CreateAsync(owner, e.Id, TicketTypeTests.Details(quantity: 50), CancellationToken.None);
        var db = _host.Get<AppDbContext>();
        TestInventory.Hold(await db.TicketTypes.SingleAsync(t => t.Id == created.Id), 0, 40);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        // Saving the counters through EF renews the version (production changes them with SQL, which does not).
        var version = (await tickets.ListAsync(owner, e.Id, CancellationToken.None)).Single().Version;

        var act = () => tickets.UpdateAsync(owner, e.Id, created.Id, TicketTypeTests.Details(quantity: 39), version, CancellationToken.None);

        (await act.Should().ThrowAsync<DomainException>()).Which.Code.Should().Be(ErrorCodes.CapacityBelowBooked);
        (await tickets.ListAsync(owner, e.Id, CancellationToken.None)).Single().AllocatedQuantity.Should().Be(50);
        (await db.AuditLog.AsNoTracking().CountAsync(a => a.Action == Application.Common.AuditActions.TicketUpdated)).Should().Be(0);
    }

    // ---- Database backstop ------------------------------------------------------------------------

    [Theory]
    [InlineData("CK_TicketTypes_NoOversell", "allocatedQuantity", "this ticket")]
    [InlineData("CK_EventSlots_NoOversell", "capacity", "this time slot")]
    [InlineData("CK_Events_NoOversell", "capacity", "the event")]
    public void A_race_caught_by_the_database_becomes_the_same_409(string constraint, string field, string what)
    {
        var sqlError = new InvalidOperationException(
            $"The UPDATE statement conflicted with the CHECK constraint \"{constraint}\". The conflict occurred in database \"EventFlow\".");

        var translated = EventFlow.Infrastructure.Inventory.InventoryConstraintViolation.Translate(new DbUpdateException("save failed", sqlError));

        translated!.Code.Should().Be(ErrorCodes.CapacityBelowBooked);
        translated.Type.Should().Be(ErrorType.Conflict);
        translated.Message.Should().Contain(what);
        translated.Errors.Should().ContainKey(field);
    }

    [Fact]
    public void Other_database_errors_are_left_alone()
    {
        EventFlow.Infrastructure.Inventory.InventoryConstraintViolation.Translate(
            new DbUpdateException("save failed", new InvalidOperationException("Cannot insert duplicate key row"))).Should().BeNull();
        EventFlow.Infrastructure.Inventory.InventoryConstraintViolation.Translate(new DbUpdateException("save failed")).Should().BeNull();
    }
}
