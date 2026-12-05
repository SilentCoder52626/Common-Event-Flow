using System.Net;
using Microsoft.AspNetCore.HttpOverrides;
using IPNetwork = Microsoft.AspNetCore.HttpOverrides.IPNetwork;

namespace EventFlow.Api.Infrastructure.Http;

/// <summary>
/// Behind a reverse proxy (the web container's nginx in staging and production), the client's IP
/// and the original scheme arrive in X-Forwarded-For / X-Forwarded-Proto. They are believed only
/// from the proxies listed in "ReverseProxy": rate limits and session records then see each client
/// instead of the proxy, and nobody else can claim another IP. Nothing listed: headers are ignored.
/// </summary>
public static class ReverseProxySetup
{
    public const string SectionName = "ReverseProxy";

    /// <returns>True when proxies are configured, i.e. forwarded headers will be read.</returns>
    public static bool AddReverseProxy(this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(SectionName);
        var networks = section.GetSection("KnownNetworks").Get<string[]>() ?? [];
        var proxies = section.GetSection("KnownProxies").Get<string[]>() ?? [];
        if (networks.Length == 0 && proxies.Length == 0)
        {
            return false;
        }

        services.Configure<ForwardedHeadersOptions>(o =>
        {
            o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            o.ForwardLimit = 1; // one proxy in front: take the address it saw, not what the client claims
            o.KnownNetworks.Clear();
            o.KnownProxies.Clear();
            foreach (var cidr in networks)
            {
                var (prefix, length) = Parse(cidr);
                o.KnownNetworks.Add(new IPNetwork(prefix, length));
            }
            foreach (var proxy in proxies)
            {
                o.KnownProxies.Add(IPAddress.Parse(proxy.Trim()));
            }
        });
        return true;
    }

    private static (IPAddress Prefix, int Length) Parse(string cidr)
    {
        var parts = cidr.Trim().Split('/');
        if (parts.Length != 2 || !IPAddress.TryParse(parts[0], out var prefix) || !int.TryParse(parts[1], out var length))
        {
            throw new InvalidOperationException($"{SectionName}:KnownNetworks entries look like 172.28.0.0/24; got '{cidr}'.");
        }
        return (prefix, length);
    }
}
