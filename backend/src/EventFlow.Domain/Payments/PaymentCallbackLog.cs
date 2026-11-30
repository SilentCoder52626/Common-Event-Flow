using System.Security.Cryptography;
using System.Text;

namespace EventFlow.Domain.Payments;

/// <summary>
/// Every callback or webhook a provider sends, as evidence and for replay detection (PRD §12.5,
/// FR-PAY-08). Only a SHA-256 hash of the payload is kept, never the payload itself, which may carry
/// sensitive data (PRD §12.5: no full sensitive authentication payloads).
/// </summary>
public sealed class PaymentCallbackLog
{
    public const int ExternalEventIdMaxLength = 200;
    public const int HashLength = 64;
    public const int FailureReasonMaxLength = 500;

    private PaymentCallbackLog()
    {
        // for EF Core
    }

    public Guid Id { get; private set; } = Guid.NewGuid();

    public string Provider { get; private set; } = string.Empty;

    /// <summary>The provider's id for this event or transaction, when it gives one.</summary>
    public string? ExternalEventId { get; private set; }

    /// <summary>Hex SHA-256 of the raw payload.</summary>
    public string PayloadHash { get; private set; } = string.Empty;

    /// <summary>The payment it was about, once known.</summary>
    public Guid? PaymentId { get; private set; }

    public DateTimeOffset ReceivedAtUtc { get; private set; }

    public CallbackProcessingStatus ProcessingStatus { get; private set; }

    public string? FailureReason { get; private set; }

    public static PaymentCallbackLog Receive(string provider, string rawPayload, string? externalEventId, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(provider);
        ArgumentNullException.ThrowIfNull(rawPayload);
        return new PaymentCallbackLog
        {
            Provider = provider.Trim().ToLowerInvariant(),
            ExternalEventId = string.IsNullOrWhiteSpace(externalEventId) ? null : Clip(externalEventId.Trim(), ExternalEventIdMaxLength),
            PayloadHash = Hash(rawPayload),
            ReceivedAtUtc = now,
            ProcessingStatus = CallbackProcessingStatus.Received,
        };
    }

    public static string Hash(string rawPayload) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawPayload))).ToLowerInvariant();

    /// <summary>The provider's event id, once the adapter has read it from the callback.</summary>
    public void Identify(string? externalEventId)
    {
        if (!string.IsNullOrWhiteSpace(externalEventId))
        {
            ExternalEventId = Clip(externalEventId.Trim(), ExternalEventIdMaxLength);
        }
    }

    public void Processed(Guid paymentId)
    {
        PaymentId = paymentId;
        ProcessingStatus = CallbackProcessingStatus.Processed;
    }

    public void Duplicate(Guid? paymentId)
    {
        PaymentId = paymentId;
        ProcessingStatus = CallbackProcessingStatus.Duplicate;
    }

    public void Rejected(string reason) => Finish(CallbackProcessingStatus.Rejected, reason);

    public void Failed(string reason) => Finish(CallbackProcessingStatus.Failed, reason);

    private void Finish(CallbackProcessingStatus status, string reason)
    {
        ProcessingStatus = status;
        FailureReason = Clip(reason, FailureReasonMaxLength);
    }

    private static string Clip(string value, int max) => value.Length <= max ? value : value[..max];
}
