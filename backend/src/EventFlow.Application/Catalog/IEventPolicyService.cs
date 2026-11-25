namespace EventFlow.Application.Catalog;

/// <summary>Event cancellation and refund policies (PRD §7.5). Methods check event access first.</summary>
public interface IEventPolicyService
{
    /// <summary>The current policy version.</summary>
    Task<EventPolicyView> GetAsync(Guid organizerUserId, Guid eventId, CancellationToken cancellationToken);

    /// <summary>
    /// Creates the next policy version. <paramref name="expectedVersion"/> must be the current one,
    /// otherwise STALE_VERSION (409). Existing bookings keep the version they were made under.
    /// </summary>
    Task<EventPolicyView> UpdateAsync(
        Guid organizerUserId, Guid eventId, int? expectedVersion, EventFlow.Domain.Catalog.PolicyDetails details,
        CancellationToken cancellationToken);
}

public sealed record EventPolicyView(
    Guid Id,
    int Version,
    bool AttendeeCancellationAllowed,
    int? CancellationDeadlineHours,
    int RefundPercent,
    bool OrganizerMayCancelBookings,
    bool ReleaseInventoryOnCancellation,
    string? Terms,
    string Summary,
    DateTimeOffset CreatedAtUtc);

/// <summary>What visitors see before booking: the rules that affect them, in plain language.</summary>
public sealed record PublicPolicyView(
    bool AttendeeCancellationAllowed,
    int? CancellationDeadlineHours,
    int RefundPercent,
    string? Terms,
    string Summary);
