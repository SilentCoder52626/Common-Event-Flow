using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace EventFlow.Infrastructure.Identity.Tokens;

/// <summary>Access-token settings, bound from the <c>Jwt</c> configuration section.</summary>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";
    public const int MinSigningKeyBytes = 32; // HS256 needs a key of at least 256 bits
    public const int MaxAccessTokenLifetimeMinutes = 60;

    public string Issuer { get; set; } = "eventflow-api";

    public string Audience { get; set; } = "eventflow-web";

    /// <summary>Base64-encoded random key, at least 32 bytes. Must come from a secret store, never source control.</summary>
    public string SigningKey { get; set; } = string.Empty;

    /// <summary>Access tokens are short-lived (PRD §10.3); refresh tokens extend the session.</summary>
    public int AccessTokenLifetimeMinutes { get; set; } = 15;

    /// <summary>Tolerated clock difference between servers when checking token lifetime.</summary>
    public int ClockSkewSeconds { get; set; } = 30;

    public SymmetricSecurityKey CreateSigningKey() => new(Convert.FromBase64String(SigningKey));

    /// <summary>The single definition of a valid EventFlow access token, used by the API and tests.</summary>
    public TokenValidationParameters CreateValidationParameters() => new()
    {
        ValidIssuer = Issuer,
        ValidAudience = Audience,
        IssuerSigningKey = CreateSigningKey(),
        ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateIssuerSigningKey = true,
        ValidateLifetime = true,
        RequireExpirationTime = true,
        RequireSignedTokens = true,
        ClockSkew = TimeSpan.FromSeconds(ClockSkewSeconds),
        NameClaimType = JwtClaims.Name,
        RoleClaimType = JwtClaims.Role,
    };

    internal static bool TryDecodeKey(string value, out int byteCount)
    {
        byteCount = 0;
        var buffer = new byte[Encoding.ASCII.GetMaxByteCount(value.Length)];
        if (!Convert.TryFromBase64String(value, buffer, out var written))
        {
            return false;
        }
        byteCount = written;
        return true;
    }
}

/// <summary>Claim names in EventFlow access tokens (short JWT names; inbound mapping is disabled).</summary>
public static class JwtClaims
{
    public const string Subject = "sub";
    public const string Email = "email";
    public const string Name = "name";
    public const string Role = "role";
    public const string TokenId = "jti";
    public const string SessionId = "sid";
}
