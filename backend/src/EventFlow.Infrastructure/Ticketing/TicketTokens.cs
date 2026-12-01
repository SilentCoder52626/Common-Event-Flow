using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace EventFlow.Infrastructure.Ticketing;

/// <summary>
/// A ticket's QR token: HMAC-SHA256 over its id and token version with the server's ticket key,
/// Base64url (43 characters, 256 bits; unguessable, FR-CHK-02). The database keeps only its SHA-256
/// hash, which is what a scan is looked up by.
/// </summary>
public sealed class TicketTokens
{
    private readonly byte[] _key;

    public TicketTokens(IOptions<TicketOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _key = options.Value.KeyBytes();
    }

    public string TokenFor(Guid ticketId, int tokenVersion)
    {
        var mac = HMACSHA256.HashData(_key, Encoding.ASCII.GetBytes($"ticket:{ticketId:N}:{tokenVersion}"));
        return Convert.ToBase64String(mac).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    public static byte[] Hash(string token)
    {
        ArgumentNullException.ThrowIfNull(token);
        return SHA256.HashData(Encoding.ASCII.GetBytes(token));
    }

    public byte[] HashFor(Guid ticketId, int tokenVersion) => Hash(TokenFor(ticketId, tokenVersion));
}
