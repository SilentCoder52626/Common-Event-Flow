using EventFlow.Domain.Bookings;
using FluentAssertions;

namespace EventFlow.UnitTests.Bookings;

public class BookingPricerTests
{
    private static PriceLine Line(decimal price, int quantity = 1, string name = "General") =>
        new(Guid.NewGuid(), null, name, price, quantity);

    [Fact]
    public void With_no_fee_tax_or_discount_the_total_is_the_sum_of_the_lines()
    {
        var quote = BookingPricer.Price("NPR", [Line(500m, 2), Line(1500m)], PricingRules.None);

        quote.Should().Match<PriceQuote>(q =>
            q.Subtotal == 2500m && q.DiscountAmount == 0m && q.FeeAmount == 0m && q.TaxAmount == 0m
            && q.TotalAmount == 2500m && q.PaymentRequired && q.DiscountDescription == null);
    }

    [Fact]
    public void Fee_and_tax_apply_to_the_amount_after_discount_and_round_to_the_currency()
    {
        var rules = new PricingRules(FeePercent: 2.5m, FixedFee: 10m, TaxPercent: 13m);

        var quote = BookingPricer.Price("NPR", [Line(333.33m, 3)], rules, new PriceDiscount(99.99m, "Early bird"));

        // 999.99 - 99.99 = 900.00; fee 2.5% = 22.50 + 10; tax 13% = 117.00
        quote.Subtotal.Should().Be(999.99m);
        quote.DiscountAmount.Should().Be(99.99m);
        quote.DiscountDescription.Should().Be("Early bird");
        quote.FeeAmount.Should().Be(32.50m);
        quote.TaxAmount.Should().Be(117.00m);
        quote.TotalAmount.Should().Be(1049.50m);
        (quote.Subtotal - quote.DiscountAmount + quote.FeeAmount + quote.TaxAmount).Should().Be(quote.TotalAmount);
    }

    [Theory]
    [InlineData("NPR", 100, 10.125, 10.13)] // halves round away from zero
    [InlineData("NPR", 100, 10.124, 10.12)]
    [InlineData("JPY", 10000, 12.345, 1235)] // 1234.5 yen; no minor unit
    [InlineData("KWD", 100, 1.23456, 1.235)] // three decimals
    public void Every_computed_amount_fits_the_currency(string currency, int price, decimal feePercent, decimal expectedFee)
    {
        var quote = BookingPricer.Price(currency, [Line(price)], new PricingRules(FeePercent: feePercent, TaxPercent: feePercent));

        quote.FeeAmount.Should().Be(expectedFee);
        quote.TaxAmount.Should().Be(expectedFee);
        quote.TotalAmount.Should().Be(price + (2 * expectedFee));
    }

    [Fact]
    public void A_discount_can_make_a_booking_free_but_never_negative_and_free_carries_no_fee_or_tax()
    {
        var rules = new PricingRules(FeePercent: 5m, FixedFee: 20m, TaxPercent: 13m);

        var quote = BookingPricer.Price("NPR", [Line(500m)], rules, new PriceDiscount(800m, "Speaker pass"));

        quote.DiscountAmount.Should().Be(500m);
        quote.FeeAmount.Should().Be(0m);
        quote.TaxAmount.Should().Be(0m);
        quote.TotalAmount.Should().Be(0m);
        quote.PaymentRequired.Should().BeFalse();
    }

    [Fact]
    public void Free_tickets_stay_free_whatever_the_fee()
    {
        var quote = BookingPricer.Price("NPR", [Line(0m, 4)], new PricingRules(FeePercent: 10m, FixedFee: 25m));

        quote.TotalAmount.Should().Be(0m);
        quote.FeeAmount.Should().Be(0m);
    }

    [Fact]
    public void A_negative_or_zero_discount_is_ignored()
    {
        BookingPricer.Price("NPR", [Line(500m)], PricingRules.None, new PriceDiscount(-50m, "Bad rule"))
            .Should().Match<PriceQuote>(q => q.DiscountAmount == 0m && q.DiscountDescription == null && q.TotalAmount == 500m);
    }

    [Fact]
    public void The_quote_becomes_booking_lines_unchanged()
    {
        var ticket = Guid.NewGuid();
        var slot = Guid.NewGuid();
        var quote = BookingPricer.Price("NPR", [new PriceLine(ticket, slot, "Pass · Workshop A", 1500m, 2)], PricingRules.None);

        quote.ToBookingLines().Should().Equal(new BookingLineDraft(ticket, slot, "Pass · Workshop A", 1500m, 2));
    }

    [Fact]
    public void Wrong_inputs_and_settings_are_programming_errors()
    {
        var bad = new Action[]
        {
            () => BookingPricer.Price("XYZ", [Line(1m)], PricingRules.None),
            () => BookingPricer.Price("NPR", [], PricingRules.None),
            () => BookingPricer.Price("NPR", [Line(1.001m)], PricingRules.None),
            () => BookingPricer.Price("NPR", [Line(1m, 0)], PricingRules.None),
            () => BookingPricer.Price("NPR", [Line(1m)], new PricingRules(FeePercent: 101m)),
            () => BookingPricer.Price("NPR", [Line(1m)], new PricingRules(TaxPercent: -1m)),
            () => BookingPricer.Price("JPY", [Line(1m)], new PricingRules(FixedFee: 0.5m)),
        };

        foreach (var act in bad)
        {
            act.Should().Throw<ArgumentException>();
        }
    }
}
