using EventFlow.Domain.Bookings;
using EventFlow.Domain.Payments;

namespace EventFlow.Application.Payments;

/// <summary>Paying for bookings (FR-PAY-01..10). Failures throw DomainException.</summary>
public interface IPaymentService
{
    /// <summary>The payment methods this deployment offers now: enabled in configuration and not paused by an administrator.</summary>
    Task<IReadOnlyList<PaymentMethodView>> MethodsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Starts (or resumes) paying for one of the user's unpaid bookings with a provider (FR-PAY-05).
    /// The idempotency key identifies this click: repeating it returns the same attempt and the same
    /// destination, without contacting the provider again. Switching provider abandons the earlier,
    /// unpaid payment. PAYMENT_NOT_ALLOWED if the booking is free, paid, or past its deadline.
    /// </summary>
    Task<PaymentView> StartAsync(Guid userId, Guid bookingId, string provider, string? idempotencyKey, CancellationToken cancellationToken);

    /// <summary>One of the user's payments; anyone else's is NOT_FOUND.</summary>
    Task<PaymentView> GetMineAsync(Guid userId, Guid paymentId, CancellationToken cancellationToken);

    /// <summary>
    /// Asks the provider what happened (server to server, FR-PAY-06) and applies it: the booking is
    /// confirmed only when the full amount is verified. Safe to repeat.
    /// </summary>
    Task<PaymentView> VerifyMineAsync(Guid userId, Guid paymentId, CancellationToken cancellationToken);
}

/// <summary>
/// Applies a provider's verified outcome to a payment and its booking, together (FR-PAY-06..08).
/// The one place where a payment confirms a booking; used by verification, callbacks and reconciliation.
/// </summary>
public interface IPaymentProcessor
{
    Task<PaymentUpdate> ApplyAsync(Guid paymentId, PaymentOutcome outcome, CancellationToken cancellationToken);
}

public sealed record PaymentMethodView(string Code, string Name, bool IsSimulated);

/// <summary>Where to send the payer: open the URL, or (Method "POST") post the fields to it.</summary>
public sealed record PaymentRedirectView(Uri Url, string Method, IReadOnlyDictionary<string, string> Fields);

public sealed record PaymentView(
    Guid Id,
    Guid BookingId,
    string BookingNumber,
    BookingStatus BookingStatus,
    string Provider,
    bool IsSimulated,
    string Reference,
    PaymentStatus Status,
    decimal Amount,
    string CurrencyCode,
    string? FailureMessage,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? VerifiedAtUtc,
    PaymentRedirectView? Redirect);
