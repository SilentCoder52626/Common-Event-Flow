namespace EventFlow.Application.Common;

/// <summary>
/// Records sensitive changes (FR-AUD-02/03). <see cref="Record"/> adds the entry to the current
/// unit of work, so it is saved together with the change it describes, or not at all.
/// </summary>
/// <remarks>
/// Pass explicit snapshots of the relevant fields, never whole entities, and never secrets
/// (FR-AUD-04). Field names that look sensitive are stripped anyway as a safety net.
/// </remarks>
public interface IAuditTrail
{
    /// <param name="action">Dotted action name, e.g. "event.status_changed" (see <see cref="AuditActions"/>).</param>
    /// <param name="entityType">Kind of record changed, e.g. "Event".</param>
    /// <param name="entityId">The record's id.</param>
    /// <param name="before">State before the change (null when created).</param>
    /// <param name="after">State after the change.</param>
    void Record(string action, string entityType, Guid entityId, object? before = null, object? after = null);
}

/// <summary>Audit action names. Stable: dashboards and reports filter on them.</summary>
public static class AuditActions
{
    public const string EventCreated = "event.created";
    public const string EventDetailsUpdated = "event.details_updated";
    public const string EventLocationUpdated = "event.location_updated";
    public const string EventStatusChanged = "event.status_changed";
    public const string EventPolicyChanged = "event.policy_changed";
    public const string EventAttendeeFormChanged = "event.attendee_form_changed";
    public const string EventFeatured = "event.featured";
    public const string AttendeesExported = "event.attendees_exported";
    public const string BookingCancelledByOrganizer = "booking.cancelled_by_organizer";
    public const string RefundRequested = "payment.refund_requested";
    public const string TicketCheckedInManually = "ticket.checked_in_manually";
    public const string CheckInReversed = "ticket.check_in_reversed";
    public const string EventUnfeatured = "event.unfeatured";
    public const string TicketCreated = "ticket.created";
    public const string TicketUpdated = "ticket.updated";
    public const string TicketDeleted = "ticket.deleted";
    public const string SlotCreated = "slot.created";
    public const string SlotUpdated = "slot.updated";
    public const string SlotCancelled = "slot.cancelled";
    public const string SlotDeleted = "slot.deleted";
    public const string CategoryCreated = "category.created";
    public const string CategoryUpdated = "category.updated";
    public const string EventModerated = "event.moderated";
    public const string UserSuspended = "user.suspended";
    public const string UserReinstated = "user.reinstated";
    public const string PlatformSettingsChanged = "platform.settings_changed";
    public const string RoleGranted = "role.granted";
    public const string RoleRevoked = "role.revoked";
    public const string UserRoleChanged = "user.role_changed";
}

/// <summary>Helpers for "only what changed" audit snapshots.</summary>
public static class AuditDiff
{
    /// <summary>
    /// Keeps the keys whose values differ between <paramref name="before"/> and
    /// <paramref name="after"/>. Returns null pair when nothing changed.
    /// </summary>
    public static (Dictionary<string, object?>? Before, Dictionary<string, object?>? After) Changes(
        IReadOnlyDictionary<string, object?> before, IReadOnlyDictionary<string, object?> after)
    {
        var changed = after.Keys
            .Where(k => !before.TryGetValue(k, out var old) || !Equals(old, after[k]))
            .ToList();
        if (changed.Count == 0)
        {
            return (null, null);
        }
        return (changed.ToDictionary(k => k, k => before.GetValueOrDefault(k)), changed.ToDictionary(k => k, k => after[k]));
    }
}
