using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common.Errors;

namespace EventFlow.Domain.Inventory;

/// <summary>
/// One line of a booking request: what is booked and for how many attendees. Ticket-only events
/// name a ticket, slot-only events a slot, ticket-and-slot events one of each (open decision 10).
/// </summary>
public sealed record CapacityLine(Guid? TicketTypeId, Guid? SlotId, int Quantity);

/// <summary>Places a booking needs from one inventory unit (summed over its lines).</summary>
public readonly record struct InventoryDemand(InventoryScope Scope, Guid ItemId, int Quantity);

/// <summary>A unit that cannot supply what was asked; <see cref="Available"/> may be 0.</summary>
public sealed record InventoryShortfall(InventoryScope Scope, Guid ItemId, int Requested, int Available);

/// <summary>The event's inventory as read at one moment: configuration plus live counters.</summary>
public sealed record InventorySnapshot(
    Guid EventId,
    BookingModel BookingModel,
    SlotCapacityPolicy SlotCapacityPolicy,
    InventoryCounts Event,
    IReadOnlyDictionary<Guid, InventoryCounts> Tickets,
    IReadOnlyDictionary<Guid, InventoryCounts> Slots)
{
    public static InventorySnapshot From(Event evt, IEnumerable<TicketType> tickets, IEnumerable<EventSlot> slots)
    {
        ArgumentNullException.ThrowIfNull(evt);
        ArgumentNullException.ThrowIfNull(tickets);
        ArgumentNullException.ThrowIfNull(slots);
        return new(
            evt.Id, evt.BookingModel, evt.SlotCapacityPolicy, evt.Counts,
            tickets.Where(t => t.EventId == evt.Id).ToDictionary(t => t.Id, t => t.Counts),
            slots.Where(s => s.EventId == evt.Id).ToDictionary(s => s.Id, s => s.Counts));
    }
}

/// <summary>What a booking would take from each unit, and which units cannot supply it.</summary>
public sealed record CapacityPlan(IReadOnlyList<InventoryDemand> Demands, IReadOnlyList<InventoryShortfall> Shortfalls)
{
    public bool IsSatisfiable => Shortfalls.Count == 0;
}

/// <summary>
/// Decides which inventory counters a booking uses and whether they have room (PRD §5.4, §5.5,
/// FR-TKT-05, FR-SLT-07). Pure: no database, no clock. Availability rules that are not about
/// capacity (sale windows, status, per-order and per-user limits) are checked by booking validation.
/// </summary>
public static class CapacityCalculator
{
    public const int MaxLines = 20;

    /// <summary>
    /// Whether bookings move the event's own counter: always, except for slot-only events whose
    /// sessions are independent (there, attendance is per session). Counted even without a limit,
    /// so an overall capacity added later is checked against the real number of places taken.
    /// </summary>
    public static bool UsesEventCounter(BookingModel model, SlotCapacityPolicy policy) =>
        !(model == BookingModel.SlotsOnly && policy == SlotCapacityPolicy.IndependentSessions);

    /// <summary>Whether the event's overall capacity limits bookings: it uses the counter and has a limit.</summary>
    public static bool EventCapacityApplies(BookingModel model, SlotCapacityPolicy policy, int? eventCapacity) =>
        eventCapacity is not null && UsesEventCounter(model, policy);

    public static bool EventCapacityApplies(InventorySnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return EventCapacityApplies(snapshot.BookingModel, snapshot.SlotCapacityPolicy, snapshot.Event.Total);
    }

    /// <summary>
    /// The places each unit must supply, summed per unit and ordered event → tickets → slots, then
    /// by id, so every reservation locks rows in the same order (no deadlocks). A ticket-and-slot
    /// line counts against the event once, never once for the ticket and again for the slot.
    /// Throws VALIDATION_FAILED (fields <c>lines[i].…</c>) if a line does not fit the event.
    /// </summary>
    public static IReadOnlyList<InventoryDemand> Demands(InventorySnapshot snapshot, IReadOnlyList<CapacityLine> lines)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(lines);
        Validate(snapshot, lines);

        var totals = new Dictionary<(InventoryScope Scope, Guid ItemId), int>();
        void Add(InventoryScope scope, Guid id, int quantity) => totals[(scope, id)] = totals.GetValueOrDefault((scope, id)) + quantity;

        var countEvent = UsesEventCounter(snapshot.BookingModel, snapshot.SlotCapacityPolicy);
        foreach (var line in lines)
        {
            if (countEvent)
            {
                Add(InventoryScope.Event, snapshot.EventId, line.Quantity);
            }
            if (line.TicketTypeId is { } ticket)
            {
                Add(InventoryScope.TicketType, ticket, line.Quantity);
            }
            if (line.SlotId is { } slot)
            {
                Add(InventoryScope.Slot, slot, line.Quantity);
            }
        }

        return totals
            .OrderBy(t => t.Key.Scope).ThenBy(t => t.Key.ItemId)
            .Select(t => new InventoryDemand(t.Key.Scope, t.Key.ItemId, t.Value))
            .ToList();
    }

    /// <summary>The demands plus every unit that lacks room for them right now.</summary>
    public static CapacityPlan Plan(InventorySnapshot snapshot, IReadOnlyList<CapacityLine> lines)
    {
        var demands = Demands(snapshot, lines);
        var shortfalls = demands
            .Select(d => (Demand: d, Counts: CountsOf(snapshot, d.Scope, d.ItemId)))
            .Where(x => !x.Counts.CanApply(InventoryMovement.Reserve, x.Demand.Quantity))
            .Select(x => new InventoryShortfall(x.Demand.Scope, x.Demand.ItemId, x.Demand.Quantity, Math.Max(0, x.Counts.Available ?? 0)))
            .ToList();
        return new CapacityPlan(demands, shortfalls);
    }

    /// <summary>Like <see cref="Plan"/>, but throws a 409 naming what ran out instead of returning shortfalls.</summary>
    public static IReadOnlyList<InventoryDemand> Require(InventorySnapshot snapshot, IReadOnlyList<CapacityLine> lines)
    {
        var plan = Plan(snapshot, lines);
        if (!plan.IsSatisfiable)
        {
            throw NotEnoughPlaces(lines, plan.Shortfalls);
        }
        return plan.Demands;
    }

    /// <summary>
    /// Builds the 409 for shortfalls: the code names the broadest unit that ran out (event, then
    /// ticket, then slot), and each affected line gets a message.
    /// </summary>
    public static DomainException NotEnoughPlaces(IReadOnlyList<CapacityLine> lines, IReadOnlyList<InventoryShortfall> shortfalls)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(shortfalls);
        if (shortfalls.Count == 0)
        {
            throw new ArgumentException("There is no shortfall to report.", nameof(shortfalls));
        }

        var errors = new Dictionary<string, string[]>();
        for (var i = 0; i < lines.Count; i++)
        {
            var messages = shortfalls
                .Where(s => s.Scope == InventoryScope.Event
                    || (s.Scope == InventoryScope.TicketType && s.ItemId == lines[i].TicketTypeId)
                    || (s.Scope == InventoryScope.Slot && s.ItemId == lines[i].SlotId))
                .OrderBy(s => s.Scope)
                .Select(Describe)
                .ToArray();
            if (messages.Length > 0)
            {
                errors[$"lines[{i}]"] = messages;
            }
        }

        var broadest = shortfalls.MinBy(s => s.Scope)!;
        var (code, message) = broadest.Scope switch
        {
            InventoryScope.Event => (ErrorCodes.EventCapacityExceeded, "The event does not have enough places left."),
            InventoryScope.TicketType => (ErrorCodes.TicketSoldOut, "A selected ticket does not have enough places left."),
            _ => (ErrorCodes.SlotSoldOut, "A selected time slot does not have enough places left."),
        };
        return new DomainException(code, message, ErrorType.Conflict, errors);
    }

    /// <summary>
    /// Places still bookable for a ticket on its own: its own room, capped by the event's when that
    /// applies. Null means no limit. (For ticket-and-slot events the chosen slot may cap it further.)
    /// </summary>
    public static int? AvailableForTicket(InventorySnapshot snapshot, Guid ticketTypeId)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return Min(snapshot.Tickets.TryGetValue(ticketTypeId, out var c) ? c.Available : 0, EventAvailable(snapshot));
    }

    /// <summary>Places still bookable in a slot: its own room, capped by the event's when that applies.</summary>
    public static int? AvailableForSlot(InventorySnapshot snapshot, Guid slotId)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return Min(snapshot.Slots.TryGetValue(slotId, out var c) ? c.Available : 0, EventAvailable(snapshot));
    }

    private static int? EventAvailable(InventorySnapshot s) => EventCapacityApplies(s) ? s.Event.Available : null;

    private static int? Min(int? a, int? b) =>
        a is null ? Clamp(b) : b is null ? Clamp(a) : Clamp(Math.Min(a.Value, b.Value));

    private static int? Clamp(int? value) => value is { } v ? Math.Max(0, v) : null;

    private static InventoryCounts CountsOf(InventorySnapshot s, InventoryScope scope, Guid id) => scope switch
    {
        InventoryScope.Event => s.Event,
        InventoryScope.TicketType => s.Tickets[id],
        _ => s.Slots[id],
    };

    private static string Describe(InventoryShortfall s)
    {
        var what = s.Scope switch
        {
            InventoryScope.Event => "the event",
            InventoryScope.TicketType => "this ticket",
            _ => "this time slot",
        };
        return s.Available == 0
            ? $"No places are left for {what}."
            : $"Only {s.Available} place(s) are left for {what}; {s.Requested} were requested.";
    }

    private static void Validate(InventorySnapshot snapshot, IReadOnlyList<CapacityLine> lines)
    {
        var errors = new Dictionary<string, string[]>();
        if (lines.Count == 0)
        {
            errors["lines"] = ["Choose at least one ticket or time slot."];
        }
        else if (lines.Count > MaxLines)
        {
            errors["lines"] = [$"A booking can have at most {MaxLines} lines."];
        }

        var needsTicket = snapshot.BookingModel != BookingModel.SlotsOnly;
        var needsSlot = snapshot.BookingModel != BookingModel.TicketsOnly;
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i] ?? throw new ArgumentException("Lines cannot be null.", nameof(lines));
            var at = $"lines[{i}]";
            if (line.Quantity is < 1 or > InventoryValidation.MaxQuantity)
            {
                errors[$"{at}.quantity"] = [$"Quantity must be between 1 and {InventoryValidation.MaxQuantity}."];
            }

            CheckItem(line.TicketTypeId, needsTicket, snapshot.Tickets, $"{at}.ticketTypeId", "ticket",
                "This event is booked by time slot only; leave the ticket empty.", errors);
            CheckItem(line.SlotId, needsSlot, snapshot.Slots, $"{at}.slotId", "time slot",
                "This event has no time slots; leave the slot empty.", errors);
        }

        if (errors.Count > 0)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The booking has invalid lines.", ErrorType.Validation, errors);
        }
    }

    private static void CheckItem(
        Guid? id, bool required, IReadOnlyDictionary<Guid, InventoryCounts> known, string field, string what,
        string notUsedMessage, Dictionary<string, string[]> errors)
    {
        if (!required)
        {
            if (id is not null)
            {
                errors[field] = [notUsedMessage];
            }
            return;
        }

        if (id is null)
        {
            errors[field] = [$"Choose a {what}."];
        }
        else if (!known.ContainsKey(id.Value))
        {
            errors[field] = [$"This {what} is not part of the event."];
        }
    }
}
