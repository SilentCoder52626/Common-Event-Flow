using EventFlow.Domain.Catalog;
using EventFlow.Domain.Inventory;

namespace EventFlow.UnitTests.Inventory;

/// <summary>Publish contexts for tests that are not about the inventory rules.</summary>
internal static class PublishTestData
{
    private static readonly InventoryRules Npr = new(["NPR"], null);

    /// <summary>
    /// A context with the smallest valid inventory for the event's booking model (one ticket and/or
    /// one slot). Final events get none: publishing them fails on the status before inventory matters.
    /// </summary>
    public static PublishContext Ready(Event e, bool organizerHasProfile = true, bool categoryIsActive = true)
    {
        if (EventStatusRules.IsFinal(e.Status))
        {
            return new(organizerHasProfile, categoryIsActive, [], []);
        }

        var tickets = e.BookingModel == BookingModel.SlotsOnly
            ? []
            : new[] { TicketType.Create(e, TicketTypeTests.Details(quantity: Math.Min(50, e.Capacity ?? 50)), Npr, 0) };
        var slots = e.BookingModel == BookingModel.TicketsOnly
            ? []
            : new[]
            {
                EventSlot.Create(e, e.BookingModel == BookingModel.SlotsOnly
                    ? EventSlotTests.Details(capacity: Math.Min(25, e.Capacity ?? 25))
                    : EventSlotTests.Details(capacity: Math.Min(25, e.Capacity ?? 25), price: null, currency: null), Npr),
            };
        return new(organizerHasProfile, categoryIsActive, tickets, slots);
    }

    public static PublishContext With(IReadOnlyCollection<TicketType>? tickets = null, IReadOnlyCollection<EventSlot>? slots = null) =>
        new(true, true, tickets ?? [], slots ?? []);
}

/// <summary>Sets counters directly, standing in for bookings (only SQL changes them in production).</summary>
internal static class TestInventory
{
    public static void Hold(object item, int reserved, int confirmed)
    {
        item.GetType().GetProperty("ReservedQuantity")!.SetValue(item, reserved);
        item.GetType().GetProperty("ConfirmedQuantity")!.SetValue(item, confirmed);
    }
}
