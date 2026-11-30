using EventFlow.Domain.Payments;

namespace EventFlow.Application.Payments;

/// <summary>
/// One payment provider (simulated, Khalti, eSewa…), behind which its own signatures, redirects and
/// callback formats stay hidden (PRD §11.4). Each adapter follows that provider's current official
/// documentation; no two are assumed to share a callback contract. Adapters report facts; the
/// payment's own rules (Payment.ApplyOutcome) decide what they mean.
/// </summary>
public interface IPaymentProvider
{
    /// <summary>Stable lower-case code, stored with each payment: "simulated", "khalti", "esewa".</summary>
    string Code { get; }

    PaymentProviderCapabilities Capabilities { get; }

    /// <summary>Starts a payment at the provider and says where to send the payer.</summary>
    Task<PaymentInitiation> InitiateAsync(InitiatePaymentRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// Asks the provider, server to server, what happened to a payment (FR-PAY-06). Used after the payer
    /// returns and after a callback: neither is trusted on its own.
    /// </summary>
    Task<PaymentOutcome> VerifyAsync(VerifyPaymentRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// Checks a callback's authenticity (signature, merchant) and extracts which payment it is about. It
    /// does not decide the outcome: the caller then verifies with <see cref="VerifyAsync"/>.
    /// </summary>
    Task<CallbackParseResult> ParseCallbackAsync(ProviderCallback callback, CancellationToken cancellationToken);

    /// <summary>Starts a refund of all or part of a successful payment.</summary>
    Task<RefundOutcome> RefundAsync(RefundPaymentRequest request, CancellationToken cancellationToken);

    /// <summary>How a refund started earlier is going.</summary>
    Task<RefundOutcome> QueryRefundAsync(RefundLookup request, CancellationToken cancellationToken);
}

/// <summary>What an adapter can do. Simulated: test money only, never enabled in production (FR-PAY-02).</summary>
public sealed record PaymentProviderCapabilities(
    string DisplayName,
    bool IsSimulated,
    bool SupportsRefunds,
    bool SupportsPartialRefunds,
    IReadOnlyCollection<string> Currencies);

public sealed record PaymentCustomer(string Name, string Email, string? Phone);

public sealed record InitiatePaymentRequest(
    Guid PaymentId,
    string MerchantReference,
    decimal Amount,
    string CurrencyCode,
    string BookingNumber,
    string Description,
    Uri ReturnUrl,
    Uri CancelUrl,
    PaymentCustomer Customer);

/// <summary>
/// Where the payer goes next: a URL to open, or (for providers that need it, like eSewa) a form to
/// post there. ProviderReference is the provider's own id for this payment session, if any.
/// </summary>
public sealed record PaymentInitiation(
    Uri RedirectUrl,
    string HttpMethod,
    IReadOnlyDictionary<string, string> FormFields,
    string? ProviderReference,
    DateTimeOffset? ExpiresAtUtc);

public sealed record VerifyPaymentRequest(
    string MerchantReference,
    string? ProviderReference,
    decimal ExpectedAmount,
    string CurrencyCode);

/// <summary>A raw callback as received: whichever parts the provider uses.</summary>
public sealed record ProviderCallback(
    IReadOnlyDictionary<string, string> Query,
    IReadOnlyDictionary<string, string> Form,
    IReadOnlyDictionary<string, string> Headers,
    string? Body)
{
    /// <summary>Everything that arrived, in a stable order, for hashing in the callback log.</summary>
    public string RawForHashing()
    {
        static string Join(IReadOnlyDictionary<string, string> values) =>
            string.Join('&', values.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key}={p.Value}"));
        return $"q:{Join(Query)}\nf:{Join(Form)}\nb:{Body}";
    }
}

/// <summary>Authentic: the signature (or equivalent) checked out. Then the references say which payment.</summary>
public sealed record CallbackParseResult(
    bool Authentic,
    string? MerchantReference,
    string? ProviderReference,
    string? ExternalEventId,
    string? RejectionReason)
{
    public static CallbackParseResult Reject(string reason) => new(false, null, null, null, reason);
}

public sealed record RefundPaymentRequest(
    Guid RefundId,
    string MerchantReference,
    string? ProviderTransactionId,
    decimal Amount,
    string CurrencyCode,
    string Reason);

public sealed record RefundLookup(Guid RefundId, string? ProviderRefundReference);

public enum ProviderRefundStatus
{
    Pending,
    Succeeded,
    Failed,
}

public sealed record RefundOutcome(ProviderRefundStatus Status, string? ProviderRefundReference, string? FailureMessage);

/// <summary>The providers this deployment may use.</summary>
public interface IPaymentProviderRegistry
{
    /// <summary>The enabled providers, for choosing at checkout.</summary>
    IReadOnlyList<IPaymentProvider> Enabled { get; }

    /// <summary>The enabled provider with this code; PAYMENT_PROVIDER_UNAVAILABLE if it is unknown or turned off.</summary>
    IPaymentProvider Get(string code);
}

/// <summary>"Payments" section: which providers are on. Off unless listed, so nothing is enabled by accident.</summary>
public sealed class PaymentOptions
{
    public const string SectionName = "Payments";

    /// <summary>Provider codes to enable, e.g. ["simulated"]. The simulated provider is refused in Production.</summary>
    public List<string> EnabledProviders { get; set; } = [];

    /// <summary>
    /// Signs the simulated gateway's callbacks. Test money only, and the simulated provider is never
    /// available in production, so the built-in default is acceptable; set your own if you like.
    /// </summary>
    public string SimulatedWebhookSecret { get; set; } = "simulated-gateway-test-money-only";
}
