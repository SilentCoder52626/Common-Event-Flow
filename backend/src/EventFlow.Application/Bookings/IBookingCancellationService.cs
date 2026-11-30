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

/// <summary>The cancelled booking and the refund it started, if any.</summary>
public sealed record OrganizerCancellationView(BookingView Booking, RefundView? Refund);
