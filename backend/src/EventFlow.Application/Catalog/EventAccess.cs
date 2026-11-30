namespace EventFlow.Application.Catalog;

/// <summary>
/// Things a person can do to an event (PRD §4.3, §4.5). Owners may do all of them; event staff
/// (a later phase) will be granted a subset, e.g. CheckIn without ViewFinancials.
/// </summary>
public enum EventOperation
{
    View,
    EditDetails,
    ManageInventory,
    Publish,
    Cancel,
    ViewAttendees,
    CheckIn,
    ViewFinancials,

    /// <summary>Cancel bookings and refund payments (FR-BKG-17, FR-PAY-13).</summary>
    ManageBookings,
}

/// <summary>
/// Resource-based authorization for events (PRD §4.6). Services call this before touching an
/// event on a user's behalf, so no endpoint can forget the check.
/// </summary>
public interface IEventAccessGuard
{
    /// <summary>
    /// Returns normally if <paramref name="userId"/> may perform <paramref name="operation"/> on the
    /// event. Throws DomainException NOT_FOUND (404) if the event does not exist, or
    /// FORBIDDEN_EVENT_ACCESS (403) if it exists but the user may not do this.
    /// </summary>
    Task EnsureAsync(Guid userId, Guid eventId, EventOperation operation, CancellationToken cancellationToken);
}
