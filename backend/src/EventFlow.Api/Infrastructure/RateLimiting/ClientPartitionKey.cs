using System.Net;
using System.Net.Sockets;

namespace EventFlow.Api.Infrastructure.RateLimiting;

/// <summary>
/// Which "client" a request counts against. IPv4 addresses count individually. IPv6 clients
/// usually control a whole /64 block and could rotate addresses within it to dodge limits, so
/// they are grouped by /64.
/// </summary>
/// <remarks>
/// Behind a reverse proxy this needs forwarded headers configured (Phase 10.5); otherwise every
/// request appears to come from the proxy.
/// </remarks>
public static class ClientPartitionKey
{
    public const string Unknown = "unknown";

    public static string From(HttpContext context) => From(context.Connection.RemoteIpAddress);

    public static string From(IPAddress? address)
    {
        if (address is null)
        {
            return Unknown;
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            var bytes = address.GetAddressBytes();
            Array.Clear(bytes, 8, 8); // keep the /64 network prefix
            return new IPAddress(bytes) + "/64";
        }

        return address.ToString();
    }
}
