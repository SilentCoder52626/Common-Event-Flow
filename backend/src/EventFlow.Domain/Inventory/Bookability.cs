using EventFlow.Domain.Catalog;

namespace EventFlow.Domain.Inventory;

/// <summary>Whether the event as a whole takes bookings right now.</summary>
public enum EventBookingState
{
    Open,

    /// <summary>Draft or unpublished: not public.</summary>
    NotPublished,

    /// <summary>Published, but the booking window has not opened yet.</summary>
    NotYetOpen,

    /// <summary>The booking window has closed (by default when the event starts).</summary>
    Closed,

    Cancelled,

    /// <summary>The event has ended or was marked completed.</summary>
    Ended,
}

/// <summary>Whether a ticket type or slot can be bought right now (FR-TKT-06/07, FR-SLT-04/06).</summary>
public enum SaleState
{
    OnSale,
    NotYetOnSale,
    SalesEnded,

    /// <summary>No places left, or fewer than the minimum per order.</summary>
    SoldOut,

    /// <summary>Ticket shown but sales paused by the organizer.</summary>
    Paused,

    /// <summary>Slot closed by the organizer.</summary>
    Closed,

    /// <summary>Slot cancelled, or the whole event cancelled.</summary>
    Cancelled,

    /// <summary>Hidden or retired ticket: not sold to the public.</summary>
    NotPublic,
}

/// <summary>
/// The time and status rules for buying (PRD §5.4 checks 1-2, FR-TKT-06/07, FR-SLT-04/06). Pure:
/// the caller passes the clock and the places left (see <see cref="CapacityCalculator"/>). Windows
/// include their opening instant and exclude their closing instant.
/// </summary>
public static class Bookability
{
    /// <summary>When booking opens and closes: as configured, else from publication until the event starts.</summary>
    public static (DateTimeOffset Opens, DateTimeOffset Closes) EventWindow(Event evt)
    {
        ArgumentNullException.ThrowIfNull(evt);
        return (evt.BookingOpensAtUtc ?? evt.PublishedAtUtc ?? DateTimeOffset.MaxValue, evt.BookingClosesAtUtc ?? evt.StartsAtUtc);
    }

    public static EventBookingState ForEvent(Event evt, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(evt);
        if (evt.Status == EventStatus.Cancelled)
        {
            return EventBookingState.Cancelled;
        }
        if (evt.Status == EventStatus.Completed || now >= evt.EndsAtUtc)
        {
            return EventBookingState.Ended;
        }
        if (evt.Status != EventStatus.Published || evt.IsSuspended)
        {
            return EventBookingState.NotPublished;
        }

        var (opens, closes) = EventWindow(evt);
        return now < opens ? EventBookingState.NotYetOpen
            : now >= closes ? EventBookingState.Closed
            : EventBookingState.Open;
    }

    /// <summary>A ticket's state; <paramref name="available"/> is its places left, already capped by the event (null: no limit).</summary>
    public static SaleState ForTicket(Event evt, TicketType ticket, int? available, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(ticket);
        if (ticket.Status is TicketStatus.Hidden or TicketStatus.Inactive)
        {
            return SaleState.NotPublic;
        }

        var fromEvent = FromEvent(ForEvent(evt, now));
        if (fromEvent is { } eventState)
        {
            return eventState;
        }
        if (ticket.Status == TicketStatus.Paused)
        {
            return SaleState.Paused;
        }
        return Window(now, ticket.SalesStartAtUtc, ticket.SalesEndAtUtc)
            ?? (available < ticket.MinPerOrder ? SaleState.SoldOut : SaleState.OnSale);
    }

    /// <summary>A slot's state; <paramref name="available"/> is its places left, already capped by the event when that applies.</summary>
    public static SaleState ForSlot(Event evt, EventSlot slot, int? available, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(slot);
        if (slot.Status == SlotStatus.Cancelled)
        {
            return SaleState.Cancelled;
        }

        var fromEvent = FromEvent(ForEvent(evt, now));
        if (fromEvent is { } eventState)
        {
            return eventState;
        }
        if (slot.Status == SlotStatus.Closed)
        {
            return SaleState.Closed;
        }
        // Without its own end, a slot sells until it starts.
        return Window(now, slot.SalesStartAtUtc, slot.SalesEndAtUtc ?? slot.StartsAtUtc)
            ?? (available < slot.MinPerOrder ? SaleState.SoldOut : SaleState.OnSale);
    }

    private static SaleState? FromEvent(EventBookingState state) => state switch
    {
        EventBookingState.Open => null,
        EventBookingState.NotYetOpen => SaleState.NotYetOnSale,
        EventBookingState.Cancelled => SaleState.Cancelled,
        _ => SaleState.SalesEnded, // closed, ended, or no longer public
    };

    private static SaleState? Window(DateTimeOffset now, DateTimeOffset? start, DateTimeOffset? end) =>
        start is { } s && now < s ? SaleState.NotYetOnSale
        : end is { } e && now >= e ? SaleState.SalesEnded
        : null;
}
