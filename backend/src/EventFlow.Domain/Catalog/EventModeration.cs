namespace EventFlow.Domain.Catalog;

/// <summary>
/// An administrator's hold on an event (FR-ADM-03), kept apart from its status so that lifting it
/// leaves the event as its organizer had it.
/// </summary>
public enum EventModeration
{
    None = 0,

    /// <summary>Left out of search, listings and featured picks; still reachable by link and bookable.</summary>
    Hidden = 1,

    /// <summary>Off the public site and closed to bookings; the organizer cannot republish it. Tickets already issued stay valid.</summary>
    Suspended = 2,
}
