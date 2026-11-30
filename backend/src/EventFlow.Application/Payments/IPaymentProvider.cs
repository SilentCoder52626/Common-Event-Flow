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

/// <summary>
/// ReturnUrl and CancelUrl are web-app pages for the payer. GatewayReturnUrl and GatewayCancelUrl are
/// the platform's own return endpoint, for providers that send the payer back with signed data the
/// server must read first (eSewa). AttemptNumber counts trips to the provider for this payment, for
/// providers that need a new transaction id on each trip.
/// </summary>
public sealed record InitiatePaymentRequest(
    Guid PaymentId,
    string MerchantReference,
    decimal Amount,
    string CurrencyCode,
    string BookingNumber,
    string Description,
    Uri ReturnUrl,
    Uri CancelUrl,
    PaymentCustomer Customer,
    int AttemptNumber,
    Uri GatewayReturnUrl,
    Uri GatewayCancelUrl);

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

/// <summary>AttemptCount: how many trips to the provider this payment has had (each may have its own provider transaction).</summary>
public sealed record VerifyPaymentRequest(
    string MerchantReference,
    string? ProviderReference,
    decimal ExpectedAmount,
    string CurrencyCode,
    int AttemptCount);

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

/// <summary>PaymentAmount is the whole payment; Amount is what to refund now. AttemptCount as for verification.</summary>
public sealed record RefundPaymentRequest(
    Guid RefundId,
    string MerchantReference,
    string? ProviderTransactionId,
    decimal Amount,
    string CurrencyCode,
    string Reason,
    decimal PaymentAmount,
    int AttemptCount);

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

    /// <summary>eSewa ePay v2 ("Payments:Esewa"); used when "esewa" is enabled.</summary>
    public EsewaOptions Esewa { get; set; } = new();
}

/// <summary>
/// eSewa ePay v2 merchant settings (developer.esewa.com.np, "Epay"). The URL defaults are eSewa's test
/// environment (UAT); production needs eSewa's production URLs and the merchant's own product code and
/// secret key, which belong in secret configuration only.
/// </summary>
public sealed class EsewaOptions
{
    /// <summary>eSewa's published UAT merchant code and secret key: test money only, refused in Production.</summary>
    public const string UatProductCode = "EPAYTEST";
    public const string UatSecretKey = "8gBm/:&EnhH.1/q";
    public const string UatFormUrl = "https://rc-epay.esewa.com.np/api/epay/main/v2/form";
    public const string UatStatusUrl = "https://rc.esewa.com.np/api/epay/transaction/status/";

    /// <summary>The merchant code eSewa issued ("product_code").</summary>
    public string ProductCode { get; set; } = string.Empty;

    /// <summary>The HMAC-SHA256 secret key eSewa issued.</summary>
    public string SecretKey { get; set; } = string.Empty;

    /// <summary>Where the payer's browser posts the payment form.</summary>
    public string FormUrl { get; set; } = UatFormUrl;

    /// <summary>The server-to-server transaction status check.</summary>
    public string StatusUrl { get; set; } = UatStatusUrl;

    /// <summary>How long to wait for the status check.</summary>
    public int TimeoutSeconds { get; set; } = 15;
}
