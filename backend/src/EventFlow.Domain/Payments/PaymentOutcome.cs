namespace EventFlow.Domain.Payments;

/// <summary>What a provider says happened, as normalized by its adapter.</summary>
public enum ProviderPaymentStatus
{
    Succeeded,
    Pending,
    Failed,
    Cancelled,

    /// <summary>The provider could not be asked, or its answer was not understood.</summary>
    Unknown,
}

/// <summary>
/// A verified provider answer about one payment (from server-to-server verification or a status
/// query; never from the payer's browser alone, FR-PAY-06). Amount and currency are what the
/// provider says was paid, compared against the payment before anything is confirmed (FR-PAY-07).
/// </summary>
public sealed record PaymentOutcome(
    ProviderPaymentStatus Status,
    string MerchantReference,
    string? ProviderTransactionId = null,
    decimal? Amount = null,
    string? CurrencyCode = null,
    string? FailureCode = null,
    string? FailureMessage = null);

/// <summary>
/// What applying an outcome did. Duplicate: the same news again, nothing changed (FR-PAY-08).
/// ConflictingTransaction: the provider reports a different successful transaction for a payment
/// that already has one (e.g. paid twice); nothing changed, and it needs a person.
/// </summary>
public sealed record PaymentUpdate(
    PaymentStatus From,
    PaymentStatus To,
    BookingAction BookingAction,
    bool Duplicate = false,
    bool ConflictingTransaction = false)
{
    public bool Changed => From != To;
}
