using EventFlow.Domain.Common;

namespace EventFlow.Domain.Bookings;

/// <summary>
/// One step in a booking's history (PRD §12.4): who moved it from what to what, when and why.
/// Append-only evidence for support and disputes.
/// </summary>
public sealed class BookingStatusChange : IAppendOnly
{
    public const int ReasonMaxLength = 500;

    private BookingStatusChange()
    {
        // for EF Core
    }

    internal BookingStatusChange(
        Guid bookingId, BookingStatus? oldStatus, BookingStatus newStatus, BookingActor actor, Guid? actorUserId,
        string? reason, DateTimeOffset now)
    {
        BookingId = bookingId;
        OldStatus = oldStatus;
        NewStatus = newStatus;
        Actor = actor;
        ChangedByUserId = actorUserId;
        Reason = reason;
        CreatedAtUtc = now;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();

    public Guid BookingId { get; private set; }

    /// <summary>Null for the step that created the booking.</summary>
    public BookingStatus? OldStatus { get; private set; }

    public BookingStatus NewStatus { get; private set; }

    public BookingActor Actor { get; private set; }

    /// <summary>Null for system changes.</summary>
    public Guid? ChangedByUserId { get; private set; }

    public string? Reason { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }
}
