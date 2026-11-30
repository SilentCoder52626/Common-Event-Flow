using EventFlow.Domain.Bookings;
using EventFlow.Domain.Common;
using EventFlow.Domain.Common.Errors;

namespace EventFlow.Domain.Payments;

/// <summary>Where a refund is (FR-PAY-14).</summary>
public enum RefundStatus
{
    /// <summary>Recorded; the provider has not been asked yet (or could not be reached).</summary>
    Pending,

    /// <summary>The provider accepted it and is still working on it.</summary>
    Processing,

    Succeeded,
    Failed,
}

/// <summary>
/// Pending → Processing, Succeeded or Failed; Processing → Succeeded or Failed. Succeeded and Failed are final.
/// </summary>
public static class RefundStatusRules
{
    public static bool CanMove(RefundStatus from, RefundStatus to) => (from, to) switch
    {
        (RefundStatus.Pending, RefundStatus.Processing or RefundStatus.Succeeded or RefundStatus.Failed) => true,
        (RefundStatus.Processing, RefundStatus.Succeeded or RefundStatus.Failed) => true,
        _ => false,
    };

    public static bool InFlight(RefundStatus status) => status is RefundStatus.Pending or RefundStatus.Processing;
}

/// <summary>
/// Money going back to the payer, all or part of one payment (PRD §12.5, FR-PAY-13..15). Created
/// through <see cref="Payment.RequestRefund"/>, which keeps the payment's books right.
/// </summary>
public sealed class Refund : AuditableEntity
{
    public const int ReasonMaxLength = 500;
    public const int ReferenceMaxLength = 100;

    private Refund()
    {
        // for EF Core
    }

    internal Refund(Payment payment, decimal amount, string reason, BookingActor requestedBy, DateTimeOffset now)
    {
        PaymentId = payment.Id;
        BookingId = payment.BookingId;
        Amount = amount;
        CurrencyCode = payment.CurrencyCode;
        Reason = reason.Length <= ReasonMaxLength ? reason : reason[..ReasonMaxLength];
        RequestedBy = requestedBy;
        Status = RefundStatus.Pending;
        RequestedAtUtc = now;
        CreatedAtUtc = now;
    }

    public Guid PaymentId { get; private set; }

    public Guid BookingId { get; private set; }

    public decimal Amount { get; private set; }

    public string CurrencyCode { get; private set; } = string.Empty;

    public string Reason { get; private set; } = string.Empty;

    public BookingActor RequestedBy { get; private set; }

    public RefundStatus Status { get; private set; }

    public string? ProviderRefundReference { get; private set; }

    public string? FailureMessage { get; private set; }

    public DateTimeOffset RequestedAtUtc { get; private set; }

    public DateTimeOffset? CompletedAtUtc { get; private set; }

    /// <summary>The provider took it on but has not finished.</summary>
    public void MarkProcessing(string? providerReference)
    {
        Move(RefundStatus.Processing);
        Remember(providerReference);
    }

    internal void Succeed(string? providerReference, DateTimeOffset now)
    {
        Move(RefundStatus.Succeeded);
        Remember(providerReference);
        CompletedAtUtc = now;
    }

    internal void Fail(string? message, DateTimeOffset now)
    {
        Move(RefundStatus.Failed);
        FailureMessage = message is null ? null : message.Length <= ReasonMaxLength ? message : message[..ReasonMaxLength];
        CompletedAtUtc = now;
    }

    private void Move(RefundStatus to)
    {
        if (!RefundStatusRules.CanMove(Status, to))
        {
            throw new DomainException(ErrorCodes.InvalidStatusTransition, $"A {Status} refund cannot become {to}.", ErrorType.Conflict);
        }
        Status = to;
    }

    private void Remember(string? reference)
    {
        if (!string.IsNullOrWhiteSpace(reference))
        {
            ProviderRefundReference = reference.Length <= ReferenceMaxLength ? reference : reference[..ReferenceMaxLength];
        }
    }
}
