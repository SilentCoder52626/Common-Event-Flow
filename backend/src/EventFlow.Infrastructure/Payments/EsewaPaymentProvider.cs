using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EventFlow.Application.Payments;
using EventFlow.Domain.Payments;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EventFlow.Infrastructure.Payments;

/// <summary>
/// eSewa ePay v2, built from eSewa's developer documentation (developer.esewa.com.np, "Epay"):
/// <list type="bullet">
/// <item>Start: the payer's browser POSTs a form to the ePay form URL. total_amount, transaction_uuid and
/// product_code are signed with HMAC-SHA256 (Base64) over "total_amount=…,transaction_uuid=…,product_code=…".</item>
/// <item>Return: eSewa sends the payer to success_url with "?data=" plus Base64 JSON, signed the same way over
/// the fields its signed_field_names lists. A failed or unfinished payment goes to failure_url with nothing.</item>
/// <item>Truth: the status check (GET with product_code, total_amount and transaction_uuid) answers PENDING,
/// COMPLETE, FULL_REFUND, PARTIAL_REFUND, AMBIGUOUS, NOT_FOUND or CANCELED.</item>
/// </list>
/// eSewa refuses a transaction_uuid it has seen before, so each trip to eSewa gets its own:
/// the payment's reference, then reference-2, reference-3… Verification asks about all of them, so
/// money paid in an older browser tab is never missed. ePay has no refund API: refunds are made by
/// eSewa on the merchant's request and are complete once the status check reports them.
/// </summary>
public sealed class EsewaPaymentProvider : IPaymentProvider
{
    public const string ProviderCode = "esewa";
    public const string HttpClientName = "esewa";

    /// <summary>Attempts asked about per verification, newest first.</summary>
    public const int MaxAttemptsChecked = 20;

    /// <summary>The success redirect's data is a few hundred bytes; anything far bigger is not from eSewa.</summary>
    private const int MaxDataLength = 8 * 1024;

    private const string Currency = "NPR";
    private const string RequestSignedFields = "total_amount,transaction_uuid,product_code";
    private const string ManualRefundPrefix = "esewa-manual";

    private readonly IHttpClientFactory _http;
    private readonly EsewaOptions _options;
    private readonly byte[] _secret;
    private readonly ILogger<EsewaPaymentProvider> _logger;

    public EsewaPaymentProvider(IHttpClientFactory http, IOptions<PaymentOptions> options, ILogger<EsewaPaymentProvider> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        _http = http;
        _options = options.Value.Esewa;
        _secret = Encoding.UTF8.GetBytes(_options.SecretKey);
        _logger = logger;
    }

    public string Code => ProviderCode;

    public PaymentProviderCapabilities Capabilities { get; } =
        new("eSewa", IsSimulated: false, SupportsRefunds: false, SupportsPartialRefunds: false, Currencies: [Currency]);

    // ---- Start ---------------------------------------------------------------------------------------

    public Task<PaymentInitiation> InitiateAsync(InitiatePaymentRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!string.Equals(request.CurrencyCode, Currency, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"eSewa takes {Currency} only.");
        }

        var uuid = TransactionUuid(request.MerchantReference, request.AttemptNumber);
        var total = FormatAmount(request.Amount);
        // All fields are required and none may be empty; unused charges are "0" (eSewa's documentation).
        var fields = new Dictionary<string, string>
        {
            ["amount"] = total,
            ["tax_amount"] = "0",
            ["total_amount"] = total,
            ["transaction_uuid"] = uuid,
            ["product_code"] = _options.ProductCode,
            ["product_service_charge"] = "0",
            ["product_delivery_charge"] = "0",
            ["success_url"] = request.GatewayReturnUrl.ToString(),
            ["failure_url"] = request.GatewayCancelUrl.ToString(),
            ["signed_field_names"] = RequestSignedFields,
            ["signature"] = Sign($"total_amount={total},transaction_uuid={uuid},product_code={_options.ProductCode}"),
        };
        return Task.FromResult(new PaymentInitiation(new Uri(_options.FormUrl), "POST", fields, null, null));
    }

    // ---- Verify --------------------------------------------------------------------------------------

    public async Task<PaymentOutcome> VerifyAsync(VerifyPaymentRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var reference = request.MerchantReference;
        var answers = new List<StatusAnswer>();
        try
        {
            foreach (var uuid in TransactionUuids(reference, request.AttemptCount))
            {
                answers.Add(await StatusAsync(uuid, request.ExpectedAmount, cancellationToken));
            }
        }
        catch (Exception ex) when (IsUnreachable(ex, cancellationToken))
        {
            _logger.LogWarning(ex, "eSewa status check for payment {Reference} failed", reference);
            return Unknown(reference, "ESEWA_UNREACHABLE", "eSewa could not be asked about this payment; checking again later.");
        }

        var completed = answers.Where(a => a.Status == "COMPLETE").ToList();
        if (completed.Count > 0)
        {
            if (completed.Count > 1)
            {
                // Reported as the total paid, so the amount check sends it to a person rather than confirming silently.
                _logger.LogWarning("eSewa reports payment {Reference} paid {Count} times ({Transactions})",
                    reference, completed.Count, string.Join(", ", completed.Select(a => a.TransactionUuid)));
            }
            var paid = completed.Any(a => a.TotalAmount is null) ? (decimal?)null : completed.Sum(a => a.TotalAmount!.Value);
            return new PaymentOutcome(ProviderPaymentStatus.Succeeded, reference, completed[0].RefId, paid, Currency);
        }
        if (answers.Any(a => a.Status == "PENDING"))
        {
            return new PaymentOutcome(ProviderPaymentStatus.Pending, reference);
        }
        if (answers.Any(a => a.Status == "AMBIGUOUS"))
        {
            return Unknown(reference, "ESEWA_AMBIGUOUS", "eSewa reports this payment as on hold; checking again later.");
        }
        if (answers.Any(a => a.Status is "FULL_REFUND" or "PARTIAL_REFUND"))
        {
            return Unknown(reference, "ESEWA_REFUNDED", "eSewa reports this payment as refunded; a person needs to check it.");
        }
        if (answers.Any(a => a.Status == "CANCELED"))
        {
            return new PaymentOutcome(ProviderPaymentStatus.Cancelled, reference, FailureCode: "ESEWA_CANCELED",
                FailureMessage: "eSewa cancelled or reversed the payment.");
        }
        if (answers.Count > 0 && answers.All(a => a.Status == "NOT_FOUND"))
        {
            // Before the form is posted, and after eSewa's session expires, eSewa knows nothing of it.
            return new PaymentOutcome(ProviderPaymentStatus.Cancelled, reference, FailureCode: "ESEWA_NOT_FOUND",
                FailureMessage: "The payment was not completed at eSewa (not started, or the eSewa session expired).");
        }
        return Unknown(reference, "ESEWA_UNKNOWN_STATUS",
            $"eSewa answered with a status this platform does not know ({string.Join(", ", answers.Select(a => a.Status).Distinct())}).");
    }

    // ---- Return (success_url) ----------------------------------------------------------------------

    /// <summary>
    /// The "data" eSewa adds to success_url: Base64 JSON whose signature covers the fields in its
    /// signed_field_names, in that order. Only the reference is taken from it; the outcome is then
    /// verified with the status check.
    /// </summary>
    public Task<CallbackParseResult> ParseCallbackAsync(ProviderCallback callback, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(callback);
        return Task.FromResult(Parse(callback));
    }

    private CallbackParseResult Parse(ProviderCallback callback)
    {
        if (!callback.Query.TryGetValue("data", out var data) && !callback.Form.TryGetValue("data", out data))
        {
            return CallbackParseResult.Reject("No data.");
        }
        // A '+' in Base64 arrives as a space when the query string is decoded.
        data = data.Trim().Replace(' ', '+');
        if (data.Length is 0 or > MaxDataLength)
        {
            return CallbackParseResult.Reject("No data, or too much.");
        }

        Dictionary<string, string> fields;
        try
        {
            using var json = JsonDocument.Parse(Convert.FromBase64String(data));
            if (json.RootElement.ValueKind != JsonValueKind.Object)
            {
                return CallbackParseResult.Reject("Data is not an object.");
            }
            fields = json.RootElement.EnumerateObject().ToDictionary(
                p => p.Name,
                p => p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString() ?? string.Empty : p.Value.GetRawText(),
                StringComparer.Ordinal);
        }
        catch (Exception ex) when (ex is FormatException or JsonException or ArgumentException)
        {
            return CallbackParseResult.Reject("Data is not Base64 JSON.");
        }

        if (!fields.TryGetValue("signed_field_names", out var signedNames) || !fields.TryGetValue("signature", out var signature))
        {
            return CallbackParseResult.Reject("Unsigned data.");
        }
        var names = signedNames.Split(',', StringSplitOptions.TrimEntries);
        string[] required = ["transaction_uuid", "product_code", "status", "total_amount"];
        if (required.Any(r => !names.Contains(r, StringComparer.Ordinal)) || names.Any(n => !fields.ContainsKey(n)))
        {
            return CallbackParseResult.Reject("The signature does not cover the payment's fields.");
        }
        if (!SignatureMatches(string.Join(',', names.Select(n => $"{n}={fields[n]}")), signature))
        {
            return CallbackParseResult.Reject("Bad signature.");
        }
        if (!string.Equals(fields["product_code"], _options.ProductCode, StringComparison.Ordinal))
        {
            return CallbackParseResult.Reject("For another merchant.");
        }

        var uuid = fields["transaction_uuid"];
        var transaction = fields.TryGetValue("transaction_code", out var code) && code.Length > 0 ? code : null;
        return new CallbackParseResult(true, MerchantReferenceOf(uuid), transaction, $"{uuid}:{transaction}:{fields["status"]}", null);
    }

    // ---- Refunds -------------------------------------------------------------------------------------

    /// <summary>
    /// ePay has no refund API. The refund is recorded as being processed, and a person asks eSewa (merchant
    /// portal or support) to refund it; <see cref="QueryRefundAsync"/> then sees it in the status check.
    /// The reference remembers which transaction to watch.
    /// </summary>
    public async Task<RefundOutcome> RefundAsync(RefundPaymentRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        StatusAnswer? paid = null;
        foreach (var uuid in TransactionUuids(request.MerchantReference, request.AttemptCount))
        {
            // Unreachable: thrown, and the refund is sent again later.
            var answer = await StatusAsync(uuid, request.PaymentAmount, cancellationToken);
            if (answer.Status is "COMPLETE" or "FULL_REFUND" or "PARTIAL_REFUND")
            {
                paid = answer;
                break;
            }
        }
        if (paid is null)
        {
            return new RefundOutcome(ProviderRefundStatus.Failed, null, "eSewa has no completed transaction for this payment to refund.");
        }

        var full = request.Amount >= request.PaymentAmount;
        var reference = string.Join(':', ManualRefundPrefix, paid.TransactionUuid, FormatAmount(request.PaymentAmount), full ? "full" : "partial");
        _logger.LogWarning(
            "eSewa refund needed: {Amount} {Currency} of transaction {Transaction} (eSewa ref {RefId}, payment {Reference}). " +
            "eSewa has no refund API; ask eSewa to refund it. The refund completes when eSewa's status check reports it.",
            request.Amount, request.CurrencyCode, paid.TransactionUuid, paid.RefId, request.MerchantReference);
        return new RefundOutcome(ProviderRefundStatus.Pending, reference, null);
    }

    public async Task<RefundOutcome> QueryRefundAsync(RefundLookup request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var parts = request.ProviderRefundReference?.Split(':');
        if (parts is not [ManualRefundPrefix, var uuid, var total, var kind]
            || !decimal.TryParse(total, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount))
        {
            return new RefundOutcome(ProviderRefundStatus.Failed, request.ProviderRefundReference, "Not an eSewa refund this platform recorded.");
        }

        var answer = await StatusAsync(uuid, amount, cancellationToken);
        var done = answer.Status == "FULL_REFUND" || (kind == "partial" && answer.Status == "PARTIAL_REFUND");
        return new RefundOutcome(done ? ProviderRefundStatus.Succeeded : ProviderRefundStatus.Pending, request.ProviderRefundReference, null);
    }

    // ---- eSewa conventions ---------------------------------------------------------------------------

    /// <summary>The transaction_uuid of an attempt: the reference itself, then reference-2, reference-3…</summary>
    public static string TransactionUuid(string merchantReference, int attemptNumber) =>
        attemptNumber <= 1 ? merchantReference : $"{merchantReference}-{attemptNumber.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>The payment reference a transaction_uuid belongs to (the inverse of <see cref="TransactionUuid"/>).</summary>
    public static string MerchantReferenceOf(string transactionUuid)
    {
        ArgumentNullException.ThrowIfNull(transactionUuid);
        var cut = transactionUuid.LastIndexOf('-');
        // References contain a hyphen of their own ("EFP-…"); only a numeric segment after a second one is an attempt.
        return cut > 0 && transactionUuid.LastIndexOf('-', cut - 1) >= 0 && cut < transactionUuid.Length - 1
            && transactionUuid.AsSpan(cut + 1).IndexOfAnyExceptInRange('0', '9') < 0
            ? transactionUuid[..cut]
            : transactionUuid;
    }

    /// <summary>Amounts as eSewa's examples write them: invariant, no grouping, no needless decimals ("100", "110.5").</summary>
    public static string FormatAmount(decimal amount) => amount.ToString("0.##", CultureInfo.InvariantCulture);

    private static IEnumerable<string> TransactionUuids(string merchantReference, int attemptCount)
    {
        var newest = Math.Max(attemptCount, 1);
        for (var n = newest; n >= 1 && n > newest - MaxAttemptsChecked; n--)
        {
            yield return TransactionUuid(merchantReference, n);
        }
    }

    private string Sign(string message) => Convert.ToBase64String(HMACSHA256.HashData(_secret, Encoding.UTF8.GetBytes(message)));

    private bool SignatureMatches(string message, string signature)
    {
        Span<byte> given = stackalloc byte[64];
        return Convert.TryFromBase64String(signature.Trim(), given, out var length)
            && CryptographicOperations.FixedTimeEquals(given[..length], HMACSHA256.HashData(_secret, Encoding.UTF8.GetBytes(message)));
    }

    private sealed record StatusAnswer(string TransactionUuid, string Status, string? RefId, decimal? TotalAmount);

    /// <summary>One status check. Throws HttpRequestException when eSewa cannot answer (including its own error answers).</summary>
    private async Task<StatusAnswer> StatusAsync(string uuid, decimal expectedAmount, CancellationToken cancellationToken)
    {
        var url = $"{_options.StatusUrl}?product_code={Uri.EscapeDataString(_options.ProductCode)}" +
            $"&total_amount={Uri.EscapeDataString(FormatAmount(expectedAmount))}&transaction_uuid={Uri.EscapeDataString(uuid)}";
        using var client = _http.CreateClient(HttpClientName);
        using var response = await client.GetAsync(new Uri(url), cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        using var json = JsonDocument.Parse(body.Length == 0 ? "{}" : body);
        var root = json.RootElement;
        if (!response.IsSuccessStatusCode || root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("status", out var status) || status.ValueKind != JsonValueKind.String)
        {
            var message = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("error_message", out var e) ? e.ToString() : "no status";
            throw new HttpRequestException($"eSewa status check answered {(int)response.StatusCode}: {message}.");
        }
        if (root.TryGetProperty("transaction_uuid", out var echoed) && echoed.ValueKind == JsonValueKind.String
            && !string.Equals(echoed.GetString(), uuid, StringComparison.Ordinal))
        {
            throw new HttpRequestException("eSewa answered about another transaction.");
        }

        var refId = root.TryGetProperty("ref_id", out var r) && r.ValueKind == JsonValueKind.String ? r.GetString() : null;
        return new StatusAnswer(uuid, status.GetString()!.Trim().ToUpperInvariant(), string.IsNullOrWhiteSpace(refId) ? null : refId, ParseAmount(root));
    }

    /// <summary>total_amount as a number (100.0) or a string, possibly grouped ("1,000.0").</summary>
    private static decimal? ParseAmount(JsonElement root)
    {
        if (!root.TryGetProperty("total_amount", out var value))
        {
            return null;
        }
        if (value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var number))
        {
            return number;
        }
        return value.ValueKind == JsonValueKind.String
            && decimal.TryParse(value.GetString()?.Replace(",", string.Empty, StringComparison.Ordinal), NumberStyles.Number, CultureInfo.InvariantCulture, out var text)
            ? text
            : null;
    }

    private static bool IsUnreachable(Exception ex, CancellationToken cancellationToken) =>
        ex is HttpRequestException or JsonException || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested);

    private static PaymentOutcome Unknown(string reference, string code, string message) =>
        new(ProviderPaymentStatus.Unknown, reference, FailureCode: code, FailureMessage: message);
}
