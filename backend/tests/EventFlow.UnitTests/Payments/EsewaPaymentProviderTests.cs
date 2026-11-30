using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Web;
using EventFlow.Application.Payments;
using EventFlow.Domain.Payments;
using EventFlow.Infrastructure.Payments;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace EventFlow.UnitTests.Payments;

/// <summary>The eSewa ePay v2 adapter against eSewa's documented formats (Phase 6.5).</summary>
public sealed class EsewaPaymentProviderTests : IDisposable
{
    private const string Reference = "EFP-ABCDEFGH2345";
    private static readonly CancellationToken None = CancellationToken.None;
    private static readonly Uri Success = new($"https://events.example.test/api/v1/payments/return/esewa/{Reference}");
    private static readonly Uri Failure = new($"https://events.example.test/api/v1/payments/return/esewa/{Reference}/failed");

    private readonly FakeEsewa _esewa = new();

    public void Dispose() => _esewa.Dispose();

    private EsewaPaymentProvider Provider(string productCode = EsewaOptions.UatProductCode) =>
        new(_esewa, Options.Create(new PaymentOptions
        {
            EnabledProviders = ["esewa"],
            Esewa = new EsewaOptions { ProductCode = productCode, SecretKey = EsewaOptions.UatSecretKey },
        }), NullLogger<EsewaPaymentProvider>.Instance);

    private static InitiatePaymentRequest Start(decimal amount = 1000m, int attempt = 1, string currency = "NPR") => new(
        Guid.NewGuid(), Reference, amount, currency, "EF-2K7M9QX2ABCD", "Kathmandu Tech Meetup (EF-2K7M9QX2ABCD)",
        new Uri("https://events.example.test/bookings/1"), new Uri("https://events.example.test/bookings/1?cancelled=1"),
        new PaymentCustomer("Asha", "asha@example.com", null), attempt, Success, Failure);

    private static VerifyPaymentRequest Verify(int attempts = 1, decimal amount = 1000m) => new(Reference, null, amount, "NPR", attempts);

    /// <summary>What eSewa appends to success_url: Base64 JSON signed over its signed_field_names.</summary>
    private static string SuccessData(
        string uuid = Reference, string status = "COMPLETE", string total = "1,000.0", string code = "0LD5CEH",
        string productCode = EsewaOptions.UatProductCode, string secret = EsewaOptions.UatSecretKey, Func<string, string>? tamper = null)
    {
        const string names = "transaction_code,status,total_amount,transaction_uuid,product_code,signed_field_names";
        var message = $"transaction_code={code},status={status},total_amount={total},transaction_uuid={uuid},product_code={productCode},signed_field_names={names}";
        var signature = Convert.ToBase64String(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(message)));
        var json = $$"""{"transaction_code":"{{code}}","status":"{{status}}","total_amount":"{{total}}","transaction_uuid":"{{uuid}}","product_code":"{{productCode}}","signed_field_names":"{{names}}","signature":"{{signature}}"}""";
        return Convert.ToBase64String(Encoding.UTF8.GetBytes((tamper ?? (j => j))(json)));
    }

    private static ProviderCallback Returned(string? data) => new(
        data is null ? new Dictionary<string, string>() : new Dictionary<string, string> { ["data"] = data },
        new Dictionary<string, string>(), new Dictionary<string, string>(), null);

    // ---- Start ---------------------------------------------------------------------------------------

    [Fact]
    public async Task Starting_posts_the_documented_form_signed_with_HMAC_SHA256_in_Base64()
    {
        var started = await Provider().InitiateAsync(Start(), None);

        started.HttpMethod.Should().Be("POST");
        started.RedirectUrl.Should().Be(new Uri("https://rc-epay.esewa.com.np/api/epay/main/v2/form"));
        started.FormFields.Should().Equal(new Dictionary<string, string>
        {
            ["amount"] = "1000",
            ["tax_amount"] = "0",
            ["total_amount"] = "1000",
            ["transaction_uuid"] = Reference,
            ["product_code"] = "EPAYTEST",
            ["product_service_charge"] = "0",
            ["product_delivery_charge"] = "0",
            ["success_url"] = Success.ToString(),
            ["failure_url"] = Failure.ToString(),
            ["signed_field_names"] = "total_amount,transaction_uuid,product_code",
            // openssl dgst -sha256 -hmac '8gBm/:&EnhH.1/q' -binary | base64, over
            // "total_amount=1000,transaction_uuid=EFP-ABCDEFGH2345,product_code=EPAYTEST"
            ["signature"] = "96p7N/t74LZ7rvqB3M+px4S++0JAPaN+vAck+qrvizI=",
        });
        started.ProviderReference.Should().BeNull();
    }

    [Fact]
    public async Task Each_trip_to_eSewa_gets_its_own_transaction_uuid_because_eSewa_refuses_repeats()
    {
        var third = await Provider().InitiateAsync(Start(1250.50m, attempt: 3), None);

        third.FormFields["transaction_uuid"].Should().Be($"{Reference}-3");
        third.FormFields["total_amount"].Should().Be("1250.5");
        third.FormFields["signature"].Should().Be("uxx5HL9PAZHE2S+uErCAb0A1bEGQpGX1SiKclPY3IoM=");
    }

    [Fact]
    public async Task Only_rupees_can_be_paid_with_eSewa()
    {
        var provider = Provider();
        provider.Capabilities.Currencies.Should().Equal("NPR");
        provider.Capabilities.IsSimulated.Should().BeFalse();
        await provider.Invoking(p => p.InitiateAsync(Start(currency: "USD"), None)).Should().ThrowAsync<InvalidOperationException>();
    }

    [Theory]
    [InlineData("EFP-ABCDEFGH2345", "EFP-ABCDEFGH2345")]
    [InlineData("EFP-ABCDEFGH2345-2", "EFP-ABCDEFGH2345")]
    [InlineData("EFP-ABCDEFGH2345-17", "EFP-ABCDEFGH2345")]
    [InlineData("EFP-234567892345", "EFP-234567892345")] // an all-digit code is not an attempt number
    [InlineData("EFP-ABCDEFGH2345-", "EFP-ABCDEFGH2345-")]
    [InlineData("EFP-ABCDEFGH2345-2a", "EFP-ABCDEFGH2345-2a")]
    public void A_transaction_uuid_maps_back_to_its_payment_reference(string uuid, string reference) =>
        EsewaPaymentProvider.MerchantReferenceOf(uuid).Should().Be(reference);

    // ---- Return (success_url data) ------------------------------------------------------------------

    [Fact]
    public async Task Signed_return_data_names_the_payment_and_the_eSewa_transaction()
    {
        var parsed = await Provider().ParseCallbackAsync(Returned(SuccessData(uuid: $"{Reference}-2")), None);

        parsed.Should().Be(new CallbackParseResult(true, Reference, "0LD5CEH", $"{Reference}-2:0LD5CEH:COMPLETE", null));
    }

    [Fact]
    public async Task Base64_plus_signs_turned_into_spaces_by_query_decoding_are_restored()
    {
        // Find return data whose Base64 has a '+', as real data often does.
        // ASCII gives '+' only for a '~' (or '>') as the third byte of a group, so try a few offsets.
        var data = Enumerable.Range(1, 3).Select(n => SuccessData(code: $"0LD{new string('~', n)}"))
            .First(d => d.Contains('+', StringComparison.Ordinal));
        var decoded = HttpUtility.ParseQueryString($"data={data}")["data"]!;
        decoded.Should().Contain(" ");

        (await Provider().ParseCallbackAsync(Returned(decoded), None)).Authentic.Should().BeTrue();
    }

    [Fact]
    public async Task Return_data_that_was_altered_or_signed_with_another_key_is_rejected()
    {
        var provider = Provider();

        var cheaper = SuccessData(tamper: j => j.Replace("\"1,000.0\"", "\"10.0\"", StringComparison.Ordinal));
        var otherKey = SuccessData(secret: "not-the-merchant-secret");
        var pending = SuccessData(tamper: j => j.Replace("\"COMPLETE\"", "\"PENDING\"", StringComparison.Ordinal));

        foreach (var data in new[] { cheaper, otherKey, pending })
        {
            var parsed = await provider.ParseCallbackAsync(Returned(data), None);
            parsed.Authentic.Should().BeFalse();
            parsed.RejectionReason.Should().Be("Bad signature.");
        }
    }

    [Fact]
    public async Task Return_data_for_another_merchant_is_rejected_even_if_correctly_signed()
    {
        var parsed = await Provider().ParseCallbackAsync(Returned(SuccessData(productCode: "NP-ES-OTHER")), None);

        parsed.Should().Be(CallbackParseResult.Reject("For another merchant."));
    }

    [Theory]
    [InlineData(null, "No data.")]
    [InlineData("", "No data, or too much.")]
    [InlineData("not base64 at all!", "Data is not Base64 JSON.")]
    [InlineData("WzEsMl0=", "Data is not an object.")] // [1,2]
    [InlineData("eyJzdGF0dXMiOiJDT01QTEVURSJ9", "Unsigned data.")] // {"status":"COMPLETE"}
    public async Task Malformed_return_data_is_rejected(string? data, string reason)
    {
        (await Provider().ParseCallbackAsync(Returned(data), None)).Should().Be(CallbackParseResult.Reject(reason));
    }

    [Fact]
    public async Task A_signature_that_leaves_out_the_payments_fields_is_rejected()
    {
        // Signed correctly, but only over the status: the amount and reference could be anything.
        const string message = "status=COMPLETE,signed_field_names=status,signed_field_names";
        var signature = Convert.ToBase64String(HMACSHA256.HashData(Encoding.UTF8.GetBytes(EsewaOptions.UatSecretKey), Encoding.UTF8.GetBytes(message)));
        var json = $$"""{"status":"COMPLETE","total_amount":"1.0","transaction_uuid":"{{Reference}}","product_code":"EPAYTEST","signed_field_names":"status,signed_field_names","signature":"{{signature}}"}""";

        var parsed = await Provider().ParseCallbackAsync(Returned(Convert.ToBase64String(Encoding.UTF8.GetBytes(json))), None);

        parsed.Should().Be(CallbackParseResult.Reject("The signature does not cover the payment's fields."));
    }

    // ---- Verify (status check) -----------------------------------------------------------------------

    [Fact]
    public async Task A_complete_transaction_is_a_success_with_eSewas_amount_and_reference()
    {
        _esewa.Set(Reference, "COMPLETE", "0007G36", "1000.0");

        var outcome = await Provider().VerifyAsync(Verify(), None);

        outcome.Should().Be(new PaymentOutcome(ProviderPaymentStatus.Succeeded, Reference, "0007G36", 1000m, "NPR"));
        _esewa.Requests.Should().ContainSingle().Which.ToString().Should().Be(
            $"https://rc.esewa.com.np/api/epay/transaction/status/?product_code=EPAYTEST&total_amount=1000&transaction_uuid={Reference}");
    }

    [Theory]
    [InlineData("PENDING", ProviderPaymentStatus.Pending, null)]
    [InlineData("AMBIGUOUS", ProviderPaymentStatus.Unknown, "ESEWA_AMBIGUOUS")]
    [InlineData("FULL_REFUND", ProviderPaymentStatus.Unknown, "ESEWA_REFUNDED")]
    [InlineData("PARTIAL_REFUND", ProviderPaymentStatus.Unknown, "ESEWA_REFUNDED")]
    [InlineData("CANCELED", ProviderPaymentStatus.Cancelled, "ESEWA_CANCELED")]
    [InlineData("NOT_FOUND", ProviderPaymentStatus.Cancelled, "ESEWA_NOT_FOUND")]
    [InlineData("SOMETHING_NEW", ProviderPaymentStatus.Unknown, "ESEWA_UNKNOWN_STATUS")]
    public async Task Each_documented_status_maps_to_an_outcome(string status, ProviderPaymentStatus expected, string? code)
    {
        _esewa.Set(Reference, status);

        var outcome = await Provider().VerifyAsync(Verify(), None);

        outcome.Status.Should().Be(expected);
        outcome.FailureCode.Should().Be(code);
    }

    [Fact]
    public async Task Every_trip_is_checked_so_money_paid_in_an_older_tab_is_found()
    {
        _esewa.Set(Reference, "COMPLETE", "0007G36");
        _esewa.Set($"{Reference}-2", "PENDING");
        // Attempt 3 was never posted to eSewa: NOT_FOUND.

        var outcome = await Provider().VerifyAsync(Verify(attempts: 3), None);

        outcome.Should().Be(new PaymentOutcome(ProviderPaymentStatus.Succeeded, Reference, "0007G36", 1000m, "NPR"));
        _esewa.Requests.Select(r => HttpUtility.ParseQueryString(r.Query)["transaction_uuid"])
            .Should().Equal($"{Reference}-3", $"{Reference}-2", Reference);
    }

    [Fact]
    public async Task A_payment_still_open_in_one_tab_stays_pending()
    {
        _esewa.Set($"{Reference}-2", "PENDING");

        (await Provider().VerifyAsync(Verify(attempts: 2), None)).Status.Should().Be(ProviderPaymentStatus.Pending);
    }

    [Fact]
    public async Task Paying_twice_reports_the_total_so_the_amount_check_sends_it_to_a_person()
    {
        _esewa.Set(Reference, "COMPLETE", "0007G36");
        _esewa.Set($"{Reference}-2", "COMPLETE", "0007G99");

        var outcome = await Provider().VerifyAsync(Verify(attempts: 2), None);

        outcome.Status.Should().Be(ProviderPaymentStatus.Succeeded);
        outcome.Amount.Should().Be(2000m);
        outcome.ProviderTransactionId.Should().Be("0007G99");
    }

    [Fact]
    public async Task Grouped_amounts_are_read_correctly()
    {
        _esewa.Set(Reference, "COMPLETE", "0007G36", "\"1,000.0\"");

        (await Provider().VerifyAsync(Verify(), None)).Amount.Should().Be(1000m);
    }

    [Fact]
    public async Task When_eSewa_cannot_answer_the_outcome_is_unknown_and_checked_again_later()
    {
        var provider = Provider();

        _esewa.Override = (HttpStatusCode.OK, """{ "code": 0, "error_message": "Service is currently unavailable" }""");
        (await provider.VerifyAsync(Verify(), None)).FailureCode.Should().Be("ESEWA_UNREACHABLE");

        _esewa.Override = (HttpStatusCode.BadGateway, "<html>Bad gateway</html>");
        (await provider.VerifyAsync(Verify(), None)).FailureCode.Should().Be("ESEWA_UNREACHABLE");

        _esewa.Override = null;
        _esewa.Unreachable = true;
        var outcome = await provider.VerifyAsync(Verify(), None);
        outcome.Status.Should().Be(ProviderPaymentStatus.Unknown);
        outcome.FailureCode.Should().Be("ESEWA_UNREACHABLE");
    }

    [Fact]
    public async Task An_answer_about_another_transaction_is_not_trusted()
    {
        _esewa.Override = (HttpStatusCode.OK, """{"product_code":"EPAYTEST","transaction_uuid":"EFP-SOMEONEELSE1","total_amount":1000.0,"status":"COMPLETE","ref_id":"0007G36"}""");

        (await Provider().VerifyAsync(Verify(), None)).Status.Should().Be(ProviderPaymentStatus.Unknown);
    }

    // ---- Refunds (no API: requested from eSewa, completed when the status check shows it) --------

    [Fact]
    public async Task A_refund_waits_for_eSewa_and_completes_when_the_status_check_reports_it()
    {
        var provider = Provider();
        _esewa.Set($"{Reference}-2", "COMPLETE", "0007G36");

        var requested = await provider.RefundAsync(new RefundPaymentRequest(Guid.NewGuid(), Reference, "0007G36", 1000m, "NPR", "Event cancelled.", 1000m, 2), None);

        requested.Should().Be(new RefundOutcome(ProviderRefundStatus.Pending, $"esewa-manual:{Reference}-2:1000:full", null));
        var lookup = new RefundLookup(Guid.NewGuid(), requested.ProviderRefundReference);
        (await provider.QueryRefundAsync(lookup, None)).Status.Should().Be(ProviderRefundStatus.Pending, "eSewa has not refunded it yet");

        _esewa.Set($"{Reference}-2", "PARTIAL_REFUND", "0007G36");
        (await provider.QueryRefundAsync(lookup, None)).Status.Should().Be(ProviderRefundStatus.Pending, "a partial refund does not finish a full one");

        _esewa.Set($"{Reference}-2", "FULL_REFUND", "0007G36");
        (await provider.QueryRefundAsync(lookup, None)).Should().Be(new RefundOutcome(ProviderRefundStatus.Succeeded, lookup.ProviderRefundReference, null));
    }

    [Fact]
    public async Task A_partial_refund_completes_on_PARTIAL_REFUND()
    {
        var provider = Provider();
        _esewa.Set(Reference, "COMPLETE", "0007G36");

        var requested = await provider.RefundAsync(new RefundPaymentRequest(Guid.NewGuid(), Reference, "0007G36", 400m, "NPR", "One place cancelled.", 1000m, 1), None);
        _esewa.Set(Reference, "PARTIAL_REFUND", "0007G36");

        requested.ProviderRefundReference.Should().Be($"esewa-manual:{Reference}:1000:partial");
        (await provider.QueryRefundAsync(new RefundLookup(Guid.NewGuid(), requested.ProviderRefundReference), None)).Status
            .Should().Be(ProviderRefundStatus.Succeeded);
    }

    [Fact]
    public async Task A_refund_fails_when_eSewa_has_no_completed_transaction_and_is_retried_when_unreachable()
    {
        var provider = Provider();
        var request = new RefundPaymentRequest(Guid.NewGuid(), Reference, null, 1000m, "NPR", "Event cancelled.", 1000m, 1);

        (await provider.RefundAsync(request, None)).Status.Should().Be(ProviderRefundStatus.Failed);

        _esewa.Unreachable = true;
        await provider.Invoking(p => p.RefundAsync(request, None)).Should().ThrowAsync<HttpRequestException>("the refund service retries it later");
        (await provider.QueryRefundAsync(new RefundLookup(Guid.NewGuid(), "SIMR-123"), None)).Status.Should().Be(ProviderRefundStatus.Failed);
    }

    // ---- Configuration -------------------------------------------------------------------------------

    private sealed class Env(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;

        public string ApplicationName { get; set; } = "EventFlow.Api";

        public string ContentRootPath { get; set; } = ".";

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private static ValidateOptionsResult Validate(string environment, EsewaOptions esewa, params string[] enabled) =>
        new PaymentOptionsValidator(new Env(environment)).Validate(null, new PaymentOptions { EnabledProviders = [.. enabled], Esewa = esewa });

    private static EsewaOptions Uat() => new() { ProductCode = EsewaOptions.UatProductCode, SecretKey = EsewaOptions.UatSecretKey };

    private static EsewaOptions Live() => new()
    {
        ProductCode = "NP-ES-EVENTFLOW",
        SecretKey = "merchant-secret",
        FormUrl = "https://epay.esewa.com.np/api/epay/main/v2/form",
        StatusUrl = "https://esewa.com.np/api/epay/transaction/status/",
    };

    [Fact]
    public void eSewa_settings_are_only_checked_when_eSewa_is_enabled()
    {
        Validate("Production", new EsewaOptions(), "simulated").Succeeded.Should().BeTrue();
        Validate("Development", new EsewaOptions(), "esewa").Failures.Should().Contain(f => f.Contains("ProductCode", StringComparison.Ordinal))
            .And.Contain(f => f.Contains("SecretKey", StringComparison.Ordinal));
        Validate("Development", Uat(), " ESewa ").Succeeded.Should().BeTrue();
    }

    [Fact]
    public void Production_refuses_eSewas_test_environment()
    {
        Validate("Production", Uat(), "esewa").Failures.Should().ContainSingle().Which.Should().Contain("test environment");
        Validate("Production", Live(), "esewa").Succeeded.Should().BeTrue();

        var testUrlsLiveCode = Live();
        testUrlsLiveCode.StatusUrl = EsewaOptions.UatStatusUrl;
        Validate("Production", testUrlsLiveCode, "esewa").Succeeded.Should().BeFalse();
    }

    [Fact]
    public void eSewa_endpoints_must_be_https()
    {
        var plain = Uat();
        plain.FormUrl = "http://rc-epay.esewa.com.np/api/epay/main/v2/form";

        Validate("Development", plain, "esewa").Failures.Should().ContainSingle().Which.Should().Contain("https");
    }
}
