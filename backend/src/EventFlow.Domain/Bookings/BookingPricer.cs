using EventFlow.Domain.Common;

namespace EventFlow.Domain.Bookings;

/// <summary>
/// Platform pricing settings (PRD open decisions 4 and 11). Fee: a percentage of the amount after
/// discount plus a fixed amount per paid booking, paid by the attendee. Tax: a percentage added at
/// checkout on the amount after discount (the platform fee is not taxed). All default to zero.
/// </summary>
public sealed record PricingRules(decimal FeePercent = 0m, decimal FixedFee = 0m, decimal TaxPercent = 0m)
{
    public const decimal MaxPercent = 100m;

    public static readonly PricingRules None = new();
}

/// <summary>One line to price: what it is and the server's unit price for it.</summary>
public sealed record PriceLine(Guid? TicketTypeId, Guid? EventSlotId, string Description, decimal UnitPrice, int Quantity)
{
    public decimal LineTotal => UnitPrice * Quantity;
}

/// <summary>A discount offered by a discount rule (coupons arrive later); clamped to the subtotal.</summary>
public sealed record PriceDiscount(decimal Amount, string Description);

/// <summary>
/// The order summary shown before booking (FR-BKG-03) and the amounts the booking is created with.
/// TotalAmount = Subtotal − DiscountAmount + FeeAmount + TaxAmount, every amount rounded to the currency.
/// </summary>
public sealed record PriceQuote(
    string CurrencyCode,
    IReadOnlyList<PriceLine> Lines,
    decimal Subtotal,
    decimal DiscountAmount,
    string? DiscountDescription,
    decimal FeeAmount,
    decimal TaxAmount,
    decimal TotalAmount)
{
    public bool PaymentRequired => TotalAmount > 0m;

    public IReadOnlyList<BookingLineDraft> ToBookingLines() =>
        Lines.Select(l => new BookingLineDraft(l.TicketTypeId, l.EventSlotId, l.Description, l.UnitPrice, l.Quantity)).ToList();
}

/// <summary>
/// The only place booking amounts are calculated (FR-BKG-15: prices come from the server's own
/// ticket and slot records, never from the client). Pure, so every rule is unit-tested.
/// </summary>
public static class BookingPricer
{
    public static PriceQuote Price(string currencyCode, IReadOnlyList<PriceLine> lines, PricingRules rules, PriceDiscount? discount = null)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(rules);
        if (!Currencies.IsKnown(currencyCode))
        {
            throw new ArgumentException($"Unknown currency '{currencyCode}'.", nameof(currencyCode));
        }
        if (lines.Count == 0)
        {
            throw new ArgumentException("Nothing to price.", nameof(lines));
        }
        foreach (var line in lines)
        {
            if (line.Quantity < 1 || line.UnitPrice < 0m || !Currencies.FitsMinorUnits(line.UnitPrice, currencyCode))
            {
                throw new ArgumentException($"Line '{line.Description}' has an invalid price or quantity.", nameof(lines));
            }
        }
        EnsureValid(rules, currencyCode);

        var subtotal = lines.Sum(l => l.LineTotal);
        // A discount can make a booking free but never negative.
        var discountAmount = discount is null ? 0m : Math.Clamp(Currencies.Round(discount.Amount, currencyCode), 0m, subtotal);
        var payable = subtotal - discountAmount;

        // Free stays free: no fee or tax on nothing.
        var fee = payable > 0m ? Currencies.Round((payable * rules.FeePercent / 100m) + rules.FixedFee, currencyCode) : 0m;
        var tax = payable > 0m ? Currencies.Round(payable * rules.TaxPercent / 100m, currencyCode) : 0m;

        return new PriceQuote(
            currencyCode,
            lines,
            subtotal,
            discountAmount,
            discountAmount > 0m ? discount!.Description : null,
            fee,
            tax,
            payable + fee + tax);
    }

    /// <summary>Settings errors are configuration mistakes, not user errors.</summary>
    public static void EnsureValid(PricingRules rules, string currencyCode)
    {
        ArgumentNullException.ThrowIfNull(rules);
        if (rules.FeePercent is < 0m or > PricingRules.MaxPercent || rules.TaxPercent is < 0m or > PricingRules.MaxPercent)
        {
            throw new ArgumentException("Fee and tax percentages must be between 0 and 100.", nameof(rules));
        }
        if (rules.FixedFee < 0m || !Currencies.FitsMinorUnits(rules.FixedFee, currencyCode))
        {
            throw new ArgumentException($"The fixed fee is not a valid {currencyCode} amount.", nameof(rules));
        }
    }
}
