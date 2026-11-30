using EventFlow.Domain.Common.Errors;

namespace EventFlow.Domain.Bookings;

/// <summary>A ticket type or slot's order limits, as the organizer set them.</summary>
public sealed record OrderLimit(string Name, int MinPerOrder, int MaxPerOrder);

/// <summary>Places a user already holds at an event (in bookings that are pending, confirmed or under review).</summary>
public sealed record HeldPlaces(int Total, IReadOnlyDictionary<Guid, int> ByTicketType, IReadOnlyDictionary<Guid, int> BySlot)
{
    public static readonly HeldPlaces None = new(0, new Dictionary<Guid, int>(), new Dictionary<Guid, int>());
}

/// <summary>
/// Quantity limits (FR-BKG-14, PRD §5.4 check 6). Per order: each ticket type and slot, summed over
/// the order's lines, must be within its minimum and maximum per order. Per user: one person's places
/// of a ticket type or slot, across all their active bookings, may not exceed its maximum per order (so
/// splitting a purchase into several orders gains nothing), and their places at the event may not
/// exceed the platform's cap. Violations are BOOKING_LIMIT_EXCEEDED (422), keyed by line.
/// </summary>
public static class BookingLimits
{
    public static void EnsurePerOrder(
        IReadOnlyList<PriceLine> lines, IReadOnlyDictionary<Guid, OrderLimit> tickets, IReadOnlyDictionary<Guid, OrderLimit> slots)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var errors = new Dictionary<string, string[]>();
        foreach (var (id, firstLine, quantity, limit) in Groups(lines, tickets, slots))
        {
            if (quantity < limit.MinPerOrder)
            {
                errors.TryAdd($"lines[{firstLine}].quantity", [$"{limit.Name}: book at least {limit.MinPerOrder} per order."]);
            }
            else if (quantity > limit.MaxPerOrder)
            {
                errors.TryAdd($"lines[{firstLine}].quantity", [$"{limit.Name}: book at most {limit.MaxPerOrder} per order."]);
            }
        }
        ThrowIfAny(errors);
    }

    public static void EnsurePerUser(
        IReadOnlyList<PriceLine> lines, IReadOnlyDictionary<Guid, OrderLimit> tickets, IReadOnlyDictionary<Guid, OrderLimit> slots,
        HeldPlaces held, int maxPlacesPerEvent)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(held);
        var errors = new Dictionary<string, string[]>();
        foreach (var (id, firstLine, quantity, limit) in Groups(lines, tickets, slots))
        {
            var already = (tickets.ContainsKey(id) ? held.ByTicketType : held.BySlot).GetValueOrDefault(id);
            if (already > 0 && already + quantity > limit.MaxPerOrder)
            {
                var left = Math.Max(0, limit.MaxPerOrder - already);
                errors.TryAdd($"lines[{firstLine}].quantity",
                [
                    $"{limit.Name}: at most {limit.MaxPerOrder} per person and you already have {already}" +
                    (left > 0 ? $", so you can add {left} more." : "."),
                ]);
            }
        }

        var requested = lines.Sum(l => l.Quantity);
        if (held.Total + requested > maxPlacesPerEvent)
        {
            errors.TryAdd("lines", [$"One person can hold at most {maxPlacesPerEvent} places at this event; you already have {held.Total}."]);
        }
        ThrowIfAny(errors);
    }

    /// <summary>Each ticket type and slot in the order with its total quantity and its first line.</summary>
    private static IEnumerable<(Guid Id, int FirstLine, int Quantity, OrderLimit Limit)> Groups(
        IReadOnlyList<PriceLine> lines, IReadOnlyDictionary<Guid, OrderLimit> tickets, IReadOnlyDictionary<Guid, OrderLimit> slots)
    {
        var indexed = lines.Select((line, index) => (line, index)).ToList();
        foreach (var group in indexed.Where(x => x.line.TicketTypeId is not null).GroupBy(x => x.line.TicketTypeId!.Value))
        {
            yield return (group.Key, group.First().index, group.Sum(x => x.line.Quantity), tickets[group.Key]);
        }
        foreach (var group in indexed.Where(x => x.line.EventSlotId is not null).GroupBy(x => x.line.EventSlotId!.Value))
        {
            yield return (group.Key, group.First().index, group.Sum(x => x.line.Quantity), slots[group.Key]);
        }
    }

    private static void ThrowIfAny(Dictionary<string, string[]> errors)
    {
        if (errors.Count > 0)
        {
            throw new DomainException(
                ErrorCodes.BookingLimitExceeded, "This booking is outside the quantity limits.", ErrorType.BusinessRule, errors);
        }
    }
}
