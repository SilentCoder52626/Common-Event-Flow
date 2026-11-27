using EventFlow.Application.Bookings;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Common;
using Microsoft.Extensions.Options;

namespace EventFlow.Infrastructure.Bookings;

/// <summary>Refuses to start with a fee or tax that could produce wrong charges.</summary>
public sealed class PricingOptionsValidator : IValidateOptions<PricingOptions>
{
    public ValidateOptionsResult Validate(string? name, PricingOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var failures = new List<string>();
        if (options.PlatformFeePercent is < 0m or > PricingRules.MaxPercent)
        {
            failures.Add("Pricing:PlatformFeePercent must be between 0 and 100.");
        }
        if (options.TaxPercent is < 0m or > PricingRules.MaxPercent)
        {
            failures.Add("Pricing:TaxPercent must be between 0 and 100.");
        }
        foreach (var (currency, amount) in options.PlatformFixedFee)
        {
            if (!Currencies.IsKnown(currency))
            {
                failures.Add($"Pricing:PlatformFixedFee:{currency} is not a known currency code.");
            }
            else if (amount < 0m || !Currencies.FitsMinorUnits(amount, currency))
            {
                failures.Add($"Pricing:PlatformFixedFee:{currency} must be a non-negative {currency} amount.");
            }
        }
        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
