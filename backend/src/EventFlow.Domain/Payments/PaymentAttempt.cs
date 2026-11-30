namespace EventFlow.Domain.Payments;

/// <summary>
/// One trip to the provider for a payment (PRD §12.5). The idempotency key makes a retried request
/// find this attempt instead of starting another.
/// </summary>
public sealed class PaymentAttempt
{
    public const int IdempotencyKeyMaxLength = 100;
    public const int ReferenceMaxLength = 200;
    public const int RedirectUrlMaxLength = 2000;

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

    /// <summary>Where the payer was sent, so a retried request returns the same place (no second provider session).</summary>
    public string? RedirectUrl { get; private set; }

    /// <summary>"GET", or "POST" with <see cref="RedirectFieldsJson"/> as the form (e.g. eSewa).</summary>
    public string? RedirectMethod { get; private set; }

    /// <summary>Form fields for a POST redirect, as JSON. Only what the payer's browser sends to the provider anyway.</summary>
    public string? RedirectFieldsJson { get; private set; }

    public bool HasRedirect => RedirectUrl is not null;

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public void RecordRequest(string? requestReference, string? providerResponseReference)
    {
        RequestReference = Clip(requestReference);
        ProviderResponseReference = Clip(providerResponseReference);
    }

    /// <summary>Remembers the provider's answer to starting this attempt.</summary>
    public void RecordRedirect(string redirectUrl, string method, string? fieldsJson)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(redirectUrl);
        if (redirectUrl.Length > RedirectUrlMaxLength)
        {
            throw new ArgumentException("Redirect URL is too long.", nameof(redirectUrl));
        }
        RedirectUrl = redirectUrl;
        RedirectMethod = method.ToUpperInvariant();
        RedirectFieldsJson = fieldsJson;
    }

    public void Complete(bool succeeded) => Status = succeeded ? PaymentAttemptStatus.Succeeded : PaymentAttemptStatus.Failed;

    private static string? Clip(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Length <= ReferenceMaxLength ? value : value[..ReferenceMaxLength];
}
