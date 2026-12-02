using EventFlow.Application.Common;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Payments;

namespace EventFlow.Application.Admin;

/// <summary>
/// Payments across the platform, and what needs a person's attention (FR-ADM-05, FR-AUD-05). Read only:
/// refunds go through the existing admin refund endpoint. No provider secrets or signed form fields.
/// </summary>
public interface IAdminPaymentService
{
    /// <summary>Newest first.</summary>
    Task<PagedResult<AdminPaymentRow>> SearchAsync(AdminPaymentQuery query, PageRequest page, CancellationToken cancellationToken);

    /// <summary>One payment with its attempts, the provider callbacks received for it, and its refunds.</summary>
    Task<AdminPaymentDetail> GetAsync(Guid paymentId, CancellationToken cancellationToken);

    /// <summary>
    /// The refund and reconciliation monitor: payments a person must decide on, payments the automatic
    /// checks have not settled, and refunds that failed or are slow. Oldest first within each list.
    /// </summary>
    Task<PaymentExceptions> ExceptionsAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Search is our payment reference, the provider's transaction id, a booking number, or part of the
/// payer's email address.
/// </summary>
public sealed record AdminPaymentQuery(string? Search = null, PaymentStatus? Status = null, string? Provider = null);

public sealed record AdminPaymentRow(
    Guid Id,
    Guid BookingId,
    string BookingNumber,
    BookingStatus BookingStatus,
    string EventTitle,
    string PayerEmail,
    string Provider,
    string Reference,
    string? ProviderTransactionId,
    PaymentStatus Status,
    decimal Amount,
    decimal RefundedAmount,
    string CurrencyCode,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? VerifiedAtUtc,
    DateTimeOffset? LastCheckedAtUtc,
    string? FailureCode,
    string? FailureMessage);

public sealed record AdminPaymentDetail(
    AdminPaymentRow Payment,
    IReadOnlyList<AdminPaymentAttempt> Attempts,
    IReadOnlyList<AdminPaymentCallback> Callbacks,
    IReadOnlyList<AdminRefund> Refunds);

/// <summary>One trip to the provider. The redirect's signed fields are left out on purpose.</summary>
public sealed record AdminPaymentAttempt(
    int Number, PaymentAttemptStatus Status, string? RequestReference, string? ProviderResponseReference, DateTimeOffset CreatedAtUtc);

public sealed record AdminPaymentCallback(
    DateTimeOffset ReceivedAtUtc, CallbackProcessingStatus Status, string? ExternalEventId, string? FailureReason);

/// <param name="NeedsDecision">Reconciliation required: the provider's facts and ours disagree (refund or ask the provider).</param>
/// <param name="Unsettled">Still open after the automatic checks' grace period, or could not be verified.</param>
/// <param name="FailedRefunds">The provider refused; request the refund again or settle it outside the platform.</param>
/// <param name="SlowRefunds">Sent but unfinished for longer than expected.</param>
/// <param name="CheckedAtUtc">When the lists were made.</param>
public sealed record PaymentExceptions(
    IReadOnlyList<AdminPaymentRow> NeedsDecision,
    IReadOnlyList<AdminPaymentRow> Unsettled,
    IReadOnlyList<AdminRefund> FailedRefunds,
    IReadOnlyList<AdminRefund> SlowRefunds,
    DateTimeOffset CheckedAtUtc)
{
    /// <summary>How many of each list are shown at most.</summary>
    public const int ListLimit = 100;

    /// <summary>An open payment older than this is unsettled.</summary>
    public static readonly TimeSpan UnsettledAfter = TimeSpan.FromHours(1);

    /// <summary>A refund in flight longer than this is slow.</summary>
    public static readonly TimeSpan SlowRefundAfter = TimeSpan.FromDays(3);
}
