using EventFlow.Domain.Bookings;
using EventFlow.Domain.Common.Errors;
using FluentAssertions;

namespace EventFlow.UnitTests.Bookings;

public class BookingLimitsTests
{
    private static readonly Guid Pass = Guid.NewGuid();
    private static readonly Guid WorkshopA = Guid.NewGuid();
    private static readonly Guid WorkshopB = Guid.NewGuid();

    private static readonly Dictionary<Guid, OrderLimit> Tickets = new() { [Pass] = new OrderLimit("Conference pass", 2, 5) };

    private static readonly Dictionary<Guid, OrderLimit> Slots = new()
    {
        [WorkshopA] = new OrderLimit("Workshop A", 1, 3),
        [WorkshopB] = new OrderLimit("Workshop B", 1, 3),
    };

    private static PriceLine Line(Guid? ticket, Guid? slot, int quantity) => new(ticket, slot, "x", 100m, quantity);

    private static Dictionary<string, string[]> ErrorsOf(Action act)
    {
        var error = act.Should().Throw<DomainException>().Which;
        error.Code.Should().Be(ErrorCodes.BookingLimitExceeded);
        error.Type.Should().Be(ErrorType.BusinessRule);
        return error.Errors.ToDictionary(e => e.Key, e => e.Value);
    }

    [Fact]
    public void Quantities_within_every_limit_pass()
    {
        var act = () => BookingLimits.EnsurePerOrder([Line(Pass, WorkshopA, 2), Line(Pass, WorkshopB, 3)], Tickets, Slots);

        act.Should().NotThrow();
    }

    [Fact]
    public void A_ticket_is_counted_over_all_its_lines_and_reported_on_the_first()
    {
        // 3 + 3 passes = 6, more than 5 per order, though each line alone is fine.
        var errors = ErrorsOf(() => BookingLimits.EnsurePerOrder([Line(Pass, WorkshopA, 3), Line(Pass, WorkshopB, 3)], Tickets, Slots));

        errors.Keys.Should().Equal("lines[0].quantity");
        errors["lines[0].quantity"].Should().Equal("Conference pass: book at most 5 per order.");
    }

    [Fact]
    public void Below_the_minimum_and_slot_limits_are_reported_per_line()
    {
        var errors = ErrorsOf(() => BookingLimits.EnsurePerOrder([Line(Pass, WorkshopA, 1), Line(null, WorkshopB, 4)],
            Tickets, Slots));

        errors["lines[0].quantity"].Should().Equal("Conference pass: book at least 2 per order.");
        errors["lines[1].quantity"].Should().Equal("Workshop B: book at most 3 per order.");
    }

    [Fact]
    public void A_person_cannot_get_around_the_maximum_with_several_orders()
    {
        var held = new HeldPlaces(3, new Dictionary<Guid, int> { [Pass] = 3 }, new Dictionary<Guid, int>());

        ErrorsOf(() => BookingLimits.EnsurePerUser([Line(Pass, null, 3)], Tickets, Slots, held, 100))["lines[0].quantity"]
            .Should().Equal("Conference pass: at most 5 per person and you already have 3, so you can add 2 more.");
        ((Action)(() => BookingLimits.EnsurePerUser([Line(Pass, null, 2)], Tickets, Slots, held, 100))).Should().NotThrow();

        var full = new HeldPlaces(5, new Dictionary<Guid, int> { [Pass] = 5 }, new Dictionary<Guid, int>());
        ErrorsOf(() => BookingLimits.EnsurePerUser([Line(Pass, null, 2)], Tickets, Slots, full, 100))["lines[0].quantity"]
            .Should().Equal("Conference pass: at most 5 per person and you already have 5.");
    }

    [Fact]
    public void Places_held_elsewhere_count_only_for_their_own_ticket_or_slot()
    {
        var held = new HeldPlaces(3, new Dictionary<Guid, int>(), new Dictionary<Guid, int> { [WorkshopA] = 3 });

        ((Action)(() => BookingLimits.EnsurePerUser([Line(Pass, WorkshopB, 3)], Tickets, Slots, held, 100))).Should().NotThrow();
        ErrorsOf(() => BookingLimits.EnsurePerUser([Line(Pass, WorkshopA, 2)], Tickets, Slots, held, 100)).Should().ContainKey("lines[0].quantity");
    }

    [Fact]
    public void The_platform_caps_one_persons_places_at_an_event()
    {
        var held = new HeldPlaces(8, new Dictionary<Guid, int>(), new Dictionary<Guid, int>());

        ErrorsOf(() => BookingLimits.EnsurePerUser([Line(Pass, null, 3)], Tickets, Slots, held, 10))["lines"]
            .Should().Equal("One person can hold at most 10 places at this event; you already have 8.");
        ((Action)(() => BookingLimits.EnsurePerUser([Line(Pass, null, 2)], Tickets, Slots, held, 10))).Should().NotThrow();
    }
}
