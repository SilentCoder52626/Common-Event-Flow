using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace EventFlow.Infrastructure.Identity.Sessions;

/// <summary>Creates and hashes opaque refresh tokens.</summary>
public static class RefreshTokenGenerator
{
    public const int TokenBytes = 32; // 256 bits of entropy

    /// <summary>A random, URL-safe token value. Never stored; only its hash is.</summary>
    public static string NewToken() => Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(TokenBytes));

    /// <summary>
    /// SHA-256 is sufficient for random 256-bit tokens (unlike passwords, they cannot be guessed),
    /// and a fast hash allows an indexed lookup.
    /// </summary>
    public static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();
}
