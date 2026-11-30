using EventFlow.Application.Payments;
using EventFlow.Domain.Common.Errors;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace EventFlow.Infrastructure.Payments;

/// <summary>
/// The adapters that are registered and switched on in configuration. A simulated provider is never
/// served in Production, whatever the configuration says (FR-PAY-02, PRD acceptance 13).
/// </summary>
public sealed class PaymentProviderRegistry : IPaymentProviderRegistry
{
    private readonly Dictionary<string, IPaymentProvider> _enabled;

    public PaymentProviderRegistry(IEnumerable<IPaymentProvider> providers, IOptions<PaymentOptions> options, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(providers);
        var wanted = options.Value.EnabledProviders.Select(c => c.Trim().ToLowerInvariant()).ToHashSet(StringComparer.Ordinal);
        _enabled = providers
            .Where(p => wanted.Contains(p.Code))
            .Where(p => !(p.Capabilities.IsSimulated && environment.IsProduction()))
            .ToDictionary(p => p.Code, StringComparer.Ordinal);
    }

    public IReadOnlyList<IPaymentProvider> Enabled => _enabled.Values.OrderBy(p => p.Code, StringComparer.Ordinal).ToList();

    public IPaymentProvider Get(string code) =>
        code is not null && _enabled.TryGetValue(code.Trim().ToLowerInvariant(), out var provider)
            ? provider
            : throw new DomainException(
                ErrorCodes.PaymentProviderUnavailable, $"The payment method '{code}' is not available.", ErrorType.BusinessRule);
}
