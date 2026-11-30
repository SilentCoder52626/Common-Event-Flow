using System.Security.Cryptography;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Common;
using EventFlow.Domain.Common.Errors;

namespace EventFlow.Domain.Payments;

/// <summary>
/// One payment for a booking through one provider (PRD §12.5). Its amount and currency are copied
/// from the booking, never from the payer (FR-BKG-15). Each trip to the provider is an attempt. No
/// card or credential data is ever held here (FR-PAY-09): only references the provider gives back.
/// </summary>
public sealed class Payment : AuditableEntity, IConcurrencyStamped
{
    public const int ProviderMaxLength = 30;
    public const int ReferenceLength = 16; // "EFP-7K3M9QX2ABCD"
    public const int ProviderTransactionIdMaxLength = 100;
    public const int FailureCodeMaxLength = 50;
    public const int FailureMessageMaxLength = 500;

    private const string ReferenceAlphabet = "23456789ABCDEFGHJKMNPQRSTVWXYZ";

    private readonly List<PaymentAttempt> _attempts = [];

    private Payment()
    {
        // for EF Core
    }

    public Guid BookingId { get; private set; }

    /// <summary>The provider's code, e.g. "simulated", "khalti", "esewa".</summary>
    public string Provider { get; private set; } = string.Empty;

    /// <summary>Our unique reference for this payment, sent to the provider and matched on the way back.</summary>
    public string MerchantReference { get; private set; } = string.Empty;

    /// <summary>The provider's own id for the transaction, once it gives one.</summary>
    public string? ProviderTransactionId { get; private set; }

    public decimal Amount { get; private set; }

    public string CurrencyCode { get; private set; } = string.Empty;

    public PaymentStatus Status { get; private set; }

    public DateTimeOffset InitiatedAtUtc { get; private set; }

    public DateTimeOffset? VerifiedAtUtc { get; private set; }

    public string? FailureCode { get; private set; }

    public string? FailureMessage { get; private set; }

    /// <summary>When the re-check job last asked the provider about this payment.</summary>
    public DateTimeOffset? LastCheckedAtUtc { get; private set; }

    /// <summary>The status a refund in progress returns to if it fails.</summary>
    public PaymentStatus? StatusBeforeRefund { get; private set; }

    /// <summary>Refunded so far (partial refunds add up, FR-PAY-15).</summary>
    public decimal RefundedAmount { get; private set; }

    public Guid ConcurrencyStamp { get; private set; } = Guid.NewGuid();

    public IReadOnlyList<PaymentAttempt> Attempts => _attempts;

    public void RenewConcurrencyStamp() => ConcurrencyStamp = Guid.NewGuid();

    /// <summary>
    /// A payment for a booking that waits for one. Only an unpaid booking with something to pay can
    /// get a payment (PAYMENT_NOT_ALLOWED otherwise).
    /// </summary>
    public static Payment Create(Booking booking, string provider, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(booking);
        ArgumentException.ThrowIfNullOrWhiteSpace(provider);
        if (provider.Length > ProviderMaxLength)
        {
            throw new ArgumentException("Provider code is too long.", nameof(provider));
        }
        if (!booking.PaymentRequired)
        {
            throw new DomainException(ErrorCodes.PaymentNotAllowed, "This booking is free; there is nothing to pay.", ErrorType.BusinessRule);
        }
        if (booking.Status != BookingStatus.PendingPayment)
        {
            throw new DomainException(
                ErrorCodes.PaymentNotAllowed,
                booking.Status == BookingStatus.Expired
                    ? "The time to pay for this booking has run out."
                    : "This booking is not waiting for payment.",
                ErrorType.BusinessRule);
        }

        var payment = new Payment
        {
            BookingId = booking.Id,
            Provider = provider.Trim().ToLowerInvariant(),
            Amount = booking.TotalAmount,
            CurrencyCode = booking.CurrencyCode,
            Status = PaymentStatus.Initiated,
            InitiatedAtUtc = now,
            CreatedAtUtc = now,
        };
        payment.RegenerateReference();
        return payment;
    }

    /// <summary>A new random reference, e.g. after the unlikely clash with an existing one.</summary>
    public void RegenerateReference()
    {
        Span<char> code = stackalloc char[ReferenceLength - 4];
        for (var i = 0; i < code.Length; i++)
        {
            code[i] = ReferenceAlphabet[RandomNumberGenerator.GetInt32(ReferenceAlphabet.Length)];
        }
        MerchantReference = $"EFP-{code}";
    }

    /// <summary>
    /// Records a trip to the provider. The same idempotency key returns the attempt already made, so
    /// a retried request does not start a second one.
    /// </summary>
    public PaymentAttempt StartAttempt(string idempotencyKey, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(idempotencyKey);
        var key = idempotencyKey.Trim();
        if (_attempts.FirstOrDefault(a => a.IdempotencyKey == key) is { } existing)
        {
            return existing;
        }
        if (!PaymentStatusRules.IsOpen(Status))
        {
            throw new DomainException(ErrorCodes.PaymentNotAllowed, "This payment is no longer open.", ErrorType.Conflict);
        }
        var attempt = new PaymentAttempt(Id, _attempts.Count + 1, key, now);
        _attempts.Add(attempt);
        return attempt;
    }

    /// <summary>The provider accepted the request (e.g. gave a payment URL and its own reference).</summary>
    public void MarkPending(string? providerReference)
    {
        if (Status == PaymentStatus.Initiated)
        {
            Status = PaymentStatus.Pending;
        }
        if (!string.IsNullOrWhiteSpace(providerReference) && ProviderTransactionId is null)
        {
            ProviderTransactionId = Clip(providerReference.Trim(), ProviderTransactionIdMaxLength);
        }
    }

    /// <summary>What can still be refunded: paid, minus refunded so far.</summary>
    public decimal Refundable => PaymentStatusRules.MoneyReceived(Status) || Status == PaymentStatus.ReconciliationRequired
        ? Amount - RefundedAmount
        : 0m;

    /// <summary>
    /// Starts giving money back (FR-PAY-13..15): all or part of what is left, one refund at a time. The
    /// payment shows RefundPending until <see cref="CompleteRefund"/>.
    /// </summary>
    public Refund RequestRefund(decimal amount, string reason, BookingActor requestedBy, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        if (Status is not (PaymentStatus.Succeeded or PaymentStatus.PartiallyRefunded or PaymentStatus.ReconciliationRequired))
        {
            throw new DomainException(
                ErrorCodes.RefundNotAllowed,
                Status == PaymentStatus.RefundPending ? "A refund for this payment is already in progress." : "Nothing was paid that could be refunded.",
                ErrorType.Conflict);
        }
        if (amount <= 0m || amount > Refundable || (Currencies.IsKnown(CurrencyCode) && !Currencies.FitsMinorUnits(amount, CurrencyCode)))
        {
            throw new DomainException(
                ErrorCodes.RefundNotAllowed,
                $"Refund between 0 and {Money(Refundable)} {CurrencyCode}.",
                ErrorType.Validation,
                new Dictionary<string, string[]> { ["amount"] = [$"At most {Money(Refundable)} {CurrencyCode} can be refunded."] });
        }
        StatusBeforeRefund = Status;
        Status = PaymentStatus.RefundPending;
        return new Refund(this, amount, reason.Trim(), requestedBy, now);
    }

    /// <summary>
    /// The provider finished the refund. Success adds it to what was refunded (fully or partly refunded);
    /// failure puts the payment back as it was, for a person or a retry.
    /// </summary>
    public void CompleteRefund(Refund refund, bool succeeded, string? providerReference, string? failureMessage, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(refund);
        if (refund.PaymentId != Id)
        {
            throw new InvalidOperationException("The refund belongs to another payment.");
        }
        if (Status != PaymentStatus.RefundPending)
        {
            throw new DomainException(ErrorCodes.InvalidStatusTransition, "No refund is in progress for this payment.", ErrorType.Conflict);
        }
        if (succeeded)
        {
            refund.Succeed(providerReference, now);
            RefundedAmount += refund.Amount;
            Status = RefundedAmount >= Amount ? PaymentStatus.Refunded : PaymentStatus.PartiallyRefunded;
        }
        else
        {
            refund.Fail(failureMessage, now);
            // Back to where it was: paid (fully or partly refunded before), or waiting for a person.
            Status = RefundedAmount > 0m ? PaymentStatus.PartiallyRefunded
                : StatusBeforeRefund == PaymentStatus.ReconciliationRequired ? PaymentStatus.ReconciliationRequired
                : PaymentStatus.Succeeded;
        }
    }

    /// <summary>Records that the provider was asked (whatever it said), so re-checks take turns.</summary>
    public void MarkChecked(DateTimeOffset now) => LastCheckedAtUtc = now;

    /// <summary>
    /// The payer switched to another provider (or this attempt was otherwise given up) before paying.
    /// If money arrives here after all, <see cref="ApplyOutcome"/> sends it to reconciliation.
    /// </summary>
    public void Abandon(string reason)
    {
        if (!PaymentStatusRules.IsOpen(Status))
        {
            throw new DomainException(ErrorCodes.InvalidStatusTransition, "Only an open payment can be abandoned.", ErrorType.Conflict);
        }
        Fail(PaymentStatus.Cancelled, "ABANDONED", reason);
    }

    /// <summary>
    /// Applies a verified provider answer (FR-PAY-06..08, FR-PAY-11). Success is accepted only when the
    /// reference, amount and currency all match; anything else that claims money was paid goes to
    /// reconciliation, so money is never lost silently and a booking is never confirmed on a mismatch.
    /// The same success again changes nothing.
    /// </summary>
    public PaymentUpdate ApplyOutcome(PaymentOutcome outcome, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        var from = Status;

        if (!string.Equals(outcome.MerchantReference, MerchantReference, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The outcome is for another payment.");
        }

        // Money already received: repeats are duplicates; a different transaction needs a person.
        if (PaymentStatusRules.MoneyReceived(Status))
        {
            if (outcome.Status != ProviderPaymentStatus.Succeeded)
            {
                return new PaymentUpdate(from, from, BookingAction.None, Duplicate: true);
            }
            var sameTransaction = outcome.ProviderTransactionId is null || ProviderTransactionId is null
                || string.Equals(outcome.ProviderTransactionId, ProviderTransactionId, StringComparison.Ordinal);
            return new PaymentUpdate(from, from, BookingAction.None, Duplicate: sameTransaction, ConflictingTransaction: !sameTransaction);
        }

        // Waiting for a person: later news is recorded by the callback log only.
        if (Status == PaymentStatus.ReconciliationRequired)
        {
            return new PaymentUpdate(from, from, BookingAction.None, Duplicate: true);
        }

        switch (outcome.Status)
        {
            case ProviderPaymentStatus.Succeeded:
                RememberTransaction(outcome.ProviderTransactionId);
                if (outcome.Amount != Amount || !string.Equals(outcome.CurrencyCode, CurrencyCode, StringComparison.OrdinalIgnoreCase))
                {
                    Fail(PaymentStatus.ReconciliationRequired, "AMOUNT_MISMATCH",
                        $"The provider reports {(outcome.Amount is { } paid ? $"{Money(paid)} {outcome.CurrencyCode}" : "no amount")} paid; " +
                        $"{Money(Amount)} {CurrencyCode} was due.");
                    return new PaymentUpdate(from, Status, BookingAction.Review);
                }
                if (Status is PaymentStatus.Failed or PaymentStatus.Cancelled)
                {
                    // Money after we gave up on it: never drop it silently.
                    Fail(PaymentStatus.ReconciliationRequired, "PAID_AFTER_FAILURE", "The provider reports success for a payment marked as failed.");
                    return new PaymentUpdate(from, Status, BookingAction.Review);
                }
                Status = PaymentStatus.Succeeded;
                VerifiedAtUtc = now;
                FailureCode = null;
                FailureMessage = null;
                return new PaymentUpdate(from, Status, BookingAction.Confirm);

            case ProviderPaymentStatus.Pending:
                if (Status is PaymentStatus.Initiated or PaymentStatus.VerificationFailed)
                {
                    Status = PaymentStatus.Pending;
                    RememberTransaction(outcome.ProviderTransactionId);
                }
                return new PaymentUpdate(from, Status, BookingAction.None, Duplicate: from == Status);

            case ProviderPaymentStatus.Failed:
            case ProviderPaymentStatus.Cancelled:
                if (Status is PaymentStatus.Failed or PaymentStatus.Cancelled)
                {
                    return new PaymentUpdate(from, from, BookingAction.None, Duplicate: true);
                }
                Fail(outcome.Status == ProviderPaymentStatus.Failed ? PaymentStatus.Failed : PaymentStatus.Cancelled,
                    outcome.FailureCode, outcome.FailureMessage);
                return new PaymentUpdate(from, Status, BookingAction.None);

            default:
                if (Status is PaymentStatus.Failed or PaymentStatus.Cancelled)
                {
                    return new PaymentUpdate(from, from, BookingAction.None, Duplicate: true);
                }
                Fail(PaymentStatus.VerificationFailed, outcome.FailureCode ?? "UNKNOWN", outcome.FailureMessage ?? "The provider's answer was not clear; checking again later.");
                return new PaymentUpdate(from, Status, BookingAction.None, Duplicate: from == Status);
        }
    }

    private void RememberTransaction(string? providerTransactionId)
    {
        if (!string.IsNullOrWhiteSpace(providerTransactionId))
        {
            ProviderTransactionId = Clip(providerTransactionId.Trim(), ProviderTransactionIdMaxLength);
        }
    }

    private void Fail(PaymentStatus to, string? code, string? message)
    {
        if (!PaymentStatusRules.CanMove(Status, to))
        {
            throw new DomainException(
                ErrorCodes.InvalidStatusTransition, $"A {Status} payment cannot become {to}.", ErrorType.Conflict);
        }
        Status = to;
        FailureCode = code is null ? null : Clip(code, FailureCodeMaxLength);
        FailureMessage = message is null ? null : Clip(message, FailureMessageMaxLength);
    }

    /// <summary>"1000.00" for NPR, "1000" for JPY: the currency's own decimal places.</summary>
    private string Money(decimal amount) =>
        amount.ToString($"F{(Currencies.IsKnown(CurrencyCode) ? Currencies.DecimalsOf(CurrencyCode) : 2)}", System.Globalization.CultureInfo.InvariantCulture);

    private static string Clip(string value, int max) => value.Length <= max ? value : value[..max];
}
