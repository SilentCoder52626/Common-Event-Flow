namespace EventFlow.Domain.Payments;

/// <summary>
/// One trip to the provider for a payment (PRD §12.5). The idempotency key makes a retried request
/// find this attempt instead of starting another.
/// </summary>
public sealed class PaymentAttempt
{
    public const int IdempotencyKeyMaxLength = 100;
    public const int ReferenceMaxLength = 200;

    private PaymentAttempt()
    {
        // for EF Core
    }

    internal PaymentAttempt(Guid paymentId, int attemptNumber, string idempotencyKey, DateTimeOffset now)
    {
        PaymentId = paymentId;
        AttemptNumber = attemptNumber;
        IdempotencyKey = idempotencyKey.Length <= IdempotencyKeyMaxLength
            ? idempotencyKey
            : throw new ArgumentException("Idempotency key is too long.", nameof(idempotencyKey));
        Status = PaymentAttemptStatus.Started;
        CreatedAtUtc = now;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();

    public Guid PaymentId { get; private set; }

    /// <summary>1, 2, 3… within the payment.</summary>
    public int AttemptNumber { get; private set; }

    public string IdempotencyKey { get; private set; } = string.Empty;

    /// <summary>What we sent the provider (its request id or our reference), for support.</summary>
    public string? RequestReference { get; private set; }

    /// <summary>What the provider answered with (e.g. its payment session id).</summary>
    public string? ProviderResponseReference { get; private set; }

    public PaymentAttemptStatus Status { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public void RecordRequest(string? requestReference, string? providerResponseReference)
    {
        RequestReference = Clip(requestReference);
        ProviderResponseReference = Clip(providerResponseReference);
    }

    public void Complete(bool succeeded) => Status = succeeded ? PaymentAttemptStatus.Succeeded : PaymentAttemptStatus.Failed;

    private static string? Clip(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Length <= ReferenceMaxLength ? value : value[..ReferenceMaxLength];
}
