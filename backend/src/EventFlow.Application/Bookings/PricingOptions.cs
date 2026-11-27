using EventFlow.Domain.Bookings;

namespace EventFlow.Application.Bookings;

/// <summary>
/// Platform fee and tax ("Pricing" section). Launch default: no fee, no tax (PRD open decisions 4
/// and 11), so attendees pay exactly the ticket or slot price.
/// </summary>
public sealed class PricingOptions
{
    public const string SectionName = "Pricing";

    /// <summary>Platform fee as a percentage of the amount after discount, 0-100.</summary>
    public decimal PlatformFeePercent { get; set; }

    /// <summary>Fixed platform fee per paid booking, by currency code, e.g. { "NPR": 20 }. Missing: none.</summary>
    public Dictionary<string, decimal> PlatformFixedFee { get; set; } = [];

    /// <summary>Tax added at checkout as a percentage of the amount after discount, 0-100.</summary>
    public decimal TaxPercent { get; set; }

    public PricingRules RulesFor(string currencyCode) => new(
        PlatformFeePercent,
        PlatformFixedFee.TryGetValue(currencyCode, out var fixedFee) ? fixedFee : 0m,
        TaxPercent);
}
