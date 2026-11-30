using EventFlow.Application.Payments;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace EventFlow.Infrastructure.Payments;

/// <summary>
/// Checks the "Payments" section at startup. An enabled eSewa needs its merchant code, secret key and
/// https URLs; in Production it may not point at eSewa's test environment (test money must never
/// stand in for real payments, FR-PAY-02).
/// </summary>
public sealed class PaymentOptionsValidator : IValidateOptions<PaymentOptions>
{
    private static readonly string[] UatHosts = [new Uri(EsewaOptions.UatFormUrl).Host, new Uri(EsewaOptions.UatStatusUrl).Host];

    private readonly IHostEnvironment _environment;

    public PaymentOptionsValidator(IHostEnvironment environment) => _environment = environment;

    public ValidateOptionsResult Validate(string? name, PaymentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var enabled = options.EnabledProviders.Select(p => p.Trim().ToLowerInvariant()).ToHashSet(StringComparer.Ordinal);
        if (!enabled.Contains(EsewaPaymentProvider.ProviderCode))
        {
            return ValidateOptionsResult.Success;
        }

        var esewa = options.Esewa;
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(esewa.ProductCode))
        {
            errors.Add("Payments:Esewa:ProductCode is required when eSewa is enabled.");
        }
        if (string.IsNullOrEmpty(esewa.SecretKey))
        {
            errors.Add("Payments:Esewa:SecretKey is required when eSewa is enabled (keep it in secret configuration).");
        }
        if (!IsHttps(esewa.FormUrl) || !IsHttps(esewa.StatusUrl))
        {
            errors.Add("Payments:Esewa:FormUrl and StatusUrl must be absolute https URLs.");
        }
        if (esewa.TimeoutSeconds is < 1 or > 120)
        {
            errors.Add("Payments:Esewa:TimeoutSeconds must be 1-120.");
        }
        if (_environment.IsProduction() && errors.Count == 0 && UsesTestEnvironment(esewa))
        {
            errors.Add("Payments:Esewa points at eSewa's test environment (UAT); set the production URLs and your merchant's product code and secret key.");
        }
        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }

    private static bool UsesTestEnvironment(EsewaOptions esewa) =>
        esewa.ProductCode == EsewaOptions.UatProductCode
        || esewa.SecretKey == EsewaOptions.UatSecretKey
        || UatHosts.Contains(new Uri(esewa.FormUrl).Host, StringComparer.OrdinalIgnoreCase)
        || UatHosts.Contains(new Uri(esewa.StatusUrl).Host, StringComparer.OrdinalIgnoreCase);

    private static bool IsHttps(string value) => Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;
}
