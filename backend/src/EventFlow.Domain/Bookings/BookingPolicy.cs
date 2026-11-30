using EventFlow.Domain.Catalog;

namespace EventFlow.Domain.Bookings;

/// <summary>
/// The cancellation rules a booking was made under (PRD §7.5: "the policy snapshot applied to the
/// booking should be retained"). Copied, not referenced, so it is self-contained evidence; the
/// policy version id is kept for audit.
/// </summary>
public sealed record BookingPolicy(
    Guid EventPolicyId,
    int PolicyVersion,
    bool AttendeeCancellationAllowed,
    int? CancellationDeadlineHours,
    int RefundPercent,
    bool OrganizerMayCancelBookings,
    bool ReleaseInventoryOnCancellation)
{
    public static BookingPolicy From(EventPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        return new(
            policy.Id,
            policy.Version,
            policy.AttendeeCancellationAllowed,
            policy.CancellationDeadlineHours,
            policy.RefundPercent,
            policy.OrganizerMayCancelBookings,
            policy.ReleaseInventoryOnCancellation);
    }

    /// <summary>The policy in plain words, exactly as the event showed it when booking.</summary>
    public string Describe() => EventPolicy.Describe(AttendeeCancellationAllowed, CancellationDeadlineHours, RefundPercent);

    /// <summary>Until when the attendee may cancel, or null if they may not.</summary>
    public DateTimeOffset? AttendeeDeadline(DateTimeOffset startsAtUtc) =>
        AttendeeCancellationAllowed && CancellationDeadlineHours is { } hours ? startsAtUtc.AddHours(-hours) : null;

    public bool AttendeeMayCancel(DateTimeOffset now, DateTimeOffset startsAtUtc) =>
        EventPolicy.AttendeeMayCancel(AttendeeCancellationAllowed, CancellationDeadlineHours, now, startsAtUtc);
}
