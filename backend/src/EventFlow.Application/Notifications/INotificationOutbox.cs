using EventFlow.Application.Common.Email;

namespace EventFlow.Application.Notifications;

/// <summary>
/// The notification outbox: notifications saved for background delivery (FR-NTF-06/07). Delivery is retried on a bounded
/// schedule; a mail server that is slow or down never blocks or fails the operation that queued it.
/// </summary>
public interface INotificationOutbox
{
    /// <summary>
    /// Adds the email to the current unit of work: it is saved (and later sent) together with the
    /// caller's own changes, or not at all.
    /// </summary>
    void Add(NotificationRequest request);

    /// <summary>Adds the email and saves it at once, for callers with nothing else to save.</summary>
    Task SendAsync(NotificationRequest request, CancellationToken cancellationToken);
}

/// <summary>
/// An email to queue. Type names what it is about, e.g. "account.verify_email" (see <see cref="NotificationTypes"/>).
/// InApp also puts a short entry in the person's inbox (only for someone with an account).
/// </summary>
public sealed record NotificationRequest(Guid? UserId, string Type, EmailMessage Message, InAppMessage? InApp = null);

/// <summary>An inbox entry: a title, one or two sentences, and where in the app opening it goes (a path).</summary>
public sealed record InAppMessage(string Title, string Body, string? Link);

/// <summary>Delivers queued notifications that are due.</summary>
public interface INotificationDispatcher
{
    /// <summary>Tries up to <paramref name="batchSize"/> due notifications once each; returns how many it tried.</summary>
    Task<int> DeliverDueAsync(int batchSize, CancellationToken cancellationToken);
}

/// <summary>Notification type names. Stable: reports and filters use them.</summary>
public static class NotificationTypes
{
    public const string VerifyEmail = "account.verify_email";
    public const string ResetPassword = "account.reset_password";
    public const string PasswordChanged = "account.password_changed";
    public const string BookingConfirmed = "booking.confirmed";
    public const string AttendeeTicket = "booking.attendee_ticket";
    public const string OrganizerNewBooking = "organizer.new_booking";
    public const string BookingCancelled = "booking.cancelled";
    public const string OrganizerBookingCancelled = "organizer.booking_cancelled";
    public const string PaymentFailed = "payment.failed";
    public const string PaymentUnderReview = "payment.under_review";
    public const string LatePaymentRefunded = "payment.late_refund";
    public const string RefundCompleted = "payment.refund_completed";
    public const string EventCancelled = "event.cancelled";
    public const string EventChanged = "event.changed";
    public const string EventModerated = "organizer.event_moderated";
}
