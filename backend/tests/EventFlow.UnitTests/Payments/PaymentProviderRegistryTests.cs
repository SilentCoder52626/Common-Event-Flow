using EventFlow.Application.Payments;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Payments;
using EventFlow.Infrastructure.Payments;
using FluentAssertions;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace EventFlow.UnitTests.Payments;

public class PaymentProviderRegistryTests
{
    private sealed class FakeProvider(string code, bool simulated) : IPaymentProvider
    {
        public string Code { get; } = code;

        public PaymentProviderCapabilities Capabilities { get; } = new(code, simulated, true, false, ["NPR"]);

        public Task<PaymentInitiation> InitiateAsync(InitiatePaymentRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<PaymentOutcome> VerifyAsync(VerifyPaymentRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<CallbackParseResult> ParseCallbackAsync(ProviderCallback callback, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<RefundOutcome> RefundAsync(RefundPaymentRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<RefundOutcome> QueryRefundAsync(RefundLookup request, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class Env(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;

        public string ApplicationName { get; set; } = "EventFlow.Api";

        public string ContentRootPath { get; set; } = ".";

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private static PaymentProviderRegistry Registry(string environment, params string[] enabled) => new(
        [new FakeProvider("simulated", simulated: true), new FakeProvider("khalti", simulated: false), new FakeProvider("esewa", simulated: false)],
        Options.Create(new PaymentOptions { EnabledProviders = [.. enabled] }),
        new Env(environment));

    [Fact]
    public void Only_providers_switched_on_in_configuration_are_offered()
    {
        var registry = Registry("Development", " Simulated ", "khalti");

        registry.Enabled.Select(p => p.Code).Should().Equal("khalti", "simulated");
        registry.Get("KHALTI").Code.Should().Be("khalti");
        var off = () => registry.Get("esewa");
        off.Should().Throw<DomainException>().Which.Code.Should().Be(ErrorCodes.PaymentProviderUnavailable);
    }

    [Fact]
    public void Nothing_is_enabled_unless_listed()
        => Registry("Development").Enabled.Should().BeEmpty();

    [Fact]
    public void The_simulated_provider_is_never_offered_in_production()
    {
        var registry = Registry("Production", "simulated", "khalti");

        registry.Enabled.Select(p => p.Code).Should().Equal("khalti");
        var simulated = () => registry.Get("simulated");
        simulated.Should().Throw<DomainException>().Which.Code.Should().Be(ErrorCodes.PaymentProviderUnavailable);
    }

    [Fact]
    public void A_callback_hashes_the_same_whatever_the_order_its_fields_arrived_in()
    {
        var a = new ProviderCallback(
            new Dictionary<string, string> { ["b"] = "2", ["a"] = "1" }, new Dictionary<string, string>(), new Dictionary<string, string>(), null);
        var b = new ProviderCallback(
            new Dictionary<string, string> { ["a"] = "1", ["b"] = "2" }, new Dictionary<string, string>(), new Dictionary<string, string>(), null);

        a.RawForHashing().Should().Be(b.RawForHashing());
    }
}
