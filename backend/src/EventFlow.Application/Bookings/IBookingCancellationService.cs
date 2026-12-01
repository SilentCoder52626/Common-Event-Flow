using EventFlow.Application.Payments;

namespace EventFlow.Application.Bookings;

/// <summary>
/// Cancelling bookings, with the refund that is due recorded in the same transaction and then sent
/// to the payment provider (FR-BKG-16/17, FR-PAY-13). A refund that cannot reach the provider stays
/// pending and is retried; the cancellation stands either way.
/// </summary>
public interface IBookingCancellationService
{
    /// <summary>
    /// The attendee cancels their own booking: before payment always; once confirmed only as its policy
    /// snapshot allows (BOOKING_NOT_CANCELLABLE otherwise). A paid, confirmed booking is refunded the
    /// policy's percentage of what was paid (less anything already refunded), rounded down.
    /// </summary>
    Task<BookingDetailView> CancelMineAsync(Guid userId, Guid bookingId, string? reason, CancellationToken cancellationToken);

    /// <summary>
    /// The event's organizer cancels a booking, with a reason (FR-BKG-17). Confirmed bookings only if the
    /// policy lets organizers cancel. Whatever was paid and not yet refunded is refunded in full.
    /// </summary>
    Task<OrganizerCancellationView> CancelForOrganizerAsync(
        Guid ownerUserId, Guid eventId, Guid bookingId, string reason, CancellationToken cancellationToken);
}

/// <summary>
/// Works through the bookings of cancelled events (PRD §13.6) in the background: each one cancelled
/// (tickets voided, unpaid holds released) and whatever was paid refunded in full.
/// </summary>
public interface IEventCancellationProcessor
{
    /// <summary>Handles up to <paramref name="batchSize"/> bookings; returns how many it handled.</summary>
    Task<int> ProcessAsync(int batchSize, CancellationToken cancellationToken);

    /// <summary>How the cancellation of one of the organizer's events is going (PRD §13.6 step 8).</summary>
    Task<EventCancellationProgress> ProgressAsync(Guid ownerUserId, Guid eventId, CancellationToken cancellationToken);
}

/// <summary>
/// BookingsRemaining: still to be cancelled. Refunds: those started because of the cancellation.
/// NeedsAttention: bookings under payment review, and failed refunds, which a person must settle.
/// </summary>
public sealed record EventCancellationProgress(
    bool EventCancelled,
    int BookingsRemaining,
    int BookingsCancelled,
    int RefundsInProgress,
    int RefundsSucceeded,
    int RefundsFailed,
    IReadOnlyList<MoneyTotal> Refunded,
    int NeedsAttention);

public sealed record MoneyTotal(string CurrencyCode, decimal Amount);

/// <summary>The cancelled booking and the refund it started, if any.</summary>
public sealed record OrganizerCancellationView(BookingView Booking, RefundView? Refund);
