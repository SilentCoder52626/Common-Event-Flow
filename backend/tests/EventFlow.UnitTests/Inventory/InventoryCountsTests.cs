using EventFlow.Domain.Catalog;
using EventFlow.Domain.Inventory;
using FluentAssertions;

namespace EventFlow.UnitTests.Inventory;

public class InventoryCountsTests
{
    private static readonly InventoryCounts Ten = new(10, 0, 0);

    [Theory]
    [InlineData(InventoryMovement.Reserve, 3, 0)]
    [InlineData(InventoryMovement.ReleaseReservation, -3, 0)]
    [InlineData(InventoryMovement.Confirm, -3, 3)]
    [InlineData(InventoryMovement.ReleaseConfirmed, 0, -3)]
    public void Each_movement_has_a_fixed_effect(InventoryMovement movement, int reserved, int confirmed)
        => InventoryCounts.Delta(movement, 3).Should().Be((reserved, confirmed));

    [Fact]
    public void Every_movement_is_defined()
        => Enum.GetValues<InventoryMovement>().Should().AllSatisfy(m => ((Action)(() => InventoryCounts.Delta(m, 1))).Should().NotThrow());

    [Fact]
    public void A_booking_life_cycle_moves_places_from_available_to_reserved_to_confirmed_and_back()
    {
        var reserved = Ten.Apply(InventoryMovement.Reserve, 4);
        reserved.Should().Be(new InventoryCounts(10, 4, 0));
        reserved.Available.Should().Be(6, "reserved places count against availability (PRD §5)");

        var confirmed = reserved.Apply(InventoryMovement.Confirm, 4);
        confirmed.Should().Be(new InventoryCounts(10, 0, 4));
        confirmed.Available.Should().Be(6);

        confirmed.Apply(InventoryMovement.ReleaseConfirmed, 1).Available.Should().Be(7);
        reserved.Apply(InventoryMovement.ReleaseReservation, 4).Should().Be(Ten);
    }

    [Fact]
    public void The_last_places_can_be_reserved_but_not_one_more()
    {
        var almostFull = new InventoryCounts(10, 3, 5);

        almostFull.CanApply(InventoryMovement.Reserve, 2).Should().BeTrue();
        almostFull.Problem(InventoryMovement.Reserve, 3).Should().Be("Only 2 place(s) are available.");
        ((Action)(() => almostFull.Apply(InventoryMovement.Reserve, 3))).Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Counters_never_go_negative()
    {
        var counts = new InventoryCounts(10, 2, 1);

        counts.Problem(InventoryMovement.ReleaseReservation, 3).Should().Be("Only 2 place(s) are reserved.");
        counts.Problem(InventoryMovement.Confirm, 3).Should().Be("Only 2 place(s) are reserved.", "only held places can be confirmed");
        counts.Problem(InventoryMovement.ReleaseConfirmed, 2).Should().Be("Only 1 place(s) are confirmed.");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Quantities_must_be_positive(int quantity)
        => Ten.CanApply(InventoryMovement.Reserve, quantity).Should().BeFalse();

    [Fact]
    public void Units_without_a_limit_accept_any_reservation()
    {
        var unlimited = new InventoryCounts(null, 5_000, 20_000);

        unlimited.Available.Should().BeNull();
        unlimited.Apply(InventoryMovement.Reserve, 50_000).Reserved.Should().Be(55_000);
    }

    [Fact]
    public void Confirming_does_not_need_free_places()
        => new InventoryCounts(5, 5, 0).Apply(InventoryMovement.Confirm, 5).Should().Be(new InventoryCounts(5, 0, 5));

    [Fact]
    public void Entities_expose_their_counters_with_their_own_total()
    {
        var evt = TicketTypeTests.Draft(BookingModel.TicketsAndSlots);
        var ticket = TicketType.Create(evt, TicketTypeTests.Details(quantity: 50), new InventoryRules(["NPR"], null), 0);
        var slot = EventSlot.Create(evt, EventSlotTests.Details(price: null, currency: null, capacity: 25), new InventoryRules(["NPR"], null));

        ticket.Counts.Should().Be(new InventoryCounts(50, 0, 0));
        slot.Counts.Should().Be(new InventoryCounts(25, 0, 0));
        evt.Counts.Should().Be(new InventoryCounts(120, 0, 0));
    }
}
