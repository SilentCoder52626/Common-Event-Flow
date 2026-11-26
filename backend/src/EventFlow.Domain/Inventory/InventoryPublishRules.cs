using System.Globalization;
using EventFlow.Domain.Catalog;

namespace EventFlow.Domain.Inventory;

/// <summary>
/// What the event's tickets and slots must satisfy before it can go public (PRD §5.5, FR-TKT-05,
/// FR-SLT-07). Each problem is a sentence the organizer can act on. Most rules are already enforced
/// when a ticket or slot is saved; these catch what can drift afterwards (the booking model or the
/// event's dates or capacity changed later) and what only makes sense across all items.
/// </summary>
public static class InventoryPublishRules
{
    public static IReadOnlyList<string> Problems(Event evt, IReadOnlyCollection<TicketType> tickets, IReadOnlyCollection<EventSlot> slots)
    {
        ArgumentNullException.ThrowIfNull(evt);
        ArgumentNullException.ThrowIfNull(tickets);
        ArgumentNullException.ThrowIfNull(slots);

        var mine = tickets.Where(t => t.EventId == evt.Id).OrderBy(t => t.SortOrder).ToList();
        var mySlots = slots.Where(s => s.EventId == evt.Id).OrderBy(s => s.StartsAtUtc).ToList();
        var liveSlots = mySlots.Where(s => s.Status != SlotStatus.Cancelled).ToList();
        var usesTickets = evt.BookingModel != BookingModel.SlotsOnly;
        var usesSlots = evt.BookingModel != BookingModel.TicketsOnly;
        var problems = new List<string>();

        // ---- The inventory matches the booking model -------------------------------------------
        if (usesTickets && !mine.Any(t => t.Status == TicketStatus.Active))
        {
            problems.Add("Add at least one ticket type that is on sale (status Active).");
        }
        if (!usesTickets && mine.Count > 0)
        {
            problems.Add($"This event is booked by time slot only, but it has {Count(mine.Count, "ticket type")}. Delete them or change the booking model.");
        }
        if (usesSlots && !mySlots.Any(s => s.Status == SlotStatus.Open))
        {
            problems.Add("Add at least one open time slot.");
        }
        if (!usesSlots && mySlots.Count > 0)
        {
            problems.Add($"This event is booked by ticket only, but it has {Count(mySlots.Count, "time slot")}. Delete them or change the booking model.");
        }

        // ---- Slot prices follow the booking model (FR-SLT-03) ------------------------------------
        foreach (var slot in liveSlots)
        {
            if (evt.BookingModel == BookingModel.SlotsOnly && slot.Price is null)
            {
                problems.Add($"Time slot \"{slot.Name}\" has no price. Edit it and set one (0 for free).");
            }
            else if (evt.BookingModel == BookingModel.TicketsAndSlots && slot.Price is not null)
            {
                problems.Add($"Time slot \"{slot.Name}\" has its own price, but here the ticket sets the price. Edit the slot and clear its price.");
            }
        }

        // ---- Times still fit the event (its dates may have moved) --------------------------------
        foreach (var slot in liveSlots.Where(s => usesSlots && (s.StartsAtUtc < evt.StartsAtUtc || s.EndsAtUtc > evt.EndsAtUtc)))
        {
            problems.Add($"Time slot \"{slot.Name}\" is outside the event's start and end times. Edit the slot or the event's dates.");
        }
        foreach (var ticket in mine.Where(t => usesTickets && t.Status != TicketStatus.Inactive
                     && (t.SalesEndAtUtc > evt.EndsAtUtc || t.SalesStartAtUtc >= evt.EndsAtUtc)))
        {
            problems.Add($"Sales of ticket \"{ticket.Name}\" are set to run after the event ends. Edit its sale dates.");
        }

        // ---- One currency per event --------------------------------------------------------------
        var currencies = mine.Select(t => t.CurrencyCode)
            .Concat(liveSlots.Select(s => s.CurrencyCode).OfType<string>())
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        if (currencies.Count > 1)
        {
            problems.Add($"Tickets and time slots use different currencies ({string.Join(", ", currencies)}). Use one currency.");
        }

        // ---- Allocations fit the event's capacity (PRD §5.5) ---------------------------------------
        if (evt.Capacity is { } capacity)
        {
            if (!CapacityCalculator.EventCapacityApplies(evt.BookingModel, evt.SlotCapacityPolicy, capacity))
            {
                problems.Add("With independent sessions each time slot has its own capacity. Clear the event's overall capacity.");
            }
            else
            {
                // Retired tickets and cancelled slots no longer sell, but places already held still count.
                if (usesTickets)
                {
                    var allocated = mine.Sum(t => t.Status == TicketStatus.Inactive ? t.Counts.Held : t.AllocatedQuantity);
                    if (allocated > capacity)
                    {
                        problems.Add(
                            $"Ticket allocations add up to {N(allocated)} places, more than the event's capacity of {N(capacity)}. " +
                            "Reduce them or raise the capacity.");
                    }
                }
                if (usesSlots && evt.SlotCapacityPolicy == SlotCapacityPolicy.SharedEventCapacity)
                {
                    var slotPlaces = mySlots.Sum(s => s.Status == SlotStatus.Cancelled ? s.Counts.Held : s.Capacity);
                    if (slotPlaces > capacity)
                    {
                        problems.Add(
                            $"Time slots add up to {N(slotPlaces)} places, more than the event's capacity of {N(capacity)}. " +
                            "With shared event capacity the slots divide the event's places: reduce them, raise the capacity, " +
                            "or make the sessions independent.");
                    }
                }
            }
        }

        return problems;
    }

    private static string N(int value) => value.ToString("N0", CultureInfo.InvariantCulture);

    private static string Count(int n, string noun) => n == 1 ? $"1 {noun}" : $"{N(n)} {noun}s";
}
