namespace EventFlow.Domain.Catalog;

/// <summary>Event lifecycle (FR-EVT-15). Transitions arrive in Phase 2.5.</summary>
public enum EventStatus
{
    Draft,
    Published,
    Unpublished,
    Cancelled,
    Completed,
}

/// <summary>
/// What kind of event this is (PRD §5.1). Descriptive only: it never changes how booking works;
/// <see cref="BookingModel"/> does.
/// </summary>
public enum EventFormat
{
    Conference,
    Workshop,
    Seminar,
    Webinar,
    Training,
    Appointment,
    Community,
    Other,
}

/// <summary>Where attendees take part (FR-EVT-03).</summary>
public enum EventMode
{
    Physical,
    Online,
    Hybrid,
}

/// <summary>What attendees book (PRD §5.2-5.4).</summary>
public enum BookingModel
{
    /// <summary>Ticket types only, e.g. Early Bird / General / VIP.</summary>
    TicketsOnly,

    /// <summary>Time slots only, e.g. appointment windows or repeated sessions.</summary>
    SlotsOnly,

    /// <summary>A ticket type plus a slot, e.g. a conference pass and one workshop session.</summary>
    TicketsAndSlots,
}

/// <summary>How slot capacity relates to the event's total capacity (PRD §5.5, open decision 9).</summary>
public enum SlotCapacityPolicy
{
    /// <summary>Slots divide the event's capacity: their combined size may not exceed it.</summary>
    SharedEventCapacity,

    /// <summary>Each slot is a separate session with its own attendance (e.g. the same workshop run twice).</summary>
    IndependentSessions,
}
