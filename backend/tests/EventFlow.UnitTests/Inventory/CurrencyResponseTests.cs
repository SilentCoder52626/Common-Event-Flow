using EventFlow.Api.Features.Catalog;
using EventFlow.Application.Inventory;
using FluentAssertions;

namespace EventFlow.UnitTests.Inventory;

public class CurrencyResponseTests
{
    [Fact]
    public void Launch_configuration_offers_npr_with_two_decimals()
        => CurrencyResponse.ListFrom(new CurrencyOptions()).Should().Equal(new CurrencyResponse("NPR", 2));

    [Fact]
    public void Configured_currencies_come_with_their_own_decimals_and_unknown_codes_are_skipped()
        => CurrencyResponse.ListFrom(new CurrencyOptions { Enabled = ["npr", "JPY", "KWD", "XYZ", "NPR"] })
            .Should().Equal(new CurrencyResponse("NPR", 2), new CurrencyResponse("JPY", 0), new CurrencyResponse("KWD", 3));
}
