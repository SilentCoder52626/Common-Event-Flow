using System.Security.Cryptography;
using System.Text.Json;
using EventFlow.Application.Payments;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Payments;
using EventFlow.Infrastructure.Email;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Options;

namespace EventFlow.Infrastructure.Payments;

/// <summary>
/// A pretend payment provider for development, tests and demonstrations (FR-PAY-02). It behaves like a
/// redirect-and-verify gateway: starting a payment sends the payer to its page (in the web app), the
/// payer chooses pay, fail or cancel there, and the platform then verifies server to server. Its own
/// records live in the distributed cache, apart from the platform's tables, as a real provider's would.
/// It is marked simulated, so the registry never offers it in production.
/// </summary>
public sealed class SimulatedPaymentProvider : IPaymentProvider, ISimulatedGateway
{
    public const string ProviderCode = "simulated";
    private static readonly TimeSpan SessionLifetime = TimeSpan.FromDays(2);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly IDistributedCache _store;
    private readonly AppUrlOptions _urls;

    public SimulatedPaymentProvider(IDistributedCache store, IOptions<AppUrlOptions> urls)
    {
        _store = store;
        _urls = urls.Value;
    }

    public string Code => ProviderCode;

    public PaymentProviderCapabilities Capabilities { get; } =
        new("Simulated payment (test money)", IsSimulated: true, SupportsRefunds: true, SupportsPartialRefunds: true, Currencies: ["NPR", "INR", "USD", "EUR", "GBP", "AUD", "JPY", "KWD"]);

    private sealed record State(
        string MerchantReference, string BookingNumber, decimal Amount, string CurrencyCode, string Status,
        string? TransactionId, decimal? PaidAmount, string ReturnUrl, string CancelUrl);

    public async Task<PaymentInitiation> InitiateAsync(InitiatePaymentRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var state = new State(request.MerchantReference, request.BookingNumber, request.Amount, request.CurrencyCode, "Pending",
            null, null, request.ReturnUrl.ToString(), request.CancelUrl.ToString());
        await SaveAsync(state, cancellationToken);
        var page = new Uri($"{_urls.WebBaseUrl.TrimEnd('/')}/pay/simulated/{Uri.EscapeDataString(request.MerchantReference)}");
        return new PaymentInitiation(page, "GET", new Dictionary<string, string>(), null, null);
    }

    public async Task<PaymentOutcome> VerifyAsync(VerifyPaymentRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var state = await LoadAsync(request.MerchantReference, cancellationToken);
        if (state is null)
        {
            return new PaymentOutcome(ProviderPaymentStatus.Unknown, request.MerchantReference, FailureCode: "SIM_UNKNOWN", FailureMessage: "The simulated gateway has no record of this payment.");
        }
        return state.Status switch
        {
            "Paid" => new PaymentOutcome(ProviderPaymentStatus.Succeeded, state.MerchantReference, state.TransactionId, state.PaidAmount ?? state.Amount, state.CurrencyCode),
            "Failed" => new PaymentOutcome(ProviderPaymentStatus.Failed, state.MerchantReference, state.TransactionId, FailureCode: "SIM_DECLINED", FailureMessage: "The simulated payment was declined."),
            "Cancelled" => new PaymentOutcome(ProviderPaymentStatus.Cancelled, state.MerchantReference, FailureCode: "SIM_CANCELLED", FailureMessage: "The payer cancelled the simulated payment."),
            _ => new PaymentOutcome(ProviderPaymentStatus.Pending, state.MerchantReference),
        };
    }

    public Task<CallbackParseResult> ParseCallbackAsync(ProviderCallback callback, CancellationToken cancellationToken) =>
        Task.FromResult(CallbackParseResult.Reject("The simulated provider does not send callbacks; verify instead."));

    public Task<RefundOutcome> RefundAsync(RefundPaymentRequest request, CancellationToken cancellationToken) =>
        Task.FromResult(new RefundOutcome(ProviderRefundStatus.Succeeded, $"SIMR-{Random(10)}", null));

    public Task<RefundOutcome> QueryRefundAsync(RefundLookup request, CancellationToken cancellationToken) =>
        Task.FromResult(new RefundOutcome(ProviderRefundStatus.Succeeded, request.ProviderRefundReference, null));

    public async Task<SimulatedSession?> GetAsync(string merchantReference, CancellationToken cancellationToken)
    {
        var state = await LoadAsync(merchantReference, cancellationToken);
        return state is null
            ? null
            : new SimulatedSession(state.MerchantReference, state.BookingNumber, state.Amount, state.CurrencyCode, state.Status,
                new Uri(state.ReturnUrl), new Uri(state.CancelUrl));
    }

    public async Task<Uri> CompleteAsync(string merchantReference, SimulatedChoice choice, decimal? paidAmount, CancellationToken cancellationToken)
    {
        var state = await LoadAsync(merchantReference, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "No simulated payment with this reference.", ErrorType.NotFound);
        if (state.Status != "Pending")
        {
            // Like a real gateway: a finished session stays finished; going back to it just returns the payer.
            return new Uri(state.Status == "Cancelled" ? state.CancelUrl : state.ReturnUrl);
        }
        if (paidAmount is < 0m)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The paid amount cannot be negative.", ErrorType.Validation,
                new Dictionary<string, string[]> { ["paidAmount"] = ["Must be 0 or more."] });
        }

        var next = choice switch
        {
            SimulatedChoice.Pay => state with { Status = "Paid", TransactionId = $"SIM-{Random(12)}", PaidAmount = paidAmount },
            SimulatedChoice.Fail => state with { Status = "Failed", TransactionId = $"SIM-{Random(12)}" },
            _ => state with { Status = "Cancelled" },
        };
        await SaveAsync(next, cancellationToken);
        return new Uri(choice == SimulatedChoice.Cancel ? state.CancelUrl : state.ReturnUrl);
    }

    private static string Key(string reference) => $"simulated-gateway:{reference}";

    private async Task<State?> LoadAsync(string reference, CancellationToken cancellationToken)
    {
        var json = await _store.GetStringAsync(Key(reference), cancellationToken);
        return json is null ? null : JsonSerializer.Deserialize<State>(json, Json);
    }

    private Task SaveAsync(State state, CancellationToken cancellationToken) =>
        _store.SetStringAsync(Key(state.MerchantReference), JsonSerializer.Serialize(state, Json),
            new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = SessionLifetime }, cancellationToken);

    private static string Random(int length)
    {
        const string alphabet = "23456789ABCDEFGHJKMNPQRSTVWXYZ";
        return string.Create(length, 0, (span, _) =>
        {
            for (var i = 0; i < span.Length; i++)
            {
                span[i] = alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)];
            }
        });
    }
}
