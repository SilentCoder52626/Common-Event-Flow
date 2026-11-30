using EventFlow.Application.Common;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Payments;

namespace EventFlow.Application.Payments;

/// <summary>
/// Refunds asked for by people (FR-PAY-13..15): the event's organizer, or an administrator. Each is
/// recorded and audited, then sent to the provider; partial refunds add up to at most what was paid.
/// </summary>
public interface IRefundManagementService
{
    /// <summary>
    /// Refunds all (amount null) or part of what is left of a payment. The organizer must own the event
    /// and may refund paid payments; administrators may also refund payments awaiting reconciliation.
    /// REFUND_NOT_ALLOWED when nothing is refundable, the amount is out of range, or a refund is in progress.
    /// </summary>
    Task<RefundView> RequestAsync(RefundRequester requester, Guid paymentId, decimal? amount, string reason, CancellationToken cancellationToken);

    /// <summary>A payment's refunds, newest first: for the payer, the event's organizer or an administrator.</summary>
    Task<IReadOnlyList<RefundView>> ListAsync(RefundRequester requester, Guid paymentId, CancellationToken cancellationToken);

    /// <summary>The payments for an event the organizer owns, newest first (PRD §15.7), with what can still be refunded.</summary>
    Task<PagedResult<EventPaymentView>> ListEventPaymentsAsync(Guid ownerUserId, Guid eventId, PageRequest page, CancellationToken cancellationToken);
}

/// <summary>Who is asking: a signed-in user, acting as an administrator only through the admin endpoints.</summary>
public sealed record RefundRequester(Guid UserId, bool AsAdministrator);

public sealed record RefundView(
    Guid Id,
    Guid PaymentId,
    Guid BookingId,
    decimal Amount,
    string CurrencyCode,
    string Reason,
    BookingActor RequestedBy,
    RefundStatus Status,
    string? ProviderRefundReference,
    string? FailureMessage,
    DateTimeOffset RequestedAtUtc,
    DateTimeOffset? CompletedAtUtc)
{
    public static RefundView From(Refund r)
    {
        ArgumentNullException.ThrowIfNull(r);
        return new(r.Id, r.PaymentId, r.BookingId, r.Amount, r.CurrencyCode, r.Reason, r.RequestedBy, r.Status,
            r.ProviderRefundReference, r.FailureMessage, r.RequestedAtUtc, r.CompletedAtUtc);
    }
}

/// <summary>A payment as its event's organizer sees it: no provider secrets, the booker's name only.</summary>
public sealed record EventPaymentView(
    Guid Id,
    Guid BookingId,
    string BookingNumber,
    BookingStatus BookingStatus,
    string BookerName,
    string Provider,
    string Reference,
    PaymentStatus Status,
    decimal Amount,
    decimal RefundedAmount,
    decimal Refundable,
    string CurrencyCode,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? VerifiedAtUtc);
