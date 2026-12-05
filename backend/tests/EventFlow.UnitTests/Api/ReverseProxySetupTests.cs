using EventFlow.Api.Infrastructure.Http;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace EventFlow.UnitTests.Api;

/// <summary>Forwarded client IPs are believed only from configured proxies (Phase 10.5).</summary>
public class ReverseProxySetupTests
{
    private static (bool Enabled, ForwardedHeadersOptions Options) Setup(params (string Key, string Value)[] settings)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(settings.ToDictionary(s => s.Key, s => (string?)s.Value)).Build();
        var services = new ServiceCollection().AddOptions();
        var enabled = services.AddReverseProxy(configuration);
        return (enabled, services.BuildServiceProvider().GetRequiredService<IOptions<ForwardedHeadersOptions>>().Value);
    }

    [Fact]
    public void Without_configured_proxies_forwarded_headers_are_not_read()
        => Setup().Enabled.Should().BeFalse();

    [Fact]
    public void Only_the_configured_networks_and_proxies_are_trusted_and_only_the_last_hop_is_taken()
    {
        var (enabled, options) = Setup(("ReverseProxy:KnownNetworks:0", "172.28.10.0/24"), ("ReverseProxy:KnownProxies:0", "10.0.0.5"));

        enabled.Should().BeTrue();
        options.KnownNetworks.Should().ContainSingle().Which.Should().Match<Microsoft.AspNetCore.HttpOverrides.IPNetwork>(n =>
            n.Prefix.ToString() == "172.28.10.0" && n.PrefixLength == 24);
        options.KnownProxies.Select(p => p.ToString()).Should().Equal("10.0.0.5");
        options.ForwardLimit.Should().Be(1);
        options.ForwardedHeaders.Should().Be(ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto);
    }

    [Fact]
    public void A_malformed_network_is_refused_at_startup()
    {
        var act = () => Setup(("ReverseProxy:KnownNetworks:0", "172.28.10.0"));
        act.Should().Throw<InvalidOperationException>().WithMessage("*172.28.0.0/24*");
    }
}
